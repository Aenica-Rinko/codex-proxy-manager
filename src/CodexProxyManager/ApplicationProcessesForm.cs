// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal sealed class ApplicationProcessesForm : Form
    {
        private readonly string executable, protectedCore;
        private readonly ListView list = new ListView();
        private readonly Label status = new Label();
        private readonly UiButton end = new UiButton();
        private readonly UiButton refreshButton = new UiButton();
        private readonly Timer timer = new Timer();
        private readonly ThemePalette palette = UiTheme.Current;
        private ApplicationProcessScan snapshot;
        private string lastSignature = "";
        private bool pending;

        internal ApplicationProcessesForm(string name, string path, string core)
        {
            executable = path; protectedCore = core;
            Text = "应用进程 · " + name;
            ClientSize = new Size(760, 480);
            MinimumSize = new Size(660, 420);
            StartPosition = FormStartPosition.CenterParent;
            UiTheme.StyleForm(this, palette.IsLight);
            DoubleBuffered = true;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(22, 18, 22, 16), ColumnCount = 1, RowCount = 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            Controls.Add(layout);

            layout.Controls.Add(new Label
            {
                Text = "检测与结束应用进程 · " + name,
                Dock = DockStyle.Fill,
                Font = UiTheme.HeadingFont(14F),
                ForeColor = palette.TextPrimary,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            var notice = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 10), Margin = new Padding(0, 4, 0, 10), AccentStrip = palette.Warning, CornerRadius = 10 };
            notice.ApplyTheme(palette);
            notice.Controls.Add(new Label
            {
                Dock = DockStyle.Fill,
                ForeColor = palette.TextSecondary,
                Font = UiTheme.BodyFont(9.2F, FontStyle.Regular),
                Text = "每 5 秒自动检测当前应用。没有窗口不代表没有后台进程；仅列出完整路径匹配的进程，不显示命令行或窗口标题。\r\n" +
                       "结束操作会强制关闭列表快照中的进程，未保存内容可能丢失，操作后不会自动启动应用。"
            });
            layout.Controls.Add(notice, 0, 1);

            var listCard = new UiCardPanel { Dock = DockStyle.Fill, Padding = new Padding(12), Margin = new Padding(0, 0, 0, 8) };
            listCard.ApplyTheme(palette);
            list.Dock = DockStyle.Fill;
            list.View = View.Details;
            list.FullRowSelect = true;
            list.BorderStyle = BorderStyle.None;
            list.BackColor = palette.Surface;
            list.ForeColor = palette.TextPrimary;
            list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            list.OwnerDraw = true;
            list.Columns.Add("PID", 120);
            list.Columns.Add("窗口状态", 250);
            list.Columns.Add("启动时间（本地）", 310);
            list.Resize += delegate
            {
                if (list.ClientSize.Width > 0)
                    list.Columns[2].Width = Math.Max(180, list.ClientSize.Width - list.Columns[0].Width - list.Columns[1].Width);
            };
            var rowSize = new ImageList { ImageSize = new Size(1, 32) };
            var spacer = new Bitmap(1, 32);
            rowSize.Images.Add(spacer);
            list.SmallImageList = rowSize;
            Disposed += delegate { rowSize.Dispose(); spacer.Dispose(); };
            list.DrawColumnHeader += DrawHeader;
            list.DrawItem += delegate { };
            list.DrawSubItem += DrawSubItem;
            listCard.Controls.Add(list);
            layout.Controls.Add(listCard, 0, 2);

            status.Dock = DockStyle.Fill;
            status.ForeColor = palette.TextSecondary;
            status.Font = UiTheme.BodyFont(9.2F, FontStyle.Regular);
            status.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(status, 0, 3);

            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, 6, 0, 0), Margin = new Padding(0) };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 224));
            var leftActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            end.Text = "结束列出的应用进程…";
            end.Width = 196; end.Height = 36;
            end.Margin = new Padding(0, 2, 0, 0);
            end.Role = UiButtonRole.Danger;
            end.Enabled = false;
            end.ApplyTheme(palette);
            leftActions.Controls.Add(end);

            var rightActions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            var close = new UiButton { Text = "关闭", Width = 96, Height = 36, Role = UiButtonRole.Secondary, DialogResult = DialogResult.Cancel, Margin = new Padding(8, 2, 0, 0) };
            refreshButton.Text = "立即刷新";
            refreshButton.Width = 104; refreshButton.Height = 36;
            refreshButton.Role = UiButtonRole.Secondary;
            refreshButton.Margin = new Padding(0, 2, 0, 0);
            close.ApplyTheme(palette);
            refreshButton.ApplyTheme(palette);
            refreshButton.Click += async delegate { await RefreshProcesses(); };
            rightActions.Controls.Add(close);
            rightActions.Controls.Add(refreshButton);

            actions.Controls.Add(leftActions, 0, 0);
            actions.Controls.Add(rightActions, 1, 0);
            layout.Controls.Add(actions, 0, 4);
            CancelButton = close;

            end.Click += async delegate { await EndReviewed(); };
            timer.Interval = 5000;
            timer.Tick += async delegate { await RefreshProcesses(); };
            Shown += async delegate { timer.Start(); await RefreshProcesses(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (pending) e.Cancel = true; };
        }

        private void DrawHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(list, palette))) e.Graphics.FillRectangle(clear, e.Bounds);
            using (var bg = new SolidBrush(palette.SurfaceElevated)) e.Graphics.FillRectangle(bg, e.Bounds);
            using (var sep = new Pen(palette.Border, 1F)) e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, Font,
                new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 14), e.Bounds.Height),
                palette.TextMuted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        private void DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(list, palette))) e.Graphics.FillRectangle(clear, e.Bounds);
            Color bg = e.Item.Selected ? palette.ListRowSelected : (e.ItemIndex % 2 == 1 ? palette.ListRowAlt : palette.Surface);
            using (var fill = new SolidBrush(bg)) e.Graphics.FillRectangle(fill, e.Bounds);
            using (var sep = new Pen(palette.BorderSubtle, 1F)) e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            Color fg = palette.TextPrimary;
            if (e.ColumnIndex == 1)
                fg = e.SubItem.Text == "检测到主窗口" ? palette.Success : palette.Warning;
            else if (e.ColumnIndex == 2)
                fg = palette.TextSecondary;
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, Font,
                new Rectangle(e.Bounds.X + 10, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 14), e.Bounds.Height),
                fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Stop(); timer.Dispose(); }
            base.Dispose(disposing);
        }

        private static string ComputeSignature(ApplicationProcessScan scan)
        {
            if (scan == null || scan.Processes.Count == 0) return "";
            return String.Join("|", scan.Processes.Select(delegate(ApplicationProcess p)
            { return p.Id + ":" + p.Started + ":" + (p.HasWindow ? "1" : "0"); }).ToArray());
        }

        private async Task RefreshProcesses()
        {
            if (pending) return;
            pending = true; end.Enabled = false; refreshButton.Enabled = false;
            try
            {
                snapshot = await Task.Run(delegate { return ApplicationProcesses.Scan(executable); });
                if (IsDisposed) return;
                string signature = ComputeSignature(snapshot);
                if (signature != lastSignature)
                {
                    lastSignature = signature;
                    int? selectedPid = list.SelectedItems.Count == 1 ? (int?)list.SelectedItems[0].Tag : null;
                    list.BeginUpdate();
                    list.Items.Clear();
                    foreach (var item in snapshot.Processes)
                    {
                        var row = new ListViewItem(new[]
                        {
                            item.Id.ToString(),
                            item.HasWindow ? "检测到主窗口" : "未发现主窗口（后台进程）",
                            new DateTime(item.Started, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
                        });
                        row.Tag = item.Id;
                        list.Items.Add(row);
                        if (selectedPid.HasValue && selectedPid.Value == item.Id) row.Selected = true;
                    }
                    list.EndUpdate();
                }
                status.Text = "已确认 " + snapshot.Processes.Count + " 个进程。" +
                    (snapshot.Unverified > 0 ? "另有 " + snapshot.Unverified + " 个候选无法核实，将跳过，不会结束。" : "");
            }
            catch
            {
                snapshot = null;
                lastSignature = "";
                if (!IsDisposed) { list.Items.Clear(); status.Text = "检测失败，稍后自动重试；未结束任何进程。"; }
            }
            finally
            {
                pending = false;
                if (!IsDisposed)
                {
                    end.Enabled = snapshot != null && snapshot.Processes.Count > 0;
                    refreshButton.Enabled = true;
                }
            }
        }

        private async Task EndReviewed()
        {
            if (pending || snapshot == null || snapshot.Processes.Count == 0) return;
            var reviewed = snapshot.Processes.ToArray();
            pending = true; end.Enabled = false; refreshButton.Enabled = false;
            timer.Stop();
            try
            {
                if (MessageBox.Show(this, "强制结束列表中的 " + reviewed.Length + " 个应用进程？\r\n\r\n未保存内容可能丢失。请先保存工作。\r\n确认后仍会重新核对 PID、启动时间和程序完整路径；新出现的进程不会被追加结束。",
                    "确认结束应用", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                int ended = 0, gone = 0, skipped = 0;
                await Task.Run(delegate
                {
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var item in reviewed)
                    {
                        if (elapsed.ElapsedMilliseconds > 15000) { skipped++; continue; }
                        var result = ApplicationProcesses.Terminate(item, executable, protectedCore);
                        if (result == TerminationResult.Ended) ended++;
                        else if (result == TerminationResult.Gone) gone++;
                        else skipped++;
                    }
                });
                MessageBox.Show(this, "已结束：" + ended + "；已自行退出：" + gone + "；跳过或失败：" + skipped +
                    "。\r\n将重新检测；若有权限不足或自动重启的进程，不会反复强制结束。\r\n列表清空后关闭此窗口，再点击“启动应用并连接”。", "处理结果");
            }
            catch { MessageBox.Show(this, "进程操作未能完成，请重新检测。未提升权限，也不会自动重试结束。", "处理未完成"); }
            finally
            {
                pending = false;
                if (!IsDisposed)
                {
                    end.Enabled = snapshot != null && snapshot.Processes.Count > 0;
                    refreshButton.Enabled = true;
                    timer.Start();
                }
            }
            await RefreshProcesses();
        }
    }
}
