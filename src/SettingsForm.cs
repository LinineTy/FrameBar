using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// A quiet, paper-and-graphite settings sheet. It deliberately avoids a
    /// generic card dashboard: one warm writing surface, a narrow ink-coloured
    /// index rail, numbered sections and a single copper accent. Native edit
    /// behaviour is kept for every control; the form only edits a copy and
    /// applies it after confirmation.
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

        private readonly AppSettings _working;
        private readonly float _scale;
        private readonly bool _allowStartup;
        private readonly bool _startupInitiallyEnabled;
        private AppSettings _result;
        private Panel _content;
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

        private ComboBox _theme;
        private Label _themeDescription;
        private ThemePreviewControl _themePreview;
        private TrackBar _opacity;
        private Label _opacityValue;
        private NumericUpDown _height;
        private CheckBox _autoMini;
        private CheckBox _gameOnly;
        private CheckBox _showFps;
        private CheckBox _showFrameTime;
        private CheckBox _showLow;
        private CheckBox _showCpu;
        private CheckBox _showGpu;
        private CheckBox _showRam;
        private CheckBox _showTime;
        private CheckBox _showNetwork;
        private CheckBox _use24Hour;
        private CheckBox _showSeconds;
        private NumericUpDown _intervalSeconds;
        private CheckBox _startup;

        public SettingsForm(AppSettings current, float scale, bool startupEnabled, bool allowStartup)
        {
            if (current == null) throw new ArgumentNullException("current");
            _working = current.Clone();
            _scale = scale > 0.1f ? scale : 1f;
            _allowStartup = allowStartup;
            _startupInitiallyEnabled = startupEnabled;

            _font = MakeFont("Microsoft YaHei UI", 13.5f, FontStyle.Regular);
            _smallFont = MakeFont("Microsoft YaHei UI", 12f, FontStyle.Regular);
            _captionFont = MakeFont("Microsoft YaHei UI", 11.5f, FontStyle.Regular);
            _titleFont = MakeFont("Microsoft YaHei UI", 30f, FontStyle.Bold);
            _subtitleFont = MakeFont("Microsoft YaHei UI", 13f, FontStyle.Regular);
            _sectionFont = MakeFont("Microsoft YaHei UI", 17f, FontStyle.Bold);
            _numberFont = MakeFont("Bahnschrift SemiBold", 11.5f, FontStyle.Regular);
            _valueFont = MakeFont("Bahnschrift SemiBold", 16f, FontStyle.Regular);
            _wordmarkFont = MakeFont("Bahnschrift SemiBold", 26f, FontStyle.Regular);
            _buttonFont = MakeFont("Microsoft YaHei UI", 13.5f, FontStyle.Regular);

            AutoScaleMode = AutoScaleMode.None;
            Text = "FrameBar 设置";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            AutoScroll = false;
            DoubleBuffered = true;
            BackColor = Paper;
            ForeColor = Ink;
            Font = _font;

            const int formW = 830;
            const int contentH = 872;
            int clientH = Math.Min(Px(contentH), Screen.PrimaryScreen.WorkingArea.Height - Px(24));
            ClientSize = new Size(Px(formW), Math.Max(Px(520), clientH));

            _content = new Panel();
            _content.Location = new Point(Px(242), 0);
            _content.Size = new Size(Px(560), ClientSize.Height);
            _content.BackColor = Paper;
            _content.AutoScroll = true;
            _content.AutoScrollMinSize = new Size(Px(538), Px(contentH));
            Controls.Add(_content);

            ThemeDefinition selected = ThemeCatalog.Get(_working.Theme);
            _sidebarThemeName = selected.Name;
            _sidebarAccent = selected.Accent;

            SuspendLayout();
            BuildHeader();
            BuildThemes();
            BuildAppearance();
            BuildContents();
            BuildNetworkAndStartup();
            BuildButtons();
            ResumeLayout();
        }

        public AppSettings Result
        {
            get { return _result != null ? _result.Clone() : _working.Clone(); }
        }

        public bool StartupAtLogon
        {
            get { return _allowStartup && _startup != null && _startup.Checked; }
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
            label.Location = new Point(Px(x), Px(y));
            label.Size = new Size(Px(w), Px(h));
            parent.Controls.Add(label);
            return label;
        }

        private void MakeRule(int x, int y, int w, Color color)
        {
            var line = new Panel();
            line.BackColor = color;
            line.Location = new Point(Px(x), Px(y));
            line.Size = new Size(Px(w), Math.Max(1, Px(1)));
            line.TabStop = false;
            _content.Controls.Add(line);
        }

        private void MakeSectionHeader(int x, int y, int width, string number, string title)
        {
            MakeLabel(_content, number, x, y + 5, 30, 20, _numberFont, Copper);
            MakeLabel(_content, title, x + 34, y, width - 34, 28, _sectionFont, Ink);
            MakeRule(x, y + 36, width, Hairline);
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
            parent.Controls.Add(check);
            return check;
        }

        private NumericUpDown MakeNumber(Control parent, int x, int y, int w, int minimum,
            int maximum, int value)
        {
            var number = new NumericUpDown();
            number.Font = _font;
            number.Minimum = minimum;
            number.Maximum = maximum;
            number.DecimalPlaces = 0;
            number.ThousandsSeparator = false;
            number.Value = Math.Max(minimum, Math.Min(maximum, value));
            number.Location = new Point(Px(x), Px(y));
            number.Size = new Size(Px(w), Px(29));
            number.BackColor = PaperLight;
            number.ForeColor = Ink;
            number.BorderStyle = BorderStyle.FixedSingle;
            parent.Controls.Add(number);
            return number;
        }

        private void BuildHeader()
        {
            MakeLabel(_content, "设置", 2, 28, 300, 44, _titleFont, Ink);
            MakeLabel(_content, "调整外观、读数与启动方式。", 4, 80, 420, 24, _subtitleFont, Muted);
            Label version = MakeLabel(_content, "v1.6", 454, 42, 82, 24, _numberFont, Copper);
            version.TextAlign = ContentAlignment.MiddleRight;
            MakeRule(2, 118, 536, Hairline);
        }

        private void BuildThemes()
        {
            ThemeDefinition initial = ThemeCatalog.Get(_working.Theme);
            MakeSectionHeader(2, 134, 536, "01", "主题");
            MakeLabel(_content, "风格", 2, 181, 52, 24, _font, Muted);

            _theme = new ComboBox();
            _theme.Font = _font;
            _theme.DropDownStyle = ComboBoxStyle.DropDownList;
            _theme.DrawMode = DrawMode.OwnerDrawFixed;
            _theme.IntegralHeight = false;
            _theme.ItemHeight = Px(29);
            _theme.DropDownWidth = Px(252);
            _theme.FlatStyle = FlatStyle.Flat;
            _theme.BackColor = PaperLight;
            _theme.ForeColor = Ink;
            _theme.Location = new Point(Px(58), Px(176));
            _theme.Size = new Size(Px(234), Px(32));
            _theme.AccessibleName = "界面主题";
            ThemeDefinition[] themes = ThemeCatalog.All;
            for (int i = 0; i < themes.Length; i++) _theme.Items.Add(themes[i]);
            int initialIndex = ThemeCatalog.IndexOf(initial.Id);
            _theme.SelectedIndex = initialIndex >= 0 ? initialIndex : 0;
            _theme.DrawItem += DrawThemeChoice;
            _content.Controls.Add(_theme);

            _themeDescription = MakeLabel(_content, initial.Blurb, 310, 179, 228, 42,
                _smallFont, Muted);
            _themePreview = new ThemePreviewControl(initial, _scale, _font, _smallFont);
            _themePreview.Location = new Point(Px(2), Px(218));
            _themePreview.Size = new Size(Px(536), Px(58));
            _content.Controls.Add(_themePreview);

            _theme.SelectedIndexChanged += delegate
            {
                ThemeDefinition selected = _theme.SelectedItem as ThemeDefinition;
                if (selected == null) return;
                _themeDescription.Text = selected.Blurb;
                _themePreview.SetTheme(selected);
                _sidebarThemeName = selected.Name;
                _sidebarAccent = selected.Accent;
                Invalidate(new Rectangle(0, 0, Px(218), ClientSize.Height));
            };
        }

        private void DrawThemeChoice(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _theme.Items.Count) return;
            ThemeDefinition theme = (ThemeDefinition)_theme.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color background = selected ? Color.FromArgb(238, 227, 211) : PaperLight;
            using (var fill = new SolidBrush(background))
                e.Graphics.FillRectangle(fill, e.Bounds);

            float swatchX = e.Bounds.X + Px(7);
            float swatchY = e.Bounds.Y + (e.Bounds.Height - Px(18)) / 2f;
            RectangleF swatch = new RectangleF(swatchX, swatchY, Px(32), Px(18));
            using (GraphicsPath path = RoundedRect(swatch, Px(4)))
            {
                using (var gradient = new LinearGradientBrush(
                    new PointF(swatch.X, swatch.Y), new PointF(swatch.X, swatch.Bottom),
                    theme.BackgroundTop, theme.BackgroundBottom))
                    e.Graphics.FillPath(gradient, path);
                if (theme.RequiresBackdrop)
                {
                    using (var shine = new LinearGradientBrush(
                        new PointF(swatch.X, swatch.Y), new PointF(swatch.Right, swatch.Bottom),
                        Color.FromArgb(88, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                        e.Graphics.FillPath(shine, path);
                }
                using (var border = new Pen(Color.FromArgb(130, theme.IsLight ? theme.Ink : theme.Accent), 1f))
                    e.Graphics.DrawPath(border, path);
                using (var dot = new SolidBrush(theme.Accent))
                    e.Graphics.FillEllipse(dot, swatch.X + Px(12), swatch.Y + Px(6), Px(5), Px(5));
            }

            Rectangle textBounds = new Rectangle(e.Bounds.X + Px(49), e.Bounds.Y,
                e.Bounds.Width - Px(54), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, theme.Name, _font, textBounds, Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis);
            if ((e.State & DrawItemState.Focus) == DrawItemState.Focus)
                e.DrawFocusRectangle();
        }

        private void BuildAppearance()
        {
            MakeSectionHeader(2, 298, 536, "02", "外观与交互");
            MakeLabel(_content, "整体不透明度", 2, 351, 126, 24, _font, Ink);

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
            _opacity.TickFrequency = 10;
            _opacity.TickStyle = TickStyle.None;
            _opacity.SmallChange = 1;
            _opacity.LargeChange = 5;
            _opacity.AutoSize = false;
            _opacity.BackColor = Paper;
            _opacity.Location = new Point(Px(132), Px(340));
            _opacity.Size = new Size(Px(268), Px(32));
            _opacity.AccessibleName = "整体不透明度";
            _opacity.ValueChanged += delegate
            {
                _opacityValue.Text = _opacity.Value.ToString() + "%";
            };
            _content.Controls.Add(_opacity);
            _opacityValue = MakeLabel(_content, _opacity.Value.ToString() + "%", 410, 350, 76, 26,
                _valueFont, Copper);

            MakeLabel(_content, "单行高度", 2, 389, 126, 24, _font, Ink);
            _height = MakeNumber(_content, 132, 382, 76, AppSettings.MinCompactHeight,
                AppSettings.MaxCompactHeight, _working.CompactHeight);
            MakeLabel(_content, "像素 · 24–44", 220, 389, 180, 22, _captionFont, Muted);

            _autoMini = MakeCheck(_content, "吸顶自动折叠成单行", 2, 416, _working.AutoMini);
            _gameOnly = MakeCheck(_content, "只跟随前台游戏", 276, 416, _working.GameOnly);
            MakeLabel(_content, "托盘双击、右键菜单或热键可显隐；悬浮条上不放按钮。", 2, 445, 534, 20,
                _captionFont, Muted);
        }

        private void BuildContents()
        {
            MakeSectionHeader(2, 486, 536, "03", "显示项与时间");
            // Reading order follows the strip: CPU -> RAM -> GPU.
            _showFps = MakeCheck(_content, "FPS", 2, 526, _working.ShowFps);
            _showFrameTime = MakeCheck(_content, "帧耗时", 140, 526, _working.ShowFrameTime);
            _showLow = MakeCheck(_content, "1% Low", 278, 526, _working.ShowLow);
            _showCpu = MakeCheck(_content, "CPU", 416, 526, _working.ShowCpu);
            _showRam = MakeCheck(_content, "内存", 2, 558, _working.ShowRam);
            _showGpu = MakeCheck(_content, "GPU", 140, 558, _working.ShowGpu);
            _showTime = MakeCheck(_content, "时间", 278, 558, _working.ShowTime);
            _showNetwork = MakeCheck(_content, "上传/下载速度", 416, 558, _working.ShowNetwork);
            _use24Hour = MakeCheck(_content, "24 小时制", 2, 592, _working.Use24Hour);
            _showSeconds = MakeCheck(_content, "时间显示秒", 140, 592, _working.ShowSeconds);
            MakeLabel(_content, "时间格式仅在显示「时间」时生效。", 278, 594, 258, 20,
                _captionFont, Muted);
        }

        private void BuildNetworkAndStartup()
        {
            MakeSectionHeader(2, 636, 250, "04", "网络速度");
            MakeSectionHeader(276, 636, 260, "05", "开机自启动");
            var divider = new Panel();
            divider.BackColor = Hairline;
            divider.Location = new Point(Px(265), Px(642));
            divider.Size = new Size(Math.Max(1, Px(1)), Px(134));
            divider.TabStop = false;
            _content.Controls.Add(divider);

            MakeLabel(_content, "刷新间隔", 2, 694, 98, 24, _font, Ink);
            _intervalSeconds = MakeNumber(_content, 102, 688, 70, 1,
                AppSettings.MaxNetIntervalMs / 1000,
                Math.Max(1, Math.Min(AppSettings.MaxNetIntervalMs / 1000,
                    (_working.NetIntervalMs + 500) / 1000)));
            MakeLabel(_content, "秒 · 1–10", 184, 694, 100, 22, _captionFont, Muted);
            MakeLabel(_content, "汇总活动网卡的收发字节，换算上传/下载速度；只读系统计数，不产生测试流量。",
                2, 730, 248, 48, _captionFont, Muted);

            _startup = MakeCheck(_content, "登录 Windows 后自动启动 FrameBar", 276, 686,
                _allowStartup && _startupInitiallyEnabled);
            _startup.Enabled = _allowStartup;
            string note = _allowStartup
                ? "使用当前用户的登录启动项，不需要安装服务。自启动会静默运行；FPS 仍需从托盘菜单选择「以管理员身份重启（启用 FPS）」。移动 exe 后请重新勾选此项。"
                : "演示模式不会修改系统启动项。";
            MakeLabel(_content, note, 276, 718, 258, 92, _captionFont, Muted);
        }

        private void BuildButtons()
        {
            MakeRule(2, 820, 536, Hairline);

            var ok = new QuietButton();
            ok.Text = "确定";
            ok.Font = _buttonFont;
            ok.FillColor = Copper;
            ok.HoverColor = CopperDark;
            ok.BorderColor = Copper;
            ok.TextColor = Color.FromArgb(255, 249, 240);
            ok.Radius = Px(6);
            ok.Location = new Point(Px(358), Px(832));
            ok.Size = new Size(Px(86), Px(32));
            ok.Click += delegate { SaveAndClose(); };
            _content.Controls.Add(ok);

            var cancel = new QuietButton();
            cancel.Text = "取消";
            cancel.Font = _buttonFont;
            cancel.FillColor = PaperLight;
            cancel.HoverColor = Color.FromArgb(234, 227, 215);
            cancel.BorderColor = Color.FromArgb(191, 183, 169);
            cancel.TextColor = Ink;
            cancel.Radius = Px(6);
            cancel.Location = new Point(Px(454), Px(832));
            cancel.Size = new Size(Px(82), Px(32));
            cancel.DialogResult = DialogResult.Cancel;
            _content.Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            PaintSidebar(e.Graphics);
        }

        private void PaintSidebar(Graphics g)
        {
            int sideW = Px(216);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var fill = new SolidBrush(SidebarInk)) g.FillRectangle(fill, 0, 0, sideW, ClientSize.Height);

            float left = Px(30);
            float markTop = Px(35);
            float[] widths = { Px(35), Px(25), Px(15) };
            float barH = Math.Max(2f, Px(4));
            float gap = Math.Max(3f, Px(7));
            for (int i = 0; i < widths.Length; i++)
            {
                using (var accent = new SolidBrush(SidebarNumber))
                using (GraphicsPath bar = RoundedRect(new RectangleF(left + Px(1), markTop + i * (barH + gap),
                    widths[i], barH), barH / 2f))
                    g.FillPath(accent, bar);
            }
            using (var word = new SolidBrush(SidebarText))
                g.DrawString("FrameBar", _wordmarkFont, word, left - Px(1), Px(61));
            using (var small = new SolidBrush(SidebarMuted))
            {
                g.DrawString("DESKTOP   /   v1.6", _numberFont, small, left + Px(1), Px(103));
                float listY = Px(154);
                string[][] entries =
                {
                    new[] { "01", "主题" }, new[] { "02", "外观与交互" },
                    new[] { "03", "显示项与时间" }, new[] { "04", "网络速度" }, new[] { "05", "开机自启动" }
                };
                for (int i = 0; i < entries.Length; i++)
                {
                    float y = listY + i * Px(42);
                    using (var num = new SolidBrush(SidebarNumber))
                        g.DrawString(entries[i][0], _numberFont, num, left + Px(1), y + Px(2));
                    using (var label = new SolidBrush(Color.FromArgb(211, 211, 199)))
                        g.DrawString(entries[i][1], _font, label, left + Px(35), y - Px(1));
                }
            }

            using (var rule = new Pen(SidebarRule, 1f))
            {
                g.DrawLine(rule, left, Px(132), Px(186), Px(132));
                int bottomRule = ClientSize.Height - Px(108);
                g.DrawLine(rule, left, bottomRule, Px(186), bottomRule);
            }
            using (var muted = new SolidBrush(SidebarMuted))
                g.DrawString("所选主题", _captionFont, muted, left, ClientSize.Height - Px(90));
            int nameY = ClientSize.Height - Px(68);
            using (var accent = new SolidBrush(_sidebarAccent))
                g.FillEllipse(accent, left + Px(1), nameY + Px(10), Px(7), Px(7));
            using (var name = new SolidBrush(SidebarText))
                g.DrawString(string.IsNullOrEmpty(_sidebarThemeName) ? "—" : _sidebarThemeName,
                    _sectionFont, name, left + Px(17), nameY);
            using (var muted = new SolidBrush(SidebarMuted))
                g.DrawString("更改在应用后生效", _captionFont, muted, left, ClientSize.Height - Px(35));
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

        private void SaveAndClose()
        {
            AppSettings next = _working.Clone();
            next.Opacity = _opacity.Value;
            next.CompactHeight = (int)_height.Value;
            next.AutoMini = _autoMini.Checked;
            next.GameOnly = _gameOnly.Checked;
            next.ShowFps = _showFps.Checked;
            next.ShowFrameTime = _showFrameTime.Checked;
            next.ShowLow = _showLow.Checked;
            next.ShowCpu = _showCpu.Checked;
            next.ShowGpu = _showGpu.Checked;
            next.ShowRam = _showRam.Checked;
            next.ShowTime = _showTime.Checked;
            next.ShowNetwork = _showNetwork.Checked;
            next.Use24Hour = _use24Hour.Checked;
            next.ShowSeconds = _showSeconds.Checked;
            next.NetIntervalMs = (int)_intervalSeconds.Value * 1000;
            ThemeDefinition selectedTheme = _theme.SelectedItem as ThemeDefinition;
            if (selectedTheme != null) next.Theme = selectedTheme.Id;

            if (!next.HasCompactField)
            {
                ShowInputProblem("请至少保留一个折叠态显示项（FPS、帧耗时、1% Low、CPU、内存、GPU、时间或上传/下载速度）。", _showFps);
                return;
            }

            _result = next;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ShowInputProblem(string message, Control focus)
        {
            MessageBox.Show(this, message, "FrameBar 设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
            try { focus.Focus(); } catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Font[] fonts = { _font, _smallFont, _captionFont, _titleFont, _subtitleFont,
                _sectionFont, _numberFont, _valueFont, _wordmarkFont, _buttonFont };
            foreach (Font font in fonts)
            {
                try { if (font != null) font.Dispose(); } catch { }
            }
            base.OnFormClosed(e);
        }
    }
}
