using Microsoft.ML.OnnxRuntime;
using OwnVocalRemover;
using UvrNative.App;

const string CliVersion = "0.7.0";

if (args.Length == 0)
{
    PrintHelp();
    return 0;
}

SettingsStore.Load();

var command = args[0].ToLowerInvariant();
switch (command)
{
    case "--version":
    case "-v":
    case "version":
        Console.WriteLine($"UVR Studio Native CLI {CliVersion} (UVR6 v{AppInfo.Uvr6Reference} feature reference)");
        return 0;

    case "--help":
    case "-h":
    case "help":
        PrintHelp();
        return 0;

    case "list-models":
        return ListModels(args.Contains("--catalog", StringComparer.OrdinalIgnoreCase));

    case "separate":
        return RunSeparate(args.Skip(1).ToArray());

    case "mix":
        return RunMix(args.Skip(1).ToArray());

    case "stretch":
        return RunStretch(args.Skip(1).ToArray());

    case "pitch":
        return RunPitch(args.Skip(1).ToArray());

    case "--probe":
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Usage: --probe <model.onnx>");
            return 2;
        }
        return Probe(args[1]);
}

// Backwards-compatible positional form: <input> [model] [output]
if (!args[0].StartsWith("-", StringComparison.Ordinal))
{
    var legacy = new List<string> { "--input", args[0] };
    if (args.Length > 1) legacy.AddRange(new[] { "--model", args[1] });
    if (args.Length > 2) legacy.AddRange(new[] { "--output", args[2] });
    return RunSeparate(legacy.ToArray());
}

if (string.Equals(args[0], "--demucs", StringComparison.OrdinalIgnoreCase))
{
    var legacy = new List<string> { "--input", args.Length > 1 ? args[1] : @"E:\UVR5\gui_data\complete_chime.wav", "--demucs" };
    if (args.Length > 2) legacy.AddRange(new[] { "--model", args[2] });
    if (args.Length > 3) legacy.AddRange(new[] { "--output", args[3] });
    return RunSeparate(legacy.ToArray());
}

PrintHelp();
return 2;

static void PrintHelp()
{
    Console.WriteLine($"""
        UVR Studio Native CLI {CliVersion}

        Commands:
          list-models [--catalog]   List installed ONNX models (or the full downloadable catalog)
          separate [options]        Separate one file with a single model or an ensemble
          mix [options]             Manual Ensemble: weighted mix of several audio files
          stretch [options]         Time stretch without changing pitch
          pitch [options]           Pitch shift in semitones (optionally keep duration)
          --probe <model.onnx>      Print ONNX input/output metadata
          --version                 Print version
          --help                    Show this help

        mix options:
          --input <file>            Input file; repeat for every track
          --weight <number>         Weight for the matching --input (default 1)
          --output <file|dir>       Output WAV file or directory

        stretch options:
          --input <file>            Input audio file
          --ratio <0.5-2.0>         Duration ratio (&gt;1 slower/longer, &lt;1 faster/shorter)
          --output <file|dir>       Output WAV file or directory

        pitch options:
          --input <file>            Input audio file
          --semitones <-12..12>     Pitch shift in semitones
          --no-keep-duration        Let duration change with pitch (default keeps duration)
          --output <file|dir>       Output WAV file or directory

        separate options:
          --input <file>            Input WAV / MP3 / FLAC file (required)
          --output <dir>            Output directory (default: Music\UVR Studio)
          --model <name|path>       Model file or catalog name; repeat for Ensemble mode
          --weight <1-10>           Weight for the matching --model (repeat; default 1)
          --demucs                  Use an HTDemucs 4-stem model
          --gpu                     Enable CUDA GPU acceleration
          --chunk <seconds>         Chunk length (default 15)
          --overlap <0-16>          Overlap steps for MDX (default 8)
          --vocals-only             Keep only vocals output
          --instrumental-only       Keep only instrumental output

        Examples:
          list-models
          separate --input song.wav --model "Kim Vocal 2" --output out
          separate --input song.wav --model "Kim Vocal 2" --weight 2 --model "UVR-MDX-NET Voc FT" --weight 1 --output out
        """);
}

