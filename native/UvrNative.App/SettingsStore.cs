using System.IO;
using System.Text.Json;

namespace UvrNative.App;

public sealed class AppSettings
{
    public string ModelDirectory { get; set; } = "";
    public string OutputDirectory { get; set; } = "";
}

public static class SettingsStore
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "UVR Studio");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    public static AppSettings Current { get; private set; } = new();

    public static string DefaultModelDirectory => Path.Combine(AppContext.BaseDirectory, "models");

    public static string DefaultOutputDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "UVR Studio");

    public static void Load()
    {
        AppSettings? loaded = null;
        try
        {
            if (File.Exists(SettingsPath))
                loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
        }
        catch
        {
            // Corrupt or unreadable settings: fall back to defaults.
        }

        Current = loaded ?? new AppSettings();
        if (string.IsNullOrWhiteSpace(Current.ModelDirectory))
            Current.ModelDirectory = DefaultModelDirectory;
        if (string.IsNullOrWhiteSpace(Current.OutputDirectory))
            Current.OutputDirectory = DefaultOutputDirectory;

        EnsureDirectory(Current.ModelDirectory, DefaultModelDirectory, dir => Current.ModelDirectory = dir);
        EnsureDirectory(Current.OutputDirectory, DefaultOutputDirectory, dir => Current.OutputDirectory = dir);
    }

    public static void Save()
    {
        Directory.CreateDirectory(SettingsDir);
        var json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, SettingsPath, overwrite: true);
    }

    private static void EnsureDirectory(string path, string fallback, Action<string> assign)
    {
        try
        {
            Directory.CreateDirectory(path);
        }
        catch
        {
            assign(fallback);
            Directory.CreateDirectory(fallback);
        }
    }
}
