using System.Windows;

namespace UvrStudio.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var args = e.Args;

        var isSilent = HasFlag(args, "--silent");
        var isUninstall = HasFlag(args, "--uninstall");

        if (isSilent || (isUninstall && HasFlag(args, "--quiet")))
        {
            // Silent install / silent uninstall: no window at all.
            var code = InstallerCore.RunCommandLine(args, silent: true);
            Shutdown(code);
            return;
        }

        if (isUninstall)
        {
            var dir = InstallerCore.GetArg(args, "--dir") ?? InstallerCore.ReadInstallLocation() ?? InstallerCore.DefaultTargetDir;
            var answer = MessageBox.Show(
                $"卸载 UVR Studio？\n\n安装目录：{dir}\n\n将删除程序文件、快捷方式和本软件保存的 models / settings.json。\n不会删除你放到其他文件夹的模型文件。",
                "卸载 UVR Studio", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes)
            {
                try
                {
                    InstallerCore.Uninstall(dir);
                    MessageBox.Show("UVR Studio 已卸载。", "卸载 UVR Studio", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"卸载失败：\n{ex.Message}", "卸载 UVR Studio", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            Shutdown();
            return;
        }

        // Interactive installer window (also supports silent flags in the window: --dir, --no-shortcuts, --no-registry, --shot).
        var window = new InstallerWindow(args);
        MainWindow = window;
        window.Show();
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
}
