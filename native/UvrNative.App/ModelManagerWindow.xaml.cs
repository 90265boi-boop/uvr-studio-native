using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;

namespace UvrNative.App;

public partial class ModelManagerWindow : Window
{
    public ObservableCollection<ModelRowViewModel> Rows { get; } = new();
    public string? SelectedModel { get; private set; }

    public ModelManagerWindow()
    {
        InitializeComponent();
        FolderText.Text = ModelLocator.DownloadDir;
        foreach (var model in ModelCatalog.Models)
        {
            var row = new ModelRowViewModel(model);
            row.SetInstalled(ModelLocator.Find(model.FileName));
            Rows.Add(row);
        }
        ModelList.ItemsSource = Rows;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => WindowsEffects.Apply(this);

    public void StartDownload(string fileName)
    {
        var row = Rows.FirstOrDefault(r =>
            r.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileNameWithoutExtension(r.FileName).Equals(fileName, StringComparison.OrdinalIgnoreCase));
        if (row is { IsInstalled: false })
            _ = DownloadAsync(row);
    }

    private async void ActionButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModelRowViewModel row }) return;
        if (row.IsDownloading)
        {
            row.Cancellation?.Cancel();
            return;
        }
        if (row.IsInstalled) return;
        await DownloadAsync(row);
    }

    private async Task DownloadAsync(ModelRowViewModel row)
    {
        var finalPath = Path.Combine(ModelLocator.DownloadDir, row.FileName);
        var partPath = finalPath + ".part";
        using var cancellation = new CancellationTokenSource();
        row.Cancellation = cancellation;
        var token = cancellation.Token;
        row.SetDownloading(true);
        row.SetProgress(0, "正在连接…");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("UVR-Studio-Native/1.0");
            using var response = await client.GetAsync(row.Url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;

            await using (var input = await response.Content.ReadAsStreamAsync(token))
            await using (var output = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None,
                         81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), token);
                    received += read;
                    if (total is > 0)
                    {
                        var pct = received * 100.0 / total.Value;
                        row.SetProgress(pct,
                            $"下载中… {received / 1048576.0:F1} / {total.Value / 1048576.0:F1} MB");
                    }
                    else
                    {
                        row.SetProgress(0, $"下载中… {received / 1048576.0:F1} MB");
                    }
                }
            }

            File.Move(partPath, finalPath, overwrite: true);
            row.SetInstalled(finalPath);
            SelectedModel = row.FileName;
        }
        catch (OperationCanceledException)
        {
            TryDelete(partPath);
            row.SetInstalled(null);
            row.SetStatus("已取消");
        }
        catch (Exception ex)
        {
            TryDelete(partPath);
            row.SetInstalled(null);
            row.SetStatus($"失败：{ex.Message}");
        }
        finally
        {
            row.SetDownloading(false);
            if (ReferenceEquals(row.Cancellation, cancellation)) row.Cancellation = null;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // best effort
        }
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModelRowViewModel row }) return;
        if (row.LocalPath == null || !row.CanDelete) return;
        var confirm = MessageBox.Show(this, $"删除 {row.FileName}？", "模型管理",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            File.Delete(row.LocalPath);
            if (SelectedModel == row.FileName) SelectedModel = null;
            row.SetInstalled(null);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "模型管理", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", ModelLocator.DownloadDir) { UseShellExecute = true });
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        var active = Rows.Where(r => r.IsDownloading).ToList();
        if (active.Count > 0)
        {
            var result = MessageBox.Show(this, "还有下载任务在进行。取消并关闭吗？",
                "模型管理", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            foreach (var row in active) row.Cancellation?.Cancel();
        }
        base.OnClosing(e);
    }
}
