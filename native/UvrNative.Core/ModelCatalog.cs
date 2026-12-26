using System.IO;
using System.Text.Json;

namespace UvrNative.App;

public sealed record ModelInfo(string Name, string FileName, string Description, string Url)
{
    /// <summary>Model family shown in the Download Center filter (MDX-Net, HTDemucs, ...).</summary>
    public string Family { get; init; } = "";
    public string Network { get; init; } = "";
    public string Author { get; init; } = "";
    public string License { get; init; } = "";
    public string[] UseCases { get; init; } = Array.Empty<string>();
    public string Details { get; init; } = "";
    public string SourceUrl { get; init; } = "";
    public string ModelType { get; init; } = "";
    public long? SizeBytes { get; init; }
    public bool SupportedByNative { get; init; } = true;
    public string UnsupportedReason { get; init; } = "";
}

public static class ModelCatalog
{
    private const string UvrBase =
        "https://github.com/TRvlvr/model_repo/releases/download/all_public_uvr_models/";

    private const string HtDemucsUrl =
        "https://hf-mirror.com/ModernMube/HTDemucs_onnx/resolve/main/htdemucs.onnx";

    private const string PolitreesMdxBase =
        "https://hf-mirror.com/Politrees/UVR_resources/resolve/main/models/MDXNet/";

    private static ModelInfo Mdx(string name, string file, bool instrumental)
    {
        var description = instrumental
            ? "MDX-Net · 伴奏输出 · 2 音轨"
            : "MDX-Net · 人声输出 · 2 音轨";
        return new ModelInfo(name, file, description, UvrBase + file)
        {
            Family = "MDX-Net",
            Network = "MDX-Net",
            Author = "TRvlvr（UVR 模型仓库）",
            License = "未注明（见模型仓库）",
            UseCases = instrumental ? new[] { "伴奏" } : new[] { "人声" },
            Details = description + "。\n\n来源：https://github.com/TRvlvr/model_repo\n模型权重归原作者所有，分发或商用前请先确认模型仓库的许可与作者要求。",
        };
    }

    private static ModelInfo PolitreesMdx(string name, string file, bool instrumental)
    {
        var description = instrumental
            ? "MDX-Net · 伴奏输出 · 2 音轨（Politrees）"
            : "MDX-Net · 人声输出 · 2 音轨（Politrees）";
        return new ModelInfo(name, file, description, PolitreesMdxBase + file)
        {
            Family = "MDX-Net",
            Network = "MDX-Net",
            Author = "Politrees（UVR_resources）",
            License = "未注明（见模型仓库）",
            UseCases = instrumental ? new[] { "伴奏" } : new[] { "人声" },
            Details = description + "。\n\n来源：https://hf-mirror.com/Politrees/UVR_resources\n模型权重归原作者所有，请在下载前确认模型作者的许可与用途限制。",
        };
    }

