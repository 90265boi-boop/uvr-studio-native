using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using NAudio.Wave;
using OwnVocalRemover;

namespace UvrNative.App;

public partial class MainWindow : Window
{
    private string? _inputPath;
    private string? _outputDir;
    private TimeSpan _inputDuration;
    private bool _running;
    private bool _suppressProcess;
    private bool _isPlaying;
    private string? _playingPath;
    private readonly MediaPlayer _player = new();

    private string? _argInput;
    private string? _argModel;
    private string? _argOutput;
    private string? _argShot;
    private string? _argManagerShot;
    private string? _argSettingsShot;
    private string? _argToolsShot;
    private string? _argDownload;
    private int? _argShotDelay;
    private bool _argAuto;
    private bool _argSample;
    private bool _argVocalsOnly;
    private bool _argInstrumentalOnly;
    private bool _ensembleMode;
    private bool _backendMode;
    private bool _suppressBackend;
    private CancellationTokenSource? _runCts;
    private int _sampleSeconds = 30;
    private List<EnsembleSelection> _ensembleSelection = new();
    private List<Uvr6BackendModel> _backendModels = new();
    private string? _argWorkflow;
    private string? _argEnsemble;
    private string? _argBackend;

    public MainWindow()
    {
        InitializeComponent();
        ParseArgs();
        _player.MediaEnded += (_, _) =>
        {
            _isPlaying = false;
            _playingPath = null;
        };
    }

