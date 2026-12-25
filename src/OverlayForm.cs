using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace FrameBar
{
    internal sealed class OverlayForm : Form
    {
        // Logical layout units (96 dpi). The window also has a transparent rim
        // for the soft shadow; the visible bar begins at (Rim, Rim).
        private const float FullHeight = 78f;
        private const float FullFpsWidth = 380f;
        private const float FullGap = 12f;
        private const float FullPadLeft = 22f;
        private const float FullPadRight = 22f;
        // The docked view is a single slim row. Its width follows the selected
        // fields and its height is configurable (logical pixels at 96 dpi).
        private const float CompactDesignHeight = 30f;
        private const float CompactGap = 6.5f;
        private const float CompactPad = 9f;
        private const float CompactFpsChartWidth = 54f;
        private const float CompactFpsChartGap = 5f;
        private const float CompactFpsChartHeight = 16f;
        private const float Rim = 16f;
        private const int HotKeyId = 0x4642;
        private const int VisibilityHotKeyId = 0x4643;

        private enum RowKind
        {
            Fps,
            FrameTime,
            Low,
            Cpu,
            Gpu,
            Ram,
            Time,
            Network
        }

        private sealed class RowSection
        {
            public RowKind Kind;
            public float X;
            public float Width;
        }

        private readonly Options _opts;
        private readonly bool _demo;
        private readonly bool _isAdmin;
        private AppSettings _settings;
        private readonly float _s;
        private readonly float _m;
        private readonly bool _hadPosition;
        private readonly List<RowSection> _compactSections = new List<RowSection>();
        private readonly List<RowSection> _fullSections = new List<RowSection>();
        private float _compactW;
        private float _fullW;
        private bool _exiting;
        private bool _hidden;
        private bool _settingsOpen;
        private bool _visibilityHotkeyRegistered;
        private string _visibilityHotkeyName = "";

        private bool _autoMini;
        private bool _gameOnly;
        private bool _viewportMini;
        private bool _locked = true;
        private bool _dragging;
        private bool _dragMoved;
        private Point _dragOffset;
        private bool _unlockTipShown;
        private int _tickCount;

        private Font _fLabel;
        private Font _fLabelSmall;
        private Font _fFps;
        private Font _fValue;
        private Font _fSysValue;
        private Font _fUnit;
        private Font _fPlaceholder;
        private Font _fCompactLabel;
        private Font _fCompactValue;
        private Font _fCompactFps;
        private Font _fCompactUnit;
        private Font _fCompactTime;
        private Font _fCompactStatus;
        private Font _fNetValue;
        private Bitmap _staticLayer;
        private bool _staticMini;
        private bool _staticLocked;
        private Bitmap _frameBitmap;
        private byte[] _framePixels;
        private Bitmap _glassSurface;
        private Timer _glassTimer;
        private bool _renderingPreview;
        private Bitmap _glassChrome;
        private Bitmap _glassShadowCache;
        private bool _glassChromeMini;
        private bool _glassChromeLocked;
        private string _glassChromeTheme = "";

        private NotifyIcon _tray;
        private ContextMenuStrip _menu;
        private ToolStripMenuItem _lockItem;
        private ToolStripMenuItem _visibilityItem;
        private ToolStripMenuItem _settingsItem;
        private ToolStripMenuItem _themeItem;
        private ToolStripMenuItem _autoMiniItem;
        private ToolStripMenuItem _gameOnlyItem;
        private ToolStripMenuItem _centerItem;
        private ToolStripMenuItem _captureItem;
        private ToolStripMenuItem _startupItem;
        private ToolStripMenuItem _aboutItem;
        private ToolStripMenuItem _licenseItem;
        private ToolStripMenuItem _logItem;
        private ToolStripMenuItem _copyDiagnosticsItem;
        private ToolStripMenuItem _exitItem;
        private Timer _timer;
        private ToolStripDropDown _openMenu;

        private SystemSampler _sampler;
        private PresentMonCapture _capture;
        private NetworkMonitor _networkMonitor;
        private volatile NetworkSample _netSample = NetworkSample.Sampling();
        private DateTime? _previewWallTime;
        private readonly FrameStore _frames = new FrameStore();
        private readonly List<float> _history = new List<float>();
        private readonly Stopwatch _clock = new Stopwatch();
        private int _hotkeyVk;
        private string _hotkeyName = "";

        private int _targetPid;
        private string _targetName = "";
        private string _targetDisplay = "";
        private int _candidatePid;
        private string _candidateName = "";
        private int _candidateTicks;
        private int _diagForegroundPid = -1;
        private string _diagForegroundVerdict = "";
        private string _diagLastProblem = "";
        private bool _diagFirstFrameSeen;
        private bool _diagNoFrameWarned;
        private int _diagCaptureStartTick;
        private int _statPid;
        private int _invalidTicks;
        private string _captureProblem = "";
        private int _retriesLeft;
        private int _retryInTicks;
        private string _helperPath;
        private FrameStat _lastStat;
        private float _cpu = -1f;
        private float _gpu = -1f;
        private float _ram = -1f;

        public OverlayForm(Options opts, bool isAdmin)
        {
            TraceLog.Write("ctor start");
            _opts = opts;
            _demo = opts.Demo;
            _isAdmin = isAdmin;
            Text = "FrameBar";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(10, 16, 25);
            DoubleBuffered = true;
            Cursor = Cursors.Default;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                _s = g.DpiX / 96f;
            if (_s <= 0f) _s = 1f;
            _m = Rim * _s;

            _settings = _demo ? new AppSettings() : AppSettings.Load();
            if (ThemeCatalog.IsKnown(_opts.Theme)) _settings.Theme = ThemeCatalog.Get(_opts.Theme).Id;
            InitFonts();
            TraceLog.Write("ctor fonts");
            _hadPosition = _settings.HasPosition;
            _autoMini = _settings.AutoMini;
            _gameOnly = _settings.GameOnly;

            ApplyInitialGeometry();
            TraceLog.Write("ctor geometry " + Bounds);
            BuildTray();
            TraceLog.Write("ctor tray");
            _clock.Start();
            DiagnosticLog.Info("叠加层初始化：管理员=" + _isAdmin + "，演示=" + _demo +
                "，位置=" + Bounds + "，DPI缩放=" + _s.ToString("0.##", CultureInfo.InvariantCulture));
            DiagnosticLog.Info("屏幕：" + DescribeScreens());
            DiagnosticLog.Info("设置：主题=" + _settings.Theme + "，显示FPS=" + _settings.ShowFps +
                "，只跟随前台游戏=" + _gameOnly + "，自动单行=" + _autoMini +
                "，FPS折线=" + _settings.ShowFpsSparkline);
        }

        private void InitFonts()
        {
            _fLabel = MakeFont("Segoe UI Semibold", 10.0f);
            _fLabelSmall = MakeFont("Segoe UI Semibold", 9.0f);
            _fFps = MakeFont("Bahnschrift SemiBold", 42.0f);
            _fValue = MakeFont("Bahnschrift SemiBold", 24.0f);
            _fSysValue = MakeFont("Bahnschrift SemiBold", 20.5f);
            _fUnit = MakeFont("Segoe UI Semibold", 9.7f);
            _fPlaceholder = new Font("Microsoft YaHei UI", 9.8f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            _fNetValue = MakeFont("Microsoft YaHei UI", 17.1f);
            InitCompactFonts();
            RecomputeLayout();
        }

        private void InitCompactFonts()
        {
            Font[] old = { _fCompactLabel, _fCompactValue, _fCompactFps, _fCompactUnit,
                _fCompactTime, _fCompactStatus };
            _fCompactLabel = _fCompactValue = _fCompactFps = _fCompactUnit =
                _fCompactTime = _fCompactStatus = null;
            foreach (Font font in old) { try { if (font != null) font.Dispose(); } catch { } }
            float k = CompactHeight / CompactDesignHeight;
            _fCompactLabel = MakeFont("Segoe UI Semibold", 9.0f * k);
            _fCompactValue = MakeFont("Bahnschrift SemiBold", 15.4f * k);
            _fCompactFps = MakeFont("Bahnschrift SemiBold", 18.2f * k);
            _fCompactUnit = MakeFont("Segoe UI Semibold", 9.0f * k);
            _fCompactTime = MakeFont("Bahnschrift", 15.4f * k);
            _fCompactStatus = MakeFont("Microsoft YaHei UI", 12.0f * k);
        }

        private float CompactHeight
        {
            get
            {
                return Math.Max(AppSettings.MinCompactHeight,
                    Math.Min(AppSettings.MaxCompactHeight, _settings.CompactHeight));
            }
        }

        private float CompactScale
        {
            get { return CompactHeight / CompactDesignHeight; }
        }

        private float CompactCornerRadius
        {
            get { return CompactHeight * Palette.CompactCornerFactor; }
        }

        // The overlay's complete palette lives in ThemeCatalog. These aliases
        // keep the many drawing routines terse while making every one of them
        // follow the live theme rather than hard-coded RGB values.
        private ThemeDefinition Palette
        {
            get { return ThemeCatalog.Get(_settings.Theme); }
        }

        private Color Ink { get { return Palette.Ink; } }
        private Color Dim { get { return Palette.Dim; } }
        private Color Faint { get { return Palette.Faint; } }
        private Color Accent { get { return Palette.Accent; } }
        private Color AccentBright { get { return Palette.AccentBright; } }
        private Color Warn { get { return Palette.Warn; } }
        private Color Bad { get { return Palette.Bad; } }
        private Color Good { get { return Palette.Good; } }

        private int CurrentOpacity
        {
            get
            {
                return Math.Max(AppSettings.MinOpacity,
                    Math.Min(AppSettings.MaxOpacity, _settings.Opacity));
            }
        }

        private Font MakeFont(string family, float pixelSize)
        {
            try { return new Font(family, pixelSize * _s, FontStyle.Regular, GraphicsUnit.Pixel); }
            catch { return new Font("Segoe UI", pixelSize * _s, FontStyle.Regular, GraphicsUnit.Pixel); }
        }

        private List<RowKind> SelectedRowKinds()
        {
            var kinds = new List<RowKind>();
            if (_settings.ShowFps) kinds.Add(RowKind.Fps);
            if (_settings.ShowFrameTime) kinds.Add(RowKind.FrameTime);
            if (_settings.ShowLow) kinds.Add(RowKind.Low);
            if (_settings.ShowCpu) kinds.Add(RowKind.Cpu);
            if (_settings.ShowRam) kinds.Add(RowKind.Ram);
            if (_settings.ShowGpu) kinds.Add(RowKind.Gpu);
            if (_settings.ShowTime) kinds.Add(RowKind.Time);
            if (_settings.ShowNetwork) kinds.Add(RowKind.Network);
            return kinds;
        }

        private List<RowKind> FullRowKinds()
        {
            // Expanding always reveals the complete dashboard. The checkboxes
            // in the settings dialog choose which readings fit in the slim row.
            return new List<RowKind>
            {
                RowKind.Fps, RowKind.FrameTime, RowKind.Low, RowKind.Cpu,
                RowKind.Ram, RowKind.Gpu, RowKind.Time, RowKind.Network
            };
        }

        private float MeasureLogical(Graphics g, string text, Font font)
        {
            return g.MeasureString(text, font, 1000, Typographic()).Width / _s;
        }

        private float CompactWidthFor(Graphics g, RowKind kind)
        {
            switch (kind)
            {
                case RowKind.Fps:
                    float fpsWidth = MeasureLogical(g, "FPS", _fCompactLabel) + 3.4f +
                        CompactFpsValueWidth(g);
                    if (_settings.ShowFpsSparkline)
                        fpsWidth += (CompactFpsChartGap + CompactFpsChartWidth) * CompactScale;
                    return fpsWidth;
                case RowKind.FrameTime:
                    return Math.Max(MeasureLogical(g, "99.9", _fCompactValue), MeasureLogical(g, "—", _fCompactValue)) +
                        2.6f + MeasureLogical(g, "ms", _fCompactUnit);
                case RowKind.Low:
                    return MeasureLogical(g, "1%", _fCompactLabel) + 3.2f +
                        Math.Max(MeasureLogical(g, "888", _fCompactValue), MeasureLogical(g, "—", _fCompactValue));
                case RowKind.Cpu:
                    return MeasureLogical(g, "CPU", _fCompactLabel) + 3.2f +
                        MeasureLogical(g, "100", _fCompactValue) + 1.8f + MeasureLogical(g, "%", _fCompactUnit);
                case RowKind.Gpu:
                    return MeasureLogical(g, "GPU", _fCompactLabel) + 3.2f +
                        MeasureLogical(g, "100", _fCompactValue) + 1.8f + MeasureLogical(g, "%", _fCompactUnit);
                case RowKind.Ram:
                    return MeasureLogical(g, "RAM", _fCompactLabel) + 3.2f +
                        MeasureLogical(g, "100", _fCompactValue) + 1.8f + MeasureLogical(g, "%", _fCompactUnit);
                case RowKind.Time:
                    return MeasureLogical(g, FormatTime(new DateTime(2026, 12, 24, 23, 59, 58),
                        _settings.Use24Hour, _settings.ShowSeconds), _fCompactTime);
                case RowKind.Network:
                    return MeasureLogical(g, "↓ 1023 KB/s", _fCompactStatus) + 4f +
                        MeasureLogical(g, "↑ 1023 KB/s", _fCompactStatus);
                default:
                    return 0f;
            }
        }

        private float CompactFpsValueWidth(Graphics g)
        {
            return Math.Max(MeasureLogical(g, "888", _fCompactFps),
                MeasureLogical(g, "—", _fCompactFps));
        }

        private float FullWidthFor(Graphics g, RowKind kind)
        {
            switch (kind)
            {
                case RowKind.Fps:
                    return FullFpsWidth;
                case RowKind.FrameTime:
                    return Math.Max(94f, MeasureLogical(g, "FRAME TIME", _fLabel) + 16f);
                case RowKind.Low:
                    return Math.Max(78f, MeasureLogical(g, "1% LOW", _fLabel) + 12f);
                case RowKind.Cpu:
                case RowKind.Gpu:
                case RowKind.Ram:
                    return 80f;
                case RowKind.Time:
                    string maxTime = FormatTime(new DateTime(2026, 12, 24, 23, 59, 58),
                        _settings.Use24Hour, _settings.ShowSeconds);
                    return Math.Max(MeasureLogical(g, "时间", _fLabel),
                        MeasureLogical(g, maxTime, _fValue)) + 5f;
                case RowKind.Network:
                    return Math.Max(MeasureLogical(g, "网速", _fLabel),
                        MeasureLogical(g, "↓ 1023 KB/s", _fNetValue) + 8f +
                        MeasureLogical(g, "↑ 1023 KB/s", _fNetValue)) + 5f;
                default:
                    return 0f;
            }
        }

        private void RecomputeLayout()
        {
            if (_fCompactLabel == null || _fCompactValue == null || _fCompactFps == null ||
                _fCompactUnit == null || _fCompactTime == null || _fCompactStatus == null || _fNetValue == null)
                return;
            _compactSections.Clear();
            _fullSections.Clear();
            using (var bmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                SetupQuality(g);
                List<RowKind> kinds = SelectedRowKinds();

                float x = CompactPad;
                bool first = true;
                for (int i = 0; i < kinds.Count; i++)
                {
                    RowKind kind = kinds[i];
                    if (!first) x += CompactGap;
                    float width = CompactWidthFor(g, kind);
                    _compactSections.Add(new RowSection { Kind = kind, X = x, Width = width });
                    x += width;
                    first = false;
                }
                _compactW = (float)Math.Ceiling(x + CompactPad);

                List<RowKind> fullKinds = FullRowKinds();
                float fx = FullPadLeft;
                first = true;
                for (int i = 0; i < fullKinds.Count; i++)
                {
                    RowKind kind = fullKinds[i];
                    if (!first) fx += FullGap;
                    float width = FullWidthFor(g, kind);
                    _fullSections.Add(new RowSection { Kind = kind, X = fx, Width = width });
                    fx += width;
                    first = false;
                }
                _fullW = (float)Math.Ceiling(fx + FullPadRight);
            }
        }

        internal static string FormatTime(DateTime now, bool use24Hour, bool showSeconds)
        {
            string format;
            if (use24Hour) format = showSeconds ? "HH:mm:ss" : "HH:mm";
            else format = showSeconds ? "h:mm:ss tt" : "h:mm tt";
            return now.ToString(format, CultureInfo.InvariantCulture);
        }

        internal static string FormatRate(double bytesPerSecond)
        {
            if (double.IsNaN(bytesPerSecond) || double.IsInfinity(bytesPerSecond) || bytesPerSecond <= 0)
                return "0 B/s";
            if (bytesPerSecond < 1024) return bytesPerSecond.ToString("0", CultureInfo.InvariantCulture) + " B/s";
            if (bytesPerSecond < 1024.0 * 1024.0)
            {
                double kb = bytesPerSecond / 1024.0;
                return kb.ToString(kb < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " KB/s";
            }
            if (bytesPerSecond < 1024.0 * 1024.0 * 1024.0)
            {
                double mb = bytesPerSecond / (1024.0 * 1024.0);
                return mb.ToString(mb < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " MB/s";
            }
            double gb = bytesPerSecond / (1024.0 * 1024.0 * 1024.0);
            return gb.ToString(gb < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " GB/s";
        }

        internal static string FormatNetworkText(NetworkSample sample)
        {
            if (sample == null || sample.State == NetworkState.Sampling) return "测速中";
            if (sample.State == NetworkState.NoLink) return "无网络";
            if (sample.State == NetworkState.Unavailable) return "读取失败";
            return "↓ " + FormatRate(sample.DownloadBytesPerSecond) + "  ↑ " + FormatRate(sample.UploadBytesPerSecond);
        }

        private Color NetworkStatusColor(NetworkState state)
        {
            if (state == NetworkState.Ready) return Ink;
            if (state == NetworkState.Sampling) return Accent;
            return Bad;
        }

        private DateTime DisplayTime
        {
            get { return _previewWallTime ?? DateTime.Now; }
        }

        private void StartNetworkMonitor()
        {
            if (_networkMonitor != null)
            {
                try { _networkMonitor.Dispose(); } catch { }
                _networkMonitor = null;
            }
            if (_demo)
            {
                _netSample = DemoNetworkSample(_clock.Elapsed.TotalSeconds);
                return;
            }
            _netSample = NetworkSample.Sampling();
            if (_settings.ShowNetwork)
                _networkMonitor = new NetworkMonitor(_settings.NetIntervalMs);
        }

        private void DisposeStaticLayer()
        {
            if (_staticLayer != null)
            {
                try { _staticLayer.Dispose(); } catch { }
                _staticLayer = null;
            }
            // The decorative rim, static labels and soft shadow do not depend
            // on the moving backdrop. Callers dispose them only when geometry,
            // theme or lock state changes; glass frames reuse the caches.
            DisposeGlassChrome();
        }

        private void DisposeGlassChrome()
        {
            if (_glassChrome != null)
            {
                try { _glassChrome.Dispose(); } catch { }
                _glassChrome = null;
            }
            if (_glassShadowCache != null)
            {
                try { _glassShadowCache.Dispose(); } catch { }
                _glassShadowCache = null;
            }
            _glassChromeTheme = "";
        }

        private void DisposeGlassSurface()
        {
            if (_glassSurface != null)
            {
                try { _glassSurface.Dispose(); } catch { }
                _glassSurface = null;
            }
        }

        private int GlassSurfaceWidth()
        {
            float logical = _viewportMini ? _compactW : _fullW;
            return Math.Max(1, (int)Math.Round(logical * _s));
        }

        private int GlassSurfaceHeight()
        {
            float logical = _viewportMini ? CompactHeight : FullHeight;
            return Math.Max(1, (int)Math.Round(logical * _s));
        }

        private float GlassCornerRadius()
        {
            ThemeDefinition theme = Palette;
            float logical = _viewportMini ? CompactCornerRadius : theme.FullCornerRadius;
            return logical * _s;
        }

        /// <summary>
        /// Samples the pixels directly behind the bar and renders the chosen
        /// glass finish. The window is excluded from screen capture only for
        /// the instant required to read the desktop; its previous capture
        /// affinity is restored before returning, so the overlay remains
        /// visible to recording and screenshot tools at all other times.
        /// </summary>
        private void RefreshLiveGlassSurface()
        {
            ThemeDefinition theme = Palette;
            int w = GlassSurfaceWidth();
            int h = GlassSurfaceHeight();
            int pad = GlassRenderer.PixelPadding(_s);
            Bitmap raw = null;
            bool affinityChanged = false;
            uint previousAffinity = Native.WDA_NONE;
            try
            {
                if (IsHandleCreated)
                {
                    Native.GetWindowDisplayAffinity(Handle, out previousAffinity);
                    affinityChanged = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
                }
                int surfaceX = Left + (int)Math.Round(_m);
                int surfaceY = Top + (int)Math.Round(_m);
                raw = BackdropCapture.Capture(new Rectangle(surfaceX - pad, surfaceY - pad,
                    w + pad * 2, h + pad * 2));
            }
            catch (Exception ex)
            {
                TraceLog.Write("glass capture error " + ex.Message);
            }
            finally
            {
                if (affinityChanged && IsHandleCreated)
                {
                    try { Native.SetWindowDisplayAffinity(Handle, previousAffinity); } catch { }
                }
            }

            if (raw == null)
            {
                // Screen capture can be unavailable on older Windows builds or
                // in a protected desktop. Keep the selected palette usable with
                // the same deterministic light scene used for --preview.
                raw = GlassRenderer.CreatePreviewBackdrop(w, h, pad, theme, _s);
            }

            Bitmap next = null;
            try { next = GlassRenderer.Render(raw, pad, GlassCornerRadius(), theme, _s); }
            catch (Exception ex) { TraceLog.Write("glass render error " + ex.Message); }
            finally { if (raw != null) raw.Dispose(); }
            if (next != null)
            {
                Bitmap old = _glassSurface;
                _glassSurface = next;
                if (old != null) old.Dispose();
            }
        }

        private void PreparePreviewGlassSurface()
        {
            ThemeDefinition theme = Palette;
            if (!theme.RequiresBackdrop)
            {
                DisposeGlassSurface();
                return;
            }
            int w = GlassSurfaceWidth();
            int h = GlassSurfaceHeight();
            int pad = GlassRenderer.PixelPadding(_s);
            try
            {
                using (Bitmap raw = GlassRenderer.CreatePreviewBackdrop(w, h, pad, theme, _s))
                {
                    Bitmap next = GlassRenderer.Render(raw, pad, GlassCornerRadius(), theme, _s);
                    if (next != null)
                    {
                        Bitmap old = _glassSurface;
                        _glassSurface = next;
                        if (old != null) old.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                TraceLog.Write("glass preview error " + ex);
            }
        }

        internal static void ApplyOpacity(Bitmap bmp, int opacity)
        {
            int percent = Math.Max(AppSettings.MinOpacity, Math.Min(AppSettings.MaxOpacity, opacity));
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                int w = bmp.Width;
                int h = bmp.Height;
                byte[] row = new byte[w * 4];
                for (int y = 0; y < h; y++)
                {
                    IntPtr p = new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride);
                    Marshal.Copy(p, row, 0, row.Length);
                    for (int x = 0; x < row.Length; x += 4)
                    {
                        int a = row[x + 3];
                        if (a != 0) row[x + 3] = (byte)((a * percent + 50) / 100);
                    }
                    Marshal.Copy(row, 0, p, row.Length);
                }
            }
            finally { bmp.UnlockBits(data); }
        }

        /// <summary>
        /// Applies the configured opacity and premultiplies RGB in one pass.
        /// UpdateLayeredWindow expects premultiplied alpha; folding both steps
        /// here avoids locking and rewriting the whole frame twice.
        /// </summary>
        internal static void ApplyOpacityAndPremultiply(byte[] pixels, int stride, int width, int height, int opacity)
        {
            int percent = Math.Max(AppSettings.MinOpacity, Math.Min(AppSettings.MaxOpacity, opacity));
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int i = row + x * 4;
                    int a = pixels[i + 3];
                    int faded = a == 0 ? 0 : (a * percent + 50) / 100;
                    if (faded == 0)
                    {
                        pixels[i] = 0;
                        pixels[i + 1] = 0;
                        pixels[i + 2] = 0;
                        pixels[i + 3] = 0;
                    }
                    else
                    {
                        pixels[i] = (byte)(pixels[i] * faded / 255);
                        pixels[i + 1] = (byte)(pixels[i + 1] * faded / 255);
                        pixels[i + 2] = (byte)(pixels[i + 2] * faded / 255);
                        pixels[i + 3] = (byte)faded;
                    }
                }
            }
        }

        private void ApplyInitialGeometry()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int totalW = (int)Math.Round((_fullW + 2f * Rim) * _s);
            int totalH = (int)Math.Round((FullHeight + 2f * Rim) * _s);
            Size = new Size(totalW, totalH);

            bool placed = false;
            if (_hadPosition)
            {
                Rectangle saved = new Rectangle(_settings.X, _settings.Y, totalW, totalH);
                foreach (Screen screen in Screen.AllScreens)
                {
                    if (screen.WorkingArea.IntersectsWith(saved))
                    {
                        Left = _settings.X;
                        Top = _settings.Y;
                        placed = true;
                        break;
                    }
                }
            }
            if (!placed)
            {
                Left = wa.Left + (wa.Width - totalW) / 2;
                Top = wa.Top;
            }
            ClampToScreen();
            RefreshViewportMode();
        }

        private static string DescribeScreens()
        {
            var text = new StringBuilder();
            foreach (Screen screen in Screen.AllScreens)
            {
                if (text.Length > 0) text.Append("；");
                text.Append(screen.DeviceName).Append(' ')
                    .Append(screen.Bounds.Width).Append('x').Append(screen.Bounds.Height)
                    .Append(" @ ").Append(screen.Bounds.X).Append(',').Append(screen.Bounds.Y);
                if (screen.Primary) text.Append(" [主屏]");
            }
            return text.ToString();
        }

        private void BuildTray()
        {
            _menu = new ContextMenuStrip();
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = true;
            _menu.Opening += delegate { UpdateMenuState(); };
            _menu.Closed += delegate { _openMenu = null; };
            _menu.Opened += delegate { _openMenu = _menu; };

            _visibilityItem = new ToolStripMenuItem("隐藏悬浮窗", null, delegate { ToggleOverlayVisibility(); });
            _lockItem = new ToolStripMenuItem("解锁并拖动", null, delegate { ToggleLocked(); });
            _settingsItem = new ToolStripMenuItem("主题、外观与显示…", null, delegate { OpenSettings(); });
            _themeItem = new ToolStripMenuItem("主题");
            ThemeDefinition[] themes = ThemeCatalog.All;
            for (int i = 0; i < themes.Length; i++)
            {
                ThemeDefinition option = themes[i];
                string id = option.Id;
                var item = new ToolStripMenuItem(option.Name, null, delegate { SetTheme(id); });
                item.Tag = id;
                item.Checked = string.Equals(_settings.Theme, id, StringComparison.OrdinalIgnoreCase);
                _themeItem.DropDownItems.Add(item);
            }
            _autoMiniItem = new ToolStripMenuItem("吸顶自动折叠成单行", null, delegate { SetAutoMini(!_autoMini); });
            _gameOnlyItem = new ToolStripMenuItem("只跟随前台游戏", null, delegate { SetGameOnly(!_gameOnly); });
            _startupItem = new ToolStripMenuItem("开机自启动", null, delegate { ToggleStartupFromMenu(); });
            _centerItem = new ToolStripMenuItem("重新居中", null, delegate { Recenter(); });
            _captureItem = new ToolStripMenuItem("FPS 采集", null, delegate { OnCaptureMenu(); });
            _aboutItem = new ToolStripMenuItem("关于 FrameBar", null, delegate { ShowAbout(); });
            _licenseItem = new ToolStripMenuItem("第三方许可", null, delegate { ShowLicense(); });
            _logItem = new ToolStripMenuItem("打开诊断日志", null, delegate { OpenDiagnosticLog(); });
            _copyDiagnosticsItem = new ToolStripMenuItem("复制诊断信息", null, delegate { CopyDiagnostics(); });
            _exitItem = new ToolStripMenuItem("退出 FrameBar（结束进程）", null, delegate { ExitApplication(); });

            _menu.Items.Add(_visibilityItem);
            _menu.Items.Add(_lockItem);
            _menu.Items.Add(_settingsItem);
            _menu.Items.Add(_themeItem);
            _menu.Items.Add(_autoMiniItem);
            _menu.Items.Add(_gameOnlyItem);
            _menu.Items.Add(_startupItem);
            _menu.Items.Add(_centerItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_captureItem);
            _menu.Items.Add(_aboutItem);
            _menu.Items.Add(_licenseItem);
            _menu.Items.Add(_logItem);
            _menu.Items.Add(_copyDiagnosticsItem);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_exitItem);

            _tray = new NotifyIcon();
            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                _tray.Icon = Icon;
            }
            catch
            {
                _tray.Icon = SystemIcons.Application;
            }
            _tray.Text = "FrameBar";
            _tray.ContextMenuStrip = _menu;
            _tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ToggleOverlayVisibility();
            };
            _tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) UpdateMenuState();
            };
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE;
                if (_locked) cp.ExStyle |= Native.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            TraceLog.Write("OnLoad");
            _timer = new Timer();
            _timer.Interval = 250;
            _timer.Tick += delegate { OnTick(); };
            _glassTimer = new Timer();
            _glassTimer.Interval = 66;
            _glassTimer.Tick += delegate { OnGlassTick(); };
            if (!_demo)
            {
                _sampler = new SystemSampler();
                _capture = new PresentMonCapture();
                _capture.FrameArrived = delegate(int pid, float ms) { _frames.Add(pid, ms); };
            }
            else
            {
                _netSample = DemoNetworkSample(0);
            }
            StartNetworkMonitor();
            RegisterHotKeys();
            UpdateMenuState();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            TraceLog.Write("OnShown enter");
            _tray.Visible = true;
            if (_demo)
            {
                for (int i = -48; i <= 0; i++) _history.Add(DemoFps(i * 0.25));
                UpdateDemo();
            }
            _timer.Start();
            UpdateGlassTimer();
            TraceLog.Write("OnShown before Render");
            RenderLayered();
            TraceLog.Write("OnShown after Render");
            Native.RECT wr;
            if (Native.GetWindowRect(Handle, out wr))
                TraceLog.Write("window rect=" + wr.Left + "," + wr.Top + "," + wr.Right + "," + wr.Bottom +
                    " visible=" + Visible + " hotkey=" + _hotkeyName);
            if (!_demo && !_settings.TipShown)
            {
                _settings.TipShown = true;
                _settings.Save();
                if (_isAdmin) ShowBalloon("FrameBar 已就位", "已吸顶收成单行，保留关键性能读数。\n按 " + KeyText() + " 展开完整面板并拖动。");
            }
            if (!_demo && !_isAdmin)
                ShowBalloon("FPS 未启用", "未获得管理员权限。\n右键托盘图标 → 以管理员身份重启，即可显示 FPS。");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _exiting = true;
            TraceLog.Write("OnFormClosing");
            DiagnosticLog.Info("FrameBar 正在关闭；当时目标=" + TargetLogText());
            try { if (_timer != null) _timer.Stop(); } catch { }
            try { if (_glassTimer != null) _glassTimer.Stop(); } catch { }
            try { if (_networkMonitor != null) { _networkMonitor.Dispose(); _networkMonitor = null; } } catch { }
            try { if (_capture != null) _capture.Dispose(); } catch { }
            try { if (_sampler != null) _sampler.Dispose(); } catch { }
            try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
            try { if (_hotkeyVk != 0 && IsHandleCreated) Native.UnregisterHotKey(Handle, HotKeyId); } catch { }
            try { if (_visibilityHotkeyRegistered && IsHandleCreated) Native.UnregisterHotKey(Handle, VisibilityHotKeyId); } catch { }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try
            {
                Font[] fonts = { _fLabel, _fLabelSmall, _fFps, _fValue, _fSysValue, _fUnit,
                    _fPlaceholder, _fCompactLabel, _fCompactValue, _fCompactFps, _fCompactUnit,
                    _fCompactTime, _fCompactStatus, _fNetValue };
                foreach (Font f in fonts) { try { if (f != null) f.Dispose(); } catch { } }
                try { if (_staticLayer != null) { _staticLayer.Dispose(); _staticLayer = null; } } catch { }
                DisposeGlassChrome();
                try { if (_timer != null) _timer.Dispose(); } catch { }
                try { if (_glassTimer != null) { _glassTimer.Dispose(); _glassTimer = null; } } catch { }
                try { if (_menu != null) _menu.Dispose(); } catch { }
                try { if (_frameBitmap != null) { _frameBitmap.Dispose(); _frameBitmap = null; } } catch { }
                _framePixels = null;
                DisposeGlassSurface();
            }
            catch { }
            base.OnFormClosed(e);
        }

        private void RegisterHotKeys()
        {
            int[] keys = { 0x77, 0x78, 0x79 }; // F8, F9, F10
            for (int i = 0; i < keys.Length; i++)
            {
                if (Native.RegisterHotKey(Handle, HotKeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, keys[i]))
                {
                    _hotkeyVk = keys[i];
                    _hotkeyName = "Ctrl+Alt+F" + (8 + i);
                    break;
                }
            }
            int[] visibilityKeys = { 0x76, 0x75, 0x74 }; // F7, F6, F5
            string[] visibilityNames = { "Ctrl+Alt+F7", "Ctrl+Alt+F6", "Ctrl+Alt+F5" };
            for (int i = 0; i < visibilityKeys.Length; i++)
            {
                if (Native.RegisterHotKey(Handle, VisibilityHotKeyId,
                    Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, visibilityKeys[i]))
                {
                    _visibilityHotkeyRegistered = true;
                    _visibilityHotkeyName = visibilityNames[i];
                    break;
                }
            }
            if (_hotkeyName.Length > 0 && _visibilityHotkeyName.Length > 0)
                _tray.Text = "FrameBar · " + _hotkeyName.Substring(8) + " 锁定 · " +
                    _visibilityHotkeyName.Substring(8) + " 显隐";
            else if (_hotkeyName.Length > 0)
                _tray.Text = "FrameBar · " + _hotkeyName + " 解锁/锁定";
            else
                _tray.Text = "FrameBar · 右键托盘操作";
        }

        private string KeyText()
        {
            return _hotkeyName.Length > 0 ? _hotkeyName : "托盘菜单中的「解锁并拖动」";
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY && (int)m.WParam == HotKeyId)
            {
                ToggleLocked();
                return;
            }
            if (m.Msg == Native.WM_HOTKEY && (int)m.WParam == VisibilityHotKeyId)
            {
                ToggleOverlayVisibility();
                return;
            }
            base.WndProc(ref m);
        }

        private void ToggleLocked()
        {
            _locked = !_locked;
            _candidatePid = 0;
            _candidateTicks = 0;
            ApplyClickThroughStyle();
            RefreshViewportMode();
            Cursor = _locked ? Cursors.Default : Cursors.SizeAll;
            if (!_locked && !_unlockTipShown)
            {
                _unlockTipShown = true;
                ShowBalloon("已展开，可拖动", "拖动调整位置，靠近顶部松手会自动吸顶并收成单行。\n再按 " + KeyText() + " 锁定并恢复点击穿透。");
            }
            UpdateMenuState();
            RenderLayered();
        }

        private void ApplyClickThroughStyle()
        {
            if (IsHandleCreated)
            {
                long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
                if (_locked) ex |= Native.WS_EX_TRANSPARENT;
                else ex &= ~Native.WS_EX_TRANSPARENT;
                Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, new IntPtr(ex));
                Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER |
                    Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
            }
        }

        /// <summary>
        /// The bar is created topmost, but that flag only puts it in the
        /// topmost band -- it does not guarantee the top position inside that
        /// band. A full-screen game that shows its own topmost window later
        /// ends up above the bar even though WS_EX_TOPMOST is still set.
        /// Re-raise the bar without activating it, and only when it has
        /// actually lost its topmost flag or is behind such a window.
        /// </summary>
        private bool EnsureTopmost()
        {
            if (!IsHandleCreated || !Visible || _hidden || _exiting) return false;
            // Never fight our own tray menu, a drag gesture or the settings window.
            if (_openMenu != null || _dragging || _settingsOpen) return false;

            long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
            bool lostFlag = (ex & Native.WS_EX_TOPMOST) == 0;
            if (!lostFlag && !IsBehindTopmostFullscreenWindow()) return false;

            return Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        /// <summary>True when a visible topmost full-screen window currently
        /// precedes the overlay in z-order.</summary>
        private bool IsBehindTopmostFullscreenWindow()
        {
            for (IntPtr above = Native.GetWindow(Handle, Native.GW_HWNDPREV); above != IntPtr.Zero;
                 above = Native.GetWindow(above, Native.GW_HWNDPREV))
            {
                if (!Native.IsWindowVisible(above)) continue;
                long ex = Native.GetWindowLongPtr(above, Native.GWL_EXSTYLE).ToInt64();
                if ((ex & Native.WS_EX_TOPMOST) == 0) continue;
                if (CoversScreen(above)) return true;
            }
            return false;
        }

        private bool IsDockedAtTop()
        {
            Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
            return Top <= wa.Top + (int)Math.Round(10f * _s);
        }

        private void RefreshViewportMode()
        {
            bool wantMini = _autoMini && _locked && IsDockedAtTop();
            int desiredW = TotalWidth(wantMini);
            int desiredH = TotalHeight(wantMini);
            if (_viewportMini == wantMini && Width == desiredW && Height == desiredH)
            {
                UpdateMenuState();
                return;
            }

            int centerX = Left + Width / 2;
            Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
            int top = wantMini ? wa.Top : Top;
            _viewportMini = wantMini;
            SuspendLayout();
            Size = new Size(desiredW, desiredH);
            Left = centerX - Width / 2;
            Top = top;
            ResumeLayout();
            DisposeStaticLayer();
            ClampToScreen();
            UpdateMenuState();
            RenderLayered();
        }

        private int TotalWidth(bool mini)
        {
            return (int)Math.Round(((mini ? _compactW : _fullW) + 2f * Rim) * _s);
        }

        private int TotalHeight(bool mini)
        {
            return (int)Math.Round(((mini ? CompactHeight : FullHeight) + 2f * Rim) * _s);
        }

        private void SetAutoMini(bool enabled)
        {
            if (_autoMini == enabled) return;
            _autoMini = enabled;
            _settings.AutoMini = enabled;
            if (!_demo) _settings.Save();
            RefreshViewportMode();
            UpdateMenuState();
        }

        private void SetGameOnly(bool enabled)
        {
            if (_gameOnly == enabled) return;
            _gameOnly = enabled;
            _settings.GameOnly = enabled;
            if (!_demo) _settings.Save();
            _candidatePid = 0;
            _candidateTicks = 0;
            // Do not leave a browser or desktop process as the capture target
            // when the user turns the game filter back on.
            if (enabled && !_demo && _targetPid != 0) ClearTarget();
            UpdateMenuState();
        }

        /// <summary>Switches the palette in place and remembers the choice.</summary>
        private void SetTheme(string id)
        {
            string normalized = ThemeCatalog.NormalizeId(id, _settings.Theme);
            if (string.Equals(_settings.Theme, normalized, StringComparison.OrdinalIgnoreCase)) return;
            _settings.Theme = normalized;
            if (!_demo) _settings.Save();
            DisposeStaticLayer();
            UpdateGlassTimer();
            RenderLayered();
            UpdateMenuState();
        }

        private void OpenSettings()
        {
            if (_exiting) return;
            StartupRegistration registration = _demo ? null : new StartupRegistration();
            bool startupEnabled = registration != null && registration.IsEnabled(Application.ExecutablePath);
            AppSettings next = null;
            bool startupAtLogon = false;
            _settingsOpen = true;
            // The overlay is topmost. While an ordinary settings window is open,
            // let that window and the rest of the desktop appear above the bar
            // instead of covering the controls the user is trying to click.
            TopMost = false;
            try
            {
                using (var dialog = new SettingsForm(_settings, _s, startupEnabled, !_demo))
                {
                    // Do not own the dialog to the topmost overlay: Windows puts
                    // owned windows in the owner's topmost band, which would make
                    // a settings window that is meant to be ordinary stay above
                    // every other application.
                    DialogResult result = dialog.ShowDialog();
                    if (result == DialogResult.OK)
                    {
                        next = dialog.Result;
                        startupAtLogon = dialog.StartupAtLogon;
                    }
                }
            }
            finally
            {
                _settingsOpen = false;
                TopMost = true;
                EnsureTopmost();
            }
            if (next != null) ApplySettings(next, startupAtLogon, registration);
        }

        /// <summary>Applies a validated settings copy and repaints immediately.</summary>
        private void ApplySettings(AppSettings next, bool startupAtLogon, StartupRegistration registration)
        {
            if (next == null || _exiting) return;
            bool wasGameOnly = _gameOnly;
            int oldInterval = _settings.NetIntervalMs;
            bool oldShowNetwork = _settings.ShowNetwork;
            int oldHeight = _settings.CompactHeight;

            string startupError = "";
            if (!_demo && registration != null)
            {
                startupError = registration.Set(startupAtLogon, Application.ExecutablePath);
                TraceLog.Write("startup set=" + startupAtLogon + " error=" + startupError);
            }

            _settings = next.Clone();
            _autoMini = _settings.AutoMini;
            _gameOnly = _settings.GameOnly;
            _candidatePid = 0;
            _candidateTicks = 0;
            if (!_demo) _settings.Save();

            if (_settings.CompactHeight != oldHeight) InitCompactFonts();
            RecomputeLayout();
            if (_gameOnly && !wasGameOnly && !_demo && _targetPid != 0) ClearTarget();

            if (_settings.NetIntervalMs != oldInterval || _settings.ShowNetwork != oldShowNetwork)
                StartNetworkMonitor();

            DisposeStaticLayer();
            RefreshViewportMode();
            UpdateGlassTimer();
            Cursor = _locked ? Cursors.Default : Cursors.SizeAll;
            RenderLayered();
            UpdateMenuState();
            DiagnosticLog.Info("应用设置：主题=" + _settings.Theme + "，显示FPS=" + _settings.ShowFps +
                "，只跟随前台游戏=" + _gameOnly + "，自动单行=" + _autoMini +
                "，不透明度=" + _settings.Opacity);

            if (startupError.Length > 0)
            {
                MessageBox.Show(this, "其他设置已经应用，但无法更新开机自启动设置：\n\n" + startupError,
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        /// <summary>
        /// The single true-exit path used by the tray menu's Quit item.
        /// It stops timers, the network prober and the FPS helper before closing
        /// the form, so no hidden tray icon or helper process keeps FrameBar alive.
        /// </summary>
        private void ExitApplication()
        {
            if (_exiting) return;
            TraceLog.Write("ExitApplication requested");
            _exiting = true;
            _dragging = false;
            try { if (_timer != null) _timer.Stop(); } catch { }
            try { if (_tray != null) _tray.Visible = false; } catch { }
            try { Close(); } catch (Exception ex) { TraceLog.Write("Close error " + ex); }
            // Close() normally ends Application.Run; ExitThread is a fallback for
            // paths where the form handle has not completed a normal close yet.
            try { Application.ExitThread(); } catch { }
        }

        private void HideOverlay()
        {
            if (_hidden || _exiting) return;
            _hidden = true;
            _dragging = false;
            try { Capture = false; } catch { }
            try { if (_timer != null) _timer.Stop(); } catch { }
            try { if (_glassTimer != null) _glassTimer.Stop(); } catch { }
            Hide();
            Cursor = Cursors.Default;
            TraceLog.Write("Overlay hidden; process and tray remain");
            DiagnosticLog.Info("悬浮窗已隐藏。");
            UpdateMenuState();
        }

        private void ShowOverlay()
        {
            if (!_hidden || _exiting) return;
            _hidden = false;
            ClampToScreen();
            Show();
            if (_timer != null) _timer.Start();
            UpdateGlassTimer();
            UpdateMenuState();
            RenderLayered();
            TraceLog.Write("Overlay shown again");
            DiagnosticLog.Info("悬浮窗已重新显示。");
        }

        private void ToggleOverlayVisibility()
        {
            if (_hidden) ShowOverlay();
            else HideOverlay();
        }

        private void ToggleStartupFromMenu()
        {
            if (_demo) return;
            var registration = new StartupRegistration();
            string exe = Application.ExecutablePath;
            bool enable = !registration.IsEnabled(exe);
            string error = registration.Set(enable, exe);
            if (error.Length > 0)
            {
                MessageBox.Show(this, "无法更新开机自启动设置：\n\n" + error,
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            UpdateMenuState();
            ShowBalloon(enable ? "已开启开机自启动" : "已关闭开机自启动",
                enable ? "登录 Windows 后会静默启动 FrameBar；FPS 仍需管理员权限。" :
                         "已从当前用户的登录启动项移除。");
        }

        private void Recenter()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int fullTotalW = TotalWidth(false);
            int fullLeft = wa.Left + (wa.Width - fullTotalW) / 2;
            _settings.X = fullLeft;
            _settings.Y = wa.Top;
            if (!_demo) _settings.Save();
            Left = fullLeft + fullTotalW / 2 - Width / 2;
            Top = wa.Top;
            ClampToScreen();
            RefreshViewportMode();
            RenderLayered();
        }

        private void RememberPosition()
        {
            int fullTotalW = TotalWidth(false);
            _settings.X = Left + Width / 2 - fullTotalW / 2;
            _settings.Y = Top;
            if (!_demo) _settings.Save();
        }

        private void ClampToScreen()
        {
            Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
            int x = Math.Max(wa.Left, Math.Min(Left, wa.Right - Width));
            int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        private void UpdateMenuState()
        {
            if (_menu == null) return;
            _lockItem.Checked = !_locked;
            _lockItem.Text = _locked ? "解锁并拖动" : "锁定并穿透";
            _lockItem.ShortcutKeyDisplayString = _hotkeyName;
            _autoMiniItem.Checked = _autoMini;
            _gameOnlyItem.Checked = _gameOnly;
            if (_themeItem != null)
            {
                for (int i = 0; i < _themeItem.DropDownItems.Count; i++)
                {
                    var themeChoice = _themeItem.DropDownItems[i] as ToolStripMenuItem;
                    if (themeChoice != null)
                        themeChoice.Checked = string.Equals(Convert.ToString(themeChoice.Tag), _settings.Theme,
                            StringComparison.OrdinalIgnoreCase);
                }
            }
            _visibilityItem.Text = _hidden ? "显示悬浮窗" : "隐藏悬浮窗";
            _visibilityItem.ShortcutKeyDisplayString = _visibilityHotkeyName;
            if (_demo)
            {
                _startupItem.Checked = false;
                _startupItem.Enabled = false;
                _startupItem.Text = "开机自启动（演示模式）";
            }
            else
            {
                _startupItem.Enabled = true;
                _startupItem.Text = "开机自启动";
                _startupItem.Checked = new StartupRegistration().IsEnabled(Application.ExecutablePath);
            }

            _captureItem.Text = CaptureStatusText(_demo, _isAdmin, _targetPid,
                _targetDisplay, _targetName, _captureProblem);
            _captureItem.Enabled = !_demo && (!_isAdmin || _targetPid != 0);
            _captureItem.ToolTipText = _targetPid != 0
                ? "进程 " + _targetName + ".exe · PID " + _targetPid
                : "";
        }

        /// <summary>
        /// Tray text for the capture row. Shows the friendly name of the
        /// window being measured (for example "三角洲行动") so the user can
        /// tell at a glance whether the right program was picked up.
        /// </summary>
        internal static string CaptureStatusText(bool demo, bool isAdmin, int targetPid,
            string targetDisplay, string targetName, string captureProblem)
        {
            if (demo) return "演示模式 · 模拟数据";
            if (!isAdmin) return "以管理员身份重启（启用 FPS）";
            if (targetPid == 0) return "FPS 采集 · 等待游戏窗口";
            string label = !string.IsNullOrEmpty(targetDisplay)
                ? targetDisplay
                : (!string.IsNullOrEmpty(targetName) ? targetName : "游戏");
            if (!string.IsNullOrEmpty(captureProblem))
                return "FPS 采集出错：" + label + " · 点击重试";
            return "FPS 采集中：" + label;
        }

        private void OnCaptureMenu()
        {
            if (_demo) return;
            DiagnosticLog.Info("用户点击 FPS 采集菜单项：" + _captureItem.Text);
            if (!_isAdmin)
            {
                RetryElevated();
                return;
            }
            if (_targetPid == 0)
            {
                ShowBalloon("还没有监测目标", "切换到游戏窗口后会自动开始采集。");
                return;
            }
            string problem = _captureProblem;
            _retriesLeft = 3;
            _retryInTicks = 0;
            StartCaptureForTarget();
            if (problem.Length > 0 || _captureProblem.Length > 0)
            {
                string detail = _captureProblem.Length > 0 ? _captureProblem : problem;
                DiagnosticLog.Error("FPS 采集重试仍失败（" + _targetName + "，pid=" + _targetPid + "）：" + detail);
                MessageBox.Show("FPS 采集没有正常启动：\n\n" + detail +
                    "\n\nFrameBar 会在后台自动重试；也可以切回游戏后再试。",
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RetryElevated()
        {
            DiagnosticLog.Info("正在请求以管理员身份重新启动 FrameBar。");
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, "--elevated")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                };
                Process.Start(psi);
                DiagnosticLog.Info("管理员实例已启动，正在退出当前普通权限实例。");
                _tray.Visible = false;
                Close();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                DiagnosticLog.Warn("管理员重启用失败（Win32=" + ex.NativeErrorCode + "）：" + ex.Message);
                if (ex.NativeErrorCode != 1223)
                    MessageBox.Show("无法以管理员身份启动 FrameBar：\n" + ex.Message,
                        "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                DiagnosticLog.Error("管理员重启用失败：" + ex.Message);
                MessageBox.Show("无法以管理员身份启动 FrameBar：\n" + ex.Message,
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenDiagnosticLog()
        {
            string path = DiagnosticLog.FilePath;
            DiagnosticLog.Info("用户打开诊断日志。");
            if (string.IsNullOrEmpty(path))
            {
                MessageBox.Show("无法确定诊断日志的位置。", "FrameBar",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                Process.Start("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开诊断日志：\n" + path + "\n\n" + ex.Message, "FrameBar",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void CopyDiagnostics()
        {
            var text = new StringBuilder();
            text.AppendLine("FrameBar " + DiagnosticLog.Version + " 诊断信息");
            text.AppendLine("时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss zzz"));
            text.AppendLine("管理员：" + _isAdmin + "，演示：" + _demo + "，隐藏：" + _hidden);
            text.AppendLine("目标：" + (_targetPid == 0
                ? "无"
                : _targetDisplay + " / " + _targetName + ".exe / PID " + _targetPid));
            text.AppendLine("采集问题：" + (_captureProblem.Length > 0 ? _captureProblem : "无"));
            text.AppendLine("PresentMon：" + (_capture != null && _capture.Running ? "运行中" : "未运行"));
            text.AppendLine("FPS：" + (_lastStat.Valid ? _lastStat.Fps.ToString("0.0") : "无信号"));
            text.AppendLine("屏幕：" + DescribeScreens());
            text.AppendLine("日志文件：" + DiagnosticLog.FilePath);
            text.AppendLine("----- 最近日志 -----");
            try
            {
                string path = DiagnosticLog.FilePath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string log = File.ReadAllText(path, Encoding.UTF8);
                    const int keep = 12000;
                    if (log.Length > keep) log = "…" + log.Substring(log.Length - keep);
                    text.Append(log);
                }
                else
                {
                    text.AppendLine("（日志文件尚不存在）");
                }
            }
            catch (Exception ex)
            {
                text.AppendLine("（读取日志失败：" + ex.Message + "）");
            }
            try
            {
                Clipboard.SetDataObject(text.ToString(), true, 5, 150);
                DiagnosticLog.Info("用户复制了诊断信息。");
                ShowBalloon("诊断信息已复制", "可以直接粘贴发送；日志文件在 " + DiagnosticLog.FilePath);
            }
            catch (Exception ex)
            {
                MessageBox.Show("复制诊断信息失败：\n" + ex.Message + "\n\n日志文件在：\n" + DiagnosticLog.FilePath,
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ShowAbout()
        {
            string msg =
                "FrameBar 1.6.5\n" +
                "单文件、不安装、无遥测的性能悬浮条。\n\n" +
                "FPS、1% Low 与帧耗时来自 Intel PresentMon 2.6.1（MIT License）。\n" +
                "CPU、GPU、内存来自 Windows 性能计数器。\n\n" +
                "吸顶收成可调透明度的单行并完全鼠标穿透；" +
                (KeyText().Length > 0 ? KeyText() + " 或托盘菜单可展开完整面板并拖动。" : "托盘菜单可展开完整面板并拖动。") +
                "\n\n默认只跟随前台游戏；切到浏览器或桌面不会更换采集目标。\n" +
                "托盘双击或 " + (_visibilityHotkeyName.Length > 0 ? _visibilityHotkeyName : "托盘菜单") +
                " 可重新显示；真正的退出在托盘右键菜单中。\n" +
                "九套主题（含实时折射的液态玻璃与漫射的磨砂玻璃）、时间、上传/下载速度和 20%–100% 不透明度均可配置；开机自启动使用当前用户登录启动项。\n" +
                "全屏时悬浮条会自动保持置顶；独占全屏无法被普通窗口覆盖，请使用“无边框窗口”模式。\n\n" +
                "托盘右键「打开诊断日志」可查看采集目标、权限与 PresentMon 日志；" +
                "「复制诊断信息」可连同当前状态一起复制。";
            MessageBox.Show(msg, "关于 FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowLicense()
        {
            string text;
            try
            {
                using (Stream stream = typeof(OverlayForm).Assembly.GetManifestResourceStream(
                    "FrameBar.Resources.PresentMon-LICENSE.txt"))
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                    text = reader.ReadToEnd();
            }
            catch
            {
                text = "PresentMon is Copyright (C) 2017-2024 Intel Corporation and is used under the MIT License.";
            }

            var form = new Form();
            form.Text = "PresentMon 2.6.1 — MIT License";
            form.StartPosition = FormStartPosition.CenterScreen;
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            form.ClientSize = new Size((int)(560 * _s), (int)(310 * _s));
            form.TopMost = true;
            var box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.FromArgb(16, 21, 30);
            box.ForeColor = Color.FromArgb(224, 230, 240);
            box.Font = new Font("Consolas", 9.5f * _s, FontStyle.Regular, GraphicsUnit.Pixel);
            box.Dock = DockStyle.Fill;
            box.Text = text;
            box.ScrollBars = ScrollBars.Vertical;
            box.Select(0, 0);
            form.Controls.Add(box);
            form.ShowDialog(this);
            form.Dispose();
        }

        private void ShowBalloon(string title, string text)
        {
            try
            {
                if (_tray != null && _tray.Visible)
                    _tray.ShowBalloonTip(4200, title, text, ToolTipIcon.None);
            }
            catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (!_locked)
            {
                if (e.Button == MouseButtons.Left)
                {
                    _dragging = true;
                    _dragMoved = false;
                    _dragOffset = e.Location;
                    Capture = true;
                }
                else if (e.Button == MouseButtons.Right)
                {
                    _menu.Show(Cursor.Position);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging && !_locked)
            {
                Point p = Cursor.Position;
                Point next = new Point(p.X - _dragOffset.X, p.Y - _dragOffset.Y);
                if (next != Location)
                {
                    Location = next;
                    _dragMoved = true;
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging && e.Button == MouseButtons.Left)
            {
                _dragging = false;
                Capture = false;
                ClampToScreen();
                bool dockNow = false;
                Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
                int topGrab = (int)Math.Round(22f * _s);
                if (Top - wa.Top <= topGrab)
                {
                    Top = wa.Top;
                    ClampToScreen();
                    dockNow = _dragMoved && _autoMini;
                }
                RememberPosition();
                if (dockNow)
                {
                    ToggleLocked();
                }
                else
                {
                    RenderLayered();
                    UpdateMenuState();
                }
            }
            base.OnMouseUp(e);
        }

        // ------------------------------ sampling ------------------------------

        private void OnTick()
        {
            _tickCount++;
            if (_demo) UpdateDemo();
            else
            {
                _cpu = _sampler.Cpu;
                _gpu = _sampler.Gpu;
                _ram = _sampler.Ram;
                _netSample = _networkMonitor != null ? _networkMonitor.Latest : NetworkSample.Sampling();
                UpdateForegroundTarget();
                UpdateRealFps();
                LogDiagnosticProblemChange();
                if (_isAdmin && _targetPid != 0 && _capture != null && _capture.Running &&
                    !_diagFirstFrameSeen && !_diagNoFrameWarned &&
                    _tickCount - _diagCaptureStartTick >= 20)
                {
                    _diagNoFrameWarned = true;
                    DiagnosticLog.Warn("FPS 采集已运行约 5 秒，仍未收到任何游戏帧：" + TargetLogText());
                }
                if (_tickCount % 60 == 0) LogDiagnosticState();
            }
            if (TraceLog.Enabled && _tickCount % 8 == 0)
                TraceLog.Write("state cpu=" + _cpu.ToString("0.0") + " gpu=" + _gpu.ToString("0.0") +
                    " ram=" + _ram.ToString("0.0") + " target=" + _targetName + " fps=" +
                    (_lastStat.Valid ? _lastStat.Fps.ToString("0.0") : "-") + " problem=" + _captureProblem);
            // Glass themes repaint from the 66 ms timer. A second full render on
            // every sampling tick does the same work again (including a desktop
            // capture); let the faster timer own painting while it is running.
            if (_glassTimer == null || !_glassTimer.Enabled)
                RenderLayered();
            EnsureTopmost();
        }

        private string TargetLogText()
        {
            if (_targetPid == 0) return "无目标";
            return _targetDisplay + "（" + _targetName + ".exe，pid=" + _targetPid + "）";
        }

        private void LogDiagnosticProblemChange()
        {
            string now = _captureProblem ?? "";
            if (now == _diagLastProblem) return;
            if (now.Length > 0)
                DiagnosticLog.Error("FPS 采集问题（" + TargetLogText() + "）：" + now);
            else if (_diagLastProblem.Length > 0)
                DiagnosticLog.Info("FPS 采集问题已清除（" + TargetLogText() + "）。");
            _diagLastProblem = now;
        }

        private void LogDiagnosticState()
        {
            DiagnosticLog.Info("状态：管理员=" + _isAdmin + "；目标=" + TargetLogText() +
                "；PresentMon=" + (_capture != null && _capture.Running ? "运行中" : "未运行") +
                "；FPS=" + (_lastStat.Valid ? _lastStat.Fps.ToString("0.0") : "无信号") +
                "；问题=" + (_captureProblem.Length > 0 ? _captureProblem : "无"));
        }

        /// <summary>
        /// Glass themes need a faster, lightweight redraw so the desktop shown
        /// through the bar follows motion behind it. Other themes keep the
        /// original four-ticks-per-second renderer and pay no glass cost.
        /// </summary>
        private void OnGlassTick()
        {
            if (_exiting || _hidden || !Visible || !Palette.RequiresBackdrop) return;
            RenderLayered();
        }

        private void UpdateGlassTimer()
        {
            if (_glassTimer == null || _timer == null) return;
            bool run = Visible && _timer.Enabled && !_hidden && Palette.RequiresBackdrop;
            if (run && !_glassTimer.Enabled) _glassTimer.Start();
            else if (!run && _glassTimer.Enabled) _glassTimer.Stop();
        }

        private static float DemoFps(double t)
        {
            double fps = 144.0 + 1.25 * Math.Sin(t * 0.78) + 0.65 * Math.Sin(t * 2.1 + 0.4);
            double phase = ((t % 9.0) + 9.0) % 9.0;
            if (phase >= 3.05 && phase < 3.38) fps -= 22.0 * Math.Sin((phase - 3.05) / 0.33 * Math.PI);
            if (phase >= 6.15 && phase < 6.28) fps -= 5.0;
            return (float)fps;
        }

        private static NetworkSample DemoNetworkSample(double t)
        {
            double down = (1.42 + 0.42 * Math.Sin(t * 0.9) + 0.12 * Math.Sin(t * 2.4)) * 1024.0 * 1024.0;
            double up = (214.0 + 38.0 * Math.Cos(t * 0.8) + 12.0 * Math.Sin(t * 1.7)) * 1024.0;
            return NetworkSample.Ready(Math.Max(0, down), Math.Max(0, up));
        }

        private void UpdateDemo()
        {
            UpdateDemoAt(_clock.Elapsed.TotalSeconds);
        }

        private void UpdateDemoAt(double t)
        {
            float fps = DemoFps(t);
            var st = new FrameStat();
            st.Valid = true;
            st.Fps = fps;
            st.FrameMs = 1000f / fps;
            st.Low1 = Math.Max(70f, fps * 0.82f);
            st.Samples = 108;
            _lastStat = st;
            _cpu = (float)(31.0 + 6.5 * Math.Sin(t * 0.63) + 2.0 * Math.Sin(t * 1.95));
            _gpu = (float)Math.Min(100.0, 94.0 + 3.5 * Math.Sin(t * 0.41 + 0.8));
            _ram = (float)(55.0 + 1.5 * Math.Sin(t * 0.17));
            _netSample = DemoNetworkSample(t);
            _history.Add(fps);
            while (_history.Count > 48) _history.RemoveAt(0);
        }

        internal void SavePreview(string path)
        {
            bool previousViewport = _viewportMini;
            _history.Clear();
            for (int i = -48; i < 0; i++) _history.Add(DemoFps(i * 0.25));
            UpdateDemoAt(0.0);
            _previewWallTime = new DateTime(2026, 12, 24, 21, 36, 0);

            _viewportMini = false;
            Width = TotalWidth(false);
            Height = TotalHeight(false);
            DisposeStaticLayer();
            SaveScene(path);

            _viewportMini = true;
            Width = TotalWidth(true);
            Height = TotalHeight(true);
            DisposeStaticLayer();
            string compact = Path.Combine(Path.GetDirectoryName(path),
                Path.GetFileNameWithoutExtension(path) + "-compact.png");
            SaveScene(compact);
            _viewportMini = previousViewport;
            _previewWallTime = null;
        }

        private void SaveScene(string path)
        {
            _renderingPreview = true;
            try
            {
                if (Palette.RequiresBackdrop)
                {
                    PreparePreviewGlassSurface();
                    DisposeStaticLayer();
                }
                using (var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp)) DrawLayered(g);
                    FadeLayer(bmp);
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            finally { _renderingPreview = false; }
        }

        /// <summary>
        /// Render the glass at full opacity (GDI+ alpha gradients are most
        /// predictable there), then give the complete bar one uniform glass
        /// opacity. The soft shadow outside the bar is dimmed along with it.
        /// </summary>
        private void FadeLayer(Bitmap bmp)
        {
            ApplyOpacity(bmp, CurrentOpacity);
        }

        private void UpdateRealFps()
        {
            if (_isAdmin && _targetPid != 0)
            {
                if (_capture.Running)
                {
                    _captureProblem = "";
                    _retryInTicks = 0;
                }
                else
                {
                    string err = _capture.Error;
                    if (err.Length > 0) _captureProblem = err;
                    if (_retryInTicks > 0) _retryInTicks--;
                    else if (_retriesLeft > 0)
                    {
                        _retriesLeft--;
                        StartCaptureForTarget();
                    }
                }
            }

            FrameStat st = _frames.Snapshot(_targetPid);
            if (st.Valid)
            {
                if (_statPid != _targetPid)
                {
                    // Starting a new target: replace the old chart only once
                    // the new target actually has frames to show.
                    _history.Clear();
                    _statPid = _targetPid;
                }
                _lastStat = st;
                _invalidTicks = 0;
                _history.Add(st.Fps);
                while (_history.Count > 48) _history.RemoveAt(0);
                if (!_diagFirstFrameSeen)
                {
                    _diagFirstFrameSeen = true;
                    DiagnosticLog.Info("收到游戏帧：" + TargetLogText() +
                        "，fps=" + st.Fps.ToString("0.0") + "，帧耗时=" +
                        st.FrameMs.ToString("0.0") + " ms");
                }
            }
            else
            {
                _invalidTicks++;
                // A target switch or a momentary hitch should not turn the
                // FPS readout into a dash for one render frame. Hold the last
                // valid reading through a short grace interval instead.
                int grace = _statPid != 0 && _statPid != _targetPid ? 8 : 4;
                if (_invalidTicks > grace && _lastStat.Valid)
                    _lastStat = new FrameStat();
                if (_invalidTicks > 15) _history.Clear();
            }
        }

        private void StartCaptureForTarget()
        {
            if (_demo || !_isAdmin || _targetPid == 0 || _capture == null) return;
            try
            {
                // EnsureExtracted hashes the helper and hardens its directory.
                // Re-run it for every capture start (not just once per process)
                // so the documented "verified on every load" behaviour holds
                // even if the helper file changes while FrameBar is running.
                _helperPath = HelperLoader.EnsureExtracted();
                if (!_capture.Start(_helperPath, _targetPid))
                {
                    _captureProblem = _capture.Error;
                    DiagnosticLog.Error("FPS 采集启动失败（" + TargetLogText() + "）：" + _captureProblem);
                    if (_retriesLeft > 0) { _retriesLeft--; _retryInTicks = 20; }
                }
                else
                {
                    _captureProblem = "";
                    _retryInTicks = 0;
                    DiagnosticLog.Info("FPS 采集已启动：" + TargetLogText() +
                        "，PresentMon=" + _helperPath);
                }
            }
            catch (Exception ex)
            {
                _captureProblem = ex.Message;
                DiagnosticLog.Error("FPS 采集启动异常（" + TargetLogText() + "）：" + ex);
                if (_retriesLeft > 0) { _retriesLeft--; _retryInTicks = 20; }
            }
            UpdateMenuState();
        }

        private void UpdateForegroundTarget()
        {
            // While unlocked the tray/menu and other windows are being used to
            // configure the overlay. Keep the current trace alive during that
            // interaction; target following resumes as soon as it is locked.
            if (_locked)
            {
                uint pid = 0;
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd != IntPtr.Zero) Native.GetWindowThreadProcessId(hwnd, out pid);
                string candidateName = "";
                bool valid = false;
                string verdict;
                if (pid == 0)
                {
                    verdict = "无前台窗口";
                }
                else if ((int)pid == Process.GetCurrentProcess().Id)
                {
                    verdict = "本程序";
                }
                else
                {
                    verdict = "无法读取进程信息";
                    try
                    {
                        using (Process p = Process.GetProcessById((int)pid))
                        {
                            candidateName = p.ProcessName.ToLowerInvariant();
                            if (candidateName.Length == 0)
                                verdict = "无法读取进程名";
                            else if (IsIgnoredWindowProcess(candidateName))
                                verdict = "忽略（系统/桌面进程）";
                            else if (_gameOnly && !IsGameWindow(p, hwnd, candidateName))
                                verdict = "忽略（未识别为游戏；可关闭“只跟随前台游戏”测试）";
                            else
                            {
                                valid = true;
                                verdict = "候选游戏";
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        verdict = "读取进程失败（" + ex.GetType().Name + "：" + ex.Message + "）";
                    }
                }
                LogForegroundCandidate((int)pid, candidateName, hwnd, verdict, valid);

                if (!valid || (int)pid == _targetPid)
                {
                    _candidatePid = 0;
                    _candidateTicks = 0;
                }
                else
                {
                    // Require the new foreground process to stay stable for
                    // three timer ticks. Transient focus changes (menus, the
                    // UAC secure desktop, alt-tab previews) no longer restart
                    // PresentMon and leave the next reading without data.
                    if (_candidatePid == (int)pid)
                    {
                        _candidateTicks++;
                    }
                    else
                    {
                        _candidatePid = (int)pid;
                        _candidateName = candidateName;
                        _candidateTicks = 1;
                    }
                    if (_candidateTicks >= 3)
                    {
                        int nextPid = _candidatePid;
                        string nextName = _candidateName;
                        _candidatePid = 0;
                        _candidateTicks = 0;
                        SwitchTarget(nextPid, nextName, WindowTitle(hwnd));
                    }
                }
            }

            if (_targetPid != 0 && _tickCount % 5 == 0)
            {
                bool alive = false;
                try
                {
                    using (Process p = Process.GetProcessById(_targetPid)) alive = !p.HasExited;
                }
                catch { }
                if (!alive) ClearTarget();
            }
        }

        private void LogForegroundCandidate(int pid, string name, IntPtr hwnd, string verdict, bool valid)
        {
            if (pid == _diagForegroundPid && verdict == _diagForegroundVerdict) return;
            _diagForegroundPid = pid;
            _diagForegroundVerdict = verdict;
            var text = new StringBuilder("前台窗口：");
            if (pid == 0)
            {
                text.Append("无");
            }
            else
            {
                text.Append("pid=").Append(pid)
                    .Append(" 进程=").Append(name.Length > 0 ? name : "?");
                if (hwnd != IntPtr.Zero)
                {
                    text.Append(" 窗口类=").Append(WindowClass(hwnd));
                    Native.RECT rect;
                    if (Native.GetWindowRect(hwnd, out rect))
                        text.Append(" 窗口=").Append(rect.Right - rect.Left).Append('x')
                            .Append(rect.Bottom - rect.Top).Append('@')
                            .Append(rect.Left).Append(',').Append(rect.Top);
                    try
                    {
                        Screen screen = Screen.FromHandle(hwnd);
                        text.Append(" 屏幕=").Append(screen.DeviceName).Append(' ')
                            .Append(screen.Bounds.Width).Append('x').Append(screen.Bounds.Height);
                    }
                    catch { }
                }
            }
            text.Append(" → ").Append(verdict);
            if (valid)
            {
                string title = WindowTitle(hwnd);
                if (title.Length > 0) text.Append(" 标题=\"").Append(title).Append('"');
            }
            DiagnosticLog.Info(text.ToString());
        }

        private static string WindowClass(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                var buffer = new StringBuilder(256);
                if (Native.GetClassName(hwnd, buffer, buffer.Capacity) > 0) return buffer.ToString();
            }
            catch { }
            return "";
        }

        private static string WindowTitle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return "";
            try
            {
                var buffer = new StringBuilder(512);
                if (Native.GetWindowText(hwnd, buffer, buffer.Capacity) > 0)
                    return buffer.ToString().Trim();
            }
            catch { }
            return "";
        }

        private static bool IsIgnoredWindowProcess(string name)
        {
            switch (name)
            {
                case "explorer":
                case "shellexperiencehost":
                case "startmenuexperiencehost":
                case "searchhost":
                case "searchapp":
                case "textinputhost":
                case "lockapp":
                case "logonui":
                case "dwm":
                case "sihost":
                case "ctfmon":
                case "framebar":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsGameWindow(Process process, IntPtr hwnd, string name)
        {
            string path = "";
            try { path = process.MainModule.FileName; }
            catch { }
            if (LooksLikeGamePath(path)) return true;

            string windowClass = "";
            try
            {
                var buffer = new StringBuilder(256);
                if (hwnd != IntPtr.Zero && Native.GetClassName(hwnd, buffer, buffer.Capacity) > 0)
                    windowClass = buffer.ToString().ToLowerInvariant();
            }
            catch { }
            if (windowClass.Contains("unity") || windowClass.Contains("unreal"))
                return true;

            if (IsDesktopProcess(name)) return false;
            return IsCaptionlessFullscreenWindow(hwnd);
        }

        private static bool LooksLikeGamePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.ToLowerInvariant().Replace('/', '\\');
            if (p.Contains("\\steamapps\\common\\") || p.Contains("\\steamapps\\workshop\\") ||
                p.Contains("\\gog games\\") || p.Contains("\\xboxgames\\") ||
                p.Contains("\\ubisoft game launcher\\games\\"))
                return true;
            if (p.Contains("\\epic games\\") && !p.Contains("\\epic games\\launcher\\"))
                return true;
            if (p.Contains("\\riot games\\") && !p.Contains("\\riot games\\riot client\\"))
                return true;
            return false;
        }

        private static bool IsDesktopProcess(string name)
        {
            switch (name)
            {
                case "msedge":
                case "chrome":
                case "firefox":
                case "opera":
                case "brave":
                case "vivaldi":
                case "iexplore":
                case "msedgewebview2":
                case "steam":
                case "steamwebhelper":
                case "gameoverlayui":
                case "discord":
                case "discordptb":
                case "discordcanary":
                case "code":
                case "devenv":
                case "windowsterminal":
                case "wt":
                case "powershell":
                case "pwsh":
                case "cmd":
                case "notepad":
                case "notepad++":
                case "taskmgr":
                case "vlc":
                case "obs64":
                case "obs32":
                case "spotify":
                case "ms-teams":
                case "teams":
                case "wechat":
                case "weixin":
                case "qq":
                case "telegram":
                case "applicationframehost":
                case "systemsettings":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsCaptionlessFullscreenWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            long style = Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE).ToInt64();
            bool hasCaption = (style & 0x00C00000L) != 0;
            bool popup = (style & 0x80000000L) != 0;
            if (hasCaption || !popup) return false;
            return CoversScreen(hwnd);
        }

        /// <summary>True when the window's rectangle fills (almost) its monitor.</summary>
        private static bool CoversScreen(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            Native.RECT rect;
            if (!Native.GetWindowRect(hwnd, out rect)) return false;
            Rectangle screen = Screen.FromHandle(hwnd).Bounds;
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            return screen.Width > 0 && screen.Height > 0 &&
                width >= screen.Width * 0.85 && height >= screen.Height * 0.85;
        }

        private void SwitchTarget(int pid, string name, string windowTitle)
        {
            string previous = _targetPid != 0 ? TargetLogText() : "";
            if (_capture != null) _capture.Stop();
            if (_targetPid != 0) _frames.Reset(_targetPid);
            _targetPid = pid;
            _targetName = name;
            _targetDisplay = ResolveTargetDisplayName(pid, windowTitle, name);
            _candidatePid = 0;
            _candidateTicks = 0;
            _invalidTicks = 0;
            _captureProblem = "";
            _retriesLeft = 3;
            _retryInTicks = 0;
            _diagLastProblem = "";
            _diagFirstFrameSeen = false;
            _diagNoFrameWarned = false;
            _diagCaptureStartTick = _tickCount;
            DiagnosticLog.Info("目标切换：" + TargetLogText() +
                (previous.Length > 0 ? "，原目标=" + previous : ""));
            if (!_demo && !_isAdmin)
                DiagnosticLog.Warn("当前不是管理员，无法为 " + TargetLogText() + " 启动 FPS 采集。");
            if (!_demo && _isAdmin) StartCaptureForTarget();
            UpdateMenuState();
        }

        private void ClearTarget()
        {
            if (_targetPid == 0) return;
            string oldTarget = TargetLogText();
            if (_capture != null) _capture.Stop();
            _frames.Reset(_targetPid);
            _targetPid = 0;
            _targetName = "";
            _targetDisplay = "";
            _candidatePid = 0;
            _candidateTicks = 0;
            _statPid = 0;
            _history.Clear();
            _lastStat = new FrameStat();
            _invalidTicks = 0;
            _captureProblem = "";
            _diagLastProblem = "";
            _diagFirstFrameSeen = false;
            _diagNoFrameWarned = false;
            DiagnosticLog.Info("已清除采集目标：" + oldTarget);
            UpdateMenuState();
        }

        /// <summary>
        /// Human-friendly name for the measured window. Prefer the actual
        /// window title (for example "三角洲行动"), then the executable's
        /// description, and fall back to its process name.
        /// </summary>
        internal static string ResolveTargetDisplayName(int pid, string windowTitle, string processName)
        {
            string title = (windowTitle ?? "").Trim();
            if (title.Length > 0) return ClipLabel(title);

            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    string path = "";
                    try { path = p.MainModule.FileName; } catch { }
                    if (path.Length > 0)
                    {
                        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                        string description = (info.FileDescription ?? "").Trim();
                        if (description.Length == 0) description = (info.ProductName ?? "").Trim();
                        if (description.Length > 0) return ClipLabel(description);
                    }
                }
            }
            catch { }
            return processName;
        }

        private static string ClipLabel(string value)
        {
            value = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (value.Length <= 28) return value;
            return value.Substring(0, 27) + "…";
        }

        private string PlaceholderText()
        {
            if (_demo) return "";
            if (!_isAdmin) return "FPS 需要管理员权限";
            if (_targetPid == 0) return "切换到游戏窗口";
            if (_captureProblem.Length > 0) return "FPS 采集不可用";
            return "等待游戏画面";
        }

        private bool HasSignal
        {
            get { return _lastStat.Valid; }
        }

        private void DrawLayered(Graphics g)
        {
            SetupQuality(g);
            g.Clear(Color.Transparent);

            if (_staticLayer == null || _staticLayer.Width != Width || _staticLayer.Height != Height ||
                _staticMini != _viewportMini || _staticLocked != _locked)
                RebuildStaticLayer();
            if (_staticLayer != null) g.DrawImageUnscaled(_staticLayer, 0, 0);

            GraphicsState state = g.Save();
            g.TranslateTransform(_m, _m);
            if (_viewportMini) DrawDynamicCompact(g);
            else DrawDynamicFull(g);
            g.Restore(state);
        }

        private static void SetupQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.CompositingQuality = CompositingQuality.Default;
        }

        private void RebuildStaticLayer()
        {
            try
            {
                if (Width <= 0 || Height <= 0) return;
                if (Palette.RequiresBackdrop)
                {
                    if (_glassSurface == null)
                    {
                        if (_renderingPreview) PreparePreviewGlassSurface();
                        else RefreshLiveGlassSurface();
                    }
                    if (_glassSurface == null) return;
                    RebuildGlassStaticLayer();
                    return;
                }
                if (_staticLayer != null) { _staticLayer.Dispose(); _staticLayer = null; }
                var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    SetupQuality(g);
                    g.Clear(Color.Transparent);
                    DrawShadow(g);
                    GraphicsState state = g.Save();
                    g.TranslateTransform(_m, _m);
                    if (_viewportMini) DrawStaticCompact(g);
                    else DrawStaticFull(g);
                    g.Restore(state);
                }
                _staticLayer = bmp;
                _staticMini = _viewportMini;
                _staticLocked = _locked;
            }
            catch (Exception ex)
            {
                TraceLog.Write("RebuildStaticLayer error " + ex);
            }
        }

        private void EnsureGlassChrome()
        {
            ThemeDefinition theme = Palette;
            if (_glassChrome != null && _glassShadowCache != null &&
                _glassChrome.Width == Width && _glassChrome.Height == Height &&
                _glassChromeMini == _viewportMini && _glassChromeLocked == _locked &&
                _glassChromeTheme == theme.Id)
                return;
            DisposeGlassChrome();
            if (Width <= 0 || Height <= 0) return;
            try
            {
                var shadow = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(shadow))
                {
                    SetupQuality(g);
                    g.Clear(Color.Transparent);
                    DrawShadow(g);
                }
                _glassShadowCache = shadow;

                var chrome = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(chrome))
                {
                    SetupQuality(g);
                    g.Clear(Color.Transparent);
                    GraphicsState state = g.Save();
                    g.TranslateTransform(_m, _m);
                    // The surface backdrop is supplied per frame; render only
                    // the theme ornaments/border and static labels here.
                    if (_viewportMini) DrawStaticCompact(g, true);
                    else DrawStaticFull(g, true);
                    g.Restore(state);
                }
                _glassChrome = chrome;
                _glassChromeMini = _viewportMini;
                _glassChromeLocked = _locked;
                _glassChromeTheme = theme.Id;
            }
            catch (Exception ex)
            {
                TraceLog.Write("EnsureGlassChrome error " + ex);
                DisposeGlassChrome();
            }
        }

        private void RebuildGlassStaticLayer()
        {
            EnsureGlassChrome();
            Bitmap target = _staticLayer;
            if (target == null || target.Width != Width || target.Height != Height)
            {
                if (target != null) { try { target.Dispose(); } catch { } }
                target = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                _staticLayer = target;
            }
            using (Graphics g = Graphics.FromImage(target))
            {
                SetupQuality(g);
                g.Clear(Color.Transparent);
                if (_glassShadowCache != null) g.DrawImageUnscaled(_glassShadowCache, 0, 0);
                if (_glassSurface != null)
                {
                    float logicalW = _viewportMini ? _compactW : _fullW;
                    float logicalH = _viewportMini ? CompactHeight : FullHeight;
                    float radius = _viewportMini ? CompactCornerRadius : Palette.FullCornerRadius;
                    GraphicsState state = g.Save();
                    g.TranslateTransform(_m, _m);
                    using (GraphicsPath clip = RoundRect(new RectangleF(0, 0,
                        logicalW * _s, logicalH * _s), radius * _s))
                    {
                        g.SetClip(clip, CombineMode.Intersect);
                        g.DrawImageUnscaled(_glassSurface, 0, 0);
                    }
                    g.Restore(state);
                }
                if (_glassChrome != null) g.DrawImageUnscaled(_glassChrome, 0, 0);
            }
            _staticMini = _viewportMini;
            _staticLocked = _locked;
        }

        private void DrawShadow(Graphics g)
        {
            ThemeDefinition theme = Palette;
            float baseW = (_viewportMini ? _compactW : _fullW) * _s;
            float baseH = (_viewportMini ? CompactHeight : FullHeight) * _s;
            float radius = (_viewportMini ? CompactCornerRadius : theme.FullCornerRadius) * _s;
            RectangleF bar = new RectangleF(_m, _m, baseW, baseH);
            for (int i = 10; i >= 1; i--)
            {
                float grow = i * 0.92f * _s;
                RectangleF r = new RectangleF(bar.X - grow, bar.Y - grow + 3.0f * _s,
                    bar.Width + grow * 2f, bar.Height + grow * 2f);
                using (GraphicsPath path = RoundRect(r, radius + grow))
                using (var brush = new SolidBrush(Color.FromArgb(theme.ShadowAlpha, 0, 0, 0)))
                    g.FillPath(brush, path);
            }
        }

        private void DrawSurface(Graphics g, float W, float H, float radius, bool chromeOnly = false)
        {
            ThemeDefinition theme = Palette;
            RectangleF rect = new RectangleF(0, 0, W * _s, H * _s);
            using (GraphicsPath clip = RoundRect(rect, radius * _s))
            {
                if (!chromeOnly && theme.RequiresBackdrop && _glassSurface != null)
                {
                    // The glass backdrop is sampled from the real pixels behind
                    // this window (or from a labelled synthetic scene for
                    // --preview). RoundRect clipping gives it the soft edge.
                    GraphicsState bgState = g.Save();
                    g.SetClip(clip, CombineMode.Intersect);
                    g.DrawImageUnscaled(_glassSurface, 0, 0);
                    g.Restore(bgState);
                }
                else if (!chromeOnly)
                {
                    using (var bg = new LinearGradientBrush(
                        new PointF(0, 0), new PointF(0, H * _s),
                        theme.BackgroundTop, theme.BackgroundBottom))
                        g.FillPath(bg, clip);
                }

                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                bool compact = _viewportMini;
                float glowStart = (compact ? 8f : 34f) * _s;
                float glowEnd = (compact ? W - 6f : 432f) * _s;
                using (var glow = new LinearGradientBrush(
                    new PointF(glowStart, 0), new PointF(glowEnd, 0),
                    Color.FromArgb(0, theme.Accent), Color.FromArgb(0, theme.Accent)))
                {
                    var blend = new ColorBlend(4);
                    blend.Colors = new[]
                    {
                        Color.FromArgb(0, theme.Accent), Color.FromArgb(theme.GlowAlpha, theme.Accent),
                        Color.FromArgb(theme.GlowAlpha * 2 / 5, theme.Accent), Color.FromArgb(0, theme.Accent)
                    };
                    blend.Positions = new[] { 0f, 0.16f, 0.58f, 1f };
                    glow.InterpolationColors = blend;
                    g.FillRectangle(glow, glowStart, 0, glowEnd - glowStart, H * _s);
                }

                // Every finish has its own signature, not just a different hue.
                // These ornaments are confined to the clipped surface and use
                // the same translucent palette as the rest of the strip.
                switch (theme.Finish)
                {
                    case ThemeFinish.Aurora:
                        FillRadialGlow(g, W * 0.86f, H * 0.25f, W * 0.30f, H * 1.35f,
                            Color.FromArgb(82, theme.Secondary));
                        DrawSlantedGlow(g, theme, W, H, 0.35f, 0.79f, 0.07f,
                            theme.AccentBright, theme.Secondary, 36, 54);
                        DrawSlantedGlow(g, theme, W, H, 0.61f, 0.98f, 0.05f,
                            theme.Secondary, theme.AccentBright, 24, 34);
                        break;
                    case ThemeFinish.Blossom:
                        FillRadialGlow(g, W * 0.88f, H * 0.55f, W * 0.34f, H * 1.25f,
                            Color.FromArgb(98, theme.Secondary));
                        DrawSlantedGlow(g, theme, W, H, 0.66f, 0.99f, 0.03f,
                            theme.Secondary, theme.Accent, 20, 22);
                        break;
                    case ThemeFinish.Canopy:
                        FillRadialGlow(g, W * 0.88f, H * 0.22f, W * 0.31f, H * 1.30f,
                            Color.FromArgb(85, theme.Secondary));
                        DrawSlantedGlow(g, theme, W, H, 0.58f, 0.95f, 0.08f,
                            theme.Secondary, theme.AccentBright, 22, 26);
                        break;
                    case ThemeFinish.Scanlines:
                        FillRadialGlow(g, W * 0.88f, H * 0.3f, W * 0.27f, H * 1.2f,
                            Color.FromArgb(44, theme.Secondary));
                        break;
                    case ThemeFinish.Parchment:
                        FillRadialGlow(g, W * 0.88f, H * 0.18f, W * 0.36f, H * 1.35f,
                            Color.FromArgb(68, theme.Secondary));
                        break;
                    case ThemeFinish.Frost:
                        DrawSlantedGlow(g, theme, W, H, 0.49f, 0.94f, 0.08f,
                            theme.SheenColor, theme.Secondary, 78, 50);
                        FillRadialGlow(g, W * 0.10f, H * 0.92f, W * 0.30f, H * 1.4f,
                            Color.FromArgb(44, theme.Secondary));
                        break;
                    case ThemeFinish.LiquidGlass:
                        // Bright curved ribbon highlights and a cool refracted
                        // shade read as a wet, thick lens over the backdrop.
                        FillRadialGlow(g, W * 0.82f, H * 0.06f, W * 0.22f, H * 1.5f,
                            Color.FromArgb(38, theme.Accent));
                        DrawSlantedGlow(g, theme, W, H, 0.20f, 0.39f, 0.09f,
                            theme.SheenColor, theme.AccentBright, 40, 14);
                        DrawSlantedGlow(g, theme, W, H, 0.63f, 0.77f, 0.12f,
                            theme.SheenColor, theme.Secondary, 34, 21);
                        DrawSlantedGlow(g, theme, W, H, 0.12f, 0.22f, 0.15f,
                            theme.Accent, theme.AccentBright, 24, 10);
                        break;
                    case ThemeFinish.FrostedGlass:
                        // An opalescent wash from the upper-left makes the
                        // milky diffusion read as etched rather than opaque.
                        FillRadialGlow(g, W * 0.17f, H * 0.02f, W * 0.34f, H * 1.45f,
                            Color.FromArgb(76, theme.SheenColor));
                        FillRadialGlow(g, W * 0.86f, H * 0.94f, W * 0.31f, H * 1.35f,
                            Color.FromArgb(42, theme.Secondary));
                        DrawSlantedGlow(g, theme, W, H, 0.43f, 0.92f, 0.08f,
                            theme.SheenColor, theme.Secondary, 28, 22);
                        break;
                }

                using (var sheen = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(0, H * 0.56f * _s),
                    Color.FromArgb(theme.SheenAlpha, theme.SheenColor), Color.FromArgb(0, theme.SheenColor)))
                    g.FillRectangle(sheen, 0, 0, W * _s, H * 0.56f * _s);
                if (theme.Finish == ThemeFinish.Scanlines) DrawScanlines(g, theme, W, H);
                using (var topLine = new Pen(Color.FromArgb(theme.TopLineAlpha, theme.SheenColor), 1f * _s))
                    g.DrawLine(topLine, 22 * _s, 0.8f * _s, (W - 22) * _s, 0.8f * _s);
                g.Restore(st);

                Color borderColor = _locked
                    ? Color.FromArgb(theme.BorderAlpha, theme.IsLight ? theme.Ink : theme.SheenColor)
                    : Color.FromArgb(195, theme.Accent);
                float bw = _locked ? 1.0f * _s : 1.4f * _s;
                using (var border = new Pen(borderColor, bw))
                using (GraphicsPath outline = RoundRect(new RectangleF(0.7f * _s, 0.7f * _s,
                    W * _s - 1.4f * _s, H * _s - 1.4f * _s), radius * _s))
                    g.DrawPath(border, outline);
            }
        }

        private void FillRadialGlow(Graphics g, float cx, float cy, float rx, float ry, Color center)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse((cx - rx) * _s, (cy - ry) * _s, rx * 2f * _s, ry * 2f * _s);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = new PointF(cx * _s, cy * _s);
                    brush.CenterColor = center;
                    brush.SurroundColors = new[] { Color.FromArgb(0, center) };
                    g.FillPath(brush, path);
                }
            }
        }

        private void DrawSlantedGlow(Graphics g, ThemeDefinition theme, float W, float H,
            float start, float end, float shift, Color first, Color second, int firstAlpha, int secondAlpha)
        {
            float top = -H * 0.30f * _s;
            float bottom = H * 1.30f * _s;
            PointF[] points =
            {
                new PointF(W * start * _s, top),
                new PointF(W * end * _s, top),
                new PointF(W * (end + shift) * _s, bottom),
                new PointF(W * (start + shift) * _s, bottom)
            };
            using (var path = new GraphicsPath())
            using (var brush = new LinearGradientBrush(
                new PointF(W * start * _s, 0), new PointF(W * end * _s, 0),
                Color.FromArgb(0, first), Color.FromArgb(0, second)))
            {
                path.AddPolygon(points);
                var blend = new ColorBlend(4);
                blend.Colors = new[]
                {
                    Color.FromArgb(0, first), Color.FromArgb(firstAlpha, first),
                    Color.FromArgb(secondAlpha, second), Color.FromArgb(0, second)
                };
                blend.Positions = new[] { 0f, 0.34f, 0.68f, 1f };
                brush.InterpolationColors = blend;
                g.FillPath(brush, path);
            }
        }

        private void DrawScanlines(Graphics g, ThemeDefinition theme, float W, float H)
        {
            using (var pen = new Pen(Color.FromArgb(13, theme.Ink), 1f * _s))
            {
                for (float y = 2f; y < H; y += 3f)
                    g.DrawLine(pen, 0, y * _s, W * _s, y * _s);
            }
        }

        private void DrawStaticFull(Graphics g, bool chromeOnly = false)
        {
            DrawSurface(g, _fullW, FullHeight, Palette.FullCornerRadius, chromeOnly);
            using (var fpsLabelBrush = new SolidBrush(Color.FromArgb(218, Accent)))
            using (var labelBrush = new SolidBrush(Dim))
            {
                int previousCategory = -1;
                for (int i = 0; i < _fullSections.Count; i++)
                {
                    RowSection section = _fullSections[i];
                    int category = FullCategory(section.Kind);
                    if (previousCategory >= 0 && category != previousCategory)
                        DrawDivider(g, section.X - FullGap * 0.5f, 19f, 59f);
                    previousCategory = category;
                    switch (section.Kind)
                    {
                        case RowKind.Fps:
                            DrawTracked(g, "FPS", _fLabel, fpsLabelBrush,
                                (section.X + 28f) * _s, 12.5f * _s, 1.0f * _s);
                            DrawChartFrame(g, ChartBoxFor(section.X));
                            break;
                        case RowKind.FrameTime:
                            DrawTracked(g, "FRAME TIME", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.75f * _s);
                            break;
                        case RowKind.Low:
                            DrawTracked(g, "1% LOW", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.75f * _s);
                            break;
                        case RowKind.Cpu:
                            DrawTracked(g, "CPU", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.95f * _s);
                            break;
                        case RowKind.Gpu:
                            DrawTracked(g, "GPU", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.95f * _s);
                            break;
                        case RowKind.Ram:
                            DrawTracked(g, "RAM", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.95f * _s);
                            break;
                        case RowKind.Time:
                            DrawTracked(g, "时间", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.45f * _s);
                            break;
                        case RowKind.Network:
                            DrawTracked(g, "网速", _fLabel, labelBrush,
                                section.X * _s, 15.5f * _s, 0.45f * _s);
                            break;
                    }
                }
            }
        }

        private void DrawDynamicFull(Graphics g)
        {
            for (int i = 0; i < _fullSections.Count; i++)
            {
                RowSection section = _fullSections[i];
                switch (section.Kind)
                {
                    case RowKind.Fps:
                        DrawFpsBlock(g, section.X + 24f);
                        DrawChartData(g, ChartBoxFor(section.X));
                        break;
                    case RowKind.FrameTime:
                        DrawFullFrameValue(g, section.X);
                        break;
                    case RowKind.Low:
                        DrawFullLowValue(g, section.X);
                        break;
                    case RowKind.Cpu:
                        DrawMetricValue(g, section.X, _cpu);
                        break;
                    case RowKind.Gpu:
                        DrawMetricValue(g, section.X, _gpu);
                        break;
                    case RowKind.Ram:
                        DrawMetricValue(g, section.X, _ram);
                        break;
                    case RowKind.Time:
                        DrawFullTime(g, section.X);
                        break;
                    case RowKind.Network:
                        DrawFullNetwork(g, section.X);
                        break;
                }
            }
        }

        private void DrawStaticCompact(Graphics g, bool chromeOnly = false)
        {
            DrawSurface(g, _compactW, CompactHeight, CompactCornerRadius, chromeOnly);
            using (var accentBrush = new SolidBrush(Color.FromArgb(225, Accent)))
            using (var labelBrush = new SolidBrush(Dim))
            {
                for (int i = 0; i < _compactSections.Count; i++)
                {
                    RowSection section = _compactSections[i];
                    if (i > 0)
                        DrawDivider(g, section.X - CompactGap * 0.5f,
                            CompactHeight * 0.29f, CompactHeight * 0.71f);
                    string label = "";
                    switch (section.Kind)
                    {
                        case RowKind.Fps: label = "FPS"; break;
                        case RowKind.Low: label = "1%"; break;
                        case RowKind.Cpu: label = "CPU"; break;
                        case RowKind.Gpu: label = "GPU"; break;
                        case RowKind.Ram: label = "RAM"; break;
                    }
                    if (label.Length == 0) continue;
                    Brush brush = section.Kind == RowKind.Fps ? accentBrush : labelBrush;
                    DrawInkCentered(g, label, _fCompactLabel, brush,
                        section.X * _s, CompactHeight * 0.5f * _s);
                }
            }
        }

        private void DrawDynamicCompact(Graphics g)
        {
            for (int i = 0; i < _compactSections.Count; i++)
            {
                RowSection section = _compactSections[i];
                switch (section.Kind)
                {
                    case RowKind.Fps: DrawCompactFps(g, section); break;
                    case RowKind.FrameTime: DrawCompactFrameTime(g, section); break;
                    case RowKind.Low: DrawCompactLow(g, section); break;
                    case RowKind.Cpu: DrawCompactMetric(g, section, "CPU", _cpu); break;
                    case RowKind.Gpu: DrawCompactMetric(g, section, "GPU", _gpu); break;
                    case RowKind.Ram: DrawCompactMetric(g, section, "RAM", _ram); break;
                    case RowKind.Time: DrawCompactTime(g, section); break;
                    case RowKind.Network: DrawCompactNetwork(g, section); break;
                }
            }
        }

        private static int FullCategory(RowKind kind)
        {
            switch (kind)
            {
                case RowKind.Fps: return 0;
                case RowKind.FrameTime:
                case RowKind.Low: return 1;
                case RowKind.Cpu:
                case RowKind.Gpu:
                case RowKind.Ram: return 2;
                case RowKind.Time: return 3;
                case RowKind.Network: return 4;
                default: return 5;
            }
        }

        private RectangleF ChartBoxFor(float sectionX)
        {
            return new RectangleF((sectionX + 160f) * _s, 17f * _s, 208f * _s, 47f * _s);
        }

        /// <summary>
        /// Measures the ink outline of a string. Centering this box (rather than
        /// a font's ascent/descent box or its baseline) puts large and small
        /// glyphs at the same visual centre inside the row.
        /// </summary>
        private static GraphicsPath CreateInkPath(string text, Font font)
        {
            var path = new GraphicsPath();
            try
            {
                using (StringFormat format = Typographic())
                    path.AddString(text ?? "", font.FontFamily, (int)font.Style, font.Size,
                        new PointF(0, 0), format);
                return path;
            }
            catch
            {
                path.Dispose();
                throw;
            }
        }

        private static RectangleF InkBounds(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return RectangleF.Empty;
            using (GraphicsPath path = CreateInkPath(text, font))
                return path.GetBounds();
        }

        private static void DrawInkCentered(Graphics g, string text, Font font, Brush brush,
            float xDevice, float centerYDevice)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (GraphicsPath path = CreateInkPath(text, font))
            {
                RectangleF bounds = path.GetBounds();
                if (bounds.Width <= 0f || bounds.Height <= 0f) return;
                using (var move = new Matrix())
                {
                    move.Translate(xDevice - bounds.Left, centerYDevice - (bounds.Top + bounds.Height * 0.5f));
                    path.Transform(move);
                }
                g.FillPath(brush, path);
            }
        }

        private void DrawDivider(Graphics g, float x, float y1, float y2)
        {
            using (var pen = new Pen(Color.FromArgb(Palette.HairlineAlpha, Ink), 1f * _s))
                g.DrawLine(pen, x * _s, y1 * _s, x * _s, y2 * _s);
        }

        private void DrawFpsBlock(Graphics g, float x)
        {
            string fpsText = HasSignal ? Math.Round(_lastStat.Fps).ToString("0") : "—";
            using (var numberBrush = new SolidBrush(HasSignal ? Ink : Faint))
                g.DrawString(fpsText, _fFps, numberBrush, x * _s, 23.2f * _s, Typographic());
        }

        private void DrawCompactFps(Graphics g, RowSection section)
        {
            string value = HasSignal ? Math.Round(_lastStat.Fps).ToString("0") : "—";
            float labelW = MeasureLogical(g, "FPS", _fCompactLabel);
            float valueX = section.X + labelW + 3.4f;
            using (var numberBrush = new SolidBrush(HasSignal ? Ink : Faint))
                DrawInkCentered(g, value, _fCompactFps, numberBrush,
                    valueX * _s, CompactHeight * 0.5f * _s);
            float k = CompactScale;
            if (!_settings.ShowFpsSparkline) return;
            float chartX = valueX + CompactFpsValueWidth(g) + CompactFpsChartGap * k;
            DrawCompactSparkline(g, chartX);
        }

        private void DrawCompactSparkline(Graphics g, float xLogical)
        {
            float k = CompactScale;
            float chartW = CompactFpsChartWidth * k;
            float chartH = CompactFpsChartHeight * k;
            RectangleF box = new RectangleF(xLogical * _s,
                (CompactHeight - chartH) * 0.5f * _s, chartW * _s, chartH * _s);
            if (HasSignal && _history.Count >= 2)
            {
                using (var baseline = new Pen(Color.FromArgb(34, Accent), Math.Max(1f, 1f * _s)))
                    g.DrawLine(baseline, box.Left + 1.6f * _s, box.Bottom - 2.0f * _s,
                        box.Right - 0.4f * _s, box.Bottom - 2.0f * _s);
                DrawHistoryLine(g, box, 1.4f, 1.2f, 2.0f, 1.45f, 1.7f, 50, false);
            }
            else
            {
                // Without a frame sample yet, a quiet dotted rule keeps the
                // chart's footprint stable and hints where the trace will run.
                using (var pending = new Pen(Color.FromArgb(68, Accent), Math.Max(1f, 1.1f * _s)))
                {
                    pending.DashStyle = DashStyle.Dot;
                    float y = box.Top + box.Height * 0.62f;
                    g.DrawLine(pending, box.Left + 2f * _s, y, box.Right - 2f * _s, y);
                }
            }
        }

        private void DrawCompactFrameTime(Graphics g, RowSection section)
        {
            string frameText = HasSignal
                ? _lastStat.FrameMs.ToString("0.0", CultureInfo.InvariantCulture) : "—";
            float valueW = InkBounds(frameText, _fCompactValue).Width / _s;
            Color color = Faint;
            if (HasSignal)
            {
                color = Ink;
                if (_lastStat.FrameMs > 33f) color = Bad;
                else if (_lastStat.FrameMs > 20f) color = Warn;
            }
            using (var brush = new SolidBrush(color))
            {
                DrawInkCentered(g, frameText, _fCompactValue, brush,
                    section.X * _s, CompactHeight * 0.5f * _s);
                if (HasSignal)
                {
                    using (var unitBrush = new SolidBrush(Dim))
                        DrawInkCentered(g, "ms", _fCompactUnit, unitBrush,
                            (section.X + valueW + 2.6f) * _s, CompactHeight * 0.5f * _s);
                }
            }
        }

        private Color LowColor(FrameStat stat)
        {
            if (!stat.Valid || stat.Low1 <= 0f) return Faint;
            if (stat.Low1 < stat.Fps * 0.50f) return Bad;
            if (stat.Low1 < stat.Fps * 0.70f) return Warn;
            return Ink;
        }

        private void DrawCompactLow(Graphics g, RowSection section)
        {
            string lowValue = HasSignal && _lastStat.Low1 > 0
                ? Math.Round(_lastStat.Low1).ToString("0") : "—";
            Color color = HasSignal && _lastStat.Low1 > 0 ? LowColor(_lastStat) : Faint;
            float labelW = MeasureLogical(g, "1%", _fCompactLabel);
            using (var brush = new SolidBrush(color))
                DrawInkCentered(g, lowValue, _fCompactValue, brush,
                    (section.X + labelW + 3.2f) * _s, CompactHeight * 0.5f * _s);
        }

        private void DrawCompactTime(Graphics g, RowSection section)
        {
            string text = FormatTime(DisplayTime, _settings.Use24Hour, _settings.ShowSeconds);
            using (var brush = new SolidBrush(Ink))
                DrawInkCentered(g, text, _fCompactTime, brush,
                    section.X * _s, CompactHeight * 0.5f * _s);
        }

        private void DrawCompactNetwork(Graphics g, RowSection section)
        {
            DrawNetworkReading(g, _netSample ?? NetworkSample.Sampling(), _fCompactStatus,
                section.X * _s, CompactHeight * 0.5f * _s, 4f * _s);
        }

        private void DrawCompactMetric(Graphics g, RowSection section, string label, float value)
        {
            bool hasValue = value >= 0f;
            string text = hasValue ? Math.Round(value).ToString("0") : "—";
            float labelW = MeasureLogical(g, label, _fCompactLabel);
            float x = (section.X + labelW + 3.2f) * _s;
            float centerY = CompactHeight * 0.5f * _s;
            using (var brush = new SolidBrush(hasValue ? Ink : Faint))
                DrawInkCentered(g, text, _fCompactValue, brush, x, centerY);
            if (hasValue)
            {
                float textW = InkBounds(text, _fCompactValue).Width;
                using (var unitBrush = new SolidBrush(Dim))
                    DrawInkCentered(g, "%", _fCompactUnit, unitBrush,
                        x + textW + 1.8f * _s, centerY);
            }
        }

        private void DrawChartFrame(Graphics g, RectangleF box)
        {
            float baseline = box.Bottom - 4f * _s;
            using (var baselinePen = new Pen(Color.FromArgb(Palette.HairlineAlpha + 3, Ink), 1f * _s))
                g.DrawLine(baselinePen, box.X + 2f * _s, baseline, box.Right - 2f * _s, baseline);
            using (var tickPen = new Pen(Color.FromArgb(Palette.HairlineAlpha, Ink), 1f * _s))
            {
                for (int i = 1; i <= 3; i++)
                {
                    float x = box.X + box.Width * i / 4f;
                    g.DrawLine(tickPen, x, baseline, x, baseline + 3f * _s);
                }
            }
        }

        private void DrawChartData(Graphics g, RectangleF box)
        {
            if (!HasSignal || _history.Count < 2)
            {
                DrawChartPlaceholder(g, box);
                return;
            }
            DrawHistoryLine(g, box, 4f, 5f, 9f, 1.9f, 2.5f, 58, false);
        }

        private void DrawChartPlaceholder(Graphics g, RectangleF box)
        {
            string text = PlaceholderText();
            Color color = Dim;
            if (!_isAdmin) color = Accent;
            if (_captureProblem.Length > 0) color = Bad;
            using (var brush = new SolidBrush(color))
            using (var sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(text, _fPlaceholder, brush,
                    new RectangleF(box.X, box.Y + 1f * _s, box.Width, box.Height - 5f * _s), sf);
            }
        }

        private void DrawHistoryLine(Graphics g, RectangleF box, float padXLogical, float padTopLogical,
            float baselineInsetLogical, float lineWidthLogical, float dotRadiusLogical, int fillAlpha,
            bool asFrameTime)
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < _history.Count; i++)
            {
                float v = asFrameTime ? 1000f / _history[i] : _history[i];
                if (v < min) min = v;
                if (v > max) max = v;
            }
            float span = Math.Max(asFrameTime ? 1.5f : 8f, max - min);
            float pad = Math.Max(asFrameTime ? 0.25f : 3f, span * (asFrameTime ? 0.15f : 0.10f));
            float lo = Math.Max(0f, min - pad);
            float hi = max + pad;
            float minRange = asFrameTime ? 1.5f : 16f;
            if (hi - lo < minRange) hi = lo + minRange;

            GraphicsState st = g.Save();
            g.SetClip(box, CombineMode.Intersect);
            float padX = padXLogical * _s;
            float padTop = padTopLogical * _s;
            float baseline = box.Bottom - baselineInsetLogical * _s;
            float plotW = box.Width - 2f * padX;
            float plotH = baseline - (box.Y + padTop);
            float dotRadius = dotRadiusLogical * _s;

            using (var line = new GraphicsPath())
            {
                PointF[] points = new PointF[_history.Count];
                for (int i = 0; i < _history.Count; i++)
                {
                    float x = box.X + padX + plotW * i / (_history.Count - 1);
                    float v = asFrameTime ? 1000f / _history[i] : _history[i];
                    float y = box.Y + padTop + (1f - (v - lo) / (hi - lo)) * plotH;
                    points[i] = new PointF(x, y);
                }
                line.AddLines(points);
                using (var area = new LinearGradientBrush(
                    new PointF(0, box.Y + padTop), new PointF(0, baseline),
                    Color.FromArgb(fillAlpha, Accent), Color.FromArgb(1, Accent)))
                using (GraphicsPath fillPath = (GraphicsPath)line.Clone())
                {
                    fillPath.AddLine(points[points.Length - 1], new PointF(points[points.Length - 1].X, baseline));
                    fillPath.AddLine(new PointF(points[points.Length - 1].X, baseline), new PointF(points[0].X, baseline));
                    fillPath.CloseFigure();
                    g.FillPath(area, fillPath);
                }
                using (var pen = new Pen(Accent, lineWidthLogical * _s))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawPath(pen, line);
                }
                PointF last = points[points.Length - 1];
                using (var halo = new SolidBrush(Color.FromArgb(38, Accent)))
                    g.FillEllipse(halo, last.X - dotRadius * 2f, last.Y - dotRadius * 2f,
                        dotRadius * 4f, dotRadius * 4f);
                using (var dot = new SolidBrush(AccentBright))
                    g.FillEllipse(dot, last.X - dotRadius, last.Y - dotRadius,
                        dotRadius * 2f, dotRadius * 2f);
            }
            g.Restore(st);
        }

        private void DrawLowAndFrameLabels(Graphics g)
        {
            using (var labelBrush = new SolidBrush(Dim))
            {
                DrawTracked(g, "1% LOW", _fLabel, labelBrush, 436f * _s, 15.5f * _s, 0.75f * _s);
                DrawTracked(g, "FRAME TIME", _fLabel, labelBrush, 508f * _s, 15.5f * _s, 0.75f * _s);
            }
        }

        private void DrawLowAndFrameValues(Graphics g)
        {
            string lowVal = HasSignal && _lastStat.Low1 > 0 ? Math.Round(_lastStat.Low1).ToString("0") : "—";
            Color lowColor = Faint;
            if (HasSignal && _lastStat.Low1 > 0)
            {
                lowColor = Ink;
                if (_lastStat.Low1 < _lastStat.Fps * 0.50f) lowColor = Bad;
                else if (_lastStat.Low1 < _lastStat.Fps * 0.70f) lowColor = Warn;
            }
            using (var lowBrush = new SolidBrush(lowColor))
                g.DrawString(lowVal, _fValue, lowBrush, 434.5f * _s, 30.5f * _s, Typographic());

            string frameVal = HasSignal ? _lastStat.FrameMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : "—";
            Color frameColor = Faint;
            if (HasSignal)
            {
                frameColor = Ink;
                if (_lastStat.FrameMs > 33f) frameColor = Bad;
                else if (_lastStat.FrameMs > 20f) frameColor = Warn;
            }
            using (var frameBrush = new SolidBrush(frameColor))
            using (var format = Typographic())
            {
                g.DrawString(frameVal, _fValue, frameBrush, 506.5f * _s, 30.5f * _s, format);
                if (HasSignal)
                {
                    float numW = g.MeasureString(frameVal, _fValue, 1000, format).Width;
                    float unitY = 30.5f * _s + _fValue.GetHeight(g) - _fUnit.GetHeight(g) - 1.2f * _s;
                    using (var unitBrush = new SolidBrush(Color.FromArgb(205, Dim)))
                        g.DrawString("ms", _fUnit, unitBrush, 506.5f * _s + numW + 4f * _s, unitY);
                }
            }
        }

        private void DrawSystemMetricLabels(Graphics g)
        {
            DrawMetricLabel(g, 642f, "CPU");
            DrawMetricLabel(g, 724f, "GPU");
            DrawMetricLabel(g, 806f, "RAM");
        }

        private void DrawMetricLabel(Graphics g, float x, string label)
        {
            using (var labelBrush = new SolidBrush(Dim))
                DrawTracked(g, label, _fLabel, labelBrush, x * _s, 15.5f * _s, 0.95f * _s);
        }

        private void DrawSystemMetricValues(Graphics g)
        {
            DrawMetricValue(g, 642f, _cpu);
            DrawMetricValue(g, 724f, _gpu);
            DrawMetricValue(g, 806f, _ram);
        }

        private void DrawFullFrameValue(Graphics g, float x)
        {
            string frameVal = HasSignal
                ? _lastStat.FrameMs.ToString("0.0", CultureInfo.InvariantCulture) : "—";
            Color color = Faint;
            if (HasSignal)
            {
                color = Ink;
                if (_lastStat.FrameMs > 33f) color = Bad;
                else if (_lastStat.FrameMs > 20f) color = Warn;
            }
            using (var brush = new SolidBrush(color))
            using (StringFormat format = Typographic())
            {
                g.DrawString(frameVal, _fValue, brush, x * _s, 30.5f * _s, format);
                if (HasSignal)
                {
                    float numW = g.MeasureString(frameVal, _fValue, 1000, format).Width;
                    float unitY = 30.5f * _s + _fValue.GetHeight(g) - _fUnit.GetHeight(g) - 1.2f * _s;
                    using (var unitBrush = new SolidBrush(Dim))
                        g.DrawString("ms", _fUnit, unitBrush, x * _s + numW + 4f * _s, unitY);
                }
            }
        }

        private void DrawFullLowValue(Graphics g, float x)
        {
            string lowVal = HasSignal && _lastStat.Low1 > 0
                ? Math.Round(_lastStat.Low1).ToString("0") : "—";
            Color color = HasSignal && _lastStat.Low1 > 0 ? LowColor(_lastStat) : Faint;
            using (var brush = new SolidBrush(color))
                g.DrawString(lowVal, _fValue, brush, x * _s, 30.5f * _s, Typographic());
        }

        private void DrawFullTime(Graphics g, float x)
        {
            string text = FormatTime(DisplayTime, _settings.Use24Hour, _settings.ShowSeconds);
            using (var brush = new SolidBrush(Ink))
                g.DrawString(text, _fValue, brush, x * _s, 30.5f * _s, Typographic());
        }

        private void DrawFullNetwork(Graphics g, float x)
        {
            DrawNetworkReading(g, _netSample ?? NetworkSample.Sampling(), _fNetValue,
                x * _s, 44.5f * _s, 8f * _s);
        }

        private void DrawNetworkReading(Graphics g, NetworkSample sample, Font font,
            float x, float centerY, float gapPx)
        {
            if (sample == null || sample.State != NetworkState.Ready)
            {
                NetworkSample state = sample ?? NetworkSample.Sampling();
                using (var brush = new SolidBrush(NetworkStatusColor(state.State)))
                    DrawInkCentered(g, FormatNetworkText(state), font, brush, x, centerY);
                return;
            }
            string down = "↓ " + FormatRate(sample.DownloadBytesPerSecond);
            string up = "↑ " + FormatRate(sample.UploadBytesPerSecond);
            float downW = InkBounds(down, font).Width;
            using (var brush = new SolidBrush(Good))
                DrawInkCentered(g, down, font, brush, x, centerY);
            using (var brush = new SolidBrush(AccentBright))
                DrawInkCentered(g, up, font, brush, x + downW + gapPx, centerY);
        }

        private void DrawMetricValue(Graphics g, float x, float value)
        {
            bool hasValue = value >= 0f;
            string text = hasValue ? Math.Round(value).ToString("0") : "—";
            float top = 30.5f * _s;
            using (StringFormat fmt = Typographic())
            {
                using (var brush = new SolidBrush(hasValue ? Ink : Faint))
                    g.DrawString(text, _fSysValue, brush, x * _s, top, fmt);
                if (hasValue)
                {
                    float textW = g.MeasureString(text, _fSysValue, 1000, fmt).Width;
                    float unitY = top + _fSysValue.GetHeight(g) - _fUnit.GetHeight(g) - 1.4f * _s;
                    using (var unitBrush = new SolidBrush(Dim))
                        g.DrawString("%", _fUnit, unitBrush, x * _s + textW + 2.2f * _s, unitY);
                }
            }

            float barX = x * _s;
            float barY = 60.5f * _s;
            float barW = 50f * _s;
            float barH = 2.4f * _s;
            using (GraphicsPath track = RoundRect(new RectangleF(barX, barY, barW, barH), barH / 2f))
            using (var trackBrush = new SolidBrush(Color.FromArgb(Palette.HairlineAlpha + 3, Ink)))
                g.FillPath(trackBrush, track);
            if (hasValue && value > 0.5f)
            {
                float fillW = Math.Max(barH, barW * Math.Min(1f, value / 100f));
                if (fillW > barW) fillW = barW;
                using (GraphicsPath fill = RoundRect(new RectangleF(barX, barY, fillW, barH), barH / 2f))
                using (var fillBrush = new SolidBrush(Color.FromArgb(205, Ink)))
                    g.FillPath(fillBrush, fill);
            }
        }

        // ---------------------------- painting helpers ----------------------------

        private static StringFormat Typographic()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.NoWrap;
            return f;
        }

        private void DrawTracked(Graphics g, string text, Font font, Brush brush, float x, float y, float tracking)
        {
            using (StringFormat fmt = Typographic())
                g.DrawString(text, font, brush, x, y, fmt);
        }

        private static string FitText(Graphics g, string text, Font font, float maxWidth)
        {
            if (text == null) return "";
            if (g.MeasureString(text, font, 1000, Typographic()).Width <= maxWidth) return text;
            for (int n = text.Length - 1; n > 0; n--)
            {
                string candidate = text.Substring(0, n) + "…";
                if (g.MeasureString(candidate, font, 1000, Typographic()).Width <= maxWidth) return candidate;
            }
            return "…";
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0.01f || r.Width <= 0.01f || r.Height <= 0.01f)
            {
                path.AddRectangle(r);
                return path;
            }
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            float right = r.Right;
            float bottom = r.Bottom;
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(right - d, bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // The window is painted through UpdateLayeredWindow.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // The window is painted through UpdateLayeredWindow.
        }

        private void RenderLayered()
        {
            if (!IsHandleCreated || IsDisposed || !Visible) return;
            if (TraceLog.Enabled)
                TraceLog.Write("RenderLayered enter " + Width + "x" + Height + " visible=" + Visible);
            int w = Width;
            int h = Height;
            if (w <= 0 || h <= 0) return;
            try
            {
                if (Palette.RequiresBackdrop && !_renderingPreview)
                {
                    RefreshLiveGlassSurface();
                    // Reuse the cached shadow/rim/label chrome and only
                    // recompose the opaque glass backdrop plus that chrome.
                    // RebuildStaticLayer's glass branch is in-place.
                    RebuildStaticLayer();
                }
                if (_frameBitmap == null || _frameBitmap.Width != w || _frameBitmap.Height != h)
                {
                    if (_frameBitmap != null) { try { _frameBitmap.Dispose(); } catch { } }
                    _frameBitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                }
                using (Graphics g = Graphics.FromImage(_frameBitmap)) DrawLayered(g);
                if (TraceLog.Enabled) TraceLog.Write("RenderLayered drawn");
                // Opacity is folded into the premultiply pass in PushLayeredBitmap,
                // so the frame is no longer locked and rewritten a second time.
                PushLayeredBitmap(_frameBitmap, _settings.Opacity);
                if (TraceLog.Enabled) TraceLog.Write("RenderLayered pushed");
            }
            catch (Exception ex)
            {
                // Never let a transient painting failure take the overlay down.
                TraceLog.Write("RenderLayered error " + ex);
            }
        }

        private void PushLayeredBitmap(Bitmap bmp, int opacity)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] pixels;
            int length;
            int stride;
            try
            {
                stride = data.Stride;
                length = stride * h;
                if (_framePixels == null || _framePixels.Length < length)
                    _framePixels = new byte[length];
                pixels = _framePixels;
                Marshal.Copy(data.Scan0, pixels, 0, length);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            ApplyOpacityAndPremultiply(pixels, stride, w, h, opacity);

            var bmi = new BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = 0; // BI_RGB

            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = CreateCompatibleDC(screenDc);
            IntPtr bits;
            IntPtr hBitmap = CreateDIBSection(memDc, ref bmi, 0, out bits, IntPtr.Zero, 0);
            if (hBitmap == IntPtr.Zero)
            {
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
                return;
            }
            try
            {
                Marshal.Copy(pixels, 0, bits, length);
                IntPtr old = SelectObject(memDc, hBitmap);
                var dst = new POINT { x = Left, y = Top };
                var size = new SIZE { cx = w, cy = h };
                var src = new POINT { x = 0, y = 0 };
                var blend = new BLENDFUNCTION
                {
                    BlendOp = 0, // AC_SRC_OVER
                    BlendFlags = 0,
                    SourceConstantAlpha = 255,
                    AlphaFormat = 1 // AC_SRC_ALPHA
                };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
                SelectObject(memDc, old);
            }
            finally
            {
                DeleteObject(hBitmap);
                DeleteDC(memDc);
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x; public int y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx; public int cy; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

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

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc,
            uint crKey, ref BLENDFUNCTION pblend, uint dwFlags);
    }
}
