using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace UvrStudio.Setup;

public static class InstallerCore
{
    public const string AppName = "UVR Studio";
    public const string ExeName = "UVR Studio.exe";
    public const string UninstallerName = "Uninstall UVR Studio.exe";
    private const string PayloadResource = "UvrStudio.Setup.payload.zip";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\UVRStudioNative";

    public static string Version =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    public static string DefaultTargetDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "UVR Studio");

    public static string? GetArg(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }

    public static bool HasFlag(string[] args, string flag) =>
        args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));

    /// <summary>Entry point for silent install and silent uninstall. Returns process exit code.</summary>
    public static int RunCommandLine(string[] args, bool silent)
    {
        try
        {
            if (HasFlag(args, "--uninstall"))
            {
                var dir = GetArg(args, "--dir") ?? ReadInstallLocation() ?? DefaultTargetDir;
                Uninstall(dir, silent: true);
                return 0;
            }

            var target = GetArg(args, "--dir") ?? ReadInstallLocation() ?? DefaultTargetDir;
            if (int.TryParse(GetArg(args, "--wait-pid"), out var pid) && pid > 0)
                WaitForProcessExit(pid);

            Install(target,
                desktopShortcut: true,
                createShortcuts: !HasFlag(args, "--no-shortcuts"),
                createRegistry: !HasFlag(args, "--no-registry"),
                progress: null);
            if (silent && HasFlag(args, "--relaunch"))
            {
                var exe = Path.Combine(Path.GetFullPath(target), ExeName);
                if (File.Exists(exe))
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (!silent)
                System.Windows.MessageBox.Show(ex.Message, AppName + " 安装程序",
                    System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            return 1;
        }
    }

    public static void WaitForProcessExit(int pid)
    {
        try
        {
            var process = Process.GetProcessById(pid);
            if (!process.WaitForExit(60000))
            {
                process.CloseMainWindow();
                if (!process.WaitForExit(5000)) process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        catch (ArgumentException)
        {
            // already exited
        }
    }

    public static void Install(string targetDir, bool desktopShortcut, bool createShortcuts, bool createRegistry,
        IProgress<(int Percent, string Status)>? progress)
    {
        targetDir = Path.GetFullPath(targetDir);
        Directory.CreateDirectory(targetDir);

        progress?.Report((3, "正在准备安装目录…"));
        ExtractPayload(targetDir, progress);

        var exePath = Path.Combine(targetDir, ExeName);
        if (!File.Exists(exePath))
            throw new InvalidOperationException("解压后未找到 " + ExeName);

        EnsureUninstallerCopy(targetDir);

        if (createShortcuts)
        {
            progress?.Report((88, "正在创建快捷方式…"));
            CreateShortcuts(targetDir, exePath, desktopShortcut);
        }

        if (createRegistry)
        {
            progress?.Report((94, "正在写入卸载信息…"));
            RegisterUninstall(targetDir, exePath);
        }

        progress?.Report((100, "安装完成"));
    }

    private static void ExtractPayload(string targetDir, IProgress<(int Percent, string Status)>? progress)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResource)
                           ?? throw new InvalidOperationException("安装包缺少内嵌载荷（payload.zip）。");
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var root = Path.GetFullPath(targetDir) + Path.DirectorySeparatorChar;
        var total = Math.Max(1, archive.Entries.Count);
        var index = 0;
        foreach (var entry in archive.Entries)
        {
            index++;
            var destination = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                !destination.Equals(Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("安装包包含非法路径：" + entry.FullName);
            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
            progress?.Report((5 + (int)(75.0 * index / total), "正在安装程序文件…"));
        }
    }

    private static void EnsureUninstallerCopy(string targetDir)
    {
        var self = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(self)) return;
        var copy = Path.Combine(targetDir, UninstallerName);
        if (string.Equals(Path.GetFullPath(self), Path.GetFullPath(copy), StringComparison.OrdinalIgnoreCase)) return;
        if (string.Equals(Path.GetPathRoot(self), Path.GetPathRoot(copy), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, copy, overwrite: true);
    }

    private static void CreateShortcuts(string targetDir, string exePath, bool desktopShortcut)
    {
        var startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
        CreateShortcut(startMenu, exePath, targetDir, AppName);
        if (desktopShortcut)
        {
            var desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
            CreateShortcut(desktop, exePath, targetDir, AppName);
        }
    }

    private static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string description)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null) return;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(lnkPath);
        shortcut.TargetPath = targetPath;
        shortcut.WorkingDirectory = workingDir;
        shortcut.IconLocation = targetPath + ",0";
        shortcut.Description = description;
        shortcut.Save();
    }

    private static void RegisterUninstall(string targetDir, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey, writable: true)
                        ?? throw new InvalidOperationException("无法写入卸载注册表项。");
        var uninstaller = Path.Combine(targetDir, UninstallerName);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "UVR Studio Native");
        key.SetValue("InstallLocation", targetDir);
        key.SetValue("DisplayIcon", exePath + ",0");
        key.SetValue("UninstallString", $"\"{uninstaller}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{uninstaller}\" --uninstall --silent");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public static string? ReadInstallLocation()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return key?.GetValue("InstallLocation") as string;
        }
        catch
        {
            return null;
        }
    }

    public static void DeleteShortcuts()
    {
        var startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");
        var desktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
        TryDelete(startMenu);
        TryDelete(desktop);
    }

    public static void Uninstall(string targetDir, bool silent = false)
    {
        targetDir = Path.GetFullPath(targetDir);
        DeleteShortcuts();
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); } catch { /* best effort */ }

        if (!Directory.Exists(targetDir)) return;

        var self = Environment.ProcessPath;
        var runningInside = !string.IsNullOrWhiteSpace(self) &&
                            Path.GetFullPath(self).StartsWith(targetDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        if (!runningInside)
        {
            Directory.Delete(targetDir, recursive: true);
            return;
        }

        // The uninstaller lives inside the install folder: remove everything else, then schedule self + folder deletion.
        var selfFull = Path.GetFullPath(self!);
        foreach (var entry in Directory.EnumerateFileSystemEntries(targetDir))
        {
            if (string.Equals(Path.GetFullPath(entry), selfFull, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
                else File.Delete(entry);
            }
            catch
            {
                // best effort; the scheduled command removes the folder afterwards
            }
        }

        var script = $"/c timeout /t 2 /nobreak >nul & del /f /q \"{selfFull}\" & rmdir /s /q \"{targetDir}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", script)
        {
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            UseShellExecute = false,
        });
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }
}
