// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class ImportPreviewForm : Form
    {
        private readonly ThemePalette palette = UiTheme.Current;

        internal ImportPreviewForm(LocalImportPreview preview)
        {
            Text = "本地文件导入 · 确认预览";
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(740, 560);
            ClientSize = new Size(840, 640);
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;
            MinimizeBox = false;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 18), ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 136));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            Controls.Add(layout);

            layout.Controls.Add(new Label
            {
                Text = "本地文件导入 · 校验与预览确认",
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(14F),
                ForeColor = palette.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            string route = preview.Topology == null ? "分享链接 / Base64：由核心提供节点；在概览中选择" : preview.Topology.InitialRoute;
            var summaryCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(16, 10, 16, 10), Margin = new Padding(0, 4, 0, 10), CornerRadius = 10, AccentStrip = palette.Success };
            summaryCard.ApplyTheme(palette);
            summaryCard.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                AutoEllipsis = true,
                ForeColor = palette.TextPrimary,
                Font = UiTheme.BodyFont(9.5F, FontStyle.Regular),
                Text = "识别结果：" + preview.NodeCount + " 个节点 · " + preview.GroupCount + " 个原策略组\r\n" +
                       "管理器入口：" + preview.EntryGroup + "\r\n" +
                       "初始入口成员：" + route + "（仅说明新档案初始顺序，不修改已有档案）"
            });
            layout.Controls.Add(summaryCard, 0, 1);

            var listCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 0, 0, 10) };
            listCard.ApplyTheme(palette);
            var groups = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.None,
                BackColor = palette.Surface,
                ForeColor = palette.TextPrimary,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                ShowItemToolTips = true,
                OwnerDraw = true,
                AccessibleName = "将保留的策略组与成员引用"
            };
            groups.Columns.Add("原策略组", 180);
            groups.Columns.Add("类型", 110);
            groups.Columns.Add("成员引用（按原顺序）", 480);
            groups.Resize += delegate
            {
                if (groups.ClientSize.Width > 0)
                    groups.Columns[2].Width = Math.Max(220, groups.ClientSize.Width - groups.Columns[0].Width - groups.Columns[1].Width);
            };
            var rowSize = new ImageList { ImageSize = new Size(1, 32) };
            var spacer = new Bitmap(1, 32);
            rowSize.Images.Add(spacer);
            groups.SmallImageList = rowSize;
            Disposed += delegate { rowSize.Dispose(); spacer.Dispose(); };
            groups.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(groups, palette))) e.Graphics.FillRectangle(clear, e.Bounds);
                using (var bg = new SolidBrush(palette.SurfaceElevated)) e.Graphics.FillRectangle(bg, e.Bounds);
                using (var sep = new Pen(palette.Border, 1F)) e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, UiTheme.BodyFont(9F, FontStyle.Bold),
                    new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 14), e.Bounds.Height),
                    palette.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };
            groups.DrawItem += delegate { };
            groups.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e)
            {
                using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(groups, palette))) e.Graphics.FillRectangle(clear, e.Bounds);
                Color bg = e.Item.Selected ? palette.ListRowSelected : (e.ItemIndex % 2 == 1 ? palette.ListRowAlt : palette.Surface);
                using (var fill = new SolidBrush(bg)) e.Graphics.FillRectangle(fill, e.Bounds);
                using (var sep = new Pen(palette.BorderSubtle, 1F)) e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                Color fg = e.ColumnIndex == 1 ? palette.Accent : (e.ColumnIndex == 2 ? palette.TextSecondary : palette.TextPrimary);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Font,
                    new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 14), e.Bounds.Height),
                    fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            };

            if (preview.Topology != null)
                foreach (string[] row in preview.Topology.DescribeGroups())
                    groups.Items.Add(new ListViewItem(row) { ToolTipText = row[2] });
            if (preview.GroupCount == 0)
                groups.Items.Add(new ListViewItem(new[] { "无原策略组", "—", "将生成管理器选择入口，节点仍完整导入。" }));
            listCard.Controls.Add(groups);
            layout.Controls.Add(listCard, 0, 2);

            string ignored = preview.Topology == null ? "不适用（节点文本）" :
                String.IsNullOrEmpty(preview.Topology.IgnoredFields) ? "无其他顶层字段" : preview.Topology.IgnoredFields;
            var noteCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 10), Margin = new Padding(0, 0, 0, 10), CornerRadius = 10 };
            noteCard.ApplyTheme(palette);
            noteCard.Controls.Add(new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = palette.Surface,
                ForeColor = palette.TextSecondary,
                BorderStyle = BorderStyle.None,
                Font = UiTheme.BodyFont(9F, FontStyle.Regular),
                Text = "未沿用的源文件顶层设置：" + ignored + "。\r\n" +
                       "仅节点、支持的策略组及其引用进入运行配置；DNS、TUN、端口和分流规则由管理器控制。外部依赖或不支持的组字段会阻止导入，不会静默删除引用。\r\n" +
                       "校验通过只表示核心接受配置，不保证节点联网或隐私安全。自动测试组可能在启动代理后按原策略请求测试地址。\r\n" +
                       "确认后保存本次校验的快照；源文件后续变化不会自动同步。原文件及已有档案不变，取消不会新增档案。"
            });
            layout.Controls.Add(noteCard, 0, 3);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 4, 0, 0) };
            var confirm = new UiButton { Text = "确认导入", Width = 132, Height = 36, DialogResult = DialogResult.OK, Role = UiButtonRole.Primary, Margin = new Padding(8, 0, 0, 0) };
            var cancel = new UiButton { Text = "取消", Width = 100, Height = 36, DialogResult = DialogResult.Cancel, Role = UiButtonRole.Secondary, Margin = new Padding(0) };
            confirm.ApplyTheme(palette);
            cancel.ApplyTheme(palette);
            actions.Controls.Add(confirm);
            actions.Controls.Add(cancel);
            layout.Controls.Add(actions, 0, 4);
            AcceptButton = confirm;
            CancelButton = cancel;
        }
    }
}
