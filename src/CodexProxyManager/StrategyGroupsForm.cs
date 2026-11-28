// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class StrategyGroupsForm : Form
    {
        private readonly NodeControlService service;
        private readonly UiComboBox groups;
        private readonly ListBox members;
        private readonly Label status;
        private readonly UiButton select;
        private readonly ThemePalette palette = UiTheme.Current;
        private bool pending;

        internal StrategyGroupsForm(NodeControlService service)
        {
            this.service = service;
            Text = "策略组与引用";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(740, 560);
            MinimumSize = new Size(580, 440);
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 18), RowCount = 6, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            Controls.Add(layout);

            layout.Controls.Add(new Label
            {
                Text = "策略组与引用关系",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(14F),
                ForeColor = palette.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            layout.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular),
                Text = "查看组内节点与下级策略组；选择其他策略组查看其引用。修改下级组不会改变入口组；自动策略组由核心管理。"
            }, 0, 1);

            groups = new UiComboBox { Dock = DockStyle.Top, AccessibleName = "策略组", Margin = new Padding(0, 4, 0, 4) };
            groups.ApplyTheme(palette);
            layout.Controls.Add(groups, 0, 2);

            var card = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 4, 0, 10) };
            card.ApplyTheme(palette);
            members = new ListBox
            {
                Dock = DockStyle.Fill,
                HorizontalScrollbar = true,
                BorderStyle = BorderStyle.None,
                BackColor = palette.Surface,
                ForeColor = palette.TextPrimary,
                Font = UiTheme.BodyFont(9.8F, FontStyle.Regular),
                ItemHeight = 26,
                AccessibleName = "组成员及引用"
            };
            card.Controls.Add(members);
            layout.Controls.Add(card, 0, 3);

            var statusCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 8, 14, 8), Margin = new Padding(0, 0, 0, 10), CornerRadius = 10, AccentStrip = palette.Accent };
            statusCard.ApplyTheme(palette);
            status = new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular),
                TextAlign = ContentAlignment.MiddleLeft
            };
            statusCard.Controls.Add(status);
            layout.Controls.Add(statusCard, 0, 4);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
            var close = new UiButton { Text = "关闭", Width = 96, Height = 36, Role = UiButtonRole.Secondary, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 0, 0, 0) };
            select = new UiButton { Text = "将选中成员设为此组出口", Width = 210, Height = 36, Role = UiButtonRole.Primary, Enabled = false, Margin = new Padding(0) };
            close.ApplyTheme(palette);
            select.ApplyTheme(palette);
            actions.Controls.Add(close);
            actions.Controls.Add(select);
            layout.Controls.Add(actions, 0, 5);
            CancelButton = close;

            groups.SelectedIndexChanged += delegate { RenderGroup(); };
            members.SelectedIndexChanged += delegate { UpdateSelection(); };
            members.DoubleClick += delegate
            {
                string target = members.SelectedItem as string;
                foreach (StrategyGroupInfo group in groups.Items)
                    if (group.Name == target) { groups.SelectedItem = group; break; }
            };
            select.Click += async delegate
            {
                var group = groups.SelectedItem as StrategyGroupInfo; string target = members.SelectedItem as string;
                if (pending || group == null || target == null) return;
                pending = true; groups.Enabled = members.Enabled = select.Enabled = false;
                try { await Task.Run(delegate { service.Switch(group.Name, target); }); status.Text = "选择已保存；连接将重新建立。"; }
                catch { status.Text = "切换未完成，请刷新后检查组成员和连接状态。"; }
                finally { pending = false; groups.Enabled = members.Enabled = true; }
                await RefreshGroups(group.Name);
            };
            Shown += async delegate { await RefreshGroups(null); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (pending) e.Cancel = true; };
        }

        private async Task RefreshGroups(string previous)
        {
            pending = true; select.Enabled = false;
            try
            {
                var data = await Task.Run(delegate { return service.ReadGroups(); });
                groups.Items.Clear(); foreach (var group in data) groups.Items.Add(group);
                groups.SelectedItem = data.FirstOrDefault(g => g.Name == previous) ?? data.FirstOrDefault();
                if (data.Count == 0) status.Text = "没有可查看的策略组。";
            }
            catch { status.Text = "读取策略组失败，请关闭后重试。"; }
            finally { pending = false; UpdateSelection(); }
        }

        private void RenderGroup()
        {
            members.Items.Clear(); var group = groups.SelectedItem as StrategyGroupInfo;
            if (group == null) return;
            foreach (string member in group.Members) members.Items.Add(member);
            if (members.Items.Contains(group.Current)) members.SelectedItem = group.Current;
            status.Text = "当前出口：" + (String.IsNullOrEmpty(group.Current) ? "由核心按连接分配" : group.Current) +
                (group.Type == "Selector" ? "\r\n双击组名可查看下级引用；选择成员后可手动切换。" : "\r\n自动组仅查看，按导入的策略与健康检查参数运行。");
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            var group = groups.SelectedItem as StrategyGroupInfo;
            select.Enabled = !pending && group != null && group.Type == "Selector" && members.SelectedItem != null &&
                (string)members.SelectedItem != group.Current;
        }
    }
}
