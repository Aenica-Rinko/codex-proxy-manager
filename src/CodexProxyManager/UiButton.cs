// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CodexProxyManager
{
    // Native button behavior/accessibility with tactile rounded painting inspired by Uiverse & Aceternity UI.
    internal sealed class UiButton : Button
    {
        private bool hover;
        private bool pressed;
        private ThemePalette palette = UiTheme.Current;
        internal bool LightTheme;
        internal UiButtonRole Role = UiButtonRole.Secondary;
        internal bool ActiveNav;
        internal int CornerRadius = 8;

        internal UiButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        internal void ApplyTheme(ThemePalette target)
        {
            palette = target ?? UiTheme.Current;
            LightTheme = palette.IsLight;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Fully cleared in OnPaint using the resolved opaque host color to prevent
            // WinForms shared double-buffer ghosting across controls.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ThemePalette theme = LightTheme ? ThemePalette.Light : ThemePalette.Dark;
            Graphics g = e.Graphics;
            Color hostBg = UiTheme.ResolveHostBackColor(this, theme);
            using (var clear = new SolidBrush(hostBg))
                g.FillRectangle(clear, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color bg, border, text;
            bool gradientFill = false;
            Color gradTop = Color.Empty, gradBottom = Color.Empty;

            if (!Enabled)
            {
                bg = Role == UiButtonRole.Nav || Role == UiButtonRole.Ghost ? Color.Transparent : theme.ButtonDisabledBg;
                border = Role == UiButtonRole.Nav || Role == UiButtonRole.Ghost ? Color.Transparent : theme.BorderSubtle;
                text = theme.ButtonDisabledText;
            }
            else if (Role == UiButtonRole.Primary)
            {
                gradientFill = true;
                gradTop = pressed ? theme.AccentPressed : (hover ? theme.AccentHover : theme.Accent);
                gradBottom = pressed ? theme.AccentPressed : theme.AccentPressed;
                bg = gradTop;
                border = hover ? theme.AccentBorder : theme.Accent;
                text = theme.TextOnAccent;
            }
            else if (Role == UiButtonRole.Danger)
            {
                bg = pressed ? ControlPaint.Dark(theme.Danger, 0.12F) : (hover ? theme.DangerHover : theme.Danger);
                border = bg;
                text = Color.White;
            }
            else if (Role == UiButtonRole.Success)
            {
                bg = pressed ? ControlPaint.Dark(theme.Success, 0.15F) : (hover ? ControlPaint.Light(theme.Success, 0.12F) : theme.Success);
                border = bg;
                text = theme.IsLight ? Color.White : Color.FromArgb(9, 20, 14);
            }
            else if (Role == UiButtonRole.Nav)
            {
                if (ActiveNav)
                {
                    bg = theme.AccentSoft;
                    border = theme.IsLight ? theme.AccentBorder : Color.FromArgb(46, 76, 134);
                    text = theme.IsLight ? theme.Accent : theme.TextPrimary;
                }
                else
                {
                    bg = hover ? (theme.IsLight ? Color.FromArgb(226, 232, 240) : Color.FromArgb(26, 31, 43)) : Color.Transparent;
                    border = Color.Transparent;
                    text = hover ? theme.TextPrimary : theme.TextSecondary;
                }
            }
            else if (Role == UiButtonRole.Ghost)
            {
                bg = hover ? theme.ButtonHover : Color.Transparent;
                border = hover ? theme.Border : Color.Transparent;
                text = hover ? theme.TextPrimary : theme.TextSecondary;
            }
            else
            {
                bg = pressed ? theme.SurfaceElevated : (hover ? theme.ButtonHover : theme.ButtonBg);
                border = hover ? (theme.IsLight ? Color.FromArgb(180, 194, 212) : Color.FromArgb(62, 72, 96)) : theme.Border;
                text = theme.TextPrimary;
            }

            Rectangle rect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (GraphicsPath path = UiGraphics.RoundedRect(rect, CornerRadius))
            {
                if (gradientFill)
                {
                    using (var grad = new LinearGradientBrush(rect, gradTop, gradBottom, 90F))
                        g.FillPath(grad, path);
                    if (!pressed && rect.Width > CornerRadius * 2)
                    {
                        using (var sheen = new Pen(Color.FromArgb(64, 255, 255, 255), 1F))
                            g.DrawLine(sheen, rect.Left + CornerRadius, rect.Top + 1, rect.Right - CornerRadius, rect.Top + 1);
                    }
                }
                else if (bg != Color.Transparent)
                {
                    using (var brush = new SolidBrush(bg)) g.FillPath(brush, path);
                }

                if (Role == UiButtonRole.Nav && ActiveNav && Enabled)
                {
                    using (var bar = new SolidBrush(theme.Accent))
                    using (GraphicsPath pill = UiGraphics.RoundedRect(new Rectangle(rect.Left + 2, rect.Top + 8, 3, Math.Max(8, rect.Height - 16)), 2))
                        g.FillPath(bar, pill);
                }

                if (Focused && ShowFocusCues)
                {
                    using (var focusPen = new Pen(theme.Accent, 1.5F))
                        g.DrawPath(focusPen, path);
                }
                else if (border != Color.Transparent)
                {
                    using (var borderPen = new Pen(border, 1F))
                        g.DrawPath(borderPen, path);
                }
            }

            int leftPad = Role == UiButtonRole.Nav ? Math.Max(Padding.Left, 14) : Padding.Left + 8;
            int rightPad = Padding.Right + 8;
            Rectangle textBounds = new Rectangle(leftPad, Padding.Top, Math.Max(0, Width - leftPad - rightPad), Height - Padding.Vertical);
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            flags |= TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            if (!ShowKeyboardCues) flags |= TextFormatFlags.HidePrefix;
            Font renderFont = (Role == UiButtonRole.Nav && ActiveNav) || Role == UiButtonRole.Primary
                ? new Font(Font, FontStyle.Bold) : Font;
            try
            {
                TextRenderer.DrawText(g, Text, renderFont, textBounds, text, flags);
            }
            finally
            {
                if (!Object.ReferenceEquals(renderFont, Font)) renderFont.Dispose();
            }
        }
    }

    internal sealed class UiComboBox : ComboBox
    {
        private ThemePalette palette = UiTheme.Current;

        internal UiComboBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            ItemHeight = 24;
            ApplyTheme(UiTheme.Current);
        }

        internal void ApplyTheme(ThemePalette target)
        {
            palette = target ?? UiTheme.Current;
            BackColor = palette.SurfaceInput;
            ForeColor = palette.TextPrimary;
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            ThemePalette theme = palette ?? UiTheme.Current;
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(this, theme))) e.Graphics.FillRectangle(clear, e.Bounds);
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bg = selected ? theme.ListRowSelected : theme.Surface;
            using (var brush = new SolidBrush(bg)) e.Graphics.FillRectangle(brush, e.Bounds);
            int index = e.Index >= 0 ? e.Index : SelectedIndex;
            if (index >= 0 && index < Items.Count)
            {
                Rectangle textRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 12), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, GetItemText(Items[index]), Font, textRect,
                    selected && theme.IsLight ? theme.Accent : theme.TextPrimary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }
        }

        protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (IsDisposed || !IsHandleCreated) return;
            if (message.Msg == 0x000f)
            { using (var graphics = Graphics.FromHwnd(Handle)) DrawChrome(graphics); }
            else if ((message.Msg == 0x0317 || message.Msg == 0x0318) && message.WParam != IntPtr.Zero)
            { using (var graphics = Graphics.FromHdc(message.WParam)) DrawChrome(graphics); }
        }

        private void DrawChrome(Graphics graphics)
        {
            ThemePalette theme = palette ?? UiTheme.Current;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = Enabled ? theme.SurfaceInput : theme.ButtonDisabledBg;
            Color fg = Enabled ? theme.TextPrimary : theme.ButtonDisabledText;
            Color border = Focused ? theme.Accent : theme.Border;

            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(this, theme)))
                graphics.FillRectangle(clear, ClientRectangle);

            Rectangle rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = UiGraphics.RoundedRect(rect, 7))
            {
                using (var brush = new SolidBrush(bg)) graphics.FillPath(brush, path);
                using (var pen = new Pen(border, 1F)) graphics.DrawPath(pen, path);
            }

            string text = SelectedIndex >= 0 && SelectedIndex < Items.Count ? GetItemText(Items[SelectedIndex]) : Text;
            TextRenderer.DrawText(graphics, text, Font, new Rectangle(10, 0, Math.Max(0, Width - 32), Height), fg,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            int x = Width - 15, y = Height / 2;
            using (var pen = new Pen(theme.TextSecondary, 1.5F))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                graphics.DrawLine(pen, x - 4, y - 2, x, y + 2);
                graphics.DrawLine(pen, x, y + 2, x + 4, y - 2);
            }
        }
    }
}
