using System.Diagnostics;
using System.IO;
using System.Text;

namespace UvrNative.App;

public sealed record Uvr6BackendModel(string Architecture, string Name, string Method);

/// <summary>
/// Optional bridge to the official UVR6 Python engine (UVR_CLI.exe).
/// Used for model architectures that the native ONNX engine does not implement.
/// </summary>
public static class Uvr6Backend
{
    static Uvr6Backend()
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); }
        catch { /* code page 936 is optional; UTF-8 fallback is still usable */ }
    }

    public static string? CliPath => FindCliPath();

    public static bool IsAvailable => !string.IsNullOrWhiteSpace(FindCliPath());

    public static string? FindCliPath()
    {
        var candidates = new List<string>();
        var envCli = Environment.GetEnvironmentVariable("UVR6_CLI");
        if (!string.IsNullOrWhiteSpace(envCli)) candidates.Add(envCli);
        var envHome = Environment.GetEnvironmentVariable("UVR6_HOME");
        if (!string.IsNullOrWhiteSpace(envHome)) candidates.Add(Path.Combine(envHome, "UVR_CLI.exe"));

        var configured = SettingsStore.GetString("uvr6_cli_path", "");
        if (!string.IsNullOrWhiteSpace(configured)) candidates.Add(configured);

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(local))
            candidates.Add(Path.Combine(local, "Programs", "Ultimate Vocal Remover 6", "UVR_CLI.exe"));

        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(pf))
            candidates.Add(Path.Combine(pf, "Ultimate Vocal Remover 6", "UVR_CLI.exe"));
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(pf86))
            candidates.Add(Path.Combine(pf86, "Ultimate Vocal Remover 6", "UVR_CLI.exe"));

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var path = candidate.Trim().Trim('"');
            if (File.Exists(path)) return Path.GetFullPath(path);
        }
        return null;
    }

    public static string? FindGuiPath()
    {
        var cli = FindCliPath();
        if (string.IsNullOrWhiteSpace(cli)) return null;
        var gui = Path.Combine(Path.GetDirectoryName(cli)!, "UVR.exe");
        return File.Exists(gui) ? gui : null;
    }

    public static string? GetModelsDirectorySetting() =>
        SettingsStore.GetString("uvr6_models_dir", "").Trim();

    public static async Task<(List<Uvr6BackendModel> Models, string? Error)> ListModelsAsync(
        CancellationToken cancellationToken = default)
    {
        var cli = FindCliPath();
        if (string.IsNullOrWhiteSpace(cli))
            return (new List<Uvr6BackendModel>(), "未找到官方 UVR6 后端（UVR_CLI.exe）。请先安装官方 UVR6 v6.0.3，或在设置中填写 uvr6_cli_path。");

        var models = new List<Uvr6BackendModel>();
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = cli,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = ConsoleEncoding(),
                StandardErrorEncoding = ConsoleEncoding(),
            };
            var modelsDir = GetModelsDirectorySetting();
            if (!string.IsNullOrWhiteSpace(modelsDir))
            {
                psi.ArgumentList.Add("--models-dir");
                psi.ArgumentList.Add(modelsDir);
            }
            psi.ArgumentList.Add("list-models");

            using var process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 UVR_CLI.exe");
            var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode != 0)
                return (models, string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim());

            string? currentArch = null;
            foreach (var rawLine in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.TrimEnd();
                if (line.StartsWith("  ", StringComparison.Ordinal))
                {
                    var name = line.Trim();
                    var suffix = name.LastIndexOf("  [", StringComparison.Ordinal);
                    if (suffix > 0) name = name[..suffix].Trim();
                    if (currentArch != null && name.Length > 0)
                        models.Add(new Uvr6BackendModel(currentArch, name, MapArchitectureToMethod(currentArch)));
                    continue;
                }
                var heading = line.Trim();
                if (heading.EndsWith("):", StringComparison.Ordinal))
                {
                    var open = heading.LastIndexOf(" (", StringComparison.Ordinal);
                    if (open > 0) heading = heading[..open].Trim();
                    currentArch = heading;
                }
            }
        }
        catch (Exception ex)
        {
            return (models, ex.Message);
        }
        return (models, null);
    }

    public static async Task<int> RunSeparateAsync(
        string cliPath,
        string inputPath,
        string outputDirectory,
        string method,
        string modelName,
        bool useGpu,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = cliPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = ConsoleEncoding(),
            StandardErrorEncoding = ConsoleEncoding(),
        };
        var modelsDir = GetModelsDirectorySetting();
        if (!string.IsNullOrWhiteSpace(modelsDir))
        {
            psi.ArgumentList.Add("--models-dir");
            psi.ArgumentList.Add(modelsDir);
        }
        psi.ArgumentList.Add("separate");
        psi.ArgumentList.Add("--method");
        psi.ArgumentList.Add(method);
        psi.ArgumentList.Add("--model");
        psi.ArgumentList.Add(modelName);
        psi.ArgumentList.Add("--output");
        psi.ArgumentList.Add(outputDirectory);
        psi.ArgumentList.Add("--format");
        psi.ArgumentList.Add("WAV");
        psi.ArgumentList.Add("--defaults");
        if (!useGpu) psi.ArgumentList.Add("--cpu");
        psi.ArgumentList.Add(inputPath);

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("无法启动官方 UVR6 后端");
        var stdoutTask = ReadLinesAsync(process.StandardOutput, onOutputLine, cancellationToken);
        var stderrTask = ReadLinesAsync(process.StandardError, onOutputLine, cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            throw;
        }
        await Task.WhenAll(stdoutTask, stderrTask);
        return process.ExitCode;
    }

    private static async Task ReadLinesAsync(StreamReader reader, Action<string>? onLine, CancellationToken token)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(token);
            if (line == null) break;
            if (!string.IsNullOrWhiteSpace(line)) onLine?.Invoke(line.Trim());
        }
    }

    private static string MapArchitectureToMethod(string arch)
    {
        var value = arch.Trim().ToLowerInvariant();
        if (value.StartsWith("vr")) return "vr";
        if (value.Contains("mdx")) return "mdx";
        if (value.Contains("demucs")) return "demucs";
        return "";
    }

    private static Encoding ConsoleEncoding()
    {
        try { return Encoding.GetEncoding(936); }
        catch { return Encoding.UTF8; }
    }
}
