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
