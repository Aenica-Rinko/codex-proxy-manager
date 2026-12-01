// Copyright (c) 2026 Rinko
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CodexProxyManager
{
    internal enum UiButtonRole { Secondary, Primary, Nav, Danger, Success, Ghost }

    // Semantic design tokens inspired by Aceternity UI (Bento surfaces, hairline borders,
    // crisp dark/light contrast) and Uiverse (tactile rounded controls and subtle glow states).
    internal sealed class ThemePalette
    {
        internal readonly bool IsLight;
        internal readonly Color Canvas;
        internal readonly Color Sidebar;
        internal readonly Color Surface;
        internal readonly Color SurfaceElevated;
        internal readonly Color SurfaceInput;
        internal readonly Color Border;
        internal readonly Color BorderSubtle;
        internal readonly Color TopHighlight;
        internal readonly Color Accent;
        internal readonly Color AccentHover;
        internal readonly Color AccentPressed;
        internal readonly Color AccentSoft;
        internal readonly Color AccentBorder;
        internal readonly Color TextPrimary;
        internal readonly Color TextSecondary;
        internal readonly Color TextMuted;
        internal readonly Color TextOnAccent;
        internal readonly Color Success;
        internal readonly Color SuccessSoft;
        internal readonly Color Warning;
        internal readonly Color WarningSoft;
        internal readonly Color Danger;
        internal readonly Color DangerHover;
        internal readonly Color DangerSoft;
        internal readonly Color ButtonBg;
        internal readonly Color ButtonHover;
        internal readonly Color ButtonDisabledBg;
        internal readonly Color ButtonDisabledText;
        internal readonly Color ListRowAlt;
        internal readonly Color ListRowSelected;

        private ThemePalette(
            bool isLight,
            Color canvas, Color sidebar, Color surface, Color surfaceElevated, Color surfaceInput,
            Color border, Color borderSubtle, Color topHighlight,
            Color accent, Color accentHover, Color accentPressed, Color accentSoft, Color accentBorder,
            Color textPrimary, Color textSecondary, Color textMuted, Color textOnAccent,
            Color success, Color successSoft, Color warning, Color warningSoft,
            Color danger, Color dangerHover, Color dangerSoft,
            Color buttonBg, Color buttonHover, Color buttonDisabledBg, Color buttonDisabledText,
            Color listRowAlt, Color listRowSelected)
        {
            IsLight = isLight;
            Canvas = canvas;
            Sidebar = sidebar;
            Surface = surface;
            SurfaceElevated = surfaceElevated;
            SurfaceInput = surfaceInput;
            Border = border;
            BorderSubtle = borderSubtle;
            TopHighlight = topHighlight;
            Accent = accent;
            AccentHover = accentHover;
            AccentPressed = accentPressed;
            AccentSoft = accentSoft;
            AccentBorder = accentBorder;
            TextPrimary = textPrimary;
            TextSecondary = textSecondary;
            TextMuted = textMuted;
            TextOnAccent = textOnAccent;
            Success = success;
            SuccessSoft = successSoft;
            Warning = warning;
            WarningSoft = warningSoft;
            Danger = danger;
            DangerHover = dangerHover;
            DangerSoft = dangerSoft;
            ButtonBg = buttonBg;
            ButtonHover = buttonHover;
            ButtonDisabledBg = buttonDisabledBg;
            ButtonDisabledText = buttonDisabledText;
            ListRowAlt = listRowAlt;
            ListRowSelected = listRowSelected;
        }

        internal static readonly ThemePalette Dark = new ThemePalette(
            false,
            Color.FromArgb(9, 9, 11),         // Canvas: Obsidian Zinc 950
            Color.FromArgb(14, 16, 22),       // Sidebar: Deep Slate Rail
            Color.FromArgb(18, 21, 29),       // Surface: Bento Card
            Color.FromArgb(26, 30, 42),       // SurfaceElevated: Header / Hover
            Color.FromArgb(12, 14, 20),       // SurfaceInput: Input well
            Color.FromArgb(39, 45, 61),       // Border: Crisp hairline
            Color.FromArgb(28, 33, 46),       // BorderSubtle: Divider
            Color.FromArgb(28, 255, 255, 255),// TopHighlight: Aceternity top sheen
            Color.FromArgb(59, 130, 246),     // Accent: Electric Blue 500
            Color.FromArgb(79, 145, 252),     // AccentHover
            Color.FromArgb(37, 99, 235),      // AccentPressed
            Color.FromArgb(23, 37, 68),       // AccentSoft: Active pill/row
            Color.FromArgb(56, 98, 178),      // AccentBorder
            Color.FromArgb(244, 244, 246),    // TextPrimary
            Color.FromArgb(164, 174, 192),    // TextSecondary
            Color.FromArgb(115, 126, 146),    // TextMuted
            Color.White,                      // TextOnAccent
            Color.FromArgb(52, 211, 153),     // Success: Emerald 400
            Color.FromArgb(18, 44, 36),       // SuccessSoft
            Color.FromArgb(251, 191, 36),     // Warning: Amber 400
            Color.FromArgb(48, 36, 16),       // WarningSoft
            Color.FromArgb(239, 68, 68),      // Danger: Red 500
            Color.FromArgb(248, 113, 113),    // DangerHover
            Color.FromArgb(52, 22, 26),       // DangerSoft
            Color.FromArgb(31, 37, 50),       // ButtonBg
            Color.FromArgb(42, 50, 68),       // ButtonHover
            Color.FromArgb(20, 24, 33),       // ButtonDisabledBg
            Color.FromArgb(92, 102, 120),     // ButtonDisabledText
            Color.FromArgb(21, 25, 35),       // ListRowAlt
            Color.FromArgb(24, 41, 74)        // ListRowSelected
        );

        internal static readonly ThemePalette Light = new ThemePalette(
            true,
            Color.FromArgb(246, 248, 252),    // Canvas: Crisp Porcelain
            Color.FromArgb(238, 242, 248),    // Sidebar: Soft Slate Rail
            Color.FromArgb(255, 255, 255),    // Surface: Pure White Bento Card
            Color.FromArgb(241, 245, 249),    // SurfaceElevated
            Color.FromArgb(255, 255, 255),    // SurfaceInput
            Color.FromArgb(219, 227, 238),    // Border: Clean Hairline
            Color.FromArgb(232, 238, 246),    // BorderSubtle
            Color.FromArgb(220, 255, 255, 255),// TopHighlight
            Color.FromArgb(37, 99, 235),      // Accent: Royal Blue 600
            Color.FromArgb(29, 78, 216),      // AccentHover
            Color.FromArgb(30, 64, 175),      // AccentPressed
            Color.FromArgb(232, 242, 255),    // AccentSoft
            Color.FromArgb(147, 197, 253),    // AccentBorder
            Color.FromArgb(15, 23, 42),       // TextPrimary: Slate 900
            Color.FromArgb(71, 85, 105),      // TextSecondary: Slate 600
            Color.FromArgb(100, 116, 139),    // TextMuted: Slate 500
            Color.White,                      // TextOnAccent
            Color.FromArgb(21, 128, 61),      // Success: Green 700
            Color.FromArgb(220, 252, 231),    // SuccessSoft
            Color.FromArgb(180, 83, 9),       // Warning: Amber 700
            Color.FromArgb(254, 243, 199),    // WarningSoft
            Color.FromArgb(220, 38, 38),      // Danger: Red 600
            Color.FromArgb(185, 28, 28),      // DangerHover
            Color.FromArgb(254, 226, 226),    // DangerSoft
            Color.FromArgb(241, 245, 249),    // ButtonBg
            Color.FromArgb(226, 232, 240),    // ButtonHover
            Color.FromArgb(241, 245, 249),    // ButtonDisabledBg
            Color.FromArgb(148, 163, 184),    // ButtonDisabledText
            Color.FromArgb(248, 250, 252),    // ListRowAlt
            Color.FromArgb(224, 238, 255)     // ListRowSelected
        );
    }

    internal static class UiTheme
    {
        private const int DwmaUseImmersiveDarkMode = 20;
        private const int DwmaUseImmersiveDarkModeLegacy = 19;
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hwnd, IntPtr updateRect, IntPtr updateRegion, uint flags);

        private static bool currentLight;
        private static readonly Dictionary<Tuple<string, float, FontStyle>, Font> fonts =
            new Dictionary<Tuple<string, float, FontStyle>, Font>();

        static UiTheme()
        {
            AppDomain.CurrentDomain.ProcessExit += delegate
            {
                lock (fonts)
                {
                    foreach (Font font in fonts.Values) font.Dispose();
                    fonts.Clear();
                }
            };
        }

        internal static bool IsLight
        {
            get { return currentLight; }
            set { currentLight = value; }
        }

        internal static ThemePalette Current
        {
            get { return currentLight ? ThemePalette.Light : ThemePalette.Dark; }
        }

        internal static ThemePalette For(bool light)
        {
            return light ? ThemePalette.Light : ThemePalette.Dark;
        }

        internal static Font HeadingFont(float size)
        {
            return SharedFont("Microsoft YaHei UI", size, FontStyle.Bold);
        }

        internal static Font BodyFont(float size, FontStyle style)
        {
            return SharedFont("Microsoft YaHei UI", size, style);
        }

        internal static Font MonoFont(float size)
        {
            return SharedFont("Consolas", size, FontStyle.Regular);
        }

        // Controls borrow a bounded set of design-token fonts for process lifetime.
        // Do not dispose these on individual dialogs: another window may use them.
        internal static Font SharedFont(string family, float size, FontStyle style)
        {
            var key = Tuple.Create(family, size, style);
            lock (fonts)
            {
                Font font;
                if (!fonts.TryGetValue(key, out font)) fonts.Add(key, font = new Font(family, size, style));
                return font;
            }
        }

        internal static void StyleForm(Form form, bool light)
        {
            ThemePalette palette = For(light);
            form.BackColor = palette.Canvas;
            form.ForeColor = palette.TextPrimary;
            form.Font = BodyFont(10F, FontStyle.Regular);
            form.AutoScaleMode = AutoScaleMode.Font;
            StyleWindow(form, delegate { return light; });
        }

        internal static void StyleWindow(Form form, Func<bool> light)
        {
            try
            {
                Icon owned = BrandIcons.Create(Math.Max(32, SystemInformation.IconSize.Width), null);
                try { form.Icon = owned; }
                catch { owned.Dispose(); throw; }
                form.Disposed += delegate { owned.Dispose(); };
            }
            catch (ExternalException) { } // Use the platform default if GDI is unavailable.
            form.HandleCreated += delegate { SetTitleBarTheme(form, light()); };
            if (form.IsHandleCreated) SetTitleBarTheme(form, light());
        }

        internal static void SetTitleBarTheme(Form form, bool light)
        {
            if (!form.IsHandleCreated || form.IsDisposed) return;
            IntPtr handle = form.Handle;
            int dark = light ? 0 : 1;
            if (TryTitleBarAttributes(delegate(int attribute) { return DwmSetWindowAttribute(handle, attribute, ref dark, sizeof(int)); }))
                RedrawWindow(handle, IntPtr.Zero, IntPtr.Zero, 0x0401); // RDW_FRAME | RDW_INVALIDATE
        }

        internal static bool TryTitleBarAttributes(Func<int, int> apply)
        {
            try { return apply(DwmaUseImmersiveDarkMode) == 0 || apply(DwmaUseImmersiveDarkModeLegacy) == 0; }
            catch { return false; } // Older Windows, disabled composition or missing DLL/entry point.
        }

        internal static Color ResolveHostBackColor(Control control, ThemePalette palette)
        {
            ThemePalette theme = palette ?? Current;
            Control cursor = control == null ? null : control.Parent;
            while (cursor != null)
            {
                var card = cursor as UiCardPanel;
                if (card != null)
                {
                    Color fill = card.ResolveFillColor(theme);
                    if (fill.A == 255) return fill;
                }
                if (cursor is UiRailPanel) return theme.Sidebar;
                cursor = cursor.Parent;
            }
            return theme.Canvas;
        }

        internal static void ApplyTree(Control root, ThemePalette palette)
        {
            if (root == null) return;
            var card = root as UiCardPanel;
            if (card != null)
            {
                card.ApplyTheme(palette);
            }
            var button = root as UiButton;
            if (button != null)
            {
                button.ApplyTheme(palette);
            }
            var combo = root as UiComboBox;
            if (combo != null)
            {
                combo.ApplyTheme(palette);
            }
            var box = root as TextBox;
            if (box != null)
            {
                box.BackColor = palette.SurfaceInput;
                box.ForeColor = palette.TextPrimary;
            }
            var numeric = root as NumericUpDown;
            if (numeric != null)
            {
                numeric.BackColor = palette.SurfaceInput;
                numeric.ForeColor = palette.TextPrimary;
            }
            var styledList = root as UiListBox;
            if (styledList != null) styledList.ApplyTheme(palette);
            else if (root is ListBox)
            {
                root.BackColor = palette.SurfaceInput;
                root.ForeColor = palette.TextPrimary;
            }
            var check = root as CheckBox;
            if (check != null)
            {
                check.ForeColor = palette.TextPrimary;
            }
            foreach (Control child in root.Controls)
            {
                ApplyTree(child, palette);
            }
        }
    }

    internal static class UiGraphics
    {
        internal static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            int d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            if (d <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    // Aceternity-inspired Bento card container with crisp rounded hairline borders
    // and subtle top inner sheen in dark mode / soft drop edge in light mode.
    internal sealed class UiCardPanel : Panel
    {
        private ThemePalette palette = UiTheme.Current;
        internal int CornerRadius = 12;
        internal bool Elevated;
        internal Color? AccentStrip;
        internal Color? CustomFill { get; set; }
        internal Color? CustomBorder { get; set; }

        internal UiCardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            BackColor = palette.Surface;
            ForeColor = palette.TextPrimary;
        }

        internal Color ResolveFillColor(ThemePalette target)
        {
            ThemePalette theme = target ?? palette ?? UiTheme.Current;
            return CustomFill.HasValue ? CustomFill.Value : (Elevated ? theme.SurfaceElevated : theme.Surface);
        }

        internal void ApplyTheme(ThemePalette target)
        {
            palette = target ?? UiTheme.Current;
            BackColor = ResolveFillColor(palette);
            ForeColor = palette.TextPrimary;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Fully painted in OnPaint to avoid stale double-buffer artifacts.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette theme = palette ?? UiTheme.Current;
            Color parentBg = UiTheme.ResolveHostBackColor(this, theme);
            using (var clear = new SolidBrush(parentBg))
                g.FillRectangle(clear, ClientRectangle);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            Color fill = ResolveFillColor(theme);
            Color border = CustomBorder.HasValue ? CustomBorder.Value : theme.Border;

            using (GraphicsPath path = UiGraphics.RoundedRect(rect, CornerRadius))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (!theme.IsLight && rect.Width > CornerRadius * 2)
                {
                    using (var sheen = new Pen(theme.TopHighlight, 1F))
                        g.DrawLine(sheen, rect.Left + CornerRadius, rect.Top + 1, rect.Right - CornerRadius, rect.Top + 1);
                }
                using (var pen = new Pen(border, 1F)) g.DrawPath(pen, path);

                if (AccentStrip.HasValue && rect.Height > 16)
                {
                    GraphicsState previous = g.Save();
                    try
                    {
                        g.SetClip(path, CombineMode.Intersect);
                        using (var strip = new SolidBrush(AccentStrip.Value))
                            g.FillRectangle(strip, 0, 0, 4, Height);
                    }
                    finally { g.Restore(previous); }
                }
            }
        }
    }

    // Subtle vertical divider rail for sidebar separation.
    internal sealed class UiRailPanel : TableLayoutPanel
    {
        private ThemePalette palette = UiTheme.Current;

        internal UiRailPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = palette.Sidebar;
        }

        internal void ApplyTheme(ThemePalette target)
        {
            palette = target ?? UiTheme.Current;
            BackColor = palette.Sidebar;
            ForeColor = palette.TextPrimary;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var clear = new SolidBrush(UiTheme.ResolveHostBackColor(this, palette)))
                e.Graphics.FillRectangle(clear, ClientRectangle);
            using (var fill = new SolidBrush(palette.Sidebar))
                e.Graphics.FillRectangle(fill, ClientRectangle);
            base.OnPaint(e);
            using (var pen = new Pen(palette.BorderSubtle, 1F))
                e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }

    // Compact geometric brand mark painted with GDI+ vector primitives (no external image assets).
    internal sealed class BrandEmblem : Control
    {
        private ThemePalette palette = UiTheme.Current;

        internal BrandEmblem()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            Size = new Size(34, 34);
            TabStop = false;
        }

        internal void ApplyTheme(ThemePalette target)
        {
            palette = target ?? UiTheme.Current;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            ThemePalette theme = palette ?? UiTheme.Current;
            Color parentBg = UiTheme.ResolveHostBackColor(this, theme);
            using (var clear = new SolidBrush(parentBg)) g.FillRectangle(clear, ClientRectangle);
            DrawMark(g, ClientRectangle, theme);
        }

        internal static void DrawMark(Graphics g, Rectangle bounds, ThemePalette palette)
        {
            if (bounds.Width < 4 || bounds.Height < 4) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Min(bounds.Width, bounds.Height) / 34F;
            Rectangle box = new Rectangle(bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3);
            using (GraphicsPath path = UiGraphics.RoundedRect(box, Math.Max(1, (int)(9 * scale))))
            using (var grad = new LinearGradientBrush(box, palette.Accent, palette.AccentPressed, 45F))
            {
                g.FillPath(grad, path);
                using (var rim = new Pen(Color.FromArgb(90, 255, 255, 255), 1F))
                    g.DrawPath(rim, path);
            }

            // Minimalist shield + routing node motif.
            float cx = bounds.X + bounds.Width / 2F;
            float cy = bounds.Y + bounds.Height / 2F;
            using (var pen = new Pen(Color.White, 1.8F * scale))
            {
                pen.LineJoin = LineJoin.Round;
                PointF[] shield = {
                    new PointF(cx, cy - 8.5F * scale),
                    new PointF(cx + 7F * scale, cy - 5.5F * scale),
                    new PointF(cx + 6.5F * scale, cy + 1.5F * scale),
                    new PointF(cx, cy + 8.5F * scale),
                    new PointF(cx - 6.5F * scale, cy + 1.5F * scale),
                    new PointF(cx - 7F * scale, cy - 5.5F * scale)
                };
                g.DrawPolygon(pen, shield);
            }
            using (var dot = new SolidBrush(Color.White))
                g.FillEllipse(dot, cx - 2.3F * scale, cy - 2.3F * scale, 4.6F * scale, 4.6F * scale);
        }
    }
}
