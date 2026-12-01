// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class PrivacyCenterForm : Form
    {
        private readonly Func<ManagedApplication> application;
        private readonly Func<bool> active;
        private readonly Func<bool> cleanupPending;
        private readonly DashboardForm dashboard;
        private readonly Label appLabel, rtcState, dnsState, quicState, result;
        private readonly UiButton edit, probe, logs, clear;
        private readonly CheckBox screenshot;
        private readonly UiOperation cancellation = new UiOperation();
        private readonly ThemePalette palette = UiTheme.Current;
        private bool running;

        internal PrivacyCenterForm(Func<ManagedApplication> application, Func<bool> active,
            string logsDirectory, DashboardForm dashboard, Action editApplication,
            Func<bool> cleanupPending = null)
        {
            this.application = application;
            this.active = active;
            this.cleanupPending = cleanupPending;
            this.dashboard = dashboard;
            Text = "隐私保护 · " + AppInfo.DisplayVersion;
            ClientSize = new Size(880, 760);
            MinimumSize = new Size(800, 740);
            StartPosition = FormStartPosition.CenterParent;
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 20, 24, 18),
                ColumnCount = 1,
                RowCount = 5
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 276));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 168));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 124));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);

            var header = new Panel { Dock = DockStyle.Fill };
            header.Controls.Add(new Label
            {
                Text = "隐私保护中心",
                AutoSize = true,
                Font = UiTheme.HeadingFont(20F),
                ForeColor = palette.TextPrimary
            });
            appLabel = new Label
            {
                AutoSize = true,
                Location = new Point(2, 44),
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular)
            };
            header.Controls.Add(appLabel);
            layout.Controls.Add(header, 0, 0);

            var network = SectionCard("网络保护状态");
            rtcState = StateRow(network, "WebRTC 直连限制", 46);
            dnsState = StateRow(network, "浏览器 DNS 限制", 78);
            quicState = StateRow(network, "QUIC / HTTP3", 110);
            Note(network, "启动参数不代表实际阻断；Codex / Electron 的行为尚未验证。", 146, 28);
            edit = ButtonAt(network, "编辑应用隐私选项", 18, 182, 190, UiButtonRole.Secondary);
            probe = ButtonAt(network, "运行本地 WebRTC 测试", 220, 182, 224, UiButtonRole.Primary);
            Note(network, "本地测试仅支持 Chrome / Edge，使用隔离浏览器，不连接公网 STUN。", 228, 32);
            layout.Controls.Add(network, 0, 1);

            var data = SectionCard("日志与本机数据");
            Note(data, "新日志仅保存固定事件和错误类别，不保存节点名称、地址、订阅和原始错误。", 44, 28);
            Note(data, "新日志上限：每份 1 MB + 一份轮转备份 · 最多保留 7 天。旧日志未自动脱敏。", 74, 28);
            logs = ButtonAt(data, "打开日志目录", 18, 108, 190, UiButtonRole.Secondary);
            clear = ButtonAt(data, "清理本项目日志", 220, 108, 224, UiButtonRole.Danger);
            layout.Controls.Add(data, 0, 2);

            var screen = SectionCard("截图隐私模式");
            screenshot = new CheckBox
            {
                Text = "隐藏节点名称、档案名称、应用名称和个人路径",
                Location = new Point(18, 44),
                Width = 730,
                Height = 28,
                Checked = dashboard.ScreenshotPrivacy,
                ForeColor = palette.TextPrimary
            };
            screen.Controls.Add(screenshot);
            Note(screen, "仅隐藏本项目界面信息，不修改节点或路由；开启时管理窗口会受限。", 76, 30);
            layout.Controls.Add(screen, 0, 3);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(0, 8, 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            result = new Label
            {
                Text = "效果未验证",
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = palette.TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft
            };
            footer.Controls.Add(result, 0, 0);
            var close = new UiButton { Text = "关闭", Dock = DockStyle.Top, Height = 36, Role = UiButtonRole.Primary, Margin = new Padding(0, 6, 0, 0) };
            close.ApplyTheme(palette);
            close.Click += delegate { Close(); };
            footer.Controls.Add(close, 1, 0);
            layout.Controls.Add(footer, 0, 4);
            CancelButton = close;

            edit.Click += delegate { editApplication(); RefreshStates(); };
            screenshot.CheckedChanged += delegate { dashboard.SetScreenshotPrivacy(screenshot.Checked); RefreshStates(); };
            logs.Click += delegate
            {
                try { using (Process opened = Process.Start(new ProcessStartInfo(logsDirectory) { UseShellExecute = true })) { } }
                catch { result.Text = "日志目录无法打开。"; }
            };
            clear.Click += delegate
            {
                if (active() || (cleanupPending != null && cleanupPending())) return;
                if (MessageBox.Show(this, "清理本项目三份日志及各自的轮转备份？删除后不能从程序中恢复。节点、设置和其他文件会保留。",
                    "清理日志", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                try { int count = PrivacyLog.Clear(logsDirectory); result.Text = "已清理 " + count + " 份日志；其他文件保留。"; }
                catch { result.Text = "清理未完成；请检查目录权限，程序不会删除链接或其他文件。"; }
            };
            probe.Click += async delegate { await RunProbe(); };
            FormClosed += delegate { cancellation.Dispose(); };
            Disposed += delegate { cancellation.Dispose(); };
            RefreshStates();
        }

        private UiCardPanel SectionCard(string title)
        {
            var panel = new UiCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };
            panel.ApplyTheme(palette);
            panel.Controls.Add(new Label
            {
                Text = title,
                AutoSize = true,
                Location = new Point(18, 14),
                Font = UiTheme.HeadingFont(11.5F),
                ForeColor = palette.TextPrimary
            });
            return panel;
        }

        private Label StateRow(Panel panel, string title, int y)
        {
            panel.Controls.Add(new Label
            {
                Text = title,
                Location = new Point(18, y),
                Width = 280,
                Height = 26,
                ForeColor = palette.TextPrimary
            });
            var state = new Label
            {
                Location = new Point(320, y),
                Width = 460,
                Height = 26,
                AutoEllipsis = true,
                ForeColor = palette.TextSecondary
            };
            panel.Controls.Add(state);
            return state;
        }

        private void Note(Panel panel, string text, int y, int height)
        {
            panel.Controls.Add(new Label
            {
                Text = text,
                Location = new Point(18, y),
                Width = 780,
                Height = height,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular)
            });
        }

        private UiButton ButtonAt(Panel panel, string text, int x, int y, int width, UiButtonRole role)
        {
            var button = new UiButton
            {
                Text = text,
                Location = new Point(x, y),
                Width = width,
                Height = 36,
                Role = role
            };
            button.ApplyTheme(palette);
            panel.Controls.Add(button);
            return button;
        }

        private void RefreshStates()
        {
            ManagedApplication app = application();
            bool supported = app != null && app.LaunchMode == "chromium";
            bool pending = cleanupPending != null && cleanupPending();
            bool sessionRunning = active();
            appLabel.Text = "当前应用：" + (dashboard.ScreenshotPrivacy ? "应用已隐藏" : app == null ? "未选择" : app.Name);
            string state = pending ? "代理清理未完成 · 请先重试停止" :
                sessionRunning ? "已请求 · 行为未验证" : "已配置 · 下次启动生效";
            rtcState.Text = !supported ? "不支持此启动模式" : PrivacyProtection.WebRtcRequested(app) ? state : "未启用";
            dnsState.Text = !supported ? "不支持此启动模式" : app.RestrictBrowserDns ? state : "未启用";
            quicState.Text = !supported ? "不支持此启动模式" : app.DisableQuic ? state : "未启用";
            Color enabledColor = pending ? palette.Warning : palette.Accent;
            rtcState.ForeColor = supported && PrivacyProtection.WebRtcRequested(app) ? enabledColor : palette.TextMuted;
            dnsState.ForeColor = supported && app.RestrictBrowserDns ? enabledColor : palette.TextMuted;
            quicState.ForeColor = supported && app.DisableQuic ? enabledColor : palette.TextMuted;
            edit.Enabled = !running && !sessionRunning && !pending && !dashboard.ScreenshotPrivacy;
            probe.Enabled = !running && PrivacyProtection.WebRtcRequested(app) && BrowserPrivacyProbe.Supports(app);
            clear.Enabled = !running && !sessionRunning && !pending;
            logs.Enabled = !running && !dashboard.ScreenshotPrivacy;
            screenshot.Enabled = !running;
        }

        private async Task RunProbe()
        {
            if (running) return;
            ManagedApplication app = application();
            running = true;
            RefreshStates();
            result.Text = "正在运行隔离本地测试；不读取已有浏览器配置…";
            result.ForeColor = palette.TextSecondary;
            try
            {
                BrowserProbeResult checkedResult = await cancellation.Run(delegate(CancellationToken token) { return BrowserPrivacyProbe.Run(app, token); });
                if (IsDisposed || cancellation.IsClosed) return;
                result.Text = checkedResult.Message;
                result.ForeColor = checkedResult.Passed ? palette.Success : palette.Warning;
                if (checkedResult.Passed) { rtcState.Text = "隔离本地测试通过 · 当前会话未验证"; rtcState.ForeColor = palette.Success; }
            }
            catch (OperationCanceledException) { if (!IsDisposed && !cancellation.IsClosed) result.Text = "测试取消或超时；效果未验证。"; }
            catch { if (!IsDisposed && !cancellation.IsClosed) result.Text = "本地测试无法完成；效果未验证。"; }
            finally
            {
                running = false;
                if (!IsDisposed && !cancellation.IsClosed)
                {
                    bool wasPassed = rtcState.Text.StartsWith("隔离本地测试通过", StringComparison.Ordinal);
                    RefreshStates();
                    if (wasPassed) { rtcState.Text = "隔离本地测试通过 · 当前会话未验证"; rtcState.ForeColor = palette.Success; }
                }
            }
        }
    }
}
