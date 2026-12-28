using System.Net;
using System.Net.Sockets;
using System.Text;

namespace VirtualDesk.App;

internal enum CheckState
{
    Ok,
    Warn,
    Fail,
}

internal sealed record CheckItem(string Area, string Name, CheckState State, string Detail, string? Hint = null);

/// <summary>
/// 一键诊断:逐项检查运行 VirtualDesk 需要的依赖与前置条件。
///
/// 设计目标:用户不需要猜"为什么启动失败"。
/// 每一项都给出 [正常 / 警告 / 失败] + 具体原因 + 可执行的修复建议。
/// 只读检查,不修改系统设置(安装驱动、下载组件由用户点按钮触发)。
/// </summary>
internal static class Diagnostics
{
    public static List<CheckItem> RunAll()
    {
        var items = new List<CheckItem>();

        // ---- 系统 ----
        items.Add(new CheckItem("系统", "VirtualDesk 版本",
            CheckState.Ok, "2.3.0 · Windows " + Environment.OSVersion.VersionString + " · 64 位"));

        // ---- 显示器 / 虚拟显示驱动 ----
        var displays = DisplayInfo.Enumerate();
        var virtualDisplay = displays.FirstOrDefault(d => !d.IsPrimary && d.IsLikelyVirtual)
                             ?? displays.FirstOrDefault(d => !d.IsPrimary);

        items.Add(new CheckItem("显示", "显示器数量", displays.Count >= 2 ? CheckState.Ok : CheckState.Warn,
            displays.Count == 0 ? "枚举失败" : $"{displays.Count} 块显示器"));

        if (virtualDisplay is not null)
        {
            items.Add(new CheckItem("显示", "虚拟显示驱动", CheckState.Ok,
                $"{virtualDisplay.Description} · {virtualDisplay.Width}×{virtualDisplay.Height}"));
        }
        else
        {
            items.Add(new CheckItem("显示", "虚拟显示驱动", CheckState.Warn,
                "未检测到虚拟显示器(当前只有主屏)。",
                "没有驱动也能用:主面板会自动退回「镜像主屏模式」。要扩展成第二块屏,请点「虚拟显示向导」安装 Virtual-Display-Driver。"));
        }

        // ---- ADB ----
        var adb = Adb.ResolveAdb();
        if (adb is null)
        {
            items.Add(new CheckItem("ADB", "adb.exe", CheckState.Fail,
                "未找到 adb.exe。",
                "把 Android platform-tools 放到程序目录(或 platform-tools\\adb.exe),或加入 PATH。"));
        }
        else
        {
            var version = Adb.Version(adb);
            items.Add(new CheckItem("ADB", "adb.exe", CheckState.Ok, adb + (version is null ? "" : "  ·  " + version)));
        }

        // ---- 平板连接与 USB 调试授权 ----
        if (adb is not null)
        {
            var devices = Adb.ListDevices(adb);
            var authorized = devices.FirstOrDefault(d => d.State.Equals("device", StringComparison.OrdinalIgnoreCase));
            var unauthorized = devices.FirstOrDefault(d => d.State.Equals("unauthorized", StringComparison.OrdinalIgnoreCase));
            var offline = devices.FirstOrDefault(d => d.State.Equals("offline", StringComparison.OrdinalIgnoreCase));

            if (authorized.Serial is not null)
            {
                var model = Adb.Run(adb, ["shell", "getprop", "ro.product.model"])?.Trim();
                var android = Adb.Run(adb, ["shell", "getprop", "ro.build.version.release"])?.Trim();
                items.Add(new CheckItem("ADB", "USB 调试授权", CheckState.Ok,
                    $"{authorized.Serial} 已授权 · {model} · Android {android}"));

                var installed = Adb.GetInstalledVersionCode(adb);
                var embedded = Adb.ReadEmbeddedApkVersion();
                if (installed is null)
                {
                    items.Add(new CheckItem("ADB", "平板端 App", CheckState.Warn,
                        "尚未安装(首次启动会自动安装)"));
                }
                else if (embedded > 0 && installed < embedded)
                {
                    items.Add(new CheckItem("ADB", "平板端 App", CheckState.Warn,
                        $"已装 versionCode {installed},内置 {embedded};启动时会自动升级。"));
                }
                else
                {
                    items.Add(new CheckItem("ADB", "平板端 App", CheckState.Ok,
                        $"已安装 versionCode {installed}"));
                }
            }
            else if (unauthorized.Serial is not null)
            {
                items.Add(new CheckItem("ADB", "USB 调试授权", CheckState.Fail,
                    $"设备 {unauthorized.Serial} 已连接但未授权。",
                    "解锁平板,在弹出的「允许 USB 调试吗?」里点「允许」(勾选一律允许)。没弹窗就去开发者选项「撤销 USB 调试授权」再重新插线。"));
            }
            else if (offline.Serial is not null)
            {
                items.Add(new CheckItem("ADB", "USB 调试授权", CheckState.Fail,
                    $"设备 {offline.Serial} 处于 offline 状态。",
                    "重新插拔数据线,或执行 adb kill-server 后重试。"));
            }
            else
            {
                items.Add(new CheckItem("ADB", "USB 调试授权", CheckState.Fail,
                    "没有检测到通过 ADB 连接的平板。",
                    "1) 换一根能传数据的 USB 线;2) 平板打开「开发者选项 → USB 调试」;3) 插线后在平板上允许本机授权。"));
            }
        }

        // ---- FFmpeg ----
        var ffmpeg = Streamer.ResolveFfmpegDetailed(out var ffmpegSource);
        if (ffmpeg is null)
        {
            items.Add(new CheckItem("编码", "FFmpeg", CheckState.Fail,
                "未找到 ffmpeg.exe。",
                "点「下载 FFmpeg 组件」自动获取 LGPL 版本(约 80 MiB),或把 ffmpeg.exe 放到程序目录\\ffmpeg\\ 下。"));
        }
        else
        {
            var version = RunCapture(ffmpeg, ["-hide_banner", "-version"]);
            var firstLine = version?.Split('\n').FirstOrDefault()?.Trim();
            items.Add(new CheckItem("编码", "FFmpeg", CheckState.Ok,
                (firstLine ?? "已找到") + $"  ({ffmpegSource})"));

            // ---- GPU / 硬件编码器 ----
            try
            {
                var probes = AppStreamServer.ProbeEncoders(ffmpeg, 120);
                var ok = probes.Where(p => p.Ok).Select(p => p.Name).ToList();
                var mf = probes.FirstOrDefault(p => p.Name == "h264_mf");
                var nvenc = probes.FirstOrDefault(p => p.Name == "h264_nvenc");

                if (ok.Count == 0)
                {
                    items.Add(new CheckItem("编码", "GPU 编码器", CheckState.Fail,
                        "h264_nvenc / h264_mf / libx264 都不可用。",
                        "检查显卡驱动;或重新下载完整的 FFmpeg 构建。"));
                }
                else if (mf.Ok || nvenc.Ok)
                {
                    var detail = new StringBuilder();
                    detail.Append("可用: ").Append(string.Join(", ", ok));
                    items.Add(new CheckItem("编码", "GPU 编码器", CheckState.Ok, detail.ToString()));
                }
                else
                {
                    items.Add(new CheckItem("编码", "GPU 编码器", CheckState.Warn,
                        "硬件编码器不可用,只能软件编码(libx264)。",
                        "更新显卡驱动后重试;软件编码也能用,但 CPU 占用更高。"));
                }
            }
            catch (Exception ex)
            {
                items.Add(new CheckItem("编码", "GPU 编码器", CheckState.Warn, "探测失败:" + ex.Message));
            }
        }

        // ---- 端口 ----
        try
        {
            var probe = new TcpListener(IPAddress.Any, 5000);
            probe.Start();
            probe.Stop();
            items.Add(new CheckItem("网络", "TCP 端口 5000", CheckState.Ok, "空闲"));
        }
        catch (SocketException ex)
        {
            items.Add(new CheckItem("网络", "TCP 端口 5000", CheckState.Fail,
                "被占用或无法绑定:" + ex.Message,
                "关掉另一个正在运行的 VirtualDesk,或检查端口占用(netstat -ano | findstr :5000)。"));
        }

        // ---- 数据目录 ----
        try
        {
            var dir = AppPaths.ResolveDataDir();
            items.Add(new CheckItem("系统", "数据目录", CheckState.Ok, dir));
        }
        catch (Exception ex)
        {
            items.Add(new CheckItem("系统", "数据目录", CheckState.Fail, ex.Message));
        }

        return items;
    }

