// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class PanelTheme
    {
        internal bool Light;
        internal ThemePalette Palette { get { return UiTheme.For(Light); } }

        internal void Apply(Control root)
        {
            UiTheme.IsLight = Light;
            UiTheme.ApplyTree(root, Palette);
        }
    }

    internal sealed class ThemePreference
    {
        private readonly string path;
        internal ThemePreference(string userRoot) { path = StartupConfiguration.ResolveUserPath(userRoot, "ui-theme.txt"); }
        internal bool Read()
        {
            if (!PrivacyLog.SafePath(path)) throw new IOException();
            if (!File.Exists(path)) return false;
            if (new FileInfo(path).Length > 16) throw new InvalidDataException();
            string value = File.ReadAllText(path).Trim();
            if (value != "light" && value != "dark") throw new InvalidDataException();
            return value == "light";
        }
        internal void Save(bool light)
        {
            Read(); // Do not overwrite a corrupt or linked preference file.
            string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var writer = new StreamWriter(new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
                    writer.Write(light ? "light" : "dark");
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary) && PrivacyLog.SafePath(temporary)) File.Delete(temporary); }
        }
    }

    internal sealed class UiPreferences
    {
        public string mode { get; set; }
        public string preset { get; set; }
        public string density { get; set; }
        public string nodeView { get; set; }
        internal static UiPreferences Default()
        { return new UiPreferences { mode = "system", preset = "obsidian", density = "comfortable", nodeView = "list" }; }
        internal void Validate()
        {
            if ((mode != "system" && mode != "light" && mode != "dark") ||
                (preset != "obsidian" && preset != "emerald" && preset != "nordic" && preset != "paper") ||
                (density != "comfortable" && density != "compact") || (nodeView != "cards" && nodeView != "list"))
                throw new InvalidDataException("外观偏好无效。");
        }
    }

    internal sealed class UiPreferencesStore
    {
        private readonly string root, path;
        internal UiPreferencesStore(string root)
        { this.root = root; path = Path.Combine(root, "ui-preferences.json"); }
        internal UiPreferences Read()
        {
            if (!PrivacyLog.SafePath(path)) throw new InvalidDataException();
            FileStream input;
            try { input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch (FileNotFoundException) { return FromLegacy(); }
            catch (DirectoryNotFoundException) { return FromLegacy(); }
            using (input)
            {
                byte[] bytes = new byte[4097];
                int length = 0, read;
                while (length < bytes.Length && (read = input.Read(bytes, length, bytes.Length - length)) > 0) length += read;
                if (length > 4096) throw new InvalidDataException();
                string json = new UTF8Encoding(false, true).GetString(bytes, 0, length).TrimStart('\uFEFF');
                var codec = new JavaScriptSerializer { MaxJsonLength = 4096, RecursionLimit = 4 };
                var fields = codec.DeserializeObject(json) as Dictionary<string, object>;
                if (fields == null || fields.Count != 4 || !fields.ContainsKey("mode") ||
                    !fields.ContainsKey("preset") || !fields.ContainsKey("density") || !fields.ContainsKey("nodeView"))
                    throw new InvalidDataException();
                var value = codec.Deserialize<UiPreferences>(json);
                value.Validate();
                return value;
            }
        }
        private UiPreferences FromLegacy()
        {
            var value = UiPreferences.Default();
            string legacy = Path.Combine(root, "ui-theme.txt");
            if (!PrivacyLog.SafePath(legacy)) throw new InvalidDataException();
            if (File.Exists(legacy)) value.mode = new ThemePreference(root).Read() ? "light" : "dark";
            return value;
        }
        internal void Save(UiPreferences value)
        {
            value.Validate();
            Read(); // Fail closed on linked, corrupt or oversized files.
            Directory.CreateDirectory(root);
            string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(new JavaScriptSerializer().Serialize(value));
                Read();
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            }
            finally { if (PrivacyLog.SafePath(temporary) && File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    internal enum SessionEvent { Started, Resumed, Stopped, NodeChanged, ProfileChanged, ProvidersUpdated, Failed, ThemeNotSaved }

    internal sealed class SessionHistory
    {
        private readonly Queue<string> entries = new Queue<string>();
        internal void Add(SessionEvent kind)
        {
            string message;
            switch (kind)
            {
                case SessionEvent.Started: message = "代理会话已启动；实际网站与隐私效果未验证。"; break;
                case SessionEvent.Resumed: message = "代理会话已恢复，未重启应用。"; break;
                case SessionEvent.Stopped: message = "代理会话已停止，应用未关闭。"; break;
                case SessionEvent.NodeChanged: message = "节点选择已更新；已有请求可能需要重连。"; break;
                case SessionEvent.ProfileChanged: message = "当前代理档案已更新。"; break;
                case SessionEvent.ProvidersUpdated: message = "远程订阅刷新完成。"; break;
                case SessionEvent.ThemeNotSaved: message = "主题偏好无法保存；请检查用户目录权限或偏好文件。"; break;
                default: message = "操作失败；请使用连接诊断。私人详情不记录。"; break;
            }
            if (entries.Count >= 100) entries.Dequeue();
            entries.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "  " + message);
        }
        internal string[] Snapshot() { var result = entries.ToArray(); Array.Reverse(result); return result; }
        internal void Clear() { entries.Clear(); }
    }

    internal sealed class SessionHistoryForm : Form
    {
        internal SessionHistoryForm(SessionHistory history, bool light)
        {
            ThemePalette palette = UiTheme.For(light);
            Text = "本次会话记录";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 480);
            MinimumSize = new Size(620, 380);
            UiTheme.StyleForm(this, light);
            DoubleBuffered = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 18), ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            Controls.Add(layout);

            layout.Controls.Add(new Label
            {
                Text = "本次会话记录",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(15F),
                ForeColor = palette.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            layout.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular),
                Text = "最近 100 条 · 仅内存保存，退出后清空；不含节点、地址或凭据。\r\n此窗口是打开时的快照，不代表目标网站连通性。"
            }, 0, 1);

            var card = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 4, 0, 12) };
            card.ApplyTheme(palette);
            var list = new UiListBox
            {
                Dock = DockStyle.Fill,
                HorizontalScrollbar = true,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular)
            };
            list.ApplyTheme(palette);
            Action reload = delegate
            {
                list.Items.Clear();
                list.Items.AddRange(history.Snapshot());
                if (list.Items.Count == 0) list.Items.Add("本次运行暂无事件。");
                list.UpdateHorizontalExtent();
            };
            reload();
            card.Controls.Add(list);
            layout.Controls.Add(card, 0, 2);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 6, 0, 0) };
            var close = new UiButton { Text = "关闭", Width = 104, Height = 36, DialogResult = DialogResult.Cancel, Role = UiButtonRole.Primary, Margin = new Padding(8, 0, 0, 0) };
            var clear = new UiButton { Text = "清空记录", Width = 116, Height = 36, Role = UiButtonRole.Secondary, Margin = new Padding(0) };
            close.ApplyTheme(palette);
            clear.ApplyTheme(palette);
            clear.Click += delegate { history.Clear(); reload(); };
            actions.Controls.Add(close);
            actions.Controls.Add(clear);
            layout.Controls.Add(actions, 0, 3);
            CancelButton = close;
        }
    }
}