static int ListModels(bool includeCatalog)
{
    var installed = ModelLocator.FindAll();
    Console.WriteLine($"Model directory: {ModelLocator.DownloadDir}");
    Console.WriteLine($"Installed ONNX models: {installed.Count}");
    foreach (var file in installed)
    {
        var name = ModelCatalog.DisplayNameForFile(file);
        var category = ModelCatalog.CategoryOf(file) switch
        {
            "htdemucs" => "HTDemucs 4-stem",
            "mdx-inst" => "MDX-Net instrumental",
            _ => "MDX-Net vocals",
        };
        var size = new FileInfo(file).Length / 1024.0 / 1024.0;
        Console.WriteLine($"  {name}  [{category}, {size:F1} MB]");
        Console.WriteLine($"    {file}");
    }

    if (includeCatalog)
    {
        Console.WriteLine();
        Console.WriteLine($"Downloadable catalog ({ModelCatalog.Models.Count} models):");
        foreach (var info in ModelCatalog.Models)
        {
            var isInstalled = ModelLocator.Find(info.FileName) != null;
            Console.WriteLine($"  [{(isInstalled ? "x" : " ")}] {info.Name}  ({info.FileName})");
            Console.WriteLine($"      {info.Description}");
        }
    }
    else
    {
        Console.WriteLine();
        Console.WriteLine($"Catalog: {ModelCatalog.Models.Count} models (run 'list-models --catalog' to see them)");
    }
    return 0;
}

static int Probe(string modelPath)
{
    var probePath = Path.GetFullPath(modelPath);
    if (!File.Exists(probePath))
    {
        Console.Error.WriteLine($"Model not found: {probePath}");
        return 3;
    }
    Console.WriteLine($"Probing {probePath} ({new FileInfo(probePath).Length} bytes)");
    var opts = new SessionOptions();
    opts.AppendExecutionProvider_CPU();
    using var session = new InferenceSession(probePath, opts);
    Console.WriteLine("Inputs:");
    foreach (var inputMeta in session.InputMetadata)
        Console.WriteLine($"  {inputMeta.Key}: [{string.Join(", ", inputMeta.Value.Dimensions)}] {inputMeta.Value.ElementType}");
    Console.WriteLine("Outputs:");
    foreach (var outputMeta in session.OutputMetadata)
        Console.WriteLine($"  {outputMeta.Key}: [{string.Join(", ", outputMeta.Value.Dimensions)}] {outputMeta.Value.ElementType}");
    return 0;
}

