// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class DashboardForm : Form, IManagerShell
    {
        public event EventHandler StartRequested;
        public event EventHandler StopRequested;
        public event EventHandler TestRequested;
        public event EventHandler FastestRequested;
        public event EventHandler RefreshProvidersRequested;
        public event EventHandler ProfilesRequested;
        public event EventHandler ApplicationsRequested;
        public event EventHandler ProcessesRequested;
        public event EventHandler DiagnosticsRequested;
        public event EventHandler GroupsRequested;
        public event EventHandler PrivacyRequested;
        internal event EventHandler ScreenshotPrivacyChanged;
        public event EventHandler ExitRequested;
        public event Action<string> NodeSwitchRequested;
        public event Action<string> NodeProbeRequested;

        private readonly Label statusValue;
        private readonly Label nodeValue;
        private readonly Label downloadValue;
        private readonly Label uploadValue;
        private readonly Label downloadTotalValue;
        private readonly Label uploadTotalValue;
        private readonly Label connectionsValue;
        private readonly Label footerValue;
        private readonly Timer feedbackTimer = new Timer();
        private string feedbackMessage, busyMessage;
        private ToolTipIcon feedbackKind;
        private const string PrivateFeedback = "操作状态已更新；截图模式下隐藏详细信息。";
        private readonly ListView nodeList;
        private readonly TextBox nodeSearch;
        private readonly UiComboBox nodeSort;
        private readonly CheckBox favoritesOnly;
        private readonly UiButton favoriteButton;
        private readonly Label nodeCount;
        private readonly ContextMenuStrip nodeMenu;
        private readonly ToolStripMenuItem nodeMenuSwitch, nodeMenuFavorite, nodeMenuProbe;
        private string nodeMenuTarget;
        private readonly UiStatusDot entryDot = new UiStatusDot();
        private readonly Font metricFont = new Font("Consolas", 14F, FontStyle.Bold);
        private readonly Font totalsFont = new Font("Consolas", 10.5F, FontStyle.Bold);
        private List<NodeInfo> catalog = new List<NodeInfo>();
        private HashSet<string> favorites = new HashSet<string>(StringComparer.Ordinal);
        private NodePreferences nodePreferences;
        private string catalogCurrent;
        private readonly UiButton startButton;
        private readonly UiButton stopButton;
        private readonly UiButton switchButton;
        private readonly UiButton testButton;
        private readonly UiButton fastestButton;
        private readonly UiButton refreshButton;
        private readonly UiButton profilesButton;
        private readonly UiButton applicationsButton;
        private readonly UiButton diagnosticsButton;
        private readonly Label applicationValue;
        private readonly Label readinessValue;
        private readonly UiCardPanel readinessCard;
        private LaunchReadiness readiness = LaunchReadiness.Checking();
        private readonly CheckBox screenshotBox;
        private readonly UiButton guideButton;
        private bool screenshotPrivacy;
        private string applicationName = "Codex";
        public bool ScreenshotPrivacy { get { return screenshotPrivacy; } }
        private string localProxyEndpoint = "127.0.0.1:17890";
        private string activeProfileName = "默认档案";
        private bool busy;
        private bool active;
        private bool cleanupPending;
        private string currentStatusText = "已停止";
        private EntryIndicator displayedEntryIndicator;
        private readonly TableLayoutPanel mainLayout;
        private readonly Control overviewSummary, nodesPanel, statsPanel;
        private readonly UiRailPanel railPanel;
        private readonly BrandEmblem brandEmblem;
        private readonly Label brandTitle, versionBadge;
        private readonly Label pageTitle, profileSummary, nodePageHint;
        private readonly UiButton overviewNav, nodesNav, groupsButton;
        private readonly UiButton themeButton, historyButton, processesButton;
        private readonly UiCardPanel totalsCard;
        private readonly Panel searchShell;
        private readonly List<Label> primaryLabels = new List<Label>();
        private readonly List<Label> secondaryLabels = new List<Label>();
        private readonly List<Label> mutedLabels = new List<Label>();
        private readonly List<UiCardPanel> cards = new List<UiCardPanel>();
        private readonly PanelTheme theme = new PanelTheme();
        private readonly SessionHistory history = new SessionHistory();
        private ThemePreference themePreference;
        private float layoutScale = 1F;

        public Form Window { get { return this; } }

        public IEnumerable<string> FavoriteNodes() { return favorites.ToArray(); }

        internal DashboardForm()
        {
            ThemePalette palette = theme.Palette;
            UiTheme.IsLight = theme.Light;
            Text = AppInfo.Title;
            UiTheme.StyleWindow(this, delegate { return theme.Light; });
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(1020, 720);
            ClientSize = new Size(1120, 790);
            MaximizeBox = true;
            BackColor = palette.Canvas;
            ForeColor = palette.TextPrimary;
            Font = UiTheme.BodyFont(10F, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Font;
            DoubleBuffered = true;
            KeyPreview = true;
            feedbackTimer.Interval = 4200;
            feedbackTimer.Tick += delegate { ClearFeedback(); };
            Disposed += delegate { feedbackTimer.Dispose(); metricFont.Dispose(); totalsFont.Dispose(); };

            var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 206));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(shell);

            railPanel = new UiRailPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 20, 15, 14),
                ColumnCount = 1,
                RowCount = 13,
                Margin = new Padding(0)
            };
            railPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));  // 0: brand
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // 1: workspace section
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // 2: overview
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // 3: nodes
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));  // 4: config section
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // 5: privacy
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // 6: applications
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // 7: profiles
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));  // 8: diagnostics
            railPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // 9: spacer
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // 10: theme
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // 11: guide
            railPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // 12: exit
            shell.Controls.Add(railPanel, 0, 0);

            var brand = new Panel { Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 8) };
            brandEmblem = new BrandEmblem { Location = new Point(2, 10), Size = new Size(34, 34) };
            brandTitle = new Label
            {
                Text = "Codex Proxy",
                AutoSize = true,
                Location = new Point(44, 7),
                Font = UiTheme.SharedFont("Segoe UI", 12.5F, FontStyle.Bold),
                ForeColor = palette.TextPrimary
            };
            versionBadge = new Label
            {
                Text = AppInfo.DisplayVersion,
                AutoSize = true,
                Location = new Point(45, 31),
                Font = UiTheme.SharedFont("Segoe UI", 8.5F, FontStyle.Regular),
                ForeColor = palette.TextMuted
            };
            primaryLabels.Add(brandTitle);
            mutedLabels.Add(versionBadge);
            brand.Controls.Add(brandEmblem);
            brand.Controls.Add(brandTitle);
            brand.Controls.Add(versionBadge);
            railPanel.Controls.Add(brand, 0, 0);

            railPanel.Controls.Add(SectionCaption("工作区"), 0, 1);
            overviewNav = NavButton("连接概览");
            overviewNav.ActiveNav = true;
            nodesNav = NavButton("节点与策略");
            railPanel.Controls.Add(overviewNav, 0, 2);
            railPanel.Controls.Add(nodesNav, 0, 3);

            var configSection = SectionCaption("管理与诊断");
            configSection.Padding = new Padding(8, 10, 0, 0);
            railPanel.Controls.Add(configSection, 0, 4);
            var privacy = NavButton("隐私保护");
            applicationsButton = NavButton("管理应用");
            profilesButton = NavButton("代理档案");
            diagnosticsButton = NavButton("连接诊断");
            railPanel.Controls.Add(privacy, 0, 5);
            railPanel.Controls.Add(applicationsButton, 0, 6);
            railPanel.Controls.Add(profilesButton, 0, 7);
            railPanel.Controls.Add(diagnosticsButton, 0, 8);

            themeButton = NavButton("切换浅色主题");
            guideButton = NavButton("帮助与版本");
            var exit = NavButton("退出管理器");
            railPanel.Controls.Add(themeButton, 0, 10);
            railPanel.Controls.Add(guideButton, 0, 11);
            railPanel.Controls.Add(exit, 0, 12);

            overviewNav.Click += delegate { ShowNodesPage(false); };
            nodesNav.Click += delegate { ShowNodesPage(true); };
            privacy.Click += delegate { if (PrivacyRequested != null) PrivacyRequested(this, EventArgs.Empty); };
            applicationsButton.Click += delegate { if (ApplicationsRequested != null) ApplicationsRequested(this, EventArgs.Empty); };
            profilesButton.Click += delegate { if (ProfilesRequested != null) ProfilesRequested(this, EventArgs.Empty); };
            diagnosticsButton.Click += delegate { if (DiagnosticsRequested != null) DiagnosticsRequested(this, EventArgs.Empty); };
            themeButton.Click += delegate { SetLightTheme(!theme.Light); };
            guideButton.Click += delegate
            {
                using (var help = new GettingStartedForm(AppDomain.CurrentDomain.BaseDirectory,
                    StartupConfiguration.GetUserDataRoot(), false)) help.ShowDialog(this);
            };
            exit.Click += delegate { if (ExitRequested != null) ExitRequested(this, EventArgs.Empty); };

            var main = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(26, 20, 26, 12),
                Margin = new Padding(0)
            };
            mainLayout = main;
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));   // 0: header
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));   // 1: readiness banner (must stay 78 * layoutScale)
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));  // 2: stats bento grid
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // 3: body (overview / nodes)
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));   // 4: totals bar
            main.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));   // 5: footer
            shell.Controls.Add(main, 1, 0);

            // Header bar
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
            var title = new Panel { Dock = DockStyle.Fill };
            pageTitle = new Label
            {
                Text = "连接概览",
                AutoSize = true,
                Font = UiTheme.HeadingFont(22F),
                Location = new Point(0, 2),
                ForeColor = palette.TextPrimary
            };
            primaryLabels.Add(pageTitle);
            applicationValue = new Label
            {
                Text = "当前应用：Codex",
                AutoEllipsis = true,
                Location = new Point(2, 47),
                Size = new Size(300, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = UiTheme.BodyFont(10.5F, FontStyle.Regular),
                ForeColor = palette.TextPrimary
            };
            primaryLabels.Add(applicationValue);
            title.Resize += delegate { applicationValue.Width = Math.Max(0, title.ClientSize.Width - 4); };
            title.Controls.Add(pageTitle);
            title.Controls.Add(applicationValue);
            header.Controls.Add(title, 0, 0);

            startButton = MakeButton("启动 / 恢复", UiButtonRole.Primary);
            stopButton = MakeButton("停止代理", UiButtonRole.Secondary);
            startButton.Dock = stopButton.Dock = DockStyle.Top;
            startButton.Height = stopButton.Height = 40;
            startButton.Margin = new Padding(8, 14, 0, 0);
            stopButton.Margin = new Padding(8, 14, 0, 0);
            header.Controls.Add(startButton, 1, 0);
            header.Controls.Add(stopButton, 2, 0);
            startButton.Click += delegate { if (StartRequested != null) StartRequested(this, EventArgs.Empty); };
            stopButton.Click += delegate { if (StopRequested != null) StopRequested(this, EventArgs.Empty); };
            main.Controls.Add(header, 0, 0);

            // Readiness status banner card
            readinessCard = MakeCard(new Padding(16, 10, 16, 10), new Padding(0, 2, 0, 12));
            readinessCard.CornerRadius = 10;
            readinessCard.AccentStrip = palette.Accent;
            readinessValue = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft,
                AccessibleName = "应用启动条件与连接验证说明"
            };
            secondaryLabels.Add(readinessValue);
            readinessCard.Controls.Add(readinessValue);
            main.Controls.Add(readinessCard, 0, 1);

            // Bento Stats Grid (5 separate rounded cards with clean gaps)
            var stats = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 14)
            };
            statsPanel = stats;
            foreach (float width in new[] { 19F, 27F, 19F, 19F, 16F })
                stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, width));
            statusValue = AddStatCard(stats, 0, "本地代理入口", "已停止", true);
            nodeValue = AddStatCard(stats, 1, "当前节点", "—", false);
            downloadValue = AddStatCard(stats, 2, "下载速度", "0 B/s", false);
            uploadValue = AddStatCard(stats, 3, "上传速度", "0 B/s", false);
            connectionsValue = AddStatCard(stats, 4, "活动连接", "0", false);
            main.Controls.Add(stats, 0, 2);

            // Body switcher container
            var pageBody = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };
            main.Controls.Add(pageBody, 0, 3);

            // Page 1: Overview Bento Grid
            var overviewGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0)
            };
            overviewGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 148));
            overviewGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            overviewSummary = overviewGrid;

            var profileCard = MakeCard(new Padding(18, 12, 18, 12), new Padding(0, 0, 0, 10));
            var profileCardLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0) };
            profileCardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            profileCardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            profileCardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            profileSummary = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                Font = UiTheme.HeadingFont(11.5F),
                ForeColor = palette.TextPrimary
            };
            primaryLabels.Add(profileSummary);
            var profileDesc = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                Text = "当前应用使用此档案。节点筛选、测速、收藏和策略组在“节点与策略”中管理。",
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular),
                ForeColor = palette.TextSecondary
            };
            secondaryLabels.Add(profileDesc);
            var quickActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 3, 0, 0), Margin = new Padding(0) };
            var browseNodes = MakeButton("查看节点与策略 →", UiButtonRole.Primary);
            browseNodes.Width = 176; browseNodes.Height = 36; browseNodes.Margin = new Padding(0, 0, 10, 0);
            browseNodes.Click += delegate { ShowNodesPage(true); };
            historyButton = MakeButton("会话记录", UiButtonRole.Secondary);
            historyButton.Width = 116; historyButton.Height = 36; historyButton.Margin = new Padding(0, 0, 10, 0);
            historyButton.Click += delegate { ShowHistory(); };
            processesButton = MakeButton("检测 / 结束应用进程", UiButtonRole.Secondary);
            processesButton.Width = 178; processesButton.Height = 36; processesButton.Margin = new Padding(0);
            processesButton.Click += delegate { if (ProcessesRequested != null) ProcessesRequested(this, EventArgs.Empty); };
            quickActions.Controls.Add(browseNodes);
            quickActions.Controls.Add(historyButton);
            quickActions.Controls.Add(processesButton);
            profileCardLayout.Controls.Add(profileSummary, 0, 0);
            profileCardLayout.Controls.Add(profileDesc, 0, 1);
            profileCardLayout.Controls.Add(quickActions, 0, 2);
            profileCard.Controls.Add(profileCardLayout);
            overviewGrid.Controls.Add(profileCard, 0, 0);

            var bottomBento = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            bottomBento.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
            bottomBento.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));

            var guidanceCard = MakeCard(new Padding(20, 14, 20, 14), new Padding(0, 0, 6, 0));
            var guidanceLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            guidanceLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            guidanceLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var guidanceTitle = new Label
            {
                Text = "运行边界与提示",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(10.5F),
                ForeColor = palette.TextPrimary
            };
            primaryLabels.Add(guidanceTitle);
            var guidanceBody = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular),
                ForeColor = palette.TextSecondary,
                Text = "• 打开管理器不会自动启动应用，正常启停不修改 Windows 系统代理。\r\n" +
                       "• 更换应用或代理档案前，请先点击顶部“停止代理”。\r\n" +
                       "• 停止代理不会关闭应用，也不保证自动直连；后台残留进程可用上方入口核查。"
            };
            secondaryLabels.Add(guidanceBody);
            guidanceLayout.Controls.Add(guidanceTitle, 0, 0);
            guidanceLayout.Controls.Add(guidanceBody, 0, 1);
            guidanceCard.Controls.Add(guidanceLayout);
            bottomBento.Controls.Add(guidanceCard, 0, 0);

            var shortcutsCard = MakeCard(new Padding(20, 14, 20, 14), new Padding(6, 0, 0, 0));
            var shortcutsLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            shortcutsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shortcutsLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            shortcutsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var shortcutsTitle = new Label
            {
                Text = "键盘快捷键",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(10.5F),
                ForeColor = palette.TextPrimary
            };
            primaryLabels.Add(shortcutsTitle);
            var shortcutGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 4, Margin = new Padding(0, 2, 0, 0) };
            shortcutGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
            shortcutGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
            shortcutGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56));
            shortcutGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            for (int i = 0; i < 3; i++) shortcutGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            shortcutGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            AddShortcutRow(shortcutGrid, 0, "Ctrl+1", "连接概览", "Ctrl+T", "切换主题");
            AddShortcutRow(shortcutGrid, 1, "Ctrl+2", "节点与策略", "Ctrl+H", "会话记录");
            AddShortcutRow(shortcutGrid, 2, "Ctrl+F", "搜索节点", "F1", "帮助与版本");
            shortcutsLayout.Controls.Add(shortcutsTitle, 0, 0);
            shortcutsLayout.Controls.Add(shortcutGrid, 0, 1);
            shortcutsCard.Controls.Add(shortcutsLayout);
            bottomBento.Controls.Add(shortcutsCard, 1, 0);

            overviewGrid.Controls.Add(bottomBento, 0, 1);
            pageBody.Controls.Add(overviewGrid);

            // Page 2: Nodes & Strategy Card
            var nodesCard = MakeCard(new Padding(18, 14, 18, 10), new Padding(0));
            nodesPanel = nodesCard;
            var nodes = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Margin = new Padding(0)
            };
            nodes.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            nodes.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            nodes.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            nodes.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            nodes.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            nodesCard.Controls.Add(nodes);

            var nodeHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            nodeHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            nodeHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 148));
            nodePageHint = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular)
            };
            secondaryLabels.Add(nodePageHint);
            groupsButton = MakeButton("策略组与引用", UiButtonRole.Secondary);
            groupsButton.Dock = DockStyle.Top;
            groupsButton.Height = 34;
            groupsButton.Click += delegate { if (GroupsRequested != null) GroupsRequested(this, EventArgs.Empty); };
            nodeHeader.Controls.Add(nodePageHint, 0, 0);
            nodeHeader.Controls.Add(groupsButton, 1, 0);
            nodes.Controls.Add(nodeHeader, 0, 0);

            var filters = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0) };
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 152));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 102));
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));

            searchShell = new Panel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(8, 5, 8, 4), Margin = new Padding(0, 3, 10, 3) };
            searchShell.Paint += PaintSearchShell;
            nodeSearch = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                AccessibleName = "搜索名称或协议",
                BackColor = palette.SurfaceInput,
                ForeColor = palette.TextPrimary,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular)
            };
            nodeSearch.HandleCreated += delegate { SendMessage(nodeSearch.Handle, 0x1501, new IntPtr(1), "搜索节点名称或协议…"); };
            nodeSearch.GotFocus += delegate { searchShell.Invalidate(); };
            nodeSearch.LostFocus += delegate { searchShell.Invalidate(); };
            searchShell.Controls.Add(nodeSearch);

            nodeSort = new UiComboBox
            {
                Dock = DockStyle.Top,
                AccessibleName = "节点排序",
                Margin = new Padding(0, 3, 10, 3)
            };
            nodeSort.Items.AddRange(new object[] { "原始顺序", "名称 A–Z", "延迟从低到高", "名称 Z–A", "延迟从高到低" });
            nodeSort.SelectedIndex = 0;

            favoritesOnly = new CheckBox
            {
                Text = "仅看收藏",
                Dock = DockStyle.Fill,
                Margin = new Padding(2, 0, 0, 0),
                ForeColor = palette.TextPrimary
            };
            var clear = MakeButton("清除筛选", UiButtonRole.Ghost);
            clear.Dock = DockStyle.Top;
            clear.Height = 32;
            clear.Margin = new Padding(0, 3, 0, 0);
            filters.Controls.Add(searchShell, 0, 0);
            filters.Controls.Add(nodeSort, 1, 0);
            filters.Controls.Add(favoritesOnly, 2, 0);
            filters.Controls.Add(clear, 3, 0);
            nodes.Controls.Add(filters, 0, 1);

            var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
            var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 3, 0, 0) };
            testButton = MakeButton("测试延迟", UiButtonRole.Secondary);
            fastestButton = MakeButton("选择最快", UiButtonRole.Secondary);
            refreshButton = MakeButton("刷新订阅", UiButtonRole.Secondary);
            favoriteButton = MakeButton("收藏选中", UiButtonRole.Secondary);
            foreach (UiButton button in new[] { testButton, fastestButton, refreshButton, favoriteButton })
            {
                button.Width = 96;
                button.Height = 34;
                button.Margin = new Padding(0, 0, 8, 0);
                tools.Controls.Add(button);
            }
            switchButton = MakeButton("切换节点", UiButtonRole.Primary);
            switchButton.Dock = DockStyle.Top;
            switchButton.Height = 34;
            switchButton.Margin = new Padding(0, 3, 0, 0);
            toolbar.Controls.Add(tools, 0, 0);
            toolbar.Controls.Add(switchButton, 1, 0);
            nodes.Controls.Add(toolbar, 0, 2);

            nodeList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                BorderStyle = BorderStyle.None,
                BackColor = palette.Surface,
                ForeColor = palette.TextPrimary,
                HeaderStyle = ColumnHeaderStyle.Clickable,
                MultiSelect = false,
                ShowItemToolTips = true,
                AccessibleName = "节点列表",
                OwnerDraw = true
            };
            nodeList.Columns.Add("节点", 260);
            nodeList.Columns.Add("协议", 116);
            nodeList.Columns.Add("延迟", 114);
            nodeList.Columns.Add("状态", 104);
            nodeList.Columns.Add("收藏", 58);
            var rowSize = new ImageList { ImageSize = new Size(1, 38) };
            var spacer = new Bitmap(1, 38);
            rowSize.Images.Add(spacer);
            nodeList.SmallImageList = rowSize;
            Disposed += delegate { rowSize.Dispose(); spacer.Dispose(); };
            nodeList.DrawColumnHeader += DrawNodeHeader;
            nodeList.DrawItem += delegate { };
            nodeList.DrawSubItem += DrawNodeSubItem;
            nodeList.ColumnClick += delegate(object sender, ColumnClickEventArgs e) { CycleNodeSort(e.Column); };
            nodeList.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) RequestNodeSwitch(nodeList.GetItemAt(e.X, e.Y));
            };
            nodeList.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                ListViewItem hit = nodeList.GetItemAt(e.X, e.Y);
                foreach (ListViewItem item in nodeList.SelectedItems.Cast<ListViewItem>().ToArray()) item.Selected = item == hit;
                if (hit != null) { hit.Selected = true; hit.Focused = true; }
            };
            nodeMenu = new ContextMenuStrip { ShowImageMargin = false, Renderer = new UiMenuRenderer(palette) };
            nodeMenuSwitch = new ToolStripMenuItem("切换到此节点");
            nodeMenuFavorite = new ToolStripMenuItem("收藏");
            nodeMenuProbe = new ToolStripMenuItem("测试节点延迟");
            nodeMenu.Items.AddRange(new ToolStripItem[] { nodeMenuSwitch, nodeMenuFavorite, nodeMenuProbe });
            nodeMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                nodeMenuTarget = NodeIdentity(SelectedNode());
                e.Cancel = nodeMenuTarget == null;
                nodeMenuSwitch.Enabled = nodeMenuProbe.Enabled = !busy && active && !cleanupPending && !e.Cancel;
                nodeMenuFavorite.Enabled = !busy && !cleanupPending && !e.Cancel;
                nodeMenuFavorite.Text = nodeMenuTarget != null && favorites.Contains(nodeMenuTarget) ? "取消收藏" : "收藏";
            };
            nodeMenuSwitch.Click += delegate { RequestNodeSwitch(MenuTarget()); };
            nodeMenuFavorite.Click += delegate { ToggleFavorite(MenuTarget()); };
            nodeMenuProbe.Click += delegate
            {
                string name = NodeIdentity(MenuTarget());
                if (name != null && active && !busy && !cleanupPending && NodeProbeRequested != null) NodeProbeRequested(name);
            };
            nodeList.ContextMenuStrip = nodeMenu;
            Disposed += delegate { nodeMenu.Dispose(); };
            nodeList.Resize += delegate
            {
                if (nodeList.ClientSize.Width > 0)
                    nodeList.Columns[0].Width = Math.Max((int)(180 * layoutScale), nodeList.ClientSize.Width -
                        nodeList.Columns.Cast<ColumnHeader>().Skip(1).Sum(c => c.Width));
            };
            nodes.Controls.Add(nodeList, 0, 3);

            nodeCount = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft
            };
            mutedLabels.Add(nodeCount);
            nodes.Controls.Add(nodeCount, 0, 4);
            pageBody.Controls.Add(nodesCard);

            nodeList.SelectedIndexChanged += delegate { UpdateButtons(); };
            nodeSearch.TextChanged += delegate { RenderNodes(); };
            nodeSort.SelectedIndexChanged += delegate { UpdateNodeSortHeaders(); RenderNodes(); };
            favoritesOnly.CheckedChanged += delegate { RenderNodes(); };
            clear.Click += delegate { nodeSearch.Clear(); favoritesOnly.Checked = false; nodeSort.SelectedIndex = 0; RenderNodes(); };
            favoriteButton.Click += delegate { ToggleFavorite(); };
            testButton.Click += delegate { if (TestRequested != null) TestRequested(this, EventArgs.Empty); };
            fastestButton.Click += delegate { if (FastestRequested != null) FastestRequested(this, EventArgs.Empty); };
            refreshButton.Click += delegate { if (RefreshProvidersRequested != null) RefreshProvidersRequested(this, EventArgs.Empty); };
            switchButton.Click += delegate { RequestNodeSwitch(SelectedNode()); };

            // Cumulative traffic bar
            totalsCard = MakeCard(new Padding(16, 4, 16, 4), new Padding(0, 10, 0, 4));
            totalsCard.CornerRadius = 10;
            var totals = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            downloadTotalValue = AddInlineStat(totals, 0, "累计下载", "0 B");
            uploadTotalValue = AddInlineStat(totals, 1, "累计上传", "0 B");
            totalsCard.Controls.Add(totals);
            main.Controls.Add(totalsCard, 0, 4);

            // Footer bar
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 146));
            footerValue = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Padding = new Padding(8, 0, 6, 0),
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular)
            };
            mutedLabels.Add(footerValue);
            screenshotBox = new CheckBox
            {
                Text = "截图隐私模式",
                Dock = DockStyle.Fill,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular)
            };
            screenshotBox.CheckedChanged += delegate { SetScreenshotPrivacy(screenshotBox.Checked); };
            footer.Controls.Add(footerValue, 0, 0);
            footer.Controls.Add(screenshotBox, 1, 0);
            main.Controls.Add(footer, 0, 5);

            ApplyCurrentTheme();
            UpdateStatus(false, "已停止", "—", 0, 0, 0, 0, 0);
            ShowNodesPage(false);
        }

        private Label SectionCaption(string text)
        {
            var label = new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                Font = UiTheme.BodyFont(8.5F, FontStyle.Bold),
                ForeColor = theme.Palette.TextMuted,
                Padding = new Padding(8, 2, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft
            };
            mutedLabels.Add(label);
            return label;
        }

        private void AddShortcutRow(TableLayoutPanel grid, int row, string k1, string d1, string k2, string d2)
        {
            var key1 = new Label { Text = k1, Dock = DockStyle.Fill, Font = UiTheme.MonoFont(8.8F), ForeColor = theme.Palette.TextPrimary, TextAlign = ContentAlignment.MiddleLeft };
            var desc1 = new Label { Text = d1, Dock = DockStyle.Fill, Font = UiTheme.BodyFont(9F, FontStyle.Regular), ForeColor = theme.Palette.TextSecondary, TextAlign = ContentAlignment.MiddleLeft };
            var key2 = new Label { Text = k2, Dock = DockStyle.Fill, Font = UiTheme.MonoFont(8.8F), ForeColor = theme.Palette.TextPrimary, TextAlign = ContentAlignment.MiddleLeft };
            var desc2 = new Label { Text = d2, Dock = DockStyle.Fill, Font = UiTheme.BodyFont(9F, FontStyle.Regular), ForeColor = theme.Palette.TextSecondary, TextAlign = ContentAlignment.MiddleLeft };
            primaryLabels.Add(key1); primaryLabels.Add(key2);
            secondaryLabels.Add(desc1); secondaryLabels.Add(desc2);
            grid.Controls.Add(key1, 0, row); grid.Controls.Add(desc1, 1, row);
            grid.Controls.Add(key2, 2, row); grid.Controls.Add(desc2, 3, row);
        }

        private UiCardPanel MakeCard(Padding padding, Padding margin)
        {
            var card = new UiCardPanel { Dock = DockStyle.Fill, Padding = padding, Margin = margin };
            cards.Add(card);
            return card;
        }

        private void PaintSearchShell(object sender, PaintEventArgs e)
        {
            ThemePalette palette = theme.Palette;
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(searchShell, palette)))
                e.Graphics.FillRectangle(clear, searchShell.ClientRectangle);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Math.Max(1, searchShell.Width - 1), Math.Max(1, searchShell.Height - 1));
            using (GraphicsPath path = UiGraphics.RoundedRect(rect, 7))
            {
                using (var bg = new SolidBrush(palette.SurfaceInput)) e.Graphics.FillPath(bg, path);
                using (var pen = new Pen(nodeSearch.Focused ? palette.Accent : palette.Border, 1F)) e.Graphics.DrawPath(pen, path);
            }
        }

        private void DrawNodeHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            ThemePalette palette = theme.Palette;
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(nodeList, palette))) e.Graphics.FillRectangle(clear, e.Bounds);
            using (var brush = new SolidBrush(palette.SurfaceElevated)) e.Graphics.FillRectangle(brush, e.Bounds);
            using (var pen = new Pen(palette.Border, 1F)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var bounds = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Font, bounds, palette.TextSecondary,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void DrawNodeSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            ThemePalette palette = theme.Palette;
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(nodeList, palette))) e.Graphics.FillRectangle(clear, e.Bounds);
            bool selected = e.Item.Selected;
            Color bg = selected ? palette.ListRowSelected : (e.ItemIndex % 2 == 1 ? palette.ListRowAlt : palette.Surface);
            using (var brush = new SolidBrush(bg)) e.Graphics.FillRectangle(brush, e.Bounds);
            using (var sep = new Pen(palette.BorderSubtle, 1F))
                e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

            string text = e.SubItem.Text;
            var bounds = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 16), e.Bounds.Height);

            if (e.ColumnIndex == 3 && (text == "使用中" || text == "上次选择"))
            {
                bool isLive = text == "使用中";
                Color pillBg = isLive ? palette.SuccessSoft : palette.AccentSoft;
                Color pillFg = isLive ? palette.Success : palette.Accent;
                int pillW = Math.Min(Math.Max(66, e.Bounds.Width - 18), 86);
                Rectangle pill = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + (e.Bounds.Height - 22) / 2, pillW, 22);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = UiGraphics.RoundedRect(pill, 11))
                using (var fill = new SolidBrush(pillBg))
                    e.Graphics.FillPath(fill, path);
                if (isLive)
                {
                    using (var dot = new SolidBrush(pillFg))
                        e.Graphics.FillEllipse(dot, pill.X + 8, pill.Y + 8, 6, 6);
                }
                Rectangle textRect = new Rectangle(pill.X + (isLive ? 17 : 6), pill.Y, pill.Width - (isLive ? 20 : 12), pill.Height);
                TextRenderer.DrawText(e.Graphics, text, Font, textRect, pillFg,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
                return;
            }

            Color fg = palette.TextPrimary;
            if (e.ColumnIndex == 0 && e.Item.SubItems[3].Text == "使用中") fg = palette.Success;
            else if (e.ColumnIndex == 1) fg = palette.TextSecondary;
            else if (e.ColumnIndex == 2)
            {
                int ms;
                if (text.EndsWith(" ms", StringComparison.Ordinal) &&
                    int.TryParse(text.Substring(0, text.Length - 3).Trim(), out ms))
                    fg = ms < 160 ? palette.Success : (ms < 400 ? palette.Warning : palette.Danger);
                else fg = palette.TextMuted;
            }
            else if (e.ColumnIndex == 3) fg = palette.TextMuted;
            else if (e.ColumnIndex == 4) fg = palette.Warning;

            TextRenderer.DrawText(e.Graphics, text, Font, bounds, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        internal void ShowNodesPage(bool show)
        {
            mainLayout.SuspendLayout();
            nodesPanel.Visible = show;
            overviewSummary.Visible = !show;
            readinessCard.Visible = statsPanel.Visible = !show;
            mainLayout.RowStyles[1].Height = show ? 0 : 78 * layoutScale;
            mainLayout.RowStyles[2].Height = show ? 0 : 118 * layoutScale;
            pageTitle.Text = show ? "节点与策略" : "连接概览";
            overviewNav.ActiveNav = !show;
            nodesNav.ActiveNav = show;
            overviewNav.Invalidate();
            nodesNav.Invalidate();
            mainLayout.ResumeLayout(true);
            if (show) nodeSearch.Focus();
            else startButton.Focus();
        }

        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            layoutScale *= factor.Height;
            base.ScaleControl(factor, specified);
        }

        public void SetThemePreferenceRoot(string userRoot)
        {
            try { themePreference = new ThemePreference(userRoot); SetLightTheme(themePreference.Read(), false); }
            catch { history.Add(SessionEvent.ThemeNotSaved); }
        }

        internal void SetLightTheme(bool light) { SetLightTheme(light, true); }

        private void SetLightTheme(bool light, bool save)
        {
            if (theme.Light != light)
            {
                theme.Light = light;
                UiTheme.IsLight = light;
                themeButton.Text = light ? "切换深色主题" : "切换浅色主题";
                UiTheme.SetTitleBarTheme(this, light);
                ApplyCurrentTheme();
                RenderNodes();
                Invalidate(true);
            }
            if (save && themePreference != null)
            {
                try { themePreference.Save(light); }
                catch { history.Add(SessionEvent.ThemeNotSaved); footerValue.Text = "主题仅本次生效，保存失败；详见会话记录。"; }
            }
        }

        private void ApplyCurrentTheme()
        {
            ThemePalette palette = theme.Palette;
            UiTheme.IsLight = theme.Light;
            BackColor = palette.Canvas;
            ForeColor = palette.TextPrimary;
            railPanel.ApplyTheme(palette);
            brandEmblem.ApplyTheme(palette);
            foreach (UiCardPanel card in cards) card.ApplyTheme(palette);
            UiTheme.ApplyTree(this, palette);
            foreach (Label label in primaryLabels) label.ForeColor = palette.TextPrimary;
            foreach (Label label in secondaryLabels) label.ForeColor = palette.TextSecondary;
            foreach (Label label in mutedLabels) label.ForeColor = palette.TextMuted;
            nodeList.BackColor = palette.Surface;
            nodeList.ForeColor = palette.TextPrimary;
            nodeMenu.Renderer = new UiMenuRenderer(palette);
            searchShell.BackColor = palette.Surface;
            searchShell.Invalidate();
            screenshotBox.ForeColor = palette.TextSecondary;
            ApplyStatusAccent();
            ApplyReadinessAccent();
            UpdateFooter();
        }

        private void ApplyStatusAccent()
        {
            ThemePalette palette = theme.Palette;
            statusValue.ForeColor = BrandIcons.ColorFor(cleanupPending ? EntryIndicator.Attention : !active ? EntryIndicator.Stopped :
                currentStatusText == "入口可用" ? EntryIndicator.Available : EntryIndicator.Attention, palette);
            entryDot.Set(palette, displayedEntryIndicator);
        }

        private void ApplyReadinessAccent()
        {
            ThemePalette palette = theme.Palette;
            if (cleanupPending) readinessCard.AccentStrip = palette.Warning;
            else if (active) readinessCard.AccentStrip = palette.Success;
            else if (readiness.Kind == LaunchReadinessKind.Launch || readiness.Kind == LaunchReadinessKind.Resume)
                readinessCard.AccentStrip = palette.Success;
            else if (readiness.Kind == LaunchReadinessKind.Checking)
                readinessCard.AccentStrip = palette.Accent;
            else
                readinessCard.AccentStrip = palette.Warning;
            readinessCard.Invalidate();
        }

        public void RecordEvent(SessionEvent kind) { history.Add(kind); }

        private void ShowHistory()
        {
            if (screenshotPrivacy) return;
            using (var form = new SessionHistoryForm(history, theme.Light)) form.ShowDialog(this);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HandleNodeKey(keyData, nodeSearch != null && nodeSearch.Focused, nodeList != null && nodeList.Focused)) return true;
            if (HandleShortcut(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        internal bool HandleNodeKey(Keys keys, bool searchFocused, bool listFocused)
        {
            if (keys == Keys.Escape && searchFocused && nodeSearch.TextLength > 0)
            { nodeSearch.Clear(); return true; }
            if (keys == Keys.Enter && listFocused)
            { RequestNodeSwitch(SelectedNode()); return true; }
            return false;
        }

        private void CycleNodeSort(int column)
        {
            if (column == 0) nodeSort.SelectedIndex = nodeSort.SelectedIndex == 1 ? 3 : 1;
            if (column == 2) nodeSort.SelectedIndex = nodeSort.SelectedIndex == 2 ? 4 : 2;
        }

        private void UpdateNodeSortHeaders()
        {
            int sort = nodeSort.SelectedIndex;
            nodeList.Columns[0].Text = "节点" + (sort == 1 ? " ↑" : sort == 3 ? " ↓" : "");
            nodeList.Columns[2].Text = "延迟" + (sort == 2 ? " ↑" : sort == 4 ? " ↓" : "");
            nodeList.Invalidate();
        }

        internal bool HandleShortcut(Keys keys)
        {
            if (keys == (Keys.Control | Keys.D1)) { ShowNodesPage(false); return true; }
            if (keys == (Keys.Control | Keys.D2)) { ShowNodesPage(true); return true; }
            if (keys == (Keys.Control | Keys.F)) { if (!screenshotPrivacy) { ShowNodesPage(true); nodeSearch.Focus(); } return true; }
            if (keys == (Keys.Control | Keys.T)) { SetLightTheme(!theme.Light); return true; }
            if (keys == (Keys.Control | Keys.H)) { ShowHistory(); return true; }
            if (keys == Keys.F1) { guideButton.PerformClick(); return true; }
            return false;
        }

        private UiButton NavButton(string text)
        {
            var button = new UiButton
            {
                Text = text,
                Role = UiButtonRole.Nav,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                Margin = new Padding(0, 2, 0, 2),
                CornerRadius = 8,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular)
            };
            return button;
        }

        private Label AddStatCard(TableLayoutPanel table, int column, string caption, string value, bool isStatus)
        {
            ThemePalette palette = theme.Palette;
            int leftMargin = column == 0 ? 0 : 5;
            int rightMargin = column == 4 ? 0 : 5;
            UiCardPanel card = MakeCard(new Padding(14, 12, 14, 12), new Padding(leftMargin, 0, rightMargin, 0));
            Label captionLabel = new Label
            {
                Text = caption,
                AutoSize = true,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular),
                Location = new Point(14, 14)
            };
            mutedLabels.Add(captionLabel);
            Label valueLabel = new Label
            {
                Text = value,
                AutoEllipsis = true,
                ForeColor = palette.TextPrimary,
                Font = isStatus ? UiTheme.HeadingFont(13F) : column >= 2 ? metricFont : UiTheme.SharedFont("Segoe UI Semibold", 15F, FontStyle.Bold),
                Location = new Point(isStatus ? 30 : 14, 43),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Size = new Size(100, 36)
            };
            if (!isStatus) primaryLabels.Add(valueLabel);
            card.Controls.Add(captionLabel);
            card.Controls.Add(valueLabel);
            if (isStatus)
            {
                entryDot.Location = new Point(14, 51);
                card.Controls.Add(entryDot);
            }
            card.Resize += delegate { valueLabel.Width = Math.Max(0, card.ClientSize.Width - valueLabel.Left - 8); };
            table.Controls.Add(card, column, 0);
            return valueLabel;
        }

        private Label AddInlineStat(TableLayoutPanel table, int column, string caption, string value)
        {
            ThemePalette palette = theme.Palette;
            Panel panel = new Panel { Dock = DockStyle.Fill };
            Label captionLabel = new Label
            {
                Text = caption,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular),
                Location = new Point(0, 7),
                AutoSize = true
            };
            mutedLabels.Add(captionLabel);
            Label valueLabel = new Label
            {
                Text = value,
                ForeColor = palette.TextPrimary,
                Font = totalsFont,
                Location = new Point(74, 5),
                AutoSize = true
            };
            primaryLabels.Add(valueLabel);
            panel.Controls.Add(captionLabel);
            panel.Controls.Add(valueLabel);
            table.Controls.Add(panel, column, 0);
            return valueLabel;
        }

        private static UiButton MakeButton(string text, UiButtonRole role)
        {
            var button = new UiButton
            {
                Text = text,
                Role = role,
                Width = 118,
                Height = 34,
                Margin = new Padding(0, 0, 4, 4),
                CornerRadius = 8
            };
            return button;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, string lParam);

        public void UpdateStatus(bool isActive, string status, string node, double downBytes, double upBytes,
            long downTotal, long upTotal, int connections, bool isCleanupPending = false)
        {
            UpdateStatusWithIndicator(isActive, status, node, downBytes, upBytes, downTotal, upTotal, connections, isCleanupPending, null);
        }

        public void UpdateStatusWithIndicator(bool isActive, string status, string node, double downBytes, double upBytes,
            long downTotal, long upTotal, int connections, bool isCleanupPending, EntryIndicator? entryIndicator)
        {
            bool activeChanged = active != isActive;
            active = isActive;
            cleanupPending = isCleanupPending;
            displayedEntryIndicator = cleanupPending ? EntryIndicator.Attention : entryIndicator ??
                (!active ? EntryIndicator.Stopped : status == "入口可用" ? EntryIndicator.Available : EntryIndicator.Attention);
            currentStatusText = status;
            statusValue.Text = status;
            ApplyStatusAccent();
            ApplyReadinessAccent();
            nodeValue.Text = DisplayNode(node);
            downloadValue.Text = FormatRate(downBytes);
            uploadValue.Text = FormatRate(upBytes);
            downloadTotalValue.Text = FormatBytes(downTotal);
            uploadTotalValue.Text = FormatBytes(upTotal);
            connectionsValue.Text = connections.ToString();
            if (activeChanged) RenderNodes();
            UpdateFooter();
            UpdateButtons();
        }

        public void SetLocalProxyEndpoint(string endpoint)
        {
            if (!String.IsNullOrWhiteSpace(endpoint)) localProxyEndpoint = endpoint;
            UpdateFooter();
        }

        public void SetProfileName(string profileName)
        {
            if (!String.IsNullOrWhiteSpace(profileName)) activeProfileName = profileName;
            UpdateFooter();
        }

        public void SetApplicationName(string name)
        {
            applicationName = name;
            Text = screenshotPrivacy ? AppInfo.Title : AppInfo.Title + " · " + name;
            applicationValue.Text = "当前应用：" + (screenshotPrivacy ? "应用已隐藏" : name);
            UpdateButtons();
        }

        public void SetReadiness(LaunchReadiness value)
        {
            readiness = value ?? LaunchReadiness.Checking();
            ApplyReadinessAccent();
            UpdateButtons();
        }

        public void UpdateNodes(IList<NodeInfo> nodes, string current)
        {
            catalog = nodes.Select(n => new NodeInfo { Name = n.Name, Type = n.Type, Delay = n.Delay }).ToList();
            catalogCurrent = current;
            RenderNodes();
        }

        public void SetNodeProfile(string userRoot, string profileId)
        {
            nodePreferences = new NodePreferences(Path.Combine(userRoot, "node-preferences.json"), profileId);
            catalog.Clear();
            catalogCurrent = null;
            favorites.Clear();
            nodeSearch.Clear();
            favoritesOnly.Checked = false;
            nodeSort.SelectedIndex = 0;
            try { favorites = nodePreferences.Load(); RenderNodes(); }
            catch { RenderNodes(); nodeCount.Text = "收藏文件无法读取；原文件保留，节点功能仍可使用。"; }
        }

        private ListViewItem SelectedNode()
        { return nodeList.SelectedItems.Count == 1 ? nodeList.SelectedItems[0] : null; }

        private static string NodeIdentity(ListViewItem item)
        { return item == null ? null : item.Tag as string; }

        private ListViewItem MenuTarget()
        {
            ListViewItem item = SelectedNode();
            return nodeMenuTarget != null && String.Equals(NodeIdentity(item), nodeMenuTarget, StringComparison.Ordinal) ? item : null;
        }

        private void RequestNodeSwitch(ListViewItem item)
        {
            string name = NodeIdentity(item);
            if (active && !busy && !cleanupPending && !String.IsNullOrWhiteSpace(name) && NodeSwitchRequested != null)
                NodeSwitchRequested(name);
        }

        private void ToggleFavorite() { ToggleFavorite(SelectedNode()); }

        private void ToggleFavorite(ListViewItem item)
        {
            string name = NodeIdentity(item);
            if (name == null || busy || cleanupPending) return;
            try
            {
                if (nodePreferences != null) favorites = nodePreferences.Toggle(name);
                else if (!favorites.Remove(name)) favorites.Add(name); // Preview has no persistent state.
                RenderNodes();
            }
            catch { nodeCount.Text = "收藏未保存；请检查用户目录权限或收藏文件，原文件未覆盖。"; }
        }

        private void RenderNodes()
        {
            string selected = NodeIdentity(SelectedNode());
            string top = nodeList.IsHandleCreated ? NodeIdentity(nodeList.TopItem) : null;
            ListViewItem topItem = null;
            var visible = NodeCatalog.Select(catalog, nodeSearch.Text, favoritesOnly.Checked, favorites, nodeSort.SelectedIndex);
            nodeList.BeginUpdate();
            nodeList.Items.Clear();
            foreach (NodeInfo node in visible)
            {
                bool isCurrent = String.Equals(node.Name, catalogCurrent, StringComparison.Ordinal);
                ListViewItem item = new ListViewItem(DisplayNode(node.Name));
                item.SubItems.Add(node.Type ?? "—");
                item.SubItems.Add(node.Delay > 0 ? node.Delay + " ms" : "未测试");
                item.SubItems.Add(isCurrent ? (active ? "使用中" : "上次选择") : "待机");
                item.SubItems.Add(favorites.Contains(node.Name) ? "★" : "");
                item.ToolTipText = screenshotPrivacy ? "" : node.Name;
                item.Tag = node.Name;
                nodeList.Items.Add(item);
                if (String.Equals(selected, node.Name, StringComparison.Ordinal)) item.Selected = true;
                if (String.Equals(top, node.Name, StringComparison.Ordinal)) topItem = item;
            }
            nodeList.EndUpdate();
            if (topItem != null) nodeList.TopItem = topItem;
            nodeCount.Text = "显示 " + visible.Count + " / " + catalog.Count + " 个入口成员（" + catalog.Count(n => !StrategyGraph.IsGroup(n.Type)) + " 节点、" + catalog.Count(n => StrategyGraph.IsGroup(n.Type)) + " 策略组）" +
                (visible.Count == 0 && catalog.Count > 0 ? " · 没有匹配项，可清除筛选" : "") +
                (!String.IsNullOrEmpty(catalogCurrent) && !visible.Any(n => n.Name == catalogCurrent) ? "\r\n当前节点不在列表中；筛选不会改变连接。" : "");
            UpdateButtons();
        }

        public void SetBusy(bool value, string message)
        {
            busy = value;
            busyMessage = value ? (screenshotPrivacy ? "正在处理，请稍候…" : message) : null;
            if (value) ClearFeedback();
            else UpdateFooter();
            UpdateButtons();
        }

        public bool TryShowFeedback(string message, ToolTipIcon kind)
        {
            if (!Visible || WindowState == FormWindowState.Minimized || Form.ActiveForm != this || kind == ToolTipIcon.Error) return false;
            ShowInlineFeedback(message, kind);
            return true;
        }

        internal void ShowInlineFeedback(string message, ToolTipIcon kind)
        {
            feedbackMessage = screenshotPrivacy ? PrivateFeedback : message;
            feedbackKind = kind;
            feedbackTimer.Stop();
            feedbackTimer.Start();
            UpdateFooter();
        }

        private void ClearFeedback()
        {
            feedbackTimer.Stop();
            feedbackMessage = null;
            UpdateFooter();
        }

        public void ShowDashboard()
        {
            if (!Visible) Show();
            WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void UpdateButtons()
        {
            if (startButton == null) return;
            favoriteButton.Enabled = !busy && !cleanupPending && nodeList.SelectedItems.Count == 1;
            favoriteButton.Text = nodeList.SelectedItems.Count == 1 && favorites.Contains(Convert.ToString(nodeList.SelectedItems[0].Tag))
                ? "取消收藏" : "收藏选中";
            startButton.Text = busy ? "正在处理…" : cleanupPending ? "清理未完成" : active ? "代理运行中" : readiness.ActionText;
            startButton.Enabled = !busy && !active && !cleanupPending && readiness.Kind != LaunchReadinessKind.Checking;
            if (readinessValue != null)
                readinessValue.Text = (cleanupPending ? "代理核心可能仍在运行。请点击“重试停止代理”；管理器不会关闭目标应用。" :
                    active ? "代理核心运行中。可从托盘选择“带代理启动应用”。停止代理不会关闭应用；入口状态不代表应用实际联网。" : readiness.Hint) +
                    "\r\n目标网站连通性：未检测；入口可用不等于网站可用或隐私验证通过。";
            stopButton.Text = cleanupPending ? "重试停止代理" : "停止代理";
            stopButton.Enabled = !busy && (active || cleanupPending);
            stopButton.Role = active || cleanupPending ? UiButtonRole.Danger : UiButtonRole.Secondary;
            stopButton.Invalidate();
            if (groupsButton != null) groupsButton.Enabled = !busy && active && !screenshotPrivacy;
            if (nodePageHint != null) nodePageHint.Text = busy ? "正在处理，请稍候…" : cleanupPending ? "代理清理未完成 · 请先重试停止" : active ? "入口成员 · 测速不代表最大带宽" :
                catalog.Count == 0 ? "代理已停止 · 启动后可获取节点与策略" : "代理已停止 · 上次列表仅供参考，启动后刷新";
            testButton.Enabled = !busy && active;
            fastestButton.Enabled = !busy && active;
            switchButton.Enabled = !busy && active && !cleanupPending && nodeList.SelectedItems.Count == 1;
            if (nodeCount != null)
            {
                const string shortcut = " · 双击或按 Enter 切换节点";
                string count = nodeCount.Text.Replace(shortcut, "");
                nodeCount.Text = switchButton.Enabled ? count + shortcut : count;
            }
            refreshButton.Enabled = !busy && active;
            profilesButton.Enabled = !busy && !active && !cleanupPending && !screenshotPrivacy;
            applicationsButton.Enabled = !busy && !active && !cleanupPending && !screenshotPrivacy;
            diagnosticsButton.Enabled = !busy;
            guideButton.Enabled = !screenshotPrivacy;
            if (historyButton != null) historyButton.Enabled = !screenshotPrivacy;
            if (processesButton != null) processesButton.Enabled = !busy && !active && !cleanupPending && !screenshotPrivacy;
        }

        public void SetScreenshotPrivacy(bool enabled)
        {
            if (screenshotPrivacy == enabled) return;
            screenshotPrivacy = enabled;
            screenshotBox.Checked = enabled;
            nodeList.ShowItemToolTips = !enabled;
            if (enabled)
            {
                if (feedbackMessage != null) feedbackMessage = PrivateFeedback;
                if (busyMessage != null) busyMessage = "正在处理，请稍候…";
                nodeSearch.Clear();
            }
            nodeSearch.Enabled = !enabled;
            SetApplicationName(applicationName);
            RenderNodes();
            nodeValue.Text = DisplayNode(catalogCurrent);
            UpdateFooter();
            if (ScreenshotPrivacyChanged != null) ScreenshotPrivacyChanged(this, EventArgs.Empty);
        }

        private string DisplayNode(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name == "—") return "—";
            if (!screenshotPrivacy) return CleanNodeName(name);
            int index = catalog.FindIndex(n => String.Equals(n.Name, name, StringComparison.Ordinal));
            return index >= 0 ? "节点 " + (index + 1).ToString("00") : "节点已隐藏";
        }

        private void UpdateFooter()
        {
            if (profileSummary != null) profileSummary.Text = "当前代理档案\r\n" + (screenshotPrivacy ? "档案已隐藏" : activeProfileName);
            if (footerValue == null) return;
            ThemePalette palette = theme.Palette;
            bool feedback = !cleanupPending && !String.IsNullOrWhiteSpace(feedbackMessage);
            bool caution = cleanupPending || (feedback && feedbackKind == ToolTipIcon.Warning);
            footerValue.ForeColor = caution ? palette.Warning : feedback ? palette.Accent : palette.TextMuted;
            footerValue.BackColor = caution ? palette.WarningSoft : feedback ? palette.AccentSoft : palette.Canvas;
            footerValue.Text = cleanupPending ? "代理清理未完成 · 可重试停止" :
                feedback ? feedbackMessage : busy && !String.IsNullOrWhiteSpace(busyMessage) ? busyMessage :
                screenshotPrivacy ? (active ? "代理运行中 · 界面信息已隐藏" : "专用代理已停止 · 界面信息已隐藏") :
                "档案：" + activeProfileName + (active ? " · 本地代理 " + localProxyEndpoint : " · 专用代理已停止");
        }

        private static string CleanNodeName(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return "—";
            return value;
        }

        private static string FormatRate(double bytes)
        {
            return FormatBytes((long)Math.Max(0, bytes)) + "/s";
        }

        private static string FormatBytes(long bytes)
        {
            double value = Math.Max(0, bytes);
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(value >= 100 || unit == 0 ? "0" : "0.0") + " " + units[unit];
        }
    }
}
