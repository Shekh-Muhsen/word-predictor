using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace WordPredictor;

/// <summary>
/// Asks GitHub for the latest release. This is the app's only network request: it sends nothing
/// but a plain HTTPS GET, and every failure (offline, rate limit, proxy…) is silently ignored.
/// </summary>
internal static class UpdateChecker
{
    public const string ReleasesPage = "https://github.com/Shekh-Muhsen/word-predictor/releases/latest";
    private const string LatestApi = "https://api.github.com/repos/Shekh-Muhsen/word-predictor/releases/latest";

    public sealed record Release(Version Version, string Tag, string Url);

    public static Version Current { get; } = ParseVersion(Application.ProductVersion) ?? new Version(0, 0, 0);

    /// <summary>The latest published release, or null if it can't be found out right now.</summary>
    public static async Task<Release?> GetLatestAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WordPredictor", Current.ToString()));
            http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            using var doc = JsonDocument.Parse(await http.GetStringAsync(LatestApi).ConfigureAwait(false));
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var d) && d.GetBoolean()) return null;
            if (root.TryGetProperty("prerelease", out var p) && p.GetBoolean()) return null;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            var version = ParseVersion(tag);
            if (version == null) return null;
            var url = root.TryGetProperty("html_url", out var u) ? u.GetString() : null;
            return new Release(version, tag, url?.StartsWith("https://github.com/") == true ? url : ReleasesPage);
        }
        catch { return null; }
    }

    /// <summary>"v1.2.0", "1.2" or "1.2.0+abc" → 1.2.0.</summary>
    public static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(['+', '-', ' ']);
        if (cut >= 0) s = s[..cut];
        if (!Version.TryParse(s, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    public static void OpenPage(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}