static int RunSeparate(string[] args)
{
    string? input = null;
    string? output = null;
    var modelSpecs = new List<string>();
    var weights = new List<int>();
    var demucsFlag = false;
    var gpu = false;
    var vocalsOnly = false;
    var instrumentalOnly = false;
    var chunk = 15;
    var overlap = 8;

    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i].ToLowerInvariant())
        {
            case "--input":
            case "-i":
                if (i + 1 >= args.Length) return MissingValue("--input");
                input = args[++i];
                break;
            case "--output":
            case "-o":
                if (i + 1 >= args.Length) return MissingValue("--output");
                output = args[++i];
                break;
            case "--model":
            case "-m":
                if (i + 1 >= args.Length) return MissingValue("--model");
                modelSpecs.Add(args[++i]);
                break;
            case "--weight":
            case "-w":
                if (i + 1 >= args.Length) return MissingValue("--weight");
                if (!int.TryParse(args[++i], out var w)) { Console.Error.WriteLine("Invalid --weight value."); return 2; }
                weights.Add(Math.Clamp(w, 1, 10));
                break;
            case "--gpu":
                gpu = true;
                break;
            case "--demucs":
                demucsFlag = true;
                break;
            case "--vocals-only":
                vocalsOnly = true;
                break;
            case "--instrumental-only":
                instrumentalOnly = true;
                break;
            case "--chunk":
                if (i + 1 >= args.Length) return MissingValue("--chunk");
                if (!int.TryParse(args[++i], out chunk) || chunk < 0) { Console.Error.WriteLine("Invalid --chunk value."); return 2; }
                break;
            case "--overlap":
                if (i + 1 >= args.Length) return MissingValue("--overlap");
                if (!int.TryParse(args[++i], out overlap)) { Console.Error.WriteLine("Invalid --overlap value."); return 2; }
                overlap = Math.Clamp(overlap, 0, 16);
                break;
            default:
                Console.Error.WriteLine($"Unknown option: {args[i]}");
                return 2;
        }
    }

    if (string.IsNullOrWhiteSpace(input))
    {
        Console.Error.WriteLine("Missing --input <file>.");
        return 2;
    }
    input = Path.GetFullPath(input);
    if (!File.Exists(input))
    {
        Console.Error.WriteLine($"Input not found: {input}");
        return 2;
    }
    var ext = Path.GetExtension(input).ToLowerInvariant();
    if (ext is not (".wav" or ".mp3" or ".flac"))
    {
        Console.Error.WriteLine("Supported input formats: WAV, MP3, FLAC.");
        return 2;
    }

    output ??= SettingsStore.Current.OutputDirectory;
    output = Path.GetFullPath(output);
    Directory.CreateDirectory(output);

    // Resolve models.
    var resolved = new List<(string Name, string Path)>();
    foreach (var spec in modelSpecs)
    {
        var path = ResolveModel(spec);
        if (path == null)
        {
            Console.Error.WriteLine($"Model not found or not installed: {spec}");
            Console.Error.WriteLine("Run 'list-models' to see installed models.");
            return 3;
        }
        resolved.Add((ModelCatalog.DisplayNameForFile(path), path));
    }

    if (resolved.Count == 0)
    {
        var installed = ModelLocator.FindAll();
        string? fallback = null;
        if (demucsFlag)
            fallback = installed.FirstOrDefault(f => ModelCatalog.IsDemucs(f));
        else
            fallback = installed.FirstOrDefault(f => !ModelCatalog.IsDemucs(f) &&
                           Path.GetFileName(f).Contains("Kim_Vocal", StringComparison.OrdinalIgnoreCase))
                       ?? installed.FirstOrDefault(f => !ModelCatalog.IsDemucs(f));
        if (fallback == null)
        {
            Console.Error.WriteLine("No installed model available. Run the app's Download Center or pass --model <path>.");
            return 3;
        }
        resolved.Add((ModelCatalog.DisplayNameForFile(fallback), fallback));
    }

    var anyDemucs = resolved.Any(r => ModelCatalog.IsDemucs(r.Path));
    if (anyDemucs && resolved.Count > 1)
    {
        Console.Error.WriteLine("Ensemble mode currently supports MDX-Net models only (not HTDemucs).");
        return 2;
    }
    if (anyDemucs && (vocalsOnly || instrumentalOnly))
        Console.WriteLine("Note: --vocals-only/--instrumental-only are not applied to HTDemucs 4-stem output.");

    Console.WriteLine($"Input:  {input}");
    Console.WriteLine($"Output: {output}");
    if (resolved.Count == 1)
    {
        Console.WriteLine($"Model:  {resolved[0].Name} ({resolved[0].Path})");
    }
    else
    {
        Console.WriteLine("Ensemble models:");
        for (var i = 0; i < resolved.Count; i++)
        {
            var w = i < weights.Count ? weights[i] : 1;
            Console.WriteLine($"  {resolved[i].Name} ×{w} ({resolved[i].Path})");
        }
        Console.WriteLine("Ensemble merges outputs by weighted average.");
    }

    var lastPrinted = -10.0;
    void Report(double percent, string status)
    {
        if (percent < 0) percent = 0;
        if (percent >= 100 || percent - lastPrinted >= 5)
        {
            lastPrinted = percent;
            Console.WriteLine($"[{percent,6:F1}%] {status}");
        }
    }

    try
    {
        if (anyDemucs)
        {
            var options = new HTDemucsSeparationOptions
            {
                ModelPath = resolved[0].Path,
                OutputDirectory = output,
                EnableGPU = gpu,
                ChunkSizeSeconds = chunk,
                OverlapFactor = Math.Clamp(overlap / 16f * 0.5f, 0f, 0.5f),
                TargetStems = HTDemucsStem.All,
            };
            using var separator = new HTDemucsAudioSeparator(options);
            separator.ProgressChanged += (_, p) => Report(p.OverallProgress, p.Status);
            separator.Initialize();
            var result = separator.Separate(input);
            foreach (var stem in result.StemPaths)
                Console.WriteLine($"{stem.Key}: {stem.Value}");
            return 0;
        }

        if (resolved.Count >= 2)
        {
            var options = new MultiModelSeparationOptions
            {
                Models = resolved.Select((r, i) => new MultiModelInfo
                {
                    Name = r.Name,
                    ModelPath = r.Path,
                    Weight = i < weights.Count ? weights[i] : 1,
                    OutputType = ModelCatalog.IsInstrumental(r.Path) ? ModelOutputType.Instrumental : ModelOutputType.Vocals,
                }).ToList(),
                OutputDirectory = output,
                EnableGPU = gpu,
                ChunkSizeSeconds = chunk,
                Margin = (int)Math.Round(overlap * 44100.0 / 8.0),
            };
            using var separator = new MultiModelAudioSeparator(options);
            separator.ProgressChanged += (_, p) => Report(p.OverallProgress, $"{p.CurrentModelName}: {p.Status}");
            separator.Initialize();
            var result = separator.Separate(input);
            var vocalsPath = result.VocalsPath;
            var instrumentalPath = result.InstrumentalPath;
            if (vocalsOnly && !instrumentalOnly)
            {
                TryDelete(instrumentalPath);
                instrumentalPath = "";
            }
            else if (instrumentalOnly && !vocalsOnly)
            {
                TryDelete(vocalsPath);
                vocalsPath = "";
            }
            Console.WriteLine($"Vocals:        {vocalsPath}");
            Console.WriteLine($"Instrumental:  {instrumentalPath}");
            Console.WriteLine($"Models used:   {result.ModelsProcessed}");
            return 0;
        }

        var model = resolved[0];
        if (ModelCatalog.IsBSRoformer(model.Path))
        {
            using var bs = new BSRoformerSeparator(model.Path, gpu);
            Console.WriteLine("Using native BS-Roformer ONNX pipeline (C# STFT/iSTFT + ONNX transformer)...");
            var bsResult = bs.Separate(input, output, new Progress<double>(p => Report(p, "BS-Roformer native inference")),
                CancellationToken.None);
            var stems = bsResult.Stems.ToList();
            if (vocalsOnly && !instrumentalOnly && stems.Any(s => s.Role == "vocals") && stems.Any(s => s.Role == "instrumental"))
            {
                foreach (var s in stems.Where(s => s.Role != "vocals")) TryDelete(s.Path);
                stems = stems.Where(s => s.Role == "vocals").ToList();
            }
            else if (instrumentalOnly && !vocalsOnly && stems.Any(s => s.Role == "vocals") && stems.Any(s => s.Role == "instrumental"))
            {
                foreach (var s in stems.Where(s => s.Role != "instrumental")) TryDelete(s.Path);
                stems = stems.Where(s => s.Role == "instrumental").ToList();
            }
            if (!string.IsNullOrWhiteSpace(bsResult.VocalsPath))
                Console.WriteLine($"Vocals:        {stems.FirstOrDefault(s => s.Role == "vocals")?.Path ?? ""}");
            if (!string.IsNullOrWhiteSpace(bsResult.InstrumentalPath))
                Console.WriteLine($"Instrumental:  {stems.FirstOrDefault(s => s.Role == "instrumental")?.Path ?? ""}");
            foreach (var stem in stems.Where(s => s.Role is not "vocals" and not "instrumental"))
                Console.WriteLine($"{stem.Role}: {stem.Path}");
            return 0;
        }

        var options2 = new SimpleSeparationOptions
        {
            ModelPath = model.Path,
            OutputDirectory = output,
            EnableGPU = gpu,
            DisableNoiseReduction = false,
            ChunkSizeSeconds = chunk,
            Margin = (int)Math.Round(overlap * 44100.0 / 8.0),
        };
        using var service = new SimpleAudioSeparationService(options2);
        service.ProgressChanged += (_, p) => Report(p.OverallProgress, p.Status);
        service.Initialize();
        var separation = service.Separate(input);
        LogSwapFix(model.Path, separation);
        if (vocalsOnly && !instrumentalOnly)
        {
            TryDelete(separation.InstrumentalPath);
            separation.InstrumentalPath = "";
        }
        else if (instrumentalOnly && !vocalsOnly)
        {
            TryDelete(separation.VocalsPath);
            separation.VocalsPath = "";
        }
        Console.WriteLine($"Vocals:        {separation.VocalsPath}");
        Console.WriteLine($"Instrumental:  {separation.InstrumentalPath}");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("Separation failed: " + ex.Message);
        return 1;
    }
}

