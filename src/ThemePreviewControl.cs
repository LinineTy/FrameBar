using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// A compact live preview shown in the settings dialog. It deliberately
    /// draws from ThemeDefinition rather than from a bitmap, so a selected theme
    /// and its preview can never drift apart. The overlay has its own, richer
    /// renderer; this is a readable sample of the same palette and finish.
    /// </summary>
    internal sealed class ThemePreviewControl : Control
    {
        private readonly float _scale;
        private readonly Font _titleFont;
        private readonly Font _sampleFont;
        private ThemeDefinition _theme;

        public ThemePreviewControl(ThemeDefinition theme, float scale, Font titleFont, Font sampleFont)
        {
            _theme = theme ?? ThemeCatalog.Get(ThemeCatalog.DefaultId);
            _scale = scale > 0.1f ? scale : 1f;
            _titleFont = titleFont;
            _sampleFont = sampleFont;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
            AccessibleName = "主题预览";
        }

        public void SetTheme(ThemeDefinition theme)
        {
            if (theme == null || ReferenceEquals(theme, _theme)) return;
            _theme = theme;
            Invalidate();
        }

        private int Px(float logical)
        {
            return (int)Math.Round(logical * _scale);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_theme == null || Width <= 4 || Height <= 4) return;

            ThemeDefinition t = _theme;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(248, 246, 243));

            float pad = 1f * _scale;
            RectangleF surface = new RectangleF(pad, pad, Width - pad * 2f, Height - pad * 2f);
            float radius = Math.Min(surface.Height * 0.36f, 15f * _scale);
            using (GraphicsPath clip = Rounded(surface, radius))
            {
                if (GlassRenderer.IsGlassFinish(t.Finish))
                {
                    // Run the same backdrop optics as the live overlay on a
                    // compact synthetic light scene. The picker preview
                    // therefore shows the actual refraction/milkiness instead
                    // of approximating glass with an unrelated gradient.
                    int sw = Math.Max(1, (int)Math.Ceiling(surface.Width));
                    int sh = Math.Max(1, (int)Math.Ceiling(surface.Height));
                    int gpad = Math.Max(8, (int)Math.Ceiling(16f * _scale));
                    try
                    {
                        using (Bitmap raw = GlassRenderer.CreatePreviewBackdrop(sw, sh, gpad, t, _scale, true))
                        using (Bitmap glass = GlassRenderer.Render(raw, gpad, radius, t, _scale))
                        {
                            if (glass != null)
                                g.DrawImageUnscaled(glass, (int)Math.Round(surface.X), (int)Math.Round(surface.Y));
                        }
                    }
                    catch
                    {
                        using (var fallback = new LinearGradientBrush(
                            new PointF(0, surface.Top), new PointF(0, surface.Bottom),
                            t.BackgroundTop, t.BackgroundBottom))
                            g.FillPath(fallback, clip);
                    }
                }
                else
                {
                    using (var bg = new LinearGradientBrush(
                        new PointF(0, surface.Top), new PointF(0, surface.Bottom),
                        t.BackgroundTop, t.BackgroundBottom))
                        g.FillPath(bg, clip);
                }

                GraphicsState state = g.Save();
                g.SetClip(clip, CombineMode.Intersect);

                using (var glow = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(Width * 0.48f, 0),
                    Color.FromArgb(0, t.Accent), Color.FromArgb(0, t.Accent)))
                {
                    var blend = new ColorBlend(4);
                    blend.Colors = new[]
                    {
                        Color.FromArgb(0, t.Accent), Color.FromArgb(t.GlowAlpha, t.Accent),
                        Color.FromArgb(t.GlowAlpha / 2, t.Accent), Color.FromArgb(0, t.Accent)
                    };
                    blend.Positions = new[] { 0f, 0.24f, 0.62f, 1f };
                    glow.InterpolationColors = blend;
                    g.FillRectangle(glow, 0, 0, Width, Height);
                }

                // A little of each finish, enough to tell the themes apart in
                // the picker without competing with the label.
                if (t.Finish == ThemeFinish.Aurora)
                {
                    FillRadial(g, Width * 0.83f, Height * 0.32f, Width * 0.28f, Height * 1.25f,
                        Color.FromArgb(74, t.Secondary), Color.FromArgb(0, t.Secondary));
                    using (var band = new LinearGradientBrush(
                        new PointF(Width * 0.58f, -Height), new PointF(Width * 0.98f, Height * 2f),
                        Color.FromArgb(0, t.AccentBright), Color.FromArgb(0, t.Secondary)))
                    {
                        var colors = new ColorBlend(4);
                        colors.Colors = new[]
                        {
                            Color.FromArgb(0, t.AccentBright), Color.FromArgb(42, t.AccentBright),
                            Color.FromArgb(52, t.Secondary), Color.FromArgb(0, t.Secondary)
                        };
                        colors.Positions = new[] { 0f, 0.35f, 0.72f, 1f };
                        band.InterpolationColors = colors;
                        g.FillRectangle(band, Width * 0.56f, 0, Width * 0.42f, Height);
                    }
                }
                else if (t.Finish == ThemeFinish.Blossom)
                {
                    FillRadial(g, Width * 0.84f, Height * 0.56f, Width * 0.30f, Height * 1.15f,
                        Color.FromArgb(95, t.Secondary), Color.FromArgb(0, t.Secondary));
                    using (var petal = new SolidBrush(Color.FromArgb(22, t.Accent)))
                    {
                        g.FillEllipse(petal, Width * 0.72f, Height * 0.19f, Width * 0.15f, Height * 0.62f);
                        g.FillEllipse(petal, Width * 0.79f, Height * 0.42f, Width * 0.12f, Height * 0.45f);
                    }
                }
                else if (t.Finish == ThemeFinish.Canopy)
                {
                    FillRadial(g, Width * 0.87f, Height * 0.28f, Width * 0.26f, Height * 1.1f,
                        Color.FromArgb(80, t.Secondary), Color.FromArgb(0, t.Secondary));
                }
                else if (t.Finish == ThemeFinish.Scanlines)
                {
                    using (var pen = new Pen(Color.FromArgb(14, t.Ink), 1f * _scale))
                    {
                        for (float y = 2f * _scale; y < Height; y += 3f * _scale)
                            g.DrawLine(pen, 0, y, Width, y);
                    }
                    FillRadial(g, Width * 0.86f, Height * 0.32f, Width * 0.25f, Height * 1.1f,
                        Color.FromArgb(42, t.Secondary), Color.FromArgb(0, t.Secondary));
                }
                else if (t.Finish == ThemeFinish.Parchment)
                {
                    FillRadial(g, Width * 0.86f, Height * 0.2f, Width * 0.33f, Height * 1.25f,
                        Color.FromArgb(62, t.Secondary), Color.FromArgb(0, t.Secondary));
                }
                else if (t.Finish == ThemeFinish.Frost)
                {
                    using (var band = new LinearGradientBrush(
                        new PointF(Width * 0.63f, 0), new PointF(Width * 0.98f, Height),
                        Color.FromArgb(0, t.SheenColor), Color.FromArgb(0, t.SheenColor)))
                    {
                        var colors = new ColorBlend(4);
                        colors.Colors = new[]
                        {
                            Color.FromArgb(0, t.SheenColor), Color.FromArgb(76, t.SheenColor),
                            Color.FromArgb(42, t.Secondary), Color.FromArgb(0, t.Secondary)
                        };
                        colors.Positions = new[] { 0f, 0.34f, 0.68f, 1f };
                        band.InterpolationColors = colors;
                        g.FillRectangle(band, Width * 0.56f, 0, Width * 0.42f, Height);
                    }
                }
                else if (t.Finish == ThemeFinish.LiquidGlass)
                {
                    // A fine wet specular arc and diagonal highlight mirror
                    // the overlay's curved rim and reflected silk ribbon.
                    using (var arc = new Pen(Color.FromArgb(116, t.SheenColor), 1.3f * _scale))
                    {
                        RectangleF rim = new RectangleF(surface.X + 2.1f * _scale, surface.Y + 2.1f * _scale,
                            surface.Width - 4.2f * _scale, surface.Height - 4.2f * _scale);
                        g.DrawArc(arc, rim, 188f, 80f);
                    }
                    using (var glint = new SolidBrush(Color.FromArgb(19, t.SheenColor)))
                    {
                        PointF[] shine =
                        {
                            new PointF(Width * 0.18f, surface.Top), new PointF(Width * 0.27f, surface.Top),
                            new PointF(Width * 0.36f, surface.Bottom), new PointF(Width * 0.27f, surface.Bottom)
                        };
                        g.FillPolygon(glint, shine);
                    }
                }
                else if (t.Finish == ThemeFinish.FrostedGlass)
                {
                    // Tiny etched flecks sell the micro-surface while the
                    // actual blur lives in the shared renderer above.
                    using (var fleck = new SolidBrush(Color.FromArgb(20, t.SheenColor)))
                    {
                        for (int i = 0; i < 30; i++)
                        {
                            int gx = (i * 97 + 31) % Math.Max(1, (int)Width);
                            int gy = (int)(surface.Top + 3f * _scale + ((i * 43 + 11) % Math.Max(1, (int)(surface.Height - 6f * _scale))));
                            g.FillEllipse(fleck, gx, gy, 1.25f * _scale, 1.25f * _scale);
                        }
                    }
                }

                using (var sheen = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(0, Height * 0.55f),
                    Color.FromArgb(t.SheenAlpha, t.SheenColor), Color.FromArgb(0, t.SheenColor)))
                    g.FillRectangle(sheen, 0, 0, Width, Height * 0.55f);
                g.Restore(state);

                Color border = t.IsLight
                    ? Color.FromArgb(t.BorderAlpha, t.Ink)
                    : Color.FromArgb(t.BorderAlpha, t.SheenColor);
                using (var pen = new Pen(border, 1f * _scale))
                    g.DrawPath(pen, clip);
            }

            float left = 15f * _scale;
            float centerY = Height * 0.5f;
            using (var accent = new SolidBrush(t.Accent))
                DrawCentered(g, t.Name, _titleFont, accent, left, centerY);
            float titleWidth = Measure(g, t.Name, _titleFont);
            float dividerX = left + titleWidth + 11f * _scale;
            using (var line = new Pen(Color.FromArgb(65, t.Dim), 1f * _scale))
                g.DrawLine(line, dividerX, Height * 0.30f, dividerX, Height * 0.70f);

            left = dividerX + 11f * _scale;
            DrawPiece(g, "FPS", _sampleFont, t.Accent, left, centerY, ref left);
            left += 5f * _scale;
            DrawPiece(g, "144", _sampleFont, t.Ink, left, centerY, ref left);
            left += 13f * _scale;
            DrawPiece(g, "CPU", _sampleFont, t.Dim, left, centerY, ref left);
            left += 4f * _scale;
            DrawPiece(g, "31%", _sampleFont, t.Ink, left, centerY, ref left);
            left += 13f * _scale;
            DrawPiece(g, "GPU", _sampleFont, t.Dim, left, centerY, ref left);
            left += 4f * _scale;
            DrawPiece(g, "97%", _sampleFont, t.Ink, left, centerY, ref left);
            left += 13f * _scale;
            DrawPiece(g, "↓ 1.4 MB/s", _sampleFont, t.Good, left, centerY, ref left);
            left += 10f * _scale;
            DrawPiece(g, "↑ 256 KB/s", _sampleFont, t.AccentBright, left, centerY, ref left);
        }

        private static void DrawCentered(Graphics g, string text, Font font, Brush brush,
            float x, float centerY)
        {
            RectangleF bounds = InkBounds(g, text, font, x);
            using (var fmt = Typographic())
                g.DrawString(text, font, brush,
                    new PointF(x, centerY - (bounds.Top + bounds.Height * 0.5f)), fmt);
        }

        private static void DrawPiece(Graphics g, string text, Font font, Color color,
            float x, float centerY, ref float nextX)
        {
            using (var brush = new SolidBrush(color))
                DrawCentered(g, text, font, brush, x, centerY);
            nextX = x + Measure(g, text, font);
        }

        private static float Measure(Graphics g, string text, Font font)
        {
            using (var fmt = Typographic())
                return g.MeasureString(text, font, 1000, fmt).Width;
        }

        private static RectangleF InkBounds(Graphics g, string text, Font font, float x)
        {
            float width = Measure(g, text, font);
            using (var fmt = Typographic())
            {
                SizeF size = g.MeasureString(text, font, 1000, fmt);
                return new RectangleF(x, 0, width, size.Height);
            }

        }

        private static StringFormat Typographic()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.NoWrap;
            return f;
        }

        private static void FillRadial(Graphics g, float cx, float cy, float rx, float ry,
            Color center, Color edge)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx, cy);
                    brush.CenterColor = center;
                    brush.SurroundColors = new[] { edge };
                    g.FillPath(brush, path);
                }
            }
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0.01f || r.Width <= 0.01f || r.Height <= 0.01f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
