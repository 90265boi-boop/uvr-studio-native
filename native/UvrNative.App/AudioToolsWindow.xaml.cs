using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace UvrNative.App;

public partial class AudioToolsWindow : Window
{
    public ObservableCollection<MixFileRow> MixRows { get; } = new();

    private string? _stretchInput;
    private string? _pitchInput;
    private string _outputDir;
    private bool _busy;

    public AudioToolsWindow()
    {
        InitializeComponent();
        _outputDir = SettingsStore.Current.OutputDirectory;
        Directory.CreateDirectory(_outputDir);
        OutputDirText.Text = _outputDir;
        MixList.ItemsSource = MixRows;
        StretchSlider.Value = Math.Clamp(SettingsStore.GetDouble("time_stretch_rate", 0.75), StretchSlider.Minimum, StretchSlider.Maximum);
        PitchSlider.Value = Math.Clamp(SettingsStore.GetDouble("pitch_rate", 2.0), PitchSlider.Minimum, PitchSlider.Maximum);
        KeepDurationCheck.IsChecked = SettingsStore.GetBool("is_time_correction", true);
        UpdateMixEmpty();
        UpdatePanels();
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => WindowsEffects.Apply(this);

    private void ToolCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded && MixPanel == null) return;
        UpdatePanels();
    }

    private void UpdatePanels()
    {
        if (MixPanel == null) return;
        var index = ToolCombo.SelectedIndex;
        MixPanel.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        StretchPanel.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        PitchPanel.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
        if (index is >= 0 and <= 2)
        {
            SettingsStore.SetValue("chosen_audio_tool", index switch
            {
                0 => "Manual Ensemble",
                1 => "Time Stretch",
                _ => "Change Pitch",
            });
            SettingsStore.Save();
        }
    }

    private void UpdateMixEmpty() =>
        MixEmptyText.Visibility = MixRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void PickMixFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择要混合的音频文件",
            Filter = "音频文件|*.wav;*.mp3;*.flac|所有文件|*.*",
            Multiselect = true,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true) return;
        foreach (var file in dialog.FileNames)
        {
            if (MixRows.Any(r => r.FilePath.Equals(file, StringComparison.OrdinalIgnoreCase))) continue;
            MixRows.Add(new MixFileRow(file));
        }
        UpdateMixEmpty();
    }

    private void RemoveMixFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MixFileRow row })
        {
            MixRows.Remove(row);
            UpdateMixEmpty();
        }
    }

    private void ClearMix_Click(object sender, RoutedEventArgs e)
    {
        MixRows.Clear();
        UpdateMixEmpty();
    }

    private void PickStretchInput_Click(object sender, RoutedEventArgs e)
    {
        var file = PickAudioFile();
        if (file == null) return;
        _stretchInput = file;
        StretchInputText.Text = Path.GetFileName(file);
        StretchInputText.ToolTip = file;
    }

    private void PickPitchInput_Click(object sender, RoutedEventArgs e)
    {
        var file = PickAudioFile();
        if (file == null) return;
        _pitchInput = file;
        PitchInputText.Text = Path.GetFileName(file);
        PitchInputText.ToolTip = file;
    }

    private string? PickAudioFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择音频文件",
            Filter = "音频文件|*.wav;*.mp3;*.flac|所有文件|*.*",
            CheckFileExists = true,
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void StretchSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (StretchValueText == null) return;
        StretchValueText.Text = "×" + e.NewValue.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private void PitchSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (PitchValueText == null) return;
        var value = (int)Math.Round(e.NewValue);
        var text = value > 0 ? $"+{value:0.#} 半音" : $"{value:0.#} 半音";
        PitchValueText.Text = text;
    }

    private void ChangeOutput_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择输出目录", InitialDirectory = _outputDir };
        if (dialog.ShowDialog(this) != true) return;
        _outputDir = dialog.FolderName;
        Directory.CreateDirectory(_outputDir);
        OutputDirText.Text = _outputDir;
        SettingsStore.Current.OutputDirectory = _outputDir;
        SettingsStore.Save();
    }

    private void OpenOutput_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_outputDir);
        Process.Start(new ProcessStartInfo("explorer.exe", _outputDir) { UseShellExecute = true });
    }

    private async void RunButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var tool = ToolCombo.SelectedIndex;
        if (tool == 0)
        {
            if (MixRows.Count < 2)
            {
                StatusText.Text = "手动合奏需要至少 2 个音频文件。";
                return;
            }
        }
        else if (tool == 1 && string.IsNullOrWhiteSpace(_stretchInput))
        {
            StatusText.Text = "请先选择要变速的音频文件。";
            return;
        }
        else if (tool == 2 && string.IsNullOrWhiteSpace(_pitchInput))
        {
            StatusText.Text = "请先选择要变调的音频文件。";
            return;
        }

        SettingsStore.SetValue("time_stretch_rate", StretchSlider.Value);
        SettingsStore.SetValue("pitch_rate", PitchSlider.Value);
        SettingsStore.SetValue("is_time_correction", KeepDurationCheck.IsChecked == true);
        SettingsStore.Save();

        _busy = true;
        RunButton.IsEnabled = false;
        ToolCombo.IsEnabled = false;
        ToolProgress.Visibility = Visibility.Visible;
        StatusText.Text = "处理中…";

        try
        {
            var ratio = StretchSlider.Value;
            var semitones = Math.Round(PitchSlider.Value);
            var keepDuration = KeepDurationCheck.IsChecked == true;
            var mixItems = MixRows.Select(r => (r.FilePath, r.Weight)).ToList();
            var stretchInput = _stretchInput;
            var pitchInput = _pitchInput;
            var outputDir = _outputDir;

            var resultPath = await Task.Run(() =>
            {
                switch (tool)
                {
                    case 0:
                    {
                        var buffers = mixItems.Select(x => (AudioToolkit.Read(x.FilePath), (double)x.Weight)).ToList();
                        var mixed = AudioToolkit.Mix(buffers);
                        var first = mixItems[0].FilePath;
                        var outPath = AudioToolkit.UniqueOutputPath(outputDir,
                            Path.GetFileNameWithoutExtension(first) + "_ensemble");
                        AudioToolkit.WriteWav16(outPath, mixed);
                        AudioToolkit.ApplyOutputLevels(new[] { outPath });
                        return outPath;
                    }
                    case 1:
                    {
                        var audio = AudioToolkit.Read(stretchInput!);
                        var stretched = AudioToolkit.TimeStretch(audio, ratio);
                        var outPath = AudioToolkit.UniqueOutputPath(outputDir,
                            Path.GetFileNameWithoutExtension(stretchInput!) + "_stretched_" +
                            ratio.ToString("0.##", CultureInfo.InvariantCulture) + "x");
                        AudioToolkit.WriteWav16(outPath, stretched);
                        AudioToolkit.ApplyOutputLevels(new[] { outPath });
                        return outPath;
                    }
                    default:
                    {
                        var audio = AudioToolkit.Read(pitchInput!);
                        var pitched = AudioToolkit.PitchShift(audio, semitones, keepDuration);
                        var sign = semitones >= 0 ? "up" : "down";
                        var st = Math.Abs(semitones).ToString("0.##", CultureInfo.InvariantCulture);
                        var outPath = AudioToolkit.UniqueOutputPath(outputDir,
                            Path.GetFileNameWithoutExtension(pitchInput!) + $"_pitch_{sign}{st}st");
                        AudioToolkit.WriteWav16(outPath, pitched);
                        AudioToolkit.ApplyOutputLevels(new[] { outPath });
                        return outPath;
                    }
                }
            });

            StatusText.Text = $"完成：{resultPath}";
            StatusText.ToolTip = resultPath;
        }
        catch (Exception ex)
        {
            StatusText.Text = $"处理失败：{ex.Message}";
            MessageBox.Show(this, ex.Message, "音频工具", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _busy = false;
            RunButton.IsEnabled = true;
            ToolCombo.IsEnabled = true;
            ToolProgress.Visibility = Visibility.Collapsed;
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        Close();
    }
}