    /// <summary>把检查结果渲染成纯文本报告</summary>
    public static string Format(IEnumerable<CheckItem> items)
    {
        var list = items.ToList();
        var ok = list.Count(i => i.State == CheckState.Ok);
        var warn = list.Count(i => i.State == CheckState.Warn);
        var fail = list.Count(i => i.State == CheckState.Fail);

        var sb = new StringBuilder();
        sb.AppendLine("VirtualDesk 诊断报告");
        sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        sb.AppendLine($"结果: {ok} 项正常, {warn} 项警告, {fail} 项失败");
        sb.AppendLine(new string('=', 56));

        foreach (var group in list.GroupBy(i => i.Area))
        {
            sb.AppendLine();
            sb.AppendLine("【" + group.Key + "】");
            foreach (var item in group)
            {
                var tag = item.State switch
                {
                    CheckState.Ok => "[正常]",
                    CheckState.Warn => "[警告]",
                    _ => "[失败]",
                };
                sb.AppendLine($"  {tag} {item.Name}: {item.Detail}");
                if (!string.IsNullOrWhiteSpace(item.Hint))
                    sb.AppendLine("         → " + item.Hint.Replace("\n", "\n           "));
            }
        }

        sb.AppendLine();
        sb.AppendLine(new string('=', 56));
        sb.AppendLine(fail == 0
            ? (warn == 0 ? "全部检查通过,可以启动副屏。" : "没有致命问题;警告项可以按提示改善。")
            : "有失败项 —— 请按上面的「→」建议处理后再试。");

        return sb.ToString();
    }

