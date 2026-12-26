using System.Numerics;
using System.Text;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace UvrNative.App;

public sealed record BSRoformerStem(string Role, string Label, string Suffix, string Path);

public sealed class BSRoformerResult
{
    public BSRoformerResult(IReadOnlyList<BSRoformerStem> stems)
    {
        Stems = stems;
    }

    public IReadOnlyList<BSRoformerStem> Stems { get; }
    public string VocalsPath => Stems.FirstOrDefault(s => s.Role == "vocals")?.Path ?? "";
    public string InstrumentalPath => Stems.FirstOrDefault(s => s.Role == "instrumental")?.Path ?? "";
    public string PrimaryPath => Stems.Count > 0 ? Stems[0].Path : "";
}

/// <summary>
/// Native C# inference for the exported BS-Roformer family core ONNX models.
/// The ONNX graph covers band split + Roformer transformer(s) + mask estimator(s); STFT/iSTFT,
/// complex mask multiplication and chunk overlap-add are implemented here in C#.
///
/// The ONNX metadata_props written by export_bs_roformer.py drive the STFT framing and the
/// output stems: hop_length, frames, channels, num_stems, instruments and target.
/// Older exports (Viperx-1297 without metadata) use the original defaults: hop 441, 401 frames,
/// stereo, single vocals stem.
/// </summary>
public sealed class BSRoformerSeparator : IDisposable
{
    public const int SampleRate = 44100;
    private const int NFft = 2048;
    private const int DefaultHop = 441;
    private const int FreqBins = 1025;

    private readonly int Hop;
    private readonly int Frames;
    private readonly int Channels;
    private readonly int NumStems;
    private readonly string Target;
    private readonly string[] Instruments;
    private readonly int ChunkSize;       // (Frames - 1) * Hop samples
    private readonly int InputDim;        // FreqBins * Channels * 2 (real/imag)
    private readonly int FrequencyChannels; // FreqBins * Channels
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
        string MetaText(string key) =>
            meta != null && meta.TryGetValue(key, out var value) ? value.Trim() : "";
        int MetaInt(string key, int fallback) =>
            int.TryParse(MetaText(key), out var parsed) && parsed > 0 ? parsed : fallback;

        Hop = MetaInt("hop_length", DefaultHop);
        Frames = Math.Clamp(MetaInt("frames", 401), 2, 1024);
        Channels = MetaInt("channels", 2) == 1 ? 1 : 2;
        NumStems = Math.Clamp(MetaInt("num_stems", 1), 1, 8);
        Target = MetaText("target").ToLowerInvariant();
        Instruments = MetaText("instruments")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        ChunkSize = (Frames - 1) * Hop;
        Step = ChunkSize / OverlapDivisor;
        FadeSize = ChunkSize / 10;
        Border = ChunkSize - Step;
        FrequencyChannels = FreqBins * Channels;
        InputDim = FrequencyChannels * 2;

