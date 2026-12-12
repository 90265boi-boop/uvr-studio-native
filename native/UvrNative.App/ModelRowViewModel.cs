using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;

namespace UvrNative.App;

public sealed class ModelRowViewModel : INotifyPropertyChanged
{
    public ModelRowViewModel(ModelInfo info)
    {
        Info = info;
    }

    public ModelInfo Info { get; }
    public string Name => Info.Name;
    public string FileName => Info.FileName;
    public string Description => Info.Description;
    public string Url => ModelCatalog.UrlFor(Info);

    public string? LocalPath { get; private set; }
    public CancellationTokenSource? Cancellation { get; set; }

    private bool _downloading;
    private bool _installed;
    private double _progress;
    private string _status = "未安装";

    public bool IsDownloading
    {
        get => _downloading;
        private set { _downloading = value; Notify(); NotifyComputed(); }
    }

    public bool IsInstalled
    {
        get => _installed;
        private set { _installed = value; Notify(); NotifyComputed(); }
    }

    public bool CanDelete => IsInstalled && LocalPath != null &&
        LocalPath.StartsWith(ModelLocator.DownloadDir, StringComparison.OrdinalIgnoreCase);

    public double Progress
    {
        get => _progress;
        private set { _progress = value; Notify(); }
    }

    public string Status
    {
        get => _status;
        private set { _status = value; Notify(); }
    }

    public string ActionText => IsDownloading ? "取消" : IsInstalled ? "已安装" : "下载";
    public bool ActionEnabled => IsDownloading || !IsInstalled;
    public Visibility DeleteVisibility => CanDelete ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ProgressVisibility => IsDownloading ? Visibility.Visible : Visibility.Collapsed;

    public void SetInstalled(string? path)
    {
        LocalPath = path;
        IsInstalled = path != null && File.Exists(path);
        if (IsInstalled)
        {
            var mb = new FileInfo(path!).Length / 1024.0 / 1024.0;
            Progress = 100;
            Status = $"已安装 · {mb:F1} MB";
        }
        else
        {
            Progress = 0;
            Status = "未安装";
        }
        Notify(nameof(DeleteVisibility));
    }

    public void SetDownloading(bool downloading)
    {
        IsDownloading = downloading;
        if (downloading) Status = "开始下载…";
    }

    public void SetProgress(double percent, string status)
    {
        Progress = percent;
        Status = status;
    }

    public void SetStatus(string status) => Status = status;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void NotifyComputed()
    {
        Notify(nameof(ActionText));
        Notify(nameof(ActionEnabled));
        Notify(nameof(DeleteVisibility));
        Notify(nameof(ProgressVisibility));
    }

    private void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
