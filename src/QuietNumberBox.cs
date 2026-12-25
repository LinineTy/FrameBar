using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// A small integer input that belongs to the settings sheet. It keeps the
    /// familiar editable field and up/down stepping, but paints its own warm
    /// surface and quiet chevrons instead of exposing the stock NumericUpDown
    /// spinner. The inner TextBox is borderless and only supplies text editing.
    /// </summary>
    internal sealed class QuietNumberBox : Control
    {
        public Color FillColor = Color.FromArgb(251, 249, 244);
        public Color InkColor = Color.FromArgb(32, 35, 31);
        public Color BorderColor = Color.FromArgb(190, 183, 169);
        public Color FocusBorderColor = Color.FromArgb(162, 84, 42);
        public Color HoverColor = Color.FromArgb(236, 229, 216);
        public Color PressedColor = Color.FromArgb(225, 215, 198);
        public Color GlyphColor = Color.FromArgb(110, 103, 91);
        public float UiScale = 1f;
        public int ButtonWidth = 28;
        public int HorizontalPadding = 9;
        public int CornerRadius = 6;
        public event EventHandler ValueChanged;

        private readonly TextBox _editor;
        private readonly Timer _repeat;
        private int _minimum;
        private int _maximum = 100;
        private int _value;
        private int _pressDirection;
        private int _repeatDirection;
        private int _hoverDirection;
        private bool _editorFocused;
        private bool _committing;

        public QuietNumberBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Default;
            AccessibleRole = AccessibleRole.SpinButton;
            BackColor = Color.Transparent;

            _editor = new TextBox();
            _editor.BorderStyle = BorderStyle.None;
            _editor.AutoSize = false;
            _editor.TabStop = false;
            _editor.BackColor = FillColor;
            _editor.ForeColor = InkColor;
            _editor.TextAlign = HorizontalAlignment.Left;
            _editor.ShortcutsEnabled = true;
            _editor.Text = "0";
            _editor.KeyDown += EditorKeyDown;
            _editor.KeyPress += EditorKeyPress;
            _editor.GotFocus += delegate { _editorFocused = true; Invalidate(); };
            _editor.LostFocus += delegate
            {
                CommitText();
                _editorFocused = false;
                Invalidate();
            };
            _editor.MouseWheel += EditorMouseWheel;
            Controls.Add(_editor);

            _repeat = new Timer();
            _repeat.Interval = 350;
            _repeat.Tick += delegate
            {
                if (_repeatDirection == 0) { _repeat.Stop(); return; }
                if (_repeat.Interval != 60) _repeat.Interval = 60;
                Step(_repeatDirection);
            };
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
            get
            {
                CommitText();
                return _value;
            }
            set { SetValueCore(value, true); }
        }

        private int Px(float logical)
        {
            float scale = UiScale > 0.1f ? UiScale : 1f;
            return (int)Math.Round(logical * scale);
        }

        private int Clamp(int value)
        {
            return Math.Max(_minimum, Math.Min(_maximum, value));
        }

        private void SetValueCore(int value, bool notify)
        {
            int next = Clamp(value);
            bool changed = next != _value;
            _value = next;
            SetEditorText(_value.ToString(CultureInfo.InvariantCulture));
            Invalidate();
            if (changed && notify)
            {
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private void SetEditorText(string text)
        {
            if (_editor.Text == text) return;
            _committing = true;
            try { _editor.Text = text; }
            finally { _committing = false; }
        }

        private void CommitText()
        {
            if (_committing || _editor == null || _editor.IsDisposed) return;
            _committing = true;
            try
            {
                int parsed;
                int next = _value;
                string raw = (_editor.Text ?? "").Trim();
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    next = Clamp(parsed);
                bool changed = next != _value;
                _value = next;
                string canonical = _value.ToString(CultureInfo.InvariantCulture);
                if (_editor.Text != canonical) _editor.Text = canonical;
                Invalidate();
                if (changed)
                {
                    EventHandler handler = ValueChanged;
                    if (handler != null) handler(this, EventArgs.Empty);
                }
            }
            finally { _committing = false; }
        }

        private void Step(int direction)
        {
            if (!Enabled || direction == 0) return;
            CommitText();
            SetValueCore(_value + direction, true);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (_editor != null)
            {
                _editor.Font = Font;
                LayoutEditor();
            }
        }

        protected override void OnForeColorChanged(EventArgs e)
        {
            base.OnForeColorChanged(e);
            if (_editor != null) _editor.ForeColor = InkColor;
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (_editor != null) _editor.Enabled = Enabled;
            if (!Enabled) EndPress();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutEditor();
        }

        private void LayoutEditor()
        {
            if (_editor == null) return;
            int left = Math.Max(2, HorizontalPadding);
            int width = Math.Max(1, Width - left - Math.Max(1, ButtonWidth) - Px(1));
            int height = Math.Max(1, Font.Height + Px(5));
            height = Math.Min(height, Math.Max(1, Height - Px(4)));
            int top = Math.Max(0, (Height - height) / 2);
            _editor.Bounds = new Rectangle(left, top, width, height);
            _editor.BackColor = Enabled ? FillColor : Color.FromArgb(238, 234, 226);
            _editor.ForeColor = Enabled ? InkColor : Color.FromArgb(145, 140, 130);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(244, 241, 234));
            if (Width < 4 || Height < 4) return;

            RectangleF body = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Color fill = Enabled ? FillColor : Color.FromArgb(238, 234, 226);
            Color border = !Enabled ? Color.FromArgb(210, 204, 192) :
                _editorFocused || Focused ? FocusBorderColor : BorderColor;
            using (GraphicsPath path = Rounded(body, Math.Max(1, CornerRadius)))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                int buttonX = ButtonX;
                int direction = _pressDirection != 0 ? _pressDirection : _hoverDirection;
                if (Enabled && direction != 0 && buttonX > 2)
                {
                    GraphicsState state = g.Save();
                    g.SetClip(path, CombineMode.Intersect);
                    using (var wash = new SolidBrush(_pressDirection != 0 ? PressedColor : HoverColor))
                    {
                        if (direction > 0) g.FillRectangle(wash, buttonX, 1, Width - buttonX, Height / 2);
                        else g.FillRectangle(wash, buttonX, Height / 2, Width - buttonX, Height / 2 + 1);
                    }
                    g.Restore(state);
                }
                using (var pen = new Pen(border, 1f)) g.DrawPath(pen, path);

                if (buttonX > 2)
                {
                    using (var rule = new Pen(Color.FromArgb(222, 215, 203), 1f))
                        g.DrawLine(rule, buttonX, Px(5), buttonX, Height - Px(5) - 1);
                    float s = Math.Max(0.8f, UiScale > 0.1f ? UiScale : 1f);
                    float cx = buttonX + (Width - buttonX) / 2f;
                    float half = Math.Max(2f, 3.1f * s);
                    float rise = Math.Max(1.5f, 1.9f * s);
                    Color glyph = Enabled ? (_pressDirection != 0 ? InkColor : GlyphColor) : Color.FromArgb(185, 180, 168);
                    using (var pen = new Pen(glyph, Math.Max(1f, 1.25f * s)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        float upY = Height * 0.29f;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - half, upY + rise),
                            new PointF(cx, upY - rise * 0.55f),
                            new PointF(cx + half, upY + rise)
                        });
                        float downY = Height * 0.71f;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(cx - half, downY - rise),
                            new PointF(cx, downY + rise * 0.55f),
                            new PointF(cx + half, downY - rise)
                        });
                    }
                }
            }

            if (Focused && ShowFocusCues)
            {
                using (var pen = new Pen(Color.FromArgb(170, FocusBorderColor), 1f))
                    g.DrawRectangle(pen, 2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5));
            }
        }

        private int ButtonX
        {
            get { return Math.Max(0, Width - Math.Max(1, ButtonWidth)); }
        }

        private int HitDirection(int x, int y)
        {
            if (x < ButtonX || x >= Width) return 0;
            return y < Height / 2 ? 1 : -1;
        }

        private void FocusEditor(bool selectAll)
        {
            if (_editor == null || !_editor.Enabled) return;
            if (!_editor.Focused) _editor.Focus();
            if (selectAll) _editor.SelectAll();
        }

        protected override void OnEnter(EventArgs e)
        {
            base.OnEnter(e);
            FocusEditor(true);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            FocusEditor(false);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = Enabled && _repeatDirection == 0 ? HitDirection(e.X, e.Y) : 0;
            if (hit != _hoverDirection)
            {
                _hoverDirection = hit;
                Cursor = hit != 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_repeatDirection == 0 && _hoverDirection != 0)
            {
                _hoverDirection = 0;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            int direction = HitDirection(e.X, e.Y);
            if (direction == 0)
            {
                FocusEditor(true);
                return;
            }
            FocusEditor(false);
            _pressDirection = direction;
            _repeatDirection = direction;
            _hoverDirection = direction;
            Capture = true;
            Invalidate();
            Step(direction);
            _repeat.Stop();
            _repeat.Interval = 350;
            _repeat.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) EndPress();
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && _repeatDirection != 0) EndPress();
            base.OnMouseCaptureChanged(e);
        }

        private void EndPress()
        {
            _repeat.Stop();
            _pressDirection = 0;
            _repeatDirection = 0;
            if (Capture) Capture = false;
            Invalidate();
        }

        private void EditorKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                CommitText();
                Step(e.KeyCode == Keys.Up ? 1 : -1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                CommitText();
                _editor.SelectAll();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void EditorKeyPress(object sender, KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
            e.Handled = true;
        }

        private void EditorMouseWheel(object sender, MouseEventArgs e)
        {
            if (!Enabled) return;
            Step(e.Delta > 0 ? 1 : -1);
            HandledMouseEventArgs handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { _repeat.Stop(); _repeat.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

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
}
