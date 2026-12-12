using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace UvrNative.App;

public partial class SettingsWindow : Window
{
    private readonly string _modelDir;
    private readonly string _outputDir;

    public SettingsWindow(string outputDir, string modelDir)
    {
        InitializeComponent();
        _outputDir = outputDir;
        _modelDir = modelDir;
        ThemeText.Text = ThemeManager.IsDark ? "深色（跟随系统）" : "浅色（跟随系统）";
        ModelPathText.Text = _modelDir;
        OutputPathText.Text = _outputDir;
        VersionText.Text = $"UVR Studio {AppInfo.Version}";
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => WindowsEffects.Apply(this);

    private void ChangeModelFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择模型目录",
            InitialDirectory = ModelPathText.Text,
        };
        if (dialog.ShowDialog(this) == true)
            ModelPathText.Text = dialog.FolderName;
    }

    private void ChangeOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择输出目录",
            InitialDirectory = OutputPathText.Text,
        };
        if (dialog.ShowDialog(this) == true)
            OutputPathText.Text = dialog.FolderName;
    }

    private void OpenModelFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(ModelPathText.Text);

    private void OpenOutputFolder_Click(object sender, RoutedEventArgs e) => OpenFolder(OutputPathText.Text);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var modelDir = ModelPathText.Text?.Trim();
        var outputDir = OutputPathText.Text?.Trim();
        if (string.IsNullOrWhiteSpace(modelDir) || string.IsNullOrWhiteSpace(outputDir))
        {
            MessageBox.Show(this, "模型目录和输出目录不能为空。", "设置",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(modelDir);
            Directory.CreateDirectory(outputDir);
            SettingsStore.Current.ModelDirectory = modelDir;
            SettingsStore.Current.OutputDirectory = outputDir;
            SettingsStore.Save();
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"保存设置失败：\n{ex.Message}", "设置",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
