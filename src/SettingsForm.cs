using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// FrameBar's settings window. The chrome, rail and footer are part of the
    /// same paper-and-graphite surface: the dark rail runs through the title
    /// area, a normal taskbar window is exposed to Windows, and the five rail
    /// entries are real pages rather than painted decoration. Sizes are laid
    /// out from the live client area so the sheet behaves like a regular
    /// resizable desktop window instead of a fixed screenshot.
    /// </summary>
    internal sealed class SettingsForm : Form
    {
        private static readonly Color Paper = Color.FromArgb(244, 241, 234);
        private static readonly Color PaperLight = Color.FromArgb(251, 249, 244);
        private static readonly Color Ink = Color.FromArgb(32, 35, 31);
        private static readonly Color Muted = Color.FromArgb(96, 100, 91);
        private static readonly Color Faint = Color.FromArgb(132, 132, 122);
        private static readonly Color Copper = Color.FromArgb(162, 84, 42);
        private static readonly Color CopperDark = Color.FromArgb(139, 67, 31);
        private static readonly Color Hairline = Color.FromArgb(215, 209, 197);
        private static readonly Color SidebarInk = Color.FromArgb(31, 35, 32);
        private static readonly Color SidebarText = Color.FromArgb(233, 230, 219);
        private static readonly Color SidebarMuted = Color.FromArgb(156, 160, 149);
        private static readonly Color SidebarRule = Color.FromArgb(66, 73, 67);
        private static readonly Color SidebarNumber = Color.FromArgb(198, 151, 102);

        private const int PageCount = 5;
        private const string VersionLabel = "v1.6.8";
        private const int WM_NCCALCSIZE = 0x0083;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCACTIVATE = 0x0086;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 2;
        private const int HTLEFT = 10;
        private const int HTRIGHT = 11;
        private const int HTTOP = 12;
        private const int HTTOPLEFT = 13;
        private const int HTTOPRIGHT = 14;
        private const int HTBOTTOM = 15;
        private const int HTBOTTOMLEFT = 16;
        private const int HTBOTTOMRIGHT = 17;

        private static readonly string[] PageTitles =
        {
            "主题", "外观与交互", "显示项与时间", "网络速度", "开机自启动"
        };

        private static readonly string[] PageSubtitles =
        {
            "选择悬浮条的配色与材质。",
            "调整透明度、单行高度与出现方式。",
            "选择要读出的指标，以及时间的显示方式。",
            "设定上传、下载速度的刷新频率。",
            "决定登录 Windows 后是否自动启动。"
        };

        private readonly AppSettings _working;
        private readonly float _scale;
        private readonly bool _allowStartup;
        private readonly bool _startupInitiallyEnabled;
        private readonly int _sidebarWidth;
        private readonly int _titleHeight;
        private readonly int _footerHeight;
        private readonly int _grip;
        private readonly int _pad;
        private AppSettings _result;
        private int _activePageIndex = -1;
        private int _nextTabIndex;
        private Rectangle _normalBounds;
        private bool _suppressNormalBounds;
        private FormWindowState _lastWindowState = FormWindowState.Normal;
        private bool _animationsEnabled;
        private Timer _windowAnimationTimer;
        private Timer _pageAnimationTimer;
        private PageTransitionLayer _pageTransition;
        private WindowMotionLayer _windowMotionLayer;
        private int _windowAnimationStart;
        private int _windowAnimationDuration;
        private float _windowAnimationFromOpacity;
        private Rectangle _windowAnimationBase;
        private Rectangle _windowAnimationStartBounds;
        private Rectangle _windowAnimationEndBounds;
        private bool _windowAnimationZoom;
        private bool _windowAnimationOpening;
        private bool _windowAnimationClosing;
        private bool _allowClose;
        private DialogResult? _pendingDialogResult;
        private int _pageAnimationStart;
        private int _pageAnimationDuration;

        private Panel _pageHost;
        private PagePanel[] _pages;
        private QuietNavButton[] _navButtons;
        private WindowCaptionButton _minimizeButton;
        private WindowCaptionButton _maximizeButton;
        private WindowCaptionButton _closeButton;
        private QuietButton _okButton;
        private QuietButton _cancelButton;
        private ToolTip _toolTips;

        private string _sidebarThemeName = "";
        private Color _sidebarAccent = Copper;

        private readonly Font _font;
        private readonly Font _smallFont;
        private readonly Font _captionFont;
        private readonly Font _titleFont;
        private readonly Font _subtitleFont;
        private readonly Font _sectionFont;
        private readonly Font _numberFont;
        private readonly Font _valueFont;
        private readonly Font _wordmarkFont;
        private readonly Font _buttonFont;

        private QuietThemePicker _themePicker;
        private Label _themeLabel;
        private Label _themeDescription;
        private ThemePreviewControl _themePreview;
        private Label _themeNote;

        private QuietSlider _opacity;
        private Label _opacityValue;
        private Label _opacityLabel;
        private Label _heightLabel;
        private Label _heightUnit;
        private Label _appearanceGroup;
        private Label _appearanceHint;
        private Panel _appearanceRule1;
        private Panel _appearanceRule2;
        private QuietNumberBox _height;
        private CheckBox _autoMini;
        private CheckBox _gameOnly;

        private Label _displayHeading;
        private Label _displayHint;
        private Label _timeHeading;
        private Label _timeHint;
        private Panel _displayRule;
        private CheckBox[] _displayChecks;
        private CheckBox _showFps;
        private CheckBox _showFpsSparkline;
        private CheckBox _showFrameTime;
        private CheckBox _showLow;
        private CheckBox _showCpu;
        private CheckBox _showGpu;
        private CheckBox _showRam;
        private CheckBox _showTime;
        private CheckBox _showNetwork;
        private CheckBox _use24Hour;
        private CheckBox _showSeconds;

        private Label _networkLabel;
        private Label _networkUnit;
        private Label _networkRange;
        private Label _networkHeading;
        private Label _networkBody;
        private Label _networkFoot;
        private Panel _networkRule;
        private QuietNumberBox _intervalSeconds;
        private int _initialIntervalSeconds;

        private CheckBox _startup;
        private Label _startupNote;

        public SettingsForm(AppSettings current, float scale, bool startupEnabled, bool allowStartup)
            : this(current, scale, startupEnabled, allowStartup, null, Rectangle.Empty)
        {
        }

        internal SettingsForm(AppSettings current, float scale, bool startupEnabled, bool allowStartup,
            Screen preferredScreen, Rectangle preferredWorkArea)
        {
            if (current == null) throw new ArgumentNullException("current");
            _working = current.Clone();
            Screen targetScreen = preferredScreen ?? Screen.PrimaryScreen;
            Rectangle work = preferredWorkArea.Width > 0 && preferredWorkArea.Height > 0
                ? preferredWorkArea : targetScreen.WorkingArea;
            float requestedScale = scale > 0.1f ? scale : 1f;
            // The sheet's layout is authored in logical units (minimum
            // 880 x 620). On a small physical display at 150-200% scaling the
            // raw DPI factor would make that minimum larger than the monitor
            // and clip fixed-size labels. Cap the effective scale so the whole
            // sheet fits this screen while every control keeps its proportions.
            float fitScale = Math.Min(work.Width / 880f, work.Height / 620f);
            float effectiveScale = Math.Min(requestedScale, fitScale);
            _scale = effectiveScale > 0.1f ? effectiveScale : 0.1f;
            _allowStartup = allowStartup;
            _startupInitiallyEnabled = startupEnabled;

            _sidebarWidth = Px(224);
            _titleHeight = Px(48);
            _footerHeight = Px(84);
            _grip = Math.Max(4, Px(6));
            _pad = Px(36);

            _font = MakeFont("Microsoft YaHei UI", 13.5f, FontStyle.Regular);
            _smallFont = MakeFont("Microsoft YaHei UI", 12f, FontStyle.Regular);
            _captionFont = MakeFont("Microsoft YaHei UI", 11.5f, FontStyle.Regular);
            _titleFont = MakeFont("Microsoft YaHei UI", 28f, FontStyle.Bold);
            _subtitleFont = MakeFont("Microsoft YaHei UI", 13f, FontStyle.Regular);
            _sectionFont = MakeFont("Microsoft YaHei UI", 16.5f, FontStyle.Bold);
            _numberFont = MakeFont("Bahnschrift SemiBold", 11.5f, FontStyle.Regular);
            _valueFont = MakeFont("Bahnschrift SemiBold", 16f, FontStyle.Regular);
            _wordmarkFont = MakeFont("Bahnschrift SemiBold", 18.5f, FontStyle.Regular);
            _buttonFont = MakeFont("Microsoft YaHei UI", 13.5f, FontStyle.Regular);

            AutoScaleMode = AutoScaleMode.None;
            Text = "FrameBar 设置";
            StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = true;
            MinimizeBox = true;
            ControlBox = true;
            ShowInTaskbar = true;
            TopMost = false;
            KeyPreview = true;
            AutoScroll = false;
            DoubleBuffered = true;
            BackColor = Paper;
            ForeColor = Ink;
            Font = _font;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            int minW = Math.Min(Px(880), work.Width);
            int minH = Math.Min(Px(620), work.Height);
            MinimumSize = new Size(minW, minH);
            int startW = Math.Max(minW, Math.Min(Px(940), work.Width));
            int startH = Math.Max(minH, Math.Min(Px(700), work.Height));
            ClientSize = new Size(startW, startH);
            Location = new Point(work.Left + (work.Width - startW) / 2,
                work.Top + (work.Height - startH) / 2);

            ThemeDefinition selected = ThemeCatalog.Get(_working.Theme);
            _sidebarThemeName = selected.Name;
            _sidebarAccent = selected.Accent;

            SuspendLayout();
            _pages = new PagePanel[PageCount];

            _pageHost = new Panel();
            _pageHost.BackColor = Paper;
            _pageHost.TabStop = false;
            _pageHost.TabIndex = 0;
            Controls.Add(_pageHost);
            BuildThemePage();
            BuildAppearancePage();
            BuildDisplayPage();
            BuildNetworkPage();
            BuildStartupPage();
            _pageTransition = new PageTransitionLayer(Paper);
            _pageTransition.Visible = false;
            _pageHost.Controls.Add(_pageTransition);
            _windowMotionLayer = new WindowMotionLayer(Paper);
            _windowMotionLayer.Visible = false;
            _windowMotionLayer.Enabled = false;
            Controls.Add(_windowMotionLayer);

            BuildNavigation();
            BuildWindowButtons();
            BuildFooterButtons();

            _toolTips = new ToolTip();
            _toolTips.AutoPopDelay = 4000;
            _toolTips.InitialDelay = 450;
            _toolTips.ReshowDelay = 100;
            _toolTips.SetToolTip(_minimizeButton, "最小化");
            _toolTips.SetToolTip(_maximizeButton, "最大化");
            _toolTips.SetToolTip(_closeButton, "关闭");

            _animationsEnabled = Native.ClientAreaAnimationsEnabled();
            ShowPage(0, false);
            ResumeLayout();
            LayoutChrome();
            if (_animationsEnabled) Opacity = 0;
        }

        public AppSettings Result
        {
            get { return _result != null ? _result.Clone() : _working.Clone(); }
        }

        public bool StartupAtLogon
        {
            get { return _allowStartup && _startup != null && _startup.Checked; }
        }

        /// <summary>Used by previews and geometry tests to avoid waiting for motion.</summary>
        internal bool UseAnimations
        {
            get { return _animationsEnabled; }
            set
            {
                _animationsEnabled = value;
                if (!Visible)
                {
                    EndWindowAnimation();
                    Opacity = value ? 0 : 1;
                }
            }
        }

        private int Px(float logical)
        {
            return (int)Math.Round(logical * _scale);
        }

        private Font MakeFont(string family, float pixelSize, FontStyle style)
        {
            try { return new Font(family, pixelSize * _scale, style, GraphicsUnit.Pixel); }
            catch { return new Font("Segoe UI", pixelSize * _scale, style, GraphicsUnit.Pixel); }
        }

        private int NextTab()
        {
            return _nextTabIndex++;
        }

        private Label MakeLabel(Control parent, string text, int x, int y, int w, int h,
            Font font, Color color)
        {
            var label = new Label();
            label.Text = text;
            label.Font = font ?? _font;
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.AutoSize = false;
            label.UseMnemonic = false;
            label.TabStop = false;
            label.Location = new Point(Px(x), Px(y));
            label.Size = new Size(Px(w), Px(h));
            parent.Controls.Add(label);
            return label;
        }

        private Label MakeBodyLabel(Control parent, string text, Font font, Color color)
        {
            var label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.AutoSize = false;
            label.UseMnemonic = false;
            label.TabStop = false;
            parent.Controls.Add(label);
            return label;
        }

        private Panel MakeRule(Control parent, int x, int y, int w)
        {
            var line = new Panel();
            line.BackColor = Hairline;
            line.Location = new Point(Px(x), Px(y));
            line.Size = new Size(Px(w), Math.Max(1, Px(1)));
            line.TabStop = false;
            parent.Controls.Add(line);
            return line;
        }

        private CheckBox MakeCheck(Control parent, string text, int x, int y, bool value)
        {
            var check = new QuietCheckBox();
            check.AccentColor = Copper;
            check.InkColor = Ink;
            check.QuietColor = Faint;
            check.BoxSize = Px(18);
            check.Gap = Px(9);
            check.Text = text;
            check.Font = _font;
            check.Location = new Point(Px(x), Px(y));
            check.Checked = value;
            check.TabIndex = NextTab();
            parent.Controls.Add(check);
            return check;
        }

        private QuietNumberBox MakeNumber(Control parent, int x, int y, int w, int minimum,
            int maximum, int value)
        {
            var number = new QuietNumberBox();
            number.Font = _font;
            number.UiScale = _scale;
            number.FillColor = PaperLight;
            number.InkColor = Ink;
            number.BorderColor = Color.FromArgb(190, 183, 169);
            number.FocusBorderColor = Copper;
            number.HoverColor = Color.FromArgb(236, 229, 216);
            number.PressedColor = Color.FromArgb(225, 215, 198);
            number.GlyphColor = Color.FromArgb(110, 103, 91);
            number.ButtonWidth = Px(28);
            number.HorizontalPadding = Px(9);
            number.CornerRadius = Px(6);
            number.Minimum = minimum;
            number.Maximum = maximum;
            number.Value = Math.Max(minimum, Math.Min(maximum, value));
            number.Location = new Point(Px(x), Px(y));
            number.Size = new Size(Px(w), Px(29));
            number.TabIndex = NextTab();
            parent.Controls.Add(number);
            return number;
        }

        private PagePanel NewPage(int index)
        {
            var page = new PagePanel();
            page.BackColor = Paper;
            page.Heading = PageTitles[index];
            page.Description = PageSubtitles[index];
            page.TabStop = false;
            page.Visible = false;
            page.Paint += delegate(object sender, PaintEventArgs e)
            {
                PaintPageHeader((PagePanel)sender, e);
            };
            _pageHost.Controls.Add(page);
            _pages[index] = page;
            _nextTabIndex = 10;
            return page;
        }

        // ------------------------------------------------------------------
        // Pages
        // ------------------------------------------------------------------

        private void BuildThemePage()
        {
            PagePanel page = NewPage(0);
            ThemeDefinition initial = ThemeCatalog.Get(_working.Theme);

            _themeLabel = MakeBodyLabel(page, "风格", _font, Muted);
            _themePicker = new QuietThemePicker();
            _themePicker.Font = _font;
            _themePicker.UiScale = _scale;
            _themePicker.FillColor = PaperLight;
            _themePicker.HoverFillColor = Color.FromArgb(247, 243, 235);
            _themePicker.BorderColor = Color.FromArgb(190, 183, 169);
            _themePicker.FocusBorderColor = Copper;
            _themePicker.InkColor = Ink;
            _themePicker.MutedColor = Color.FromArgb(110, 103, 91);
            _themePicker.CheckColor = CopperDark;
            _themePicker.AccessibleName = "界面主题";
            _themePicker.AccessibleDescription = "按上、下方向键浏览，按回车选择";
            ThemeDefinition[] themes = ThemeCatalog.All;
            _themePicker.Items = themes;
            int initialIndex = ThemeCatalog.IndexOf(initial.Id);
            _themePicker.SelectedIndex = initialIndex >= 0 ? initialIndex : 0;
            _themePicker.TabIndex = NextTab();
            page.Controls.Add(_themePicker);

            _themeDescription = MakeBodyLabel(page, initial.Blurb, _smallFont, Muted);
            _themePreview = new ThemePreviewControl(initial, _scale, _font, _smallFont);
            _themePreview.TabStop = false;
            page.Controls.Add(_themePreview);
            _themeNote = MakeBodyLabel(page,
                "预览使用合成场景；点击「确定」后才会应用到悬浮条。", _captionFont, Muted);

            _themePicker.SelectedIndexChanged += delegate
            {
                ThemeDefinition selected = _themePicker.SelectedItem;
                if (selected == null) return;
                _themeDescription.Text = selected.Blurb;
                _themePreview.SetTheme(selected);
                _sidebarThemeName = selected.Name;
                _sidebarAccent = selected.Accent;
                Invalidate(new Rectangle(0, Math.Max(0, ClientSize.Height - Px(150)),
                    _sidebarWidth, Px(150)));
            };
            page.Scroll += delegate { _themePicker.CloseDropDown(); };
        }

        private void BuildAppearancePage()
        {
            PagePanel page = NewPage(1);
            _opacityLabel = MakeBodyLabel(page, "整体不透明度", _font, Ink);

            var quietSlider = new QuietSlider();
            quietSlider.TrackColor = Color.FromArgb(217, 209, 194);
            quietSlider.FillColor = Copper;
            quietSlider.ThumbBorderColor = CopperDark;
            quietSlider.ThumbCenterColor = PaperLight;
            quietSlider.Inset = Px(11);
            quietSlider.ThumbSize = Px(16);
            quietSlider.TrackHeight = Px(4);
            _opacity = quietSlider;
            _opacity.Font = _font;
            _opacity.Minimum = AppSettings.MinOpacity;
            _opacity.Maximum = AppSettings.MaxOpacity;
            _opacity.Value = _working.Opacity;
            _opacity.SmallChange = 1;
            _opacity.LargeChange = 5;
            _opacity.BackColor = Paper;
            _opacity.AccessibleName = "整体不透明度";
            _opacity.TabIndex = NextTab();
            _opacity.ValueChanged += delegate
            {
                _opacityValue.Text = _opacity.Value.ToString() + "%";
            };
            page.Controls.Add(_opacity);
            _opacityValue = MakeBodyLabel(page, _opacity.Value.ToString() + "%", _valueFont, Copper);
            _opacityValue.TextAlign = ContentAlignment.MiddleRight;
            _appearanceRule1 = MakeRule(page, 0, 0, 10);
            _heightLabel = MakeBodyLabel(page, "单行高度", _font, Ink);
            _height = MakeNumber(page, 0, 0, 80, AppSettings.MinCompactHeight,
                AppSettings.MaxCompactHeight, _working.CompactHeight);
            _height.AccessibleName = "单行高度（像素）";
            _heightUnit = MakeBodyLabel(page, "像素 · 24–44", _captionFont, Muted);
            _appearanceRule2 = MakeRule(page, 0, 0, 10);
            _appearanceGroup = MakeBodyLabel(page, "出现方式", _sectionFont, Ink);
            _autoMini = MakeCheck(page, "吸顶自动折叠成单行", 2, 0, _working.AutoMini);
            _gameOnly = MakeCheck(page, "只跟随前台游戏", 2, 0, _working.GameOnly);
            _appearanceHint = MakeBodyLabel(page, "托盘右键或热键可显隐；双击托盘图标打开设置，悬浮条上不放按钮。", _captionFont, Muted);
        }

        private void BuildDisplayPage()
        {
            PagePanel page = NewPage(2);
            _displayHeading = MakeBodyLabel(page, "悬浮条读数", _sectionFont, Ink);
            _displayHint = MakeBodyLabel(page, "显示顺序与悬浮条一致：CPU → RAM → GPU。", _captionFont, Muted);
            _displayRule = MakeRule(page, 0, 0, 10);

            _showFps = MakeCheck(page, "FPS", 2, 0, _working.ShowFps);
            _showFrameTime = MakeCheck(page, "帧耗时", 140, 0, _working.ShowFrameTime);
            _showLow = MakeCheck(page, "1% Low", 278, 0, _working.ShowLow);
            _showCpu = MakeCheck(page, "CPU", 416, 0, _working.ShowCpu);
            _showRam = MakeCheck(page, "内存", 2, 0, _working.ShowRam);
            _showGpu = MakeCheck(page, "GPU", 140, 0, _working.ShowGpu);
            _showTime = MakeCheck(page, "时间", 278, 0, _working.ShowTime);
            _showNetwork = MakeCheck(page, "上传/下载速度", 416, 0, _working.ShowNetwork);
            _displayChecks = new CheckBox[]
            {
                _showFps, _showFrameTime, _showLow, _showCpu,
                _showRam, _showGpu, _showTime, _showNetwork
            };
            _showFpsSparkline = MakeCheck(page, "收起时在 FPS 数字旁显示折线小图", 2, 0,
                _working.ShowFpsSparkline);
            _showFpsSparkline.Enabled = _showFps.Checked;
            _showFps.CheckedChanged += delegate
            {
                _showFpsSparkline.Enabled = _showFps.Checked;
            };

            _timeHeading = MakeBodyLabel(page, "时间", _sectionFont, Ink);
            _use24Hour = MakeCheck(page, "24 小时制", 2, 0, _working.Use24Hour);
            _showSeconds = MakeCheck(page, "时间显示秒", 140, 0, _working.ShowSeconds);
            _timeHint = MakeBodyLabel(page, "时间格式仅在显示「时间」时生效。", _captionFont, Muted);
        }

        private void BuildNetworkPage()
        {
            PagePanel page = NewPage(3);
            _networkLabel = MakeBodyLabel(page, "刷新间隔", _font, Ink);
            _intervalSeconds = MakeNumber(page, 0, 0, 78, 1,
                AppSettings.MaxNetIntervalMs / 1000,
                Math.Max(1, Math.Min(AppSettings.MaxNetIntervalMs / 1000,
                    (_working.NetIntervalMs + 500) / 1000)));
            _intervalSeconds.AccessibleName = "网络刷新间隔（秒）";
            _initialIntervalSeconds = (int)_intervalSeconds.Value;
            _networkUnit = MakeBodyLabel(page, "秒", _font, Ink);
            _networkRange = MakeBodyLabel(page, "可调范围 1–10", _captionFont, Muted);
            _networkRule = MakeRule(page, 0, 0, 10);
            _networkHeading = MakeBodyLabel(page, "采集方式", _sectionFont, Ink);
            _networkBody = MakeBodyLabel(page,
                "汇总活动网卡的收发字节，换算上传 / 下载速度。只读取系统计数器，不产生测试流量。",
                _smallFont, Muted);
            _networkFoot = MakeBodyLabel(page,
                "刷新间隔越短，速度变化越灵敏；设置会在点击「确定」后保存。",
                _captionFont, Faint);
        }

        private void BuildStartupPage()
        {
            PagePanel page = NewPage(4);
            _startup = MakeCheck(page, "登录 Windows 后自动启动 FrameBar", 2, 0,
                _allowStartup && _startupInitiallyEnabled);
            _startup.Enabled = _allowStartup;
            string note = _allowStartup
                ? "使用当前用户的登录启动项，不需要安装服务。自启动会静默运行；FPS 仍需从托盘菜单选择「以管理员身份重启（启用 FPS）」。\r\n\r\n移动 FrameBar.exe 后请重新勾选此项。"
                : "演示模式不会修改系统启动项。";
            _startupNote = MakeBodyLabel(page, note, _smallFont, Muted);
        }

        // ------------------------------------------------------------------
        // Chrome
        // ------------------------------------------------------------------

        private void BuildNavigation()
        {
            _navButtons = new QuietNavButton[PageCount];
            int top = _titleHeight + Px(70);
            for (int i = 0; i < PageCount; i++)
            {
                int pageIndex = i;
                var nav = new QuietNavButton();
                nav.NumberText = (i + 1).ToString("00");
                nav.Caption = PageTitles[i];
                nav.Font = _font;
                nav.NumberFont = _numberFont;
                nav.RailColor = SidebarInk;
                nav.BackColor = SidebarInk;
                nav.Size = new Size(_sidebarWidth - Px(24), Px(40));
                nav.Location = new Point(Px(12), top + i * Px(44));
                nav.TabIndex = 1 + i;
                nav.AccessibleName = PageTitles[i];
                nav.AccessibleDescription = "第 " + (i + 1) + " 页，共 " + PageCount + " 页";
                nav.Click += delegate { ShowPage(pageIndex, false); };
                nav.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Right)
                    {
                        FocusNavigation((pageIndex + 1) % PageCount);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                    else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Left)
                    {
                        FocusNavigation((pageIndex + PageCount - 1) % PageCount);
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                    }
                };
                _navButtons[i] = nav;
                Controls.Add(nav);
            }
        }

        private void BuildWindowButtons()
        {
            _minimizeButton = MakeCaptionButton(CaptionGlyph.Minimize, "最小化");
            _maximizeButton = MakeCaptionButton(CaptionGlyph.Maximize, "最大化");
            _closeButton = MakeCaptionButton(CaptionGlyph.Close, "关闭");
            _minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            _maximizeButton.Click += delegate { ToggleMaximize(); };
            _closeButton.Click += delegate { Close(); };
        }

        private WindowCaptionButton MakeCaptionButton(CaptionGlyph glyph, string accessibleName)
        {
            var button = new WindowCaptionButton();
            button.Glyph = glyph;
            button.UiScale = _scale;
            button.IdleColor = Paper;
            button.AccessibleName = accessibleName;
            button.TabStop = false;
            Controls.Add(button);
            return button;
        }

        private void BuildFooterButtons()
        {
            _okButton = new QuietButton();
            _okButton.Text = "确定";
            _okButton.Font = _buttonFont;
            _okButton.FillColor = Copper;
            _okButton.HoverColor = CopperDark;
            _okButton.BorderColor = Copper;
            _okButton.TextColor = Color.FromArgb(255, 249, 240);
            _okButton.Radius = Px(6);
            _okButton.TabIndex = 90;
            _okButton.Click += delegate { SaveAndClose(); };
            Controls.Add(_okButton);

            _cancelButton = new QuietButton();
            _cancelButton.Text = "取消";
            _cancelButton.Font = _buttonFont;
            _cancelButton.FillColor = PaperLight;
            _cancelButton.HoverColor = Color.FromArgb(234, 227, 215);
            _cancelButton.BorderColor = Color.FromArgb(191, 183, 169);
            _cancelButton.TextColor = Ink;
            _cancelButton.Radius = Px(6);
            _cancelButton.TabIndex = 91;
            _cancelButton.DialogResult = DialogResult.None;
            _cancelButton.Click += delegate { BeginClose(DialogResult.Cancel); };
            Controls.Add(_cancelButton);

            AcceptButton = _okButton;
        }

        private void LayoutChrome()
        {
            if (_pageHost == null || _pages == null || _maximizeButton == null ||
                _okButton == null || ClientSize.Width < Px(240) || ClientSize.Height < Px(240))
                return;

            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int pageW = Math.Max(1, w - _sidebarWidth - _grip);
            int pageH = Math.Max(1, h - _titleHeight - _footerHeight);
            _pageHost.Bounds = new Rectangle(_sidebarWidth, _titleHeight, pageW, pageH);
            for (int i = 0; i < _pages.Length; i++)
                _pages[i].Bounds = new Rectangle(0, 0, _pageHost.ClientSize.Width, _pageHost.ClientSize.Height);
            if (_pageTransition != null)
                _pageTransition.Bounds = new Rectangle(0, 0, _pageHost.ClientSize.Width, _pageHost.ClientSize.Height);

            int buttonW = Px(40);
            int buttonH = Px(30);
            int gap = Px(2);
            int top = (_titleHeight - buttonH) / 2;
            int right = Px(10);
            _closeButton.Bounds = new Rectangle(w - right - buttonW, top, buttonW, buttonH);
            _maximizeButton.Bounds = new Rectangle(_closeButton.Left - gap - buttonW, top, buttonW, buttonH);
            _minimizeButton.Bounds = new Rectangle(_maximizeButton.Left - gap - buttonW, top, buttonW, buttonH);

            int margin = Px(24);
            int footerButtonW = Px(88);
            int footerButtonH = Px(36);
            int footerGap = Px(10);
            _cancelButton.Size = new Size(footerButtonW, footerButtonH);
            _cancelButton.Location = new Point(w - margin - footerButtonW, h - margin - footerButtonH);
            _okButton.Size = new Size(footerButtonW, footerButtonH);
            _okButton.Location = new Point(_cancelButton.Left - footerGap - footerButtonW, _cancelButton.Top);

            LayoutPages();
            Invalidate();
        }

        private void LayoutPages()
        {
            // Re-laying out controls that live inside an AutoScroll panel while
            // it is scrolled would interpret the absolute positions below as
            // viewport coordinates, adding the current scroll offset every
            // time the window is resized. Park every page at the top while
            // positions are assigned, then restore the user's scroll position.
            Point[] scrollOffsets = SuspendPageScroll();
            int usableW = _pages[0].ClientSize.Width - _pad * 2;
            if (usableW < Px(220))
            {
                RestorePageScroll(scrollOffsets);
                return;
            }

            // 01 — Theme.
            PagePanel themePage = _pages[0];
            _themeLabel.Location = new Point(_pad, Px(131));
            _themeLabel.Size = new Size(Px(56), Px(26));
            _themePicker.Location = new Point(_pad + Px(58), Px(124));
            _themePicker.Size = new Size(Px(296), Px(34));
            int descriptionX = _themePicker.Right + Px(20);
            _themeDescription.Location = new Point(descriptionX, Px(129));
            _themeDescription.Size = new Size(Math.Max(Px(100), _pad + usableW - descriptionX), Px(44));
            _themePreview.Location = new Point(_pad, Px(198));
            _themePreview.Size = new Size(usableW, Px(76));
            _themeNote.Location = new Point(_pad, Px(286));
            _themeNote.Size = new Size(usableW, Px(22));
            themePage.AutoScrollMinSize = new Size(0, Px(340));

            // 02 — Appearance.
            PagePanel appearancePage = _pages[1];
            int labelW = Px(150);
            int valueW = Px(64);
            int sliderX = _pad + labelW + Px(8);
            int sliderW = Math.Max(Px(140), usableW - labelW - Px(8) - Px(16) - valueW);
            _opacityLabel.Location = new Point(_pad, Px(131));
            _opacityLabel.Size = new Size(labelW, Px(26));
            _opacity.Bounds = new Rectangle(sliderX, Px(125), sliderW, Px(34));
            _opacityValue.Location = new Point(_pad + usableW - valueW, Px(131));
            _opacityValue.Size = new Size(valueW, Px(26));
            _appearanceRule1.Location = new Point(_pad, Px(176));
            _appearanceRule1.Size = new Size(usableW, Math.Max(1, Px(1)));
            _heightLabel.Location = new Point(_pad, Px(197));
            _heightLabel.Size = new Size(labelW, Px(26));
            _height.Location = new Point(_pad + labelW + Px(8), Px(187));
            _height.Size = new Size(Px(80), Px(30));
            _heightUnit.Location = new Point(_height.Right + Px(12), Px(197));
            _heightUnit.Size = new Size(Math.Max(Px(100), _pad + usableW - _heightUnit.Left), Px(24));
            _appearanceRule2.Location = new Point(_pad, Px(244));
            _appearanceRule2.Size = new Size(usableW, Math.Max(1, Px(1)));
            _appearanceGroup.Location = new Point(_pad, Px(264));
            _appearanceGroup.Size = new Size(usableW, Px(30));
            _autoMini.Location = new Point(_pad, Px(307));
            _gameOnly.Location = new Point(_pad + usableW / 2, Px(307));
            _appearanceHint.Location = new Point(_pad, Px(345));
            _appearanceHint.Size = new Size(usableW, Px(22));
            appearancePage.AutoScrollMinSize = new Size(0, Px(392));

            // 03 — Display items and time.
            PagePanel displayPage = _pages[2];
            int columns = usableW >= Px(520) ? 3 : 2;
            int columnW = usableW / columns;
            _displayHeading.Location = new Point(_pad, Px(128));
            _displayHeading.Size = new Size(usableW, Px(30));
            for (int i = 0; i < _displayChecks.Length; i++)
            {
                _displayChecks[i].Location = new Point(
                    _pad + (i % columns) * columnW, Px(170) + (i / columns) * Px(36));
            }
            int rows = (_displayChecks.Length + columns - 1) / columns;
            int sparklineY = Px(170) + rows * Px(36) + Px(2);
            _showFpsSparkline.Location = new Point(_pad, sparklineY);
            int hintY = sparklineY + Px(32);
            _displayHint.Location = new Point(_pad, hintY);
            _displayHint.Size = new Size(usableW, Px(22));
            int ruleY = hintY + Px(30);
            _displayRule.Location = new Point(_pad, ruleY);
            _displayRule.Size = new Size(usableW, Math.Max(1, Px(1)));
            int timeHeadingY = ruleY + Px(20);
            _timeHeading.Location = new Point(_pad, timeHeadingY);
            _timeHeading.Size = new Size(usableW, Px(30));
            int checksY = timeHeadingY + Px(44);
            _use24Hour.Location = new Point(_pad, checksY);
            _showSeconds.Location = new Point(_pad + columnW, checksY);
            int timeHintY = checksY + Px(38);
            _timeHint.Location = new Point(_pad, timeHintY);
            _timeHint.Size = new Size(usableW, Px(22));
            displayPage.AutoScrollMinSize = new Size(0, _timeHint.Bottom + Px(18));

            // 04 — Network.
            PagePanel networkPage = _pages[3];
            _networkLabel.Location = new Point(_pad, Px(139));
            _networkLabel.Size = new Size(Px(112), Px(26));
            _intervalSeconds.Location = new Point(_pad + Px(124), Px(133));
            _intervalSeconds.Size = new Size(Px(78), Px(30));
            _networkUnit.Location = new Point(_intervalSeconds.Right + Px(8), Px(139));
            _networkUnit.Size = new Size(Px(24), Px(26));
            _networkRange.Location = new Point(_networkUnit.Right + Px(10), Px(139));
            _networkRange.Size = new Size(Math.Max(Px(80), _pad + usableW - _networkRange.Left), Px(24));
            _networkRule.Location = new Point(_pad, Px(194));
            _networkRule.Size = new Size(usableW, Math.Max(1, Px(1)));
            _networkHeading.Location = new Point(_pad, Px(220));
            _networkHeading.Size = new Size(usableW, Px(30));
            int bodyHeight = WrappedHeight(_networkBody.Text, _networkBody.Font, usableW) + Px(2);
            _networkBody.Location = new Point(_pad, Px(260));
            _networkBody.Size = new Size(usableW, Math.Max(Px(24), bodyHeight));
            int footY = _networkBody.Bottom + Px(18);
            int footHeight = WrappedHeight(_networkFoot.Text, _networkFoot.Font, usableW) + Px(2);
            _networkFoot.Location = new Point(_pad, footY);
            _networkFoot.Size = new Size(usableW, Math.Max(Px(22), footHeight));
            networkPage.AutoScrollMinSize = new Size(0, _networkFoot.Bottom + Px(26));

            // 05 — Startup.
            PagePanel startupPage = _pages[4];
            _startup.Location = new Point(_pad, Px(143));
            int startupY = Px(192);
            int startupHeight = WrappedHeight(_startupNote.Text, _startupNote.Font, usableW) + Px(4);
            _startupNote.Location = new Point(_pad, startupY);
            _startupNote.Size = new Size(usableW, Math.Max(Px(24), startupHeight));
            startupPage.AutoScrollMinSize = new Size(0, _startupNote.Bottom + Px(28));
            RestorePageScroll(scrollOffsets);
        }

        private Point[] SuspendPageScroll()
        {
            var offsets = new Point[_pages.Length];
            for (int i = 0; i < _pages.Length; i++)
            {
                PagePanel page = _pages[i];
                if (page == null) continue;
                Point position = page.AutoScrollPosition;
                offsets[i] = new Point(-position.X, -position.Y);
                if (position.X != 0 || position.Y != 0)
                    page.AutoScrollPosition = Point.Empty;
            }
            return offsets;
        }

        private void RestorePageScroll(Point[] offsets)
        {
            if (offsets == null) return;
            for (int i = 0; i < _pages.Length && i < offsets.Length; i++)
            {
                PagePanel page = _pages[i];
                if (page == null) continue;
                if (offsets[i].X != 0 || offsets[i].Y != 0)
                    page.AutoScrollPosition = offsets[i];
            }
        }

        private int WrappedHeight(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text, font, new Size(Math.Max(1, width), 4000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
        }

        // ------------------------------------------------------------------
        // Navigation and window actions
        // ------------------------------------------------------------------

        private void ShowPage(int index, bool focusNavigation)
        {
            if (index < 0 || index >= PageCount || _pages == null || _pages[index] == null) return;
            if (_themePicker != null) _themePicker.CloseDropDown();
            if (_pageTransition != null && _pageTransition.Visible) FinishPageTransition();
            int previous = _activePageIndex;
            bool animate = _animationsEnabled && Visible && IsHandleCreated &&
                _pageTransition != null && previous >= 0 && previous < PageCount && previous != index &&
                _pages[previous].Width > 4 && _pages[previous].Height > 4;
            PagePanel outgoing = animate ? _pages[previous] : null;
            PagePanel incoming = _pages[index];
            if (animate)
            {
                // Put an opaque snapshot of the outgoing page over the host
                // before changing which real page is visible. The host can
                // therefore never expose a blank paint between the two pages.
                Bitmap oldFrame = CapturePage(outgoing);
                if (oldFrame == null || !PreparePageTransition(oldFrame, index > previous ? 1 : -1))
                {
                    if (oldFrame != null) oldFrame.Dispose();
                    animate = false;
                }
            }
            _activePageIndex = index;
            for (int i = 0; i < PageCount; i++)
            {
                bool active = i == index;
                if (_pages[i] != null) _pages[i].Visible = active;
                if (_navButtons != null && _navButtons[i] != null) _navButtons[i].SetSelected(active);
            }
            if (focusNavigation && _navButtons != null && _navButtons[index] != null)
                _navButtons[index].Focus();
            if (ClientSize.Width > 0)
                Invalidate(new Rectangle(_sidebarWidth, 0, Math.Max(1, ClientSize.Width - _sidebarWidth), _titleHeight));
            if (animate) StartPageTransition(incoming, previous, index);
        }

        // ------------------------------------------------------------------
        // Motion
        // ------------------------------------------------------------------

        private Timer EnsureWindowAnimationTimer()
        {
            if (_windowAnimationTimer == null)
            {
                _windowAnimationTimer = new Timer();
                _windowAnimationTimer.Interval = 15;
                _windowAnimationTimer.Tick += OnWindowAnimationTick;
            }
            return _windowAnimationTimer;
        }

        private Bitmap CaptureWindowFrame()
        {
            try
            {
                if (ClientSize.Width <= 1 || ClientSize.Height <= 1) return null;
                var bitmap = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppArgb);
                try
                {
                    DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                    return bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    return null;
                }
            }
            catch { return null; }
        }

        private void ShowWindowMotionFrame(Bitmap frame)
        {
            if (_windowMotionLayer == null || frame == null) return;
            _windowMotionLayer.SetFrame(frame);
            _windowMotionLayer.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            _windowMotionLayer.Visible = true;
            _windowMotionLayer.BringToFront();
        }

        private void HideWindowMotionLayer()
        {
            if (_windowMotionLayer == null) return;
            _windowMotionLayer.Visible = false;
            _windowMotionLayer.ClearFrame();
        }

        private static Rectangle InterpolateBounds(Rectangle from, Rectangle to, float progress)
        {
            float p = Math.Max(0f, Math.Min(1f, progress));
            return new Rectangle(
                from.X + (int)Math.Round((to.X - from.X) * p),
                from.Y + (int)Math.Round((to.Y - from.Y) * p),
                from.Width + (int)Math.Round((to.Width - from.Width) * p),
                from.Height + (int)Math.Round((to.Height - from.Height) * p));
        }

        private void BeginOpenAnimation()
        {
            if (!_animationsEnabled || !Visible || IsDisposed || !IsHandleCreated ||
                WindowState != FormWindowState.Normal)
            {
                Opacity = 1;
                return;
            }
            Rectangle target = Bounds;
            Bitmap frame = CaptureWindowFrame();
            if (frame == null)
            {
                Opacity = 1f;
                return;
            }

            _windowAnimationBase = target;
            int growW = Math.Max(26, (int)Math.Round(target.Width * 0.045f));
            int growH = Math.Max(20, (int)Math.Round(target.Height * 0.045f));
            _windowAnimationStartBounds = new Rectangle(
                target.X - growW / 2, target.Y - growH / 2,
                target.Width + growW, target.Height + growH);
            _windowAnimationEndBounds = target;
            // Start already visible: the shrink should read as a window
            // settling into place, not as a hidden window resizing and only
            // then fading in.
            _windowAnimationFromOpacity = 0.22f;
            _windowAnimationZoom = true;
            // Capture and overlay the finished sheet first. The visible window
            // then starts slightly enlarged and settles into its real bounds;
            // the snapshot keeps text and controls scaled together instead of
            // reflowing them on every frame.
            // Wait for the first timer tick before starting the clock. The
            // first shown frame can include expensive initial painting; it
            // must not consume most of the short scale motion.
            _windowAnimationStart = 0;
            _windowAnimationDuration = 210;
            _windowAnimationOpening = true;
            _windowAnimationClosing = false;
            _pendingDialogResult = null;
            ShowWindowMotionFrame(frame);
            Bounds = _windowAnimationStartBounds;
            Opacity = _windowAnimationFromOpacity;
            EnsureWindowAnimationTimer().Start();
        }

        private void EndWindowAnimation()
        {
            if (_windowAnimationTimer != null) _windowAnimationTimer.Stop();
            _windowAnimationOpening = false;
            _windowAnimationClosing = false;
            _windowAnimationZoom = false;
            HideWindowMotionLayer();
        }

        private void FinishOpeningAnimation()
        {
            if (!_windowAnimationOpening) return;
            _windowAnimationOpening = false;
            if (_windowAnimationTimer != null) _windowAnimationTimer.Stop();
            if (IsHandleCreated && WindowState == FormWindowState.Normal &&
                Bounds != _windowAnimationBase)
                Bounds = _windowAnimationBase;
            _normalBounds = _windowAnimationBase;
            _lastWindowState = FormWindowState.Normal;
            _windowAnimationZoom = false;
            Opacity = 1f;
            try { LayoutChrome(); } catch { }
            HideWindowMotionLayer();
            Invalidate(true);
        }

        private void FinishClosingAnimation()
        {
            if (_windowAnimationTimer != null) _windowAnimationTimer.Stop();
            _windowAnimationClosing = false;
            _windowAnimationZoom = false;
            Opacity = 0f;
            HideWindowMotionLayer();
            CompleteClose();
        }

        private void OnWindowAnimationTick(object sender, EventArgs e)
        {
            if (_windowAnimationStart == 0) _windowAnimationStart = Environment.TickCount;
            float elapsed = unchecked((uint)(Environment.TickCount - _windowAnimationStart));
            float progress = _windowAnimationDuration > 0
                ? Math.Min(1f, elapsed / _windowAnimationDuration) : 1f;
            if (_windowAnimationClosing)
            {
                float eased = progress * progress * (3f - 2f * progress);
                Opacity = _windowAnimationFromOpacity * (1f - eased);
                if (_windowAnimationZoom)
                    Bounds = InterpolateBounds(_windowAnimationStartBounds,
                        _windowAnimationEndBounds, eased);
                if (progress >= 1f)
                    FinishClosingAnimation();
            }
            else if (_windowAnimationOpening)
            {
                float eased = 1f - (float)Math.Pow(1f - progress, 3.0);
                if (_windowAnimationZoom)
                    Bounds = InterpolateBounds(_windowAnimationStartBounds,
                        _windowAnimationEndBounds, eased);
                Opacity = progress >= 1f ? 1f :
                    _windowAnimationFromOpacity + (1f - _windowAnimationFromOpacity) * eased;
                if (progress >= 1f) FinishOpeningAnimation();
            }
            else if (_windowAnimationTimer != null)
            {
                _windowAnimationTimer.Stop();
            }
        }

        private void BeginClose(DialogResult? result)
        {
            if (_allowClose || _windowAnimationClosing) return;
            _pendingDialogResult = result;
            if (_themePicker != null) _themePicker.CloseDropDown();
            if (_windowAnimationOpening) FinishOpeningAnimation();
            if (!_animationsEnabled || !Visible || !IsHandleCreated ||
                WindowState == FormWindowState.Minimized)
            {
                CompleteClose();
                return;
            }
            _windowAnimationBase = Bounds;
            _windowAnimationFromOpacity = Math.Max(0f, Math.Min(1f, (float)Opacity));
            _windowAnimationOpening = false;
            _windowAnimationClosing = true;
            _windowAnimationZoom = false;
            if (WindowState == FormWindowState.Normal)
            {
                Bitmap frame = CaptureWindowFrame();
                if (frame != null)
                {
                    int shrinkW = Math.Max(20, (int)Math.Round(Bounds.Width * 0.040f));
                    int shrinkH = Math.Max(16, (int)Math.Round(Bounds.Height * 0.040f));
                    _windowAnimationStartBounds = Bounds;
                    _windowAnimationEndBounds = new Rectangle(
                        Bounds.X + shrinkW / 2, Bounds.Y + shrinkH / 2,
                        Bounds.Width - shrinkW, Bounds.Height - shrinkH);
                    _windowAnimationZoom = true;
                    ShowWindowMotionFrame(frame);
                }
            }
            _windowAnimationStart = 0;
            _windowAnimationDuration = 155;
            EnsureWindowAnimationTimer().Start();
        }

        private void CompleteClose()
        {
            if (_allowClose) return;
            _allowClose = true;
            EndWindowAnimation();
            DialogResult? pending = _pendingDialogResult;
            if (pending.HasValue) DialogResult = pending.Value;
            Close();
        }

        private Timer EnsurePageAnimationTimer()
        {
            if (_pageAnimationTimer == null)
            {
                _pageAnimationTimer = new Timer();
                _pageAnimationTimer.Interval = 15;
                _pageAnimationTimer.Tick += delegate
                {
                    float elapsed = unchecked((uint)(Environment.TickCount - _pageAnimationStart));
                    float progress = _pageAnimationDuration > 0
                        ? Math.Min(1f, elapsed / _pageAnimationDuration) : 1f;
                    if (progress >= 1f)
                    {
                        FinishPageTransition();
                        return;
                    }
                    float eased = 1f - (float)Math.Pow(1f - progress, 3.0);
                    if (_pageTransition != null) _pageTransition.SetProgress(eased);
                };
            }
            return _pageAnimationTimer;
        }

        private Bitmap CapturePage(PagePanel page)
        {
            try
            {
                if (page == null || page.Width <= 1 || page.Height <= 1) return null;
                var bitmap = new Bitmap(page.Width, page.Height, PixelFormat.Format32bppArgb);
                try
                {
                    page.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                    return bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    return null;
                }
            }
            catch { return null; }
        }

        private bool PreparePageTransition(Bitmap outgoing, int direction)
        {
            if (_pageTransition == null || outgoing == null) return false;
            _pageTransition.Bounds = new Rectangle(0, 0, _pageHost.ClientSize.Width, _pageHost.ClientSize.Height);
            _pageTransition.BeginOutgoing(outgoing, direction);
            _pageTransition.Visible = true;
            _pageTransition.BringToFront();
            _pageTransition.Update();
            return true;
        }

        private void StartPageTransition(PagePanel incoming, int previousIndex, int nextIndex)
        {
            if (_pageTransition == null || incoming == null || nextIndex < 0 || nextIndex >= PageCount) return;
            Bitmap newFrame = CapturePage(incoming);
            if (newFrame == null)
            {
                FinishPageTransition();
                return;
            }
            _pageTransition.SetIncoming(newFrame);
            _pageAnimationStart = Environment.TickCount;
            _pageAnimationDuration = 185;
            EnsurePageAnimationTimer().Start();
        }

        private void FinishPageTransition()
        {
            if (_pageAnimationTimer != null) _pageAnimationTimer.Stop();
            if (_pageTransition != null)
            {
                _pageTransition.Visible = false;
                _pageTransition.ClearFrames();
            }
        }

        private void FocusNavigation(int index)
        {
            ShowPage(index, true);
        }

        private void ToggleMaximize()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                // WinForms adds the standard frame thickness to its own restore
                // calculation. This window has no non-client frame, so restore
                // from the last real normal rectangle instead.
                Rectangle saved = _normalBounds;
                _suppressNormalBounds = true;
                try
                {
                    WindowState = FormWindowState.Normal;
                    if (saved.Width >= MinimumSize.Width && saved.Height >= MinimumSize.Height &&
                        saved.Width > 0 && saved.Height > 0)
                    {
                        Bounds = saved;
                        _normalBounds = saved;
                    }
                }
                finally { _suppressNormalBounds = false; }
            }
            else
            {
                if (WindowState == FormWindowState.Normal) _normalBounds = Bounds;
                try { MaximizedBounds = Screen.FromControl(this).WorkingArea; } catch { }
                WindowState = FormWindowState.Maximized;
            }
        }

        private void RestoreFromMaximizedForDrag(Point grabAtClient)
        {
            Rectangle saved = _normalBounds;
            if (saved.Width <= 0 || saved.Height <= 0 || !IsHandleCreated)
            {
                _suppressNormalBounds = true;
                try { WindowState = FormWindowState.Normal; }
                finally { _suppressNormalBounds = false; }
                return;
            }
            Point screen = PointToScreen(grabAtClient);
            Rectangle work = Screen.FromPoint(screen).WorkingArea;
            int width = Math.Min(saved.Width, work.Width);
            int height = Math.Min(saved.Height, work.Height);
            float ratioX = Width > 0 ? (float)grabAtClient.X / Width : 0.5f;
            int x = screen.X - (int)Math.Round(width * ratioX);
            int y = screen.Y - grabAtClient.Y;
            x = Math.Max(work.Left, Math.Min(x, work.Right - width));
            y = Math.Max(work.Top, Math.Min(y, work.Bottom - height));
            Rectangle target = new Rectangle(x, y, width, height);
            _suppressNormalBounds = true;
            try
            {
                WindowState = FormWindowState.Normal;
                Bounds = target;
                _normalBounds = target;
            }
            finally { _suppressNormalBounds = false; }
        }

        private void SetNormalBounds(Rectangle saved)
        {
            _suppressNormalBounds = true;
            try
            {
                if (WindowState == FormWindowState.Normal) Bounds = saved;
                _normalBounds = saved;
            }
            finally { _suppressNormalBounds = false; }
        }

        protected override void OnMove(EventArgs e)
        {
            base.OnMove(e);
            if (WindowState == FormWindowState.Normal && _lastWindowState == FormWindowState.Normal &&
                !_suppressNormalBounds && !_windowAnimationOpening && !_windowAnimationClosing &&
                Width > 0 && Height > 0)
                _normalBounds = Bounds;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { _themePicker.Focus(); } catch { }
            BeginOpenAnimation();
        }

        protected override void OnResize(EventArgs e)
        {
            if (_themePicker != null) _themePicker.CloseDropDown();
            FinishPageTransition();
            FormWindowState previousState = _lastWindowState;
            bool restoredByShell = (previousState == FormWindowState.Maximized ||
                previousState == FormWindowState.Minimized) &&
                WindowState == FormWindowState.Normal && !_suppressNormalBounds &&
                _normalBounds.Width > 0 && _normalBounds.Height > 0;
            Rectangle savedNormal = _normalBounds;
            base.OnResize(e);
            if ((_windowAnimationOpening || _windowAnimationClosing) &&
                WindowState == FormWindowState.Normal)
            {
                // The form keeps its target layout underneath the topmost
                // snapshot layer. Only that layer is stretched to the animated
                // window bounds, so no child layout or recolouring is shown
                // between frames.
                if (_windowMotionLayer != null && _windowAnimationZoom)
                {
                    _windowMotionLayer.Bounds = new Rectangle(0, 0,
                        Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
                    _windowMotionLayer.Visible = true;
                    _windowMotionLayer.Invalidate();
                }
                return;
            }
            if (_windowAnimationOpening || _windowAnimationClosing)
            {
                bool wasClosing = _windowAnimationClosing;
                if (_windowAnimationTimer != null) _windowAnimationTimer.Stop();
                _windowAnimationOpening = false;
                _windowAnimationClosing = false;
                _windowAnimationZoom = false;
                HideWindowMotionLayer();
                Opacity = wasClosing ? 0f : 1f;
                if (wasClosing)
                {
                    CompleteClose();
                    return;
                }
            }
            if (restoredByShell)
            {
                // Taskbar clicks, Win+Down and other shell restores bypass our
                // own restore path. WinForms may first restore the right
                // rectangle and then inflate it by its assumed frame in a
                // second WM_SIZE. Fix now and recheck once the message settles.
                if (Bounds != savedNormal) SetNormalBounds(savedNormal);
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        try
                        {
                            if (IsDisposed || Disposing || !IsHandleCreated) return;
                            if (WindowState == FormWindowState.Normal && !_suppressNormalBounds &&
                                Bounds != savedNormal)
                                SetNormalBounds(savedNormal);
                        }
                        catch { }
                    }));
                }
                catch { }
            }
            if (WindowState == FormWindowState.Normal && !_suppressNormalBounds &&
                Width > 0 && Height > 0)
                _normalBounds = Bounds;
            _lastWindowState = WindowState;
            bool maximized = WindowState == FormWindowState.Maximized;
            if (_maximizeButton != null)
            {
                CaptionGlyph wanted = maximized ? CaptionGlyph.Restore : CaptionGlyph.Maximize;
                if (_maximizeButton.Glyph != wanted)
                {
                    _maximizeButton.Glyph = wanted;
                    _maximizeButton.AccessibleName = maximized ? "还原" : "最大化";
                    _maximizeButton.Invalidate();
                    if (_toolTips != null) _toolTips.SetToolTip(_maximizeButton, maximized ? "还原" : "最大化");
                }
            }
            if (_pageHost != null && ClientSize.Width >= Px(240) && ClientSize.Height >= Px(240))
                LayoutChrome();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.Tab)
            {
                int direction = e.Shift ? PageCount - 1 : 1;
                int next = (_activePageIndex + PageCount + direction) % PageCount;
                FocusNavigation(next);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            // Do not assign the cancel button to Form.CancelButton: WinForms
            // writes DialogResult.Cancel onto that button and immediately ends
            // ShowDialog on click, bypassing the closing animation. Handle Esc
            // here and let the button's own Click handler animate first.
            if (keyData == Keys.Escape)
            {
                if (_themePicker != null && _themePicker.IsDropDownOpen)
                {
                    _themePicker.CloseDropDown();
                    return true;
                }
                BeginClose(DialogResult.Cancel);
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            if (_themePicker != null) _themePicker.CloseDropDown();
            base.OnDeactivate(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || e.Y >= _titleHeight) return;
            if (e.Clicks >= 2)
            {
                ToggleMaximize();
                return;
            }
            // Restore before starting the native move loop when the window is
            // maximized, matching the usual "drag a maximized caption" gesture
            // without letting WinForms' framed restore fight the drag.
            if (WindowState == FormWindowState.Maximized) RestoreFromMaximizedForDrag(e.Location);
            try
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
            catch { }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // Keep the resizable/snap/system-menu capabilities of a normal
                // window while removing its non-client chrome in WM_NCCALCSIZE.
                // WS_CAPTION also matters after the chrome is gone: Windows
                // uses it to treat the window as a normal framed app when
                // animating minimize/restore to the taskbar.
                cp.Style |= 0x00C00000 | 0x00020000 | 0x00010000 | 0x00040000 | 0x00080000;
                cp.ClassStyle |= 0x00020000;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                // Windows 11 rounds the window at the compositor level; older
                // systems simply keep the square edge.
                int preferRound = 2;
                Native.DwmSetWindowAttribute(Handle, 33, ref preferRound, 4);
            }
            catch { }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCACTIVATE)
            {
                // There is no non-client caption to repaint. Letting the
                // default window procedure handle deactivation redraws the
                // native title bar on top of the custom chrome when focus
                // moves to another application.
                m.Result = new IntPtr(1);
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST && WindowState == FormWindowState.Normal)
            {
                long lp = m.LParam.ToInt64();
                int screenX = unchecked((short)(lp & 0xFFFF));
                int screenY = unchecked((short)((lp >> 16) & 0xFFFF));
                Point p = PointToClient(new Point(screenX, screenY));
                int w = ClientSize.Width;
                int h = ClientSize.Height;
                bool left = p.X >= 0 && p.X < _grip;
                bool right = p.X < w && p.X >= w - _grip;
                bool top = p.Y >= 0 && p.Y < _grip;
                bool bottom = p.Y < h && p.Y >= h - _grip;
                if ((left || right) && (top || bottom))
                {
                    m.Result = (IntPtr)(top ? (left ? HTTOPLEFT : HTTOPRIGHT) : (left ? HTBOTTOMLEFT : HTBOTTOMRIGHT));
                    return;
                }
                if (left) { m.Result = (IntPtr)HTLEFT; return; }
                if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                if (top) { m.Result = (IntPtr)HTTOP; return; }
                if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
            }
        }

        // ------------------------------------------------------------------
        // Painting
        // ------------------------------------------------------------------

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int w = ClientSize.Width;
            int h = ClientSize.Height;

            using (var rail = new SolidBrush(SidebarInk))
                g.FillRectangle(rail, 0, 0, _sidebarWidth, h);

            PaintBrand(g);
            PaintRailMeta(g, h);
            PaintTitleBar(g, w);
            PaintFooter(g, w, h);

            if (WindowState != FormWindowState.Maximized)
            {
                using (var border = new Pen(Color.FromArgb(176, 171, 159), 1f))
                    g.DrawRectangle(border, 0, 0, w - 1, h - 1);
            }
        }

        private void PaintBrand(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float left = Px(24);
            float markW = Px(22);
            float barH = Math.Max(2f, Px(3));
            float gap = Math.Max(2f, Px(4));
            float totalH = barH * 3f + gap * 2f;
            float top = (_titleHeight - totalH) / 2f;
            float[] widths = { markW, Px(16), Px(10) };
            using (var accent = new SolidBrush(SidebarNumber))
            {
                for (int i = 0; i < 3; i++)
                {
                    using (GraphicsPath path = RoundedRect(new RectangleF(left, top + i * (barH + gap),
                        widths[i], barH), barH / 2f))
                        g.FillPath(accent, path);
                }
            }
            TextRenderer.DrawText(g, "FrameBar", _wordmarkFont,
                new Rectangle(Px(58), 0, _sidebarWidth - Px(64), _titleHeight), SidebarText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);
        }

        private void PaintRailMeta(Graphics g, int h)
        {
            int left = Px(26);
            TextRenderer.DrawText(g, "偏好设置", _captionFont,
                new Rectangle(left, _titleHeight + Px(23), Px(100), Px(22)), SidebarMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);
            TextRenderer.DrawText(g, VersionLabel, _numberFont,
                new Rectangle(_sidebarWidth - Px(70), _titleHeight + Px(22), Px(44), Px(22)), SidebarMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);

            using (var rule = new Pen(SidebarRule, 1f))
                g.DrawLine(rule, left, _titleHeight + Px(50), _sidebarWidth - left, _titleHeight + Px(50));

            int bottomRule = h - Px(112);
            using (var rule = new Pen(SidebarRule, 1f))
                g.DrawLine(rule, left, bottomRule, _sidebarWidth - left, bottomRule);

            TextRenderer.DrawText(g, "当前主题", _captionFont,
                new Rectangle(left, bottomRule + Px(17), Px(120), Px(22)), SidebarMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);

            int nameY = bottomRule + Px(41);
            using (var accent = new SolidBrush(_sidebarAccent))
                g.FillEllipse(accent, left + Px(1), nameY + Px(9), Px(7), Px(7));
            TextRenderer.DrawText(g, string.IsNullOrEmpty(_sidebarThemeName) ? "—" : _sidebarThemeName,
                _sectionFont, new Rectangle(left + Px(16), nameY, _sidebarWidth - left - Px(24), Px(30)),
                SidebarText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(g, "更改在应用后生效", _captionFont,
                new Rectangle(left, h - Px(37), Px(160), Px(22)), SidebarMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine);
        }

        private void PaintTitleBar(Graphics g, int w)
        {
            int left = _sidebarWidth + Px(36);
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, "设置", _font,
                new Rectangle(left, 0, Px(60), _titleHeight), Ink, flags);
            int titleW = TextRenderer.MeasureText(g, "设置", _font, new Size(1000, 100), flags).Width;
            string page = _activePageIndex >= 0 && _activePageIndex < PageTitles.Length
                ? PageTitles[_activePageIndex] : "";
            TextRenderer.DrawText(g, "  /  " + page, _smallFont,
                new Rectangle(left + titleW, 0, Math.Max(1, w - left - titleW), _titleHeight),
                Faint, flags | TextFormatFlags.EndEllipsis);
        }

        private void PaintFooter(Graphics g, int w, int h)
        {
            int footerTop = h - _footerHeight;
            using (var rule = new Pen(Hairline, 1f))
                g.DrawLine(rule, _sidebarWidth, footerTop, w - 1, footerTop);
        }

        private void PaintPageHeader(PagePanel page, PaintEventArgs e)
        {
            if (page == null || page.Width <= 4) return;
            Graphics g = e.Graphics;
            int offsetY = page.AutoScrollPosition.Y;
            int availableW = Math.Max(Px(100), page.ClientSize.Width - _pad * 2);
            TextRenderer.DrawText(g, page.Heading, _titleFont,
                new Rectangle(_pad, offsetY + Px(24), availableW, Px(44)), Ink,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, page.Description, _subtitleFont,
                new Rectangle(_pad, offsetY + Px(70), availableW, Px(24)), Muted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            using (var rule = new SolidBrush(Hairline))
                g.FillRectangle(rule, _pad, offsetY + Px(110), availableW, Math.Max(1, Px(1)));
        }

        private static GraphicsPath RoundedRect(RectangleF r, float radius)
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

        // ------------------------------------------------------------------
        // Saving
        // ------------------------------------------------------------------

        private void SaveAndClose()
        {
            AppSettings next = _working.Clone();
            next.Opacity = _opacity.Value;
            next.CompactHeight = (int)_height.Value;
            next.AutoMini = _autoMini.Checked;
            next.GameOnly = _gameOnly.Checked;
            next.ShowFps = _showFps.Checked;
            next.ShowFpsSparkline = _showFpsSparkline.Checked;
            next.ShowFrameTime = _showFrameTime.Checked;
            next.ShowLow = _showLow.Checked;
            next.ShowCpu = _showCpu.Checked;
            next.ShowGpu = _showGpu.Checked;
            next.ShowRam = _showRam.Checked;
            next.ShowTime = _showTime.Checked;
            next.ShowNetwork = _showNetwork.Checked;
            next.Use24Hour = _use24Hour.Checked;
            next.ShowSeconds = _showSeconds.Checked;
            // The control shows whole seconds, while stored values may be any
            // multiple of 500 ms. Do not round an untouched value up/down just
            // because the user pressed OK.
            if ((int)_intervalSeconds.Value != _initialIntervalSeconds)
                next.NetIntervalMs = (int)_intervalSeconds.Value * 1000;
            ThemeDefinition selectedTheme = _themePicker.SelectedItem;
            if (selectedTheme != null) next.Theme = selectedTheme.Id;

            if (!next.HasCompactField)
            {
                ShowPage(2, false);
                ShowInputProblem("请至少保留一个折叠态显示项（FPS、帧耗时、1% Low、CPU、内存、GPU、时间或上传/下载速度）。", _showFps);
                return;
            }

            _result = next;
            BeginClose(DialogResult.OK);
        }

        private void ShowInputProblem(string message, Control focus)
        {
            MessageBox.Show(this, message, "FrameBar 设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { focus.Focus(); } catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_themePicker != null) _themePicker.CloseDropDown();
            if (!_allowClose && Visible && IsHandleCreated &&
                e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                BeginClose(null);
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            FinishPageTransition();
            EndWindowAnimation();
            if (_themePicker != null) _themePicker.CloseDropDown();
            if (_windowMotionLayer != null)
            {
                try { _windowMotionLayer.Dispose(); } catch { }
                _windowMotionLayer = null;
            }
            try { if (_windowAnimationTimer != null) { _windowAnimationTimer.Stop(); _windowAnimationTimer.Dispose(); } } catch { }
            try { if (_pageAnimationTimer != null) { _pageAnimationTimer.Stop(); _pageAnimationTimer.Dispose(); } } catch { }
            Font[] fonts = { _font, _smallFont, _captionFont, _titleFont, _subtitleFont,
                _sectionFont, _numberFont, _valueFont, _wordmarkFont, _buttonFont };
            foreach (Font font in fonts)
            {
                try { if (font != null) font.Dispose(); } catch { }
            }
            try { if (_toolTips != null) _toolTips.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        /// <summary>
        /// Opaque page-push layer. The outgoing snapshot covers the host from
        /// the first frame; the incoming snapshot slides in over it edge to
        /// edge, never fading through the paper colour. There is therefore no
        /// blank flash and no double exposure while the real pages swap
        /// underneath.
        /// </summary>
        private sealed class PageTransitionLayer : Control
        {
            private readonly Color _paper;
            private Bitmap _outgoing;
            private Bitmap _incoming;
            private float _progress;
            private int _direction = 1;

            public PageTransitionLayer(Color paper)
            {
                _paper = paper;
                TabStop = false;
                Enabled = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public void BeginOutgoing(Bitmap outgoing, int direction)
            {
                ClearFrames();
                _outgoing = outgoing;
                _direction = direction >= 0 ? 1 : -1;
                _progress = 0f;
                Invalidate();
            }

            public void SetIncoming(Bitmap incoming)
            {
                if (_incoming != null)
                {
                    try { _incoming.Dispose(); } catch { }
                }
                _incoming = incoming;
                _progress = 0f;
                Invalidate();
            }

            public void SetProgress(float progress)
            {
                _progress = Math.Max(0f, Math.Min(1f, progress));
                Invalidate();
            }

            public void ClearFrames()
            {
                if (_outgoing != null)
                {
                    try { _outgoing.Dispose(); } catch { }
                    _outgoing = null;
                }
                if (_incoming != null)
                {
                    try { _incoming.Dispose(); } catch { }
                    _incoming = null;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(_paper);
                if (_outgoing == null && _incoming == null) return;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                if (_outgoing != null)
                {
                    g.DrawImage(_outgoing, new Rectangle(0, 0, _outgoing.Width, _outgoing.Height),
                        0, 0, _outgoing.Width, _outgoing.Height, GraphicsUnit.Pixel);
                }
                if (_incoming != null && _progress > 0.0001f)
                {
                    int offset = (int)Math.Round(_direction * Width * (1f - _progress));
                    g.DrawImage(_incoming, new Rectangle(offset, 0, _incoming.Width, _incoming.Height),
                        0, 0, _incoming.Width, _incoming.Height, GraphicsUnit.Pixel);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) ClearFrames();
                base.Dispose(disposing);
            }
        }

        /// <summary>
        /// Full-client snapshot shown only while the real window changes bounds.
        /// Stretching one cached frame keeps fonts, controls and borders in
        /// proportion during the settle, without exposing child relayout.
        /// </summary>
        private sealed class WindowMotionLayer : Control
        {
            private readonly Color _paper;
            private Bitmap _frame;

            public WindowMotionLayer(Color paper)
            {
                _paper = paper;
                TabStop = false;
                Enabled = false;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            public void SetFrame(Bitmap frame)
            {
                ClearFrame();
                _frame = frame;
                Invalidate();
            }

            public void ClearFrame()
            {
                if (_frame == null) return;
                try { _frame.Dispose(); } catch { }
                _frame = null;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(_paper);
                if (_frame == null || Width <= 1 || Height <= 1) return;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                using (var attributes = new ImageAttributes())
                {
                    attributes.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(_frame, new Rectangle(0, 0, Width, Height),
                        0, 0, _frame.Width, _frame.Height, GraphicsUnit.Pixel, attributes);
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) ClearFrame();
                base.Dispose(disposing);
            }
        }

        private sealed class PagePanel : Panel
        {
            public string Heading = "";
            public string Description = "";

            public PagePanel()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.ResizeRedraw, true);
            }
        }
    }
}
