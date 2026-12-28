using System.Diagnostics;
using System.Runtime.InteropServices;

namespace VirtualDesk.App;

/// <summary>
/// 显示拓扑与分辨率的少量控制(供「虚拟显示向导」使用)。
///
/// 只做三件事:枚举可选模式、切换分辨率/刷新率、把桌面切成「扩展」。
/// 失败不抛异常,返回 (是否成功, 说明),由向导原样展示给用户。
/// </summary>
internal static class DisplayControl
{
    private const int EnumCurrentSettings = -1;
    private const uint CdsUpdateRegistry = 0x00000001;
    private const uint SdcApply = 0x00000080;
    private const uint SdcTopologyExtend = 0x00000004;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public short SpecVersion;
        public short DriverVersion;
        public short Size;
        public short DriverExtra;
        public int Fields;
        public int PositionX;
        public int PositionY;
        public int DisplayOrientation;
        public int DisplayFixedOutput;
        public short Color;
        public short Duplex;
        public short YResolution;
        public short TTOption;
        public short Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
        public short LogPixels;
        public int BitsPerPel;
        public int PelsWidth;
        public int PelsHeight;
        public int DisplayFlags;
        public int DisplayFrequency;
        public int ICMMethod;
        public int ICMIntent;
        public int MediaType;
        public int DitherType;
        public int Reserved1;
        public int Reserved2;
        public int PanningWidth;
        public int PanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DevMode devMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(string? deviceName, ref DevMode devMode, IntPtr hwnd, uint flags, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(uint numPathArrayElements, IntPtr pathArray,
        uint numModeArrayElements, IntPtr modeArray, uint flags);

    /// <summary>读取显示器当前的 宽×高@刷新率;失败返回 null</summary>
    public static string? CurrentMode(string deviceName)
    {
        try
        {
            var dm = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
            if (!EnumDisplaySettings(deviceName, EnumCurrentSettings, ref dm)) return null;
            return $"{dm.PelsWidth}×{dm.PelsHeight} @ {dm.DisplayFrequency}Hz";
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 把指定显示器切到 width×height。刷新率优先用 preferHz,没有就选 ≤preferHz 里最高的。
    /// </summary>
    public static (bool Ok, string Message) TrySetMode(string deviceName, int width, int height, int preferHz = 120)
    {
        try
        {
            var candidates = new List<(int Hz, DevMode Mode)>();
            for (var i = 0; i < 1000; i += 1)
            {
                var dm = new DevMode { Size = (short)Marshal.SizeOf<DevMode>() };
                if (!EnumDisplaySettings(deviceName, i, ref dm)) break;
                if (dm.PelsWidth == width && dm.PelsHeight == height) candidates.Add((dm.DisplayFrequency, dm));
            }

            if (candidates.Count == 0)
            {
                return (false, $"该显示器不支持 {width}×{height}。");
            }

            var desired = candidates.FirstOrDefault(c => c.Hz == preferHz);
            if (desired.Mode.PelsWidth == 0)
            {
                desired = candidates.Where(c => c.Hz <= preferHz).OrderByDescending(c => c.Hz).FirstOrDefault();
            }
            if (desired.Mode.PelsWidth == 0)
            {
                desired = candidates.OrderBy(c => c.Hz).First();
            }

            var mode = desired.Mode;
            mode.Size = (short)Marshal.SizeOf<DevMode>();

            var result = ChangeDisplaySettingsEx(deviceName, ref mode, IntPtr.Zero, CdsUpdateRegistry, IntPtr.Zero);
            return result switch
            {
                0 => (true, $"已切换到 {mode.PelsWidth}×{mode.PelsHeight} @ {mode.DisplayFrequency}Hz"),
                1 => (true, $"已切换到 {mode.PelsWidth}×{mode.PelsHeight} @ {mode.DisplayFrequency}Hz(需注销后完全生效)"),
                _ => (false, $"切换失败(错误码 {result})。可以在「显示设置」里手动选择分辨率。"),
            };
        }
        catch (Exception ex)
        {
            return (false, "切换分辨率失败:" + ex.Message);
        }
    }

    /// <summary>把桌面设为「扩展这些显示器」。先试 SetDisplayConfig,不行再调 DisplaySwitch.exe。</summary>
    public static (bool Ok, string Message) ExtendDisplays()
    {
        try
        {
            var r = SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, SdcApply | SdcTopologyExtend);
            if (r == 0) return (true, "已切换到「扩展这些显示器」");
        }
        catch
        {
            // 继续走 DisplaySwitch
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "DisplaySwitch.exe"),
                Arguments = "/extend",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p is null) return (false, "无法调用 DisplaySwitch.exe");
            p.WaitForExit(5000);
            return (true, "已请求切换到「扩展这些显示器」(可用 Win+P 确认)");
        }
        catch (Exception ex)
        {
            return (false, "切换扩展模式失败:" + ex.Message + "(可以按 Win+P 手动选择「扩展」)");
        }
    }
}