    private void ParseArgs()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--input" when i + 1 < args.Length:
                    _argInput = args[++i];
                    break;
                case "--model" when i + 1 < args.Length:
                    _argModel = args[++i];
                    break;
                case "--output" when i + 1 < args.Length:
                    _argOutput = args[++i];
                    break;
                case "--screenshot" when i + 1 < args.Length:
                    _argShot = args[++i];
                    break;
                case "--manager-shot" when i + 1 < args.Length:
                    _argManagerShot = args[++i];
                    break;
                case "--settings-shot" when i + 1 < args.Length:
                    _argSettingsShot = args[++i];
                    break;
                case "--tools-shot" when i + 1 < args.Length:
                    _argToolsShot = args[++i];
                    break;
                case "--download" when i + 1 < args.Length:
                    _argDownload = args[++i];
                    break;
                case "--auto":
                    _argAuto = true;
                    break;
                case "--shot-delay" when i + 1 < args.Length:
                    if (int.TryParse(args[++i], out var delay)) _argShotDelay = delay;
                    break;
                case "--sample":
                    _argSample = true;
                    break;
                case "--vocals-only":
                    _argVocalsOnly = true;
                    break;
                case "--instrumental-only":
                    _argInstrumentalOnly = true;
                    break;
                case "--workflow" when i + 1 < args.Length:
                    _argWorkflow = args[++i];
                    break;
                case "--ensemble" when i + 1 < args.Length:
                    _argEnsemble = args[++i];
                    break;
                case "--backend" when i + 1 < args.Length:
                    _argBackend = args[++i];
                    break;
            }
        }
    }

    private static void Log(string message)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "uvr-wpf.log");
            File.AppendAllText(path, $"{DateTime.Now:O} {message}\n");
        }
        catch
        {
            // diagnostics only
        }
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        WindowsEffects.Apply(this);
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        InputWave.BarBrush = (Brush)FindResource("AccentBrush");
        ConfigureStemRows();

        _outputDir = _argOutput ?? SettingsStore.Current.OutputDirectory;
        Directory.CreateDirectory(_outputDir);
        OutputPathText.Text = _outputDir;

        for (var i = 0; i <= 16; i++)
            OverlapCombo.Items.Add(i);
        OverlapCombo.SelectedItem = 8;
        foreach (var seconds in new[] { 5, 10, 15, 20, 30 })
            ChunkCombo.Items.Add(seconds);
        ChunkCombo.SelectedItem = 15;
        _sampleSeconds = Math.Clamp(SettingsStore.GetInt("model_sample_mode_duration", 30), 1, 120);
        SampleModeCheck.Content = $"试听 {_sampleSeconds} 秒";
        SampleModeCheck.IsChecked = _argSample || SettingsStore.GetBool("model_sample_mode", false);
        GpuCheck.IsChecked = SettingsStore.GetBool("is_gpu_conversion", true);
        VocalsOnlyCheck.IsChecked = _argVocalsOnly;
        InstrumentalOnlyCheck.IsChecked = _argInstrumentalOnly;

        if (string.IsNullOrWhiteSpace(_argBackend) && !string.IsNullOrWhiteSpace(_argModel))
        {
            if (_argModel.Contains("htdemucs", StringComparison.OrdinalIgnoreCase))
            {
                _suppressProcess = true;
                ProcessCombo.SelectedIndex = 1;
                _suppressProcess = false;
            }
            else if (ModelCatalog.IsBSRoformer(_argModel))
            {
                _suppressProcess = true;
                ProcessCombo.SelectedIndex = 2;
                _suppressProcess = false;
            }
        }

        if (string.Equals(_argWorkflow, "ensemble", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(_argEnsemble))
        {
            WorkflowCombo.SelectedIndex = 1;
            if (!string.IsNullOrWhiteSpace(_argEnsemble))
            {
                foreach (var token in _argEnsemble.Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = token.Trim().Split('*', 2);
                    var wanted = parts[0].Trim();
                    var weight = parts.Length > 1 && int.TryParse(parts[1], out var w) ? Math.Clamp(w, 1, 10) : 1;
                    var file = File.Exists(wanted) ? wanted : ModelLocator.Find(wanted) ?? ModelLocator.Find(wanted + ".onnx");
                    if (string.IsNullOrWhiteSpace(file))
                    {
                        file = ModelLocator.FindAll().FirstOrDefault(f =>
                            ModelCatalog.DisplayNameForFile(f).Equals(wanted, StringComparison.OrdinalIgnoreCase) ||
                            Path.GetFileNameWithoutExtension(f).Equals(wanted, StringComparison.OrdinalIgnoreCase) ||
                            ModelCatalog.DisplayNameForFile(f).Contains(wanted, StringComparison.OrdinalIgnoreCase));
                    }
                    if (string.IsNullOrWhiteSpace(file) || ModelCatalog.IsDemucs(file)) continue;
                    _ensembleSelection.Add(new EnsembleSelection(ModelCatalog.DisplayNameForFile(file), file,
                        ModelCatalog.IsInstrumental(file), weight));
                }
            }
        }
        UpdateWorkflowUi();

        Log("window loaded");
        LoadModels();
        UpdateFormatLabel();
        if (string.Equals(_argBackend, "uvr6", StringComparison.OrdinalIgnoreCase))
        {
            _suppressBackend = true;
            BackendCombo.SelectedIndex = 1;
            _suppressBackend = false;
            await SetBackendModeAsync(true, _argModel);
        }
        Log($"models={ModelCombo.Items.Count} selected={ModelCombo.SelectedItem}");
        _ = CheckForUpdatesAsync();

        if (!string.IsNullOrWhiteSpace(_argInput))
        {
            Log($"loading input {_argInput}");
            await LoadInputAsync(_argInput);
            Log($"input loaded: {InputName.Text} {InputMeta.Text}");
        }

        if (!string.IsNullOrWhiteSpace(_argSettingsShot))
        {
            var settings = new SettingsGuideWindow { Owner = this };
            settings.Show();
            await Task.Delay(900);
            CaptureWindow(settings, _argSettingsShot);
            settings.Close();
            Close();
            return;
        }

        if (!string.IsNullOrWhiteSpace(_argToolsShot))
        {
            var tools = new AudioToolsWindow { Owner = this };
            tools.Show();
            await Task.Delay(800);
            CaptureWindow(tools, _argToolsShot);
            tools.Close();
            Close();
            return;
        }

        if (!string.IsNullOrWhiteSpace(_argManagerShot))
        {
            var manager = new ModelManagerWindow { Owner = this };
            manager.Show();
            if (!string.IsNullOrWhiteSpace(_argDownload))
                manager.StartDownload(_argDownload);
            var managerWait = _argDownload?.Contains("htdemucs", StringComparison.OrdinalIgnoreCase) == true
                ? 180000
                : 25000;
            await Task.Delay(string.IsNullOrWhiteSpace(_argDownload) ? 800 : managerWait);
            CaptureWindow(manager, _argManagerShot);
            manager.Close();
            Close();
            return;
        }

        if (_argAuto)
        {
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            Log("starting separation");
            await StartSeparationAsync();
            Log("separation returned");
        }

        if (!string.IsNullOrWhiteSpace(_argShot))
        {
            await Task.Delay(_argShotDelay ?? (_argAuto ? 400 : 1200));
            CaptureScreenshot(_argShot);
            Close();
        }
    }

    private void LoadModels(string? preferredFileName = null)
    {
        if (_backendMode) return;
        var previous = (ModelCombo.SelectedItem as ModelItem)?.FilePath;
        ModelCombo.Items.Clear();
        var methodIndex = ProcessCombo.SelectedIndex;
        var models = ModelLocator.FindAll()
            .Where(file => methodIndex switch
            {
                1 => Path.GetFileName(file).Contains("htdemucs", StringComparison.OrdinalIgnoreCase),
                2 => ModelCatalog.IsBSRoformer(file),
                _ => !Path.GetFileName(file).Contains("htdemucs", StringComparison.OrdinalIgnoreCase) &&
                     !ModelCatalog.IsBSRoformer(file) && !ModelCatalog.IsSubRoformer(file),
            })
            .ToList();
        if (models.Count == 0)
        {
            var emptyLabel = methodIndex == 1 ? "未找到 HTDemucs 模型" :
                methodIndex == 2 ? "未找到 Roformer 模型（请确认 models 目录中有 bs_* / mel_band_* 的 ONNX 模型）" :
                "未找到 MDX-Net 模型";
            ModelCombo.Items.Add(new ModelItem(emptyLabel, ""));
            ModelCombo.SelectedIndex = 0;
            ModelCombo.IsEnabled = false;
            UpdateStemMode();
            return;
        }

        ModelCombo.IsEnabled = true;
        foreach (var file in models)
            ModelCombo.Items.Add(new ModelItem(DisplayNameFor(file), file));

        var wanted = preferredFileName ?? _argModel ?? previous;
        var selected = -1;
        if (!string.IsNullOrWhiteSpace(wanted))
        {
            selected = models.FindIndex(m =>
                m.Equals(wanted, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(m).Equals(wanted, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileNameWithoutExtension(m).Equals(wanted, StringComparison.OrdinalIgnoreCase));
        }
        if (selected < 0)
            selected = models.FindIndex(m => Path.GetFileName(m).Contains("Kim_Vocal", StringComparison.OrdinalIgnoreCase));
        if (selected < 0) selected = 0;
        ModelCombo.SelectedIndex = selected;
        UpdateStemMode();
    }

    private static string DisplayNameFor(string path) => ModelCatalog.DisplayNameForFile(path);

    private void WorkflowCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _running || _backendMode) return;
        UpdateWorkflowUi();
        ResetOutputs();
    }

    private async void BackendCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _running || _suppressBackend) return;
        await SetBackendModeAsync(BackendCombo.SelectedIndex == 1, null);
    }

    private async Task SetBackendModeAsync(bool enabled, string? preferredModel)
    {
        if (enabled)
        {
            var cli = Uvr6Backend.FindCliPath();
            if (string.IsNullOrWhiteSpace(cli))
            {
                MessageBox.Show(this,
                    "未找到官方 UVR6 后端（UVR_CLI.exe）。\n\n请先安装官方 UVR6 v6.0.3，或在设置文件中填写 uvr6_cli_path。",
                    "官方 UVR6 后端", MessageBoxButton.OK, MessageBoxImage.Warning);
                _suppressBackend = true;
                BackendCombo.SelectedIndex = 0;
                _suppressBackend = false;
                return;
            }
            _backendMode = true;
            WorkflowCombo.SelectedIndex = 0;
            WorkflowCombo.IsEnabled = false;
            EnsembleButton.IsEnabled = false;
            LoadBackendModelsPlaceholder();
            await LoadBackendModelsAsync(preferredModel);
            Log($"backend mode enabled cli={cli} models={_backendModels.Count}");
        }
        else
        {
            _backendMode = false;
            WorkflowCombo.IsEnabled = true;
            UpdateWorkflowUi();
            LoadModels();
        }
        ResetOutputs();
        if (_inputPath != null) await LoadInputAsync(_inputPath);
    }

    private void LoadBackendModelsPlaceholder()
    {
        ModelCombo.Items.Clear();
        ModelCombo.Items.Add(new ModelItem("正在读取官方 UVR6 模型列表…", ""));
        ModelCombo.SelectedIndex = 0;
        ModelCombo.IsEnabled = false;
    }

    private async Task LoadBackendModelsAsync(string? preferredModel)
    {
        LoadBackendModelsPlaceholder();
        var (models, error) = await Uvr6Backend.ListModelsAsync();
        if (!_backendMode) return;
        _backendModels = models;
        ModelCombo.Items.Clear();
        if (!string.IsNullOrWhiteSpace(error))
        {
            ModelCombo.Items.Add(new ModelItem("官方后端不可用", ""));
            ModelCombo.SelectedIndex = 0;
            ModelCombo.IsEnabled = false;
            UpdateStemMode();
            MessageBox.Show(this, "读取官方 UVR6 模型列表失败：\n" + error, "官方 UVR6 后端",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (models.Count == 0)
        {
            ModelCombo.Items.Add(new ModelItem("官方 UVR6 尚未安装模型", ""));
            ModelCombo.SelectedIndex = 0;
            ModelCombo.IsEnabled = false;
            UpdateStemMode();
            return;
        }
        foreach (var backendModel in models)
        {
            var label = $"{backendModel.Architecture} · {backendModel.Name}";
            if (string.IsNullOrWhiteSpace(backendModel.Method)) label += "（CLI 不支持该工具）";
            ModelCombo.Items.Add(new ModelItem(label, "") { BackendModel = backendModel });
        }
        ModelCombo.IsEnabled = true;
        var selected = -1;
        if (!string.IsNullOrWhiteSpace(preferredModel))
        {
            selected = models.FindIndex(m =>
                m.Name.Equals(preferredModel, StringComparison.OrdinalIgnoreCase) ||
                m.Name.Contains(preferredModel, StringComparison.OrdinalIgnoreCase) ||
                $"{m.Architecture} · {m.Name}".Equals(preferredModel, StringComparison.OrdinalIgnoreCase));
        }
        if (selected < 0)
            selected = models.FindIndex(m => m.Method == "mdx" && m.Name.Contains("Inst HQ 5", StringComparison.OrdinalIgnoreCase));
        if (selected < 0) selected = 0;
        ModelCombo.SelectedIndex = selected;
        UpdateStemMode();
    }

    private void UpdateWorkflowUi()
    {
        if (EnsemblePanel == null) return;
        _ensembleMode = !_backendMode && WorkflowCombo.SelectedIndex == 1;
        if (_backendMode)
        {
            EnsemblePanel.Visibility = Visibility.Collapsed;
            SingleModelPanel.Visibility = Visibility.Visible;
            ProcessMethodPanel.Visibility = Visibility.Visible;
            ModelCombo.IsEnabled = true;
            ProcessCombo.IsEnabled = false;
            ModelSectionLabel.Text = "模型（官方 UVR6 后端）";
            ModelManagerButton.ToolTip = "刷新官方 UVR6 已安装模型列表";
            AutomationProperties.SetName(ModelManagerButton, "刷新官方 UVR6 模型列表");
            return;
        }
        EnsemblePanel.Visibility = _ensembleMode ? Visibility.Visible : Visibility.Collapsed;
        SingleModelPanel.Visibility = _ensembleMode ? Visibility.Collapsed : Visibility.Visible;
        ProcessMethodPanel.Visibility = _ensembleMode ? Visibility.Collapsed : Visibility.Visible;
        ModelCombo.IsEnabled = !_ensembleMode;
        ProcessCombo.IsEnabled = !_ensembleMode;
        ModelSectionLabel.Text = _ensembleMode ? "模型（合奏）" : "模型";
        ModelManagerButton.ToolTip = "下载 / 管理模型";
        AutomationProperties.SetName(ModelManagerButton, "下载或管理模型");
        if (WorkflowCombo.SelectedIndex >= 0)
        {
            var method = _ensembleMode ? "Ensemble Mode" : ProcessCombo.SelectedIndex switch
            {
                1 => "Demucs",
                2 => "BS-Roformer",
                _ => "MDX-Net",
            };
            SettingsStore.SetValue("chosen_process_method", method);
            SettingsStore.SetValue("chosen_audio_tool", _ensembleMode ? "Manual Ensemble" : SettingsStore.GetString("chosen_audio_tool", "Manual Ensemble"));
            SettingsStore.Save();
        }
        if (_ensembleSelection.Count == 0)
        {
            EnsembleSummary.Text = "未选择合奏模型（需要至少 2 个已安装模型）";
        }
        else
        {
            EnsembleSummary.Text = string.Join(" + ", _ensembleSelection.Select(s => s.Weight > 1 ? $"{s.Name} ×{s.Weight}" : s.Name));
        }
    }

    private void EnsembleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;
        var dialog = new EnsembleWindow(_ensembleSelection) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _ensembleSelection = dialog.SelectedModels;
            UpdateWorkflowUi();
            ResetOutputs();
        }
    }

    private void ModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _running) return;
        UpdateStemMode();
        ResetOutputs();
    }

    private void ProcessCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressProcess || _running || _backendMode) return;
        LoadModels();
    }

    private void UpdateStemMode()
    {
        ApplyDefaultStemLabels();
        var demucs = (ModelCombo.SelectedItem as ModelItem)?.StemCount == 4;
        InstrumentalRow.SetVisible(!demucs);
        DrumsRow.SetVisible(demucs);
        BassRow.SetVisible(demucs);
        OtherRow.SetVisible(demucs);
        InstrumentalChip.Visibility = demucs ? Visibility.Collapsed : Visibility.Visible;
        DrumsChip.Visibility = demucs ? Visibility.Visible : Visibility.Collapsed;
        BassChip.Visibility = demucs ? Visibility.Visible : Visibility.Collapsed;
        OtherChip.Visibility = demucs ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyDefaultStemLabels()
    {
        VocalsRow.Configure("人声", (Geometry)FindResource("IconMic"), (Brush)FindResource("AccentBrush"));
        InstrumentalRow.Configure("伴奏", (Geometry)FindResource("IconMusic"), (Brush)FindResource("InstrumentalBrush"));
        DrumsRow.Configure("鼓", (Geometry)FindResource("IconDrum"), (Brush)FindResource("DrumsBrush"));
        BassRow.Configure("贝斯", (Geometry)FindResource("IconMusic"), (Brush)FindResource("BassBrush"));
        OtherRow.Configure("其他", (Geometry)FindResource("IconLayers"), (Brush)FindResource("OtherBrush"));
    }

    private void ConfigureStemRows()
    {
        ApplyDefaultStemLabels();

        foreach (var row in AllStemRows())
            row.PlayRequested += (_, _) =>
            {
                if (row.FilePath is { Length: > 0 } path) PlayFile(path);
            };
    }

    private void ConfigureStemRowForRole(StemRowControl row, BSRoformerStem stem)
    {
        Geometry icon;
        Brush brush;
        switch (stem.Role)
        {
            case "vocals":
                icon = (Geometry)FindResource("IconMic");
                brush = (Brush)FindResource("AccentBrush");
                break;
            case "drums":
                icon = (Geometry)FindResource("IconDrum");
                brush = (Brush)FindResource("DrumsBrush");
                break;
            case "bass":
                icon = (Geometry)FindResource("IconMusic");
                brush = (Brush)FindResource("BassBrush");
                break;
            case "other":
            case "strings":
            case "backing_vocal":
            case "reverb":
            case "no_reverb":
            case "noise":
            case "no_noise":
            case "left":
            case "right":
                icon = (Geometry)FindResource("IconLayers");
                brush = (Brush)FindResource("OtherBrush");
                break;
            default:
                icon = (Geometry)FindResource("IconMusic");
                brush = (Brush)FindResource("InstrumentalBrush");
                break;
        }
        row.Configure(stem.Label, icon, brush);
    }

    private IEnumerable<StemRowControl> AllStemRows()
    {
        yield return VocalsRow;
        yield return InstrumentalRow;
        yield return DrumsRow;
        yield return BassRow;
        yield return OtherRow;
    }

    private void ModelManagerButton_Click(object sender, RoutedEventArgs e)
    {
        if (_backendMode)
        {
            _ = LoadBackendModelsAsync(null);
            return;
        }
        var dialog = new ModelManagerWindow { Owner = this };
        dialog.ShowDialog();
        if (!string.IsNullOrWhiteSpace(dialog.SelectedModel))
        {
            _suppressProcess = true;
            ProcessCombo.SelectedIndex = dialog.SelectedModel.Contains("htdemucs", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _suppressProcess = false;
        }
        if (_backendMode)
            _ = LoadBackendModelsAsync(null);
        else
            if (!string.IsNullOrWhiteSpace(dialog.SelectedModel))
        {
            if (ModelCatalog.IsBSRoformer(dialog.SelectedModel)) ProcessCombo.SelectedIndex = 2;
            LoadModels(dialog.SelectedModel);
        }
        else LoadModels();
    }

    private void NavSeparate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_inputPath))
        {
            ChangeButton_Click(sender, e);
            return;
        }
        PrimaryButton.Focus();
    }

    private void NavFiles_Click(object sender, RoutedEventArgs e) => OpenOutputFolder();

    private void NavModels_Click(object sender, RoutedEventArgs e) => ModelManagerButton_Click(sender, e);

    private void NavAudioTools_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new AudioToolsWindow { Owner = this };
        dialog.ShowDialog();
        if (_backendMode) _ = LoadBackendModelsAsync(null);
        else LoadModels();
    }

    private async Task CheckForUpdatesAsync()
    {
        try
        {
            Log("update check start");
            var latest = await UpdateService.GetLatestAsync();
            Log($"update check result: {latest}");
            if (latest is not { } release) return;
            if (!Version.TryParse(release.Tag.TrimStart('v', 'V'), out var latestVersion)) return;
            if (!Version.TryParse(AppInfo.Version, out var currentVersion)) return;
            if (latestVersion <= currentVersion) return;

            UpdateText.Text = $"发现新版本 {release.Tag}";
            UpdateButton.Tag = release;
            UpdateBanner.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Log("update check error: " + ex);
        }
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateButton.Tag is not UpdateRelease release) return;
        if (!release.HasInstaller)
        {
            Process.Start(new ProcessStartInfo(release.PageUrl) { UseShellExecute = true });
            return;
        }

        var answer = MessageBox.Show(this,
            $"下载并安装新版本 {release.Tag}？\n\n当前版本 v{AppInfo.Version}。\n安装程序会在后台替换程序文件（保留 models 和 settings.json），完成后自动重新启动 UVR Studio。",
            "软件更新", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes) return;

        UpdateButton.IsEnabled = false;
        UpdateText.Text = $"正在下载 {release.Tag}…";
        try
        {
            var progress = new Progress<double>(p => UpdateText.Text = $"正在下载 {release.Tag}… {p:0}%");
            await UpdateService.StartInAppUpdateAsync(release, AppContext.BaseDirectory, progress);
            UpdateText.Text = $"正在安装 {release.Tag}…";
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateButton.IsEnabled = true;
            UpdateText.Text = $"更新失败：{ex.Message}";
            MessageBox.Show(this, $"更新失败：\n{ex.Message}", "软件更新", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DismissUpdate_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    private void NavSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsGuideWindow { Owner = this };
        dialog.ShowDialog();
        _outputDir = SettingsStore.Current.OutputDirectory;
        OutputPathText.Text = _outputDir;
        UpdateFormatLabel();
        _sampleSeconds = Math.Clamp(SettingsStore.GetInt("model_sample_mode_duration", 30), 1, 120);
        SampleModeCheck.Content = $"试听 {_sampleSeconds} 秒";
        GpuCheck.IsChecked = SettingsStore.GetBool("is_gpu_conversion", true);
        SampleModeCheck.IsChecked = SettingsStore.GetBool("model_sample_mode", false);
        if (_backendMode) _ = LoadBackendModelsAsync(null);
        else LoadModels();
    }

    private void UpdateFormatLabel()
    {
        if (FormatText == null) return;
        FormatText.Text = SettingsStore.GetBool("is_save_to_input_path", false)
            ? "WAV · 44.1 kHz · 保存到输入目录"
            : "WAV · 44.1 kHz";
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_running) return;
        if (!_backendMode)
        {
            MessageBox.Show(this, "原生 ONNX 引擎暂不支持中途停止，请等待当前处理完成。", "UVR Studio",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (SettingsStore.GetBool("is_confirm_stop", true) &&
            MessageBox.Show(this, "确定要停止官方 UVR6 后端的当前处理吗？", "停止处理",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _runCts?.Cancel();
        StatusText.Text = "正在停止官方后端…";
    }

    private void OpenOutputFolder()
    {
        if (string.IsNullOrWhiteSpace(_outputDir)) return;
        Directory.CreateDirectory(_outputDir);
        Process.Start(new ProcessStartInfo("explorer.exe", _outputDir) { UseShellExecute = true });
    }

    private async void ChangeButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose an audio file",
            Filter = "Audio files|*.wav;*.mp3;*.flac|All files|*.*",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) == true)
            await LoadInputAsync(dialog.FileName);
    }

    private async Task LoadInputAsync(string path)
    {
        if (!File.Exists(path))
        {
            MessageBox.Show(this, $"找不到文件：\n{path}", "UVR Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is not (".wav" or ".mp3" or ".flac"))
        {
            MessageBox.Show(this, "支持格式：WAV、MP3、FLAC。", "UVR Studio",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _inputPath = path;
        InputName.Text = Path.GetFileName(path);
        InputMeta.Text = "Reading waveform…";
        InputPlayButton.IsEnabled = true;
        ResetOutputs();

        try
        {
            var info = await Task.Run(() => AnalyzeAudio(path));
            _inputDuration = info.Duration;
            InputMeta.Text = $"{FormatTime(info.Duration)} · {info.SampleRate / 1000.0:0.#} kHz · Stereo";
            InputWave.SetPeaks(info.Peaks);
        }
        catch (Exception ex)
        {
            InputMeta.Text = "正在读取波形…";
            MessageBox.Show(this, ex.Message, "UVR Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static (float[] Peaks, TimeSpan Duration, int SampleRate) AnalyzeAudio(string path, int bars = 120)
    {
        using var reader = new AudioFileReader(path);
        var duration = reader.TotalTime;
        var sampleRate = reader.WaveFormat.SampleRate;
        var peaks = new float[bars];
        var totalSamples = Math.Max(1L, reader.Length / 4);
        var perBar = Math.Max(1L, totalSamples / bars);
        var buffer = new float[8192];
        var index = 0;
        var bar = 0;
        var peak = 0f;
        int read;

        while (bar < bars && (read = reader.Read(buffer.AsSpan())) > 0)
        {
            for (var i = 0; i < read; i++)
            {
                peak = Math.Max(peak, Math.Abs(buffer[i]));
                if (++index < perBar) continue;
                peaks[bar++] = peak;
                peak = 0f;
                index = 0;
                if (bar >= bars) break;
            }
        }

        var max = peaks.Max();
        if (max > 0)
            for (var i = 0; i < bars; i++) peaks[i] = Math.Clamp(peaks[i] / max, 0f, 1f);
        return (peaks, duration, sampleRate);
    }

    private static float[] AnalyzePeaks(string path, int bars)
    {
        var (peaks, _, _) = AnalyzeAudio(path, bars);
        return peaks;
    }

    private async void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        await StartSeparationAsync();
    }

    private async Task StartSeparationAsync()
    {
        if (_running) return;
        if (string.IsNullOrWhiteSpace(_inputPath))
        {
            MessageBox.Show(this, "请先选择一个音频文件。", "UVR Studio",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        ModelItem? model = null;
        if (_backendMode)
        {
            if (ModelCombo.SelectedItem is not ModelItem { BackendModel: { } backendSelection } backendItem)
            {
                MessageBox.Show(this, "请先选择已安装的官方 UVR6 模型。", "官方 UVR6 后端",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (string.IsNullOrWhiteSpace(backendSelection.Method))
            {
                MessageBox.Show(this,
                    $"官方 UVR_CLI 的命令行分离只支持 VR、MDX-Net（含 Roformer 等）与 Demucs，当前模型属于「{backendSelection.Architecture}」工具模型，无法通过 CLI 分离运行。\n\n请在官方 UVR6 窗口中运行该工具。",
                    "官方 UVR6 后端", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            model = backendItem;
        }
        else if (_ensembleMode)
        {
            _ensembleSelection = _ensembleSelection.Where(s => File.Exists(s.FilePath)).ToList();
            if (_ensembleSelection.Count < 2)
            {
                MessageBox.Show(this, "Ensemble 合并需要至少 2 个已安装的 MDX-Net 模型，请点击“选择模型”。", "UVR Studio",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                UpdateWorkflowUi();
                return;
            }
        }
        else
        {
            if (ModelCombo.SelectedItem is not ModelItem { FilePath.Length: > 0 } selectedModel)
            {
                MessageBox.Show(this, "没有可用的 ONNX 模型。", "UVR Studio",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            model = selectedModel;
        }
        if (string.IsNullOrWhiteSpace(_outputDir)) return;

        _running = true;
        _runCts?.Dispose();
        _runCts = new CancellationTokenSource();
        PrimaryButton.IsEnabled = false;
        PrimaryButton.Content = _ensembleMode ? "合并中…" : "分离中…";
        StopButton.Visibility = Visibility.Visible;
        StopButton.IsEnabled = true;
        ModelCombo.IsEnabled = false;
        ProcessCombo.IsEnabled = false;
        WorkflowCombo.IsEnabled = false;
        BackendCombo.IsEnabled = false;
        EnsembleButton.IsEnabled = false;
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.Value = 0;
        StatusText.Visibility = Visibility.Visible;
        StatusText.Text = "0%";
        ClearButton.IsEnabled = false;
        ReadyText.Visibility = Visibility.Collapsed;
        SetStemVisuals(false);

        var disableNoise = NoiseCheck.IsChecked != true;
        var chunkSize = ChunkCombo.SelectedItem is int selectedChunk ? selectedChunk : 15;
        var demucs = model?.StemCount == 4;
        var overlap = OverlapCombo.SelectedItem is int overlapValue ? overlapValue : 8;
        var margin = (int)Math.Round(overlap * 44100.0 / 8.0);
        var enableGpu = GpuCheck.IsChecked == true;
        var vocalsOnly = VocalsOnlyCheck.IsChecked == true;
        var instrumentalOnly = InstrumentalOnlyCheck.IsChecked == true;
        var sampleMode = SampleModeCheck.IsChecked == true;
        string? sampleInput = null;
        var jobInput = _inputPath!;
        var outputDuration = _inputDuration;
        var runOutputDir = SettingsStore.GetBool("is_save_to_input_path", false)
            ? (Path.GetDirectoryName(_inputPath!) ?? _outputDir!)
            : _outputDir!;
        Directory.CreateDirectory(runOutputDir);
        var progress = new Progress<(double Percent, string Status)>(p =>
        {
            ProgressBar.Value = Math.Clamp(p.Percent, 0, 100);
            StatusText.Text = $"{p.Percent:F0}%";
        });

        try
        {
            if (sampleMode)
            {
                sampleInput = await Task.Run(() => CreateSampleInput(_inputPath!, _sampleSeconds));
                jobInput = sampleInput;
                outputDuration = TimeSpan.FromSeconds(Math.Min(_sampleSeconds, _inputDuration.TotalSeconds));
            }

            if (_backendMode)
            {
                var backendModel = model!.BackendModel!;
                var cliPath = Uvr6Backend.FindCliPath()!;
                var startedAt = DateTime.Now;
                var before = Directory.Exists(runOutputDir)
                    ? Directory.GetFiles(runOutputDir, "*.wav").ToDictionary(
                        p => p, p => File.GetLastWriteTimeUtc(p), StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                Log($"backend separate cli={cliPath} input={jobInput} method={backendModel.Method} model={backendModel.Name} output={runOutputDir} gpu={enableGpu}");
                ProgressBar.IsIndeterminate = true;
                StatusText.Text = "官方后端处理中…";
                var lastLine = "";
                var exitCode = await Task.Run(() => Uvr6Backend.RunSeparateAsync(
                    cliPath, jobInput, runOutputDir, backendModel.Method, backendModel.Name, enableGpu,
                    line =>
                    {
                        lastLine = line;
                        Dispatcher.BeginInvoke(() =>
                        {
                            StatusText.Text = line.Length > 38 ? line[..38] + "…" : line;
                        });
                    }, _runCts.Token));
                ProgressBar.IsIndeterminate = false;
                ProgressBar.Value = 100;
                StatusText.Text = "100%";
                if (exitCode != 0)
                    throw new InvalidOperationException($"官方 UVR6 后端返回错误（退出码 {exitCode}）。\n{lastLine}");

                var backendProduced = Directory.GetFiles(runOutputDir, "*.wav")
                    .Where(p => !before.TryGetValue(p, out var oldTime) || File.GetLastWriteTimeUtc(p) > oldTime)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (backendProduced.Count == 0)
                    backendProduced = Directory.GetFiles(runOutputDir, "*.wav")
                        .Where(p => File.GetLastWriteTimeUtc(p) >= startedAt.AddSeconds(-2))
                        .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                Log("backend produced: " + string.Join(", ", backendProduced));
                if (backendProduced.Count == 0)
                    throw new InvalidOperationException("官方 UVR6 后端已完成，但输出目录中没有找到新的 WAV 文件。");

                foreach (var row in AllStemRows()) row.Reset();
                foreach (var file in backendProduced)
                {
                    var lower = Path.GetFileName(file).ToLowerInvariant();
                    if (lower.Contains("vocal")) AssignPath(VocalsRow, file, outputDuration);
                    else if (lower.Contains("drum")) AssignPath(DrumsRow, file, outputDuration);
                    else if (lower.Contains("bass")) AssignPath(BassRow, file, outputDuration);
                    else if (lower.Contains("other")) AssignPath(OtherRow, file, outputDuration);
                    else AssignPath(InstrumentalRow, file, outputDuration);
                }
                if (string.IsNullOrWhiteSpace(VocalsRow.FilePath) && backendProduced.Count == 1 && !demucs)
                    AssignPath(InstrumentalRow, backendProduced[0], outputDuration);

                SetStemVisuals(true);
                ApplyOnlyFilter(demucs, vocalsOnly, instrumentalOnly);
                foreach (var row in AllStemRows().Where(r => !string.IsNullOrWhiteSpace(r.FilePath)))
                    await LoadPeaksAsync(row);
            }
            else if (ModelCatalog.IsBSRoformer(model!.FilePath))
            {
                var activeModel = model!;
                Log($"bs-roformer native input={jobInput} model={activeModel.FilePath} output={runOutputDir} gpu={enableGpu}");
                var bsResult = await Task.Run(() =>
                {
                    using var service = new BSRoformerSeparator(activeModel.FilePath, enableGpu);
                    var bsProgress = new Progress<double>(p =>
                        ((IProgress<(double, string)>)progress).Report((p, "BS-Roformer 原生推理")));
                    return service.Separate(jobInput, runOutputDir, bsProgress, _runCts.Token);
                });
                foreach (var row in AllStemRows()) row.Reset();
                var bsRows = AllStemRows().ToList();
                var hasVocals = bsResult.Stems.Any(s => s.Role == "vocals");
                var hasInstrumental = bsResult.Stems.Any(s => s.Role == "instrumental");
                var onlyFilter = hasVocals && hasInstrumental && (vocalsOnly ^ instrumentalOnly);
                var rowIndex = 0;
                foreach (var stem in bsResult.Stems)
                {
                    if (onlyFilter && vocalsOnly && stem.Role != "vocals")
                    {
                        TryDelete(stem.Path);
                        continue;
                    }
                    if (onlyFilter && instrumentalOnly && stem.Role != "instrumental")
                    {
                        TryDelete(stem.Path);
                        continue;
                    }
                    if (rowIndex >= bsRows.Count) break;
                    var row = bsRows[rowIndex++];
                    ConfigureStemRowForRole(row, stem);
                    row.SetVisible(true);
                    AssignPath(row, stem.Path, outputDuration);
                }
                for (var i = rowIndex; i < bsRows.Count; i++) bsRows[i].SetVisible(false);
                SetStemVisuals(true);
                foreach (var row in bsRows.Take(rowIndex)) await LoadPeaksAsync(row);
            }
            else if (_ensembleMode)
            {
                var selections = _ensembleSelection.ToList();
                Log($"ensemble input={jobInput} models={string.Join(",", selections.Select(s => $"{s.Name}x{s.Weight}"))} output={runOutputDir}");
                var result = await Task.Run(() =>
                {
                    var options = new MultiModelSeparationOptions
                    {
                        Models = selections.Select(s => new MultiModelInfo
                        {
                            Name = s.Name,
                            ModelPath = s.FilePath,
                            Weight = s.Weight,
                            OutputType = s.IsInstrumental ? ModelOutputType.Instrumental : ModelOutputType.Vocals,
                        }).ToList(),
                        OutputDirectory = runOutputDir,
                        EnableGPU = enableGpu,
                        ChunkSizeSeconds = chunkSize,
                        Margin = margin,
                    };
                    using var service = new MultiModelAudioSeparator(options);
                    service.ProgressChanged += (_, p) =>
                        ((IProgress<(double, string)>)progress).Report((p.OverallProgress, p.Status));
                    service.Initialize();
                    return service.Separate(jobInput);
                });

                Log($"ensemble result vocals={result.VocalsPath} instrumental={result.InstrumentalPath}");
                var ensembleVocals = result.VocalsPath;
                var ensembleInstrumental = result.InstrumentalPath;
                if (vocalsOnly && !instrumentalOnly)
                {
                    TryDelete(ensembleInstrumental);
                    ensembleInstrumental = "";
                }
                else if (instrumentalOnly && !vocalsOnly)
                {
                    TryDelete(ensembleVocals);
                    ensembleVocals = "";
                }

                AssignPath(VocalsRow, ensembleVocals, outputDuration);
                AssignPath(InstrumentalRow, ensembleInstrumental, outputDuration);
                SetStemVisuals(true);
                ApplyOnlyFilter(false, vocalsOnly, instrumentalOnly);
                await LoadPeaksAsync(VocalsRow);
                await LoadPeaksAsync(InstrumentalRow);
            }
            else if (demucs)
            {
                var activeModel = model!;
                var targetStems = HTDemucsStem.All;
                if (vocalsOnly && !instrumentalOnly) targetStems = HTDemucsStem.Vocals;
                else if (instrumentalOnly && !vocalsOnly)
                    targetStems = HTDemucsStem.Drums | HTDemucsStem.Bass | HTDemucsStem.Other;

                var result = await Task.Run(() =>
                {
                    var options = new HTDemucsSeparationOptions
                    {
                        ModelPath = activeModel.FilePath,
                        OutputDirectory = runOutputDir,
                        EnableGPU = enableGpu,
                        ChunkSizeSeconds = chunkSize,
                        OverlapFactor = Math.Clamp((float)overlap / 16f * 0.5f, 0f, 0.5f),
                        TargetStems = targetStems,
                    };
                    using var service = new HTDemucsAudioSeparator(options);
                    service.ProgressChanged += (_, p) =>
                        ((IProgress<(double, string)>)progress).Report((p.OverallProgress, p.Status));
                    service.Initialize();
                    return service.Separate(jobInput);
                });

                Log("demucs result: " + string.Join(", ", result.StemPaths.Select(kv => $"{kv.Key}={kv.Value}")));
                AssignPath(VocalsRow, result.StemPaths.GetValueOrDefault(HTDemucsStem.Vocals), outputDuration);
                AssignPath(DrumsRow, result.StemPaths.GetValueOrDefault(HTDemucsStem.Drums), outputDuration);
                AssignPath(BassRow, result.StemPaths.GetValueOrDefault(HTDemucsStem.Bass), outputDuration);
                AssignPath(OtherRow, result.StemPaths.GetValueOrDefault(HTDemucsStem.Other), outputDuration);
                SetStemVisuals(true);
                ApplyOnlyFilter(demucs, vocalsOnly, instrumentalOnly);
                await LoadPeaksAsync(VocalsRow);
                await LoadPeaksAsync(DrumsRow);
                await LoadPeaksAsync(BassRow);
                await LoadPeaksAsync(OtherRow);
            }
            else
            {
                var activeModel = model!;
                var result = await Task.Run(() =>
                {
                    var options = new SimpleSeparationOptions
                    {
                        ModelPath = activeModel.FilePath,
                        OutputDirectory = runOutputDir,
                        EnableGPU = enableGpu,
                        DisableNoiseReduction = disableNoise,
                        ChunkSizeSeconds = chunkSize,
                        Margin = margin,
                    };
                    using var service = new SimpleAudioSeparationService(options);
                    service.ProgressChanged += (_, p) =>
                        ((IProgress<(double, string)>)progress).Report((p.OverallProgress, p.Status));
                    service.Initialize();
                    return service.Separate(jobInput);
                });

                Log($"separated vocals={result.VocalsPath} instrumental={result.InstrumentalPath}");

                // The native library writes the model's primary stem based on a filename
                // heuristic. For instrumental models the two files end up swapped, so
                // put them back into their correctly named files before showing them.
                var modelBase = Path.GetFileNameWithoutExtension(activeModel.FilePath);
                var outputInVocals = string.Compare(modelBase, "DEFAULT", StringComparison.OrdinalIgnoreCase) >= 0;
                var vocalsInVocalsFile = activeModel.IsInstrumental ? !outputInVocals : outputInVocals;
                if (!vocalsInVocalsFile)
                    SwapFiles(result.VocalsPath, result.InstrumentalPath);

                if (vocalsOnly && !instrumentalOnly)
                {
                    TryDelete(result.InstrumentalPath);
                    result.InstrumentalPath = "";
                }
                else if (instrumentalOnly && !vocalsOnly)
                {
                    TryDelete(result.VocalsPath);
                    result.VocalsPath = "";
                }

                AssignPath(VocalsRow, result.VocalsPath, outputDuration);
                AssignPath(InstrumentalRow, result.InstrumentalPath, outputDuration);
                SetStemVisuals(true);
                ApplyOnlyFilter(demucs, vocalsOnly, instrumentalOnly);
                await LoadPeaksAsync(VocalsRow);
                await LoadPeaksAsync(InstrumentalRow);
            }

            var produced = AllStemRows()
                .Where(r => !string.IsNullOrWhiteSpace(r.FilePath))
                .Select(r => r.FilePath!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (produced.Count > 0)
            {
                await Task.Run(() => AudioToolkit.ApplyOutputLevels(produced));
                foreach (var row in AllStemRows().Where(r => !string.IsNullOrWhiteSpace(r.FilePath)))
                    await LoadPeaksAsync(row);
            }

            ReadyText.Visibility = Visibility.Visible;
            ClearButton.IsEnabled = true;
        }
        catch (OperationCanceledException)
        {
            Log("separation cancelled by user");
            ResetOutputs();
        }
        catch (Exception ex)
        {
            Log("ERROR " + ex);
            if (!_argAuto)
                MessageBox.Show(this, ex.Message, "分离失败", MessageBoxButton.OK, MessageBoxImage.Error);
            ResetOutputs();
        }
        finally
        {
            _running = false;
            _runCts?.Dispose();
            _runCts = null;
            StopButton.Visibility = Visibility.Collapsed;
            PrimaryButton.IsEnabled = true;
            PrimaryButton.Content = "开始分离";
            BackendCombo.IsEnabled = true;
            WorkflowCombo.IsEnabled = !_backendMode;
            EnsembleButton.IsEnabled = !_backendMode;
            UpdateWorkflowUi();
            ModelCombo.IsEnabled = !_ensembleMode;
            ProcessCombo.IsEnabled = !_ensembleMode && !_backendMode;
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Visibility = Visibility.Hidden;
            StatusText.Visibility = Visibility.Collapsed;

            if (!string.IsNullOrWhiteSpace(sampleInput))
            {
                var sampleDir = Path.GetDirectoryName(sampleInput);
                TryDelete(sampleInput);
                TryDeleteDir(sampleDir);
            }
        }
    }

    private void AssignPath(StemRowControl row, string? path, TimeSpan? duration = null)
    {
        row.SetFilePath(path);
        row.SetTime(string.IsNullOrWhiteSpace(path) ? "" : FormatTime(duration ?? _inputDuration));
    }

    private void ApplyOnlyFilter(bool demucs, bool vocalsOnly, bool instrumentalOnly)
    {
        if (vocalsOnly && !instrumentalOnly)
        {
            VocalsRow.SetVisible(true);
            InstrumentalRow.SetVisible(false);
            DrumsRow.SetVisible(false);
            BassRow.SetVisible(false);
            OtherRow.SetVisible(false);
        }
        else if (instrumentalOnly && !vocalsOnly)
        {
            VocalsRow.SetVisible(false);
            InstrumentalRow.SetVisible(!demucs);
            DrumsRow.SetVisible(demucs);
            BassRow.SetVisible(demucs);
            OtherRow.SetVisible(demucs);
        }
        else
        {
            UpdateStemMode();
        }
    }

    private static string CreateSampleInput(string input, int seconds)
    {
        var dir = Path.Combine(Path.GetTempPath(), "UVR Studio", "samples", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, Path.GetFileNameWithoutExtension(input) + "_sample30.wav");

        using var reader = new AudioFileReader(input);
        using var writer = new WaveFileWriter(path, reader.WaveFormat);
        var buffer = new float[8192];
        long remaining = (long)seconds * reader.WaveFormat.SampleRate * reader.WaveFormat.Channels;
        while (remaining > 0)
        {
            var want = (int)Math.Min(buffer.Length, remaining);
            var read = reader.Read(buffer.AsSpan(0, want));
            if (read <= 0) break;
            var bytes = new byte[read * sizeof(float)];
            Buffer.BlockCopy(buffer, 0, bytes, 0, bytes.Length);
            writer.Write(bytes, 0, bytes.Length);
            remaining -= read;
        }
        return path;
    }

    private static void TryDelete(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // best effort
        }
    }

    private static void TryDeleteDir(string? dir)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        catch
        {
            // best effort
        }
    }

    private static void SwapFiles(string a, string b)
    {
        try
        {
            if (!File.Exists(a) || !File.Exists(b)) return;
            var temp = a + ".swap";
            File.Move(a, temp, overwrite: true);
            File.Move(b, a, overwrite: true);
            File.Move(temp, b, overwrite: true);
        }
        catch
        {
            // best effort; labels remain the fallback
        }
    }

    private static async Task LoadPeaksAsync(StemRowControl row)
    {
        if (row.FilePath is not { Length: > 0 } path) return;
        try
        {
            var peaks = await Task.Run(() => AnalyzePeaks(path, 48));
            row.SetPeaks(peaks);
        }
        catch
        {
            // waveform preview is optional
        }
    }

    private void SetStemVisuals(bool active)
    {
        foreach (var row in AllStemRows())
            row.SetActive(active);
    }

    private void ResetOutputs()
    {
        _player.Stop();
        _isPlaying = false;
        _playingPath = null;
        foreach (var row in AllStemRows())
            row.Reset();
        ReadyText.Visibility = Visibility.Collapsed;
        ClearButton.IsEnabled = false;
        StatusText.Visibility = Visibility.Collapsed;
        ProgressBar.Visibility = Visibility.Hidden;
        ProgressBar.Value = 0;
        UpdateStemMode();
    }

    private void ClearButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_running) ResetOutputs();
    }

    private void InputPlayButton_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(_inputPath)) PlayFile(_inputPath);
    }

    private void PlayFile(string path)
    {
        if (_isPlaying && string.Equals(_playingPath, path, StringComparison.OrdinalIgnoreCase))
        {
            _player.Pause();
            _isPlaying = false;
            return;
        }
        _player.Open(new Uri(path));
        _player.Play();
        _playingPath = path;
        _isPlaying = true;
    }

    private void OutputFolderButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose output folder",
            InitialDirectory = _outputDir ?? "",
        };
        if (dialog.ShowDialog(this) == true)
        {
            _outputDir = dialog.FolderName;
            Directory.CreateDirectory(_outputDir);
            OutputPathText.Text = _outputDir;
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files)
            await LoadInputAsync(files[0]);
    }

    private static string FormatTime(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");

    private void CaptureScreenshot(string path) => CaptureWindow(this, path);

    private static void CaptureWindow(Window window, string path)
    {
        window.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        var width = Math.Max(1, (int)Math.Round(window.ActualWidth * dpi.DpiScaleX));
        var height = Math.Max(1, (int)Math.Round(window.ActualHeight * dpi.DpiScaleY));
        var bitmap = new RenderTargetBitmap(width, height, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        using var stream = File.Create(path);
        encoder.Save(stream);
        Debug.WriteLine($"Screenshot: {path}");
    }

    private sealed class ModelItem
    {
        public ModelItem(string name, string path)
        {
            Name = name;
            FilePath = path;
        }

        public string Name { get; }
        public string FilePath { get; }
        public Uvr6BackendModel? BackendModel { get; init; }
        public bool IsBackend => BackendModel != null;
        public int StemCount => IsBackend
            ? (BackendModel!.Method == "demucs" ? 4 : 2)
            : Path.GetFileName(FilePath).Contains("htdemucs", StringComparison.OrdinalIgnoreCase) ? 4 : 2;
        public bool IsInstrumental => IsBackend
            ? BackendModel!.Name.Contains("inst", StringComparison.OrdinalIgnoreCase) ||
              BackendModel.Name.Contains("instrumental", StringComparison.OrdinalIgnoreCase)
            : ModelCatalog.IsInstrumental(FilePath);
        public override string ToString() => Name;
    }
}
