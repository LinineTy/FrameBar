using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace FrameBar
{
    /// <summary>
    /// Copies the pixels currently displayed behind the overlay. The caller is
    /// responsible for temporarily excluding FrameBar's own layered window
    /// from capture, so the sampled image contains the desktop or game behind
    /// it rather than another copy of the bar.
    /// </summary>
    internal static class BackdropCapture
    {
        private const int SRCCOPY = 0x00CC0020;
        private const int CAPTUREBLT = 0x40000000;
        private const int DIB_RGB_COLORS = 0;
        private const int BI_RGB = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public uint biSize;
            public int biWidth;
            public int biHeight;
            public ushort biPlanes;
            public ushort biBitCount;
            public uint biCompression;
            public uint biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public uint biClrUsed;
            public uint biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO
        {
            public BITMAPINFOHEADER bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFO pbmi,
            uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int width, int height,
            IntPtr hdcSrc, int xSrc, int ySrc, int rop);

        /// <summary>Captures an opaque screen region. Returns null when GDI cannot read it.</summary>
        internal static Bitmap Capture(Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return null;
            int w = rect.Width;
            int h = rect.Height;
            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return null;
            IntPtr memDc = CreateCompatibleDC(screenDc);
            if (memDc == IntPtr.Zero)
            {
                ReleaseDC(IntPtr.Zero, screenDc);
                return null;
            }

            var bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h; // top-down rows matching System.Drawing
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = BI_RGB;

            IntPtr bits;
            IntPtr hBitmap = CreateDIBSection(memDc, ref bmi, DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
            if (hBitmap == IntPtr.Zero)
            {
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
                return null;
            }

            IntPtr old = IntPtr.Zero;
            Bitmap result = null;
            try
            {
                old = SelectObject(memDc, hBitmap);
                bool copied = BitBlt(memDc, 0, 0, w, h, screenDc, rect.X, rect.Y, SRCCOPY | CAPTUREBLT);
                if (!copied) return null;

                result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                BitmapData data = result.LockBits(new Rectangle(0, 0, w, h),
                    ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    byte[] row = new byte[w * 4];
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(IntPtr.Add(bits, y * w * 4), row, 0, row.Length);
                        // GDI's screen copy leaves alpha undefined (often zero).
                        // The backdrop is opaque; the renderer controls the glass
                        // transparency itself when it composites the final bitmap.
                        for (int i = 3; i < row.Length; i += 4) row[i] = 255;
                        Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                    }
                }
                finally { result.UnlockBits(data); }
                return result;
            }
            catch
            {
                if (result != null) result.Dispose();
                return null;
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memDc, old);
                DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }
}
