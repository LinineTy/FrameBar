using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace FrameBar
{
    /// <summary>
    /// CPU-only glass optics for the two backdrop-aware themes. GDI+ gives the
    /// project per-pixel layered windows but has no blur or refraction effect;
    /// this small pipeline samples the screen behind the bar, diffuses the
    /// frosted finish, and bends the liquid finish around its curved rim.
    /// No decoder, shader compiler, NuGet package or GPU feature is required.
    /// </summary>
    internal static class GlassRenderer
    {
        internal const int PaddingLogical = 32;

        // Render is called from the UI thread only (overlay timer and settings
        // preview paint). Reuse the large per-frame working buffers instead of
        // allocating several LOH-sized float arrays every 66 ms.
        [ThreadStatic] private static float[] _redScratch;
        [ThreadStatic] private static float[] _greenScratch;
        [ThreadStatic] private static float[] _blueScratch;
        [ThreadStatic] private static byte[] _rowScratch;
        [ThreadStatic] private static Dictionary<long, float[]> _cloudCache;

        internal static int PixelPadding(float scale)
        {
            return Math.Max(8, (int)Math.Ceiling(PaddingLogical * scale));
        }

        internal static bool IsGlassFinish(ThemeFinish finish)
        {
            return finish == ThemeFinish.LiquidGlass || finish == ThemeFinish.FrostedGlass;
        }

        /// <summary>
        /// Renders a surface-sized bitmap. <paramref name="raw"/> is an opaque
        /// screenshot with <paramref name="pad"/> extra pixels on every side so
        /// blur and refraction can read beyond the visible edge of the bar.
        /// </summary>
        internal static Bitmap Render(Bitmap raw, int pad, float radius, ThemeDefinition theme, float scale)
        {
            if (raw == null || theme == null) return null;
            if (pad < 0) pad = 0;
            int rawW = raw.Width;
            int rawH = raw.Height;
            int w = rawW - pad * 2;
            int h = rawH - pad * 2;
            if (w <= 0 || h <= 0) return null;

            int length = rawW * rawH;
            float[] red = EnsureFloats(ref _redScratch, length);
            float[] green = EnsureFloats(ref _greenScratch, length);
            float[] blue = EnsureFloats(ref _blueScratch, length);
            ReadChannels(raw, red, green, blue);
            if (theme.Finish == ThemeFinish.FrostedGlass)
                return RenderFrosted(red, green, blue, rawW, rawH, pad, w, h, theme, scale);
            if (theme.Finish == ThemeFinish.LiquidGlass)
                return RenderLiquid(red, green, blue, rawW, rawH, pad, w, h, radius, theme, scale);
            return null;
        }

        private static float[] EnsureFloats(ref float[] buffer, int length)
        {
            if (buffer == null || buffer.Length < length) buffer = new float[length];
            return buffer;
        }

        private static byte[] EnsureRow(int length)
        {
            if (_rowScratch == null || _rowScratch.Length < length) _rowScratch = new byte[length];
            return _rowScratch;
        }

        /// <summary>
        /// The frost-cloud term only depends on the output pixel coordinates.
        /// Cache it per size so the two Math.Sin calls are not run again for
        /// every frame; several sizes can be live at once (overlay compact/full
        /// and the settings preview), hence a small per-thread dictionary.
        /// </summary>
        private static float[] GetCloudTexture(int w, int h)
        {
            if (_cloudCache == null) _cloudCache = new Dictionary<long, float[]>();
            long key = ((long)w << 32) | (uint)h;
            float[] cloud;
            if (_cloudCache.TryGetValue(key, out cloud)) return cloud;
            cloud = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                    cloud[y * w + x] = (float)(Math.Sin(x * 0.061f + y * 0.173f) *
                        Math.Sin(y * 0.131f - x * 0.023f)) * 1.3f;
            }
            if (_cloudCache.Count >= 12) _cloudCache.Clear();
            _cloudCache[key] = cloud;
            return cloud;
        }

        private static void ReadChannels(Bitmap raw, float[] red, float[] green, float[] blue)
        {
            int w = raw.Width;
            int h = raw.Height;
            BitmapData data = raw.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = w * 4;
                byte[] row = EnsureRow(rowBytes);
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, rowBytes);
                    int dst = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        int i = x * 4;
                        blue[dst + x] = row[i];
                        green[dst + x] = row[i + 1];
                        red[dst + x] = row[i + 2];
                    }
                }
            }
            finally { raw.UnlockBits(data); }
        }

        /// <summary>Three sliding-window box passes approximate a Gaussian while staying O(pixels).</summary>
        private static float[] Blur(float[] source, int w, int h, int radius)
        {
            if (radius <= 0) return (float[])source.Clone();
            float[] current = source;
            int length = w * h;
            for (int pass = 0; pass < 3; pass++)
            {
                float[] horizontal = new float[length];
                float[] prefix = new float[Math.Max(w, h) + 1];
                for (int y = 0; y < h; y++)
                {
                    int row = y * w;
                    prefix[0] = 0f;
                    for (int x = 0; x < w; x++) prefix[x + 1] = prefix[x] + current[row + x];
                    for (int x = 0; x < w; x++)
                    {
                        int left = Math.Max(0, x - radius);
                        int right = Math.Min(w - 1, x + radius);
                        horizontal[row + x] = (prefix[right + 1] - prefix[left]) / (right - left + 1);
                    }
                }

                float[] next = new float[length];
                for (int x = 0; x < w; x++)
                {
                    prefix[0] = 0f;
                    for (int y = 0; y < h; y++) prefix[y + 1] = prefix[y] + horizontal[y * w + x];
                    for (int y = 0; y < h; y++)
                    {
                        int top = Math.Max(0, y - radius);
                        int bottom = Math.Min(h - 1, y + radius);
                        next[y * w + x] = (prefix[bottom + 1] - prefix[top]) / (bottom - top + 1);
                    }
                }
                current = next;
            }
            return current;
        }

        private static float Clamp(float value, float min, float max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float value)
        {
            // Hot per-pixel path: round half up instead of Math.Round's slower
            // banker's rounding. Clamping below preserves the old 0..255 range.
            int n = (int)(value + 0.5f);
            return (byte)(n < 0 ? 0 : (n > 255 ? 255 : n));
        }

        private static Bitmap RenderFrosted(float[] red, float[] green, float[] blue,
            int rawW, int rawH, int pad, int w, int h, ThemeDefinition theme, float scale)
        {
            // A broad diffusion turns readable background shapes into soft
            // colour wash; fine deterministic grain and a milky leaky layer on
            // top give the frosted finish its etched, non-plastic feel. For a
            // blur this wide, averaging 4x4 source blocks first is visually
            // identical but uses a tiny fraction of the CPU and memory.
            int factor = Math.Max(2, (int)Math.Round(4f * scale));
            int lowW = (rawW + factor - 1) / factor;
            int lowH = (rawH + factor - 1) / factor;
            float[] lowR = new float[lowW * lowH];
            float[] lowG = new float[lowW * lowH];
            float[] lowB = new float[lowW * lowH];
            for (int ly = 0; ly < lowH; ly++)
            {
                int y0 = ly * factor;
                int y1 = Math.Min(rawH, y0 + factor);
                for (int lx = 0; lx < lowW; lx++)
                {
                    int x0 = lx * factor;
                    int x1 = Math.Min(rawW, x0 + factor);
                    float sr = 0f, sg = 0f, sb = 0f;
                    int count = 0;
                    for (int y = y0; y < y1; y++)
                    {
                        int i = y * rawW + x0;
                        for (int x = x0; x < x1; x++, i++)
                        {
                            sr += red[i];
                            sg += green[i];
                            sb += blue[i];
                            count++;
                        }
                    }
                    int li = ly * lowW + lx;
                    lowR[li] = sr / count;
                    lowG[li] = sg / count;
                    lowB[li] = sb / count;
                }
            }
            float sigmaLow = 9.5f * scale / factor;
            int radius = Math.Max(1, (int)Math.Round(Math.Sqrt(sigmaLow * sigmaLow + 0.25f) - 0.5f));
            float[] br = Blur(lowR, lowW, lowH, radius);
            float[] bg = Blur(lowG, lowW, lowH, radius);
            float[] bb = Blur(lowB, lowW, lowH, radius);
            float[] cloudTexture = GetCloudTexture(w, h);
            const float transmission = 0.27f;
            var output = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData data = output.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = w * 4;
                byte[] row = EnsureRow(rowBytes);
                for (int y = 0; y < h; y++)
                {
                    float v = h > 1 ? y / (float)(h - 1) : 0f;
                    float tr = theme.BackgroundTop.R + (theme.BackgroundBottom.R - theme.BackgroundTop.R) * v;
                    float tg = theme.BackgroundTop.G + (theme.BackgroundBottom.G - theme.BackgroundTop.G) * v;
                    float tb = theme.BackgroundTop.B + (theme.BackgroundBottom.B - theme.BackgroundTop.B) * v;
                    for (int x = 0; x < w; x++)
                    {
                        float fx = ((x + pad) + 0.5f) / factor - 0.5f;
                        float fy = ((y + pad) + 0.5f) / factor - 0.5f;
                        float diffuseR = SampleChannel(br, lowW, lowH, fx, fy);
                        float diffuseG = SampleChannel(bg, lowW, lowH, fx, fy);
                        float diffuseB = SampleChannel(bb, lowW, lowH, fx, fy);
                        uint hash = unchecked((uint)(x * 374761393 + y * 668265263) ^ 0x9E3779B9u);
                        hash ^= hash >> 13;
                        hash = unchecked(hash * 1274126177u);
                        hash ^= hash >> 16;
                        float fine = ((hash & 0xFFFF) / 65535f - 0.5f) * 4.8f;
                        float coarse = (((hash >> 16) & 0xFF) / 255f - 0.5f) * 2.4f;
                        // A thin, slow frost-cloud undulation breaks up the flat
                        // milkiness without showing any readable pattern.
                        float grain = fine + coarse + cloudTexture[y * w + x];
                        float r = tr + (diffuseR - tr) * transmission + grain;
                        float g = tg + (diffuseG - tg) * transmission + grain;
                        float b = tb + (diffuseB - tb) * transmission + grain;
                        int o = x * 4;
                        row[o] = ToByte(b);
                        row[o + 1] = ToByte(g);
                        row[o + 2] = ToByte(r);
                        row[o + 3] = 255;
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
                }
            }
            finally { output.UnlockBits(data); }
            return output;
        }

        private static float RoundedRectDistance(float px, float py, float w, float h, float radius)
        {
            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            radius = Math.Min(radius, Math.Min(halfW, halfH));
            float qx = Math.Abs(px - halfW) - (halfW - radius);
            float qy = Math.Abs(py - halfH) - (halfH - radius);
            float ax = Math.Max(qx, 0f);
            float ay = Math.Max(qy, 0f);
            return (float)(Math.Sqrt(ax * ax + ay * ay) + Math.Min(Math.Max(qx, qy), 0f) - radius);
        }

        private static float SampleChannel(float[] image, int w, int h, float x, float y)
        {
            x = Clamp(x, 0f, w - 1f);
            y = Clamp(y, 0f, h - 1f);
            int x0 = (int)x;
            int y0 = (int)y;
            int x1 = Math.Min(w - 1, x0 + 1);
            int y1 = Math.Min(h - 1, y0 + 1);
            float fx = x - x0;
            float fy = y - y0;
            int i = y0 * w + x0;
            float top = image[i] + (image[i + (x1 - x0)] - image[i]) * fx;
            int j = y1 * w + x0;
            float bottom = image[j] + (image[j + (x1 - x0)] - image[j]) * fx;
            return top + (bottom - top) * fy;
        }

        private static Bitmap RenderLiquid(float[] red, float[] green, float[] blue,
            int rawW, int rawH, int pad, int w, int h, float radius, ThemeDefinition theme, float scale)
        {
            // The signature effect is sampled from the rounded-rectangle
            // distance field: near the rim pixels pull inward like a convex
            // droplet, with red and blue bending by slightly different amounts
            // for liquid dispersion. Bilinear sampling of the antialiased
            // desktop capture keeps the lens crisp without a pre-blur pass.
            float[] br = red;
            float[] bg = green;
            float[] bb = blue;
            float lensWidth = Math.Max(8f, Math.Min(19f * scale, Math.Min(w, h) * 0.56f));
            float maxShift = Math.Max(3f, Math.Min(10.5f * scale, h * 0.34f));
            float rimWidth = Math.Max(2.2f, 3.6f * scale);
            var output = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData data = output.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int rowBytes = w * 4;
                byte[] row = EnsureRow(rowBytes);
                for (int y = 0; y < h; y++)
                {
                    float v = h > 1 ? y / (float)(h - 1) : 0f;
                    float tintR = theme.BackgroundTop.R + (theme.BackgroundBottom.R - theme.BackgroundTop.R) * v;
                    float tintG = theme.BackgroundTop.G + (theme.BackgroundBottom.G - theme.BackgroundTop.G) * v;
                    float tintB = theme.BackgroundTop.B + (theme.BackgroundBottom.B - theme.BackgroundTop.B) * v;
                    for (int x = 0; x < w; x++)
                    {
                        float px = x + 0.5f;
                        float py = y + 0.5f;
                        float sdf = RoundedRectDistance(px, py, w, h, radius);
                        float dist = -sdf;
                        float nx = 0f, ny = 0f;
                        if (dist < lensWidth)
                        {
                            float ex = 0.8f;
                            float gx = RoundedRectDistance(px + ex, py, w, h, radius) -
                                RoundedRectDistance(px - ex, py, w, h, radius);
                            float gy = RoundedRectDistance(px, py + ex, w, h, radius) -
                                RoundedRectDistance(px, py - ex, w, h, radius);
                            float gl = (float)Math.Sqrt(gx * gx + gy * gy);
                            if (gl > 0.0001f) { nx = gx / gl; ny = gy / gl; }
                        }

                        float t = Clamp(1f - dist / lensWidth, 0f, 1f);
                        float strength = t * t * (3f - 2f * t) * maxShift;
                        float sx = x + pad - nx * strength;
                        float sy = y + pad - ny * strength;
                        float sr = SampleChannel(br, rawW, rawH,
                            x + pad - nx * strength * 1.085f, y + pad - ny * strength * 1.085f);
                        float sg = SampleChannel(bg, rawW, rawH, sx, sy);
                        float sb = SampleChannel(bb, rawW, rawH,
                            x + pad - nx * strength * 0.865f, y + pad - ny * strength * 0.865f);

                        // Keep the dark glass readable over bright desktops:
                        // dark scenes pass through more freely, bright scenes
                        // receive more of the deep blue tint. This is local,
                        // so glass over a mixed bright/dark backdrop still has
                        // a lively transparent edge.
                        float luma = (0.2126f * sr + 0.7152f * sg + 0.0722f * sb) / 255f;
                        float tintDrive = SmoothStep(0.07f, 0.72f, luma);
                        float transmission = 0.52f - 0.30f * tintDrive;
                        float r = tintR + (sr - tintR) * transmission;
                        float g = tintG + (sg - tintG) * transmission;
                        float b = tintB + (sb - tintB) * transmission;

                        // Glossy caustic along the top/left arc plus a cooler
                        // reflected rim at the opposite edge makes the surface
                        // read as a thick curved liquid lens.
                        float highlight = 0f, cool = 0f;
                        if (dist < rimWidth * 5.5f)
                        {
                            float fall = Clamp(1f - Math.Max(0f, dist) / (rimWidth * 5.5f), 0f, 1f);
                            float rim = fall * fall;
                            float lit = Math.Max(0f, -nx * 0.30f - ny * 0.95f);
                            highlight = lit * lit * rim * 0.82f;
                            float back = Math.Max(0f, nx * 0.55f + ny * 0.84f);
                            cool = back * back * rim * 0.32f;
                        }
                        r += theme.SheenColor.R * highlight + theme.Accent.R * cool * 0.62f;
                        g += theme.SheenColor.G * highlight + theme.Accent.G * cool * 0.62f;
                        b += theme.SheenColor.B * highlight + theme.Accent.B * cool * 0.62f;
                        // Tiny sparkle grain keeps the liquid from looking like
                        // a plain gradient under very dark wallpapers.
                        float sparkle = ((((x * 73856093) ^ (y * 19349663)) & 0xFF) / 255f - 0.5f) * 0.9f;
                        int o = x * 4;
                        row[o] = ToByte(b + sparkle);
                        row[o + 1] = ToByte(g + sparkle);
                        row[o + 2] = ToByte(r + sparkle);
                        row[o + 3] = 255;
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
                }
            }
            finally { output.UnlockBits(data); }
            return output;
        }

        /// <summary>
        /// Deterministic, colourful light scene used by --preview and as a
        /// graceful fallback when desktop capture is unavailable. It is not
        /// shown during normal operation: live glass always samples what is
        /// actually behind FrameBar.
        /// </summary>
        internal static Bitmap CreatePreviewBackdrop(int surfaceW, int surfaceH, int pad,
            ThemeDefinition theme, float scale, bool subdued = false)
        {
            int w = surfaceW + pad * 2;
            int h = surfaceH + pad * 2;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(subdued ? Color.FromArgb(22, 28, 34) : Color.FromArgb(7, 13, 32));
                bool liquid = theme.Finish == ThemeFinish.LiquidGlass;
                using (var ground = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(w, h),
                    subdued
                        ? (liquid ? Color.FromArgb(17, 27, 40) : Color.FromArgb(46, 64, 77))
                        : (liquid ? Color.FromArgb(8, 16, 46) : Color.FromArgb(23, 54, 90)),
                    subdued
                        ? (liquid ? Color.FromArgb(38, 36, 42) : Color.FromArgb(111, 92, 84))
                        : (liquid ? Color.FromArgb(40, 19, 72) : Color.FromArgb(139, 55, 81))))
                    g.FillRectangle(ground, 0, 0, w, h);

                if (liquid)
                {
                    if (subdued)
                    {
                        // A quiet workshop palette for the settings preview:
                        // muted petrol, slate, clay and old gold instead of a
                        // saturated neon demo scene.
                        Blob(g, w * 0.13f, h * 0.20f, w * 0.21f, h * 1.45f, Color.FromArgb(190, 36, 119, 130));
                        Blob(g, w * 0.36f, h * 0.96f, w * 0.24f, h * 1.12f, Color.FromArgb(165, 71, 95, 138));
                        Blob(g, w * 0.62f, h * 0.08f, w * 0.20f, h * 1.05f, Color.FromArgb(160, 117, 87, 82));
                        Blob(g, w * 0.82f, h * 0.28f, w * 0.20f, h * 1.25f, Color.FromArgb(175, 160, 112, 75));
                        Blob(g, w * 0.95f, h * 0.84f, w * 0.14f, h * 1.02f, Color.FromArgb(160, 172, 148, 103));
                    }
                    else
                    {
                    // Cool prism light with warm embers crossing the right end.
                    Blob(g, w * 0.13f, h * 0.20f, w * 0.21f, h * 1.45f, Color.FromArgb(250, 9, 200, 224));
                    Blob(g, w * 0.36f, h * 0.96f, w * 0.24f, h * 1.12f, Color.FromArgb(230, 89, 91, 255));
                    Blob(g, w * 0.62f, h * 0.08f, w * 0.20f, h * 1.05f, Color.FromArgb(235, 72, 133, 255));
                    Blob(g, w * 0.82f, h * 0.28f, w * 0.20f, h * 1.25f, Color.FromArgb(255, 255, 113, 100));
                    Blob(g, w * 0.95f, h * 0.84f, w * 0.14f, h * 1.02f, Color.FromArgb(255, 255, 205, 111));
                    using (var silk = new LinearGradientBrush(
                        new PointF(w * 0.53f, 0), new PointF(w * 0.78f, 0),
                        Color.FromArgb(0, 220, 255, 255), Color.FromArgb(0, 220, 255, 255)))
                    {
                        var blend = new ColorBlend(4);
                        blend.Colors = new[]
                        {
                            Color.FromArgb(0, 220, 255, 255), Color.FromArgb(110, 220, 255, 255),
                            Color.FromArgb(48, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)
                        };
                        blend.Positions = new[] { 0f, 0.34f, 0.68f, 1f };
                        silk.InterpolationColors = blend;
                        PointF[] ribbon =
                        {
                            new PointF(w * 0.52f, -h * 0.25f), new PointF(w * 0.60f, -h * 0.25f),
                            new PointF(w * 0.83f, h * 1.25f), new PointF(w * 0.75f, h * 1.25f)
                        };
                        g.FillPolygon(silk, ribbon);
                    }
                    }
                }
                else
                {
                    if (subdued)
                    {
                        // Soft archival pastels: warm stone, muted sage, dusty
                        // blue and clay. They become a creamy frosted wash.
                        Blob(g, w * 0.10f, h * 0.16f, w * 0.19f, h * 1.45f, Color.FromArgb(205, 100, 154, 164));
                        Blob(g, w * 0.31f, h * 0.86f, w * 0.23f, h * 1.18f, Color.FromArgb(215, 214, 185, 135));
                        Blob(g, w * 0.56f, h * 0.12f, w * 0.22f, h * 1.08f, Color.FromArgb(200, 193, 142, 137));
                        Blob(g, w * 0.80f, h * 0.74f, w * 0.23f, h * 1.25f, Color.FromArgb(190, 123, 163, 139));
                        Blob(g, w * 0.96f, h * 0.18f, w * 0.13f, h * 1.24f, Color.FromArgb(200, 151, 139, 163));
                    }
                    else
                    {
                    // A warm, saturated backdrop diffuses into an opalescent
                    // milky wash behind the frosted finish.
                    Blob(g, w * 0.10f, h * 0.16f, w * 0.19f, h * 1.45f, Color.FromArgb(240, 27, 185, 205));
                    Blob(g, w * 0.31f, h * 0.86f, w * 0.23f, h * 1.18f, Color.FromArgb(250, 255, 180, 75));
                    Blob(g, w * 0.56f, h * 0.12f, w * 0.22f, h * 1.08f, Color.FromArgb(235, 255, 109, 155));
                    Blob(g, w * 0.80f, h * 0.74f, w * 0.23f, h * 1.25f, Color.FromArgb(235, 68, 222, 160));
                    Blob(g, w * 0.96f, h * 0.18f, w * 0.13f, h * 1.24f, Color.FromArgb(245, 143, 125, 255));
                    }
                }
            }
            return bmp;
        }

        private static void Blob(Graphics g, float cx, float cy, float rx, float ry, Color core)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx, cy);
                    brush.CenterColor = core;
                    brush.SurroundColors = new[] { Color.FromArgb(0, core) };
                    brush.FocusScales = new PointF(0.28f, 0.28f);
                    g.FillPath(brush, path);
                }
            }
        }
    }
}
