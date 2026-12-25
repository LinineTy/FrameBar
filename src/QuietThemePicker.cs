using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// The settings sheet's theme chooser. Both the closed field and the open
    /// list are painted in managed code so no native combo box, system arrow,
    /// drop-down border or stock scrollbar can leak into the warm paper UI.
    /// The open list is a lightweight child overlay: it stays inside the
    /// settings window, keeps focus on this control, and is dismissed through
    /// a message filter when the user clicks elsewhere.
    /// </summary>
    internal sealed class QuietThemePicker : Control, IMessageFilter
    {
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_NCRBUTTONDOWN = 0x00A4;
        private const int WM_NCMBUTTONDOWN = 0x00A7;

        public float UiScale = 1f;
        public Color FillColor = Color.FromArgb(251, 249, 244);
        public Color HoverFillColor = Color.FromArgb(245, 240, 231);
        public Color BorderColor = Color.FromArgb(190, 183, 169);
        public Color FocusBorderColor = Color.FromArgb(162, 84, 42);
        public Color InkColor = Color.FromArgb(32, 35, 31);
        public Color MutedColor = Color.FromArgb(110, 103, 91);
        public Color HighlightColor = Color.FromArgb(238, 227, 211);
        public Color SelectedColor = Color.FromArgb(243, 235, 224);
        public Color CheckColor = Color.FromArgb(139, 67, 31);

        private ThemeDefinition[] _items = new ThemeDefinition[0];
        private int _selectedIndex = -1;
        private int _highlightedIndex = -1;
        private int _scrollOffset;
        private int _visibleRows;
        private bool _open;
        private bool _hover;
        private ThemeDropDown _popup;
        public event EventHandler SelectedIndexChanged;

        public QuietThemePicker()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ComboBox;
            BackColor = Color.Transparent;
        }

        public ThemeDefinition[] Items
        {
            get { return _items; }
            set
            {
                CloseDropDown();
                _items = value == null ? new ThemeDefinition[0] : (ThemeDefinition[])value.Clone();
                if (_selectedIndex >= _items.Length) _selectedIndex = _items.Length - 1;
                if (_selectedIndex < 0 && _items.Length > 0) _selectedIndex = 0;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                int next = _items.Length == 0 ? -1 : Math.Max(0, Math.Min(_items.Length - 1, value));
                if (next == _selectedIndex) return;
                _selectedIndex = next;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public ThemeDefinition SelectedItem
        {
            get
            {
                return _selectedIndex >= 0 && _selectedIndex < _items.Length
                    ? _items[_selectedIndex] : null;
            }
        }

        public bool IsDropDownOpen
        {
            get { return _open; }
        }

        /// <summary>Used by tests and diagnostics; the popup is a child, never a top-level window.</summary>
        public int VisibleItemCount
        {
            get { return _visibleRows; }
        }

        private int Px(float logical)
        {
            float scale = UiScale > 0.1f ? UiScale : 1f;
            return (int)Math.Round(logical * scale);
        }

        private int RowHeight
        {
            get { return Math.Max(20, Px(34)); }
        }

        private int ListPadding
        {
            get { return Math.Max(2, Px(4)); }
        }

        public void OpenDropDown()
        {
            if (_open || !Enabled || _items.Length == 0 || IsDisposed) return;
            Form host = FindForm();
            if (host == null || host.IsDisposed || !host.Visible) return;

            int width = Math.Max(Width, Px(296));
            Point screenAnchor = PointToScreen(new Point(0, Height));
            Point hostAnchor = host.PointToClient(screenAnchor);
            int wantedHeight = _items.Length * RowHeight + ListPadding * 2;
            int gap = Math.Max(2, Px(4));
            int edge = Math.Max(2, Px(6));
            int spaceBelow = host.ClientSize.Height - hostAnchor.Y - gap - edge;
            int spaceAbove = hostAnchor.Y - gap - edge;
            bool above = spaceBelow < wantedHeight && spaceAbove > spaceBelow;
            int available = Math.Max(RowHeight + ListPadding * 2, above ? spaceAbove : spaceBelow);
            int rows = Math.Max(1, Math.Min(_items.Length,
                (available - ListPadding * 2) / Math.Max(1, RowHeight)));
            int popupHeight = rows * RowHeight + ListPadding * 2;

            int left = hostAnchor.X;
            if (left + width > host.ClientSize.Width - edge)
                left = host.ClientSize.Width - edge - width;
            left = Math.Max(edge, left);
            int top = above ? hostAnchor.Y - gap - popupHeight : hostAnchor.Y + gap;
            if (top + popupHeight > host.ClientSize.Height - edge)
                top = host.ClientSize.Height - edge - popupHeight;
            if (top < edge) top = edge;

            _visibleRows = rows;
            _highlightedIndex = _selectedIndex >= 0 ? _selectedIndex : 0;
            _scrollOffset = 0;
            EnsureHighlightVisible();

            _popup = new ThemeDropDown(this, host.BackColor);
            _popup.Bounds = new Rectangle(left, top, width, popupHeight);
            host.Controls.Add(_popup);
            _popup.BringToFront();
            _open = true;
            Application.AddMessageFilter(this);
            _popup.Invalidate();
            Invalidate();
        }

        public void CloseDropDown()
        {
            if (!_open && _popup == null) return;
            _open = false;
            _visibleRows = 0;
            _highlightedIndex = -1;
            _scrollOffset = 0;
            Application.RemoveMessageFilter(this);
            ThemeDropDown popup = _popup;
            _popup = null;
            if (popup != null)
            {
                Control parent = popup.Parent;
                try { popup.Visible = false; } catch { }
                if (parent != null)
                {
                    try { parent.Controls.Remove(popup); } catch { }
                }
                try { popup.Dispose(); } catch { }
            }
            if (!IsDisposed) Invalidate();
        }

        private void MoveHighlight(int delta)
        {
            if (_items.Length == 0) return;
            int start = _highlightedIndex >= 0 ? _highlightedIndex : _selectedIndex;
            int next = Math.Max(0, Math.Min(_items.Length - 1, start + delta));
            if (next == _highlightedIndex) return;
            _highlightedIndex = next;
            EnsureHighlightVisible();
            if (_popup != null) _popup.Invalidate();
        }

        private void EnsureHighlightVisible()
        {
            if (_highlightedIndex < 0 || _visibleRows <= 0) return;
            if (_highlightedIndex < _scrollOffset) _scrollOffset = _highlightedIndex;
            else if (_highlightedIndex >= _scrollOffset + _visibleRows)
                _scrollOffset = _highlightedIndex - _visibleRows + 1;
            _scrollOffset = Math.Max(0, Math.Min(Math.Max(0, _items.Length - _visibleRows), _scrollOffset));
        }

        private void ScrollBy(int delta)
        {
            if (!_open) return;
            int max = Math.Max(0, _items.Length - _visibleRows);
            int next = Math.Max(0, Math.Min(max, _scrollOffset + delta));
            if (next == _scrollOffset) return;
            _scrollOffset = next;
            if (_popup != null) _popup.Invalidate();
        }

        private void SetMouseHighlight(int index)
        {
            if (!_open || index == _highlightedIndex) return;
            _highlightedIndex = index;
            if (_popup != null) _popup.Invalidate();
        }

        private void CommitHighlight()
        {
            if (_highlightedIndex >= 0 && _highlightedIndex < _items.Length)
                SelectedIndex = _highlightedIndex;
            CloseDropDown();
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (!_open || _popup == null) return false;
            if (m.Msg != WM_LBUTTONDOWN && m.Msg != WM_RBUTTONDOWN && m.Msg != WM_MBUTTONDOWN &&
                m.Msg != WM_NCLBUTTONDOWN && m.Msg != WM_NCRBUTTONDOWN && m.Msg != WM_NCMBUTTONDOWN)
                return false;
            Control target = Control.FromHandle(m.HWnd);
            if (target == _popup || target == this) return false;
            CloseDropDown();
            return false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(244, 241, 234));
            if (Width < 8 || Height < 8) return;

            Color fill = !Enabled ? Color.FromArgb(238, 234, 226) :
                _open || _hover ? HoverFillColor : FillColor;
            Color border = !Enabled ? Color.FromArgb(210, 204, 192) :
                _open || Focused ? FocusBorderColor : BorderColor;
            RectangleF body = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Rounded(body, Px(6)))
            {
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                using (var pen = new Pen(border, Math.Max(1f, UiScale > 0.1f ? 1.05f * UiScale : 1.05f)))
                    g.DrawPath(pen, path);
            }

            ThemeDefinition theme = SelectedItem;
            if (theme != null)
            {
                int swatchW = Px(32);
                int swatchH = Px(18);
                RectangleF swatch = new RectangleF(Px(10), (Height - swatchH) / 2f, swatchW, swatchH);
                ThemeSwatchRenderer.Draw(g, swatch, theme, UiScale);
            }

            int textLeft = Px(10 + 32 + 9);
            int glyphSpace = Px(30);
            Rectangle textRect = new Rectangle(textLeft, 0, Math.Max(1, Width - textLeft - glyphSpace), Height);
            TextRenderer.DrawText(g, theme != null ? theme.Name : "", Font, textRect,
                Enabled ? InkColor : Color.FromArgb(145, 140, 130),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            float s = UiScale > 0.1f ? UiScale : 1f;
            float cx = Width - Px(18);
            float cy = Height / 2f;
            float half = Math.Max(2.5f, 3.5f * s);
            float rise = Math.Max(1.6f, 2.0f * s);
            Color glyph = !Enabled ? Color.FromArgb(181, 176, 165) :
                _open || Focused ? FocusBorderColor : MutedColor;
            using (var pen = new Pen(glyph, Math.Max(1f, 1.35f * s)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                if (_open)
                {
                    g.DrawLines(pen, new[]
                    {
                        new PointF(cx - half, cy + rise * 0.55f),
                        new PointF(cx, cy - rise * 0.75f),
                        new PointF(cx + half, cy + rise * 0.55f)
                    });
                }
                else
                {
                    g.DrawLines(pen, new[]
                    {
                        new PointF(cx - half, cy - rise * 0.55f),
                        new PointF(cx, cy + rise * 0.75f),
                        new PointF(cx + half, cy - rise * 0.55f)
                    });
                }
            }

            if (Focused && ShowFocusCues && !_open)
            {
                using (var pen = new Pen(Color.FromArgb(95, FocusBorderColor), 1f))
                    g.DrawRectangle(pen, 2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5));
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                try { Focus(); } catch { }
                if (_open) CloseDropDown();
                else OpenDropDown();
            }
            base.OnMouseDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (key == Keys.Enter || key == Keys.Space || key == Keys.F4) return true;
            if (key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End ||
                key == Keys.PageUp || key == Keys.PageDown)
                return true;
            if (key == Keys.Escape && _open) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled)
            {
                base.OnKeyDown(e);
                return;
            }
            if (e.KeyCode == Keys.F4 || (e.Alt && e.KeyCode == Keys.Down))
            {
                if (_open) CloseDropDown();
                else OpenDropDown();
                Consume(e);
                return;
            }
            if (!_open)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space ||
                    e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                {
                    OpenDropDown();
                    if (e.KeyCode == Keys.Down) MoveHighlight(1);
                    else if (e.KeyCode == Keys.Up) MoveHighlight(-1);
                    Consume(e);
                    return;
                }
                base.OnKeyDown(e);
                return;
            }

            switch (e.KeyCode)
            {
                case Keys.Down:
                    MoveHighlight(1);
                    break;
                case Keys.Up:
                    MoveHighlight(-1);
                    break;
                case Keys.PageDown:
                    MoveHighlight(Math.Max(1, _visibleRows - 1));
                    break;
                case Keys.PageUp:
                    MoveHighlight(-Math.Max(1, _visibleRows - 1));
                    break;
                case Keys.Home:
                    MoveHighlight(-Math.Max(0, _highlightedIndex));
                    break;
                case Keys.End:
                    MoveHighlight(Math.Max(0, _items.Length - 1 - _highlightedIndex));
                    break;
                case Keys.Enter:
                case Keys.Space:
                    CommitHighlight();
                    break;
                case Keys.Escape:
                    CloseDropDown();
                    break;
                default:
                    base.OnKeyDown(e);
                    return;
            }
            Consume(e);
        }

        private static void Consume(KeyEventArgs e)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            if (_open) CloseDropDown();
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled) CloseDropDown();
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible) CloseDropDown();
            base.OnVisibleChanged(e);
        }

        protected override void OnParentChanged(EventArgs e)
        {
            CloseDropDown();
            base.OnParentChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) CloseDropDown();
            base.Dispose(disposing);
        }

        private void PaintDropDown(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(244, 241, 234));
            if (Width < 8 || Height < 8) return;

            RectangleF card = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (GraphicsPath path = Rounded(card, Px(7)))
            {
                using (var fill = new SolidBrush(FillColor)) g.FillPath(fill, path);
                using (var border = new Pen(BorderColor, 1f)) g.DrawPath(border, path);
            }

            int rowH = RowHeight;
            int padding = ListPadding;
            bool scroll = _items.Length > _visibleRows;
            int rowRight = Width - Px(4) - (scroll ? Px(9) : 0);
            for (int row = 0; row < _visibleRows; row++)
            {
                int index = _scrollOffset + row;
                if (index < 0 || index >= _items.Length) break;
                ThemeDefinition theme = _items[index];
                Rectangle item = new Rectangle(Px(4), padding + row * rowH,
                    Math.Max(1, rowRight - Px(4)), rowH);
                bool selected = index == _selectedIndex;
                bool highlighted = index == _highlightedIndex;
                if (selected || highlighted)
                {
                    Color wash = highlighted && selected ? Color.FromArgb(233, 221, 204) :
                        highlighted ? HighlightColor : SelectedColor;
                    using (GraphicsPath rowPath = Rounded(new RectangleF(item.X, item.Y,
                        item.Width, item.Height - 1f), Px(5)))
                    using (var brush = new SolidBrush(wash))
                        g.FillPath(brush, rowPath);
                }

                int swatchW = Px(32);
                int swatchH = Px(18);
                RectangleF swatch = new RectangleF(item.X + Px(6),
                    item.Y + (item.Height - swatchH) / 2f, swatchW, swatchH);
                ThemeSwatchRenderer.Draw(g, swatch, theme, UiScale);

                int textX = item.X + Px(6 + 32 + 9);
                int checkSpace = Px(25);
                Rectangle textRect = new Rectangle(textX, item.Y,
                    Math.Max(1, item.Right - textX - checkSpace), item.Height);
                TextRenderer.DrawText(g, theme.Name, Font, textRect, InkColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                    TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

                if (selected)
                {
                    float s = UiScale > 0.1f ? UiScale : 1f;
                    float checkX = item.Right - Px(17);
                    float checkY = item.Y + item.Height / 2f;
                    using (var pen = new Pen(CheckColor, Math.Max(1.2f, 1.65f * s)))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        g.DrawLines(pen, new[]
                        {
                            new PointF(checkX - 4.5f * s, checkY + 0.2f * s),
                            new PointF(checkX - 1.2f * s, checkY + 3.1f * s),
                            new PointF(checkX + 5.0f * s, checkY - 3.5f * s)
                        });
                    }
                }
            }

            if (scroll)
            {
                int trackX = Width - Px(8);
                int trackW = Math.Max(2, Px(3));
                int trackTop = padding + Px(1);
                int trackH = Math.Max(1, Height - padding * 2 - Px(2));
                using (GraphicsPath track = Rounded(new RectangleF(trackX, trackTop, trackW, trackH), trackW / 2f))
                using (var trackBrush = new SolidBrush(Color.FromArgb(229, 223, 211)))
                    g.FillPath(trackBrush, track);
                int maxScroll = Math.Max(1, _items.Length - _visibleRows);
                int thumbH = Math.Max(Px(18), (int)Math.Round(trackH * (_visibleRows / (float)_items.Length)));
                int thumbY = trackTop + (int)Math.Round((trackH - thumbH) * (_scrollOffset / (float)maxScroll));
                using (GraphicsPath thumb = Rounded(new RectangleF(trackX, thumbY, trackW, thumbH), trackW / 2f))
                using (var thumbBrush = new SolidBrush(Color.FromArgb(154, 144, 127)))
                    g.FillPath(thumbBrush, thumb);
            }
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

        private sealed class ThemeDropDown : Control
        {
            private readonly QuietThemePicker _owner;

            public ThemeDropDown(QuietThemePicker owner, Color paper)
            {
                _owner = owner;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
                BackColor = paper;
                Cursor = Cursors.Default;
                AccessibleRole = AccessibleRole.List;
                AccessibleName = "主题选项";
            }

            private int IndexAt(int y)
            {
                int local = y - _owner.ListPadding;
                if (local < 0 || _owner._visibleRows <= 0) return -1;
                int row = local / Math.Max(1, _owner.RowHeight);
                if (row < 0 || row >= _owner._visibleRows) return -1;
                int index = _owner._scrollOffset + row;
                return index >= 0 && index < _owner._items.Length ? index : -1;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                _owner.PaintDropDown(e.Graphics);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int index = IndexAt(e.Y);
                Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
                _owner.SetMouseHighlight(index);
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                Cursor = Cursors.Default;
                _owner.SetMouseHighlight(-1);
                base.OnMouseLeave(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    int index = IndexAt(e.Y);
                    if (index >= 0)
                    {
                        _owner._highlightedIndex = index;
                        _owner.CommitHighlight();
                        return;
                    }
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                _owner.ScrollBy(e.Delta > 0 ? -1 : 1);
                HandledMouseEventArgs handled = e as HandledMouseEventArgs;
                if (handled != null) handled.Handled = true;
            }

        }
    }

    internal static class ThemeSwatchRenderer
    {
        public static void Draw(Graphics g, RectangleF swatch, ThemeDefinition theme, float scale)
        {
            if (theme == null || swatch.Width < 2f || swatch.Height < 2f) return;
            float s = scale > 0.1f ? scale : 1f;
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (GraphicsPath path = Rounded(swatch, Math.Max(2f, 4f * s)))
                {
                    using (var gradient = new LinearGradientBrush(
                        new PointF(swatch.X, swatch.Y), new PointF(swatch.X, swatch.Bottom),
                        theme.BackgroundTop, theme.BackgroundBottom))
                        g.FillPath(gradient, path);
                    if (theme.RequiresBackdrop)
                    {
                        using (var shine = new LinearGradientBrush(
                            new PointF(swatch.X, swatch.Y), new PointF(swatch.Right, swatch.Bottom),
                            Color.FromArgb(88, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                            g.FillPath(shine, path);
                    }
                    using (var border = new Pen(
                        Color.FromArgb(130, theme.IsLight ? theme.Ink : theme.Accent),
                        Math.Max(1f, 1f * s)))
                        g.DrawPath(border, path);
                    using (var dot = new SolidBrush(theme.Accent))
                    {
                        float dotSize = Math.Max(2.5f, 5f * s);
                        g.FillEllipse(dot, swatch.X + swatch.Width * 0.375f - dotSize / 2f,
                            swatch.Y + swatch.Height / 2f - dotSize / 2f, dotSize, dotSize);
                    }
                }
            }
            finally { g.Restore(state); }
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Max(0.1f, Math.Min(radius * 2f, Math.Min(r.Width, r.Height)));
            path.AddArc(r.X, r.Y, d, d, 180f, 90f);
            path.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            path.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