static int RunMix(string[] args)
{
    var inputs = new List<string>();
    var weights = new List<double>();
    string? output = null;
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i].ToLowerInvariant())
        {
            case "--input":
            case "-i":
                if (i + 1 >= args.Length) return MissingValue("--input");
                inputs.Add(args[++i]);
                break;
            case "--weight":
            case "-w":
                if (i + 1 >= args.Length) return MissingValue("--weight");
                if (!double.TryParse(args[++i], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var w) || w <= 0)
                {
                    Console.Error.WriteLine("Invalid --weight value.");
                    return 2;
                }
                weights.Add(w);
                break;
            case "--output":
            case "-o":
                if (i + 1 >= args.Length) return MissingValue("--output");
                output = args[++i];
                break;
            default:
                Console.Error.WriteLine($"Unknown option: {args[i]}");
                return 2;
        }
    }
    if (inputs.Count == 0)
    {
        Console.Error.WriteLine("mix needs at least one --input <file>.");
        return 2;
    }

    try
    {
        var buffers = new List<(AudioBuffer Buffer, double Weight)>();
        for (var i = 0; i < inputs.Count; i++)
        {
            var path = Path.GetFullPath(inputs[i]);
            if (!File.Exists(path))
            {
                Console.Error.WriteLine($"Input not found: {path}");
                return 2;
            }
            var weight = i < weights.Count ? weights[i] : 1.0;
            Console.WriteLine($"Loading {path} (weight {weight:0.##})...");
            buffers.Add((AudioToolkit.Read(path), weight));
        }
        var mixed = AudioToolkit.Mix(buffers);
        var outputPath = ResolveOutputFile(output, inputs[0], "_ensemble");
        AudioToolkit.WriteWav16(outputPath, mixed);
        Console.WriteLine($"Output: {outputPath}");
        Console.WriteLine($"Duration: {mixed.Length / (double)mixed.SampleRate:F2}s, {mixed.SampleRate} Hz, {mixed.ChannelCount} ch");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("Mix failed: " + ex.Message);
        return 1;
    }
}