    private static readonly List<ModelInfo> NativeModels = new()
    {
        new("HTDemucs", "htdemucs.onnx",
            "4 音轨分离 · 人声 / 鼓 / 贝斯 / 其他", HtDemucsUrl)
        {
            Family = "Demucs",
            Network = "HTDemucs",
            ModelType = "Multi-Stem",
            Author = "ModernMube（HTDemucs ONNX）",
            License = "未注明（见模型仓库）",
            UseCases = new[] { "人声", "鼓", "贝斯", "其他" },
            Details = "4 音轨分离：人声、鼓、贝斯、其他。\n\n来源：https://hf-mirror.com/ModernMube/HTDemucs_onnx\nONNX 导出由 ModernMube 提供；HTDemucs 权重归 Demucs 原作者所有，请确认对应许可。",
        },

        Mdx("UVR-MDX-NET Inst HQ 1", "UVR-MDX-NET-Inst_HQ_1.onnx", true),
        Mdx("UVR-MDX-NET Inst HQ 2", "UVR-MDX-NET-Inst_HQ_2.onnx", true),
        Mdx("UVR-MDX-NET Inst HQ 3", "UVR-MDX-NET-Inst_HQ_3.onnx", true),
        Mdx("UVR-MDX-NET Inst Main", "UVR-MDX-NET-Inst_Main.onnx", true),
        Mdx("UVR-MDX-NET Inst 1", "UVR-MDX-NET-Inst_1.onnx", true),
        Mdx("UVR-MDX-NET Inst 2", "UVR-MDX-NET-Inst_2.onnx", true),
        Mdx("UVR-MDX-NET Inst 3", "UVR-MDX-NET-Inst_3.onnx", true),
        Mdx("Kim Inst", "Kim_Inst.onnx", true),

        Mdx("UVR-MDX-NET Main", "UVR_MDXNET_Main.onnx", false),
        Mdx("UVR-MDX-NET 1", "UVR_MDXNET_1_9703.onnx", false),
        Mdx("UVR-MDX-NET 2", "UVR_MDXNET_2_9682.onnx", false),
        Mdx("UVR-MDX-NET 3", "UVR_MDXNET_3_9662.onnx", false),
        Mdx("UVR_MDXNET_9482", "UVR_MDXNET_9482.onnx", false),
        Mdx("UVR-MDX-NET Voc FT", "UVR-MDX-NET-Voc_FT.onnx", false),
        Mdx("UVR-MDX-NET Karaoke", "UVR_MDXNET_KARA.onnx", false),
        Mdx("UVR-MDX-NET Karaoke 2", "UVR_MDXNET_KARA_2.onnx", false),
        Mdx("Kim Vocal 1", "Kim_Vocal_1.onnx", false),
        Mdx("Kim Vocal 2", "Kim_Vocal_2.onnx", false),
        Mdx("kuielab_a_vocals", "kuielab_a_vocals.onnx", false),
        Mdx("kuielab_b_vocals", "kuielab_b_vocals.onnx", false),

        // Additional MDXNet ONNX models from Politrees/UVR_resources.
        PolitreesMdx("UVR-MDX-NET Inst HQ 4", "UVR-MDX-NET-Inst_HQ_4.onnx", true),
        PolitreesMdx("UVR-MDX-NET Inst HQ 5", "UVR-MDX-NET-Inst_HQ_5.onnx", true),
        PolitreesMdx("UVR-MDX-NET Inst full 292", "UVR-MDX-NET-Inst_full_292.onnx", true),
        PolitreesMdx("UVR-MDX-NET Inst 82 beta", "UVR-MDX-NET_Inst_82_beta.onnx", true),
        PolitreesMdx("UVR-MDX-NET Inst 90 beta", "UVR-MDX-NET_Inst_90_beta.onnx", true),
        PolitreesMdx("UVR-MDX-NET Inst 187 beta", "UVR-MDX-NET_Inst_187_beta.onnx", true),
        PolitreesMdx("UVR-MDX-NET Main 340", "UVR-MDX-NET_Main_340.onnx", false),
        PolitreesMdx("UVR-MDX-NET Main 390", "UVR-MDX-NET_Main_390.onnx", false),
        PolitreesMdx("UVR-MDX-NET Main 406", "UVR-MDX-NET_Main_406.onnx", false),
        PolitreesMdx("UVR-MDX-NET Main 427", "UVR-MDX-NET_Main_427.onnx", false),
        PolitreesMdx("UVR-MDX-NET Main 438", "UVR-MDX-NET_Main_438.onnx", false),

        new("BS-Roformer Viperx 1297（原生 ONNX）", "bs_roformer_1297_core.onnx",
            "BS-Roformer · 人声输出 · 2 音轨（原生 ONNX）", "")
        {
            Family = "BS-Roformer",
            Network = "BS-Roformer",
            Author = "Viperx（原权重）/ 本地 ONNX 导出",
            License = "未注明（见模型仓库）",
            UseCases = new[] { "人声" },
            ModelType = "Vocals",
            SupportedByNative = true,
            Details = "BS-Roformer-Viperx-1297 的 ONNX 核心导出（band split + transformer + mask estimator）。\n\nC# 实现 STFT/iSTFT、复数掩码乘法与分块重叠相加；模型文件位于 native\\models\\bs_roformer_1297_core.onnx。\n原始权重来自 TRvlvr/model_repo。",
        },

        new("BS-Roformer Viperx 1296（原生 ONNX）", "bs_roformer_1296_core.onnx",
            "BS-Roformer · 人声输出 · 2 音轨（原生 ONNX）", "")
        {
            Family = "BS-Roformer",
            Network = "BS-Roformer",
            Author = "Viperx（原权重）/ 本地 ONNX 导出",
            License = "未注明（见模型仓库）",
            UseCases = new[] { "人声" },
            ModelType = "Vocals",
            SupportedByNative = true,
            Details = "BS-Roformer-Viperx-1296（model_bs_roformer_ep_368_sdr_12.9628）的 ONNX 核心导出（band split + transformer + mask estimator）。\n\nC# 实现 STFT/iSTFT、复数掩码乘法与分块重叠相加；模型文件位于模型目录的 bs_roformer_1296_core.onnx。\n原始权重来自 TRvlvr/model_repo。",
        },

        new("BS-Roformer Viperx 1053（原生 ONNX）", "bs_roformer_1053_core.onnx",
            "BS-Roformer · 人声输出 · 2 音轨（原生 ONNX）", "")
        {
            Family = "BS-Roformer",
            Network = "BS-Roformer",
            Author = "Viperx（原权重）/ 本地 ONNX 导出",
            License = "未注明（见模型仓库）",
            UseCases = new[] { "人声" },
            ModelType = "Vocals",
            SupportedByNative = true,
            Details = "BS-Roformer-Viperx-1053（model_bs_roformer_ep_937_sdr_10.5309，dim 384，hop 512）的 ONNX 核心导出（band split + transformer + mask estimator）。\n\nC# 实现 STFT/iSTFT、复数掩码乘法与分块重叠相加；模型文件位于模型目录的 bs_roformer_1053_core.onnx。\n原始权重来自 TRvlvr/model_repo。",
        },
    };

