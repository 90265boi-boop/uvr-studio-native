using NAudio.Wave;

namespace UvrNative.App;

/// <summary>Simple immutable PCM buffer used by the offline Audio Tools.</summary>
public sealed class AudioBuffer
{
    public AudioBuffer(float[][] channels, int sampleRate)
    {
        Channels = channels;
        SampleRate = sampleRate;
    }

    public float[][] Channels { get; }
    public int SampleRate { get; }
    public int ChannelCount => Channels.Length;
    public int Length => Channels.Length == 0 ? 0 : Channels[0].Length;
}

/// <summary>
/// Offline Audio Tools shared by the desktop app and the CLI:
/// Manual Ensemble mixing, WSOLA time stretch and pitch shift.
/// All processing happens locally on the CPU.
/// </summary>
public static class AudioToolkit
{
    private const int FrameSize = 1024;
    private const int SynthesisHop = 256;
    private const int SearchTolerance = 128;
    private const int CorrLength = 256;

    public static AudioBuffer Read(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"Audio file not found: {path}", path);
        using var reader = new AudioFileReader(path);
        var channels = Math.Max(1, reader.WaveFormat.Channels);
        var rate = reader.WaveFormat.SampleRate;
        var interleaved = new List<float>(1 << 18);
        var buffer = new float[8192 * channels];
        int read;
        while ((read = reader.Read(buffer.AsSpan())) > 0)
        {
            for (var i = 0; i < read; i++) interleaved.Add(buffer[i]);
        }
        var frames = interleaved.Count / channels;
        var chans = new float[channels][];
        for (var c = 0; c < channels; c++)
        {
            chans[c] = new float[frames];
            for (var i = 0; i < frames; i++) chans[c][i] = interleaved[i * channels + c];
        }
        return new AudioBuffer(chans, rate);
    }

    public static void WriteWav16(string path, AudioBuffer audio)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var channels = audio.ChannelCount;
        var frames = audio.Length;
        var bytes = new byte[frames * channels * 2];
        var index = 0;
        for (var i = 0; i < frames; i++)
        {
            for (var c = 0; c < channels; c++)
            {
                var sample = audio.Channels[c][i];
                if (float.IsNaN(sample) || float.IsInfinity(sample)) sample = 0f;
                sample = Math.Clamp(sample, -1f, 1f);
                var value = (short)Math.Round(sample * 32767f);
                bytes[index++] = (byte)(value & 0xFF);
                bytes[index++] = (byte)((value >> 8) & 0xFF);
            }
        }
        using var writer = new WaveFileWriter(path, new WaveFormat(audio.SampleRate, 16, channels));
        writer.Write(bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Applies the official General > Output Levels settings to one run's WAV outputs:
    /// normalization (Linked across stems or Per Stem) followed by a sample-peak limiter.
    /// </summary>
    public static void ApplyOutputLevels(IEnumerable<string> paths)
    {
        var files = paths.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (files.Count == 0) return;
        var normalize = SettingsStore.GetBool("is_normalization", false);
        var limiter = SettingsStore.GetBool("is_limiter", false);
        if (!normalize && !limiter) return;

        var buffers = new List<(string Path, AudioBuffer Buffer)>();
        foreach (var file in files)
        {
            try { buffers.Add((file, Read(file))); }
            catch { /* non-WAV or unreadable output: leave untouched */ }
        }
        if (buffers.Count == 0) return;

        var targetLine = (float)Math.Pow(10.0, SettingsStore.GetDouble("normalize_target_db", 0.0) / 20.0);
        var ceilingLine = (float)Math.Pow(10.0, SettingsStore.GetDouble("limiter_ceiling_db", 0.0) / 20.0);
        var perStem = string.Equals(SettingsStore.GetString("normalize_mode", "Linked"), "Per Stem",
            StringComparison.OrdinalIgnoreCase);
        var linkedPeak = buffers.Count == 0 ? 0f : buffers.Max(b => PeakOf(b.Buffer));

        foreach (var (path, buffer) in buffers)
        {
            var peak = PeakOf(buffer);
            var gain = 1f;
            if (normalize && peak > 1e-9f)
                gain = targetLine / (perStem ? peak : Math.Max(linkedPeak, 1e-9f));
            if (limiter)
            {
                for (var c = 0; c < buffer.ChannelCount; c++)
                {
                    var data = buffer.Channels[c];
                    for (var i = 0; i < data.Length; i++)
                        data[i] = Math.Clamp(data[i] * gain, -ceilingLine, ceilingLine);
                }
            }
            else if (Math.Abs(gain - 1f) > 1e-6f)
            {
                for (var c = 0; c < buffer.ChannelCount; c++)
                {
                    var data = buffer.Channels[c];
                    for (var i = 0; i < data.Length; i++) data[i] *= gain;
                }
            }
            WriteWav16(path, buffer);
        }
    }

    private static float PeakOf(AudioBuffer buffer)
    {
        var peak = 0f;
        foreach (var channel in buffer.Channels)
            foreach (var sample in channel)
                if (Math.Abs(sample) > peak) peak = Math.Abs(sample);
        return peak;
    }

    public static string UniqueOutputPath(string directory, string baseName, string extension = ".wav")
    {
        Directory.CreateDirectory(directory);
        var safeBase = string.IsNullOrWhiteSpace(baseName) ? "audio" : baseName;
        foreach (var c in Path.GetInvalidFileNameChars()) safeBase = safeBase.Replace(c, '_');
        var candidate = Path.Combine(directory, safeBase + extension);
        var n = 1;
        while (File.Exists(candidate))
            candidate = Path.Combine(directory, $"{safeBase} ({n++}){extension}");
        return candidate;
    }

    /// <summary>Weighted average mixture of several audio files (Manual Ensemble).</summary>
    public static AudioBuffer Mix(IReadOnlyList<(AudioBuffer Buffer, double Weight)> inputs)
    {
        if (inputs.Count == 0) throw new ArgumentException("At least one input is required.", nameof(inputs));
        var targetRate = inputs[0].Buffer.SampleRate;
        var targetChannels = inputs.Max(x => x.Buffer.ChannelCount);
        if (targetChannels > 2) targetChannels = 2;

        var converted = inputs.Select(x =>
        {
            var weight = double.IsNaN(x.Weight) || double.IsInfinity(x.Weight) || x.Weight <= 0 ? 1.0 : x.Weight;
            return (Buffer: Convert(x.Buffer, targetRate, targetChannels), Weight: weight);
        }).ToList();

        var totalWeight = converted.Sum(x => x.Weight);
        if (totalWeight <= 0) totalWeight = converted.Count;
        var maxLength = converted.Max(x => x.Buffer.Length);
        var result = new float[targetChannels][];
        for (var c = 0; c < targetChannels; c++) result[c] = new float[maxLength];

        foreach (var (buffer, weight) in converted)
        {
            var gain = (float)(weight / totalWeight);
            for (var c = 0; c < targetChannels; c++)
            {
                var src = buffer.Channels[c];
                var dst = result[c];
                for (var i = 0; i < src.Length; i++) dst[i] += src[i] * gain;
            }
        }
        return new AudioBuffer(result, targetRate);
    }

    /// <summary>Time stretch without changing pitch. ratio &gt; 1 is longer/slower.</summary>
    public static AudioBuffer TimeStretch(AudioBuffer input, double ratio)
    {
        ratio = Math.Clamp(ratio, 0.05, 20.0);
        if (Math.Abs(ratio - 1.0) < 1e-4 || input.Length == 0) return Clone(input);

        var channels = input.ChannelCount;
        var length = input.Length;
        var pad = FrameSize;
        var paddedLength = length + pad * 2;
        var padded = new float[channels][];
        for (var c = 0; c < channels; c++)
        {
            padded[c] = new float[paddedLength];
            Array.Copy(input.Channels[c], 0, padded[c], pad, length);
        }

        var paddedOutLength = (int)Math.Round(paddedLength * ratio);
        var outCapacity = paddedOutLength + FrameSize * 2;
        var output = new float[channels][];
        for (var c = 0; c < channels; c++) output[c] = new float[outCapacity];
        var windowSum = new float[outCapacity];
        var window = CreateHannWindow(FrameSize);

        var prevPos = 0;
        var outPos = 0;
        var frame = 0;
        while (outPos < paddedOutLength)
        {
            var nominal = (int)Math.Round(outPos / ratio);
            int pos;
            if (frame == 0)
            {
                pos = 0;
            }
            else
            {
                var natural = prevPos + SynthesisHop;
                var lo = Math.Max(0, nominal - SearchTolerance);
                var hi = Math.Min(paddedLength - FrameSize, nominal + SearchTolerance);
                if (hi < lo) lo = hi = Math.Clamp(nominal, 0, Math.Max(0, paddedLength - FrameSize));
                pos = FindBestPosition(padded, natural, lo, hi, CorrLength, paddedLength);
                if (pos < 0) pos = Math.Clamp(nominal, 0, Math.Max(0, paddedLength - FrameSize));
            }

            for (var j = 0; j < FrameSize; j++)
            {
                var w = window[j];
                var dst = outPos + j;
                if (dst >= outCapacity) break;
                var src = pos + j;
                for (var c = 0; c < channels; c++)
                {
                    if ((uint)src < (uint)paddedLength) output[c][dst] += padded[c][src] * w;
                }
                windowSum[dst] += w;
            }

            prevPos = pos;
            outPos += SynthesisHop;
            frame++;
        }

        for (var i = 0; i < outCapacity; i++)
        {
            if (windowSum[i] > 1e-4f)
            {
                var inv = 1f / windowSum[i];
                for (var c = 0; c < channels; c++) output[c][i] *= inv;
            }
            else
            {
                for (var c = 0; c < channels; c++) output[c][i] = 0f;
            }
        }

        var targetLength = Math.Max(1, (int)Math.Round(length * ratio));
        var start = (int)Math.Round(pad * ratio);
        var trimmed = new float[channels][];
        for (var c = 0; c < channels; c++)
        {
            trimmed[c] = new float[targetLength];
            for (var i = 0; i < targetLength; i++)
            {
                var idx = start + i;
                if ((uint)idx < (uint)outCapacity) trimmed[c][i] = output[c][idx];
            }
        }
        return new AudioBuffer(trimmed, input.SampleRate);
    }

    /// <summary>Resample by a step factor: step=2 samples every second input frame (pitch up one octave, half length).</summary>
    public static AudioBuffer Resample(AudioBuffer input, double step)
    {
        if (step <= 0) throw new ArgumentOutOfRangeException(nameof(step));
        if (Math.Abs(step - 1.0) < 1e-6 || input.Length == 0) return Clone(input);
        var outputLength = Math.Max(1, (int)Math.Round(input.Length / step));
        var channels = input.ChannelCount;
        var result = new float[channels][];
        for (var c = 0; c < channels; c++)
        {
            var src = input.Channels[c];
            var dst = result[c] = new float[outputLength];
            for (var i = 0; i < outputLength; i++)
            {
                var position = i * step;
                var index = (int)Math.Floor(position);
                var t = (float)(position - index);
                var p0 = SampleAt(src, index - 1);
                var p1 = SampleAt(src, index);
                var p2 = SampleAt(src, index + 1);
                var p3 = SampleAt(src, index + 2);
                dst[i] = Hermite(p0, p1, p2, p3, t);
            }
        }
        return new AudioBuffer(result, input.SampleRate);
    }

    /// <summary>Change pitch in semitones; optionally keep the original duration via WSOLA.</summary>
    public static AudioBuffer PitchShift(AudioBuffer input, double semitones, bool keepDuration)
    {
        if (Math.Abs(semitones) < 1e-4 || input.Length == 0) return Clone(input);
        var factor = Math.Pow(2.0, semitones / 12.0);
        factor = Math.Clamp(factor, 0.25, 4.0);
        var pitched = Resample(input, factor);
        return keepDuration ? TimeStretch(pitched, factor) : pitched;
    }

    public static AudioBuffer Convert(AudioBuffer input, int targetSampleRate, int targetChannels)
    {
        var buffer = input;
        if (buffer.SampleRate != targetSampleRate)
            buffer = Resample(buffer, (double)buffer.SampleRate / targetSampleRate);

        if (buffer.ChannelCount == targetChannels) return buffer;

        var frames = buffer.Length;
        var result = new float[targetChannels][];
        for (var c = 0; c < targetChannels; c++) result[c] = new float[frames];

        if (targetChannels == 1)
        {
            for (var i = 0; i < frames; i++)
            {
                var sum = 0f;
                for (var c = 0; c < buffer.ChannelCount; c++) sum += buffer.Channels[c][i];
                result[0][i] = sum / buffer.ChannelCount;
            }
        }
        else
        {
            for (var c = 0; c < targetChannels; c++)
            {
                var src = buffer.Channels[Math.Min(c, buffer.ChannelCount - 1)];
                Array.Copy(src, result[c], frames);
            }
        }
        return new AudioBuffer(result, targetSampleRate);
    }

    private static AudioBuffer Clone(AudioBuffer input)
    {
        var channels = new float[input.ChannelCount][];
        for (var c = 0; c < channels.Length; c++) channels[c] = (float[])input.Channels[c].Clone();
        return new AudioBuffer(channels, input.SampleRate);
    }

    private static float SampleAt(float[] src, int index)
    {
        if (src.Length == 0) return 0f;
        if ((uint)index < (uint)src.Length) return src[index];
        return 0f;
    }

    private static float Hermite(float p0, float p1, float p2, float p3, float t) =>
        0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t +
                (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);

    private static float[] CreateHannWindow(int length)
    {
        var window = new float[length];
        for (var i = 0; i < length; i++)
            window[i] = (float)(0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (length - 1)));
        return window;
    }

    private static int FindBestPosition(float[][] padded, int natural, int lo, int hi, int corrLength,
        int paddedLength)
    {
        if (natural < 0 || natural + corrLength > paddedLength) return -1;
        if (hi < lo) return -1;
        var channels = padded.Length;
        double bestScore = double.NegativeInfinity;
        var bestPos = lo;

        int coarse = 4;
        for (var pos = lo; pos <= hi; pos += coarse)
        {
            var score = Score(padded, natural, pos, corrLength, channels);
            if (score > bestScore) { bestScore = score; bestPos = pos; }
        }
        var refineLo = Math.Max(lo, bestPos - coarse);
        var refineHi = Math.Min(hi, bestPos + coarse);
        for (var pos = refineLo; pos <= refineHi; pos++)
        {
            var score = Score(padded, natural, pos, corrLength, channels);
            if (score > bestScore) { bestScore = score; bestPos = pos; }
        }
        return bestPos;
    }

    private static double Score(float[][] padded, int natural, int pos, int corrLength, int channels)
    {
        double dot = 0;
        double energy = 1e-9;
        for (var c = 0; c < channels; c++)
        {
            var a = padded[c];
            for (var j = 0; j < corrLength; j++)
            {
                var candidate = a[pos + j];
                dot += a[natural + j] * candidate;
                energy += candidate * candidate;
            }
        }
        return dot / Math.Sqrt(energy);
    }
}