        _hann = new float[NFft];
        for (var i = 0; i < NFft; i++)
            _hann[i] = (float)(0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / NFft));
    }

    public BSRoformerResult Separate(string inputPath, string outputDirectory,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var audio = AudioToolkit.Read(inputPath);
        var converted = AudioToolkit.Convert(audio, SampleRate, Channels);
        var mix = converted.Channels;
        var length = converted.Length;
        if (length == 0) throw new InvalidOperationException("Input audio is empty.");

        var useBorder = length > 2 * Border;
        var totalLength = useBorder ? length + 2 * Border : length;
        var padded = new float[Channels][];
        for (var c = 0; c < Channels; c++)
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

        var stems = new float[NumStems][][];
        for (var n = 0; n < NumStems; n++)
        {
            stems[n] = new float[Channels][];
            for (var c = 0; c < Channels; c++) stems[n][c] = new float[totalLength];
        }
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
            var part = new float[Channels][];
            for (var c = 0; c < Channels; c++)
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
                    for (var s = 0; s < Channels; s++)
                    {
                        var source = s * FreqBins * Frames + stftIdx;
                        var dest = frameBase + (f * Channels + s) * 2;
                        inputBuffer[dest] = stftRe[source];
                        inputBuffer[dest + 1] = stftIm[source];
                    }
                }
            }

            using var outputs = _session.Run(new[] { NamedOnnxValue.CreateFromTensor(_inputName, inputTensor) },
                new[] { _outputName });
            var mask = outputs.First().AsTensor<float>().ToArray();

            var window = start == 0 ? windowFirst : (start + Step >= totalLength ? windowLast : windowing);
            for (var n = 0; n < NumStems; n++)
            {
                var maskedRe = (float[])stftRe.Clone();
                var maskedIm = (float[])stftIm.Clone();
                var stemBase = n * FrequencyChannels * Frames * 2;
                for (var f = 0; f < FreqBins; f++)
                {
                    for (var s = 0; s < Channels; s++)
                    {
                        var fCombined = f * Channels + s;
                        var maskBase = stemBase + fCombined * Frames * 2;
                        var stftBase = s * FreqBins * Frames + f * Frames;
                        for (var t = 0; t < Frames; t++)
                        {
                            var idx = stftBase + t;
                            var re = stftRe[idx];
                            var im = stftIm[idx];
                            var mr = mask[maskBase + t * 2];
                            var mi = mask[maskBase + t * 2 + 1];
                            maskedRe[idx] = re * mr - im * mi;
                            maskedIm[idx] = re * mi + im * mr;
                        }
                    }
                }

                var chunkStem = ApplyInverseStft(maskedRe, maskedIm);
                for (var c = 0; c < Channels; c++)
                {
                    for (var j = 0; j < segLength; j++)
                        stems[n][c][start + j] += chunkStem[c][j] * window[j];
                }
            }
            for (var j = 0; j < segLength; j++) counter[start + j] += window[j];

            chunkIndex++;
            progress?.Report(Math.Min(99.0, chunkIndex * 100.0 / totalChunks));
            start += Step;
        }

        for (var n = 0; n < NumStems; n++)
        {
            for (var c = 0; c < Channels; c++)
            {
                for (var i = 0; i < totalLength; i++)
                    stems[n][c][i] /= Math.Max(counter[i], 1e-10f);
            }
        }

        var offset = useBorder ? Border : 0;
        var plan = BuildStemPlan();
        Directory.CreateDirectory(outputDirectory);
        var baseName = Path.GetFileNameWithoutExtension(inputPath);
        var results = new List<BSRoformerStem>();
        for (var n = 0; n < plan.Count; n++)
        {
            var final = new float[Channels][];
            for (var c = 0; c < Channels; c++)
            {
                final[c] = new float[length];
                if (n < NumStems)
                {
                    for (var i = 0; i < length; i++) final[c][i] = stems[n][c][offset + i];
                }
                else
                {
                    // Complement of a single-stem model: the remainder of the mixture.
                    for (var i = 0; i < length; i++) final[c][i] = mix[c][i] - stems[0][c][offset + i];
                }
            }
            var path = Path.Combine(outputDirectory, baseName + plan[n].Suffix + ".wav");
            AudioToolkit.WriteWav16(path, new AudioBuffer(final, SampleRate));
            results.Add(new BSRoformerStem(plan[n].Role, plan[n].Label, plan[n].Suffix, path));
        }
        progress?.Report(100);
        return new BSRoformerResult(results);
    }

    private List<(string Role, string Label, string Suffix)> BuildStemPlan()
    {
        if (NumStems <= 1)
        {
            var target = Target;
            if (target.Contains("reverb"))
            {
                var primaryIsWet = target.Contains("with") || (!target.Contains("no") && target.Contains("wet"));
                return primaryIsWet
                    ? new() { ("reverb", "混响", "_reverb"), ("no_reverb", "无混响", "_no_reverb") }
                    : new() { ("no_reverb", "无混响", "_no_reverb"), ("reverb", "混响", "_reverb") };
            }
            if (target.Contains("noise"))
            {
                var primaryIsNoise = target.Contains("with") || (!target.Contains("no") && target.Contains("noise"));
                return primaryIsNoise
                    ? new() { ("noise", "噪声", "_noise"), ("no_noise", "无噪声", "_no_noise") }
                    : new() { ("no_noise", "无噪声", "_no_noise"), ("noise", "噪声", "_noise") };
            }
            if (target is "instrumental" or "instrument" or "other")
                return new() { ("instrumental", "伴奏", "_instrumental"), ("vocals", "人声", "_vocals") };
            if (target == "lead")
                return new() { ("vocals", "主唱", "_vocals"), ("instrumental", "伴奏", "_instrumental") };
            return new() { ("vocals", "人声", "_vocals"), ("instrumental", "伴奏", "_instrumental") };
        }

        var plan = new List<(string Role, string Label, string Suffix)>();
        for (var n = 0; n < NumStems; n++)
        {
            var name = n < Instruments.Length ? Instruments[n] : $"stem{n + 1}";
            plan.Add(RoleForInstrument(name));
        }
        return plan;
    }

    private static (string Role, string Label, string Suffix) RoleForInstrument(string name)
    {
        var n = name.Trim().ToLowerInvariant().Replace("-", "_").Replace(" ", "_");
        switch (n)
        {
            case "vocals": case "vocal": return ("vocals", "人声", "_vocals");
            case "lead": return ("vocals", "主唱", "_vocals");
            case "backing_vocal": case "backing_vocals": case "backing": return ("backing_vocal", "和声", "_backing_vocal");
            case "instrumental": case "instrument": case "back_instrum": return ("instrumental", "伴奏", "_instrumental");
            case "drums": case "drum": return ("drums", "鼓", "_drums");
            case "bass": return ("bass", "贝斯", "_bass");
            case "strings": case "bowed_strings": return ("strings", "弦乐", "_strings");
            case "other": return ("other", "其他", "_other");
            case "noreverb": case "no_reverb": return ("no_reverb", "无混响", "_no_reverb");
            case "reverb": return ("reverb", "混响", "_reverb");
            case "nonoise": case "no_noise": return ("no_noise", "无噪声", "_no_noise");
            case "noise": return ("noise", "噪声", "_noise");
            case "left": return ("left", "左声道", "_left");
            case "right": return ("right", "右声道", "_right");
            default:
                var safe = new StringBuilder();
                foreach (var ch in n) safe.Append(char.IsLetterOrDigit(ch) ? ch : '_');
                var suffix = safe.Length == 0 ? "_stem" : "_" + safe;
                return (n, name, suffix);
        }
    }

    private (float[] Re, float[] Im) ComputeStft(float[][] audio)
    {
        var paddedLength = ChunkSize + NFft;
        var re = new float[Channels * FreqBins * Frames];
        var im = new float[Channels * FreqBins * Frames];
        var padded = new float[Channels][];
        for (var c = 0; c < Channels; c++)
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
        for (var c = 0; c < Channels; c++)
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
        var output = new float[Channels][];
        var windowSquare = new float[outputLength];
        var spectrum = new Complex[NFft];
        for (var t = 0; t < Frames; t++)
        {
            for (var n = 0; n < NFft; n++) windowSquare[t * Hop + n] += _hann[n] * _hann[n];
        }

        for (var c = 0; c < Channels; c++)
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
        var cropped = new float[Channels][];
        for (var c = 0; c < Channels; c++)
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