static int RunStretch(string[] args)
{
    string? input = null;
    string? output = null;
    double ratio = 1.0;
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i].ToLowerInvariant())
        {
            case "--input":
            case "-i":
                if (i + 1 >= args.Length) return MissingValue("--input");
                input = args[++i];
                break;
            case "--ratio":
            case "-r":
                if (i + 1 >= args.Length) return MissingValue("--ratio");
                if (!double.TryParse(args[++i], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out ratio))
                {
                    Console.Error.WriteLine("Invalid --ratio value.");
                    return 2;
                }
                break;
            case "--output":
            case "-o":
                if (i + 1 >= args.Length) return MissingValue("--output");
                output = args[++i];
                break;
            default:
                Console.Error.WriteLine($"Unknown option: {args[i]}");
                return 2;
        }
    }
    if (string.IsNullOrWhiteSpace(input))
    {
        Console.Error.WriteLine("stretch needs --input <file>.");
        return 2;
    }
    ratio = Math.Clamp(ratio, 0.5, 2.0);
    try
    {
        var path = Path.GetFullPath(input);
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"Input not found: {path}");
            return 2;
        }
        Console.WriteLine($"Loading {path}...");
        var audio = AudioToolkit.Read(path);
        var result = AudioToolkit.TimeStretch(audio, ratio);
        var outputPath = ResolveOutputFile(output, input, $"_stretched_{ratio.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}x");
        AudioToolkit.WriteWav16(outputPath, result);
        Console.WriteLine($"Output: {outputPath}");
        Console.WriteLine($"Duration: {result.Length / (double)result.SampleRate:F2}s, {result.SampleRate} Hz, {result.ChannelCount} ch");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("Stretch failed: " + ex.Message);
        return 1;
    }
}

