using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace UvrNative.App;

public partial class ModelManagerWindow : Window
{
    public ObservableCollection<ModelRowViewModel> Rows { get; } = new();
    public string? SelectedModel { get; private set; }

    private const string AllFamilies = "全部模型";
    private const string AnyUseCase = "不限用途";

    private bool _initializing = true;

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

        FamilyCombo.Items.Add(AllFamilies);
        var familyOrder = new[]
        {
            "VR", "MDX-Net", "MDX23C", "BS-Roformer", "Mel-Band Roformer", "Roformer", "SubRoformer",
            "SCNet", "Bandit", "Bandit v2", "DBS-BSRNN", "Demucs", "MedleyVox", "UniverSR",
            "Historical Denoiser", "AudioSR", "DeFormer", "SpatialFormer", "Apollo", "MuScriptor",
        };
        var presentFamilies = Rows.Select(r => r.Family).Where(f => !string.IsNullOrWhiteSpace(f))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var family in familyOrder)
        {
            var match = presentFamilies.FirstOrDefault(f => f.Equals(family, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                FamilyCombo.Items.Add(match);
                presentFamilies.Remove(match);
            }
        }
        foreach (var family in presentFamilies.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            FamilyCombo.Items.Add(family);
        FamilyCombo.SelectedIndex = 0;

        UseCombo.Items.Add(AnyUseCase);
        foreach (var use in new[] { "人声", "伴奏", "鼓", "贝斯", "其他" })
            UseCombo.Items.Add(use);
        UseCombo.SelectedIndex = 0;

        foreach (var sort in new[]
                 {
                     "目录顺序", "推荐", "名称", "网络", "模型类型", "用途", "维护者", "许可证", "状态",
                 })
            SortCombo.Items.Add(sort);
        SortCombo.SelectedIndex = 0;

        _initializing = false;
        ApplyFilter();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => WindowsEffects.Apply(this);

    public void StartDownload(string fileName)
    {
        var row = Rows.FirstOrDefault(r =>
            r.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileNameWithoutExtension(r.FileName).Equals(fileName, StringComparison.OrdinalIgnoreCase));
        if (row is { IsInstalled: false, SupportedByNative: true })
            _ = DownloadAsync(row);
    }

    private void FilterChanged(object? sender, RoutedEventArgs e)
    {
        if (_initializing || ModelList == null) return;
        if (SearchPlaceholder != null && SearchBox != null)
            SearchPlaceholder.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (ModelList == null || _initializing) return;

        var search = SearchBox?.Text?.Trim() ?? "";
        var searchWords = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var family = FamilyCombo?.SelectedItem as string ?? AllFamilies;
        var useCase = UseCombo?.SelectedItem as string ?? AnyUseCase;
        var sort = SortCombo?.SelectedItem as string ?? "目录顺序";
        var showInstalled = ShowInstalledCheck?.IsChecked == true;

        var filtered = Rows.Where(row =>
        {
            if (row.IsInstalled && !showInstalled) return false;
            if (family != AllFamilies && !row.Family.Equals(family, StringComparison.OrdinalIgnoreCase)) return false;
            if (useCase != AnyUseCase && !row.UseCases.Contains(useCase, StringComparer.OrdinalIgnoreCase)) return false;
            if (searchWords.Length > 0 &&
                !searchWords.All(word => row.SearchText.Contains(word, StringComparison.OrdinalIgnoreCase)))
                return false;
            return true;
        }).ToList();

        filtered = sort switch
        {
            "名称" => filtered.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "网络" => filtered.OrderBy(r => r.Network, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "模型类型" => filtered.OrderBy(r => r.UseCaseText, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "用途" => filtered.OrderBy(r => r.UseCaseText, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "维护者" => filtered.OrderBy(r => r.Author, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "许可证" => filtered.OrderBy(r => r.License, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "状态" => filtered.OrderByDescending(r => r.IsInstalled)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "推荐" => filtered.OrderBy(r => r.Family == "MDX-Net" ? 0 : 1)
                .ThenByDescending(r => r.IsInstalled)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => filtered, // 目录顺序
        };

        ModelList.ItemsSource = filtered;
        ModelList.SelectedItem = null;
        DetailsButton.IsEnabled = false;
        EmptyText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = $"共 {Rows.Count} 个模型 · 显示 {filtered.Count} 个";
    }

    private void ModelList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        DetailsButton.IsEnabled = ModelList.SelectedItem is ModelRowViewModel;
    }

    private void DetailsButton_Click(object sender, RoutedEventArgs e)
    {
        if (ModelList.SelectedItem is not ModelRowViewModel row) return;
        new ModelDetailsWindow(row, this).ShowDialog();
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
        if (!row.SupportedByNative)
        {
            var gui = Uvr6Backend.FindGuiPath();
            if (!string.IsNullOrWhiteSpace(gui))
            {
                var answer = MessageBox.Show(this,
                    $"原生 ONNX 引擎暂不支持该模型。\n\n模型：{row.Name}\n模型系列：{row.Family}\n原因：{row.UnsupportedReason}\n\n已检测到官方 UVR6 Python 后端：\n{Uvr6Backend.FindCliPath()}\n\n该模型需要先在官方 UVR6 中下载/安装，然后回到主界面把“推理后端”切换为“官方 UVR6 Python 后端”运行。\n\n是否现在打开官方 UVR6 下载该模型？",
                    "使用官方 UVR6 后端", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (answer == MessageBoxResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo(gui) { UseShellExecute = true }); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "打开官方 UVR6", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            else
            {
                MessageBox.Show(this,
                    $"UVR Studio Native 暂不支持直接运行该模型。\n\n模型：{row.Name}\n模型系列：{row.Family}\n原因：{row.UnsupportedReason}\n\n该模型属于官方 UVR6 的完整模型目录，但当前原生引擎仅支持 MDX-Net ONNX（2 音轨）与 HTDemucs ONNX（4 音轨）。\n未检测到官方 UVR6 后端（UVR_CLI.exe）；请先安装官方 UVR6 v6.0.3，之后可在主界面切换到“官方 UVR6 Python 后端”运行。",
                    "原生引擎暂不支持", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return;
        }
        await DownloadAsync(row);
    }

    private async Task DownloadAsync(ModelRowViewModel row)
    {
        if (string.IsNullOrWhiteSpace(row.Url))
        {
            MessageBox.Show(this,
                $"该模型没有内置下载地址。\n\n请将 {row.FileName} 放入模型目录：\n{ModelLocator.DownloadDir}\n\n或点击“导入本地模型”选择已下载的 ONNX 文件。",
                "下载中心", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Directory.CreateDirectory(ModelLocator.DownloadDir);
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
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"UVR-Studio-Native/{AppInfo.Version}");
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
            ApplyFilter();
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
            ApplyFilter();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "模型管理", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportLocalButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 ONNX 模型文件",
            Filter = "ONNX 模型|*.onnx|所有文件|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var fileName = Path.GetFileName(dialog.FileName);
            Directory.CreateDirectory(ModelLocator.DownloadDir);
            var dest = Path.Combine(ModelLocator.DownloadDir, fileName);
            if (!string.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
                File.Copy(dialog.FileName, dest, overwrite: true);
            var row = Rows.FirstOrDefault(r => r.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));
            if (row == null)
            {
                var instrumental = ModelCatalog.IsInstrumental(fileName);
                var info = new ModelInfo(ModelCatalog.DisplayNameForFile(fileName), fileName,
                    instrumental ? "本地导入 · MDX-Net · 伴奏输出 · 2 音轨" : "本地导入 · MDX-Net · 人声输出 · 2 音轨", "")
                {
                    Family = "MDX-Net",
                    Network = "MDX-Net",
                    Author = "本地导入",
                    License = "见模型作者",
                    UseCases = instrumental ? new[] { "伴奏" } : new[] { "人声" },
                    Details = "通过本地文件导入的 ONNX 模型。模型许可由原作者决定。",
                };
                row = new ModelRowViewModel(info);
                Rows.Add(row);
            }
            row.SetInstalled(dest);
            SelectedModel = fileName;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"导入失败：\n{ex.Message}", "下载中心", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void InstallUrlButton_Click(object sender, RoutedEventArgs e)
    {
        var input = TextPromptWindow.Prompt(this, "从链接安装模型",
            "粘贴 ONNX 模型的直接下载链接（通常以 .onnx 结尾）：");
        if (string.IsNullOrWhiteSpace(input)) return;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            MessageBox.Show(this, "链接格式无效，需要 http/https 地址。", "下载中心",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var fileName = Path.GetFileName(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = $"imported_{DateTime.Now:yyyyMMdd_HHmmss}.onnx";
        if (!fileName.EndsWith(".onnx", StringComparison.OrdinalIgnoreCase))
            fileName += ".onnx";
        foreach (var c in Path.GetInvalidFileNameChars()) fileName = fileName.Replace(c, '_');

        var row = Rows.FirstOrDefault(r => r.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));
        if (row == null)
        {
            var instrumental = ModelCatalog.IsInstrumental(fileName);
            var info = new ModelInfo(Path.GetFileNameWithoutExtension(fileName), fileName,
                instrumental ? "链接安装 · MDX-Net · 伴奏输出 · 2 音轨" : "链接安装 · MDX-Net · 人声输出 · 2 音轨",
                input)
            {
                Family = "MDX-Net",
                Network = "MDX-Net",
                Author = "链接安装",
                License = "见模型作者",
                UseCases = instrumental ? new[] { "伴奏" } : new[] { "人声" },
                Details = "通过下载链接安装的 ONNX 模型。模型许可由原作者决定。",
            };
            row = new ModelRowViewModel(info);
            Rows.Add(row);
        }
        else if (string.IsNullOrWhiteSpace(row.Url))
        {
            var info = new ModelInfo(row.Name, row.FileName, row.Description, input)
            {
                Family = row.Family,
                Network = row.Network,
                Author = row.Author,
                License = row.License,
                UseCases = row.UseCases.ToArray(),
                Details = row.Details,
            };
            row = new ModelRowViewModel(info);
            var index = Rows.IndexOf(Rows.First(r => r.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase)));
            Rows[index] = row;
        }
        ApplyFilter();
        await DownloadAsync(row);
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(ModelLocator.DownloadDir);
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
