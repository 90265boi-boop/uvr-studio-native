using Microsoft.ML.OnnxRuntime;
using OwnVocalRemover;

if (args.Length >= 2 && args[0] == "--probe")
{
    var probePath = Path.GetFullPath(args[1]);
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

var demucs = args.Length > 0 && args[0] == "--demucs";
var offset = demucs ? 1 : 0;

var input = args.Length > offset
    ? Path.GetFullPath(args[offset])
    : @"E:\UVR5\gui_data\complete_chime.wav";
var defaultModel = demucs
    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "UVR Studio", "models", "htdemucs.onnx")
    : @"E:\UVR5\native\models\Kim_Vocal_2.onnx";
var model = args.Length > offset + 1 ? Path.GetFullPath(args[offset + 1]) : defaultModel;
var output = args.Length > offset + 2
    ? Path.GetFullPath(args[offset + 2])
    : Path.Combine(@"E:\UVR5\native", demucs ? "out-4stem" : "out");

if (!File.Exists(input))
{
    Console.Error.WriteLine($"Input not found: {input}");
    return 2;
}
if (!File.Exists(model))
{
    Console.Error.WriteLine($"Model not found: {model}");
    return 3;
}

Console.WriteLine($"Input:  {input}");
Console.WriteLine($"Model:  {model}");
Console.WriteLine($"Output: {output}");

if (demucs)
{
    var options = new HTDemucsSeparationOptions
    {
        ModelPath = model,
        OutputDirectory = output,
        EnableGPU = false,
        ChunkSizeSeconds = 10,
        OverlapFactor = 0.25f,
        TargetStems = HTDemucsStem.All,
    };
    using var separator = new HTDemucsAudioSeparator(options);
    separator.ProgressChanged += (_, progress) =>
        Console.WriteLine($"[{progress.OverallProgress,6:F1}%] {progress.Status}");
    separator.Initialize();
    Console.WriteLine("HTDemucs initialized; separating...");
    var result = separator.Separate(input);
    foreach (var stem in result.StemPaths)
        Console.WriteLine($"{stem.Key}: {stem.Value}");
    return 0;
}

var simpleOptions = new SimpleSeparationOptions
{
    ModelPath = model,
    OutputDirectory = output,
    EnableGPU = false,
    DisableNoiseReduction = true,
    ChunkSizeSeconds = 15,
    Margin = 44100,
};

using var service = new SimpleAudioSeparationService(simpleOptions);
service.ProgressChanged += (_, progress) =>
    Console.WriteLine($"[{progress.OverallProgress,6:F1}%] {progress.Status}");
service.ProcessingCompleted += (_, result) =>
    Console.WriteLine($"Done in {result.ProcessingTime.TotalSeconds:F1}s");

service.Initialize();
Console.WriteLine("Model initialized; separating...");

var separation = service.Separate(input);
Console.WriteLine($"Vocals:        {separation.VocalsPath}");
Console.WriteLine($"Instrumental:  {separation.InstrumentalPath}");
return 0;
