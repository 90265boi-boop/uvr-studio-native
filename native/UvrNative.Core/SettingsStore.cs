using System.Globalization;
using System.IO;
using System.Text.Json;

namespace UvrNative.App;

public sealed class AppSettings
{
    public string ModelDirectory { get; set; } = "";
    public string OutputDirectory { get; set; } = "";

    /// <summary>All UVR6-style settings keys (save_format, is_gpu_conversion, ...).</summary>
    public Dictionary<string, JsonElement> Values { get; set; } = new();
}

public static class SettingsStore
{
    // Portable: keep settings next to the executable, like the model folder.
    private static readonly string SettingsDir = AppContext.BaseDirectory;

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
        Current.Values ??= new Dictionary<string, JsonElement>();
        EnsureDefaults();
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

    public static void EnsureDefaults()
    {
        foreach (var pair in SettingsSchema.HiddenDefaults)
        {
            if (!Current.Values.ContainsKey(pair.Key))
                Current.Values[pair.Key] = JsonSerializer.SerializeToElement(pair.Value);
        }
        foreach (var pair in SettingsSchema.FieldsByKey)
        {
            if (!Current.Values.ContainsKey(pair.Key) && pair.Value.Default != null)
                Current.Values[pair.Key] = JsonSerializer.SerializeToElement(pair.Value.Default);
        }
    }

    public static void ResetKey(string key)
    {
        var value = SettingsSchema.GetDefault(key);
        if (value != null)
            Current.Values[key] = JsonSerializer.SerializeToElement(value);
        else if (key == "lastDir")
            Current.Values[key] = JsonSerializer.SerializeToElement<object?>(null);
        else
            Current.Values.Remove(key);
    }

    public static void ResetAll()
    {
        Current.Values.Clear();
        EnsureDefaults();
        Save();
    }

    public static T Get<T>(string key, T fallback)
    {
        if (!Current.Values.TryGetValue(key, out var element)) return fallback;
        try
        {
            if (typeof(T) == typeof(bool))
            {
                var value = element.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.String => bool.TryParse(element.GetString(), out var b) && b,
                    JsonValueKind.Number => element.TryGetDouble(out var d) && Math.Abs(d) > double.Epsilon,
                    _ => false,
                };
                return (T)(object)value;
            }
            if (typeof(T) == typeof(string))
            {
                return (T)(object)(element.ValueKind switch
                {
                    JsonValueKind.String => element.GetString() ?? "",
                    JsonValueKind.Null => "",
                    _ => element.ToString(),
                });
            }
            if (typeof(T) == typeof(double))
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var d)) return (T)(object)d;
                if (element.ValueKind == JsonValueKind.String &&
                    double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                    return (T)(object)d;
                return fallback;
            }
            if (typeof(T) == typeof(int))
            {
                if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var i)) return (T)(object)i;
                if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var d2)) return (T)(object)(int)Math.Round(d2);
                if (element.ValueKind == JsonValueKind.String &&
                    double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d3))
                    return (T)(object)(int)Math.Round(d3);
                return fallback;
            }
        }
        catch
        {
            // fall back below
        }
        return fallback;
    }

    public static bool GetBool(string key, bool fallback = false) => Get(key, fallback);
    public static string GetString(string key, string fallback = "") => Get(key, fallback);
    public static double GetDouble(string key, double fallback = 0) => Get(key, fallback);
    public static int GetInt(string key, int fallback = 0) => Get(key, fallback);

    public static void SetValue(string key, object? value)
    {
        if (value == null)
            Current.Values.Remove(key);
        else
            Current.Values[key] = JsonSerializer.SerializeToElement(value);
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
