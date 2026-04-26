using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace ClipBoard.Services;

public sealed record UpdateInfo(
    string LatestVersion,
    string ReleaseUrl,
    string? DownloadUrl,
    long? DownloadSize,
    bool IsNewer);

public sealed class UpdateCheckService
{
    private const string ReleasesEndpoint =
        "https://api.github.com/repos/Rieide/ClipBoard/releases?per_page=1";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        // GitHub rejects requests without User-Agent.
        c.DefaultRequestHeaders.Add("User-Agent", "ClipBoard-Updater");
        c.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
        return c;
    }

    public async Task<UpdateInfo?> CheckAsync(string currentVersion)
    {
        var json = await Http.GetStringAsync(ReleasesEndpoint);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            return null;

        var latest = root[0];
        var tag = latest.GetProperty("tag_name").GetString() ?? "";
        var url = latest.GetProperty("html_url").GetString() ?? "";

        string? downloadUrl = null;
        long? downloadSize = null;
        if (latest.TryGetProperty("assets", out var assets) &&
            assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = asset.GetProperty("browser_download_url").GetString();
                    if (asset.TryGetProperty("size", out var sizeEl))
                        downloadSize = sizeEl.GetInt64();
                    break;
                }
            }
        }

        return new UpdateInfo(
            tag,
            url,
            downloadUrl,
            downloadSize,
            IsNewer(currentVersion, tag));
    }

    public static bool IsNewer(string current, string remote)
    {
        var cur = ParseTriple(current);
        var rem = ParseTriple(remote);
        return rem.CompareTo(cur) > 0;
    }

    private static (int Major, int Minor, int Patch) ParseTriple(string version)
    {
        var s = version.Trim().TrimStart('v', 'V');
        var dash = s.IndexOf('-');
        if (dash >= 0) s = s[..dash];
        var parts = s.Split('.');
        int p0 = parts.Length > 0 && int.TryParse(parts[0], out var a) ? a : 0;
        int p1 = parts.Length > 1 && int.TryParse(parts[1], out var b) ? b : 0;
        int p2 = parts.Length > 2 && int.TryParse(parts[2], out var c) ? c : 0;
        return (p0, p1, p2);
    }
}
