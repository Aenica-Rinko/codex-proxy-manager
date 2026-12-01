// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class ApplicationManagerForm : Form
    {
        private const int FieldsHeight = 571;
        private ManagerSettings settings;
        private readonly string settingsPath;
        private readonly ListBox apps = new UiListBox();
        private readonly TextBox nameBox = new TextBox();
        private readonly TextBox executableBox = new TextBox();
        private readonly UiComboBox modeBox = new UiComboBox();
        private readonly UiComboBox workModeBox = new UiComboBox();
        private readonly CheckBox enabledBox = new CheckBox();
        private readonly UiButton browseButton;
        private readonly Label status;
        private readonly CheckBox webRtcBox = new CheckBox();
        private readonly CheckBox dnsBox = new CheckBox();
        private readonly CheckBox quicBox = new CheckBox();
        private readonly CheckBox includeDirectoryBox = new CheckBox();
        private readonly TextBox extraProcessNamesBox = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical,
            MaxLength = ApplicationConfiguration.ExtraProcessTextLimit };
        private readonly Label privacyStatus;
        private readonly Label privacyCaution;
        private readonly Func<bool> screenshotPrivacy;
        private readonly TextBox inAppEndpoint = new TextBox { ReadOnly = true, AccessibleName = "本地 SOCKS5 / HTTP 入口" };
        private readonly Label inAppFeedback = new Label { Dock = DockStyle.Fill };
        private readonly UiButton copyInAppEndpoint;
        private readonly UiCardPanel inAppGuide;
        private readonly RowStyle inAppGuideRow;
        private readonly TableLayoutPanel rightLayout;
        private readonly ThemePalette palette = UiTheme.Current;
        private bool changed;

        internal ApplicationManagerForm(string userRoot) : this(userRoot, delegate { return false; }) { }

        internal ApplicationManagerForm(string userRoot, Func<bool> screenshotPrivacy)
        {
            this.screenshotPrivacy = screenshotPrivacy;
            settingsPath = Path.Combine(userRoot, "settings.json");
            settings = StartupConfiguration.ReadSettings(settingsPath);
            Text = "应用管理 · " + AppInfo.DisplayVersion;
            ClientSize = new Size(920, 810);
            MinimumSize = new Size(840, 650);
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(24, 20, 24, 16),
                ColumnCount = 1,
                RowCount = 3
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            Controls.Add(root);

            var header = new Panel { Dock = DockStyle.Fill };
            header.Controls.Add(new Label
            {
                Text = "应用管理与代理绑定",
                AutoSize = true,
                Font = UiTheme.HeadingFont(18F),
                ForeColor = palette.TextPrimary
            });
            header.Controls.Add(new Label
            {
                Text = "启用的应用共享当前代理档案。应用隔离不修改 Windows 代理；系统代理须手动选择。",
                AutoSize = true,
                Location = new Point(2, 40),
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular),
                ForeColor = palette.TextSecondary
            });
            root.Controls.Add(header, 0, 0);

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 6, 0, 6) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 268));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.Controls.Add(body, 0, 1);

            // Left Bento card: Application list
            var leftCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0, 0, 12, 0) };
            leftCard.ApplyTheme(palette);
            var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            leftLayout.Controls.Add(FieldCaption("代理工作模式"), 0, 0);
            workModeBox.ApplyTheme(palette);
            workModeBox.Dock = DockStyle.Top;
            workModeBox.Items.AddRange(new object[] { "应用隔离（默认）", "Windows 系统代理" });
            workModeBox.SelectedIndex = settings.ProxyMode == ApplicationConfiguration.SystemProxy ? 1 : 0;
            leftLayout.Controls.Add(workModeBox, 0, 1);
            var modeHelp = FieldCaption("系统代理模式在启动时临时接管 Windows 代理。只影响遵循系统设置的应用。");
            modeHelp.Font = UiTheme.BodyFont(8.5F, FontStyle.Regular);
            leftLayout.Controls.Add(modeHelp, 0, 2);
            var saveMode = MakeButton("保存工作模式", UiButtonRole.Secondary);
            saveMode.Dock = DockStyle.Fill;
            saveMode.Margin = new Padding(0, 2, 0, 7);
            saveMode.Click += SaveWorkMode;
            leftLayout.Controls.Add(saveMode, 0, 3);
            leftLayout.Controls.Add(new Label
            {
                Text = "已配置应用",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(11F),
                ForeColor = palette.TextPrimary
            }, 0, 4);

            apps.Dock = DockStyle.Fill;
            apps.FormattingEnabled = true;
            apps.Format += delegate(object sender, ListControlConvertEventArgs e)
            {
                var app = e.ListItem as ManagedApplication;
                if (app != null) e.Value = (app.Enabled == true ? "已启用 · " : "未启用 · ") + app.Name;
            };
            ((UiListBox)apps).ApplyTheme(palette);
            apps.Margin = new Padding(0, 6, 0, 10);
            leftLayout.Controls.Add(apps, 0, 5);

            var leftActions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            leftActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            leftActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var newButton = MakeButton("添加应用", UiButtonRole.Secondary);
            newButton.Dock = DockStyle.Fill;
            newButton.Margin = new Padding(0, 4, 4, 4);
            var deleteButton = MakeButton("移除应用", UiButtonRole.Danger);
            deleteButton.Dock = DockStyle.Fill;
            deleteButton.Margin = new Padding(4, 4, 0, 4);
            newButton.Click += delegate { apps.ClearSelected(); LoadSelection(); nameBox.Focus(); };
            deleteButton.Click += DeleteSelection;
            leftActions.Controls.Add(newButton, 0, 0);
            leftActions.Controls.Add(deleteButton, 1, 0);
            leftLayout.Controls.Add(leftActions, 0, 6);
            leftCard.Controls.Add(leftLayout);
            body.Controls.Add(leftCard, 0, 0);

            // Right Bento card: Form fields + Privacy options + Actions
            var rightCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 14), Margin = new Padding(0) };
            rightCard.ApplyTheme(palette);
            var rightBody = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            rightBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rightBody.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            var rightScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = palette.Surface };
            rightScroll.Margin = new Padding(0);
            rightLayout = new TableLayoutPanel { Dock = DockStyle.Top, Height = FieldsHeight, ColumnCount = 1, RowCount = 5 };
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 186));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 134));
            inAppGuideRow = new RowStyle(SizeType.Absolute, 0);
            rightLayout.RowStyles.Add(inAppGuideRow);
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 136));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 4, Margin = new Padding(0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
            for (int i = 0; i < 4; i++) fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            fields.Controls.Add(FieldCaption("应用名称"), 0, 0);
            StyleInput(nameBox);
            fields.Controls.Add(nameBox, 1, 0);
            fields.SetColumnSpan(nameBox, 2);

            fields.Controls.Add(FieldCaption("程序路径"), 0, 1);
            StyleInput(executableBox);
            fields.Controls.Add(executableBox, 1, 1);
            browseButton = MakeButton("浏览…", UiButtonRole.Secondary);
            browseButton.Dock = DockStyle.Top;
            browseButton.Height = 32;
            browseButton.Margin = new Padding(8, 4, 0, 0);
            browseButton.Click += delegate
            {
                using (var picker = new OpenFileDialog { Filter = "应用程序 (*.exe)|*.exe", CheckFileExists = true })
                    if (picker.ShowDialog(this) == DialogResult.OK)
                    {
                        executableBox.Text = picker.FileName;
                        if (String.IsNullOrWhiteSpace(nameBox.Text)) nameBox.Text = Path.GetFileNameWithoutExtension(picker.FileName);
                    }
            };
            fields.Controls.Add(browseButton, 2, 1);

            fields.Controls.Add(FieldCaption("启动方式"), 0, 2);
            modeBox.Dock = DockStyle.Top;
            modeBox.Margin = new Padding(0, 4, 0, 0);
            modeBox.ApplyTheme(palette);
            modeBox.Items.AddRange(new object[] { "Chromium / Electron 应用", "环境变量（应用需自行支持）", "应用内置代理（Telegram 等原生客户端）" });
            fields.Controls.Add(modeBox, 1, 2);
            fields.SetColumnSpan(modeBox, 2);

            fields.Controls.Add(FieldCaption("应用隔离"), 0, 3);
            StyleCheck(enabledBox, "在应用隔离模式中启用此应用");
            fields.Controls.Add(enabledBox, 1, 3);
            fields.SetColumnSpan(enabledBox, 2);
            rightLayout.Controls.Add(fields, 0, 0);

            var privacyGroup = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0, 4, 0, 4) };
            privacyGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            privacyGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            privacyGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            privacyGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            privacyGroup.Controls.Add(new Label
            {
                Text = "隐私保护 · 仅对支持相应参数的应用生效",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(10F),
                ForeColor = palette.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);
            StyleCheck(webRtcBox, "请求限制 WebRTC 非代理 UDP（默认开启）");
            StyleCheck(dnsBox, "限制浏览器本机 DNS 解析（可选）");
            StyleCheck(quicBox, "关闭 QUIC / HTTP3（可选）");
            privacyGroup.Controls.Add(webRtcBox, 0, 1);
            privacyGroup.Controls.Add(dnsBox, 0, 2);
            privacyGroup.Controls.Add(quicBox, 0, 3);
            rightLayout.Controls.Add(privacyGroup, 0, 1);

            inAppGuide = new UiCardPanel { Dock = DockStyle.Fill, Visible = false, Padding = new Padding(12, 8, 12, 6),
                Margin = new Padding(0, 0, 0, 8), Elevated = true, CornerRadius = 9 };
            inAppGuide.ApplyTheme(palette);
            var guideLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Margin = new Padding(0) };
            guideLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            guideLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            guideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            guideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            guideLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            guideLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var guideTitle = FieldCaption("应用内置代理 · SOCKS5 / HTTP");
            guideTitle.Font = UiTheme.HeadingFont(10F);
            guideLayout.Controls.Add(guideTitle, 0, 0);
            guideLayout.SetColumnSpan(guideTitle, 2);
            var guideHelp = FieldCaption("在目标应用内一次性配置下方入口。例如 Telegram：设置 → 高级 → 连接类型 → 自定义代理 → SOCKS5。配置后，已运行的应用无需重启即可开启代理。");
            guideHelp.Font = UiTheme.BodyFont(8.5F, FontStyle.Regular);
            guideLayout.Controls.Add(guideHelp, 0, 1);
            guideLayout.SetColumnSpan(guideHelp, 2);
            StyleInput(inAppEndpoint);
            guideLayout.Controls.Add(inAppEndpoint, 0, 2);
            copyInAppEndpoint = MakeButton("复制本地入口", UiButtonRole.Secondary);
            copyInAppEndpoint.Dock = DockStyle.Fill;
            copyInAppEndpoint.Margin = new Padding(8, 0, 0, 2);
            copyInAppEndpoint.Click += delegate
            {
                if (screenshotPrivacy() || SelectedLaunchMode() != ApplicationConfiguration.InAppMode || inAppEndpoint.TextLength == 0) return;
                try { Clipboard.SetText(inAppEndpoint.Text); inAppFeedback.Text = "已复制本地入口。"; }
                catch (System.Runtime.InteropServices.ExternalException) { inAppFeedback.Text = "剪贴板不可用，请手动复制上方入口。"; }
            };
            guideLayout.Controls.Add(copyInAppEndpoint, 1, 2);
            inAppFeedback.ForeColor = palette.TextSecondary;
            inAppFeedback.Font = UiTheme.BodyFont(8.5F, FontStyle.Regular);
            inAppFeedback.AccessibleName = "本地入口状态";
            guideLayout.Controls.Add(inAppFeedback, 0, 3);
            guideLayout.SetColumnSpan(inAppFeedback, 2);
            inAppGuide.Controls.Add(guideLayout);
            rightLayout.Controls.Add(inAppGuide, 0, 2);

            var scopeGroup = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = new Padding(0, 2, 0, 4) };
            scopeGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            scopeGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
            scopeGroup.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            scopeGroup.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            StyleCheck(includeDirectoryBox, "允许同安装目录子进程共享代理");
            scopeGroup.Controls.Add(includeDirectoryBox, 0, 0);
            scopeGroup.Controls.Add(FieldCaption("附加子进程名（可选）"), 0, 1);
            StyleInput(extraProcessNamesBox);
            extraProcessNamesBox.AccessibleName = "附加子进程名（可选）";
            extraProcessNamesBox.Dock = DockStyle.Fill;
            extraProcessNamesBox.Margin = new Padding(0, 0, 0, 3);
            scopeGroup.Controls.Add(extraProcessNamesBox, 0, 2);
            var scopeNote = FieldCaption("适用于 Antigravity / VS Code / Cursor。仅限独立安装目录树；最多 16 个名称，用逗号或换行分隔，例如 language_server.exe。");
            scopeNote.Font = UiTheme.BodyFont(8.5F, FontStyle.Regular);
            scopeGroup.Controls.Add(scopeNote, 0, 3);
            rightLayout.Controls.Add(scopeGroup, 0, 3);

            var noteCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 8), Margin = new Padding(0, 4, 0, 8), Elevated = true, CornerRadius = 9 };
            noteCard.ApplyTheme(palette);
            var noteLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            noteLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
            noteLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
            privacyStatus = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextPrimary,
                Font = UiTheme.BodyFont(8.8F, FontStyle.Regular)
            };
            privacyCaution = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(8.5F, FontStyle.Regular),
                Text = "WebRTC 限制可能影响语音/视频；DNS 限制可能使内网域名不可用。修改参数后请退出应用再点击“启动 / 恢复”。"
            };
            noteLayout.Controls.Add(privacyStatus, 0, 0);
            noteLayout.Controls.Add(privacyCaution, 0, 1);
            noteCard.Controls.Add(noteLayout);
            rightLayout.Controls.Add(noteCard, 0, 4);

            var rightActions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
            var close = MakeButton("关闭", UiButtonRole.Secondary);
            close.Width = 104; close.Height = 36; close.Margin = new Padding(8, 0, 0, 0);
            close.Click += delegate { Close(); };
            var save = MakeButton("保存并设为当前", UiButtonRole.Primary);
            save.Width = 172; save.Height = 36; save.Margin = new Padding(0);
            save.Click += SaveSelection;
            rightActions.Controls.Add(close);
            rightActions.Controls.Add(save);
            rightBody.Controls.Add(rightActions, 0, 1);
            CancelButton = close;

            rightScroll.Controls.Add(rightLayout);
            rightBody.Controls.Add(rightScroll, 0, 0);
            rightCard.Controls.Add(rightBody);
            body.Controls.Add(rightCard, 1, 0);

            status = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft
            };
            root.Controls.Add(status, 0, 2);

            FormClosing += delegate { DialogResult = changed ? DialogResult.OK : DialogResult.Cancel; };
            apps.SelectedIndexChanged += delegate { LoadSelection(); };
            modeBox.SelectedIndexChanged += delegate { UpdatePrivacyStatus(); };
            webRtcBox.CheckedChanged += delegate { UpdatePrivacyStatus(); };
            dnsBox.CheckedChanged += delegate { UpdatePrivacyStatus(); };
            quicBox.CheckedChanged += delegate { UpdatePrivacyStatus(); };
            RefreshList(settings.ActiveApplicationId);
        }

        private Label FieldCaption(string text)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                ForeColor = palette.TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        private void StyleInput(TextBox box)
        {
            box.Dock = DockStyle.Top;
            box.Margin = new Padding(0, 6, 0, 0);
            box.BackColor = palette.SurfaceInput;
            box.ForeColor = palette.TextPrimary;
            box.BorderStyle = BorderStyle.FixedSingle;
        }

        private void StyleCheck(CheckBox box, string text)
        {
            box.Text = text;
            box.Dock = DockStyle.Fill;
            box.ForeColor = palette.TextPrimary;
        }

        private UiButton MakeButton(string text, UiButtonRole role)
        {
            var button = new UiButton { Text = text, Height = 36, Role = role };
            button.ApplyTheme(palette);
            return button;
        }

        private void RefreshList(string id)
        {
            apps.Items.Clear();
            foreach (ManagedApplication app in settings.Applications)
            {
                int index = apps.Items.Add(app);
                if (app.Id == id) apps.SelectedIndex = index;
            }
        }

        private void LoadSelection()
        {
            ManagedApplication app = apps.SelectedItem as ManagedApplication;
            bool codex = app != null && app.Id == "codex";
            nameBox.Text = app == null ? "" : app.Name;
            executableBox.Text = codex ? "自动定位已安装的 Codex" : app == null ? "" : app.Executable;
            nameBox.ReadOnly = codex;
            executableBox.ReadOnly = codex;
            browseButton.Enabled = !codex;
            modeBox.Enabled = !codex;
            enabledBox.Checked = app != null && app.Enabled == true;
            modeBox.SelectedIndex = ApplicationConfiguration.UsesInAppProxy(app) ? 2 : app != null && app.LaunchMode == "environment" ? 1 : 0;
            webRtcBox.Checked = app == null || app.LimitWebRtc != false;
            dnsBox.Checked = app != null && app.RestrictBrowserDns;
            quicBox.Checked = app != null && app.DisableQuic;
            includeDirectoryBox.Enabled = extraProcessNamesBox.Enabled = !codex;
            includeDirectoryBox.Checked = !codex && app != null && app.IncludeAppDirectoryChildren;
            extraProcessNamesBox.Text = !codex && app != null && app.ExtraProcessNames != null ?
                String.Join(Environment.NewLine, app.ExtraProcessNames) : "";
            UpdatePrivacyStatus();
            status.Text = app != null && app.Id == settings.ActiveApplicationId ? "当前应用：" + app.Name : "";
        }

        private void SaveSelection(object sender, EventArgs e)
        {
            if (screenshotPrivacy()) return;
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            string before = serializer.Serialize(settings);
            try
            {
                ManagedApplication previous = apps.SelectedItem as ManagedApplication;
                bool codex = previous != null && previous.Id == "codex";
                var app = new ManagedApplication
                {
                    Id = previous == null ? "app-" + Guid.NewGuid().ToString("N") : previous.Id,
                    Name = nameBox.Text.Trim(),
                    Executable = previous != null && previous.Id == "codex" ? null : executableBox.Text.Trim(),
                    LaunchMode = SelectedLaunchMode(),
                    ProfileId = previous == null ? null : previous.ProfileId,
                    Enabled = enabledBox.Checked,
                    LimitWebRtc = webRtcBox.Checked,
                    RestrictBrowserDns = dnsBox.Checked,
                    DisableQuic = quicBox.Checked,
                    IncludeAppDirectoryChildren = !codex && includeDirectoryBox.Checked,
                    ExtraProcessNames = !codex ? ApplicationConfiguration.ParseExtraProcessNames(extraProcessNamesBox.Text) : null
                };
                ApplicationConfiguration.Validate(app);
                if (previous == null) settings.Applications.Add(app);
                else settings.Applications[settings.Applications.IndexOf(previous)] = app;
                settings.ActiveApplicationId = app.Id;
                StartupConfiguration.WriteSettings(settingsPath, settings);
                changed = true;
                Close();
            }
            catch (ApplicationScopeException ex) { status.Text = ex.Message; } // Validation ran before mutating settings.
            catch
            {
                settings = serializer.Deserialize<ManagerSettings>(before);
                RefreshList(settings.ActiveApplicationId);
                status.Text = "应用配置未保存，已恢复原列表。请检查输入和目录权限。";
            }
        }

        private void SaveWorkMode(object sender, EventArgs e)
        {
            if (screenshotPrivacy()) return;
            string selected = workModeBox.SelectedIndex == 1 ? ApplicationConfiguration.SystemProxy : ApplicationConfiguration.AppIsolation;
            if (selected == settings.ProxyMode) { status.Text = "已经是当前工作模式。"; return; }
            if (selected == ApplicationConfiguration.SystemProxy &&
                MessageBox.Show(this, "启动后会接管 Windows 系统代理，遵循系统代理的其他软件也可能受影响。确定保存？",
                    "切换工作模式", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            string previous = settings.ProxyMode;
            try
            {
                settings.ProxyMode = selected;
                StartupConfiguration.WriteSettings(settingsPath, settings);
                changed = true;
                Close();
            }
            catch { settings.ProxyMode = previous; status.Text = "未保存工作模式，请检查目录权限。"; }
        }

        private void DeleteSelection(object sender, EventArgs e)
        {
            if (screenshotPrivacy()) return;
            ManagedApplication app = apps.SelectedItem as ManagedApplication;
            if (app == null) return;
            if (app.Id == "codex") { status.Text = "Codex 是内置默认应用，不能移除。"; return; }
            if (MessageBox.Show(this, "移除“" + app.Name + "”的启动配置？应用程序及代理档案会保留。", "移除应用",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            string before = serializer.Serialize(settings);
            try
            {
                settings.Applications.Remove(app);
                StartupConfiguration.WriteSettings(settingsPath, settings);
                changed = true;
                RefreshList(settings.ActiveApplicationId);
            }
            catch
            {
                settings = serializer.Deserialize<ManagerSettings>(before);
                RefreshList(settings.ActiveApplicationId);
                status.Text = "应用配置未保存，已恢复原列表。请检查目录权限。";
            }
        }

        private void UpdatePrivacyStatus()
        {
            string mode = SelectedLaunchMode();
            bool supported = mode == "chromium";
            webRtcBox.Enabled = dnsBox.Enabled = quicBox.Enabled = supported;
            privacyCaution.Visible = supported;
            privacyStatus.Text = PrivacyProtection.Describe(new ManagedApplication
            {
                LaunchMode = mode,
                LimitWebRtc = webRtcBox.Checked,
                RestrictBrowserDns = dnsBox.Checked,
                DisableQuic = quicBox.Checked
            });
            RefreshInAppGuide();
        }

        private string SelectedLaunchMode()
        {
            return modeBox.SelectedIndex == 2 ? ApplicationConfiguration.InAppMode :
                modeBox.SelectedIndex == 1 ? "environment" : "chromium";
        }

        internal void RefreshInAppGuide()
        {
            bool show = SelectedLaunchMode() == ApplicationConfiguration.InAppMode;
            bool hidden = screenshotPrivacy();
            int port = settings.MixedPort;
            string endpoint = show && !hidden && port >= 1024 && port <= 65535 ? "127.0.0.1:" + port : "";
            inAppEndpoint.Text = endpoint;
            inAppEndpoint.Visible = copyInAppEndpoint.Visible = endpoint.Length != 0;
            copyInAppEndpoint.Enabled = endpoint.Length != 0;
            inAppFeedback.Text = hidden ? "截图隐私模式下已隐藏本地入口。" :
                endpoint.Length == 0 && show ? "未读取到有效的本地入口。" : "";
            int height = show ? 150 : 0;
            if (inAppGuideRow.Height != height)
            {
                rightLayout.SuspendLayout();
                inAppGuide.Visible = show;
                inAppGuideRow.Height = height;
                rightLayout.Height = FieldsHeight + height;
                rightLayout.ResumeLayout(true);
            }
        }
    }
}
