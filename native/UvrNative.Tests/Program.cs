using UvrNative.App;

var failures = new List<string>();

void Check(bool condition, string name)
{
    if (condition)
    {
        Console.WriteLine($"PASS  {name}");
    }
    else
    {
        Console.WriteLine($"FAIL  {name}");
        failures.Add(name);
    }
}

// --- Settings schema ---
Check(SettingsSchema.Pages.Count >= 14, "settings pages >= 14");
Check(SettingsSchema.FieldsByKey.Count >= 200, "settings fields >= 200");
Check(SettingsSchema.GetDefault("save_format")?.ToString() == "WAV", "default save_format is WAV");
Check(SettingsSchema.GetDefault("model_sample_mode_duration") is double sd && Math.Abs(sd - 30) < 1e-6, "default sample duration 30s");
Check(SettingsSchema.GetDefault("time_stretch_rate") is double rate && Math.Abs(rate - 0.75) < 1e-6, "default time stretch rate 0.75");
Check(SettingsSchema.GetDefault("pitch_rate") is double pitch && Math.Abs(pitch - 2.0) < 1e-6, "default pitch rate 2.0");
Check(SettingsSchema.HiddenDefaults.ContainsKey("chosen_audio_tool"), "hidden default chosen_audio_tool");
Check(SettingsSchema.IsLightTheme("UVR Light") && !SettingsSchema.IsLightTheme("UVR Dark"), "theme family detection");

// --- Model catalog ---
var models = ModelCatalog.Models;
Check(models.Count >= 180, $"catalog has >= 180 models (actual {models.Count})");
var supported = models.Where(m => m.SupportedByNative).ToList();
Check(supported.Count == 33, $"native supported models == 33 (actual {supported.Count})");
Check(models.Any(m => m.Family == "BS-Roformer" && m.SupportedByNative), "native BS-Roformer entry is supported");
var bs1297 = models.FirstOrDefault(m => m.Family == "BS-Roformer" &&
    m.FileName.Equals("bs_roformer_1297_core.onnx", StringComparison.OrdinalIgnoreCase));
Check(bs1297 is { SupportedByNative: true }, "official BS-Roformer-Viperx-1297 maps to native ONNX");
Check(models.Any(m => m.Family == "BS-Roformer" && m.Name.Contains("1296") && !m.SupportedByNative),
    "unexported BS-Roformer models stay unsupported");
Check(models.Any(m => m.Family == "VR"), "catalog contains VR family");
Check(models.Any(m => m.Family == "MDX-Net"), "catalog contains MDX-Net family");
Check(models.Any(m => m.Family == "BS-Roformer"), "catalog contains BS-Roformer family");
Check(models.Any(m => m.Family == "Demucs"), "catalog contains Demucs family");
var kim = ModelCatalog.FindByFileName("Kim_Vocal_2.onnx");
Check(kim is { SupportedByNative: true }, "Kim_Vocal_2.onnx is native supported");
Check(models.Any(m => !m.SupportedByNative && !string.IsNullOrWhiteSpace(m.UnsupportedReason)),
    "unsupported models explain why");
Check(models.Any(m => m.Family == "VR" && !m.SupportedByNative), "VR model marked unsupported");

// --- Settings defaults fill every schema key ---
SettingsStore.Load();
SettingsStore.EnsureDefaults();
foreach (var key in SettingsSchema.FieldsByKey.Keys)
{
    if (!SettingsStore.Current.Values.ContainsKey(key))
        failures.Add($"missing settings key after EnsureDefaults: {key}");
}
Check(SettingsSchema.FieldsByKey.Keys.All(k => SettingsStore.Current.Values.ContainsKey(k)),
    "all schema keys exist in settings store");

// --- Audio toolkit DSP ---
var sampleRate = 44100;
var seconds = 1;
var frames = sampleRate * seconds;
var input = new AudioBuffer(new[]
{
    Enumerable.Range(0, frames).Select(i => (float)(0.25 * Math.Sin(2 * Math.PI * 440 * i / sampleRate))).ToArray(),
    Enumerable.Range(0, frames).Select(i => (float)(0.25 * Math.Sin(2 * Math.PI * 440 * i / sampleRate))).ToArray(),
}, sampleRate);

var stretched = AudioToolkit.TimeStretch(input, 1.5);
Check(Math.Abs(stretched.Length - frames * 1.5) < 1000, $"time stretch 1.5x length (actual {stretched.Length})");
var pitched = AudioToolkit.PitchShift(input, 2.0, keepDuration: true);
Check(Math.Abs(pitched.Length - frames) < 1000, $"pitch +2 with duration kept (actual {pitched.Length})");
var pitchedShort = AudioToolkit.PitchShift(input, 2.0, keepDuration: false);
Check(pitchedShort.Length < frames * 0.95, "pitch +2 without duration is shorter");
var mixed = AudioToolkit.Mix(new[] { (input, 1.0), (input, 1.0) });
Check(Math.Abs(mixed.Length - frames) <= 1, "mix length matches input");
Check(Math.Abs(mixed.Channels[0][1000] - input.Channels[0][1000]) < 1e-3f, "weighted average of identical inputs");

var tempPath = Path.Combine(Path.GetTempPath(), $"uvr_native_test_{Guid.NewGuid():N}.wav");
try
{
    AudioToolkit.WriteWav16(tempPath, input);
    var readBack = AudioToolkit.Read(tempPath);
    Check(readBack.SampleRate == sampleRate && Math.Abs(readBack.Length - frames) <= 1, "WAV write/read roundtrip");
}
finally
{
    if (File.Exists(tempPath)) File.Delete(tempPath);
}

// --- Optional official UVR6 backend probe ---
var cli = Uvr6Backend.FindCliPath();
Console.WriteLine($"INFO  official UVR6 backend: {(cli ?? "not installed")}");
if (cli != null)
{
    var (backendModels, error) = await Uvr6Backend.ListModelsAsync();
    Check(string.IsNullOrWhiteSpace(error), $"UVR6 list-models parses without error ({error})");
    Check(backendModels.All(m => !string.IsNullOrWhiteSpace(m.Name) && !string.IsNullOrWhiteSpace(m.Architecture)),
        "UVR6 list-models returns named models");
}

Console.WriteLine();
Console.WriteLine(failures.Count == 0
    ? "All checks passed."
    : $"{failures.Count} check(s) failed:\n  " + string.Join("\n  ", failures));
return failures.Count == 0 ? 0 : 1;
