using System.Drawing;
using System.Windows.Forms;

namespace VirtualDesk.App;

/// <summary>一键诊断窗口:显示逐项检查结果,可复制报告、下载 FFmpeg 组件。</summary>
internal sealed class DiagnosticsForm : Form
{
    private readonly TextBox _text = new();
    private readonly Label _status = new();
    private readonly Button _downloadButton = new();
    private readonly Button _recheckButton = new();

    public DiagnosticsForm()
    {
        Text = "VirtualDesk · 一键诊断";
        Width = 860;
        Height = 660;
        MinimumSize = new Size(700, 500);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(7, 11, 20);
        ForeColor = Color.FromArgb(226, 232, 245);

        _text.Multiline = true;
        _text.ReadOnly = true;
        _text.ScrollBars = ScrollBars.Vertical;
        _text.Dock = DockStyle.Fill;
        _text.BorderStyle = BorderStyle.None;
        _text.BackColor = Color.FromArgb(7, 11, 20);
        _text.ForeColor = Color.FromArgb(203, 213, 225);
        _text.Font = new Font("Microsoft YaHei UI", 9.5F);
        _text.Text = "正在检查…";
        _text.Padding = new Padding(12);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 92, BackColor = Color.FromArgb(7, 11, 20) };
        _status = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = Color.FromArgb(148, 163, 184),
            Text = "",
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 54,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(14, 6, 14, 6),
        };

        _recheckButton = MakeButton("重新检测", Color.FromArgb(34, 211, 238), () => _ = RunChecksAsync());
        _downloadButton = MakeButton("下载 FFmpeg 组件 (LGPL)", Color.FromArgb(45, 58, 84), () => _ = DownloadFfmpegAsync(), 210);
        var copyButton = MakeButton("复制报告", Color.FromArgb(45, 58, 84), () =>
        {
            try
            {
                Clipboard.SetText(_text.Text);
                _status.Text = "报告已复制到剪贴板。";
            }
            catch (Exception ex)
            {
                _status.Text = "复制失败:" + ex.Message;
            }
        });
        var closeButton = MakeButton("关闭", Color.FromArgb(30, 41, 59), Close);

        buttons.Controls.Add(_recheckButton);
        buttons.Controls.Add(_downloadButton);
        buttons.Controls.Add(copyButton);
        buttons.Controls.Add(closeButton);

        bottom.Controls.Add(_status);
        bottom.Controls.Add(buttons);

        Controls.Add(_text);
        Controls.Add(bottom);

        Shown += async (_, _) => await RunChecksAsync();
    }

    private static Button MakeButton(string text, Color backColor, Action onClick, int width = 112)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = false,
            Width = width,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = backColor,
            ForeColor = Color.FromArgb(4, 18, 26),
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
            Margin = new Padding(0, 0, 8, 0),
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => onClick();
        return button;
    }

    private async Task RunChecksAsync()
    {
        _recheckButton.Enabled = false;
        _status.Text = "正在检查(可能要几秒)…";
        try
        {
            var (text, path, fail) = await Task.Run(Diagnostics.WriteReport);
            _text.Text = text.Replace("\n", "\r\n");
            _status.Text = fail == 0
                ? "没有失败项。报告:" + (path ?? "(未能写文件)")
                : $"有 {fail} 项失败,请按报告里的建议处理。报告:" + (path ?? "(未能写文件)");
            _status.ForeColor = fail == 0 ? Color.FromArgb(74, 222, 128) : Color.FromArgb(251, 146, 160);
        }
        catch (Exception ex)
        {
            _text.Text = "诊断执行失败:" + ex;
            _status.Text = "诊断异常";
        }
        finally
        {
            _recheckButton.Enabled = true;
        }
    }

    private async Task DownloadFfmpegAsync()
    {
        _downloadButton.Enabled = false;
        var progress = new Progress<string>(s => _status.Text = s);
        try
        {
            await Task.Run(() => FfmpegComponent.DownloadAsync(s => ((IProgress<string>)progress).Report(s)));
            _status.Text = "FFmpeg 组件已下载到:" + FfmpegComponent.TargetDir;
            await RunChecksAsync();
        }
        catch (Exception ex)
        {
            _status.Text = "下载失败:" + ex.Message;
            MessageBox.Show(this, "下载 FFmpeg 失败:\n" + ex.Message + "\n\n也可以手动把 ffmpeg.exe 放到程序目录\\ffmpeg\\ 下。",
                "VirtualDesk", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _downloadButton.Enabled = true;
        }
    }
}
