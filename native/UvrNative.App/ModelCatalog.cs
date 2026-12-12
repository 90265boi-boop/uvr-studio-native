using System.IO;

namespace UvrNative.App;

public sealed record ModelInfo(string Name, string FileName, string Description, string Url);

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
        return new ModelInfo(name, file, description, UvrBase + file);
    }

    private static ModelInfo PolitreesMdx(string name, string file, bool instrumental)
    {
        var description = instrumental
            ? "MDX-Net · 伴奏输出 · 2 音轨（Politrees）"
            : "MDX-Net · 人声输出 · 2 音轨（Politrees）";
        return new ModelInfo(name, file, description, PolitreesMdxBase + file);
    }

    public static IReadOnlyList<ModelInfo> Models { get; } = new List<ModelInfo>
    {
        new("HTDemucs", "htdemucs.onnx",
            "4 音轨分离 · 人声 / 鼓 / 贝斯 / 其他", HtDemucsUrl),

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
    };

    public static string UrlFor(ModelInfo model) => model.Url;

    /// <summary>True when the model's primary output is the accompaniment/instrumental stem.</summary>
    public static bool IsInstrumental(string fileName)
    {
        var name = Path.GetFileName(fileName).ToLowerInvariant();
        return name.Contains("inst") || name.Contains("instrumental");
    }
}
