using System.Numerics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace UvrNative.App;

/// <summary>
/// Native C# inference for the exported BS-Roformer Viperx-1297 core ONNX model.
/// The ONNX graph covers band split + Roformer transformer + mask estimator; STFT/iSTFT,
/// complex mask multiplication and chunk overlap-add are implemented here in C#.
/// </summary>
public sealed class BSRoformerSeparator : IDisposable
{
    public const int SampleRate = 44100;
    private const int NFft = 2048;
    private const int DefaultHop = 441;

    // STFT framing is driven by the exported ONNX metadata ("hop_length", "frames").
    // Older exports without metadata use the original Viperx-1297 defaults (441 hop, 401 frames).
    private static int MaxFrames(int configured) => Math.Clamp(configured, 2, 1024);

    private readonly int Hop;
    private readonly int Frames;
    private readonly int FreqBins = 1025;
    private readonly int ChunkSize;       // (Frames - 1) * Hop samples
    private readonly int InputDim = 4100; // 1025 freqs * 2 channels * 2 (real/imag)
    private const int OverlapDivisor = 2;
    private readonly int Step;
    private readonly int FadeSize;
    private readonly int Border;

    private readonly InferenceSession _session;
    private readonly string _inputName;
    private readonly string _outputName;
    private readonly float[] _hann;

