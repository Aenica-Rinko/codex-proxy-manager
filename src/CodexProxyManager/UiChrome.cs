// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexProxyManager
{
    // UI thread owns scheduling and closing. The worker only receives a captured
    // token; the source stays alive until that worker has observed cancellation.
    internal sealed class UiOperation : IDisposable
    {
        private readonly System.Threading.CancellationTokenSource source = new System.Threading.CancellationTokenSource();
        private Task worker;
        internal bool IsClosed { get; private set; }

        internal Task<T> Run<T>(Func<System.Threading.CancellationToken, Task<T>> action)
        {
            if (IsClosed) throw new OperationCanceledException();
            if (worker != null && !worker.IsCompleted) throw new InvalidOperationException("An operation is already running.");
            System.Threading.CancellationToken token = source.Token;
            Task<T> next = Task.Run(delegate { return action(token); });
            worker = next;
            return next;
        }

        public void Dispose()
        {
            if (IsClosed) return;
            IsClosed = true;
            try { source.Cancel(); }
            catch (AggregateException) { } // Closing must still release the source if a callback fails.
            finally
            {
                if (worker == null || worker.IsCompleted) source.Dispose();
                else worker.ContinueWith(delegate { source.Dispose(); }, System.Threading.CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
        }
    }

    internal enum EntryIndicator { Stopped, Available, Attention }

    internal static class BrandIcons
    {
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr icon);

        internal static Icon Create(int size, EntryIndicator? state)
        {
            using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                // This is an independent ARGB bitmap, not a shared WinForms paint buffer.
                graphics.Clear(Color.Transparent);
                BrandEmblem.DrawMark(graphics, new Rectangle(0, 0, size, size), ThemePalette.Light);
                if (state.HasValue)
                {
                    int diameter = Math.Max(6, (int)Math.Round(size * 0.36));
                    int origin = size - diameter - 1;
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var rim = new SolidBrush(Color.FromArgb(21, 37, 68)))
                    using (var dot = new SolidBrush(ColorFor(state.Value, ThemePalette.Dark)))
                    {
                        graphics.FillEllipse(rim, origin, origin, diameter, diameter);
                        graphics.FillEllipse(dot, origin + 1, origin + 1, diameter - 2, diameter - 2);
                    }
                }
                IntPtr raw = bitmap.GetHicon();
                try
                {
                    using (Icon borrowed = Icon.FromHandle(raw))
                        return (Icon)borrowed.Clone();
                }
                finally { DestroyIcon(raw); }
            }
        }

        internal static Color ColorFor(EntryIndicator state, ThemePalette palette)
        {
            return state == EntryIndicator.Available ? palette.Success :
                state == EntryIndicator.Attention ? palette.Warning : palette.TextMuted;
        }

        internal static EntryIndicator ForTray(SessionPhase phase, bool reachable)
        {
            return phase == SessionPhase.Idle ? EntryIndicator.Stopped :
                phase == SessionPhase.Active && reachable ? EntryIndicator.Available : EntryIndicator.Attention;
        }
    }

    // Holds only the current owned clone. NotifyIcon borrows it until replaced/disposed.
    internal sealed class TrayBrand : IDisposable
    {
        private readonly NotifyIcon tray;
        private Icon icon;
        private EntryIndicator? current;

        internal TrayBrand(NotifyIcon tray) { this.tray = tray; }

        internal bool Set(EntryIndicator state)
        {
            if (current == state) return false;
            current = state; // Even a drawing failure must not allocate on every timer tick.
            Icon next = null;
            try
            {
                next = BrandIcons.Create(32, state);
                tray.Icon = next;
            }
            catch
            {
                if (next != null) next.Dispose();
                return false;
            }
            Icon previous = icon;
            icon = next;
            if (previous != null) previous.Dispose();
            return true;
        }

        public void Dispose()
        {
            Icon previous = icon;
            icon = null;
            current = null;
            if (previous == null) return;
            try { tray.Icon = null; }
            finally { previous.Dispose(); }
        }
    }

    internal sealed class UiStatusDot : Control
    {
        private ThemePalette palette = UiTheme.Current;
        private EntryIndicator state;

        internal UiStatusDot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            Size = new Size(12, 12);
            TabStop = false;
        }

        internal void Set(ThemePalette theme, EntryIndicator indicator)
        {
            if (palette == theme && state == indicator) return;
            palette = theme;
            state = indicator;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(this, palette)))
                e.Graphics.FillRectangle(clear, ClientRectangle);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var dot = new SolidBrush(BrandIcons.ColorFor(state, palette)))
                e.Graphics.FillEllipse(dot, 1, 1, Math.Max(1, Width - 2), Math.Max(1, Height - 2));
        }
    }

    internal sealed class TrayHideHint
    {
        private bool shown;

        internal bool Take(CloseReason reason)
        {
            if (shown || reason != CloseReason.UserClosing) return false;
            shown = true;
            return true;
        }
    }

    internal static class TrayFeedback
    {
        // Windows can retain or defer this toast across screenshot-mode changes.
        // Never send raw app/profile/node names or exception text to the shell.
        internal static string PublicText(string message)
        {
            string input = message ?? "";
            if (input.StartsWith("已切换到代理档案", StringComparison.Ordinal)) return "代理档案已切换。";
            if (input.StartsWith("已切换", StringComparison.Ordinal) || input.StartsWith("连续三次", StringComparison.Ordinal))
                return "代理节点已切换。";
            if (input.StartsWith("远程订阅刷新完成", StringComparison.Ordinal)) return "订阅已刷新。";
            if (input == "节点延迟测试完成。" || input == "所选节点延迟测试完成。") return "节点延迟测试已完成。";
            if (input.StartsWith("专用代理已停止", StringComparison.Ordinal)) return "专用代理已停止。";
            if (input.StartsWith("代理已恢复", StringComparison.Ordinal)) return "专用代理已恢复。";
            if (input.EndsWith(" 专用代理已启动。", StringComparison.Ordinal)) return "专用代理已启动。";
            return "后台操作状态已更新；请打开管理器查看。";
        }
    }

    internal sealed class UiListBox : ListBox
    {
        private ThemePalette palette = UiTheme.Current;

        internal UiListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            IntegralHeight = false;
            BorderStyle = BorderStyle.None;
            ItemHeight = Math.Max(34, Font.Height + 14);
            ApplyTheme(palette);
        }

        internal void ApplyTheme(ThemePalette theme)
        {
            palette = theme;
            BackColor = theme.SurfaceInput;
            ForeColor = theme.TextPrimary;
            Invalidate();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ItemHeight = Math.Max(34, Font.Height + 14);
        }

        internal void UpdateHorizontalExtent()
        {
            if (!HorizontalScrollbar) return;
            int width = 0;
            foreach (object item in Items)
                width = Math.Max(width, TextRenderer.MeasureText(GetItemText(item), Font,
                    Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + 20);
            HorizontalExtent = width;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(this, palette)))
                e.Graphics.FillRectangle(clear, e.Bounds);
            bool valid = e.Index >= 0 && e.Index < Items.Count;
            bool selected = valid && (e.State & DrawItemState.Selected) != 0;
            Color fill = selected ? palette.ListRowSelected : valid && e.Index % 2 == 1 ? palette.ListRowAlt : palette.SurfaceInput;
            using (var background = new SolidBrush(fill)) e.Graphics.FillRectangle(background, e.Bounds);
            if (!valid) return;
            if (selected)
                using (var strip = new SolidBrush(palette.Accent))
                    e.Graphics.FillRectangle(strip, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
            var textBounds = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, Math.Max(0, e.Bounds.Width - 18), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, textBounds,
                Enabled ? palette.TextPrimary : palette.TextMuted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            if (selected && (e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.NoFocusRect) == 0)
            {
                Rectangle focus = Rectangle.Inflate(e.Bounds, -4, -2);
                if (focus.Width > 0 && focus.Height > 0)
                    ControlPaint.DrawFocusRectangle(e.Graphics, focus, palette.TextPrimary, fill);
            }
        }
    }

    internal sealed class UiMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly ThemePalette palette;

        internal UiMenuRenderer(ThemePalette palette) : base(new ProfessionalColorTable { UseSystemColors = false })
        {
            this.palette = palette;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(e.ToolStrip, palette)))
                e.Graphics.FillRectangle(clear, e.AffectedBounds);
            using (var fill = new SolidBrush(palette.Surface))
                e.Graphics.FillRectangle(fill, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var outline = new Pen(palette.Border))
                e.Graphics.DrawRectangle(outline, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle bounds = new Rectangle(Point.Empty, e.Item.Size);
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(e.ToolStrip, palette)))
                e.Graphics.FillRectangle(clear, bounds);
            using (var fill = new SolidBrush(e.Item.Selected && e.Item.Enabled ? palette.ListRowSelected : palette.Surface))
                e.Graphics.FillRectangle(fill, bounds);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? palette.TextPrimary : palette.TextMuted;
            base.OnRenderItemText(e);
        }
    }
}
