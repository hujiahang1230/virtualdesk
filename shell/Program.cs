using System.Text;

namespace VirtualDesk.App;

/// <summary>
/// VirtualDesk · PC 端入口。
///
/// 启动顺序:定位数据目录 → 初始化日志 → 打开控制面板(检测虚拟屏/ADB/FFmpeg 都在面板里做)。
/// 旧版的浏览器/WebRTC 路径(Next.js + PostgreSQL + 内置 HTTP 信令服务)已彻底删除。
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        // 第一件事:确保临时目录可写。
        // 后面的每一件事(.NET 自身、WinForms、SQLite)都可能在 %TEMP% 里建文件,
        // %TEMP% 不可写时会在很早的地方抛 UnauthorizedAccessException,连日志都来不及写。
        AppPaths.EnsureWritableTemp();

        // 第二件事:声明 DPI 感知,否则枚举到的显示器分辨率会被按缩放比虚拟化
        // (1920×1080 在 125% 缩放下读成 1536×864),和浏览器报告的物理像素对不上。
        DisplayInfo.EnsureDpiAwareness();

        if (args.Any((a) => a is "--diagnose" or "-d"))
        {
            RunDiagnose();
            return;
        }

        // --stream-app:推给自研 Android App(ADB 自动安装/启动/端口反代)
        var appIndex = Array.IndexOf(args, "--stream-app");
        if (appIndex >= 0)
        {
            RunAppStream(args, appIndex);
            return;
        }

        // --stream:面向 VLC 的 MPEG-TS 推流(调试/播放器兼容用)
        //   --stream              自动猜平板地址(USB 链路的网关)
        //   --stream 127.0.0.1    指定地址,便于本机自测
        var streamIndex = Array.IndexOf(args, "--stream");
        if (streamIndex >= 0)
        {
            RunStream(args, streamIndex);
            return;
        }

        var dataDir = string.Empty;
        try
        {
            dataDir = AppPaths.ResolveDataDir();
            Log.Init(dataDir);
            Log.Info($"VirtualDesk 单文件版启动,exe = {AppPaths.ExePath}");
            Log.Info($".NET {Environment.Version} / {Environment.OSVersion.VersionString}");
            Log.Info("临时目录:" + Path.GetTempPath());

            // 程序本身不需要管理员权限。以前这里有一条"提权会让拉起的浏览器带上管理员令牌"
            // 的提示 —— 现在不再启动浏览器,那条提示已经没有意义,只保留日志记录。
            if (AppPaths.IsElevated)
            {
                Log.Warn("以管理员权限运行;本程序不需要管理员权限");
            }

            // 界面只服务 Android 副屏这一条路径。
            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm(dataDir));
        }
        catch (Exception ex)
        {
            Log.Error("启动失败: " + ex);
            ShowError(
                "VirtualDesk 启动失败",
                ex.Message + "\n\n完整日志:\n" + (Log.File ?? Path.Combine(dataDir, "运行日志.txt")));
        }
    }

    /// <summary>
    /// 面向自研 Android App 的一键副屏。
    ///
    /// 做的事情(全部由 PC 发起,平板上不需要任何操作):
    ///   1. 找到 adb 与已连接的平板
    ///   2. adb reverse 建立端口隧道(平板上的 127.0.0.1:port 直达 PC)
    ///   3. adb install 安装/升级 APK
    ///   4. 启动推流服务(等平板来连)
    ///   5. adb shell am start 拉起 App,并保持屏幕常亮
    ///
    /// 用法:
    ///   --stream-app                 默认端口 5000 / 120fps / 20M
    ///   --stream-app 5000 30 8M      指定端口/帧率/码率(帧率调低可省 CPU/带宽)
    ///   --stream-app --fit           完整显示(留黑边),默认是铺满(裁切)
    ///   --stream-app --mirror        强制镜像主屏(没有虚拟显示器时的降级模式)
    /// </summary>
    private static void RunAppStream(string[] args, int index)
    {
        var dataDir = string.Empty;
        try
        {
            dataDir = AppPaths.ResolveDataDir();
            Log.Init(dataDir);
            Log.Info("===== 一键副屏(Android App)=====");

            var port = index + 1 < args.Length && int.TryParse(args[index + 1], out var p) ? p : 5000;
            // 默认 120fps:平板面板是 120Hz,与流帧率 1:1 时节奏最均匀、显示延迟最低
            // 早先默认 30 是照搬了"GDI 最多 45fps"的旧测量结果 —— 那是在机器有其他负载时测的。
            var fps = index + 2 < args.Length && int.TryParse(args[index + 2], out var f) ? f : 120;
            // USB 直连带宽充裕,12M 给 60fps 留足余量(1080p60 一般 6~12M)
            var bitrate = index + 3 < args.Length ? args[index + 3] : "20M";
            var mirror = args.Contains("--mirror");

            // ---- adb ----
            // VD_SKIP_ADB=1 时跳过 ADB 环节,只起推流服务。
            // 用途:平板已手动装好 App、或没有可用 adb 时仍能推流;也便于自动化测试协议。
            var skipAdb = Environment.GetEnvironmentVariable("VD_SKIP_ADB") == "1";
            string? adb = null;

            if (!skipAdb)
            {
                adb = Adb.ResolveAdb();
                if (adb is null)
                {
                    Fail("步骤① 检查运行环境 · 找不到 adb.exe。请把 platform-tools 里的 adb.exe 放到程序目录,或加入 PATH。\n" +
                         "若想跳过 ADB 手工装 App,可设置环境变量 VD_SKIP_ADB=1。");
                    return;
                }
                Log.Info("adb = " + adb);

                var (serial, message) = Adb.FindDevice(adb);
                if (serial is null)
                {
                    Fail("步骤② 连接平板 · 没有可用的平板:\n" + message);
                    return;
                }
                Log.Info($"设备 {serial} 已就绪");
            }
            else
            {
                Log.Info("VD_SKIP_ADB=1,跳过 ADB(不安装/不启动,只推流)");
                Console.WriteLine("  ⚠ 已跳过 ADB:请自行在平板上安装并打开「VirtualDesk」");
            }

            // ---- APK ----
            // 即使跳过 ADB 也解析一次:一是把结果打出来便于排查,二是顺带验证
            // 内嵌资源能否正常释放(单文件分发时这是唯一来源)。
            var apk = ResolveApkPath();
            if (apk is null)
            {
                if (!skipAdb)
                {
                    Fail("步骤① 检查运行环境 · 找不到 APK(virtualdesk-viewer.apk)。请把它放到程序目录,或先运行 tools/build-apk.mjs。");
                    return;
                }
                Console.WriteLine("  ⚠ 未找到 APK(跳过 ADB 模式,不影响推流)");
            }
            else
            {
                Log.Info("APK = " + apk + $"({new FileInfo(apk).Length / 1024} KiB)");
                Console.WriteLine($"  ✓ APK 就绪:{Path.GetFileName(apk)}({new FileInfo(apk).Length / 1024} KiB)");
            }

            // ---- 端口隧道 ----
            if (!skipAdb)
            {
                if (!Adb.Reverse(adb!, port))
                {
                    Fail("步骤③ 建立端口隧道 · adb reverse 失败。请确认平板已授权、数据线正常。");
                    return;
                }
                Log.Info($"端口隧道已建立:tcp:{port} → 平板 127.0.0.1:{port}");
                Console.WriteLine($"  ✓ 端口隧道已建立(平板 127.0.0.1:{port} → 本机)");

                // ---- 安装(只在 APK 变化或未安装时才真正执行)----
                var install = Adb.InstallIfNeeded(adb!, apk!, dataDir, Adb.ReadEmbeddedApkVersion());
                if (!install.Ready)
                {
                    Fail("步骤④ 安装平板端 App · " + install.Message);
                    return;
                }
                Console.WriteLine("  ✓ App " + install.Message);
            }

            // ---- 推流服务(先起来,等平板连)----
            AppStreamServer? started = null;
            try
            {
                started = new AppStreamServer(port, fps, bitrate, mirror);
            }
            catch (Exception ex)
            {
                Fail("步骤⑤ 启动推流服务 · " + ex.Message);
                return;
            }
            using var server = started;
            server.Start();

            Console.WriteLine();
            Console.WriteLine("  一键副屏已就绪");
            Console.WriteLine("    捕获区域  " + server.CaptureRegion);
            Console.WriteLine("    编码器    " + server.Encoder);
            Console.WriteLine($"    参数      {fps}fps, {bitrate}");
            Console.WriteLine();

            // ---- 启动 App ----
            if (!skipAdb)
            {
                // --fit:显示完整画面(留黑边);默认是铺满(裁掉溢出的两侧)
                var fill = !args.Contains("--fit");
                if (!Adb.StartApp(adb!, port, fill, fps))
                {
                    Console.WriteLine("  ⚠ 步骤⑥ 启动平板 App 失败:请手动点开平板上的「VirtualDesk」");
                }
                else
                {
                    Console.WriteLine($"  ✓ 已在平板上启动「VirtualDesk」({(fill ? "铺满" : "完整显示")})");
                }
                Adb.StayAwake(adb!);
            }

            Console.WriteLine();
            Console.WriteLine(skipAdb
                ? "  等待平板上的「VirtualDesk」连接(按回车停止)…"
                : "  平板端不需要任何操作。按回车停止…");

            var stop = new ManualResetEventSlim(false);
            if (!Console.IsInputRedirected)
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        Console.ReadLine();
                    }
                    catch
                    {
                        // 忽略
                    }
                    stop.Set();
                });
            }
            else
            {
                Log.Info("标准输入已重定向,不等待回车;结束进程即可停止");
            }

            while (!stop.IsSet)
            {
                Thread.Sleep(500);
            }

            Log.Info("一键副屏结束");
        }
        catch (Exception ex)
        {
            Log.Error("一键副屏启动失败:" + ex);
            Fail("未预期的错误 · " + ex.Message);
        }
    }

    /// <summary>
    /// 找 APK:优先程序目录,其次开发时的构建输出,最后用 exe 内嵌的那份。
    ///
    /// 内嵌是为了"单文件分发":用户只拿到一个 virtualdesk.exe,也能把 App 装到平板上,
    /// 不需要另外拷一个 apk 文件。释放位置放在数据目录,便于复用与排查。
    /// 控制面板也复用这个方法。
    /// </summary>
    internal static string? ResolveApkPath()
    {
        string[] candidates =
        [
            Path.Combine(AppPaths.ExeDir, "virtualdesk-viewer.apk"),
        ];

        // 开发时 APK 在项目 tools/apk 下,与 exe 的层级关系随构建方式而变,逐层向上找
        var dev = AppPaths.FindUpwards(Path.Combine("tools", "apk", "virtualdesk-viewer.apk"));
        if (dev is not null) candidates = [.. candidates, dev];

        foreach (var candidate in candidates)
        {
            try
            {
                var full = Path.GetFullPath(candidate);
                if (File.Exists(full)) return full;
            }
            catch
            {
                // 忽略非法路径
            }
        }

        // 退回内嵌资源:释放到数据目录
        try
        {
            using var resource = typeof(Program).Assembly.GetManifestResourceStream("VirtualDesk.Viewer.apk");
            if (resource is null) return null;

            var target = Path.Combine(AppPaths.ResolveDataDir(), "virtualdesk-viewer.apk");
            using (var file = File.Create(target))
            {
                resource.CopyTo(file);
            }
            Log.Info("已从内嵌资源释放 APK:" + target);
            return target;
        }
        catch (Exception ex)
        {
            Log.Warn("释放内嵌 APK 失败:" + ex.Message);
            return null;
        }
    }

    private static void Fail(string message)
    {
        Log.Error(message);
        Console.Error.WriteLine();
        Console.Error.WriteLine("  ✗ " + message.Replace("\n", "\n    "));
        Console.Error.WriteLine();
        Environment.ExitCode = 1;
    }

    /// <summary>
    /// 原生推流模式:不起 HTTP 服务,也不开浏览器,直接把虚拟显示器推给平板。
    ///
    /// 用法:
    ///   --stream                 自动猜本机地址(优先 USB 直连链路)
    ///   --stream 127.0.0.1       指定给用户看的地址(本机自测)
    ///   --stream 192.168.42.1 5000 30 6M   指定地址/端口/帧率/码率
    ///
    /// 平板端用 VLC 打开 tcp://本机IP:端口 即可观看。按回车或 Ctrl+C 停止。
    /// </summary>
    private static void RunStream(string[] args, int index)
    {
        var dataDir = string.Empty;
        try
        {
            dataDir = AppPaths.ResolveDataDir();
            Log.Init(dataDir);
            Log.Info("===== 原生推流模式 =====");

            // 参数:--stream [host] [port] [fps] [bitrate]
            string? host = index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal)
                ? args[index + 1]
                : null;
            var port = index + 2 < args.Length && int.TryParse(args[index + 2], out var p) ? p : 5000;
            var fps = index + 3 < args.Length && int.TryParse(args[index + 3], out var f) ? f : 120;
            var bitrate = index + 4 < args.Length ? args[index + 4] : "20M";

            if (host is null)
            {
                // 优先用 USB 直连链路的地址:平板和它在同一网段,直接可达
                host = AppPaths.LanAddresses().Select((c) => c.Address).FirstOrDefault()
                       ?? Streamer.GuessTabletAddress()
                       ?? "127.0.0.1";
                Log.Info("自动选择本机地址:" + host);
            }

            using var streamer = new Streamer();
            streamer.Start(host, port, fps, bitrate);

            Console.WriteLine();
            Console.WriteLine("  原生推流已启动(不经过浏览器)");
            Console.WriteLine("    捕获区域  " + streamer.CaptureRegion);
            Console.WriteLine("    编码器    " + streamer.Encoder);
            Console.WriteLine($"    平板连接  {streamer.ClientUrl}");
            Console.WriteLine($"    参数      {fps}fps, {bitrate}");
            Console.WriteLine();
            Console.WriteLine("  平板端(VLC):");
            Console.WriteLine("    「网络」→「流」→ 输入 " + streamer.ClientUrl);
            Console.WriteLine("    建议把网络缓存调到 100~200ms 以降低延迟");
            Console.WriteLine();
            Console.WriteLine("  注意:ffmpeg 会先等待平板连接,连上之后才开始编码。");
            Console.WriteLine("  按回车停止推流…");
            Console.WriteLine();

            // 停止条件:
            //   1. 标准输入可用时,读一行(用户在终端里按回车)
            //   2. 标准输入被重定向/关闭时,不去读 —— 否则 ReadLine 会立刻返回 null,
            //      程序瞬间退出,而调用方还以为在推流(这个坑踩过一次:导致接收端一直干等)
            var stop = new ManualResetEventSlim(false);
            if (!Console.IsInputRedirected)
            {
                _ = Task.Run(() =>
                {
                    try
                    {
                        Console.ReadLine();
                    }
                    catch
                    {
                        // 忽略
                    }
                    stop.Set();
                });
            }
            else
            {
                Log.Info("标准输入已重定向,不等待回车;结束进程即可停止推流");
            }

            // 守护循环:ffmpeg 在客户端断开后会以 -10053 之类错误退出,
            // 这里自动重新起一次,让平板随时可以重连(否则用户一断线就得回电脑重启)。
            var restarts = 0;
            while (!stop.IsSet)
            {
                while (!stop.IsSet && !streamer.HasExited)
                {
                    Thread.Sleep(500);
                }

                if (stop.IsSet) break;

                restarts += 1;
                Log.Warn($"推流中断,准备第 {restarts} 次重连(等平板重新连接)");
                Console.WriteLine($"  推流中断,已自动重启第 {restarts} 次 —— 平板可以重新连接");

                streamer.Dispose();
                Thread.Sleep(1000);
                if (stop.IsSet) break;

                try
                {
                    streamer.Start(host, port, fps, bitrate);
                }
                catch (Exception ex)
                {
                    Log.Error("重启推流失败:" + ex.Message);
                    break;
                }
            }

            Log.Info("推流结束");
        }
        catch (Exception ex)
        {
            Log.Error("推流启动失败:" + ex);
            Console.Error.WriteLine("推流启动失败:" + ex.Message);
            Environment.ExitCode = 1;
        }
    }

    /// <summary>
    /// 诊断:逐项检查 ADB、平板授权、FFmpeg、虚拟显示驱动、GPU 编码器、端口与数据目录,
    /// 生成可读报告(诊断报告.txt)。加 --no-ui 可在脚本里调用而不弹窗。
    /// </summary>
    private static void RunDiagnose()
    {
        var (text, path, fail) = Diagnostics.WriteReport();
        Console.WriteLine(text);
        if (path is not null) Console.WriteLine("报告已写入: " + path);
        Environment.ExitCode = fail > 0 ? 1 : 0;

        var hasNoUi = Environment.GetCommandLineArgs().Any(a => a.Equals("--no-ui", StringComparison.OrdinalIgnoreCase));
        if (!hasNoUi)
        {
            try
            {
                MessageBox.Show(
                    text + (path is null ? "" : "\n\n报告文件:\n" + path),
                    "VirtualDesk 诊断报告",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch
            {
                // 没有交互桌面时忽略
            }
        }
    }
    private static void ShowError(string title, string message)
    {
        try
        {
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch
        {
            // 没有桌面环境时忽略
        }
    }
}
