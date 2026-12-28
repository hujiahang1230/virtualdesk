using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace VirtualDesk.App;

/// <summary>
/// 虚拟显示向导:把「装 Virtual-Display-Driver → 检测到虚拟屏 → 设为扩展 → 设分辨率」
/// 做成一步步的引导面板。检测自动进行;动作需要用户点按钮(安装会弹 UAC)。
/// </summary>
internal sealed class SetupWizardForm : Form
{
    private readonly Label _state = new();
    private readonly Label _message = new();
    private readonly Button _install = new();
    private readonly Button _openGithub = new();
    private readonly Button _extend = new();
    private readonly Button _set1920 = new();
    private readonly Button _settings = new();
    private readonly Button _deviceManager = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1500 };

    private DisplayInfo.Display? _virtual;

    public SetupWizardForm()
    {
        Text = "VirtualDesk · 虚拟显示向导";
        Width = 780;
        Height = 560;
        MinimumSize = new Size(720, 500);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(7, 11, 20);
        ForeColor = Color.FromArgb(226, 232, 245);

        _state.AutoSize = false;
        _state.Location = new Point(24, 18);
        _state.Size = new Size(710, 250);
        _state.Font = new Font("Microsoft YaHei UI", 10.5F);
        _state.ForeColor = Color.FromArgb(203, 213, 225);

        _message.AutoSize = false;
        _message.Location = new Point(24, 272);
        _message.Size = new Size(710, 60);
        _message.Font = new Font("Microsoft YaHei UI", 9.5F);
        _message.ForeColor = Color.FromArgb(250, 204, 21);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 166,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(18, 10, 18, 10),
            BackColor = Color.FromArgb(7, 11, 20),
        };

        _install = MakeButton("① 安装 Virtual-Display-Driver (winget)", Color.FromArgb(34, 211, 238), InstallDriver, 300);
        _openGithub = MakeButton("打开驱动下载页 (GitHub)", Color.FromArgb(45, 58, 84), () => OpenUrl("https://github.com/VirtualDrivers/Virtual-Display-Driver/releases"), 220);
        _deviceManager = MakeButton("打开设备管理器", Color.FromArgb(45, 58, 84), () => StartShell("devmgmt.msc"), 152);
        _extend = MakeButton("设为「扩展这些显示器」", Color.FromArgb(34, 211, 238), ExtendDisplays, 220);
        _set1920 = MakeButton("设为 1920×1080 @120Hz", Color.FromArgb(34, 211, 238), SetResolution, 216);
        _settings = MakeButton("打开 Windows 显示设置", Color.FromArgb(45, 58, 84), () => OpenUrl("ms-settings:display"), 190);
        var done = MakeButton("完成", Color.FromArgb(30, 41, 59), Close, 100);

        buttons.Controls.AddRange([_install, _openGithub, _deviceManager, _extend, _set1920, _settings, done]);

        Controls.Add(_state);
        Controls.Add(_message);
        Controls.Add(buttons);

        _timer.Tick += (_, _) => RefreshState();
        _timer.Start();
        Shown += (_, _) => RefreshState();
    }

    private static Button MakeButton(string text, Color backColor, Action onClick, int width)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Width = width,
            Height = 40,
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = Color.FromArgb(4, 18, 26),
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 8),
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        return button;
    }

    private void RefreshState()
    {
        try
        {
            var displays = DisplayInfo.Enumerate();
            _virtual = displays.FirstOrDefault(d => !d.IsPrimary && d.IsLikelyVirtual)
                       ?? displays.FirstOrDefault(d => !d.IsPrimary);

            if (_virtual is null)
            {
                _state.ForeColor = Color.FromArgb(250, 204, 21);
                _state.Text =
                    "【第 1 步】 还没有检测到虚拟显示器\r\n\r\n" +
                    "Windows 必须先有第二块「显示器」才能扩展桌面 —— 这需要虚拟显示驱动。\r\n" +
                    "点下面的按钮,用 winget 安装开源的 Virtual-Display-Driver(需要管理员权限,\r\n" +
                    "会弹出 UAC 确认框;大约 1 分钟)。\r\n\r\n" +
                    "装好后这个窗口会自动检测到它,并显示下一步。\r\n" +
                    "不想装驱动? 也可以直接关闭本窗口,用主面板的「镜像主屏模式」(不扩展桌面)。";
                _install.Enabled = true;
                _extend.Enabled = false;
                _set1920.Enabled = false;
            }
            else
            {
                var current = DisplayControl.CurrentMode(_virtual.DeviceName) ?? "(读取失败)";
                var hint = string.Empty;
                if ((_virtual.Description ?? string.Empty).Length == 0) hint = "";
                _state.ForeColor = Color.FromArgb(74, 222, 128);
                _state.Text =
                    "✅ 已检测到虚拟显示器\r\n\r\n" +
                    $"  {_virtual.Description}\r\n" +
                    $"  {_virtual.DeviceName} · {_virtual.Width}×{_virtual.Height} · 当前 {current}\r\n\r\n" +
                    "【第 2 步】 如果当前不是「扩展」模式,点下面的「设为扩展这些显示器」。\r\n" +
                    "【第 3 步】 点「设为 1920×1080 @120Hz」让分辨率和刷新率匹配平板(120Hz)。\r\n" +
                    "完成后关闭本窗口,回到主面板点「启动副屏」。\r\n" +
                    hint;
                _install.Enabled = false;
                _extend.Enabled = true;
                _set1920.Enabled = true;
            }
        }
        catch (Exception ex)
        {
            _message.Text = "检测失败:" + ex.Message;
        }
    }

    private void InstallDriver()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "winget",
                Arguments = "install --id VirtualDrivers.Virtual-Display-Driver -e --accept-package-agreements --accept-source-agreements",
                UseShellExecute = true,
            };
            Process.Start(psi);
            _message.Text = "已启动 winget 安装。请在弹出的窗口里确认(会请求管理员权限)。装好后本页会自动检测到虚拟屏。";
        }
        catch (Exception ex)
        {
            _message.Text = "无法启动 winget(" + ex.Message + ")。可以点「打开驱动下载页 (GitHub)」手动下载安装,或用「打开设备管理器」检查是否已经装好但被禁用。";
        }
    }

    private void ExtendDisplays()
    {
        var result = DisplayControl.ExtendDisplays();
        _message.Text = result.Message;
        RefreshState();
    }

    private void SetResolution()
    {
        if (_virtual is null) { RefreshState(); return; }
        var result = DisplayControl.TrySetMode(_virtual.DeviceName, 1920, 1080, 120);
        _message.Text = result.Message;
        RefreshState();
    }

    private void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _message.Text = "无法打开:" + ex.Message;
        }
    }

    private void StartShell(string command)
    {
        try
        {
            Process.Start(new ProcessStartInfo(command) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _message.Text = "无法打开:" + ex.Message;
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        base.OnFormClosed(e);
    }
}
