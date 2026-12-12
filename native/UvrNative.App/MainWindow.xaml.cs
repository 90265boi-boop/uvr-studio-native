using System.Diagnostics;
using System.IO;
using System.Windows;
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
    private string? _argDownload;
    private int? _argShotDelay;
    private bool _argAuto;
    private bool _argSample;
    private bool _argVocalsOnly;
    private bool _argInstrumentalOnly;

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
        SampleModeCheck.IsChecked = _argSample;
        VocalsOnlyCheck.IsChecked = _argVocalsOnly;
        InstrumentalOnlyCheck.IsChecked = _argInstrumentalOnly;

        if (!string.IsNullOrWhiteSpace(_argModel) &&
            _argModel.Contains("htdemucs", StringComparison.OrdinalIgnoreCase))
        {
            _suppressProcess = true;
            ProcessCombo.SelectedIndex = 1;
            _suppressProcess = false;
        }

        Log("window loaded");
        LoadModels();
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
            var settings = new SettingsWindow(_outputDir ?? SettingsStore.Current.OutputDirectory,
                SettingsStore.Current.ModelDirectory) { Owner = this };
            settings.Show();
            await Task.Delay(800);
            CaptureWindow(settings, _argSettingsShot);
            settings.Close();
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
        var previous = (ModelCombo.SelectedItem as ModelItem)?.FilePath;
        ModelCombo.Items.Clear();
        var wantDemucs = ProcessCombo.SelectedIndex == 1;
        var models = ModelLocator.FindAll()
            .Where(file => Path.GetFileName(file).Contains("htdemucs", StringComparison.OrdinalIgnoreCase) == wantDemucs)
            .ToList();
        if (models.Count == 0)
        {
            ModelCombo.Items.Add(new ModelItem(
                wantDemucs ? "未找到 HTDemucs 模型" : "未找到 MDX-Net 模型", ""));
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

    private static string DisplayNameFor(string path)
    {
        var file = Path.GetFileName(path);
        return file.ToLowerInvariant() switch
        {
            "htdemucs.onnx" => "HTDemucs",
            "kim_vocal_2.onnx" => "Kim Vocal 2",
            "kim_inst.onnx" => "Kim Inst",
            "uvr-mdx-net-voc_ft.onnx" => "UVR-MDX-NET Voc FT",
            "uvr_mdxnet_main.onnx" => "UVR-MDX-NET Main",
            "uvr-mdx-net-inst_hq_3.onnx" => "UVR-MDX-NET Inst HQ 3",
            "uvr_mdxnet_kara_2.onnx" => "UVR-MDX-NET Karaoke 2",
            "kuielab_a_vocals.onnx" => "Kuielab A Vocals",
            "kuielab_a_other.onnx" => "Kuielab A Other",
            _ => file,
        };
    }

    private void ModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _running) return;
        UpdateStemMode();
        ResetOutputs();
    }

    private void ProcessCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _suppressProcess || _running) return;
        LoadModels();
    }

    private void UpdateStemMode()
    {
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

    private void ConfigureStemRows()
    {
        VocalsRow.Configure("人声", (Geometry)FindResource("IconMic"), (Brush)FindResource("AccentBrush"));
        InstrumentalRow.Configure("伴奏", (Geometry)FindResource("IconMusic"), (Brush)FindResource("InstrumentalBrush"));
        DrumsRow.Configure("鼓", (Geometry)FindResource("IconDrum"), (Brush)FindResource("DrumsBrush"));
        BassRow.Configure("贝斯", (Geometry)FindResource("IconMusic"), (Brush)FindResource("BassBrush"));
        OtherRow.Configure("其他", (Geometry)FindResource("IconLayers"), (Brush)FindResource("OtherBrush"));

        foreach (var row in AllStemRows())
            row.PlayRequested += (_, _) =>
            {
                if (row.FilePath is { Length: > 0 } path) PlayFile(path);
            };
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
        var dialog = new ModelManagerWindow { Owner = this };
        dialog.ShowDialog();
        if (!string.IsNullOrWhiteSpace(dialog.SelectedModel))
        {
            _suppressProcess = true;
            ProcessCombo.SelectedIndex = dialog.SelectedModel.Contains("htdemucs", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _suppressProcess = false;
        }
        LoadModels(dialog.SelectedModel);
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
            UpdateButton.Tag = release.Url;
            UpdateBanner.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            Log("update check error: " + ex);
        }
    }

    private void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateButton.Tag is string url)
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private void DismissUpdate_Click(object sender, RoutedEventArgs e) => UpdateBanner.Visibility = Visibility.Collapsed;

    private void NavSettings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(_outputDir ?? SettingsStore.Current.OutputDirectory,
            SettingsStore.Current.ModelDirectory) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _outputDir = SettingsStore.Current.OutputDirectory;
            OutputPathText.Text = _outputDir;
            LoadModels();
        }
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
        if (ModelCombo.SelectedItem is not ModelItem { FilePath.Length: > 0 } model)
        {
            MessageBox.Show(this, "没有可用的 ONNX 模型。", "UVR Studio",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_outputDir)) return;

        _running = true;
        PrimaryButton.IsEnabled = false;
        PrimaryButton.Content = "分离中…";
        ModelCombo.IsEnabled = false;
        ProcessCombo.IsEnabled = false;
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.Value = 0;
        StatusText.Visibility = Visibility.Visible;
        StatusText.Text = "0%";
        ClearButton.IsEnabled = false;
        ReadyText.Visibility = Visibility.Collapsed;
        SetStemVisuals(false);

        var disableNoise = NoiseCheck.IsChecked != true;
        var chunkSize = ChunkCombo.SelectedItem is int selectedChunk ? selectedChunk : 15;
        var demucs = model.StemCount == 4;
        var overlap = OverlapCombo.SelectedItem is int overlapValue ? overlapValue : 8;
        var margin = (int)Math.Round(overlap * 44100.0 / 8.0);
        var enableGpu = GpuCheck.IsChecked == true;
        var vocalsOnly = VocalsOnlyCheck.IsChecked == true;
        var instrumentalOnly = InstrumentalOnlyCheck.IsChecked == true;
        var sampleMode = SampleModeCheck.IsChecked == true;
        string? sampleInput = null;
        var jobInput = _inputPath!;
        var outputDuration = _inputDuration;
        var progress = new Progress<(double Percent, string Status)>(p =>
        {
            ProgressBar.Value = Math.Clamp(p.Percent, 0, 100);
            StatusText.Text = $"{p.Percent:F0}%";
        });

        try
        {
            if (sampleMode)
            {
                sampleInput = await Task.Run(() => CreateSampleInput(_inputPath!, 30));
                jobInput = sampleInput;
                outputDuration = TimeSpan.FromSeconds(Math.Min(30, _inputDuration.TotalSeconds));
            }

            Log($"separating input={jobInput} model={model.FilePath} output={_outputDir} demucs={demucs}");
            if (demucs)
            {
                var targetStems = HTDemucsStem.All;
                if (vocalsOnly && !instrumentalOnly) targetStems = HTDemucsStem.Vocals;
                else if (instrumentalOnly && !vocalsOnly)
                    targetStems = HTDemucsStem.Drums | HTDemucsStem.Bass | HTDemucsStem.Other;

                var result = await Task.Run(() =>
                {
                    var options = new HTDemucsSeparationOptions
                    {
                        ModelPath = model.FilePath,
                        OutputDirectory = _outputDir,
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
                var result = await Task.Run(() =>
                {
                    var options = new SimpleSeparationOptions
                    {
                        ModelPath = model.FilePath,
                        OutputDirectory = _outputDir,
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
                var modelBase = Path.GetFileNameWithoutExtension(model.FilePath);
                var outputInVocals = string.Compare(modelBase, "DEFAULT", StringComparison.OrdinalIgnoreCase) >= 0;
                var vocalsInVocalsFile = model.IsInstrumental ? !outputInVocals : outputInVocals;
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

            ReadyText.Visibility = Visibility.Visible;
            ClearButton.IsEnabled = true;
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
            PrimaryButton.IsEnabled = true;
            PrimaryButton.Content = "开始分离";
            ModelCombo.IsEnabled = true;
            ProcessCombo.IsEnabled = true;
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
        public int StemCount => Path.GetFileName(FilePath)
            .Contains("htdemucs", StringComparison.OrdinalIgnoreCase) ? 4 : 2;
        public bool IsInstrumental => ModelCatalog.IsInstrumental(FilePath);
        public override string ToString() => Name;
    }
}
