using System.IO.Compression;
using System.Net.Http;

namespace VirtualDesk.App;

/// <summary>
/// 可选的 FFmpeg 内置组件:按需下载 BtbN 发布的 LGPL 版(不启用 GPL 组件)。
///
/// 为什么选 LGPL 版:FFmpeg 本身是 LGPLv2.1+,但若编进了 --enable-gpl 的库
/// (x264 等)整个二进制就受 GPL 约束。这里只用 LGPL 构建,和本项目的 MIT 许可兼容。
/// 程序只把 ffmpeg.exe 当独立进程调用、不链接其库;随包附上许可证与源码链接即可合规。
///
/// 下载到 数据目录\ffmpeg\:ffmpeg.exe + 它依赖的 av*.dll + 许可证文件。
/// </summary>
internal static class FfmpegComponent
{
    public const string DownloadUrl =
        "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-lgpl-shared.zip";

    public static string TargetDir => Path.Combine(AppPaths.ResolveDataDir(), "ffmpeg");
    public static string TargetExe => Path.Combine(TargetDir, "ffmpeg.exe");

    public static bool IsInstalled => File.Exists(TargetExe);

    /// <summary>下载并解压 LGPL 版 FFmpeg 组件;返回组件目录。失败抛异常。</summary>
    public static async Task<string> DownloadAsync(Action<string>? progress, CancellationToken ct = default)
    {
        Directory.CreateDirectory(TargetDir);
        var zipPath = Path.Combine(TargetDir, "ffmpeg-lgpl-shared.zip");
        progress?.Invoke("正在连接 GitHub 下载 LGPL 版 FFmpeg(约 80 MiB)…");

        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("VirtualDesk/2.3");
        client.DefaultRequestHeaders.Referrer = new Uri("https://github.com/");
        using var response = await client.GetAsync(DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? -1;

        using (var source = await response.Content.ReadAsStreamAsync(ct))
        using (var target = File.Create(zipPath))
        {
            var buffer = new byte[81920];
            long copied = 0;
            var lastReport = Environment.TickCount64;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                copied += read;
                if (Environment.TickCount64 - lastReport > 500)
                {
                    lastReport = Environment.TickCount64;
                    var pct = total > 0 ? copied * 100.0 / total : -1;
                    progress?.Invoke(pct >= 0
                        ? $"下载中 {pct:F0}%  ({copied / 1024 / 1024} / {total / 1024 / 1024} MiB)"
                        : $"下载中 {copied / 1024 / 1024} MiB");
                }
            }
        }

        progress?.Invoke("下载完成,正在解压 ffmpeg.exe 与 LGPL 所需的 DLL…");
        ExtractSelective(zipPath, TargetDir);
        try { File.Delete(zipPath); } catch { /* 删不掉无所谓 */ }

        if (!File.Exists(TargetExe)) throw new InvalidOperationException("解压后没有找到 ffmpeg.exe");
        progress?.Invoke("FFmpeg 组件已就绪。");
        return TargetDir;
    }

    /// <summary>只解压需要的文件:bin 下的 ffmpeg.exe 和 *.dll,以及根目录的许可证文件。</summary>
    private static void ExtractSelective(string zipPath, string targetDir)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            var name = entry.Name;
            var full = entry.FullName.Replace('\\', '/');
            var inBin = full.Contains("/bin/", StringComparison.OrdinalIgnoreCase);
            var isLicense = full.Count(c => c == '/') <= 1 &&
                            (name.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase) ||
                             name.StartsWith("COPYING", StringComparison.OrdinalIgnoreCase));

            if (!isLicense && !(inBin && (name.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
                                         name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))))
                continue;

            if (entry.Length == 0 && string.IsNullOrEmpty(name)) continue;
            var destination = Path.Combine(targetDir, name);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }
}
