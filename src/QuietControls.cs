using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// A fully owner-painted slider. WinForms' TrackBar is a native common
    /// control and still lets the native tick painter draw over UserPaint
    /// output, which is why dense tick marks used to appear on the settings
    /// sheet. This control keeps the value, keyboard and drag behaviour in
    /// managed code so no native decoration can leak through.
    /// </summary>
    internal sealed class QuietSlider : Control
    {
        public Color TrackColor = Color.FromArgb(218, 210, 196);
        public Color FillColor = Color.FromArgb(162, 84, 42);
        public Color ThumbBorderColor = Color.FromArgb(139, 67, 31);
        public Color ThumbCenterColor = Color.FromArgb(251, 249, 244);
        public int Inset = 10;
        public int ThumbSize = 16;
        public int TrackHeight = 4;
        public int SmallChange = 1;
        public int LargeChange = 5;
        public event EventHandler ValueChanged;

        private int _minimum;
        private int _maximum = 100;
        private int _value;
        private bool _hover;
        private bool _dragging;

        public QuietSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
            BackColor = Color.Transparent;
        }

        public int Minimum
        {
            get { return _minimum; }
            set
            {
                if (_minimum == value) return;
                _minimum = value;
                if (_maximum < _minimum) _maximum = _minimum;
                SetValueCore(_value, true);
                Invalidate();
            }
        }

        public int Maximum
        {
            get { return _maximum; }
            set
            {
                if (_maximum == value) return;
                _maximum = value;
                if (_minimum > _maximum) _minimum = _maximum;
                SetValueCore(_value, true);
                Invalidate();
            }
        }

        public int Value
        {
            get { return _value; }
            set { SetValueCore(value, true); }
        }

        private void SetValueCore(int value, bool raiseEvent)
        {
            int next = Math.Max(_minimum, Math.Min(_maximum, value));
            if (next == _value) return;
            _value = next;
            Invalidate();
            if (raiseEvent)
            {
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private int TrackLeft
        {
            get { return Math.Max(1, Inset); }
        }

        private int TrackRight
        {
            get { return Math.Max(TrackLeft + 1, Width - Math.Max(1, Inset)); }
        }

        private void SetValueFromPointer(int x)
        {
            int left = TrackLeft;
            int right = TrackRight;
            float fraction = Math.Max(0f, Math.Min(1f, (float)(x - left) / Math.Max(1, right - left)));
            SetValueCore(_minimum + (int)Math.Round(fraction * (_maximum - _minimum)), true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color background = Parent != null ? Parent.BackColor : (BackColor.A > 0 ? BackColor : Color.FromArgb(244, 241, 234));
            g.Clear(background);

            float left = TrackLeft;
            float right = TrackRight;
            float cy = Height * 0.5f;
            float th = Math.Max(2, TrackHeight);
            float span = _maximum - _minimum;
            float fraction = span > 0f ? (_value - _minimum) / span : 0f;
            float center = left + (right - left) * fraction;
            float thumb = Math.Max(8, ThumbSize);
            Color fill = Enabled ? FillColor : Color.FromArgb(168, 160, 147);

            using (GraphicsPath track = Rounded(new RectangleF(left, cy - th * 0.5f, right - left, th), th * 0.5f))
            using (var brush = new SolidBrush(Enabled ? TrackColor : Color.FromArgb(226, 221, 211)))
                g.FillPath(brush, track);
            float filled = Math.Max(th, center - left);
            using (GraphicsPath active = Rounded(new RectangleF(left, cy - th * 0.5f, filled, th), th * 0.5f))
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, active);

            if (Enabled && (_hover || _dragging) && !Focused)
            {
                float halo = thumb * 0.5f + 4f;
                using (var wash = new SolidBrush(Color.FromArgb(_dragging ? 36 : 22, FillColor)))
                    g.FillEllipse(wash, center - halo, cy - halo, halo * 2f, halo * 2f);
            }

            // Keep the real hit area generous while the drawn thumb stays
            // compact. There are deliberately no scale ticks or labels here.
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
                using (var focus = new Pen(Color.FromArgb(170, FillColor), 1.5f))
                    g.DrawEllipse(focus, knob.X - 3f, knob.Y - 3f, knob.Width + 6f, knob.Height + 6f);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                try { Focus(); } catch { }
                _dragging = true;
                Capture = true;
                SetValueFromPointer(e.X);
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && (e.Button & MouseButtons.Left) == MouseButtons.Left)
                SetValueFromPointer(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _dragging)
            {
                _dragging = false;
                Capture = false;
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
            {
                _dragging = false;
                Invalidate();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Enabled && Focused)
            {
                Step(e.Delta > 0 ? SmallChange : -SmallChange);
                return;
            }
            base.OnMouseWheel(e);
        }

        private void Step(int amount)
        {
            if (!Enabled) return;
            SetValueCore(_value + amount, true);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down ||
                key == Keys.Home || key == Keys.End || key == Keys.PageUp || key == Keys.PageDown)
                return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled)
            {
                switch (e.KeyCode)
                {
                    case Keys.Left:
                    case Keys.Down:
                        Step(-Math.Max(1, SmallChange));
                        e.Handled = true;
                        return;
                    case Keys.Right:
                    case Keys.Up:
                        Step(Math.Max(1, SmallChange));
                        e.Handled = true;
                        return;
                    case Keys.PageDown:
                        Step(-Math.Max(1, LargeChange));
                        e.Handled = true;
                        return;
                    case Keys.PageUp:
                        Step(Math.Max(1, LargeChange));
                        e.Handled = true;
                        return;
                    case Keys.Home:
                        SetValueCore(_minimum, true);
                        e.Handled = true;
                        return;
                    case Keys.End:
                        SetValueCore(_maximum, true);
                        e.Handled = true;
                        return;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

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