    public BSRoformerSeparator(string modelPath, bool useGpu = false)
    {
        if (!File.Exists(modelPath)) throw new FileNotFoundException("BS-Roformer ONNX model not found", modelPath);
        var options = new SessionOptions
        {
            IntraOpNumThreads = Math.Max(1, Environment.ProcessorCount - 1),
            InterOpNumThreads = 1,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
        };
        if (useGpu)
        {
            try { options.AppendExecutionProvider_CUDA(0); }
            catch { /* CPU fallback */ }
        }
        _session = new InferenceSession(modelPath, options);
        _inputName = _session.InputMetadata.Keys.First();
        _outputName = _session.OutputMetadata.Keys.First();

        var meta = _session.ModelMetadata?.CustomMetadataMap;
        Hop = meta != null && meta.TryGetValue("hop_length", out var hopText) && int.TryParse(hopText, out var hop) && hop > 0
            ? hop
            : DefaultHop;
        Frames = meta != null && meta.TryGetValue("frames", out var framesText) && int.TryParse(framesText, out var frames) && frames > 1
            ? MaxFrames(frames)
            : 401;
        ChunkSize = (Frames - 1) * Hop;
        Step = ChunkSize / OverlapDivisor;
        FadeSize = ChunkSize / 10;
        Border = ChunkSize - Step;

        _hann = new float[NFft];
        for (var i = 0; i < NFft; i++)
            _hann[i] = (float)(0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / NFft));
    }

    public (string VocalsPath, string InstrumentalPath) Separate(string inputPath, string outputDirectory,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var audio = AudioToolkit.Read(inputPath);
        var stereo = AudioToolkit.Convert(audio, SampleRate, 2);
        var mix = stereo.Channels;
        var length = stereo.Length;
        if (length == 0) throw new InvalidOperationException("Input audio is empty.");

        var useBorder = length > 2 * Border;
        var totalLength = useBorder ? length + 2 * Border : length;
        var padded = new float[2][];
        for (var c = 0; c < 2; c++)
        {
            padded[c] = new float[totalLength];
            if (useBorder) ReflectPad(mix[c], padded[c], Border);
            else Array.Copy(mix[c], padded[c], length);
        }

        var windowing = CreateFadeWindow(ChunkSize, FadeSize);
        var windowFirst = (float[])windowing.Clone();
        for (var i = 0; i < FadeSize; i++) windowFirst[i] = 1f;
        var windowLast = (float[])windowing.Clone();
        for (var i = 0; i < FadeSize; i++) windowLast[ChunkSize - 1 - i] = 1f;

        var vocals = new float[2][];
        for (var c = 0; c < 2; c++) vocals[c] = new float[totalLength];
        var counter = new float[totalLength];
        var inputBuffer = new float[Frames * InputDim];
        var inputTensor = new DenseTensor<float>(inputBuffer, new[] { 1, Frames, InputDim });

        var start = 0;
        var totalChunks = Math.Max(1, (int)Math.Ceiling(totalLength / (double)Step));
        var chunkIndex = 0;
        while (start < totalLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var segLength = Math.Min(ChunkSize, totalLength - start);
            var part = new float[2][];
            for (var c = 0; c < 2; c++)
            {
                part[c] = new float[ChunkSize];
                Array.Copy(padded[c], start, part[c], 0, segLength);
                if (segLength < ChunkSize)
                {
                    var padCount = ChunkSize - segLength;
                    if (segLength > ChunkSize / 2)
                    {
                        for (var k = 0; k < padCount; k++)
                            part[c][segLength + k] = part[c][segLength - 2 - k];
                    }
                }
            }

            var (stftRe, stftIm) = ComputeStft(part);
            Array.Clear(inputBuffer);
            for (var t = 0; t < Frames; t++)
            {
                var frameBase = t * InputDim;
                for (var f = 0; f < FreqBins; f++)
                {
                    var stftIdx = f * Frames + t;
                    for (var s = 0; s < 2; s++)
                    {
                        var source = s * FreqBins * Frames + stftIdx;
                        var dest = frameBase + (f * 2 + s) * 2;
                        inputBuffer[dest] = stftRe[source];
                        inputBuffer[dest + 1] = stftIm[source];
                    }
                }
            }

            using var outputs = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, inputTensor) },
                new[] { _outputName });
            var maskTensor = outputs.First().AsTensor<float>();
            var mask = maskTensor.ToArray();
            // mask shape: [1, 1, 2050, Frames, 2]
            for (var f = 0; f < FreqBins; f++)
            {
                for (var s = 0; s < 2; s++)
                {
                    var fCombined = f * 2 + s;
                    var maskBase = fCombined * Frames * 2;
                    var stftBase = s * FreqBins * Frames + f * Frames;
                    for (var t = 0; t < Frames; t++)
                    {
                        var idx = stftBase + t;
                        var re = stftRe[idx];
                        var im = stftIm[idx];
                        var mr = mask[maskBase + t * 2];
                        var mi = mask[maskBase + t * 2 + 1];
                        stftRe[idx] = re * mr - im * mi;
                        stftIm[idx] = re * mi + im * mr;
                    }
                }
            }

            var chunkVocals = ApplyInverseStft(stftRe, stftIm);
            var window = start == 0 ? windowFirst : (start + Step >= totalLength ? windowLast : windowing);
            for (var c = 0; c < 2; c++)
            {
                for (var j = 0; j < segLength; j++)
                    vocals[c][start + j] += chunkVocals[c][j] * window[j];
            }
            for (var j = 0; j < segLength; j++) counter[start + j] += window[j];

            chunkIndex++;
            progress?.Report(Math.Min(99.0, chunkIndex * 100.0 / totalChunks));
            start += Step;
        }

        for (var c = 0; c < 2; c++)
        {
            for (var i = 0; i < totalLength; i++)
                vocals[c][i] /= Math.Max(counter[i], 1e-10f);
        }

        var offset = useBorder ? Border : 0;
        var finalVocals = new float[2][];
        var finalInstrumental = new float[2][];
        for (var c = 0; c < 2; c++)
        {
            finalVocals[c] = new float[length];
            finalInstrumental[c] = new float[length];
            for (var i = 0; i < length; i++)
            {
                var v = vocals[c][offset + i];
                finalVocals[c][i] = v;
                finalInstrumental[c][i] = mix[c][i] - v;
            }
        }

        Directory.CreateDirectory(outputDirectory);
        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var vocalsPath = Path.Combine(outputDirectory, baseName + "_vocals.wav");
        var instPath = Path.Combine(outputDirectory, baseName + "_instrumental.wav");
        AudioToolkit.WriteWav16(vocalsPath, new AudioBuffer(finalVocals, SampleRate));
        AudioToolkit.WriteWav16(instPath, new AudioBuffer(finalInstrumental, SampleRate));
        progress?.Report(100);
        return (vocalsPath, instPath);
    }

    private (float[] Re, float[] Im) ComputeStft(float[][] audio)
    {
        var paddedLength = ChunkSize + NFft;
        var re = new float[2 * FreqBins * Frames];
        var im = new float[2 * FreqBins * Frames];
        var padded = new float[2][];
        for (var c = 0; c < 2; c++)
        {
            padded[c] = new float[paddedLength];
            // center=True reflect padding of n_fft/2 on both sides
            const int pad = NFft / 2;
            for (var k = 0; k < pad; k++)
            {
                padded[c][pad - 1 - k] = audio[c][k + 1];
                padded[c][pad + ChunkSize + k] = audio[c][ChunkSize - 2 - k];
            }
            Array.Copy(audio[c], 0, padded[c], pad, ChunkSize);
        }

        var frame = new Complex[NFft];
        for (var c = 0; c < 2; c++)
        {
            for (var t = 0; t < Frames; t++)
            {
                var offset = t * Hop;
                for (var n = 0; n < NFft; n++)
                    frame[n] = new Complex(padded[c][offset + n] * _hann[n], 0);
                Fft(frame, false);
                var baseIdx = c * FreqBins * Frames;
                for (var f = 0; f < FreqBins; f++)
                {
                    var idx = baseIdx + f * Frames + t;
                    re[idx] = (float)frame[f].Real;
                    im[idx] = (float)frame[f].Imaginary;
                }
            }
        }
        return (re, im);
    }

    private float[][] ApplyInverseStft(float[] re, float[] im)
    {
        var outputLength = (Frames - 1) * Hop + NFft;
        var output = new float[2][];
        var windowSquare = new float[outputLength];
        var spectrum = new Complex[NFft];
        for (var t = 0; t < Frames; t++)
        {
            for (var n = 0; n < NFft; n++) windowSquare[t * Hop + n] += _hann[n] * _hann[n];
        }

        for (var c = 0; c < 2; c++)
        {
            output[c] = new float[outputLength];
            var baseIdx = c * FreqBins * Frames;
            for (var t = 0; t < Frames; t++)
            {
                for (var f = 0; f < FreqBins; f++)
                {
                    var idx = baseIdx + f * Frames + t;
                    spectrum[f] = new Complex(re[idx], im[idx]);
                }
                for (var f = FreqBins; f < NFft; f++)
                    spectrum[f] = Complex.Conjugate(spectrum[NFft - f]);
                Fft(spectrum, true);
                var offset = t * Hop;
                for (var n = 0; n < NFft; n++)
                    output[c][offset + n] += (float)spectrum[n].Real * _hann[n];
            }
        }

        var chunkLength = (Frames - 1) * Hop;
        var cropped = new float[2][];
        for (var c = 0; c < 2; c++)
        {
            cropped[c] = new float[chunkLength];
            for (var i = 0; i < chunkLength; i++)
            {
                var idx = NFft / 2 + i;
                cropped[c][i] = output[c][idx] / Math.Max(windowSquare[idx], 1e-10f);
            }
        }
        return cropped;
    }

    private static float[] CreateFadeWindow(int size, int fade)
    {
        var window = new float[size];
        for (var i = 0; i < size; i++) window[i] = 1f;
        if (fade <= 1) return window;
        for (var i = 0; i < fade; i++)
        {
            var w = i / (float)(fade - 1);
            window[i] = w;
            window[size - 1 - i] = 1f - w;
        }
        return window;
    }

    private static void ReflectPad(float[] source, float[] destination, int pad)
    {
        var length = source.Length;
        Array.Copy(source, 0, destination, pad, length);
        for (var k = 0; k < pad; k++)
        {
            destination[pad - 1 - k] = source[k + 1];
            destination[pad + length + k] = source[length - 2 - k];
        }
    }

    private static void Fft(Complex[] buffer, bool inverse)
    {
        var n = buffer.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            while ((j & bit) != 0)
            {
                j ^= bit;
                bit >>= 1;
            }
            j ^= bit;
            if (i < j) (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var angle = 2.0 * Math.PI / len * (inverse ? 1.0 : -1.0);
            var wLen = new Complex(Math.Cos(angle), Math.Sin(angle));
            var half = len >> 1;
            for (var i = 0; i < n; i += len)
            {
                var w = Complex.One;
                for (var j = 0; j < half; j++)
                {
                    var u = buffer[i + j];
                    var v = buffer[i + j + half] * w;
                    buffer[i + j] = u + v;
                    buffer[i + j + half] = u - v;
                    w *= wLen;
                }
            }
        }
        if (inverse)
        {
            for (var i = 0; i < n; i++) buffer[i] /= n;
        }
    }

    public void Dispose() => _session.Dispose();
}
