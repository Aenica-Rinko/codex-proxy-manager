// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class ProfileListItem
    {
        internal ProxyProfileDefinition Profile { get; set; }
        internal bool Active { get; set; }

        public override string ToString()
        {
            return (Active ? "● " : "   ") + Profile.Name + "  ·  " + FriendlyKind(Profile.Kind);
        }

        private static string FriendlyKind(string kind)
        {
            if (String.Equals(kind, "subscription", StringComparison.OrdinalIgnoreCase)) return "订阅";
            if (String.Equals(kind, "share-links", StringComparison.OrdinalIgnoreCase)) return "分享链接";
            if (String.Equals(kind, "local-upstream", StringComparison.OrdinalIgnoreCase)) return "本地代理";
            if (String.Equals(kind, "external-mihomo", StringComparison.OrdinalIgnoreCase)) return "外部 Clash/Mihomo";
            if (String.Equals(kind, "managed-config", StringComparison.OrdinalIgnoreCase)) return "自定义配置";
            if (String.Equals(kind, "local-file", StringComparison.OrdinalIgnoreCase)) return "本地文件";
            return kind ?? "未知";
        }
    }

    internal sealed class ProfileManagerForm : Form
    {
        private readonly string projectRoot;
        private readonly string userRoot;
        private ManagerSettings settings;
        private readonly ListBox profileList;
        private readonly Label selectionInfo;
        private readonly CheckBox autoFastestBox;
        private readonly CheckBox autoFailoverBox;
        private readonly TextBox profileNameBox;
        private readonly UiComboBox sourceTypeBox;
        private readonly Panel localPanel;
        private readonly UiComboBox localTypeBox;
        private readonly TextBox localHostBox;
        private readonly NumericUpDown localPortBox;
        private readonly TextBox localUserBox;
        private readonly TextBox localPasswordBox;
        private readonly Panel subscriptionPanel;
        private readonly TextBox subscriptionUrlBox;
        private readonly Panel linksPanel;
        private readonly TextBox linksBox;
        private readonly Panel filePanel;
        private readonly TextBox filePathBox;
        private readonly Panel externalPanel;
        private readonly TextBox externalHostBox;
        private readonly NumericUpDown externalPortBox;
        private readonly TextBox externalControllerBox;
        private readonly TextBox externalSecretBox;
        private readonly TextBox externalGroupBox;
        private readonly Label statusLabel;
        private readonly ThemePalette palette = UiTheme.Current;
        private bool changed;
        private bool controllerTestRunning;
        private bool localTestRunning;
        private bool importRunning;

        private ProfileManagerForm(string projectRoot, string userRoot, bool firstRun)
        {
            this.projectRoot = projectRoot;
            this.userRoot = userRoot;
            settings = LoadSettingsOrDefault(userRoot);

            Text = firstRun ? "Codex Proxy Manager · 首次配置" : "Codex Proxy Manager · 代理档案";
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(960, 660);
            MinimumSize = new Size(880, 620);
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;
            FormClosing += ProfileManagerClosing;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 20, 24, 16),
                ColumnCount = 1,
                RowCount = 3
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            Controls.Add(root);

            var header = new Panel { Dock = DockStyle.Fill };
            header.Controls.Add(new Label
            {
                Text = firstRun ? "创建第一个代理档案" : "管理代理档案",
                AutoSize = true,
                Font = UiTheme.HeadingFont(19F),
                ForeColor = palette.TextPrimary
            });
            header.Controls.Add(new Label
            {
                Text = "不同来源统一生成只代理目标应用的配置；真实节点、订阅和凭据不会写入项目仓库。",
                AutoSize = true,
                Location = new Point(2, 40),
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular),
                ForeColor = palette.TextSecondary
            });
            root.Controls.Add(header, 0, 0);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 6, 0, 8) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 310));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.Controls.Add(body, 0, 1);

            // Left Bento card: Saved profiles + automation switches
            var leftCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0, 0, 12, 0) };
            leftCard.ApplyTheme(palette);
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

            left.Controls.Add(new Label
            {
                Text = "已有档案",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(11F),
                ForeColor = palette.TextPrimary
            }, 0, 0);

            profileList = new UiListBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 0, 8)
            };
            ((UiListBox)profileList).ApplyTheme(palette);
            profileList.SelectedIndexChanged += ProfileSelectionChanged;
            left.Controls.Add(profileList, 0, 1);

            var leftButtons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            leftButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
            leftButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
            var activateButton = MakeUiButton("设为当前档案", UiButtonRole.Success);
            activateButton.Dock = DockStyle.Fill; activateButton.Margin = new Padding(0, 2, 4, 4);
            var deleteButton = MakeUiButton("移出列表", UiButtonRole.Danger);
            deleteButton.Dock = DockStyle.Fill; deleteButton.Margin = new Padding(4, 2, 0, 4);
            activateButton.Click += ActivateSelectedProfile;
            deleteButton.Click += DeleteSelectedProfile;
            leftButtons.Controls.Add(activateButton, 0, 0);
            leftButtons.Controls.Add(deleteButton, 1, 0);
            left.Controls.Add(leftButtons, 0, 2);

            selectionInfo = new Label
            {
                Dock = DockStyle.Fill,
                Font = UiTheme.BodyFont(8.8F, FontStyle.Regular),
                ForeColor = palette.TextMuted,
                TextAlign = ContentAlignment.MiddleLeft
            };
            left.Controls.Add(selectionInfo, 0, 3);

            left.Controls.Add(new Label
            {
                Text = "应用仅在手动点击启动时打开",
                Dock = DockStyle.Fill,
                Font = UiTheme.BodyFont(8.8F, FontStyle.Regular),
                ForeColor = palette.TextMuted,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 4);

            autoFastestBox = new CheckBox
            {
                Text = "启动后测速并选择最快节点",
                Dock = DockStyle.Fill,
                Checked = settings.AutoSelectFastest,
                ForeColor = palette.TextPrimary
            };
            autoFailoverBox = new CheckBox
            {
                Text = "节点连续失败时自动切换",
                Dock = DockStyle.Fill,
                Checked = settings.AutoFailover,
                ForeColor = palette.TextPrimary
            };
            left.Controls.Add(autoFastestBox, 0, 5);
            left.Controls.Add(autoFailoverBox, 0, 6);
            leftCard.Controls.Add(left);
            body.Controls.Add(leftCard, 0, 0);

            // Right Bento card: Add new profile
            var rightCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 14), Margin = new Padding(0) };
            rightCard.ApplyTheme(palette);
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));

            right.Controls.Add(new Label
            {
                Text = "添加新档案",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(11F),
                ForeColor = palette.TextPrimary
            }, 0, 0);

            var topFields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0, 6, 0, 4) };
            topFields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            topFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topFields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            topFields.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            topFields.Controls.Add(FieldLabel("档案名称"), 0, 0);
            profileNameBox = CreateTextBox("", false, false);
            topFields.Controls.Add(profileNameBox, 1, 0);
            topFields.Controls.Add(FieldLabel("节点来源"), 0, 1);
            sourceTypeBox = new UiComboBox { Dock = DockStyle.Top, Margin = new Padding(0, 2, 0, 0) };
            sourceTypeBox.ApplyTheme(palette);
            sourceTypeBox.Items.AddRange(new object[] { "订阅 URL", "分享链接 / Base64", "本地 HTTP / SOCKS5", "外部 Clash / Mihomo API", "本地文件导入" });
            sourceTypeBox.SelectedIndex = 0;
            sourceTypeBox.SelectedIndexChanged += delegate { UpdateSourcePanels(); };
            topFields.Controls.Add(sourceTypeBox, 1, 1);
            right.Controls.Add(topFields, 0, 1);

            var sourceHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
            right.Controls.Add(sourceHost, 0, 2);

            // Source 0: Subscription
            var subGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            subGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            subGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            subGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            subGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            subGrid.Controls.Add(FieldLabel("订阅地址"), 0, 0);
            subscriptionUrlBox = CreateTextBox("", false, false);
            subGrid.Controls.Add(subscriptionUrlBox, 0, 1);
            subGrid.Controls.Add(HintLabel("支持 Mihomo/Clash YAML、逐行 URI 和 Base64 订阅内容。订阅每小时自动更新，节点延迟每 5 分钟检查一次。", palette.TextSecondary), 0, 2);
            subGrid.Controls.Add(HintLabel("订阅地址通常包含访问凭据，将只保存在当前 Windows 用户目录。", palette.Warning), 0, 3);
            subscriptionPanel = subGrid;
            sourceHost.Controls.Add(subscriptionPanel);

            // Source 1: Share links
            var linksGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            linksGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            linksGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            linksGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            linksGrid.Controls.Add(FieldLabel("每行粘贴一个分享链接，也可以粘贴完整 Base64 内容："), 0, 0);
            linksBox = CreateTextBox("", true, false);
            linksBox.Dock = DockStyle.Fill;
            linksBox.ScrollBars = ScrollBars.Vertical;
            linksGrid.Controls.Add(linksBox, 0, 1);
            linksGrid.Controls.Add(HintLabel("由 Mihomo 解析实际协议，当前核心可识别常见 VLESS、VMess、SS、Trojan、Hysteria2、TUIC 等 URI。", palette.TextSecondary), 0, 2);
            linksPanel = linksGrid;
            sourceHost.Controls.Add(linksPanel);

            // Source 2: Local HTTP/SOCKS5
            var localGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 5 };
            localGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            localGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            localGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
            localGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            for (int i = 0; i < 4; i++) localGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            localGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            localGrid.Controls.Add(FieldLabel("类型"), 0, 0);
            localTypeBox = new UiComboBox { Dock = DockStyle.Top, Margin = new Padding(0, 4, 0, 0) };
            localTypeBox.ApplyTheme(palette);
            localTypeBox.Items.AddRange(new object[] { "SOCKS5", "HTTP" });
            localTypeBox.SelectedIndex = 0;
            localGrid.Controls.Add(localTypeBox, 1, 0);
            localGrid.Controls.Add(FieldLabel("地址"), 0, 1);
            localHostBox = CreateTextBox("127.0.0.1", false, false);
            localGrid.Controls.Add(localHostBox, 1, 1);
            localGrid.Controls.Add(FieldLabel("端口"), 2, 1);
            localPortBox = CreateNumeric(10808);
            localGrid.Controls.Add(localPortBox, 3, 1);
            localGrid.Controls.Add(FieldLabel("用户名"), 0, 2);
            localUserBox = CreateTextBox("", false, false);
            localGrid.Controls.Add(localUserBox, 1, 2);
            localGrid.SetColumnSpan(localUserBox, 3);
            localGrid.Controls.Add(FieldLabel("密码"), 0, 3);
            localPasswordBox = CreateTextBox("", false, true);
            localGrid.Controls.Add(localPasswordBox, 1, 3);
            localGrid.SetColumnSpan(localPasswordBox, 3);
            var testLocalButton = MakeUiButton("测试本地端口", UiButtonRole.Primary);
            testLocalButton.Width = 148; testLocalButton.Height = 34; testLocalButton.Margin = new Padding(0, 8, 0, 0);
            testLocalButton.Click += TestLocalPort;
            localGrid.Controls.Add(testLocalButton, 1, 4);
            localPanel = localGrid;
            sourceHost.Controls.Add(localPanel);

            // Source 3: External Mihomo API
            var extGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 6 };
            extGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            extGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            extGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
            extGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            for (int i = 0; i < 4; i++) extGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            extGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            extGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            extGrid.Controls.Add(FieldLabel("流量地址"), 0, 0);
            externalHostBox = CreateTextBox("127.0.0.1", false, false);
            extGrid.Controls.Add(externalHostBox, 1, 0);
            extGrid.Controls.Add(FieldLabel("端口"), 2, 0);
            externalPortBox = CreateNumeric(7890);
            extGrid.Controls.Add(externalPortBox, 3, 0);
            extGrid.Controls.Add(FieldLabel("控制接口"), 0, 1);
            externalControllerBox = CreateTextBox("http://127.0.0.1:9090", false, false);
            extGrid.Controls.Add(externalControllerBox, 1, 1);
            extGrid.SetColumnSpan(externalControllerBox, 3);
            extGrid.Controls.Add(FieldLabel("控制密钥"), 0, 2);
            externalSecretBox = CreateTextBox("", false, true);
            extGrid.Controls.Add(externalSecretBox, 1, 2);
            extGrid.SetColumnSpan(externalSecretBox, 3);
            extGrid.Controls.Add(FieldLabel("策略组"), 0, 3);
            externalGroupBox = CreateTextBox("", false, false);
            extGrid.Controls.Add(externalGroupBox, 1, 3);
            extGrid.SetColumnSpan(externalGroupBox, 3);
            var extHint = HintLabel("留空会自动选择节点最多的策略组；控制接口仅允许本机地址。", palette.Warning);
            extGrid.Controls.Add(extHint, 1, 4);
            extGrid.SetColumnSpan(extHint, 3);
            var testExternalButton = MakeUiButton("测试控制接口", UiButtonRole.Primary);
            testExternalButton.Width = 148; testExternalButton.Height = 34; testExternalButton.Margin = new Padding(0, 4, 0, 0);
            testExternalButton.Click += TestExternalController;
            extGrid.Controls.Add(testExternalButton, 1, 5);
            externalPanel = extGrid;
            sourceHost.Controls.Add(externalPanel);

            // Source 4: Local File Import
            var fileGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5 };
            fileGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fileGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118));
            fileGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            fileGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            fileGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            fileGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            fileGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            fileGrid.Controls.Add(FieldLabel("选择本机代理文件"), 0, 0);
            filePathBox = CreateTextBox("", false, false);
            filePathBox.ReadOnly = true;
            fileGrid.Controls.Add(filePathBox, 0, 1);
            var browseFileButton = MakeUiButton("选择文件", UiButtonRole.Primary);
            browseFileButton.Dock = DockStyle.Top; browseFileButton.Height = 32; browseFileButton.Margin = new Padding(8, 3, 0, 0);
            browseFileButton.Click += delegate
            {
                using (var dialog = new OpenFileDialog
                {
                    Title = "导入本地代理文件",
                    CheckFileExists = true,
                    Multiselect = false,
                    Filter = "代理文本 (*.yaml;*.yml;*.txt)|*.yaml;*.yml;*.txt"
                })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        filePathBox.Text = dialog.FileName;
                        if (String.IsNullOrWhiteSpace(profileNameBox.Text)) profileNameBox.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
                    }
            };
            fileGrid.Controls.Add(browseFileButton, 1, 1);
            var f1 = HintLabel("支持含内联 proxies 的 Clash/Mihomo YAML、逐行分享链接或 Base64 文本，最大 10 MiB。", palette.TextSecondary);
            fileGrid.Controls.Add(f1, 0, 2); fileGrid.SetColumnSpan(f1, 2);
            var f2 = HintLabel("保留节点、策略组和组间引用，生成专用分流；不采用源文件的 TUN、DNS、端口和全局规则。原文件不修改，不自动同步。", palette.Warning);
            fileGrid.Controls.Add(f2, 0, 3); fileGrid.SetColumnSpan(f2, 2);
            var f3 = HintLabel("仅导入可信文件；不支持仅有远程 provider 引用的档案或 v2rayN/Xray JSON。校验不启动目标应用、不测速。", palette.TextMuted);
            fileGrid.Controls.Add(f3, 0, 4); fileGrid.SetColumnSpan(f3, 2);
            filePanel = fileGrid;
            sourceHost.Controls.Add(filePanel);

            var rightFooter = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 6, 0, 0) };
            rightFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 184));
            rightFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var addButton = MakeUiButton("添加并设为当前", UiButtonRole.Primary);
            addButton.Dock = DockStyle.Top; addButton.Height = 38; addButton.Margin = new Padding(0, 4, 12, 0);
            sourceTypeBox.SelectedIndexChanged += delegate { addButton.Text = sourceTypeBox.SelectedIndex == 4 ? "校验并预览导入" : "添加并设为当前"; };
            addButton.Click += AddProfile;
            statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(8.8F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft
            };
            rightFooter.Controls.Add(addButton, 0, 0);
            rightFooter.Controls.Add(statusLabel, 1, 0);
            right.Controls.Add(rightFooter, 0, 3);

            rightCard.Controls.Add(right);
            body.Controls.Add(rightCard, 1, 0);

            var bottomBar = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
            var closeButton = MakeUiButton("完成", UiButtonRole.Secondary);
            closeButton.Width = 120; closeButton.Height = 36;
            closeButton.Click += delegate
            {
                if (settings.Profiles == null || settings.Profiles.Count == 0)
                {
                    MessageBox.Show("请至少创建一个代理档案。", "Codex Proxy Manager",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    SaveSettings();
                    DialogResult = changed ? DialogResult.OK : DialogResult.Cancel;
                    Close();
                }
                catch { SetStatus("设置保存失败，请检查目录权限或设置文件；窗口保留供重试。", false); }
            };
            bottomBar.Controls.Add(closeButton);
            root.Controls.Add(bottomBar, 0, 2);

            RefreshProfileList();
            UpdateSourcePanels();
        }

        private Label FieldLabel(string text)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, ForeColor = palette.TextSecondary, TextAlign = ContentAlignment.MiddleLeft };
        }

        private Label HintLabel(string text, Color color)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, ForeColor = color, Font = UiTheme.BodyFont(8.8F, FontStyle.Regular) };
        }

        private TextBox CreateTextBox(string text, bool multiline, bool password)
        {
            return new TextBox
            {
                Text = text,
                Dock = DockStyle.Top,
                Margin = new Padding(0, 5, 0, 0),
                Multiline = multiline,
                BackColor = palette.SurfaceInput,
                ForeColor = palette.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = password
            };
        }

        private NumericUpDown CreateNumeric(int value)
        {
            return new NumericUpDown
            {
                Dock = DockStyle.Top,
                Margin = new Padding(0, 5, 0, 0),
                Minimum = 1,
                Maximum = 65535,
                Value = value,
                BackColor = palette.SurfaceInput,
                ForeColor = palette.TextPrimary
            };
        }

        private UiButton MakeUiButton(string text, UiButtonRole role)
        {
            var button = new UiButton { Text = text, Height = 36, Role = role };
            button.ApplyTheme(palette);
            return button;
        }

        internal static bool ShowManager(string projectRoot, string userRoot, bool firstRun)
        {
            using (ProfileManagerForm form = new ProfileManagerForm(projectRoot, userRoot, firstRun))
                return form.ShowDialog() == DialogResult.OK;
        }

        private static ManagerSettings LoadSettingsOrDefault(string userRoot)
        {
            string path = Path.Combine(userRoot, "settings.json");
            if (File.Exists(path)) return StartupConfiguration.ReadSettings(path);
            return new ManagerSettings
            {
                SchemaVersion = 1,
                ActiveProfileId = "",
                AutoSelectFastest = false,
                AutoFailover = false,
                MixedPort = 17890,
                ControllerPort = 19090,
                ControllerSecret = Guid.NewGuid().ToString("N"),
                Profiles = new List<ProxyProfileDefinition>()
            };
        }

        private void RefreshProfileList()
        {
            string selectedId = null;
            ProfileListItem selected = profileList.SelectedItem as ProfileListItem;
            if (selected != null) selectedId = selected.Profile.Id;
            profileList.BeginUpdate();
            profileList.Items.Clear();
            foreach (ProxyProfileDefinition profile in settings.Profiles)
            {
                ProfileListItem item = new ProfileListItem
                {
                    Profile = profile,
                    Active = String.Equals(profile.Id, settings.ActiveProfileId, StringComparison.OrdinalIgnoreCase)
                };
                int index = profileList.Items.Add(item);
                if (String.Equals(profile.Id, selectedId, StringComparison.OrdinalIgnoreCase)) profileList.SelectedIndex = index;
            }
            if (profileList.SelectedIndex < 0 && profileList.Items.Count > 0) profileList.SelectedIndex = 0;
            profileList.EndUpdate();
            UpdateSelectionInfo();
        }

        private void ProfileSelectionChanged(object sender, EventArgs e)
        {
            UpdateSelectionInfo();
        }

        private void UpdateSelectionInfo()
        {
            ProfileListItem item = profileList.SelectedItem as ProfileListItem;
            selectionInfo.Text = item == null ? "" : (item.Active ? "● 当前启动档案" : "可设为当前档案");
            selectionInfo.ForeColor = item != null && item.Active ? palette.Success : palette.TextMuted;
        }

        private void ActivateSelectedProfile(object sender, EventArgs e)
        {
            ProfileListItem item = profileList.SelectedItem as ProfileListItem;
            if (item == null) return;
            if (!CommitChange(delegate { settings.ActiveProfileId = item.Profile.Id; FollowActiveProfile(); })) return;
            changed = true;
            SetStatus("已选择“" + item.Profile.Name + "”。关闭窗口后即可使用。", true);
            RefreshProfileList();
        }

        private void DeleteSelectedProfile(object sender, EventArgs e)
        {
            ProfileListItem item = profileList.SelectedItem as ProfileListItem;
            if (item == null) return;
            if (settings.Profiles.Count <= 1)
            {
                MessageBox.Show("至少需要保留一个代理档案。", "Codex Proxy Manager",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult confirm = MessageBox.Show("从列表中移除“" + item.Profile.Name + "”？\n配置文件会保留，避免误删凭据。",
                "移除代理档案", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;
            if (!CommitChange(delegate
            {
                settings.Profiles.Remove(item.Profile);
                if (String.Equals(settings.ActiveProfileId, item.Profile.Id, StringComparison.OrdinalIgnoreCase))
                    settings.ActiveProfileId = settings.Profiles[0].Id;
            })) return;
            changed = true;
            SetStatus("档案已从列表移除，原文件仍保留在用户目录。", true);
            RefreshProfileList();
        }

        private async void AddProfile(object sender, EventArgs e)
        {
            if (importRunning) return;
            ImportedLocalProfile imported = null;
            ImportedLocalProfile pendingFiles = null;
            try
            {
                string name = profileNameBox.Text.Trim();
                if (String.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("请填写档案名称。");
                string id = "profile-" + Guid.NewGuid().ToString("N");
                string profileDirectory = Path.Combine(userRoot, "profiles", id);
                string relativeConfig = Path.Combine("profiles", id, "config.yaml");
                string configPath = StartupConfiguration.ResolveUserPath(userRoot, relativeConfig);
                pendingFiles = new ImportedLocalProfile { ConfigPath = configPath, ProfileDirectory = profileDirectory };
                string kind;
                string yaml;

                if (sourceTypeBox.SelectedIndex == 0)
                {
                    string url = subscriptionUrlBox.Text.Trim();
                    Uri parsed;
                    if (!Uri.TryCreate(url, UriKind.Absolute, out parsed) ||
                        !(parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
                        throw new InvalidOperationException("请输入有效的 HTTP 或 HTTPS 订阅地址。");
                    kind = "subscription";
                    yaml = ProviderConfigFactory.BuildHttpProvider(url, id, settings.MixedPort);
                }
                else if (sourceTypeBox.SelectedIndex == 1)
                {
                    string links = linksBox.Text.Trim();
                    if (String.IsNullOrWhiteSpace(links)) throw new InvalidOperationException("请粘贴分享链接或 Base64 内容。");
                    if (!LooksLikeProviderContent(links))
                        throw new InvalidOperationException("内容不像分享链接或 Base64 订阅，请检查后重试。");
                    kind = "share-links";
                    string providerDirectory = Path.Combine(userRoot, "core-data", "providers");
                    if (!PrivacyLog.SafePath(providerDirectory)) throw new InvalidDataException("provider 目录包含链接，未保存分享链接。");
                    Directory.CreateDirectory(providerDirectory);
                    if (Encoding.UTF8.GetByteCount(links) > LocalFileImport.MaximumBytes)
                        throw new InvalidDataException("分享内容超过 10 MiB，未保存。");
                    pendingFiles.ProviderPath = StartupConfiguration.ResolveUserPath(userRoot, Path.Combine("core-data", "providers", id + ".txt"));
                    LocalFileImport.CreateFile(pendingFiles.ProviderPath, links + Environment.NewLine, delegate { pendingFiles.ProviderCreated = true; });
                    yaml = ProviderConfigFactory.BuildFileProvider(id, settings.MixedPort);
                }
                else if (sourceTypeBox.SelectedIndex == 2)
                {
                    string host = localHostBox.Text.Trim();
                    int port = Convert.ToInt32(localPortBox.Value);
                    if (String.IsNullOrWhiteSpace(host)) throw new InvalidOperationException("请填写本地代理地址。");
                    if (port == settings.MixedPort || port == settings.ControllerPort)
                        throw new InvalidOperationException("上游端口不能与管理器本地端口相同。");
                    kind = "local-upstream";
                    yaml = MihomoConfigFactory.BuildLocalUpstream(localTypeBox.SelectedIndex == 1 ? "http" : "socks5",
                        host, port, localUserBox.Text, localPasswordBox.Text, settings.MixedPort);
                }
                else if (sourceTypeBox.SelectedIndex == 3)
                {
                    string host = externalHostBox.Text.Trim();
                    int port = Convert.ToInt32(externalPortBox.Value);
                    if (String.IsNullOrWhiteSpace(host)) throw new InvalidOperationException("请填写外部客户端的本地流量地址。");
                    if (port == settings.MixedPort || port == settings.ControllerPort)
                        throw new InvalidOperationException("外部客户端流量端口不能与管理器本地端口相同。");
                    kind = "external-mihomo";
                    yaml = MihomoConfigFactory.BuildLocalUpstream("http", host, port, "", "", settings.MixedPort);
                }
                else if (sourceTypeBox.SelectedIndex == 4)
                {
                    string source = filePathBox.Text;
                    if (String.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("请先选择本地代理文件。");
                    int mixedPort = settings.MixedPort;
                    importRunning = true;
                    Enabled = false;
                    SetStatus("正在离线读取并校验节点，请稍候…", true);
                    LocalImportPreview preview = await Task.Run(delegate
                    {
                        return LocalFileImport.Analyze(source, delegate(string snapshot)
                        { return LocalFileImport.ValidateWithCore(projectRoot, userRoot, snapshot); });
                    });
                    Enabled = true;
                    using (var confirmation = new ImportPreviewForm(preview))
                    {
                        if (confirmation.ShowDialog(this) != DialogResult.OK)
                        { SetStatus("已取消导入，没有新增档案；原文件未修改。", true); return; }
                    }
                    Enabled = false;
                    imported = LocalFileImport.SavePreview(userRoot, preview, mixedPort);
                    id = imported.Id;
                    relativeConfig = imported.RelativeConfig;
                    configPath = imported.ConfigPath;
                    kind = "local-file";
                    yaml = null;
                }
                else throw new InvalidOperationException("请选择节点来源。");

                if (imported == null)
                {
                    if (Directory.Exists(profileDirectory)) throw new IOException("档案目录已存在，未覆盖。");
                    Directory.CreateDirectory(profileDirectory);
                    pendingFiles.ProfileDirectoryCreated = true;
                    LocalFileImport.CreateFile(configPath, yaml, delegate { pendingFiles.ConfigCreated = true; });
                }
                ProxyProfileDefinition profile = new ProxyProfileDefinition
                {
                    Id = id,
                    Name = name,
                    Kind = kind,
                    ConfigFile = relativeConfig,
                    ProxyGroupName = imported != null ? imported.EntryGroup : sourceTypeBox.SelectedIndex == 3 ? externalGroupBox.Text.Trim() : "Codex Proxy",
                    NodeControllerUrl = sourceTypeBox.SelectedIndex == 3
                        ? StartupConfiguration.NormalizeControllerUrl(externalControllerBox.Text) : "",
                    NodeControllerSecret = sourceTypeBox.SelectedIndex == 3 ? externalSecretBox.Text : ""
                };
                if (!CommitChange(delegate
                {
                    settings.Profiles.Add(profile);
                    settings.ActiveProfileId = id;
                    FollowActiveProfile();
                })) return;
                if (imported != null) imported.Committed = true;
                else pendingFiles.Committed = true;
                changed = true;
                ClearEditor();
                SetStatus(imported == null ? "档案已保存并设为当前。" : "已导入 " + imported.NodeCount + " 个节点、" + imported.GroupCount + " 个原策略组；原文件未修改。", true);
                RefreshProfileList();
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, false);
            }
            finally
            {
                if (imported != null) imported.Dispose();
                if (pendingFiles != null) pendingFiles.Dispose();
                importRunning = false;
                if (!IsDisposed) Enabled = true;
            }
        }

        private void SaveSettings()
        {
            bool optionsChanged = settings.AutoSelectFastest != autoFastestBox.Checked || settings.AutoFailover != autoFailoverBox.Checked;
            bool previousFastest = settings.AutoSelectFastest, previousFailover = settings.AutoFailover;
            settings.AutoSelectFastest = autoFastestBox.Checked;
            settings.AutoFailover = autoFailoverBox.Checked;
            try { StartupConfiguration.WriteSettings(Path.Combine(userRoot, "settings.json"), settings); }
            catch { settings.AutoSelectFastest = previousFastest; settings.AutoFailover = previousFailover; throw; }
            if (optionsChanged) changed = true;
        }

        private bool CommitChange(Action change)
        {
            var serializer = new JavaScriptSerializer();
            ManagerSettings previous = serializer.Deserialize<ManagerSettings>(serializer.Serialize(settings));
            try { change(); SaveSettings(); return true; }
            catch
            {
                settings = previous;
                RefreshProfileList();
                SetStatus("设置保存失败，内存中的档案列表已恢复；请检查目录权限后重试。", false);
                return false;
            }
        }

        private void FollowActiveProfile()
        {
            ApplicationConfiguration.Normalize(settings);
            settings.Applications.Find(delegate(ManagedApplication app) { return app.Id == settings.ActiveApplicationId; }).ProfileId = null;
        }

        private void ProfileManagerClosing(object sender, FormClosingEventArgs e)
        {
            if (importRunning) { e.Cancel = true; return; }
            if (DialogResult != DialogResult.None) return;
            if (settings.Profiles != null && settings.Profiles.Count > 0)
            {
                try { SaveSettings(); DialogResult = changed ? DialogResult.OK : DialogResult.Cancel; }
                catch { e.Cancel = true; SetStatus("设置保存失败，窗口保留供重试。", false); }
            }
            else
            {
                DialogResult = DialogResult.Cancel;
            }
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessDialogKey(keyData);
            // X and Esc share the existing close/save logic; never invoke the
            // explicit Finish action or set DialogResult while an import is pending.
            if (!importRunning) Close();
            return true;
        }

        internal static void SetTestButtonPending(Button button, bool pending, string originalText)
        {
            if (button == null || button.IsDisposed) return;
            button.Text = pending ? "测试中…" : originalText;
            button.Enabled = !pending;
        }

        private void UpdateSourcePanels()
        {
            subscriptionPanel.Visible = sourceTypeBox.SelectedIndex == 0;
            linksPanel.Visible = sourceTypeBox.SelectedIndex == 1;
            localPanel.Visible = sourceTypeBox.SelectedIndex == 2;
            externalPanel.Visible = sourceTypeBox.SelectedIndex == 3;
            filePanel.Visible = sourceTypeBox.SelectedIndex == 4;
            if (subscriptionPanel.Visible) subscriptionPanel.BringToFront();
            if (linksPanel.Visible) linksPanel.BringToFront();
            if (localPanel.Visible) localPanel.BringToFront();
            if (externalPanel.Visible) externalPanel.BringToFront();
            if (filePanel.Visible) filePanel.BringToFront();
        }

        private async void TestLocalPort(object sender, EventArgs e)
        {
            if (localTestRunning) return;
            string host = localHostBox.Text.Trim();
            int port = Convert.ToInt32(localPortBox.Value);
            Button trigger = sender as Button;
            string buttonText = trigger == null ? null : trigger.Text;
            localTestRunning = true;
            SetTestButtonPending(trigger, true, buttonText);
            SetStatus("正在检查本次填写的上游端口…", true);
            try
            {
                bool reachable = await Task.Run(delegate
                {
                    using (var client = new TcpClient())
                    {
                        try
                        {
                            IAsyncResult pending = client.BeginConnect(host, port, null, null);
                            using (pending.AsyncWaitHandle)
                            {
                                if (!pending.AsyncWaitHandle.WaitOne(1800)) return false;
                                client.EndConnect(pending);
                                return true;
                            }
                        }
                        catch { return false; }
                    }
                });
                if (!IsDisposed) SetStatus(reachable ? "本次端口连接成功；不代表代理协议或外网可用。" : "本次端口无法连接或超时。", reachable);
            }
            finally
            {
                localTestRunning = false;
                SetTestButtonPending(trigger, false, buttonText);
            }
        }

        private async void TestExternalController(object sender, EventArgs e)
        {
            if (controllerTestRunning) return;
            Button trigger = sender as Button;
            string buttonText = trigger == null ? null : trigger.Text;
            controllerTestRunning = true;
            SetTestButtonPending(trigger, true, buttonText);
            try
            {
                string baseUrl = StartupConfiguration.NormalizeControllerUrl(externalControllerBox.Text);
                if (String.IsNullOrWhiteSpace(baseUrl)) throw new InvalidOperationException("请填写控制接口地址。");
                string secret = externalSecretBox.Text;
                SetStatus("正在检查控制接口，可继续操作窗口；结果对应本次点击时填写的地址。", true);
                int selectors = await Task.Run(delegate { return ControllerProbe.Check(baseUrl, secret, 2500); });
                if (!IsDisposed) SetStatus("本次接口检查成功，发现 " + selectors + " 个可切换策略组；不代表外网可用。", true);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) SetStatus("本次控制接口检查失败：" + Diagnostics.Explain(ex), false);
            }
            finally
            {
                controllerTestRunning = false;
                SetTestButtonPending(trigger, false, buttonText);
            }
        }

        private static bool LooksLikeProviderContent(string value)
        {
            string lower = value.ToLowerInvariant();
            if (lower.Contains("://")) return true;
            string compact = new string(value.Where(delegate(char c) { return !Char.IsWhiteSpace(c); }).ToArray());
            if (compact.Length < 24 || compact.Length % 4 != 0) return false;
            foreach (char c in compact)
            {
                if (!(Char.IsLetterOrDigit(c) || c == '+' || c == '/' || c == '=' || c == '-' || c == '_'))
                    return false;
            }
            return true;
        }

        private void ClearEditor()
        {
            profileNameBox.Clear();
            subscriptionUrlBox.Clear();
            linksBox.Clear();
            filePathBox.Clear();
            localUserBox.Clear();
            localPasswordBox.Clear();
            externalSecretBox.Clear();
            externalGroupBox.Clear();
        }

        private void SetStatus(string message, bool success)
        {
            statusLabel.Text = message;
            statusLabel.ForeColor = success ? palette.Success : palette.Danger;
        }
    }

    internal static class ProviderConfigFactory
    {
        internal static string BuildHttpProvider(string url, string profileId, int mixedPort)
        {
            return BuildProvider("http", url, "./providers/" + profileId + ".yaml", mixedPort);
        }

        internal static string BuildFileProvider(string profileId, int mixedPort)
        {
            return BuildProvider("file", null, "./providers/" + profileId + ".txt", mixedPort);
        }

        private static string BuildProvider(string type, string url, string path, int mixedPort)
        {
            StringBuilder yaml = new StringBuilder();
            yaml.AppendLine("mode: rule");
            yaml.AppendLine("log-level: info");
            yaml.AppendLine("find-process-mode: strict");
            yaml.AppendLine("allow-lan: false");
            yaml.AppendLine("ipv6: true");
            yaml.AppendLine("mixed-port: " + mixedPort);
            yaml.AppendLine("external-controller: \"\"");
            yaml.AppendLine("proxy-providers:");
            yaml.AppendLine("  codex-provider:");
            yaml.AppendLine("    type: " + type);
            if (!String.IsNullOrWhiteSpace(url))
            {
                yaml.AppendLine("    url: \"" + EscapeYaml(url) + "\"");
                yaml.AppendLine("    interval: 3600");
                yaml.AppendLine("    proxy: DIRECT");
                yaml.AppendLine("    size-limit: 10485760");
            }
            yaml.AppendLine("    path: \"" + EscapeYaml(path) + "\"");
            yaml.AppendLine("    health-check:");
            yaml.AppendLine("      enable: true");
            yaml.AppendLine("      url: https://www.gstatic.com/generate_204");
            yaml.AppendLine("      interval: 300");
            yaml.AppendLine("      timeout: 5000");
            yaml.AppendLine("      lazy: true");
            yaml.AppendLine("proxy-groups:");
            yaml.AppendLine("  - name: \"Codex Proxy\"");
            yaml.AppendLine("    type: select");
            yaml.AppendLine("    use:");
            yaml.AppendLine("      - codex-provider");
            yaml.AppendLine("    proxies:");
            yaml.AppendLine("      - DIRECT");
            AppendCodexRules(yaml);
            return yaml.ToString();
        }

        internal static void AppendCodexRules(StringBuilder yaml, string entry = "Codex Proxy")
        {
            yaml.AppendLine("rules:");
            yaml.AppendLine("  - IP-CIDR,127.0.0.0/8,DIRECT,no-resolve");
            yaml.AppendLine("  - IP-CIDR,10.0.0.0/8,DIRECT,no-resolve");
            yaml.AppendLine("  - IP-CIDR,172.16.0.0/12,DIRECT,no-resolve");
            yaml.AppendLine("  - IP-CIDR,192.168.0.0/16,DIRECT,no-resolve");
            yaml.AppendLine("  - AND,((PROCESS-NAME,ChatGPT.exe),(GEOSITE,cn)),DIRECT");
            yaml.AppendLine("  - AND,((PROCESS-NAME,codex.exe),(GEOSITE,cn)),DIRECT");
            yaml.AppendLine("  - AND,((PROCESS-NAME,ChatGPT.exe),(GEOIP,CN)),DIRECT");
            yaml.AppendLine("  - AND,((PROCESS-NAME,codex.exe),(GEOIP,CN)),DIRECT");
            yaml.AppendLine("  - PROCESS-NAME,ChatGPT.exe," + entry);
            yaml.AppendLine("  - PROCESS-NAME,codex.exe," + entry);
            yaml.AppendLine("  - MATCH,DIRECT");
        }

        private static string EscapeYaml(string value)
        {
            return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }
}
