using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace UvrStudio.Setup;

public partial class InstallerWindow : Window
{
    private readonly bool _noShortcuts;
    private readonly bool _noRegistry;
    private readonly string? _shotPath;
    private bool _installing;

    public InstallerWindow(string[] args)
    {
        InitializeComponent();
        _noShortcuts = InstallerCore.HasFlag(args, "--no-shortcuts");
        _noRegistry = InstallerCore.HasFlag(args, "--no-registry");
        _shotPath = InstallerCore.GetArg(args, "--shot");
        VersionText.Text = $"版本 {InstallerCore.Version} · 原生 Windows 人声 / 伴奏分离工具";
        PathBox.Text = InstallerCore.GetArg(args, "--dir") ?? InstallerCore.DefaultTargetDir;
        if (_noShortcuts) DesktopCheck.IsChecked = false;
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_shotPath)) return;
        await Task.Delay(500);
        CaptureShot(_shotPath);
        Application.Current.Shutdown();
    }

    private void CaptureShot(string path)
    {
        RootGrid.UpdateLayout();
        var width = Math.Max(1, (int)RootGrid.ActualWidth);
        var height = Math.Max(1, (int)RootGrid.ActualHeight);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF5, 0xF7, 0xFB)), null, new Rect(0, 0, width, height));
            context.DrawRectangle(new VisualBrush(RootGrid), null, new Rect(0, 0, RootGrid.ActualWidth, RootGrid.ActualHeight));
        }
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择 UVR Studio 安装位置" };
        if (Directory.Exists(PathBox.Text)) dialog.InitialDirectory = PathBox.Text;
        if (dialog.ShowDialog(this) == true) PathBox.Text = dialog.FolderName;
    }

    private async void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (_installing) return;
        var target = PathBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            MessageBox.Show(this, "请填写安装位置。", "UVR Studio 安装程序", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            target = Path.GetFullPath(target);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "安装位置无效：" + ex.Message, "UVR Studio 安装程序", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _installing = true;
        InstallButton.IsEnabled = false;
        BrowseButton.IsEnabled = false;
        CloseButton.IsEnabled = false;
        PathBox.IsEnabled = false;
        DesktopCheck.IsEnabled = false;
        LaunchCheck.IsEnabled = false;
        Progress.Value = 0;
        StatusText.Text = "正在安装…";

        var desktop = DesktopCheck.IsChecked == true && !_noShortcuts;
        var launch = LaunchCheck.IsChecked == true;
        var progress = new Progress<(int Percent, string Status)>(p =>
        {
            Progress.Value = Math.Clamp(p.Percent, 0, 100);
            StatusText.Text = p.Status;
        });

        try
        {
            await Task.Run(() => InstallerCore.Install(target, desktop, !_noShortcuts, !_noRegistry, progress));
            Progress.Value = 100;
            StatusText.Text = "安装完成";
            MessageBox.Show(this, $"UVR Studio 已安装到：\n{target}\n\n可从开始菜单或桌面快捷方式启动。", "安装完成",
                MessageBoxButton.OK, MessageBoxImage.Information);
            if (launch)
            {
                var exe = Path.Combine(target, InstallerCore.ExeName);
                if (File.Exists(exe))
                    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = target });
            }
            Close();
        }
        catch (Exception ex)
        {
            _installing = false;
            InstallButton.IsEnabled = true;
            BrowseButton.IsEnabled = true;
            CloseButton.IsEnabled = true;
            PathBox.IsEnabled = true;
            DesktopCheck.IsEnabled = true;
            LaunchCheck.IsEnabled = true;
            StatusText.Text = "安装失败";
            MessageBox.Show(this, $"安装失败：\n{ex.Message}", "UVR Studio 安装程序", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
