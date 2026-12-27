using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace UvrNative.App;

/// <summary>Latest GitHub release information, including the optional setup installer asset.</summary>
public sealed record UpdateRelease(string Tag, string PageUrl, string? SetupAssetUrl)
{
    public bool HasInstaller => !string.IsNullOrWhiteSpace(SetupAssetUrl);
}

public static class UpdateService
{
    public static async Task<UpdateRelease?> GetLatestAsync(CancellationToken token = default)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"UVR-Studio-Native/{AppInfo.Version}");

        using var response = await client.GetAsync(AppInfo.ReleasesApi, token);
        if (!response.IsSuccessStatusCode) return null;

        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: token);

        var root = document.RootElement;
        if (!root.TryGetProperty("tag_name", out var tagElement)) return null;
        var tag = tagElement.GetString();
        var pageUrl = root.TryGetProperty("html_url", out var urlElement)
            ? urlElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(pageUrl)) return null;

        string? setupUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            string? fallback = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
                var url = asset.TryGetProperty("browser_download_url", out var assetUrlElement)
                    ? assetUrlElement.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url)) continue;
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
                {
                    setupUrl = url;
                    if (name.Contains(tag, StringComparison.OrdinalIgnoreCase)) break;
                }
                else
                {
                    fallback ??= url;
                }
            }
            setupUrl ??= fallback;
        }

        return new UpdateRelease(tag, pageUrl, setupUrl);
    }

    public static string InstallerPathFor(string tag)
    {
        var clean = tag.TrimStart('v', 'V');
        foreach (var ch in Path.GetInvalidFileNameChars()) clean = clean.Replace(ch, '_');
        return Path.Combine(Path.GetTempPath(), "UVRStudioUpdate", clean, $"UVR-Studio-Setup-{clean}.exe");
    }

    /// <summary>Downloads the release setup installer to the temp update folder.</summary>
    public static async Task<string> DownloadInstallerAsync(UpdateRelease release, IProgress<double>? progress = null,
        CancellationToken token = default)
    {
        if (!release.HasInstaller)
            throw new InvalidOperationException("该版本没有提供 .exe 安装包，请打开发布页面手动下载。");

        var destination = InstallerPathFor(release.Tag);
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        var partPath = destination + ".part";

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"UVR-Studio-Native/{AppInfo.Version}");
        using var response = await client.GetAsync(release.SetupAssetUrl, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        await using (var input = await response.Content.ReadAsStreamAsync(token))
        await using (var output = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), token);
                received += read;
                if (total is > 0)
                    progress?.Report(received * 100.0 / total.Value);
            }
        }

        File.Move(partPath, destination, overwrite: true);
        progress?.Report(100);
        return destination;
    }

    /// <summary>
    /// Starts the downloaded setup in silent update mode targeting <paramref name="targetDir"/>.
    /// The setup waits for this process to exit before replacing files and relaunches the app.
    /// </summary>
    public static Process StartSilentInstaller(string installerPath, string targetDir, bool relaunch = true)
    {
        // Preserve the existing install shape while updating: no new shortcuts/registry entries are created.
        var args = $"--silent --dir \"{targetDir}\" --wait-pid {Environment.ProcessId} --no-shortcuts --no-registry" +
                   (relaunch ? " --relaunch" : "");
        var startInfo = new ProcessStartInfo(installerPath, args)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(installerPath) ?? Path.GetTempPath(),
        };
        return Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动安装程序。");
    }

    /// <summary>Downloads the setup installer and launches it silently; caller should shut the app down afterwards.</summary>
    public static async Task StartInAppUpdateAsync(UpdateRelease release, string targetDir,
        IProgress<double>? progress = null, CancellationToken token = default)
    {
        var installer = await DownloadInstallerAsync(release, progress, token);
        StartSilentInstaller(installer, targetDir);
    }
}
