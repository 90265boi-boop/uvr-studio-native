using System.Net.Http;
using System.Text.Json;

namespace UvrNative.App;

public static class UpdateService
{
    public static async Task<(string Tag, string Url)?> GetLatestAsync(CancellationToken token = default)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"UVR-Studio-Native/{AppInfo.Version}");

        using var response = await client.GetAsync(AppInfo.ReleasesApi, token);
        if (!response.IsSuccessStatusCode) return null;

        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: token);

        if (!document.RootElement.TryGetProperty("tag_name", out var tagElement)) return null;
        var tag = tagElement.GetString();
        var url = document.RootElement.TryGetProperty("html_url", out var urlElement)
            ? urlElement.GetString()
            : null;

        return string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(url)
            ? null
            : (tag, url);
    }
}
