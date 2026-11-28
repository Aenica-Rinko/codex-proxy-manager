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
        private ManagerSettings settings;
        private readonly string settingsPath;
        private readonly ListBox apps = new ListBox();
        private readonly TextBox nameBox = new TextBox();
        private readonly TextBox executableBox = new TextBox();
        private readonly UiComboBox modeBox = new UiComboBox();
        private readonly UiComboBox profileBox = new UiComboBox();
        private readonly UiButton browseButton;
        private readonly Label status;
        private readonly CheckBox webRtcBox = new CheckBox();
        private readonly CheckBox dnsBox = new CheckBox();
        private readonly CheckBox quicBox = new CheckBox();
        private readonly Label privacyStatus;
        private readonly ThemePalette palette = UiTheme.Current;
        private bool changed;

        internal ApplicationManagerForm(string userRoot)
        {
            settingsPath = Path.Combine(userRoot, "settings.json");
            settings = StartupConfiguration.ReadSettings(settingsPath);
            Text = "应用管理 · " + AppInfo.DisplayVersion;
            ClientSize = new Size(920, 690);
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
                Text = "选择兼容应用并绑定独立代理档案；每次运行一个应用会话，Windows 系统代理保持原样。",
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
            var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            leftLayout.Controls.Add(new Label
            {
                Text = "已配置应用",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(11F),
                ForeColor = palette.TextPrimary
            }, 0, 0);

            apps.Dock = DockStyle.Fill;
            apps.BackColor = palette.SurfaceInput;
            apps.ForeColor = palette.TextPrimary;
            apps.BorderStyle = BorderStyle.FixedSingle;
            apps.IntegralHeight = false;
            apps.ItemHeight = 26;
            apps.Margin = new Padding(0, 6, 0, 10);
            leftLayout.Controls.Add(apps, 0, 1);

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
            leftLayout.Controls.Add(leftActions, 0, 2);
            leftCard.Controls.Add(leftLayout);
            body.Controls.Add(leftCard, 0, 0);

            // Right Bento card: Form fields + Privacy options + Actions
            var rightCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 14), Margin = new Padding(0) };
            rightCard.ApplyTheme(palette);
            var rightLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 186));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 134));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rightLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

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
            modeBox.Items.AddRange(new object[] { "Chromium / Electron 应用", "环境变量（应用需自行支持）" });
            fields.Controls.Add(modeBox, 1, 2);
            fields.SetColumnSpan(modeBox, 2);

            fields.Controls.Add(FieldCaption("代理档案"), 0, 3);
            profileBox.Dock = DockStyle.Top;
            profileBox.Margin = new Padding(0, 4, 0, 0);
            profileBox.ApplyTheme(palette);
            profileBox.Items.Add(new ProfileChoice { Name = "跟随当前代理档案" });
            foreach (ProxyProfileDefinition profile in settings.Profiles)
                profileBox.Items.Add(new ProfileChoice { Id = profile.Id, Name = profile.Name });
            fields.Controls.Add(profileBox, 1, 3);
            fields.SetColumnSpan(profileBox, 2);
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
            var cautionNote = new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextMuted,
                Font = UiTheme.BodyFont(8.5F, FontStyle.Regular),
                Text = "WebRTC 限制可能影响语音/视频；DNS 限制可能使内网域名不可用。修改参数后请退出应用再点击“启动 / 恢复”。"
            };
            noteLayout.Controls.Add(privacyStatus, 0, 0);
            noteLayout.Controls.Add(cautionNote, 0, 1);
            noteCard.Controls.Add(noteLayout);
            rightLayout.Controls.Add(noteCard, 0, 2);

            var rightActions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
            var close = MakeButton("关闭", UiButtonRole.Secondary);
            close.Width = 104; close.Height = 36; close.Margin = new Padding(8, 0, 0, 0);
            close.Click += delegate { Close(); };
            var save = MakeButton("保存并设为当前", UiButtonRole.Primary);
            save.Width = 172; save.Height = 36; save.Margin = new Padding(0);
            save.Click += SaveSelection;
            rightActions.Controls.Add(close);
            rightActions.Controls.Add(save);
            rightLayout.Controls.Add(rightActions, 0, 3);
            CancelButton = close;

            rightCard.Controls.Add(rightLayout);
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

        private sealed class ProfileChoice
        {
            internal string Id;
            internal string Name;
            public override string ToString() { return Name; }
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
            modeBox.SelectedIndex = app != null && app.LaunchMode == "environment" ? 1 : 0;
            webRtcBox.Checked = app == null || app.LimitWebRtc != false;
            dnsBox.Checked = app != null && app.RestrictBrowserDns;
            quicBox.Checked = app != null && app.DisableQuic;
            UpdatePrivacyStatus();
            profileBox.SelectedIndex = 0;
            for (int i = 1; i < profileBox.Items.Count; i++)
                if (app != null && ((ProfileChoice)profileBox.Items[i]).Id == app.ProfileId) profileBox.SelectedIndex = i;
            status.Text = app != null && app.Id == settings.ActiveApplicationId ? "当前应用：" + app.Name : "";
        }

        private void SaveSelection(object sender, EventArgs e)
        {
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
            string before = serializer.Serialize(settings);
            try
            {
                ManagedApplication previous = apps.SelectedItem as ManagedApplication;
                var app = new ManagedApplication
                {
                    Id = previous == null ? "app-" + Guid.NewGuid().ToString("N") : previous.Id,
                    Name = nameBox.Text.Trim(),
                    Executable = previous != null && previous.Id == "codex" ? null : executableBox.Text.Trim(),
                    LaunchMode = modeBox.SelectedIndex == 0 ? "chromium" : "environment",
                    ProfileId = ((ProfileChoice)profileBox.SelectedItem).Id,
                    LimitWebRtc = webRtcBox.Checked,
                    RestrictBrowserDns = dnsBox.Checked,
                    DisableQuic = quicBox.Checked
                };
                ApplicationConfiguration.Validate(app);
                if (previous == null) settings.Applications.Add(app);
                else settings.Applications[settings.Applications.IndexOf(previous)] = app;
                settings.ActiveApplicationId = app.Id;
                StartupConfiguration.WriteSettings(settingsPath, settings);
                changed = true;
                Close();
            }
            catch
            {
                settings = serializer.Deserialize<ManagerSettings>(before);
                RefreshList(settings.ActiveApplicationId);
                status.Text = "应用配置未保存，已恢复原列表。请检查输入和目录权限。";
            }
        }

        private void DeleteSelection(object sender, EventArgs e)
        {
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
            bool supported = modeBox.SelectedIndex == 0;
            webRtcBox.Enabled = dnsBox.Enabled = quicBox.Enabled = supported;
            if (privacyStatus == null) return;
            privacyStatus.Text = PrivacyProtection.Describe(new ManagedApplication
            {
                LaunchMode = supported ? "chromium" : "environment",
                LimitWebRtc = webRtcBox.Checked,
                RestrictBrowserDns = dnsBox.Checked,
                DisableQuic = quicBox.Checked
            });
        }
    }
}