    /// <summary>Full official UVR6 v6.0.3 model catalog merged with the native ONNX models.</summary>
    public static IReadOnlyList<ModelInfo> Models { get; } = BuildModels();

    public static string UrlFor(ModelInfo model) => model.Url;

    /// <summary>True when the model is an HTDemucs 4-stem ONNX model.</summary>
    public static bool IsDemucs(string fileName)
    {
        var name = Path.GetFileName(fileName).ToLowerInvariant();
        return name.Contains("htdemucs");
    }

    /// <summary>True when the model's primary output is the accompaniment/instrumental stem.</summary>
    public static bool IsInstrumental(string fileName)
    {
        var name = Path.GetFileName(fileName).ToLowerInvariant();
        return name.Contains("inst") || name.Contains("instrumental");
    }

    /// <summary>Looks up catalog metadata for a model file, if it is a known downloadable model.</summary>
    public static ModelInfo? FindByFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        return Models.FirstOrDefault(m => m.FileName.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Human-friendly display name for an installed model file.</summary>
    public static string DisplayNameForFile(string path)
    {
        var file = Path.GetFileName(path);
        var known = FindByFileName(file);
        if (known != null) return known.Name;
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
            _ => Path.GetFileNameWithoutExtension(file),
        };
    }

    /// <summary>Category used by the Download Center filter.</summary>
    public static string CategoryOf(string fileName)
    {
        if (IsDemucs(fileName)) return "htdemucs";
        return IsInstrumental(fileName) ? "mdx-inst" : "mdx-voc";
    }

    public static bool IsBSRoformer(string fileName) =>
        Path.GetFileName(fileName).Contains("bs_roformer", StringComparison.OrdinalIgnoreCase);