static int RunPitch(string[] args)
{
    string? input = null;
    string? output = null;
    double semitones = 0;
    var keepDuration = true;
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i].ToLowerInvariant())
        {
            case "--input":
            case "-i":
                if (i + 1 >= args.Length) return MissingValue("--input");
                input = args[++i];
                break;
            case "--semitones":
            case "-s":
                if (i + 1 >= args.Length) return MissingValue("--semitones");
                if (!double.TryParse(args[++i], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out semitones))
                {
                    Console.Error.WriteLine("Invalid --semitones value.");
                    return 2;
                }
                break;
            case "--no-keep-duration":
                keepDuration = false;
                break;
            case "--output":
            case "-o":
                if (i + 1 >= args.Length) return MissingValue("--output");
                output = args[++i];
                break;
            default:
                Console.Error.WriteLine($"Unknown option: {args[i]}");
                return 2;
        }
    }
    if (string.IsNullOrWhiteSpace(input))
    {
        Console.Error.WriteLine("pitch needs --input <file>.");
        return 2;
    }
    semitones = Math.Clamp(semitones, -12.0, 12.0);
    try
    {
        var path = Path.GetFullPath(input);
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"Input not found: {path}");
            return 2;
        }
        Console.WriteLine($"Loading {path}...");
        var audio = AudioToolkit.Read(path);
        var result = AudioToolkit.PitchShift(audio, semitones, keepDuration);
        var sign = semitones >= 0 ? "+up" : "-down";
        var st = Math.Abs(semitones).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var outputPath = ResolveOutputFile(output, input, $"_pitch_{sign}{st}st");
        AudioToolkit.WriteWav16(outputPath, result);
        Console.WriteLine($"Output: {outputPath}");
        Console.WriteLine($"Duration: {result.Length / (double)result.SampleRate:F2}s, {result.SampleRate} Hz, {result.ChannelCount} ch");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("Pitch failed: " + ex.Message);
        return 1;
    }
}

static string ResolveOutputFile(string? output, string firstInput, string suffix)
{
    var defaultDir = SettingsStore.Current.OutputDirectory;
    if (string.IsNullOrWhiteSpace(output))
    {
        return AudioToolkit.UniqueOutputPath(defaultDir, Path.GetFileNameWithoutExtension(firstInput) + suffix);
    }
    var full = Path.GetFullPath(output);
    if (full.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(full))
    {
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        return full;
    }
    return AudioToolkit.UniqueOutputPath(full, Path.GetFileNameWithoutExtension(firstInput) + suffix);
}

static string? ResolveModel(string spec)
{
    if (File.Exists(spec)) return Path.GetFullPath(spec);
    var direct = ModelLocator.Find(spec) ?? ModelLocator.Find(spec + ".onnx")
                 ?? ModelLocator.Find(spec + ".ONNX");
    if (direct != null) return direct;

    var candidates = ModelLocator.FindAll();
    var match = candidates.FirstOrDefault(f =>
        ModelCatalog.DisplayNameForFile(f).Equals(spec, StringComparison.OrdinalIgnoreCase) ||
        Path.GetFileNameWithoutExtension(f).Equals(spec, StringComparison.OrdinalIgnoreCase));
    if (match != null) return match;

    match = candidates.FirstOrDefault(f =>
        ModelCatalog.DisplayNameForFile(f).Contains(spec, StringComparison.OrdinalIgnoreCase) ||
        Path.GetFileNameWithoutExtension(f).Contains(spec, StringComparison.OrdinalIgnoreCase));
    return match;
}

static void LogSwapFix(string modelPath, SimpleSeparationResult result)
{
    // Match the desktop app's correction for the library's filename-based stem heuristic.
    var modelBase = Path.GetFileNameWithoutExtension(modelPath);
    var outputInVocals = string.Compare(modelBase, "DEFAULT", StringComparison.OrdinalIgnoreCase) >= 0;
    var vocalsInVocalsFile = ModelCatalog.IsInstrumental(modelPath) ? !outputInVocals : outputInVocals;
    if (!vocalsInVocalsFile)
    {
        TrySwap(result.VocalsPath, result.InstrumentalPath);
    }
}

static void TrySwap(string a, string b)
{
    try
    {
        if (!File.Exists(a) || !File.Exists(b)) return;
        var temp = a + ".swap";
        File.Move(a, temp, overwrite: true);
        File.Move(b, a, overwrite: true);
        File.Move(temp, b, overwrite: true);
    }
    catch
    {
        // best effort
    }
}

static void TryDelete(string? path)
{
    try
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path);
    }
    catch
    {
        // best effort
    }
}

static int MissingValue(string option)
{
    Console.Error.WriteLine($"Missing value for {option}.");
    return 2;
}
