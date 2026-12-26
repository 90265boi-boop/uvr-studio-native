using System.IO;

namespace UvrNative.App;

public static class ModelLocator
{
    public static string DownloadDir
    {
        get
        {
            var dir = SettingsStore.Current.ModelDirectory;
            if (string.IsNullOrWhiteSpace(dir)) dir = SettingsStore.DefaultModelDirectory;
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static IEnumerable<string> ScanDirs
    {
        get
        {
            var dirs = new List<string>();
            var env = Environment.GetEnvironmentVariable("UVR_MODEL_DIR");
            if (!string.IsNullOrWhiteSpace(env)) dirs.Add(env);

            dirs.Add(DownloadDir);
            if (!string.Equals(DownloadDir, SettingsStore.DefaultModelDirectory, StringComparison.OrdinalIgnoreCase))
                dirs.Add(SettingsStore.DefaultModelDirectory);
            dirs.Add(Path.Combine(AppContext.BaseDirectory, "models"));

            var current = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 8 && current != null; i++, current = current.Parent)
            {
                dirs.Add(Path.Combine(current.FullName, "native", "models"));
                dirs.Add(Path.Combine(current.FullName, "models", "MDX_Net_Models"));
            }

            return dirs.Distinct(StringComparer.OrdinalIgnoreCase);
        }
    }

    public static List<string> FindAll()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var dir in ScanDirs)
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.GetFiles(dir, "*.onnx", SearchOption.TopDirectoryOnly))
            {
                if (seen.Add(Path.GetFileName(file))) result.Add(file);
            }
        }
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    public static string? Find(string fileName)
    {
        foreach (var dir in ScanDirs)
        {
            var path = Path.Combine(dir, fileName);
            if (File.Exists(path)) return path;
        }
        return null;
    }
}
