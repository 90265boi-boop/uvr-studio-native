using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace UvrNative.App;

public partial class SettingsGuideWindow : Window
{
    private SettingPage? _currentPage;
    private IReadOnlyList<SettingPage> _allPages = SettingsSchema.Pages;

    public SettingsGuideWindow()
    {
        InitializeComponent();
        PageList.ItemsSource = _allPages;
    }

    private void PageSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = PageSearchBox.Text.Trim();
        if (PageSearchPlaceholder != null)
            PageSearchPlaceholder.Visibility = string.IsNullOrEmpty(PageSearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (query.Length == 0)
        {
            PageList.ItemsSource = _allPages;
            return;
        }
        var filtered = _allPages.Where(page =>
            page.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            page.Intro.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            page.Sections.Any(section =>
                section.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                section.Fields.Any(field =>
                    field.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    field.Key.Contains(query, StringComparison.OrdinalIgnoreCase)))).ToList();
        PageList.ItemsSource = filtered;
        if (filtered.Count > 0 && (PageList.SelectedItem == null || !filtered.Contains(PageList.SelectedItem)))
            PageList.SelectedIndex = 0;
        else if (filtered.Count == 0)
            _currentPage = null;
    }

    private void Window_SourceInitialized(object? sender, EventArgs e) => WindowsEffects.Apply(this);

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        PageList.SelectedIndex = 0;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SettingsStore.Save();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void PageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PageList.SelectedItem is SettingPage page)
            BuildPage(page);
    }

    private void BuildPage(SettingPage page)
    {
        _currentPage = page;
        PageContent.Children.Clear();
        PageTitleText.Text = page.Title;
        PageIntroText.Text = page.Intro;

        if (page.Title.StartsWith("常规", StringComparison.Ordinal))
            BuildFoldersSection();

        if (IsPartiallyUnwired(page))
        {
            var warning = new TextBlock
            {
                Text = "提示：该页面中部分架构或工具的推理尚未接入原生引擎；这些设置会被保存，但可能不会影响当前原生处理结果。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 4),
            };
            warning.SetResourceReference(StyleProperty, "MetaFaint");
            PageContent.Children.Add(warning);
        }

        foreach (var section in page.Sections)
        {
            AddSectionTitle(section.Title, section.Note);
            foreach (var field in section.Fields)
                PageContent.Children.Add(BuildField(field));
        }

        if (page.Actions is { Count: > 0 })
        {
            AddSectionTitle("操作", null);
            foreach (var action in page.Actions)
                PageContent.Children.Add(BuildAction(action));
        }

        ResetPageButton.Visibility = page.Sections.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildFoldersSection()
    {
        AddSectionTitle("本地目录", "UVR Studio 的模型与输出位置（保留原有设置）。");
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        panel.Children.Add(BuildPathRow("模型目录", () => SettingsStore.Current.ModelDirectory,
            value =>
            {
                SettingsStore.Current.ModelDirectory = value;
                SettingsStore.Save();
            }, isModel: true));
        panel.Children.Add(BuildPathRow("输出目录", () => SettingsStore.Current.OutputDirectory,
            value =>
            {
                SettingsStore.Current.OutputDirectory = value;
                SettingsStore.Save();
            }, isModel: false));

        PageContent.Children.Add(panel);
    }

    private FrameworkElement BuildPathRow(string label, Func<string> getter, Action<string> setter, bool isModel)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labelText = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
        labelText.SetResourceReference(StyleProperty, "Meta");
        grid.Children.Add(labelText);

        var box = new TextBox
        {
            Text = getter(),
            Height = 32,
            // accessible name set below for screen readers
            Padding = new Thickness(8, 5, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        box.SetResourceReference(BackgroundProperty, "Surface2Brush");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.SetResourceReference(BorderBrushProperty, "LineSoftBrush");
        AutomationProperties.SetName(box, label);
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);

        var browse = new Button { Content = "更改", Width = 76, Height = 32 };
        browse.SetResourceReference(StyleProperty, "SubtleButton");
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog { Title = $"选择{label}", InitialDirectory = getter() };
            if (dialog.ShowDialog(this) != true) return;
            Directory.CreateDirectory(dialog.FolderName);
            box.Text = dialog.FolderName;
            setter(dialog.FolderName);
            StatusText.Text = $"{label}已更新";
        };
        Grid.SetColumn(browse, 2);
        grid.Children.Add(browse);

        box.LostFocus += (_, _) =>
        {
            var value = box.Text.Trim();
            if (string.IsNullOrWhiteSpace(value)) { box.Text = getter(); return; }
            try
            {
                Directory.CreateDirectory(value);
                setter(value);
                box.Text = value;
            }
            catch
            {
                box.Text = getter();
            }
        };
        return grid;
    }

    private static bool IsPartiallyUnwired(SettingPage page) =>
        page.Title.Contains("VR 架构", StringComparison.Ordinal) ||
        page.Title.Contains("Roformer", StringComparison.Ordinal) ||
        page.Title.Contains("次级模型", StringComparison.Ordinal) ||
        page.Title.Contains("预处理", StringComparison.Ordinal) ||
        page.Title.Contains("Align", StringComparison.Ordinal) ||
        page.Title.Contains("Time Stretch", StringComparison.Ordinal) ||
        page.Title.Contains("其他音频工具", StringComparison.Ordinal);

    private void AddSectionTitle(string title, string? note)
    {
        var heading = new TextBlock
        {
            Text = title,
            Margin = new Thickness(0, 14, 0, 6),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
        };
        heading.SetResourceReference(ForegroundProperty, "TextBrush");
        PageContent.Children.Add(heading);
        if (!string.IsNullOrWhiteSpace(note))
        {
            var noteText = new TextBlock
            {
                Text = note,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            };
            noteText.SetResourceReference(StyleProperty, "MetaFaint");
            PageContent.Children.Add(noteText);
        }
    }

    private FrameworkElement BuildAction(SettingField action)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (!string.IsNullOrWhiteSpace(action.Note))
        {
            var note = new TextBlock { Text = action.Label + " — " + action.Note, TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center };
            note.SetResourceReference(StyleProperty, "Meta");
            grid.Children.Add(note);
        }
        var button = new Button
        {
            Content = string.IsNullOrWhiteSpace(action.Note) ? action.Label : "执行",
            Style = (Style)FindResource("SubtleButton"),
            Height = 32,
            MinWidth = 76,
            Padding = new Thickness(12, 0, 12, 0),
        };
        Grid.SetColumn(button, 1);
        button.Click += (_, _) => ExecuteAction(action.ActionId ?? "");
        grid.Children.Add(button);
        return grid;
    }

    private FrameworkElement BuildField(SettingField field)
    {
        if (field.Kind == SettingKind.Toggle)
        {
            var toggleOuter = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
            toggleOuter.Children.Add(BuildToggle(field));
            if (!string.IsNullOrWhiteSpace(field.Note))
            {
                var toggleNote = new TextBlock
                {
                    Text = field.Note,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(24, 3, 0, 0),
                };
                toggleNote.SetResourceReference(StyleProperty, "MetaFaint");
                toggleOuter.Children.Add(toggleNote);
            }
            return toggleOuter;
        }

        var outer = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var label = new TextBlock
        {
            Text = field.Label,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 12, 0),
        };
        label.SetResourceReference(StyleProperty, "Meta");
        row.Children.Add(label);

        FrameworkElement control = field.Kind switch
        {
            SettingKind.Toggle => BuildToggle(field),
            SettingKind.Choice => BuildChoice(field),
            SettingKind.Number => BuildNumber(field),
            _ => BuildText(field),
        };
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        outer.Children.Add(row);

        if (!string.IsNullOrWhiteSpace(field.Note))
        {
            var note = new TextBlock
            {
                Text = field.Note,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(320, 3, 0, 0),
            };
            note.SetResourceReference(StyleProperty, "MetaFaint");
            outer.Children.Add(note);
        }
        return outer;
    }

    private FrameworkElement BuildToggle(SettingField field)
    {
        var checkBox = new CheckBox
        {
            Content = field.Label,
            IsChecked = SettingsStore.GetBool(field.Key, field.Default is bool b && b),
            Style = (Style)FindResource("FluentCheckBox"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(checkBox, field.Label);
        checkBox.Checked += (_, _) => SetSetting(field, true);
        checkBox.Unchecked += (_, _) => SetSetting(field, false);
        return checkBox;
    }

    private FrameworkElement BuildChoice(SettingField field)
    {
        var options = field.Options ?? Array.Empty<ChoiceOption>();
        var combo = new ComboBox
        {
            ItemsSource = options,
            DisplayMemberPath = "Label",
            Width = 300,
            Height = 34,
            Style = (Style)FindResource("FluentComboBox"),
        };
        AutomationProperties.SetName(combo, field.Label);
        var current = SettingsStore.GetString(field.Key, OptionValueToString(field, field.Default));
        var selected = options.FirstOrDefault(o => ValueMatches(field, o.Value, current)) ?? options.FirstOrDefault();
        combo.SelectedItem = selected;
        combo.SelectionChanged += (_, _) =>
        {
            if (!combo.IsLoaded) return;
            if (combo.SelectedItem is ChoiceOption option)
            {
                object value = ConvertOptionValue(field, option.Value);
                SetSetting(field, value);
            }
        };
        return combo;
    }

    private FrameworkElement BuildNumber(SettingField field)
    {
        var fallback = field.Default is double d ? d : field.Default is int i ? i : 0.0;
        var current = SettingsStore.GetDouble(field.Key, fallback);
        var box = new TextBox
        {
            Text = FormatNumber(field, current),
            Width = 160,
            Height = 32,
            Padding = new Thickness(8, 5, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        box.SetResourceReference(BackgroundProperty, "Surface2Brush");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.SetResourceReference(BorderBrushProperty, "LineSoftBrush");
        AutomationProperties.SetName(box, field.Label);
        void Commit()
        {
            if (!double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
                !double.TryParse(box.Text.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            {
                box.Text = FormatNumber(field, SettingsStore.GetDouble(field.Key, fallback));
                return;
            }
            if (field.Min.HasValue) value = Math.Max(field.Min.Value, value);
            if (field.Max.HasValue) value = Math.Min(field.Max.Value, value);
            if (field.Decimals > 0) value = Math.Round(value, field.Decimals);
            object stored = field.Default is int ? (object)(int)Math.Round(value) : value;
            SetSetting(field, stored);
            box.Text = FormatNumber(field, value);
        }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); box.SelectAll(); }
        };
        return box;
    }

    private FrameworkElement BuildText(SettingField field)
    {
        var box = new TextBox
        {
            Text = SettingsStore.GetString(field.Key, field.Default?.ToString() ?? ""),
            Width = 360,
            Height = 32,
            Padding = new Thickness(8, 5, 8, 0),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        box.SetResourceReference(BackgroundProperty, "Surface2Brush");
        box.SetResourceReference(ForegroundProperty, "TextBrush");
        box.SetResourceReference(BorderBrushProperty, "LineSoftBrush");
        AutomationProperties.SetName(box, field.Label);
        void Commit() => SetSetting(field, box.Text.Trim());
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Commit(); box.SelectAll(); }
        };
        return box;
    }

    private static string OptionValueToString(SettingField field, object? value) =>
        value == null ? "" : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

    private static string FormatNumber(SettingField field, double value) =>
        field.Decimals > 0
            ? value.ToString("F" + field.Decimals, CultureInfo.InvariantCulture)
            : Math.Round(value).ToString(CultureInfo.InvariantCulture);

    private static bool ValueMatches(SettingField field, string optionValue, string current)
    {
        if (field.Default is double || field.Default is int)
        {
            return double.TryParse(optionValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) &&
                   double.TryParse(current, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) &&
                   Math.Abs(a - b) < 0.0001;
        }
        return string.Equals(optionValue, current, StringComparison.OrdinalIgnoreCase);
    }

    private static object ConvertOptionValue(SettingField field, string optionValue)
    {
        if (field.Default is int)
            return int.TryParse(optionValue, out var i) ? i : 0;
        if (field.Default is double)
            return double.TryParse(optionValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0;
        return optionValue;
    }

    private void SetSetting(SettingField field, object? value)
    {
        SettingsStore.SetValue(field.Key, value);
        SettingsStore.Save();
        StatusText.Text = $"已保存：{field.Label}";
        ApplySideEffect(field.Key);
    }

    private void ApplySideEffect(string key)
    {
        // Theme and UI changes take effect at startup; other settings are read when a run starts.
        if (key is "ui_theme" or "is_gpu_conversion" or "model_sample_mode" or "model_sample_mode_duration")
            StatusText.Text += "（重新开始处理或重启后生效）";
    }

    private void ResetPageButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentPage == null) return;
        var keys = _currentPage.Sections.SelectMany(s => s.Fields).Select(f => f.Key)
            .Where(k => !string.IsNullOrWhiteSpace(k)).Distinct().ToList();
        if (keys.Count == 0) return;
        var confirm = MessageBox.Show(this, $"将“{_currentPage.Title}”页的设置恢复为默认值？", "设置指南",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;
        foreach (var key in keys) SettingsStore.ResetKey(key);
        SettingsStore.Save();
        BuildPage(_currentPage);
        StatusText.Text = "本页设置已恢复默认值";
    }

    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesInteractiveAsync();

    /// <summary>Checks GitHub Releases and, if a newer version exists, offers to open the release page.</summary>
    private async Task CheckForUpdatesInteractiveAsync()
    {
        CheckUpdateButton.IsEnabled = false;
        StatusText.Text = "正在检查更新…";
        try
        {
            var latest = await UpdateService.GetLatestAsync();
            if (latest is not { } release)
            {
                StatusText.Text = "未能获取最新版本信息";
                MessageBox.Show(this, "未能获取最新版本信息，请检查网络连接后重试。", "检查更新",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var isNewer = Version.TryParse(release.Tag.TrimStart('v', 'V'), out var latestVersion) &&
                          Version.TryParse(AppInfo.Version, out var currentVersion) &&
                          latestVersion > currentVersion;
            if (isNewer)
            {
                StatusText.Text = $"发现新版本 {release.Tag}";
                if (release.HasInstaller)
                {
                    var answer = MessageBox.Show(this,
                        $"发现新版本 {release.Tag}（当前版本 v{AppInfo.Version}）。\n\n是(Y)：立即下载安装包并应用内更新（完成后自动重启，保留 models 与 settings.json）\n否(N)：打开 GitHub Release 页面手动下载\n取消：暂不更新",
                        "检查更新", MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
                    if (answer == MessageBoxResult.Yes)
                    {
                        var progress = new Progress<double>(p => StatusText.Text = $"正在下载 {release.Tag}… {p:0}%");
                        await UpdateService.StartInAppUpdateAsync(release, AppContext.BaseDirectory, progress);
                        StatusText.Text = $"正在安装 {release.Tag}…";
                        Application.Current.Shutdown();
                        return;
                    }
                    if (answer == MessageBoxResult.No)
                    {
                        Process.Start(new ProcessStartInfo(release.PageUrl) { UseShellExecute = true });
                        StatusText.Text = $"已在浏览器打开发布页面：{release.Tag}";
                    }
                }
                else
                {
                    var answer = MessageBox.Show(this,
                        $"发现新版本 {release.Tag}（当前版本 v{AppInfo.Version}）。\n\n该版本没有提供 .exe 安装包，是否打开 GitHub Release 页面下载便携包？",
                        "检查更新", MessageBoxButton.YesNo, MessageBoxImage.Information);
                    if (answer == MessageBoxResult.Yes)
                    {
                        Process.Start(new ProcessStartInfo(release.PageUrl) { UseShellExecute = true });
                        StatusText.Text = $"已在浏览器打开发布页面：{release.Tag}";
                    }
                }
            }
            else
            {
                StatusText.Text = $"当前已是最新版本 v{AppInfo.Version}";
                MessageBox.Show(this, $"当前已是最新版本 v{AppInfo.Version}。", "检查更新",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = "检查更新失败";
            MessageBox.Show(this, $"检查更新失败：\n{ex.Message}", "检查更新",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    private async void ExecuteAction(string actionId)
    {
        try
        {
            switch (actionId)
            {
                case "open_app_dir":
                    OpenFolder(AppContext.BaseDirectory);
                    break;
                case "open_model_folder":
                    OpenFolder(ModelLocator.DownloadDir);
                    break;
                case "open_user_data":
                    OpenFolder(AppContext.BaseDirectory);
                    break;
                case "open_logs":
                    OpenFolder(AppContext.BaseDirectory);
                    break;
                case "copy_log_path":
                    Clipboard.SetText(Path.Combine(AppContext.BaseDirectory, "uvr-wpf.log"));
                    StatusText.Text = "日志路径已复制";
                    break;
                case "open_help":
                    Process.Start(new ProcessStartInfo("https://github.com/" + AppInfo.Repository) { UseShellExecute = true });
                    break;
                case "check_updates":
                    await CheckForUpdatesInteractiveAsync();
                    break;
                case "keyboard_shortcuts":
                    MessageBox.Show(this,
                        "常用快捷键 / 操作：\n\n• 拖入音频文件到主窗口即可载入\n• Enter 在数字/文本框内确认输入\n• 空格或播放按钮试听输入和输出音轨\n• 主界面左侧：分离、输出目录、模型管理、音频工具、设置\n",
                        "键盘快捷键", MessageBoxButton.OK, MessageBoxImage.Information);
                    break;
                case "reset_all":
                    if (MessageBox.Show(this, "将全部设置恢复为 UVR6 v6.0.3 默认值（保留输入/输出目录）？", "设置指南",
                            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    SettingsStore.ResetAll();
                    if (_currentPage != null) BuildPage(_currentPage);
                    StatusText.Text = "全部设置已恢复默认值";
                    break;
                case "restart_app":
                    var exe = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exe))
                        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                    Application.Current.Shutdown();
                    break;
                case "open_download_center":
                    new ModelManagerWindow { Owner = this }.ShowDialog();
                    break;
                case "open_uvr6_gui":
                {
                    var gui = Uvr6Backend.FindGuiPath();
                    if (string.IsNullOrWhiteSpace(gui))
                    {
                        MessageBox.Show(this,
                            "未找到官方 UVR6 后端。\n\n请先安装官方 UVR6 v6.0.3（UVR_CLI.exe / UVR.exe），或在 settings.json 的 uvr6_cli_path 中填写路径。",
                            "官方 UVR6 后端", MessageBoxButton.OK, MessageBoxImage.Information);
                        break;
                    }
                    Process.Start(new ProcessStartInfo(gui) { UseShellExecute = true });
                    StatusText.Text = "已打开官方 UVR6：" + gui;
                    break;
                }
                case "open_ensemble_models":
                {
                    var dialog = new EnsembleWindow { Owner = this };
                    dialog.ShowDialog();
                    if (dialog.SelectedModels.Count > 0)
                        StatusText.Text = $"已选择 {dialog.SelectedModels.Count} 个合奏模型（在主界面 Ensemble 工作流中可重新选择）";
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "设置指南", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void OpenFolder(string path)
    {
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
    }
}