    public static bool IsSubRoformer(string fileName) =>
        Path.GetFileName(fileName).Contains("subroformer", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when an official UVR6 catalog entry describes the BS-Roformer checkpoint that the
    /// native exported ONNX (bs_roformer_&lt;step&gt;_core.onnx) was built from.
    /// </summary>
    private static bool IsNativeBSRoformerMatch(string nativeFileName, string officialName, string officialId)
    {
        var stem = Path.GetFileNameWithoutExtension(nativeFileName).ToLowerInvariant();
        var marker = "bs_roformer_";
        var index = stem.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return false;
        var rest = stem[(index + marker.Length)..];
        var step = new string(rest.TakeWhile(char.IsDigit).ToArray());
        if (step.Length == 0) return false;

        var names = new[] { officialName, officialId }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.ToLowerInvariant());
        return names.Any(s =>
            s.Contains("viperx-" + step, StringComparison.Ordinal) ||
            s.Contains("viperx_" + step, StringComparison.Ordinal) ||
            s.Contains("ep-" + step, StringComparison.Ordinal));
    }

    public static string FamilyOf(ModelInfo info) =>
        !string.IsNullOrWhiteSpace(info.Family)
            ? info.Family
            : IsDemucs(info.FileName) ? "HTDemucs" : "MDX-Net";

    public static string NetworkOf(ModelInfo info) =>
        !string.IsNullOrWhiteSpace(info.Network) ? info.Network : FamilyOf(info);

    public static string AuthorOf(ModelInfo info) =>
        !string.IsNullOrWhiteSpace(info.Author) ? info.Author : "未注明";

    public static string LicenseOf(ModelInfo info) =>
        !string.IsNullOrWhiteSpace(info.License) ? info.License : "未注明（见模型仓库）";

    public static IReadOnlyList<string> UseCasesOf(ModelInfo info)
    {
        if (info.UseCases.Length > 0) return info.UseCases;
        if (IsDemucs(info.FileName)) return new[] { "人声", "鼓", "贝斯", "其他" };
        return IsInstrumental(info.FileName) ? new[] { "伴奏" } : new[] { "人声" };
    }

    public static string UseCaseText(ModelInfo info) => string.Join(" / ", UseCasesOf(info));