    /// <summary>运行检查并把报告写到 exe 同目录的 诊断报告.txt;返回 (报告文本, 文件路径)</summary>
    public static (string Text, string? Path, int FailCount) WriteReport()
    {
        var items = RunAll();
        var text = Format(items);
        var fail = items.Count(i => i.State == CheckState.Fail);

        string? path = null;
        foreach (var dir in new[] { AppPaths.ExeDir, Path.GetTempPath() })
        {
            try
            {
                // ASCII 文件名给诊断脚本用(cmd 代码页问题);中文名给用户看
                var ascii = Path.Combine(dir, "diagnose-report.txt");
                File.WriteAllText(ascii, text, new UTF8Encoding(false));
                var chinese = Path.Combine(dir, "诊断报告.txt");
                try { File.WriteAllText(chinese, text, new UTF8Encoding(false)); } catch { /* 可选 */ }
                path = chinese;
                break;
            }
            catch
            {
                // 换下一个目录
            }
        }

        return (text, path, fail);
    }

    private static string? RunCapture(string exe, string[] args)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = System.Diagnostics.Process.Start(psi);
            if (p is null) return null;
            var output = p.StandardOutput.ReadToEnd();
            var err = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(15_000)) return null;
            return string.IsNullOrWhiteSpace(output) ? err : output;
        }
        catch
        {
            return null;
        }
    }
}
