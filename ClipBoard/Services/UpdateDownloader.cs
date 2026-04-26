using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClipBoard.Models;

namespace ClipBoard.Services;

public sealed record DownloadProgress(long Downloaded, long Total);

public sealed class PendingDownloadState
{
    public string Tag { get; set; } = "";
    public string Url { get; set; } = "";
    public long Total { get; set; }
}

public sealed class UpdateDownloader
{
    private static readonly HttpClient Http = CreateHttp();
    private static HttpClient CreateHttp()
    {
        var handler = new HttpClientHandler { AllowAutoRedirect = true };
        var c = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.Add("User-Agent", "ClipBoard-Updater");
        return c;
    }

    public static string PendingDir => AppPaths.RootDir;
    public static string PendingExePath => Path.Combine(PendingDir, "update_pending.exe");
    public static string PendingMetaPath => Path.Combine(PendingDir, "update_pending.json");

    public static PendingDownloadState? LoadPending()
    {
        try
        {
            if (!File.Exists(PendingMetaPath)) return null;
            return JsonSerializer.Deserialize<PendingDownloadState>(File.ReadAllText(PendingMetaPath));
        }
        catch { return null; }
    }

    public static void ClearPending()
    {
        try { if (File.Exists(PendingExePath)) File.Delete(PendingExePath); } catch { }
        try { if (File.Exists(PendingMetaPath)) File.Delete(PendingMetaPath); } catch { }
    }

    private static void SaveMeta(PendingDownloadState s)
    {
        Directory.CreateDirectory(PendingDir);
        File.WriteAllText(PendingMetaPath, JsonSerializer.Serialize(s));
    }

    public async Task DownloadAsync(string tag, string url,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(PendingDir);

        long existing = File.Exists(PendingExePath) ? new FileInfo(PendingExePath).Length : 0;

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0)
            req.Headers.Range = new RangeHeaderValue(existing, null);

        using var resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        bool resumed = resp.StatusCode == HttpStatusCode.PartialContent;
        if (existing > 0 && !resumed)
            existing = 0;

        resp.EnsureSuccessStatusCode();

        long contentLen = resp.Content.Headers.ContentLength ?? 0;
        long total = resp.Content.Headers.ContentRange?.Length ?? (existing + contentLen);
        if (total <= 0) total = existing + contentLen;

        SaveMeta(new PendingDownloadState { Tag = tag, Url = url, Total = total });

        var mode = resumed ? FileMode.Append : FileMode.Create;

        await using (var fs = new FileStream(PendingExePath, mode, FileAccess.Write, FileShare.Read))
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        {
            var buf = new byte[81920];
            long done = existing;
            progress?.Report(new DownloadProgress(done, total));
            int n;
            while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
            {
                await fs.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                done += n;
                progress?.Report(new DownloadProgress(done, total));
            }
        }
    }

    public static bool LaunchInstaller()
    {
        var module = Process.GetCurrentProcess().MainModule;
        if (module?.FileName == null) return false;
        var currentExe = module.FileName;
        if (!File.Exists(PendingExePath)) return false;

        int pid = Environment.ProcessId;
        var bat = Path.Combine(Path.GetTempPath(), $"clipboard_update_{Guid.NewGuid():N}.bat");

        // Wait for current process exit, then swap exe and relaunch.
        var script =
            "@echo off\r\n" +
            ":loop\r\n" +
            $"tasklist /FI \"PID eq {pid}\" 2>NUL | find \"{pid}\" >NUL\r\n" +
            "if not errorlevel 1 (\r\n" +
            "    timeout /t 1 /nobreak >NUL\r\n" +
            "    goto loop\r\n" +
            ")\r\n" +
            $"move /y \"{currentExe}\" \"{currentExe}.old\" >NUL\r\n" +
            $"move /y \"{PendingExePath}\" \"{currentExe}\" >NUL\r\n" +
            $"del \"{PendingMetaPath}\" >NUL 2>&1\r\n" +
            $"start \"\" \"{currentExe}\"\r\n" +
            "del \"%~f0\"\r\n";

        File.WriteAllText(bat, script);

        var psi = new ProcessStartInfo("cmd.exe", $"/c \"{bat}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        Process.Start(psi);
        return true;
    }

    public static void CleanupOldExe()
    {
        try
        {
            var module = Process.GetCurrentProcess().MainModule;
            if (module?.FileName == null) return;
            var old = module.FileName + ".old";
            if (File.Exists(old)) File.Delete(old);
        }
        catch { }
    }
}