    private static List<ModelInfo> BuildModels()
    {
        var result = new List<ModelInfo>();
        var usedNative = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var stream = typeof(ModelCatalog).Assembly
                .GetManifestResourceStream("UvrNative.Core.OfficialModelCatalog.json");
            if (stream != null)
            {
                using var doc = JsonDocument.Parse(stream);
                if (doc.RootElement.TryGetProperty("models", out var models) &&
                    models.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in models.EnumerateArray())
                        result.Add(FromOfficialEntry(entry, usedNative));
                }
            }
        }
        catch
        {
            // The embedded official catalog is optional; native ONNX entries still load below.
        }

        foreach (var native in NativeModels)
        {
            if (!usedNative.Contains(native.FileName))
                result.Add(native);
        }
        return result;
    }

    private static ModelInfo FromOfficialEntry(JsonElement entry, HashSet<string> usedNative)
    {
        var network = GetString(entry, "network");
        var family = MapFamily(network);
        var modelType = GetString(entry, "model_type");
        var id = GetString(entry, "id");
        var name = GetString(entry, "name");
        if (string.IsNullOrWhiteSpace(name) && entry.TryGetProperty("match", out var match) &&
            match.ValueKind == JsonValueKind.Object)
            name = GetString(match, "name");
        if (string.IsNullOrWhiteSpace(name)) name = id;

        string? fileName = null;
        string? fileUrl = null;
        long? size = null;
        if (entry.TryGetProperty("download", out var download) && download.ValueKind == JsonValueKind.Object &&
            download.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array &&
            files.GetArrayLength() > 0)
        {
            var first = files[0];
            fileName = GetString(first, "name");
            fileUrl = GetString(first, "url");
            if (first.TryGetProperty("size", out var sizeElement) && sizeElement.TryGetInt64(out var parsedSize))
                size = parsedSize;
        }

        ModelInfo? native = null;
        if (string.Equals(network, "MDX-Net", StringComparison.OrdinalIgnoreCase))
        {
            var officialNames = new[] { name, id };
            native = NativeModels
                .Where(n => !IsDemucs(n.FileName) && !IsBSRoformer(n.FileName) && !usedNative.Contains(n.FileName))
                .Where(n => officialNames.Any(o => !string.IsNullOrWhiteSpace(o) &&
                    o.Contains(n.Name, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(n => n.Name.Length)
                .FirstOrDefault();
            if (native != null) usedNative.Add(native.FileName);
        }
        else if (string.Equals(network, "BS-Roformer", StringComparison.OrdinalIgnoreCase))
        {
            // The native pipeline runs the exported Viperx-1297 core ONNX; bind that entry so the
            // official catalog row is offered and installed as a native-supported model.
            native = NativeModels.FirstOrDefault(n =>
                IsBSRoformer(n.FileName) && !usedNative.Contains(n.FileName) &&
                IsNativeBSRoformerMatch(n.FileName, name, id));
            if (native != null) usedNative.Add(native.FileName);
        }

        var sourceUrl = GetString(entry, "source_url");
        if (string.IsNullOrWhiteSpace(sourceUrl)) sourceUrl = GetString(entry, "model_url");
        if (string.IsNullOrWhiteSpace(sourceUrl)) sourceUrl = fileUrl ?? native?.Url ?? "";
        var url = native?.Url ?? fileUrl ?? GetString(entry, "model_url") ?? "";
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = !string.IsNullOrWhiteSpace(id) ? id : SanitizeFileName(name) + ".model";

        var author = GetString(entry, "author");
        if (string.IsNullOrWhiteSpace(author)) author = GetString(entry, "maintainer");
        if (string.IsNullOrWhiteSpace(author)) author = "UVR 社区";

        var license = "";
        if (entry.TryGetProperty("license", out var licenseElement))
        {
            if (licenseElement.ValueKind == JsonValueKind.Object)
                license = GetString(licenseElement, "name");
            else if (licenseElement.ValueKind == JsonValueKind.String)
                license = licenseElement.GetString() ?? "";
        }
        if (string.IsNullOrWhiteSpace(license)) license = "未注明（见模型仓库）";

        var shortDesc = "";
        var bestFor = "";
        if (entry.TryGetProperty("description", out var descElement))
        {
            if (descElement.ValueKind == JsonValueKind.Object)
            {
                shortDesc = GetString(descElement, "short");
                bestFor = GetString(descElement, "best_for");
            }
            else if (descElement.ValueKind == JsonValueKind.String)
            {
                shortDesc = descElement.GetString() ?? "";
            }
        }

        var useCases = MapUseCases(entry, name, network, family, modelType);
        var typeText = MapModelType(modelType);
        var supported = native != null || IsDemucs(fileName);
        var reason = supported ? "" : BuildUnsupportedReason(entry, network, family, modelType);
        var description = !string.IsNullOrWhiteSpace(typeText)
            ? $"{typeText} · {family}" + (string.IsNullOrWhiteSpace(name) ? "" : "")
            : $"{family} 模型";
        if (!string.IsNullOrWhiteSpace(shortDesc))
            description += " · " + (shortDesc.Length > 54 ? shortDesc[..54] + "…" : shortDesc);

        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(shortDesc)) details.Add(shortDesc);
        if (!string.IsNullOrWhiteSpace(bestFor)) details.Add("最佳用途：" + bestFor);
        details.Add($"网络 / 架构：{network}");
        details.Add($"模型类型：{modelType}");
        details.Add($"维护者：{author}");
        details.Add($"许可证：{license}");
        if (native != null)
            details.Add(IsBSRoformer(native.FileName)
                ? "原生引擎支持：是（BS-Roformer 原生 ONNX 2 音轨）"
                : "原生引擎支持：是（MDX-Net ONNX 2 音轨）");
        else if (supported)
            details.Add("原生引擎支持：是（HTDemucs ONNX 4 音轨）");
        else
            details.Add("原生引擎支持：否\n" + reason);
        if (!string.IsNullOrWhiteSpace(sourceUrl)) details.Add("来源：" + sourceUrl);
        details.Add("模型权重归原作者所有，分发或商用前请确认原作者许可。");

        return new ModelInfo(native?.Name ?? name, native?.FileName ?? fileName!, description, url)
        {
            Family = family,
            Network = string.IsNullOrWhiteSpace(network) ? family : network,
            Author = author,
            License = license,
            UseCases = useCases,
            Details = string.Join("\n\n", details),
            SourceUrl = sourceUrl,
            ModelType = modelType,
            SizeBytes = size,
            SupportedByNative = supported,
            UnsupportedReason = reason,
        };
    }

    private static string MapFamily(string network) => network switch
    {
        "Demucs v1" or "Demucs v2" or "Demucs v3" or "Demucs v4" => "Demucs",
        "" => "其他",
        _ => network,
    };

    private static string MapModelType(string modelType) => modelType.ToLowerInvariant() switch
    {
        "vocals" => "人声输出",
        "instrumental" => "伴奏输出",
        "instrumental / vocals" => "人声 / 伴奏输出",
        "karaoke" => "卡拉OK / 人声",
        "multi-stem" => "多音轨分离",
        "specialty" => "特殊用途",
        "restoration" => "音频修复",
        _ => modelType,
    };

    private static string[] MapUseCases(JsonElement entry, string name, string network, string family,
        string modelType)
    {
        var uses = new List<string>();
        void Add(string use)
        {
            if (!uses.Contains(use)) uses.Add(use);
        }

        var categories = new List<string>();
        if (entry.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
        {
            foreach (var cat in cats.EnumerateArray())
                if (cat.ValueKind == JsonValueKind.String) categories.Add(cat.GetString() ?? "");
        }

        var text = string.Join(" ", name, network, family, modelType, string.Join(" ", categories)).ToLowerInvariant();
        if (text.Contains("vocal") || text.Contains("karaoke") || text.Contains("sing")) Add("人声");
        if (text.Contains("instrument") || text.Contains("accompan")) Add("伴奏");
        if (text.Contains("drum")) Add("鼓");
        if (text.Contains("bass")) Add("贝斯");
        if (text.Contains("other") || text.Contains("reverb") || text.Contains("crowd")) Add("其他");
        if (family == "Demucs" || text.Contains("multi-stem") || text.Contains("4-stem") || text.Contains("6-stem") ||
            text.Contains("full_band"))
        {
            Add("人声"); Add("伴奏"); Add("鼓"); Add("贝斯"); Add("其他");
        }
        if (text.Contains("restore") || text.Contains("denoise") || text.Contains("upscal") || text.Contains("midi") ||
            text.Contains("specialty") || text.Contains("transcri"))
            Add("其他");
        if (uses.Count == 0) Add("其他");
        return uses.ToArray();
    }

    private static string BuildUnsupportedReason(JsonElement entry, string network, string family, string modelType)
    {
        var gated = entry.TryGetProperty("gated", out var g) && g.ValueKind == JsonValueKind.True;
        var reason = network switch
        {
            "VR" => "该模型属于 VR 架构（PyTorch .pth 权重），原生 C# 引擎暂不支持 VR 推理。",
            "MDX-Net" => "该模型没有可用的兼容 ONNX 权重（单音轨或特殊 MDX 模型），原生引擎暂不支持。",
            "Demucs v1" or "Demucs v2" or "Demucs v3" or "Demucs v4" =>
                $"该模型属于 {network} 权重，原生引擎目前仅支持 HTDemucs ONNX 版本。",
            "Apollo" or "MedleyVox" or "UniverSR" or "AudioSR" or "Historical Denoiser" or "MuScriptor" =>
                $"该模型属于 {network} 音频工具模型，原生引擎暂未接入该工具。",
            _ => $"该模型属于 {family} 架构，原生引擎暂未接入 {family} 推理管线。",
        };
        if (gated) reason = "该模型需要登录并接受模型条款；" + reason;
        return reason;
    }

    private static string GetString(JsonElement element, string property)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value))
        {
            if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? "";
            if (value.ValueKind == JsonValueKind.Number || value.ValueKind == JsonValueKind.True ||
                value.ValueKind == JsonValueKind.False) return value.ToString();
        }
        return "";
    }

    private static string SanitizeFileName(string value)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
        return value.Replace(' ', '_');
    }
}
