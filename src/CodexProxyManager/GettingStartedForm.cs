// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal static class InstallationCheck
    {
        internal static List<string> Missing(string root, string userRoot)
        {
            var missing = new List<string>();
            if (!Present(Path.Combine(root, "runtime", "mihomo.exe"))) missing.Add(@"runtime\mihomo.exe");
            foreach (string name in new[] { "GeoSite.dat", "geoip.metadb" })
                if (!Present(Path.Combine(root, "runtime", "data", name)) &&
                    !Present(Path.Combine(userRoot, "core-data", name))) missing.Add(@"runtime\data\" + name);
            return missing;
        }
        private static bool Present(string path)
        {
            try { return File.Exists(path) && new FileInfo(path).Length > 0; }
            catch { return false; }
        }
    }

    internal sealed class GettingStartedForm : Form
    {
        private readonly TextBox instructions;
        private readonly UiButton proceed;
        private readonly Label checkBanner;
        private readonly UiCardPanel checkCard;
        private readonly string root, userRoot;
        private readonly ThemePalette palette = UiTheme.Current;

        internal GettingStartedForm(string root, string userRoot, bool setup)
        {
            this.root = root;
            this.userRoot = userRoot;
            Text = "开始使用 · " + AppInfo.DisplayVersion;
            Size = new Size(860, 700);
            MinimumSize = new Size(720, 580);
            StartPosition = FormStartPosition.CenterParent;
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 20, 24, 18), ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            Controls.Add(layout);

            layout.Controls.Add(new Label
            {
                Text = "开始使用 " + AppInfo.DisplayVersion,
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(19F),
                ForeColor = palette.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            checkCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10), Margin = new Padding(0, 4, 0, 10), CornerRadius = 10 };
            checkCard.ApplyTheme(palette);
            checkBanner = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = palette.TextPrimary,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            checkCard.Controls.Add(checkBanner);
            layout.Controls.Add(checkCard, 0, 1);

            var contentCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), Margin = new Padding(0, 0, 0, 10) };
            contentCard.ApplyTheme(palette);
            instructions = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Vertical,
                BackColor = palette.Surface,
                ForeColor = palette.TextSecondary,
                BorderStyle = BorderStyle.None,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular),
                AccessibleName = "安装检查与使用步骤"
            };
            contentCard.Controls.Add(instructions);
            layout.Controls.Add(contentCard, 0, 2);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
            var recheck = MakeButton("重新检查", UiButtonRole.Secondary);
            recheck.Click += delegate { RefreshCheck(); };
            proceed = MakeButton("继续配置", UiButtonRole.Primary);
            proceed.Visible = setup;
            proceed.Click += delegate { RefreshCheck(); if (proceed.Enabled) { DialogResult = DialogResult.OK; Close(); } };
            var close = MakeButton("关闭", UiButtonRole.Secondary);
            close.Width = 104;
            close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            buttons.Controls.AddRange(new Control[] { recheck, proceed, close });
            layout.Controls.Add(buttons, 0, 3);
            CancelButton = close;

            RefreshCheck();
            Shown += delegate { instructions.Select(0, 0); recheck.Focus(); };
        }

        private UiButton MakeButton(string text, UiButtonRole role)
        {
            var button = new UiButton
            {
                Text = text,
                Width = 144,
                Height = 36,
                Role = role,
                Margin = new Padding(0, 0, 10, 0)
            };
            button.ApplyTheme(palette);
            return button;
        }

        private void RefreshCheck()
        {
            var missing = InstallationCheck.Missing(root, userRoot);
            proceed.Enabled = missing.Count == 0;
            checkCard.AccentStrip = missing.Count == 0 ? palette.Success : palette.Warning;
            checkCard.Invalidate();
            checkBanner.ForeColor = missing.Count == 0 ? palette.Success : palette.Warning;
            checkBanner.Text = missing.Count == 0
                ? "✓ 组件检查通过：核心与规则库均已就绪（仅检查存在且非空）"
                : "! 待补齐运行文件：缺少 " + String.Join("、", missing.ToArray());

            var text = new StringBuilder();
            text.AppendLine("安装检查（只读，不下载、不启动代理、不改设置）");
            text.AppendLine(missing.Count == 0 ? "[通过] 必需文件已找到；仍需配置有效节点。" : "[待补齐] 以下文件缺失或为空：");
            foreach (string item in missing) text.AppendLine("  • " + item);
            text.AppendLine("只检查文件存在且非空，不验证真伪、兼容性或外网连通性。");
            text.AppendLine();
            text.AppendLine("1. 准备运行文件");
            text.AppendLine("完整解压到可管理的目录，保留 EXE 旁的 YamlDotNet.dll。需要 .NET Framework 4.7.2 或更高版本。仅管理器包不含核心和规则库。");
            text.AppendLine("按随包 docs/QUICKSTART.md 的来源说明准备 Windows x64 核心和规则文件，放入上述位置，再点重新检查。");
            text.AppendLine();
            text.AppendLine("2. 选择你的代理来源");
            text.AppendLine("• 有订阅 URL 或分享链接：在档案管理器选择对应来源，无需同时运行其他客户端。");
            text.AppendLine("• 有本机 YAML/YML/TXT 文件：选择本地文件导入，保留内联节点、策略组及引用并生成专用分流，原文件不改、不自动同步。旧档案需重新导入以采用新功能。");
            text.AppendLine("• 已有代理软件：选择本地 HTTP/SOCKS5 端口，上游软件须保持运行。");
            text.AppendLine("• 想控制外部客户端节点：选择本机 Clash/Mihomo API，填写端口、控制密钥和策略组。");
            text.AppendLine();
            text.AppendLine("3. 选择应用并启动");
            text.AppendLine("打开管理器或保存设置只进入管理面板；仅主动点击“启动 / 恢复”才开启会话。应用未运行时启动它，匹配参数运行时只恢复代理。默认入口是 Codex，也可以添加兼容的 EXE。");
            text.AppendLine("Chromium/Electron 需从管理器启动；匹配端口和隐私参数时可直接恢复。环境变量模式仍需重启。应用内置代理模式可免重启，但需在客户端手动配置本地 SOCKS5 / HTTP；不是透明代理。");
            text.AppendLine();
            text.AppendLine("4. 验证与排障");
            text.AppendLine("查看连接状态和节点列表；异常时用连接诊断。节点探测成功不等于应用可登录。");
            text.AppendLine("管理器不修改 Windows 系统代理；其他客户端自己的系统代理/TUN 不由本项目控制。");
            text.AppendLine();
            text.AppendLine("配置、订阅和收藏保存在 %LOCALAPPDATA%\\CodexProxyManager，不应上传到 GitHub。");
            text.AppendLine("作者：Rinko。许可证：GNU GPL 第 3 版（GPL-3.0-only），详见程序目录 LICENSE。");
            text.AppendLine("本程序不提供任何担保；允许依 GPL 再分发和修改，对应源码及构建脚本随包提供。");
            text.AppendLine("独立干净 Windows、多屏 DPI 与公网防泄漏认证仍未全部完成，不保证全面兼容或零泄漏。");
            instructions.Text = text.ToString();
            instructions.Select(0, 0);
            instructions.ScrollToCaret();
        }
    }
}
