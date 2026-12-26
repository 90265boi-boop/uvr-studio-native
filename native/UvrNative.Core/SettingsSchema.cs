namespace UvrNative.App;

public enum SettingKind
{
    Toggle,
    Choice,
    Number,
    Text,
    Action,
}

public sealed record ChoiceOption(string Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record SettingField(
    string Key,
    string Label,
    SettingKind Kind,
    object? Default,
    IReadOnlyList<ChoiceOption>? Options = null,
    double? Min = null,
    double? Max = null,
    double? Step = null,
    int Decimals = 0,
    string? Note = null,
    string? ActionId = null);

public sealed record SettingSection(
    string Title,
    string? Note,
    IReadOnlyList<SettingField> Fields);

public sealed record SettingPage(
    string Title,
    string Intro,
    IReadOnlyList<SettingSection> Sections,
    IReadOnlyList<SettingField>? Actions = null);

/// <summary>
/// UVR6 v6.0.3 settings pages, option values and defaults adopted for UVR Studio Native.
/// Keys, choices and default values follow the official uvr6/settings/schema.py and Settings Guide.
/// </summary>
public static class SettingsSchema
{
    private static readonly string[] OnOff = { "On", "Off" };
    private static readonly string[] WindowOptions = { "Standard", "Long", "Short" };
    private static readonly string[] DetectorOptions = { "Compound", "Percussive", "Soft" };
    private static readonly string[] TransientOptions = { "On", "Off", "Band-limited" };
    private static readonly string[] Qualities = { "Faster", "Finer", "Stem-aware" };

    public static IReadOnlyList<SettingPage> Pages { get; } = BuildPages();

    public static IReadOnlyDictionary<string, SettingField> FieldsByKey { get; } =
        Pages.SelectMany(p => p.Sections.SelectMany(s => s.Fields))
            .Where(f => !string.IsNullOrWhiteSpace(f.Key))
            .GroupBy(f => f.Key)
            .ToDictionary(g => g.Key, g => g.First());

    /// <summary>Official UVR6 state/reserved keys that are not shown in the Settings Guide.</summary>
    public static IReadOnlyDictionary<string, object?> HiddenDefaults { get; } = new Dictionary<string, object?>
    {
        ["DualBatch_inputPaths"] = Array.Empty<string>(),
        ["apollo_model"] = "Choose Model",
        ["audio_tool_inputs"] = Array.Empty<string>(),
        ["audio_tool_ranges"] = new Dictionary<string, object>(),
        ["audiosr_model"] = "Choose Model",
        ["automashup_tracks"] = Array.Empty<object>(),
        ["chosen_audio_tool"] = "Manual Ensemble",
        ["chosen_process_method"] = "MDX-Net",
        ["default_export_path"] = "",
        ["demucs_model"] = "Choose Model",
        ["dual_ranges"] = Array.Empty<object>(),
        ["ensemble_model_weights"] = new Dictionary<string, object>(),
        ["export_path"] = "",
        ["fileOneEntry"] = "",
        ["fileOneEntry_Full"] = "",
        ["fileTwoEntry"] = "",
        ["fileTwoEntry_Full"] = "",
        ["historical_denoiser_model"] = "Choose Model",
        ["input_paths"] = Array.Empty<string>(),
        ["input_ranges"] = new Dictionary<string, object>(),
        ["lastDir"] = null,
        ["last_export_path"] = "",
        ["manual_ensemble_inputs"] = Array.Empty<string>(),
        ["mdx_net_model"] = "Choose Model",
        ["medleyvox_model"] = "Choose Model",
        ["midi_model"] = "Choose Model",
        ["model_hash_table"] = new Dictionary<string, object>(),
        ["universr_model"] = "Choose Model",
        ["user_code"] = "",
        ["vr_model"] = "Choose Model",
        ["is_auto_update_asked"] = false,
        ["is_old_windows_told"] = false,
        ["is_benchmark_mode"] = false,
    };

    public static object? GetDefault(string key)
    {
        if (FieldsByKey.TryGetValue(key, out var field)) return field.Default;
        return HiddenDefaults.TryGetValue(key, out var value) ? value : null;
    }

    private static readonly HashSet<string> LightThemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "UVR Light", "UVR Ultra Light", "UVR Obsidian Light", "UVR Classic Light", "UVR Pearl",
        "UVR Silver", "UVR Seafoam", "UVR Lavender", "UVR Amber Light", "UVR Cobalt Light", "UVR Emerald Light",
    };

    public static bool IsLightTheme(string? themeName) =>
        !string.IsNullOrWhiteSpace(themeName) && LightThemes.Contains(themeName.Trim());

    private static SettingField Toggle(string key, string label, bool value, string? note = null) =>
        new(key, label, SettingKind.Toggle, value, Note: note);

    private static SettingField Choice(string key, string label, string value, string[] options, string? note = null) =>
        new(key, label, SettingKind.Choice, value, options.Select(o => new ChoiceOption(o, o)).ToArray(), Note: note);

    private static SettingField Choice(string key, string label, object value, (string Value, string Label)[] options,
        string? note = null) =>
        new(key, label, SettingKind.Choice, value, options.Select(o => new ChoiceOption(o.Value, o.Label)).ToArray(), Note: note);

    private static SettingField Number(string key, string label, double value, double min, double max, double step = 1,
        int decimals = 0, string? note = null) =>
        new(key, label, SettingKind.Number, value, Min: min, Max: max, Step: step, Decimals: decimals, Note: note);

    private static SettingField Text(string key, string label, string value, string? note = null) =>
        new(key, label, SettingKind.Text, value, Note: note);

    private static SettingField Action(string label, string actionId, string? note = null) =>
        new("", label, SettingKind.Action, null, Note: note, ActionId: actionId);

    private static IReadOnlyList<SettingPage> BuildPages()
    {
        var pages = new List<SettingPage>
        {
            BuildGeneral(),
            BuildDownloadCenter(),
            BuildInstalledModels(),
            BuildVr(),
            BuildMdx(),
            BuildRoformer(),
            BuildDemucs(),
            BuildEnsemble(),
            BuildSecondaryModels(),
            BuildPreProc(),
            BuildAlign(),
            BuildTimePitch(),
            BuildOtherTools(),
            BuildLogs(),
        };
        return pages;
    }

    private static SettingPage BuildGeneral()
    {
        var format = new SettingSection("输出格式", null, new[]
        {
            Choice("save_format", "保存格式", "WAV", new[] { "WAV", "FLAC", "MP3" }),
            Choice("wav_type_set", "WAV 类型", "PCM_16", new[] { "PCM_U8", "PCM_16", "PCM_24", "PCM_32", "32-bit Float", "64-bit Float" }),
            Choice("mp3_bit_set", "MP3 码率", "320k", new[] { "32k", "48k", "64k", "96k", "128k", "160k", "224k", "256k", "320k" }),
            Number("flac_compression_level", "FLAC 压缩等级", 5, 0, 8, 1, 0),
            Toggle("is_preserve_metadata", "保留源文件元数据", true),
        });

        var levels = new SettingSection("输出电平", null, new[]
        {
            Toggle("is_normalization", "归一化输出（Normalize Output）", false),
            Number("normalize_target_db", "归一化目标（dBFS）", 0, -60, 0, 0.5, 1),
            Choice("normalize_mode", "归一化模式", "Linked", new[] { "Linked", "Per Stem" }),
            Toggle("is_limiter", "限幅器（Limiter）", false),
            Number("limiter_ceiling_db", "限幅上限（dBFS）", 0, -20, 0, 0.1, 1),
            Toggle("limiter_true_peak", "BS.1770 真峰值检测", false),
        });

        var general = new SettingSection("常规处理设置", null, new[]
        {
            Toggle("is_save_to_input_path", "保存到输入文件所在目录", false),
            Toggle("is_testing_audio", "测试音频模式", false),
            Toggle("is_add_model_name", "输出文件名附加模型名", false),
            Toggle("is_create_model_folder", "为每个模型创建子目录", false),
            Toggle("is_accept_any_input", "接受任意输入文件类型", false),
            Toggle("is_task_complete", "处理完成后提示（提示音）", false),
            Toggle("help_hints_var", "显示帮助提示", true),
            Toggle("is_auto_update_model_params", "自动更新模型参数", true),
        });

        var device = new SettingSection("设备与性能", null, new[]
        {
            Choice("device_set", "GPU 设备", "Auto", new[] { "Auto", "0", "1", "2", "3", "4", "5", "6", "7", "8" }),
            Toggle("is_gpu_conversion", "GPU 加速（GPU Conversion）", true),
            Toggle("is_use_directml", "使用 DirectML（实验性，非 NVIDIA GPU）", false),
            Choice("performance_profile", "性能配置", "Auto (Recommended)",
                new[] { "Auto (Recommended)", "Conservative Memory", "Maximum Throughput", "Custom" }),
            Choice("gpu_safe_mode", "GPU 安全模式", "Auto (Recommended)", new[] { "Auto (Recommended)", "On", "Off" }),
        });

        var themes = new[]
        {
            "UVR Dark", "UVR Ultra Dark", "UVR Obsidian", "UVR Classic", "UVR Midnight", "UVR Graphite",
            "UVR Teal", "UVR Violet", "UVR Amber", "UVR Cobalt", "UVR Emerald", "UVR Light",
            "UVR Ultra Light", "UVR Obsidian Light", "UVR Classic Light", "UVR Pearl", "UVR Silver",
            "UVR Seafoam", "UVR Lavender", "UVR Amber Light", "UVR Cobalt Light", "UVR Emerald Light",
        };
        var interfaceSection = new SettingSection("界面", null, new[]
        {
            Choice("ui_scale", "文字/界面缩放", 1.0, new[]
            {
                ("0.9", "Compact (0.9)"), ("1.0", "Normal (1.0)"), ("1.15", "Larger (1.15)"),
                ("1.3", "Extra Large (1.3)"), ("1.5", "Huge (1.5)"),
            }),
            Choice("ui_theme", "主题", "UVR Dark", themes),
            Choice("ui_font", "字体", "", new[]
            {
                ("", "主题默认"), ("Plus Jakarta Sans", "Plus Jakarta Sans"), ("Montserrat", "Montserrat"),
                ("Quicksand", "Quicksand"), ("Rajdhani", "Rajdhani"), ("Josefin Sans", "Josefin Sans"),
                ("IBM Plex Sans", "IBM Plex Sans"), ("Inter", "Inter"),
            }),
            Choice("ui_language", "语言", "system", new[]
            {
                ("system", "跟随系统"), ("en", "English"), ("zh", "简体中文"), ("es", "Español"),
                ("fr", "Français"), ("ja", "日本語"), ("ko", "한국어"), ("pt", "Português (Brasil)"),
            }),
            Choice("stop_icon", "停止按钮图标", "Circle", new[] { "Circle", "Square" }),
            Toggle("is_show_advanced_main", "在主窗口展开高级控制", false),
            Toggle("is_animate_banner", "启用横幅动画", true),
            Toggle("is_splash_progress", "启动画面显示进度", true),
            Toggle("is_keep_windows_centered", "窗口保持在主窗口中央", true),
            Toggle("is_open_results_player", "处理完成后打开结果播放器", false),
            Toggle("is_audible_scrub", "拖动波形时播放声音", false),
            Toggle("is_show_timings", "Verbose Mode（显示详细计时）", false),
            Toggle("is_confirm_stop", "停止处理前确认", true),
            Toggle("is_offer_crash_report", "崩溃后提供报告保存", true),
            Toggle("is_daily_count", "统计此副本（无用户信息）", true),
            Toggle("is_auto_update_app", "自动更新应用", true),
            Toggle("is_auto_update_asked", "已询问自动更新", false),
            Toggle("is_old_windows_told", "已提示旧版 Windows", false),
            Toggle("is_benchmark_mode", "基准测试模式（设备同步计时）", false),
        });

        var accessibility = new SettingSection("无障碍", null, new[]
        {
            Toggle("is_reduce_motion", "减少动画", false),
            Toggle("is_screen_reader_announcements", "向屏幕阅读器播报进度", true),
            Toggle("is_high_contrast_outlines", "高对比度轮廓", false),
            Action("键盘快捷键", "keyboard_shortcuts"),
        });

        var sample = new SettingSection("试听模式（Sample Mode）", null, new[]
        {
            Toggle("model_sample_mode", "启用试听模式", false),
            Number("model_sample_mode_duration", "试听时长（秒）", 30, 1, 120, 1, 0),
        });

        var actions = new[]
        {
            Action("打开应用目录", "open_app_dir", "打开 UVR Studio 运行目录"),
            Action("打开模型目录", "open_model_folder", "打开已下载模型所在目录"),
            Action("打开用户数据目录", "open_user_data", "打开设置、日志等用户数据目录"),
            Action("打开帮助文档", "open_help", "打开项目 README 和使用说明"),
            Action("检查更新", "check_updates", "检查 GitHub Releases 是否有新版本"),
            Action("重置全部设置为默认值", "reset_all", "所有设置回到 UVR6 v6.0.3 默认值，输入与输出路径保留"),
            Action("重新启动应用", "restart_app", "保存设置并重新启动 UVR Studio"),
        };

        return new SettingPage("常规 General",
            "常规设置：输出格式与电平、处理行为、GPU 设备、界面、无障碍和试听模式。默认值来自 UVR6 v6.0.3。",
            new[] { format, levels, general, device, interfaceSection, accessibility, sample },
            actions);
    }

    private static SettingPage BuildDownloadCenter() => new(
        "下载中心 Download Center",
        "在下载中心搜索、筛选和安装模型。可下载的模型列表与官方 UVR6 相同的公开 MDX-Net ONNX / HTDemucs 模型。",
        Array.Empty<SettingSection>(),
        new[] { Action("打开下载中心", "open_download_center") });

    private static SettingPage BuildInstalledModels() => new(
        "已安装模型 Installed Models",
        "查看已安装的 ONNX 模型、打开模型目录或导入本地模型；原生引擎不支持的架构可配置并使用官方 UVR6 Python 后端。",
        new[]
        {
            new SettingSection("官方 UVR6 Python 后端",
                "留空时自动检测默认安装目录（%LOCALAPPDATA%\\Programs\\Ultimate Vocal Remover 6\\UVR_CLI.exe）。修改后重新切换后端或重启应用生效。",
                new[]
                {
                    Text("uvr6_cli_path", "UVR_CLI.exe 路径（留空自动检测）", ""),
                    Text("uvr6_models_dir", "官方模型目录（留空使用官方默认目录）", ""),
                }),
        },
        new[]
        {
            Action("打开下载中心 / 模型管理", "open_download_center"),
            Action("打开模型文件夹", "open_model_folder"),
            Action("打开官方 UVR6（Python 后端）", "open_uvr6_gui", "官方后端支持 VR / Roformer / MDX23C / SCNet / Demucs 等完整架构"),
        });

    private static SettingPage BuildVr()
    {
        var f = new SettingSection("VR 架构（VR Architecture）", null, new[]
        {
            Number("window_size", "窗口大小（Window Size）", 512, 32, 8192, 32, 0),
            Number("aggression_setting", "激进程度（Aggression Setting）", 5, -100, 100, 1, 0),
            Text("batch_size", "批大小（Batch Size，Default 或 2–10）", "Default"),
            Number("crop_size", "裁剪大小（Crop Size）", 256, 256, 1024, 256, 0),
            Toggle("is_output_image", "输出频谱图", false),
            Toggle("is_post_process", "后处理", false),
            Toggle("is_high_end_process", "高端处理（High End Process）", false),
            Number("post_process_threshold", "后处理阈值", 0.2, 0, 0.99, 0.05, 2),
        }.Concat(AugmentationFields()).ToArray());
        return new SettingPage("VR 架构", "VR Architecture 模型的推理设置（对应官方 Settings Guide 的 VR Architecture 页）。",
            new[] { f });
    }

    private static SettingField[] AugmentationFields() => new[]
    {
        Toggle("is_tta", "启用 TTA（测试时增强）", false),
        Toggle("is_split_channels", "左右声道分别处理", false),
        Choice("shift_averaging", "Shift Averaging", "Standard", new[] { "Off", "Standard", "BigShifts" }),
        Number("bigshifts_passes", "BigShifts 轮数", 3, 1, 20, 1, 0),
        Number("bigshifts_step", "BigShifts 步长", 1.0, 0.1, 5.0, 0.1, 1),
    };

    private static SettingField[] MdxSharedFields() => new[]
    {
        Number("semitone_shift", "音高偏移（Shift Conversion Pitch）", 0, -20, 20, 1, 1),
        Toggle("is_invert_spec", "频谱反转（Spectral Inversion）", false),
        Toggle("is_demud", "去 muddy（De-mudder）", false),
        Choice("demudder_method", "De-mudder 方法", "Combine Methods",
            new[] { "Phase Rotate", "Phase Remix", "Combine Methods" }),
        Text("mdx_segment_size", "MDX 分段大小（Default 或数值）", "Default"),
    }.Concat(AugmentationFields()).ToArray();

    private static SettingPage BuildMdx()
    {
        var mdx = new SettingSection("MDX-Net", null, new[]
        {
            Text("compensate", "音量补偿（Auto / Calculate / 数值）", "Auto"),
            Choice("overlap_mdx", "重叠（Overlap）", "Default", new[] { "Default", "0.25", "0.5", "0.75", "0.99" }),
            Choice("denoise_option", "输出降噪", "None", new[] { "None", "Standard", "Denoise Model" }),
            Toggle("is_match_frequency_pitch", "匹配频率/音高范围", true),
            Toggle("is_use_onnx_runtime", "使用 ONNX Runtime 运行 ONNX 模型", false),
            Choice("chunks", "分块长度（Chunks）", "Auto", new[]
            {
                "Auto", "1", "5", "10", "15", "20", "25", "30", "35", "40", "45", "50",
                "55", "60", "65", "70", "75", "80", "85", "90", "95", "Full",
            }),
            Choice("margin", "边缘（Margin）", "44100", new[] { "44100", "22050", "11025" }),
            Toggle("is_chunk_mdxnet", "启用 MDX-Net 分块处理", false),
            Toggle("is_denoise", "启用降噪（Denoise）", false),
            Toggle("is_mixer_mode", "Mixer Mode", false),
            Toggle("is_primary_stem_only", "仅主音轨", false),
            Toggle("is_secondary_stem_only", "仅次音轨", false),
            Choice("mdx_stems", "输出音轨（MDX）", "All Stems",
                new[] { "All Stems", "Vocals", "Instrumental", "Other", "Drums", "Bass" }),
        });
        var shared = new SettingSection("共享设置（Shared Settings）", "MDX-Net 与 Roformer & MDX23C 共用这些设置。",
            MdxSharedFields());
        return new SettingPage("MDX-Net", "MDX-Net 模型的推理设置（对应官方 Settings Guide 的 MDX-Net 页）。",
            new[] { mdx, shared });
    }

    private static SettingPage BuildRoformer()
    {
        var f = new SettingSection("Roformer & MDX23C", null, new[]
        {
            Text("mdx_batch_size", "批大小（Batch Size，Default 或 2–10）", "Default"),
            Number("overlap_mdx23", "重叠（Overlap）", 2, 2, 100, 1, 0),
            Toggle("is_mdx_c_seg_def", "使用模型默认分段", true),
            Toggle("is_mdx_c_seg_def_check", "检查模型默认分段", true),
            Toggle("is_use_torch_inference_mode", "使用 Torch 推理模式", false),
            Toggle("is_mdx23_combine_stems", "合并多音轨输出", true),
        });
        var shared = new SettingSection("共享设置（Shared Settings）", "MDX-Net 与 Roformer & MDX23C 共用这些设置。",
            MdxSharedFields());
        return new SettingPage("Roformer & MDX23C", "Roformer / MDX23C / SCNet / Bandit 模型设置页（对应官方 Settings Guide）。",
            new[] { f, shared });
    }

    private static SettingPage BuildDemucs()
    {
        var f = new SettingSection("Demucs", null, new[]
        {
            Text("segment", "分段（Segment，Default 或 1–100）", "Default"),
            Number("shifts", "Shifts", 2, 0, 20, 1, 0),
            Number("overlap", "重叠（Overlap）", 0.25, 0.001, 0.999, 0.05, 3),
            Number("semitone_shift", "音高偏移（Shift Conversion Pitch）", 0, -20, 20, 1, 1),
            Toggle("is_split_mode", "Split Mode", true),
            Toggle("is_demucs_combine_stems", "合并音轨输出", true),
            Toggle("is_invert_spec", "频谱反转", false),
            Choice("chunks_demucs", "分块长度（Chunks）", "Auto", new[]
            {
                "Auto", "1", "5", "10", "15", "20", "25", "30", "35", "40", "45", "50",
                "55", "60", "65", "70", "75", "80", "85", "90", "95", "Full",
            }),
            Choice("margin_demucs", "边缘（Margin）", "44100", new[] { "44100", "22050", "11025" }),
            Toggle("is_chunk_demucs", "启用 Demucs 分块处理", false),
            Toggle("is_primary_stem_only_Demucs", "仅主音轨", false),
            Toggle("is_secondary_stem_only_Demucs", "仅次音轨", false),
            Choice("demucs_stems", "输出音轨（Demucs）", "All Stems",
                new[] { "All Stems", "Vocals", "Drums", "Bass", "Other" }),
        }.Concat(AugmentationFields()).ToArray());
        return new SettingPage("Demucs", "Demucs / HTDemucs 模型设置（对应官方 Settings Guide 的 Demucs 页）。",
            new[] { f });
    }

    private static SettingPage BuildEnsemble()
    {
        var f = new SettingSection("Ensemble", null, new[]
        {
            Toggle("is_save_all_outputs_ensemble", "保存所有输出文件", true),
            Toggle("is_append_ensemble_name", "文件名追加 Ensemble 标记", false),
            Toggle("is_wav_ensemble", "使用波形合并（WAV Ensemble）", false),
            Toggle("ensemble_trim_shortest", "长度处理：裁剪到最短（关闭则补齐到最长）", false),
            Choice("ensemble_fft_size", "FFT 大小", 2048, new[]
            {
                ("256", "256"), ("512", "512"), ("1024", "1024"), ("2048", "2048"),
                ("4096", "4096"), ("8192", "8192"), ("16384", "16384"),
            }),
            Choice("ensemble_hop_divisor", "Hop 大小", 2, new[]
            {
                ("2", "1/2 Frame"), ("4", "1/4 Frame"), ("8", "1/8 Frame"),
            }),
        });
        var actions = new[]
        {
            Action("管理合奏模型与权重", "open_ensemble_models", "选择至少两个 MDX-Net 模型并设置权重（1–10）"),
        };
        return new SettingPage("Ensemble", "Ensemble 模式设置（对应官方 Settings Guide 的 Ensemble 页）。",
            new[] { f }, actions);
    }

    private static SettingPage BuildSecondaryModels()
    {
        var sections = new List<SettingSection>();
        var groups = new[]
        {
            ("vr", "VR Architecture"), ("mdx", "MDX-Net"), ("demucs", "Demucs"),
        };
        var stems = new[]
        {
            ("voc_inst", "人声/伴奏", 0.9),
            ("other", "其他/非其他", 0.7),
            ("bass", "贝斯/非贝斯", 0.5),
            ("drums", "鼓/非鼓", 0.5),
        };
        foreach (var (prefix, title) in groups)
        {
            var fields = new List<SettingField>
            {
                Toggle($"{prefix}_is_secondary_model_activate", "启用次级模型（Secondary Models）", false),
            };
            foreach (var (stem, stemLabel, scale) in stems)
            {
                fields.Add(Text($"{prefix}_{stem}_secondary_model", $"{stemLabel} · 次级模型", "No Model Selected"));
                fields.Add(Number($"{prefix}_{stem}_secondary_model_scale", $"{stemLabel} · 混合权重", scale, 0, 1, 0.05, 2));
            }
            sections.Add(new SettingSection(title, null, fields));
        }
        return new SettingPage("次级模型 Secondary Models",
            "次级模型用于在同一音轨处理流程中混合第二个模型的结果（对应官方 Settings Guide 的 Secondary Models 页）。",
            sections);
    }

    private static SettingPage BuildPreProc()
    {
        var pre = new SettingSection("预处理模型（Pre-process Model）", null, new[]
        {
            Text("demucs_pre_proc_model", "预处理模型", "No Model Selected"),
            Toggle("is_demucs_pre_proc_model_inst_mix", "保存伴奏混合输出", false),
            Toggle("is_demucs_pre_proc_model_activate", "启用预处理模型", false),
        });
        var split = new SettingSection("人声分离（Vocal Splitter）", null, new[]
        {
            Text("set_vocal_splitter", "Vocal Splitter 模型", "No Model Selected"),
            Toggle("is_save_inst_set_vocal_splitter", "保存分离后的伴奏/人声", false),
            Toggle("is_set_vocal_splitter", "启用人声分离模式", false),
        });
        var deverb = new SettingSection("人声去混响（De-reverb Vocals）", null, new[]
        {
            Choice("deverb_vocal_opt", "去混响选项", "Main Vocals Only",
                new[] { "Main Vocals Only", "Lead Vocals Only", "Backing Vocals Only", "All Vocal Types" }),
            Toggle("is_deverb_vocals", "启用去混响", false),
            Choice("voc_split_save_opt", "人声分离保存范围", "Lead Only", new[] { "Lead Only", "All Vocals" }),
        });
        return new SettingPage("预处理与人声分离", "Pre-process & Vocal Split 设置（对应官方 Settings Guide）。",
            new[] { pre, split, deverb });
    }

    private static SettingPage BuildAlign()
    {
        var align = new SettingSection("对齐输入（Align Inputs）", null, new[]
        {
            Choice("align_mode", "对齐模式", "Standard", new[] { "Standard", "Precise", "Quick", "Legacy (UVR5)", "Custom" }),
            Toggle("is_save_align", "保存对齐后的音轨", false),
            Toggle("align_save_difference", "生成差值音轨", true),
        });
        var timing = new SettingSection("时间（Timing）", null, new[]
        {
            Choice("align_global_method", "偏移搜索", "Automatic", new[] { "Automatic", "Cross Correlation", "Phase Correlation", "Off" }),
            Number("align_max_offset", "最大偏移（秒）", 30, 0.1, 600, 1, 1),
            Toggle("align_subsample", "亚采样精修", true),
            Toggle("align_drift", "时钟漂移校正", true),
            Choice("align_local_timing", "局部时间校正", "Automatic", new[] { "Automatic", "Manual Range", "Off" }),
            Number("align_local_range_ms", "局部范围（毫秒）", 15, 1, 100, 1, 1),
            Number("align_block_ms", "块长度（毫秒）", 100, 20, 1000, 10, 0),
            Choice("align_interpolation", "插值", "High", new[] { "Standard", "High", "Best" }),
        });
        var matching = new SettingSection("匹配（Matching）", null, new[]
        {
            Choice("align_polarity", "极性", "Automatic", new[] { "Automatic", "Normal", "Inverted" }),
            Choice("align_level", "电平匹配", "Automatic", new[] { "Automatic", "Adaptive", "Manual", "None" }),
            Number("align_manual_gain_db", "手动增益（dB）", 0, -60, 60, 0.5, 2),
            Choice("align_eq_match", "EQ 匹配", "Off", new[] { "Off", "Global", "Segmented" }),
            Number("align_eq_segment_s", "EQ 分段长度（秒）", 30, 2, 300, 1, 1),
            Choice("align_eq_fit", "EQ 匹配方法", "Best Matches", new[] { "Best Matches", "Whole Track" }),
        });
        var quality = new SettingSection("质量（Quality）", null, new[]
        {
            Number("align_min_confidence", "置信度阈值（%）", 25, 0, 100, 5, 0),
            Toggle("align_strict", "严格模式", false),
        });
        var legacy = new SettingSection("旧版 UVR5 模式（Legacy）", null, new[]
        {
            Choice("phase_option", "相位（Phase）", "Automatic", new[] { "Automatic", "Positive Phase", "Negative Phase", "Native Phase" }),
            Choice("phase_shifts", "Phase Shifts", "None", new[]
            {
                "None", "Shifts: Very Low", "Shifts: Low", "Shifts: Medium", "Shifts: High", "Shifts: Very High", "Shifts: Maximum",
            }),
            Choice("time_window", "时间窗口（Time Window）", "3", new[]
            {
                "None", "1", "2", "3", "4", "5", "6", "7", "Shifts: Low", "Shifts: Medium", "Shifts: High",
            }),
            Choice("intro_analysis", "前奏分析（Intro Analysis）", "Default", new[]
            {
                "Default", "1", "2", "3", "4", "Shifts: Low", "Shifts: Medium", "Shifts: High",
            }),
            Choice("db_analysis", "音量调整（Volume Adjustment）", "Medium", new[] { "None", "Low", "Medium", "High", "Very High" }),
            Toggle("is_match_silence", "静音匹配", true),
            Toggle("is_spec_match", "频谱匹配", false),
        });
        var keytempo = new SettingSection("Key & Tempo Match", null, new[]
        {
            Toggle("keytempo_match_key", "匹配调性（Match Key）", true),
            Toggle("keytempo_match_tempo", "匹配速度（Match Tempo）", true),
            Choice("keytempo_quality", "渲染质量", "Fine", new[] { "Fine", "Standard" }),
            Toggle("keytempo_formant", "保留共振峰（Preserve Formants）", false),
        });
        var matchering = new SettingSection("Matchering", null, new[]
        {
            Choice("matchering_what", "匹配内容", "Loudness and Tone", new[] { "Loudness and Tone", "Loudness only", "Tone only" }),
            Number("matchering_tone_amount", "音色匹配量（%）", 100, 0, 100, 5, 0),
            Toggle("matchering_keep_width", "保持立体声宽度", false),
            Choice("matchering_tone_detail", "音色匹配细节", "Standard", new[] { "Smooth", "Standard", "Detailed" }),
            Choice("matchering_ceiling", "输出上限", "-1.0 dB", new[] { "Standard", "-0.1 dB", "-0.3 dB", "-0.5 dB", "-1.0 dB" }),
            Toggle("matchering_limiter", "使用限幅器", true),
            Choice("matchering_release", "限幅器释放", "Standard", new[] { "Fast", "Standard", "Slow" }),
            Toggle("matchering_normalize", "归一化结果", true),
        });
        return new SettingPage("Align 与匹配工具",
            "Align Inputs、Key & Tempo Match、Matchering 设置（对应官方 Settings Guide 的 Align Inputs 页）。",
            new[] { align, timing, matching, quality, legacy, keytempo, matchering });
    }

    private static SettingPage BuildTimePitch()
    {
        var toolSurface = new SettingSection("手动合奏与时间/音高（主界面参数）", null, new[]
        {
            Choice("choose_algorithm", "手动合奏算法", "Min Spec", new[]
            {
                "Min Spec", "Max Spec", "Average", "Combine Inputs", "Median Spec", "Average Spec",
                "Max Wave", "Min Wave", "Median Wave",
            }),
            Number("time_stretch_rate", "Time Stretch · 时长倍率（Rate）", 0.75, 0.05, 20.0, 0.05, 3),
            Choice("time_stretch_quality", "Time Stretch · 质量", "Faster", Qualities),
            Choice("time_stretch_engine", "Time Stretch · 引擎", "Rubber Band", new[] { "Rubber Band", "Signalsmith" }),
            Number("pitch_rate", "Change Pitch · 半音（Semitones）", 2.0, -48, 48, 0.5, 2),
            Toggle("is_time_correction", "Change Pitch · 保持时长（时间校正）", true),
            Choice("pitch_quality", "Change Pitch · 质量", "Faster", Qualities),
            Choice("pitch_engine", "Change Pitch · 引擎", "Rubber Band", new[] { "Rubber Band", "Signalsmith" }),
            Toggle("pitch_formant", "Change Pitch · 保留共振峰", false),
        });

        var timeStretch = BuildRubberBandSection("Time Stretch", "time_stretch_", includeFormant: false, centreFocus: false);
        var pitch = BuildRubberBandSection("Change Pitch", "pitch_", includeFormant: false, centreFocus: false);
        var keyTempo = BuildRubberBandSection("Key & Tempo Match 渲染", "keytempo_", includeFormant: false, centreFocus: true);
        var mashup = BuildRubberBandSection("AutoMashup 渲染", "automashup_", includeFormant: false, centreFocus: true);

        var stemAware = new SettingSection("Stem-aware", null, new[]
        {
            Text("stem_aware_model", "Stem-aware 模型", "Automatic", "Automatic 表示使用已安装的最佳模型"),
        });

        var keytempo = new SettingSection("Key & Tempo Match", null, new[]
        {
            Toggle("keytempo_match_key", "匹配调性（Match Key）", true),
            Toggle("keytempo_match_tempo", "匹配速度（Match Tempo）", true),
            Choice("keytempo_quality", "渲染质量", "Fine", new[] { "Fine", "Standard" }),
            Toggle("keytempo_formant", "保留共振峰", false),
        });

        var automashup = new SettingSection("AutoMashup", null, new[]
        {
            Text("automashup_amount", "混搭量（Amount）", "Medium"),
            Toggle("automashup_verses", "包含主歌", false),
            Text("automashup_section_bars", "Section Bars", "8"),
            Text("automashup_chorus_layers", "副歌层数", "2"),
            Toggle("automashup_match_key", "匹配调性", true),
            Number("automashup_variation", "变体编号", 0, 0, 999, 1, 0),
            Text("automashup_max_stretch", "最大速度变化", "Automatic"),
            Text("automashup_max_shift", "最大移调", "Automatic"),
            Text("automashup_min_score", "最低匹配分数", "Automatic"),
            Text("automashup_part_level", "Part Level", "Automatic"),
            Text("automashup_main_dip", "主轨压低量", "Automatic"),
            Text("automashup_low_cut", "低切频率", "Automatic"),
            Text("automashup_fade_bars", "淡入淡出小节", "Automatic"),
            Toggle("automashup_auto_fades", "自动淡入淡出", true),
            Toggle("automashup_keep_phrases", "保持乐句", true),
            Choice("automashup_remix_drums", "Remix Drums", "Main drums", new[] { "On", "Main drums", "Off" }),
            Choice("automashup_quality", "渲染质量", "Finer", Qualities),
            Toggle("automashup_formant", "保留共振峰", false),
            Choice("automashup_engine", "引擎", "Rubber Band", new[] { "Rubber Band", "Signalsmith" }),
        });

        return new SettingPage("Time Stretch 与 Pitch",
            "手动合奏、Time Stretch、Change Pitch、Key & Tempo Match 和 AutoMashup 的渲染设置（对应官方 Settings Guide 的 Time Stretch & Pitch 页）。",
            new[] { toolSurface, stemAware, timeStretch, pitch, keytempo, keyTempo, automashup, mashup });
    }

    private static SettingSection BuildRubberBandSection(string title, string prefix, bool includeFormant, bool centreFocus)
    {
        var fields = new List<SettingField>
        {
            Number(prefix + "crispness", "Crispness", 5, 0, 6, 1, 0),
            Choice(prefix + "window", "Window", "Standard", WindowOptions),
            Choice(prefix + "detector", "Transient Detector", "Compound", DetectorOptions),
            Choice(prefix + "transients", "Transients", "On", TransientOptions),
            Toggle(prefix + "lamination", "Phase Lamination", true),
            Toggle(prefix + "smoothing", "Smoothing", false),
        };
        if (includeFormant) fields.Add(Toggle(prefix + "formant", "Preserve Formants", false));
        if (centreFocus) fields.Add(Toggle(prefix + "centre_focus", "Centre Focus", false));
        else fields.Add(Toggle(prefix + "ignore_clipping", "Ignore Clipping", true));
        return new SettingSection(title, null, fields);
    }

    private static SettingPage BuildOtherTools()
    {
        var phase = new SettingSection("Phase Swapper", null, new[]
        {
            Text("phase_low_cutoff", "低切截止频率（Hz）", "500"),
            Text("phase_high_cutoff", "高切截止频率（Hz）", "5000"),
            Number("phase_scale_factor", "混合比例（Scale Factor）", 0.8, 0, 1, 0.05, 2),
        });
        var apollo = new SettingSection("Apollo Restore", null, new[]
        {
            Number("apollo_chunk_size", "块大小（Chunk Size）", 5, 1, 50, 1, 0),
            Number("apollo_overlap", "重叠（Overlap）", 2, 0, 50, 1, 0),
            Choice("apollo_cutoff", "Cutoff", "Off", new[] { "Off", "4 kHz", "6 kHz", "8 kHz", "10 kHz", "12 kHz", "16 kHz", "20 kHz" }),
        });
        var medley = new SettingSection("Separate Voices（MedleyVox）", null, new[]
        {
            Choice("medleyvox_mode", "处理方式", "Chunked", new[] { "Whole file", "Chunked" }),
        });
        var universr = new SettingSection("Upscale Audio（UniverSR）", null, new[]
        {
            Choice("universr_bandwidth", "输入带宽", "Auto (file rate)",
                new[] { "Auto (file rate)", "8 kHz", "12 kHz", "16 kHz", "24 kHz" }),
            Choice("universr_ode_method", "ODE 方法", "midpoint", new[] { "midpoint", "euler", "rk4" }),
            Number("universr_ode_steps", "ODE 步数", 4, 1, 100, 1, 0),
            Number("universr_guidance", "Guidance Scale", 1.5, 0, 20, 0.1, 2),
            Number("universr_seed", "Seed", 0, 0, int.MaxValue, 1, 0),
        });
        var audiosr = new SettingSection("Upscale Audio（AudioSR）", null, new[]
        {
            Choice("audiosr_mode", "处理方式", "Chunked", new[] { "Chunked", "Whole file" }),
            Choice("audiosr_cutoff", "Cutoff", "Auto", new[] { "Auto", "4 kHz", "6 kHz", "8 kHz", "10 kHz", "12 kHz", "16 kHz", "20 kHz" }),
            Choice("audiosr_channels", "声道方式", "Each channel", new[] { "Each channel", "Mid and side" }),
            Number("audiosr_steps", "DDIM 步数", 50, 1, 200, 1, 0),
            Number("audiosr_guidance", "Guidance Scale", 3.5, 0, 20, 0.1, 2),
            Number("audiosr_seed", "Seed", 42, 0, int.MaxValue, 1, 0),
        });
        var midi = new SettingSection("Audio to MIDI", null, new[]
        {
            Choice("midi_instruments", "乐器范围", "All Instruments",
                new[] { "All Instruments", "Piano", "Guitar", "Bass", "Drums", "Vocals" }),
            Toggle("midi_stem_aware", "Stem-aware 模式", false),
            Toggle("midi_detect_tempo", "检测速度", true),
        });
        return new SettingPage("其他音频工具", "Phase Swapper、Apollo Restore、MedleyVox、UniverSR、AudioSR 和 Audio to MIDI 的设置。",
            new[] { phase, apollo, medley, universr, audiosr, midi });
    }

    private static SettingPage BuildLogs() => new(
        "日志 Logs",
        "Process Log 与 Error Log 记录每次运行和错误信息。UVR Studio 的日志位于程序目录下的 uvr-wpf.log，以及系统 Temp 目录中的运行日志。",
        Array.Empty<SettingSection>(),
        new[]
        {
            Action("打开日志文件夹", "open_logs"),
            Action("复制日志路径", "copy_log_path"),
        });
}
