using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// TrackBar keeps all native value/keyboard/mouse behaviour but paints a
    /// slim copper slider instead of the blue system thumb. The square-hit
    /// area stays as wide as the original control.
    /// </summary>
    internal sealed class QuietSlider : TrackBar
    {
        public Color TrackColor = Color.FromArgb(218, 210, 196);
        public Color FillColor = Color.FromArgb(162, 84, 42);
        public Color ThumbBorderColor = Color.FromArgb(139, 67, 31);
        public Color ThumbCenterColor = Color.FromArgb(251, 249, 244);
        public int Inset = 10;
        public int ThumbSize = 16;
        public int TrackHeight = 4;

        public QuietSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            TickStyle = TickStyle.None;
            AutoSize = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            float span = Maximum - Minimum;
            float fraction = span > 0 ? (Value - Minimum) / span : 0f;
            float left = Inset;
            float right = Math.Max(left + 1, Width - Inset);
            float cy = Height * 0.5f;
            float th = Math.Max(2, TrackHeight);
            float center = left + (right - left) * fraction;
            using (GraphicsPath track = Rounded(new RectangleF(left, cy - th * 0.5f, right - left, th), th * 0.5f))
            using (var brush = new SolidBrush(TrackColor))
                g.FillPath(brush, track);
            float filled = Math.Max(th, center - left);
            using (GraphicsPath active = Rounded(new RectangleF(left, cy - th * 0.5f, filled, th), th * 0.5f))
            using (var brush = new SolidBrush(Enabled ? FillColor : Color.FromArgb(168, 160, 147)))
                g.FillPath(brush, active);

            float thumb = Math.Max(8, ThumbSize);
            RectangleF knob = new RectangleF(center - thumb * 0.5f, cy - thumb * 0.5f, thumb, thumb);
            using (var outer = new SolidBrush(Enabled ? ThumbBorderColor : Color.FromArgb(170, 163, 150)))
                g.FillEllipse(outer, knob);
            RectangleF innerRing = new RectangleF(knob.X + 1.2f, knob.Y + 1.2f, knob.Width - 2.4f, knob.Height - 2.4f);
            using (var copper = new SolidBrush(Enabled ? FillColor : Color.FromArgb(190, 183, 170)))
                g.FillEllipse(copper, innerRing);
            float dot = Math.Max(2f, thumb * 0.28f);
            using (var centerBrush = new SolidBrush(ThumbCenterColor))
                g.FillEllipse(centerBrush, center - dot * 0.5f, cy - dot * 0.5f, dot, dot);
            if (Focused && ShowFocusCues)
            {
                using (var focus = new Pen(FillColor, 1f))
                    g.DrawEllipse(focus, knob.X - 2.5f, knob.Y - 2.5f, knob.Width + 5f, knob.Height + 5f);
            }
        }

        protected override void OnValueChanged(EventArgs e) { Invalidate(); base.OnValueChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnMouseEnter(EventArgs e) { Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Invalidate(); base.OnMouseLeave(e); }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(0.1f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
            if (r.Width <= 0.1f || r.Height <= 0.1f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>
    /// A small hand-painted checkbox for the settings sheet. It keeps the
    /// standard CheckBox behaviour (keyboard, Checked, AutoSize) but uses a
    /// calm square tick instead of the system theme's blue glyph.
    /// </summary>
    internal sealed class QuietCheckBox : CheckBox
    {
        public Color AccentColor = Color.FromArgb(164, 84, 40);
        public Color InkColor = Color.FromArgb(34, 37, 33);
        public Color QuietColor = Color.FromArgb(139, 139, 130);
        public int BoxSize = 18;
        public int Gap = 9;
        private bool _hover;

        public QuietCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            AutoSize = true;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(Text ?? "", Font, new Size(int.MaxValue, 100),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            return new Size(1 + BoxSize + Gap + text.Width + 2, Math.Max(BoxSize + 6, text.Height + 2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : SystemColors.Control);

            float s = BoxSize / 18f;
            float bx = 1f * s;
            float by = (Height - BoxSize) / 2f;
            float d = BoxSize;
            float radius = 3.6f * s;
            using (GraphicsPath box = Rounded(new RectangleF(bx, by, d, d), radius))
            {
                Color fill;
                Color border;
                if (!Enabled)
                {
                    fill = Checked ? Color.FromArgb(198, 192, 180) : Color.FromArgb(236, 232, 223);
                    border = Color.FromArgb(206, 200, 188);
                }
                else if (Checked)
                {
                    fill = AccentColor;
                    border = AccentColor;
                }
                else
                {
                    fill = Color.FromArgb(253, 251, 247);
                    border = _hover ? AccentColor : Color.FromArgb(155, 151, 140);
                }
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, box);
                using (var pen = new Pen(border, Math.Max(1f, 1.15f * s))) g.DrawPath(pen, box);

                if (Checked)
                {
                    using (var tick = new Pen(Enabled ? Color.FromArgb(255, 249, 240) : Color.FromArgb(246, 242, 232),
                        Math.Max(1.8f, 2.0f * s)))
                    {
                        tick.StartCap = LineCap.Round;
                        tick.EndCap = LineCap.Round;
                        tick.LineJoin = LineJoin.Round;
                        float midY = by + d * 0.5f;
                        PointF[] points =
                        {
                            new PointF(bx + 4.4f * s, midY + 0.4f * s),
                            new PointF(bx + 7.6f * s, midY + 3.3f * s),
                            new PointF(bx + 13.0f * s, midY - 3.5f * s)
                        };
                        g.DrawLines(tick, points);
                    }
                }
            }

            int textX = 1 + BoxSize + Gap;
            Rectangle textRect = new Rectangle(textX, 0, Math.Max(0, Width - textX), Height);
            Color textColor = Enabled ? InkColor : QuietColor;
            TextRenderer.DrawText(g, Text, Font, textRect, textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues && Width > textX + 4)
            {
                Rectangle focus = new Rectangle(textX - 2, 2, Math.Max(1, Width - textX), Math.Max(1, Height - 4));
                ControlPaint.DrawFocusRectangle(g, focus, textColor, Parent != null ? Parent.BackColor : SystemColors.Control);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>
    /// A real navigation item for the settings rail. It owns its selected
    /// state and behaves like a normal focusable control (Enter/Space chooses,
    /// Tab reaches it, a visible focus cue is drawn for keyboard use).
    /// </summary>
    internal sealed class QuietNavButton : Control
    {
        public string NumberText = "";
        public string Caption = "";
        public bool IsSelected;
        public Font NumberFont = SystemFonts.DefaultFont;
        public Color RailColor = Color.FromArgb(31, 35, 32);
        public Color SelectedColor = Color.FromArgb(45, 51, 46);
        public Color HoverColor = Color.FromArgb(39, 44, 40);
        public Color PressedColor = Color.FromArgb(52, 58, 51);
        public Color NumberColor = Color.FromArgb(198, 151, 102);
        public Color TextColor = Color.FromArgb(210, 211, 199);
        public Color SelectedTextColor = Color.FromArgb(246, 241, 229);
        private bool _hover;
        private bool _pressed;

        public QuietNavButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PageTab;
            BackColor = RailColor;
        }

        public void SetSelected(bool selected)
        {
            if (IsSelected == selected) return;
            IsSelected = selected;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RailColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color background = _pressed ? PressedColor : IsSelected ? SelectedColor : _hover ? HoverColor : RailColor;
            RectangleF body = new RectangleF(0.5f, 0.5f, Math.Max(0f, Width - 1f), Math.Max(0f, Height - 1f));
            float radius = Math.Min(7f, Height * 0.18f);
            using (GraphicsPath path = Rounded(body, radius))
            using (var fill = new SolidBrush(background))
                g.FillPath(fill, path);

            if (IsSelected)
            {
                float barW = Math.Max(2f, 3f);
                float barH = Math.Min(Height - 14f, 20f);
                RectangleF mark = new RectangleF(0.5f, (Height - barH) / 2f, barW, barH);
                using (GraphicsPath path = Rounded(mark, barW / 2f))
                using (var fill = new SolidBrush(NumberColor))
                    g.FillPath(fill, path);
            }

            int numberX = 16;
            int captionX = 47;
            Color numberColor = IsSelected ? NumberColor : Color.FromArgb(161, 161, 145);
            Color captionColor = IsSelected ? SelectedTextColor : _hover ? Color.FromArgb(238, 234, 221) : TextColor;
            TextRenderer.DrawText(g, NumberText, NumberFont,
                new Rectangle(numberX, 0, 26, Height), numberColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, Caption, Font,
                new Rectangle(captionX, 0, Math.Max(1, Width - captionX - 8), Height), captionColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            if (Focused && ShowFocusCues)
            {
                ControlPaint.DrawFocusRectangle(g, new Rectangle(5, 3, Math.Max(1, Width - 10), Math.Max(1, Height - 7)),
                    SelectedTextColor, IsSelected ? SelectedColor : background);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                try { Focus(); } catch { }
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { _pressed = false; Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            // Enter would otherwise be treated as a dialog key and press the
            // form's AcceptButton (OK and close) before OnKeyDown gets a chance
            // to switch pages. Space is handled here for the same reason.
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Left || keyData == Keys.Right ||
                keyData == Keys.Enter || keyData == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                _pressed = true;
                Invalidate();
                OnClick(EventArgs.Empty);
                _pressed = false;
                Invalidate();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.1f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    internal enum CaptionGlyph { Minimize, Maximize, Restore, Close }

    /// <summary>
    /// The three window actions, drawn with the same quiet palette as the
    /// sheet. They are real child controls, so hit testing and hover state are
    /// independent from the draggable title bar behind them.
    /// </summary>
    internal sealed class WindowCaptionButton : Control
    {
        public CaptionGlyph Glyph;
        public float UiScale = 1f;
        public Color IdleColor = Color.FromArgb(244, 241, 234);
        public Color HoverColor = Color.FromArgb(232, 226, 214);
        public Color GlyphColor = Color.FromArgb(32, 35, 31);
        public Color CloseColor = Color.FromArgb(196, 43, 28);
        public Color CloseGlyphColor = Color.FromArgb(255, 255, 255);
        private bool _hover;
        private bool _pressed;

        public WindowCaptionButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            Cursor = Cursors.Default;
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(IdleColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            bool close = Glyph == CaptionGlyph.Close;
            Color background = IdleColor;
            Color glyphColor = GlyphColor;
            if (_hover || _pressed)
            {
                background = close ? CloseColor : HoverColor;
                glyphColor = close ? CloseGlyphColor : GlyphColor;
            }
            if (_pressed)
            {
                background = close ? Color.FromArgb(170, 33, 22) : Color.FromArgb(218, 212, 199);
            }

            RectangleF body = new RectangleF(0.5f, 0.5f, Math.Max(0f, Width - 1f), Math.Max(0f, Height - 1f));
            using (GraphicsPath path = Rounded(body, 5f * UiScale))
            using (var fill = new SolidBrush(background))
                g.FillPath(fill, path);

            float s = UiScale;
            float cx = Width / 2f;
            float cy = Height / 2f;
            using (var pen = new Pen(glyphColor, Math.Max(1f, 1.25f * s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (Glyph == CaptionGlyph.Minimize)
                {
                    g.DrawLine(pen, cx - 5f * s, cy, cx + 5f * s, cy);
                }
                else if (Glyph == CaptionGlyph.Maximize)
                {
                    float x = cx - 4.5f * s, y = cy - 4.5f * s, size = 9f * s;
                    g.DrawRectangle(pen, x, y, size, size);
                }
                else if (Glyph == CaptionGlyph.Restore)
                {
                    float backX = cx - 3f * s, backY = cy - 5.5f * s, frontX = cx - 5.5f * s, frontY = cy - 3f * s;
                    float width = 8.5f * s, height = 8.5f * s;
                    g.DrawRectangle(pen, backX, backY, width, height);
                    using (var cover = new SolidBrush(background))
                        g.FillRectangle(cover, frontX, frontY, width, height);
                    g.DrawRectangle(pen, frontX, frontY, width, height);
                }
                else
                {
                    g.DrawLine(pen, cx - 4.5f * s, cy - 4.5f * s, cx + 4.5f * s, cy + 4.5f * s);
                    g.DrawLine(pen, cx + 4.5f * s, cy - 4.5f * s, cx - 4.5f * s, cy + 4.5f * s);
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = false; Invalidate(); }
            base.OnMouseUp(e);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.1f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>
    /// A flat, warm neutral dialog button. The radius stays small on purpose:
    /// it should feel like a desktop utility, not a pill-shaped web button.
    /// </summary>
    internal sealed class QuietButton : Button
    {
        public Color FillColor = Color.FromArgb(164, 84, 40);
        public Color HoverColor = Color.FromArgb(143, 68, 30);
        public Color BorderColor = Color.Transparent;
        public Color TextColor = Color.FromArgb(255, 249, 240);
        public int Radius = 6;
        private bool _hover;

        public QuietButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseMnemonic = false;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : SystemColors.Control);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Rounded(r, Radius))
            {
                using (var fill = new SolidBrush(_hover ? HoverColor : FillColor)) g.FillPath(fill, path);
                if (BorderColor.A > 0)
                    using (var border = new Pen(BorderColor, 1f)) g.DrawPath(border, path);
            }
            Rectangle textRect = new Rectangle(0, 0, Width, Height);
            TextRenderer.DrawText(g, Text, Font, textRect, TextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, new Rectangle(4, 4, Math.Max(1, Width - 8), Math.Max(1, Height - 8)),
                    TextColor, _hover ? HoverColor : FillColor);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.1f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
