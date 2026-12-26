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
Check(supported.Count == 67, $"native supported models == 67 (actual {supported.Count})");
var bsFamily = models.Where(m => m.Family == "BS-Roformer").ToList();
Check(bsFamily.Count == 20 && bsFamily.All(m => m.SupportedByNative),
    $"all 20 BS-Roformer family models are native supported (actual {bsFamily.Count(m => m.SupportedByNative)}/{bsFamily.Count})");
foreach (var file in new[]
         {
             "bs_roformer_1297_core.onnx", "bs_roformer_1296_core.onnx", "bs_roformer_1053_core.onnx",
             "bs_roformer_inst_exp_vrl_core.onnx", "bs_roformer_deverb_anvuew_core.onnx",
             "bs_roformer_karaoke_anvuew_core.onnx", "bs_roformer_room_dereverb_core.onnx",
             "bs_roformer_drums_other_core.onnx", "bs_roformer_bowed_strings_core.onnx",
             "bs_roformer_resurrection_core.onnx", "bs_roformer_karaoke_3stem_core.onnx",
             "bs_roformer_hyperace_inst_core.onnx", "bs_roformer_hyperace_v2_inst_core.onnx",
             "bs_roformer_hyperace_v2_vocals_core.onnx", "bs_roformer_large_inst_core.onnx",
             "bs_roformer_polarformer_pretrain_core.onnx", "bs_roformer_polarformer_solo_voice_v2_core.onnx",
             "bs_roformer_polarformer_solo_voice_core.onnx", "bs_roformer_fno_inst_core.onnx",
             "bs_roformer_dereverb_22_5_core.onnx",
         })
{
    Check(models.Any(m => m.SupportedByNative && m.FileName.Equals(file, StringComparison.OrdinalIgnoreCase)),
        $"native BS-Roformer catalog entry: {file}");
}
var melFamily = models.Where(m => m.Family == "Mel-Band Roformer").ToList();
Check(melFamily.Count == 15 && melFamily.All(m => m.SupportedByNative),
    $"all 15 Mel-Band Roformer family models are native supported (actual {melFamily.Count(m => m.SupportedByNative)}/{melFamily.Count})");
foreach (var file in new[]
         {
             "mel_band_roformer_viperx1143_core.onnx", "mel_band_roformer_kim_inst_v1_core.onnx",
             "mel_band_roformer_kim_inst_v2_core.onnx", "mel_band_roformer_kim_duality_v1_core.onnx",
             "mel_band_roformer_kim_duality_v2_core.onnx", "mel_band_roformer_kim_inst_v1e_core.onnx",
             "mel_band_roformer_kim_core.onnx", "mel_band_roformer_karaoke_core.onnx",
             "mel_band_roformer_stereoizer_core.onnx", "mel_band_roformer_deux_core.onnx",
             "mel_band_roformer_voc_fv7_core.onnx", "mel_band_roformer_inst_flowers_v10_core.onnx",
             "mel_band_roformer_small_karaoke_core.onnx", "mel_band_roformer_xlance_denoise_core.onnx",
             "mel_band_roformer_xlance_dereverb_core.onnx",
         })
{
    Check(models.Any(m => m.SupportedByNative && m.FileName.Equals(file, StringComparison.OrdinalIgnoreCase)),
        $"native Mel-Band Roformer catalog entry: {file}");
}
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
