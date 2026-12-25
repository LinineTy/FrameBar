using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using FrameBar;

static class MiniStateTests
{
    static int failed;
    static BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    static T Field<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, flags).GetValue(target);
    }

    static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, flags).SetValue(target, value);
    }

    static void Call(object target, string name, params object[] args)
    {
        target.GetType().GetMethod(name, flags).Invoke(target, args);
    }

    static T CallResult<T>(object target, string name, params object[] args)
    {
        return (T)target.GetType().GetMethod(name, flags).Invoke(target, args);
    }

    static void Check(bool ok, string label)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        if (!ok) failed++;
    }

    static bool SamePixel(Color a, Color b)
    {
        return Math.Abs(a.R - b.R) <= 2 && Math.Abs(a.G - b.G) <= 2 &&
            Math.Abs(a.B - b.B) <= 2 && Math.Abs(a.A - b.A) <= 2;
    }

    static bool IsWindowAbove(IntPtr upper, IntPtr lower)
    {
        for (IntPtr h = Native.GetWindow(lower, Native.GW_HWNDPREV); h != IntPtr.Zero;
             h = Native.GetWindow(h, Native.GW_HWNDPREV))
            if (h == upper) return true;
        return false;
    }

    static List<string> CompactKinds(OverlayForm form)
    {
        var kinds = new List<string>();
        IList sections = Field<IList>(form, "_compactSections");
        foreach (object section in sections)
            kinds.Add(section.GetType().GetField("Kind").GetValue(section).ToString());
        return kinds;
    }

    static List<string> SectionKinds(OverlayForm form, string fieldName)
    {
        var kinds = new List<string>();
        IList sections = Field<IList>(form, fieldName);
        foreach (object section in sections)
            kinds.Add(section.GetType().GetField("Kind").GetValue(section).ToString());
        return kinds;
    }

    static bool WaitForNetwork(NetworkMonitor monitor, Func<NetworkSample, bool> condition, int timeoutMs)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (condition(monitor.Latest)) return true;
            Thread.Sleep(25);
        }
        return condition(monitor.Latest);
    }

    static bool PumpUntil(Func<bool> condition, int timeoutMs)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            Application.DoEvents();
            if (condition()) return true;
            Thread.Sleep(8);
        }
        Application.DoEvents();
        return condition();
    }

    static void PumpFor(int milliseconds)
    {
        Stopwatch sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(8);
        }
        Application.DoEvents();
    }

    static bool CanWriteTestRegistry()
    {
        string probe = "Software\\FrameBar.Tests.Probe." + Guid.NewGuid().ToString("N");
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(probe))
            {
                if (key == null) return false;
                key.SetValue("Probe", 1, RegistryValueKind.DWord);
            }
            return true;
        }
        catch { return false; }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(probe, false); } catch { }
        }
    }

    static void TestLayoutAndInteraction()
    {
        using (var form = new OverlayForm(new Options { Demo = true }, false))
        {
            float s = Field<float>(form, "_s");
            float compactW = Field<float>(form, "_compactW");
            float fullW = Field<float>(form, "_fullW");
            int miniW = (int)Math.Round((compactW + 32f) * s);
            int miniH = (int)Math.Round((30f + 32f) * s);
            int fullH = (int)Math.Round((78f + 32f) * s);
            int fullWpx = (int)Math.Round((fullW + 32f) * s);

            Check(form.Width == miniW && form.Height == miniH, "starts as a slim one-line strip when docked at top");
            Check(form.Height < (int)Math.Round((52f + 32f) * s), "default strip is visibly shorter than the old two-line panel");
            Check(compactW <= 480f, "default one-line strip stays compact (" + compactW + " logical px wide)");
            Check(Field<bool>(form, "_viewportMini") && Field<bool>(form, "_autoMini"), "auto-mini defaults to enabled");
            Check(Field<bool>(form, "_gameOnly"), "game-only focus filtering defaults to enabled");
            Check(form.Top == Screen.PrimaryScreen.WorkingArea.Top, "mini is attached to the working-area top");

            AppSettings settings = Field<AppSettings>(form, "_settings");
            Check(settings.CompactHeight == 30 && settings.Opacity == 82, "defaults are 30 px high and 82% opaque");
            Check(settings.ShowTime && settings.ShowNetwork, "time and upload/download speed are shown by default");
            Check(!settings.ShowRam && !settings.ShowFrameTime, "optional RAM and frame-time fields start out of the slim row");
            Check(settings.ShowFpsSparkline, "the compact FPS sparkline is on by default");

            Call(form, "ToggleLocked");
            Check(!Field<bool>(form, "_locked") && !Field<bool>(form, "_viewportMini"), "hotkey unlock switches to the interaction state");
            Check(form.Width == fullWpx && form.Height == fullH, "unlock expands the complete dashboard");

            Call(form, "ToggleLocked");
            Check(Field<bool>(form, "_locked") && Field<bool>(form, "_viewportMini"), "relock at top shrinks again");
            Check(form.Width == miniW && form.Height == miniH, "mini size restored after relock");

            Call(form, "SetAutoMini", false);
            Check(form.Width == fullWpx && !Field<bool>(form, "_viewportMini"), "disabling auto-mini expands while staying locked");
            Call(form, "ToggleLocked");
            Call(form, "ToggleLocked");
            Check(form.Width == fullWpx && Field<bool>(form, "_locked"), "full size stays pinned through lock cycle when auto-mini is off");
            Call(form, "SetAutoMini", true);
            Check(form.Width == miniW && Field<bool>(form, "_viewportMini"), "enabling auto-mini while docked collapses immediately");

            Call(form, "ToggleLocked");
            form.Top = 240;
            Call(form, "ToggleLocked");
            Check(form.Width == fullWpx && !Field<bool>(form, "_viewportMini") && Field<bool>(form, "_locked"),
                "a floating bar away from the top stays full when locked");

            Call(form, "ToggleLocked");
            form.Top = 5;
            SetField(form, "_dragging", true);
            SetField(form, "_dragMoved", true);
            Call(form, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
            Check(form.Top == Screen.PrimaryScreen.WorkingArea.Top && Field<bool>(form, "_locked") && Field<bool>(form, "_viewportMini"),
                "dragging near the top and releasing docks and collapses automatically");

            Call(form, "RememberPosition");
            int expectedFullLeft = Screen.PrimaryScreen.WorkingArea.Left + (Screen.PrimaryScreen.WorkingArea.Width - fullWpx) / 2;
            Check(settings.X == expectedFullLeft, "saved position stores the full-bar equivalent (" + settings.X + ")");
            Call(form, "ToggleLocked");
            Check(form.Left == expectedFullLeft && form.Width == fullWpx, "unlock expands around the same center");

            Call(form, "SetGameOnly", false);
            Check(!Field<bool>(form, "_gameOnly"), "game-only filtering can be disabled from the tray option");
            Call(form, "SetGameOnly", true);
            Check(Field<bool>(form, "_gameOnly"), "game-only filtering can be re-enabled");

            List<string> fullOrder = SectionKinds(form, "_fullSections");
            Check(fullOrder.IndexOf("Cpu") >= 0 && fullOrder.IndexOf("Cpu") < fullOrder.IndexOf("Ram") &&
                fullOrder.IndexOf("Ram") < fullOrder.IndexOf("Gpu"),
                "expanded dashboard reads CPU → RAM → GPU");
            AppSettings orderSettings = Field<AppSettings>(form, "_settings");
            orderSettings.ShowRam = true;
            Call(form, "RecomputeLayout");
            List<string> compactOrder = CompactKinds(form);
            Check(compactOrder.IndexOf("Cpu") < compactOrder.IndexOf("Ram") &&
                compactOrder.IndexOf("Ram") < compactOrder.IndexOf("Gpu"),
                "collapsed strip reads CPU → RAM → GPU when all three fields are enabled");
            orderSettings.ShowRam = false;
            Call(form, "RecomputeLayout");

            List<float> history = Field<List<float>>(form, "_history");
            history.Clear();
            history.AddRange(new float[] { 101f, 146f, 112f, 158f, 98f, 144f, 121f, 152f, 109f, 143f });
            Call(form, "UpdateDemoAt", 0.0);
            float scale = Field<float>(form, "_s");
            int chartRows = 0;
            using (var probe = new Bitmap((int)Math.Ceiling(70f * scale), (int)Math.Ceiling(46f * scale),
                PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(probe))
                    Call(form, "DrawCompactSparkline", g, 2f);
                bool[] usedRows = new bool[probe.Height];
                for (int y = 0; y < probe.Height; y++)
                    for (int x = 0; x < probe.Width; x++)
                        if (probe.GetPixel(x, y).A > 8) { usedRows[y] = true; break; }
                for (int y = 0; y < usedRows.Length; y++) if (usedRows[y]) chartRows++;
            }
            Check(chartRows >= 5, "collapsed FPS row paints a real varying history sparkline (" + chartRows + " rows)");

            float sparklineWidth = Field<float>(form, "_compactW");
            settings.ShowFpsSparkline = false;
            Call(form, "RecomputeLayout");
            float plainWidth = Field<float>(form, "_compactW");
            Check(plainWidth <= sparklineWidth - 45f,
                "turning the sparkline off removes its footprint from the FPS cell (" +
                sparklineWidth + " -> " + plainWidth + " logical px)");
            IList compactCells = Field<IList>(form, "_compactSections");
            object fpsCell = null;
            foreach (object cell in compactCells)
                if (cell.GetType().GetField("Kind").GetValue(cell).ToString() == "Fps") { fpsCell = cell; break; }
            int inkWithoutChart = CompactFpsInkRight(form, fpsCell);
            settings.ShowFpsSparkline = true;
            Call(form, "RecomputeLayout");
            Check(Math.Abs(Field<float>(form, "_compactW") - sparklineWidth) < 0.01f,
                "turning the sparkline back on restores the original compact width");
            int inkWithChart = CompactFpsInkRight(form, fpsCell);
            Check(fpsCell != null && inkWithChart - inkWithoutChart >= (int)Math.Round(30f * scale),
                "the switch also removes the painted chart pixels, not only the reserved width (" +
                inkWithoutChart + " -> " + inkWithChart + " px)");
        }

        MethodInfo gamePath = typeof(OverlayForm).GetMethod("LooksLikeGamePath", flags | BindingFlags.Static);
        Check((bool)gamePath.Invoke(null, new object[] { @"D:\SteamLibrary\steamapps\common\Chill with You Lo-Fi Story\Chill With You.exe" }),
            "Steam common install is recognized as a game");
        Check(!(bool)gamePath.Invoke(null, new object[] { @"C:\Program Files (x86)\Microsoft Edge\Application\msedge.exe" }),
            "browser executable is not a game");
        Check(!(bool)gamePath.Invoke(null, new object[] { @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe" }),
            "Epic launcher is not a game");
        Check((bool)gamePath.Invoke(null, new object[] { @"C:\Program Files\Epic Games\A Game\Binaries\Win64\Game-Win64-Shipping.exe" }),
            "Epic game install is recognized");
    }

    static int CompactFpsInkRight(OverlayForm form, object section)
    {
        float scale = Field<float>(form, "_s");
        using (var probe = new Bitmap((int)Math.Ceiling(240f * scale), (int)Math.Ceiling(60f * scale),
            PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(probe))
            {
                g.Clear(Color.Transparent);
                Call(form, "DrawCompactFps", g, section);
            }
            for (int x = probe.Width - 1; x >= 0; x--)
                for (int y = 0; y < probe.Height; y++)
                    if (probe.GetPixel(x, y).A > 4) return x;
        }
        return 0;
    }

    static void TestSettingsAndOpacity()
    {
        DateTime sample = new DateTime(2026, 12, 24, 21, 7, 9);
        Check(OverlayForm.FormatTime(sample, true, false) == "21:07", "24-hour time without seconds");
        Check(OverlayForm.FormatTime(sample, true, true) == "21:07:09", "24-hour time with seconds");
        Check(OverlayForm.FormatTime(sample, false, false) == "9:07 PM", "12-hour time without seconds");
        Check(OverlayForm.FormatTime(sample, false, true) == "9:07:09 PM", "12-hour time with seconds");

        Check(OverlayForm.FormatNetworkText(NetworkSample.Sampling()) == "测速中", "network sampling label");
        Check(OverlayForm.FormatNetworkText(NetworkSample.NoLink()) == "无网络", "no-link network label");
        Check(OverlayForm.FormatNetworkText(NetworkSample.Unavailable()) == "读取失败", "unavailable counters label");
        Check(OverlayForm.FormatNetworkText(NetworkSample.Ready(1.5 * 1024 * 1024, 256 * 1024)) ==
            "↓ 1.5 MB/s  ↑ 256 KB/s", "network text shows both download and upload speed");
        Check(OverlayForm.FormatRate(512) == "512 B/s" && OverlayForm.FormatRate(1536) == "1.5 KB/s" &&
            OverlayForm.FormatRate(256 * 1024) == "256 KB/s" && OverlayForm.FormatRate(2 * 1024 * 1024) == "2.0 MB/s" &&
            OverlayForm.FormatRate(2.5 * 1024 * 1048576.0) == "2.5 GB/s" && OverlayForm.FormatRate(-1) == "0 B/s",
            "speed formatter selects readable byte units");

        using (var blur = new Bitmap(1, 1, PixelFormat.Format32bppArgb))
        {
            blur.SetPixel(0, 0, Color.FromArgb(255, 30, 40, 50));
            OverlayForm.ApplyOpacity(blur, 40);
            Check(Math.Abs(blur.GetPixel(0, 0).A - 102) <= 1, "opacity maps 40% to the expected alpha");
            blur.SetPixel(0, 0, Color.FromArgb(255, 30, 40, 50));
            OverlayForm.ApplyOpacity(blur, 100);
            Check(blur.GetPixel(0, 0).A == 255, "100% opacity leaves the rendered pixel opaque");
        }

        byte[] px =
        {
            10, 20, 30, 200,   // partly transparent blue-ish pixel
            40, 50, 60, 0,     // fully transparent
            1, 2, 3, 1,        // almost transparent
            255, 255, 255, 255 // opaque white
        };
        OverlayForm.ApplyOpacityAndPremultiply(px, 8, 2, 2, 50);
        Check(px[3] == 100 && px[0] == 3 && px[1] == 7 && px[2] == 11,
            "opacity is folded into premultiplied alpha for a partly transparent pixel");
        Check(px[4] == 0 && px[5] == 0 && px[6] == 0 && px[7] == 0,
            "premultiplying opacity clears every channel of a fully transparent pixel");
        Check(px[11] == 1 && px[8] == 0 && px[9] == 0 && px[10] == 0,
            "a low alpha value keeps its rounded opacity and zeroes colour below 1/255");
        Check(px[15] == 128 && px[12] == 128 && px[13] == 128 && px[14] == 128,
            "50% opacity maps opaque white to premultiplied grey");

        string basePath = Path.Combine(Path.GetTempPath(), "framebar-preview-" + Guid.NewGuid().ToString("N"));
        string compactPath = Path.Combine(Path.GetDirectoryName(basePath),
            Path.GetFileNameWithoutExtension(basePath) + "-compact.png");
        try
        {
            using (var form = new OverlayForm(new Options { Demo = true }, false))
            {
                float s = Field<float>(form, "_s");
                AppSettings settings = Field<AppSettings>(form, "_settings");
                settings.Opacity = 100;
                Call(form, "SavePreview", basePath);
                int alphaFull;
                using (var image = new Bitmap(compactPath))
                    alphaFull = image.GetPixel((int)Math.Round((16f + 20f) * s), image.Height / 2).A;
                settings.Opacity = 50;
                Call(form, "SavePreview", basePath);
                int alphaHalf;
                using (var image = new Bitmap(compactPath))
                    alphaHalf = image.GetPixel((int)Math.Round((16f + 20f) * s), image.Height / 2).A;
                Check(alphaFull >= 250, "fully opaque preview renders an opaque surface (" + alphaFull + ")");
                Check(alphaHalf < alphaFull && alphaHalf >= 110 && alphaHalf <= 145,
                    "50% opacity is applied to the actual rendered strip (" + alphaHalf + ")");
            }
        }
        finally
        {
            try { if (File.Exists(basePath)) File.Delete(basePath); } catch { }
            try { if (File.Exists(compactPath)) File.Delete(compactPath); } catch { }
        }

        using (var form = new OverlayForm(new Options { Demo = true }, false))
        {
            float s = Field<float>(form, "_s");
            MethodInfo apply = typeof(OverlayForm).GetMethod("ApplySettings", flags);
            float oldCompactW = Field<float>(form, "_compactW");

            AppSettings next = Field<AppSettings>(form, "_settings").Clone();
            next.CompactHeight = 24;
            next.Opacity = 47;
            next.ShowRam = true;
            next.ShowTime = false;
            next.ShowNetwork = false;
            next.ShowFrameTime = true;
            next.ShowLow = false;
            next.ShowCpu = false;
            next.ShowGpu = false;
            apply.Invoke(form, new object[] { next, false, null });

            AppSettings saved = Field<AppSettings>(form, "_settings");
            Check(saved.CompactHeight == 24 && saved.Opacity == 47, "ApplySettings applies height and opacity");
            Check(form.Height == (int)Math.Round((24f + 32f) * s), "changing compact height resizes the live overlay");
            Check(Field<bool>(form, "_viewportMini"), "overlay remains collapsed after applying appearance changes");
            Check(Field<float>(form, "_compactW") < oldCompactW, "hiding fields plus showing RAM/frame time still narrows the row");
            List<string> kinds = CompactKinds(form);
            Check(kinds.Count == 3 && kinds.Contains("Fps") && kinds.Contains("FrameTime") && kinds.Contains("Ram"),
                "compact row contains exactly the selected fields (" + string.Join(",", kinds) + ")");
            AppSettings again = saved.Clone();
            again.CompactHeight = 44;
            again.ShowTime = true;
            again.ShowNetwork = true;
            apply.Invoke(form, new object[] { again, false, null });
            Check(form.Height == (int)Math.Round((44f + 32f) * s), "configured 44 px height is applied");
        }
    }

    static void TestSettingsWindowChrome()
    {
        using (var dialog = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            dialog.UseAnimations = false;
            Check(dialog.FormBorderStyle == FormBorderStyle.None &&
                dialog.ShowInTaskbar && dialog.MinimizeBox && dialog.MaximizeBox && !dialog.TopMost,
                "settings is a taskbar window with caption actions, not a fixed tool dialog");
            Check(dialog.Text == "FrameBar 设置" && dialog.MinimumSize.Width > 0 && dialog.MinimumSize.Height > 0,
                "settings keeps a native window name and a real minimum size");

            IntPtr handle = dialog.Handle;
            long style = Native.GetWindowLongPtr(handle, Native.GWL_STYLE).ToInt64();
            long exStyle = Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE).ToInt64();
            Check((style & 0x00C00000L) == 0x00C00000L && (style & 0x00080000L) != 0 &&
                (style & 0x00040000L) != 0 &&
                (style & 0x00020000L) != 0 && (style & 0x00010000L) != 0 &&
                (exStyle & 0x00040000L) != 0,
                "settings window keeps caption capability for native taskbar animations, system menu, thick frame, min/max boxes and taskbar style (" +
                "0x" + style.ToString("X") + " / 0x" + exStyle.ToString("X") + ")");

            Control[] pages = Field<Control[]>(dialog, "_pages");
            Control[] nav = Field<Control[]>(dialog, "_navButtons");
            Check(pages.Length == 5 && nav.Length == 5, "settings rail exposes five real pages");
            Check(Field<int>(dialog, "_activePageIndex") == 0 && ((QuietNavButton)nav[0]).IsSelected &&
                !((QuietNavButton)nav[1]).IsSelected,
                "the first rail entry is selected on open");
            Check(nav[0].TabStop && nav[0].AccessibleRole == AccessibleRole.PageTab &&
                nav[0].AccessibleName == "主题",
                "rail entries are keyboard-focusable page controls with accessible names");

            Call(dialog, "ShowPage", 2, false);
            Check(Field<int>(dialog, "_activePageIndex") == 2 && ((QuietNavButton)nav[2]).IsSelected &&
                !((QuietNavButton)nav[0]).IsSelected,
                "choosing a rail entry switches the active page");

            WindowCaptionButton close = Field<WindowCaptionButton>(dialog, "_closeButton");
            WindowCaptionButton maximize = Field<WindowCaptionButton>(dialog, "_maximizeButton");
            WindowCaptionButton minimize = Field<WindowCaptionButton>(dialog, "_minimizeButton");
            Check(close.AccessibleName == "关闭" && maximize.AccessibleName == "最大化" &&
                minimize.AccessibleName == "最小化" && !close.TabStop && !maximize.TabStop && !minimize.TabStop,
                "minimize, maximize and close are real named controls");
            int w = dialog.ClientSize.Width;
            int h = dialog.ClientSize.Height;
            Check(close.Parent == dialog && close.Right == w - 10 && close.Top == (48 - close.Height) / 2 &&
                maximize.Right == close.Left - 2 && minimize.Right == maximize.Left - 2,
                "caption controls sit inside the integrated title bar with a resize grip outside them");

            Button ok = Field<QuietButton>(dialog, "_okButton");
            Button cancel = Field<QuietButton>(dialog, "_cancelButton");
            Check(w - cancel.Right == 24 && h - cancel.Bottom == 24 && ok.Top == cancel.Top &&
                cancel.Left - ok.Right == 10 && ok.Width == cancel.Width && ok.Height == cancel.Height,
                "footer buttons share one baseline, one size and equal right/bottom margins");

            dialog.Size = new Size(1100, 800);
            Check(dialog.ClientSize.Width == 1100 && dialog.ClientSize.Height == 800 &&
                dialog.ClientSize.Width - cancel.Right == 24 && dialog.ClientSize.Height - cancel.Bottom == 24 &&
                ok.Top == cancel.Top,
                "resizing keeps the action row pinned to the bottom-right corner (" +
                dialog.ClientSize.Width + "x" + dialog.ClientSize.Height + ")");

            int expectedPreviewWidth = dialog.ClientSize.Width - 224 - 6 - 72;
            ThemePreviewControl preview = Field<ThemePreviewControl>(dialog, "_themePreview");
            Check(preview.Width == expectedPreviewWidth,
                "the theme preview stretches with the resized page (" + preview.Width + " px)");

            CheckBox cpu = Field<CheckBox>(dialog, "_showCpu");
            CheckBox ram = Field<CheckBox>(dialog, "_showRam");
            CheckBox gpu = Field<CheckBox>(dialog, "_showGpu");
            Check(cpu.Top == ram.Top && ram.Top == gpu.Top && cpu.Left < ram.Left && ram.Left < gpu.Left,
                "settings display order reads left-to-right CPU, RAM, GPU");
            CheckBox fpsToggle = Field<CheckBox>(dialog, "_showFps");
            CheckBox sparkToggle = Field<CheckBox>(dialog, "_showFpsSparkline");
            Check(sparkToggle.Enabled, "the sparkline switch is available while FPS is shown");
            fpsToggle.Checked = false;
            Check(!sparkToggle.Enabled, "hiding FPS disables the now-irrelevant sparkline switch");
            fpsToggle.Checked = true;
            Check(sparkToggle.Enabled, "showing FPS enables the sparkline switch again");

            Call(dialog, "ShowPage", 0, false);
            var down = new KeyEventArgs(Keys.Down);
            Call(nav[0], "OnKeyDown", down);
            Check(down.Handled && Field<int>(dialog, "_activePageIndex") == 1 &&
                ((QuietNavButton)nav[1]).IsSelected,
                "arrow keys move to the next rail page when the navigation has focus");

            dialog.Size = new Size(880, 620);
            Call(dialog, "ShowPage", 2, false);
            Panel displayPage = (Panel)pages[2];
            Check(displayPage.ClientSize.Height >= displayPage.AutoScrollMinSize.Height &&
                displayPage.AutoScrollMinSize.Height > 0,
                "the display page including the sparkline switch fits at the minimum window height (" +
                displayPage.AutoScrollMinSize.Height + " <= " + displayPage.ClientSize.Height + ")");

            MethodInfo isInputKey = typeof(QuietNavButton).GetMethod("IsInputKey",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)isInputKey.Invoke(nav[0], new object[] { Keys.Enter }) &&
                (bool)isInputKey.Invoke(nav[0], new object[] { Keys.Space }),
                "Enter and Space are input keys on the rail so they switch pages instead of pressing OK");

            // Reproduce the scrolled-then-resized state on the display page.
            // Relayout must not interpret absolute positions as viewport ones
            // and drift the controls down by the scroll offset each resize.
            dialog.MinimumSize = Size.Empty;
            dialog.Size = new Size(900, 400);
            Call(dialog, "ShowPage", 2, false);
            dialog.Show();
            Application.DoEvents();
            CheckBox fpsCheck = Field<CheckBox>(dialog, "_showFps");
            Point originalLogical = new Point(fpsCheck.Left, fpsCheck.Top);
            displayPage.PerformLayout();
            displayPage.AutoScroll = true;
            displayPage.AutoScrollMinSize = new Size(0, 1000);
            displayPage.PerformLayout();
            displayPage.AutoScrollPosition = new Point(0, 180);
            int beforeScroll = displayPage.AutoScrollPosition.Y;
            Check(beforeScroll < 0 && fpsCheck.Top < originalLogical.Y,
                "the test page can be scrolled before checking resize behaviour");
            dialog.Size = new Size(920, 420);
            Call(dialog, "LayoutChrome");
            int afterScroll = displayPage.AutoScrollPosition.Y;
            int logicalTopAfterResize = fpsCheck.Top - afterScroll;
            Check(afterScroll <= beforeScroll && logicalTopAfterResize == originalLogical.Y &&
                fpsCheck.Left - displayPage.AutoScrollPosition.X == originalLogical.X,
                "resizing a scrolled page keeps its controls at fixed logical positions and preserves scroll (" +
                beforeScroll + " -> " + afterScroll + ", logical top " + originalLogical.Y + " -> " +
                logicalTopAfterResize + ")");

            Rectangle beforeTaskbarMinimize = dialog.Bounds;
            Native.SendMessage(handle, 0x0112, new IntPtr(0xF020), IntPtr.Zero);
            PumpFor(220);
            bool minimizedFromTaskbarCommand = dialog.Visible &&
                dialog.WindowState == FormWindowState.Minimized;
            ShowWindow(handle, 9);
            PumpFor(260);
            bool restoredFromTaskbar = dialog.Visible &&
                dialog.WindowState == FormWindowState.Normal && dialog.Bounds == beforeTaskbarMinimize;
            Check(minimizedFromTaskbarCommand && restoredFromTaskbar,
                "taskbar-style minimize keeps the window alive in the taskbar and the next activation restores its exact bounds");
        }
    }

    static void TestSettingsPersistenceAndForm()
    {
        var stored = new Dictionary<string, object>();
        stored["Opacity"] = "not-a-number";
        stored["CompactHeight"] = (long)int.MaxValue + 10L;
        stored["ShowFps"] = new byte[] { 1, 2, 3 };
        stored["ShowRam"] = "true";
        stored["Use24Hour"] = "false";
        stored["NetIntervalMs"] = "2700";
        stored["Theme"] = "aurora";
        stored["X"] = "bad-position";
        stored["Y"] = 45;
        AppSettings memory = AppSettings.LoadFromReader(delegate(string name)
        {
            if (name == "ShowFrameTime") throw new InvalidOperationException("simulated bad value");
            object value;
            return stored.TryGetValue(name, out value) ? value : null;
        }, "Software\\FrameBar.Tests.MemoryOnly");
        Check(memory.Opacity == AppSettings.DefaultOpacity &&
            memory.CompactHeight == AppSettings.MaxCompactHeight &&
            memory.ShowFps && !memory.ShowFrameTime,
            "malformed or throwing registry values fall back one field at a time");
        Check(memory.ShowRam && !memory.Use24Hour && memory.NetIntervalMs == 2700 &&
            memory.Theme == "aurora" && !memory.HasPosition,
            "valid fields after a bad value still load and an incomplete position pair is ignored");

        bool registryAvailable = CanWriteTestRegistry();
        string keyName = "Software\\FrameBar.Tests." + Guid.NewGuid().ToString("N");
        if (!registryAvailable)
        {
            Console.WriteLine("SKIP registry persistence checks: HKCU is read-only in this sandboxed runner");
        }
        else
        {
            try
            {
                var original = new AppSettings(keyName);
                Check(original.CompactHeight == 30 && original.Opacity == 82 && original.NetIntervalMs == 1000,
                    "new settings start at v1.4 defaults");
                Check(original.Theme == ThemeCatalog.DefaultId && original.Theme == "graphite",
                    "new settings default to the original graphite theme");
                original.AutoMini = false;
                original.GameOnly = false;
                original.TipShown = true;
                original.Opacity = 37;
                original.CompactHeight = 33;
                original.ShowFps = false;
                original.ShowFpsSparkline = false;
                original.ShowFrameTime = true;
                original.ShowLow = false;
                original.ShowCpu = false;
                original.ShowGpu = false;
                original.ShowRam = true;
                original.ShowTime = false;
                original.ShowNetwork = false;
                original.ShowSeconds = true;
                original.Use24Hour = false;
                original.NetIntervalMs = 2700;
                original.Theme = "aurora";
                original.X = 120;
                original.Y = 45;
                original.Save();

                AppSettings loaded = AppSettings.Load(keyName);
                Check(!loaded.AutoMini && !loaded.GameOnly && !loaded.ShowFps && loaded.ShowFrameTime &&
                    !loaded.ShowFpsSparkline &&
                    !loaded.ShowLow && !loaded.ShowCpu && !loaded.ShowGpu && loaded.ShowRam &&
                    !loaded.ShowTime && !loaded.ShowNetwork && loaded.ShowSeconds,
                    "all display and behaviour flags round-trip through the registry");
                Check(loaded.Opacity == 37 && loaded.CompactHeight == 33, "opacity and compact height persist");
                Check(loaded.Use24Hour == false && loaded.NetIntervalMs == 2700,
                    "time format and network sampling interval persist");
                Check(loaded.Theme == "aurora", "the selected interface theme round-trips through the registry");
                Check(loaded.X == 120 && loaded.Y == 45 && loaded.HasPosition, "window position persists");

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyName, true))
                {
                    key.SetValue("Opacity", 1, RegistryValueKind.DWord);
                    key.SetValue("CompactHeight", 500, RegistryValueKind.DWord);
                    key.SetValue("NetIntervalMs", 5, RegistryValueKind.DWord);
                    key.SetValue("Theme", "not-a-real-theme", RegistryValueKind.String);
                }
                AppSettings clamped = AppSettings.Load(keyName);
                Check(clamped.Opacity == AppSettings.MinOpacity && clamped.CompactHeight == AppSettings.MaxCompactHeight,
                    "loaded opacity and height are clamped to supported ranges");
                Check(clamped.NetIntervalMs == AppSettings.MinNetIntervalMs, "loaded network sampling interval is clamped");
                Check(clamped.Theme == "graphite", "an unknown stored theme falls back safely to graphite");

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyName, true))
                {
                    key.SetValue("Opacity", "not-a-number", RegistryValueKind.String);
                    key.SetValue("CompactHeight", (long)int.MaxValue + 10L, RegistryValueKind.QWord);
                    key.SetValue("ShowFps", new byte[] { 1, 2, 3 }, RegistryValueKind.Binary);
                    key.SetValue("ShowRam", "true", RegistryValueKind.String);
                    key.SetValue("Use24Hour", "false", RegistryValueKind.String);
                    key.SetValue("NetIntervalMs", "2700", RegistryValueKind.String);
                    key.SetValue("Theme", "aurora", RegistryValueKind.String);
                    key.SetValue("X", "bad-position", RegistryValueKind.String);
                    key.SetValue("Y", 45, RegistryValueKind.DWord);
                }
                AppSettings tolerant = AppSettings.Load(keyName);
                Check(tolerant.Opacity == AppSettings.DefaultOpacity &&
                    tolerant.CompactHeight == AppSettings.MaxCompactHeight &&
                    tolerant.ShowFps, "malformed registry values fall back or clamp one field at a time");
                Check(tolerant.ShowRam && !tolerant.Use24Hour && tolerant.NetIntervalMs == 2700 &&
                    tolerant.Theme == "aurora", "valid later fields still load after an earlier malformed value");
                Check(!tolerant.HasPosition, "an incomplete/malformed coordinate pair is ignored as a pair");
                tolerant.X = 120;
                tolerant.Y = 45;
                tolerant.Save();
                AppSettings afterSave = AppSettings.Load(keyName);
                Check(afterSave.NetIntervalMs == 2700 && afterSave.Theme == "aurora" &&
                    afterSave.ShowRam && !afterSave.Use24Hour,
                    "saving recovered settings does not reset unrelated fields to defaults");
            }
            finally
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(keyName, false); } catch { }
            }
        }

        using (var dialog = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            Field<QuietSlider>(dialog, "_opacity").Value = 47;
            Field<QuietNumberBox>(dialog, "_height").Value = 28;
            Field<CheckBox>(dialog, "_showNetwork").Checked = false;
            Field<CheckBox>(dialog, "_showRam").Checked = true;
            Field<CheckBox>(dialog, "_showFpsSparkline").Checked = false;
            Field<CheckBox>(dialog, "_showSeconds").Checked = true;
            Field<CheckBox>(dialog, "_use24Hour").Checked = false;
            Field<CheckBox>(dialog, "_autoMini").Checked = false;
            Field<CheckBox>(dialog, "_gameOnly").Checked = false;
            Field<QuietNumberBox>(dialog, "_intervalSeconds").Value = 3;
            Field<QuietThemePicker>(dialog, "_themePicker").SelectedIndex = ThemeCatalog.IndexOf("sakura");
            Field<CheckBox>(dialog, "_startup").Checked = true;
            Call(dialog, "SaveAndClose");

            AppSettings result = dialog.Result;
            Check(result.Opacity == 47 && result.CompactHeight == 28, "settings dialog returns the edited appearance values");
            Check(result.ShowRam && !result.ShowNetwork && result.ShowSeconds && !result.Use24Hour,
                "settings dialog returns the edited display options");
            Check(!result.ShowFpsSparkline, "settings dialog returns the compact sparkline switch");
            Check(result.NetIntervalMs == 3000, "settings dialog returns the edited speed sampling interval");
            Check(result.Theme == "sakura", "settings dialog returns the chosen theme");
            ThemePreviewControl preview = Field<ThemePreviewControl>(dialog, "_themePreview");
            Check(Field<ThemeDefinition>(preview, "_theme").Id == "sakura" &&
                Field<Label>(dialog, "_themeDescription").Text == ThemeCatalog.Get("sakura").Blurb,
                "choosing a theme updates the description and live preview together");
            Check(dialog.StartupAtLogon, "settings dialog exposes the requested startup toggle");
        }

        var fractional = new AppSettings();
        fractional.NetIntervalMs = 2700;
        using (var dialog = new SettingsForm(fractional, 1f, true, true))
        {
            Call(dialog, "SaveAndClose");
            Check(dialog.Result.NetIntervalMs == 2700,
                "pressing OK without editing keeps a stored half-second interval intact (" +
                dialog.Result.NetIntervalMs + ")");
        }
    }

    static void TestQuietControls()
    {
        using (var host = new Form())
        {
            host.FormBorderStyle = FormBorderStyle.None;
            host.StartPosition = FormStartPosition.Manual;
            host.Location = new Point(-20000, -20000);
            host.ShowInTaskbar = false;
            host.ClientSize = new Size(380, 150);
            var slider = new QuietSlider();
            slider.Minimum = 20;
            slider.Maximum = 100;
            slider.Value = 50;
            slider.SmallChange = 1;
            slider.LargeChange = 5;
            slider.SetBounds(20, 15, 300, 34);
            host.Controls.Add(slider);
            var number = new QuietNumberBox();
            number.Font = host.Font;
            number.Minimum = 24;
            number.Maximum = 44;
            number.Value = 30;
            number.ButtonWidth = 28;
            number.HorizontalPadding = 9;
            number.SetBounds(20, 70, 80, 30);
            host.Controls.Add(number);
            host.Show();
            Application.DoEvents();

            Check(slider.GetType().BaseType == typeof(Control) &&
                number.GetType().BaseType == typeof(Control),
                "settings slider and number box are fully owner-painted controls, not native TrackBar/NumericUpDown");
            int sliderEvents = 0;
            slider.ValueChanged += delegate { sliderEvents++; };
            slider.Value = 50;
            Check(sliderEvents == 0, "assigning the slider's current value does not raise a spurious change");
            Call(slider, "OnKeyDown", new KeyEventArgs(Keys.Right));
            bool keyChanged = slider.Value == 51;
            Call(slider, "OnKeyDown", new KeyEventArgs(Keys.Home));
            bool homeChanged = slider.Value == 20;
            Call(slider, "OnKeyDown", new KeyEventArgs(Keys.End));
            bool endChanged = slider.Value == 100;
            Check(keyChanged && homeChanged && endChanged && sliderEvents == 3,
                "the custom slider keeps arrow, Home and End keyboard control");
            slider.Value = 50;
            int clickX = slider.Width / 2;
            Call(slider, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, clickX, 16, 0));
            bool clickJumped = slider.Value == 60;
            int dragX = slider.Inset + (slider.Width - slider.Inset * 2) * 3 / 4;
            Call(slider, "OnMouseMove", new MouseEventArgs(MouseButtons.Left, 0, dragX, 16, 0));
            bool dragFollowed = slider.Value == 80;
            Call(slider, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, dragX, 16, 0));
            Check(clickJumped && dragFollowed, "clicking and dragging the painted track update the value");

            TextBox editor = Field<TextBox>(number, "_editor");
            Check(editor != null && editor.BorderStyle == BorderStyle.None,
                "the custom number box only uses a borderless text editor internally");
            int numberEvents = 0;
            number.ValueChanged += delegate { numberEvents++; };
            Call(editor, "OnKeyDown", new KeyEventArgs(Keys.Up));
            bool upWorked = number.Value == 31;
            Call(editor, "OnKeyDown", new KeyEventArgs(Keys.Down));
            bool downWorked = number.Value == 30;
            editor.Text = "99";
            bool clampedHigh = number.Value == 44;
            editor.Text = "not a number";
            bool invalidReverted = number.Value == 44;
            editor.Text = "33";
            bool typed = number.Value == 33;
            Check(upWorked && downWorked && clampedHigh && invalidReverted && typed && numberEvents == 4,
                "the number box supports keyboard stepping, typing, clamping and invalid-text recovery");
            int buttonX = number.Width - number.ButtonWidth / 2;
            Call(number, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, buttonX, number.Height / 4, 0));
            Call(number, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, buttonX, number.Height / 4, 0));
            bool upButton = number.Value == 34;
            Call(number, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, buttonX, number.Height * 3 / 4, 0));
            Call(number, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, buttonX, number.Height * 3 / 4, 0));
            Check(upButton && number.Value == 33, "the painted up/down buttons step the value");
            host.Close();
        }

        using (var dialog = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            dialog.UseAnimations = false;
            bool stockInput = false;
            Panel[] pages = Field<Panel[]>(dialog, "_pages");
            var stack = new Stack<Control>();
            foreach (Panel page in pages) stack.Push(page);
            while (stack.Count > 0)
            {
                Control c = stack.Pop();
                if (c is NumericUpDown || c is TrackBar || c is ComboBox) stockInput = true;
                foreach (Control child in c.Controls) stack.Push(child);
            }
            Check(!stockInput, "settings pages contain no stock NumericUpDown, TrackBar or ComboBox controls");
        }
    }

    static void TestThemePicker()
    {
        using (var dialog = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            dialog.UseAnimations = false;
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-20000, -20000);
            dialog.ShowInTaskbar = false;
            dialog.Show();
            Application.DoEvents();

            QuietThemePicker picker = Field<QuietThemePicker>(dialog, "_themePicker");
            Check(picker.GetType().BaseType == typeof(Control) &&
                picker.AccessibleRole == AccessibleRole.ComboBox && picker.AccessibleName == "界面主题",
                "the theme chooser is one accessible, fully owner-painted control");

            var down = new KeyEventArgs(Keys.Down);
            Call(picker, "OnKeyDown", down);
            Application.DoEvents();
            Control popup = Field<Control>(picker, "_popup");
            Check(down.Handled && picker.IsDropDownOpen && popup != null && popup.Visible &&
                popup.Parent == dialog,
                "pressing Down opens an in-window list overlay instead of a native drop-down");
            Check(picker.VisibleItemCount == ThemeCatalog.All.Length && ThemeCatalog.All.Length == 9,
                "the normal-height list shows all nine themes without needing a scrollbar");

            bool stockCombo = false;
            var stack = new Stack<Control>();
            stack.Push(dialog);
            while (stack.Count > 0)
            {
                Control c = stack.Pop();
                if (c is ComboBox) stockCombo = true;
                foreach (Control child in c.Controls) stack.Push(child);
            }
            Check(!stockCombo, "the whole open settings window contains no native ComboBox");
            Check(Field<int>(picker, "_highlightedIndex") == 1 && picker.SelectedIndex == 0,
                "moving through the open list highlights without applying until confirmed");

            var enter = new KeyEventArgs(Keys.Enter);
            Call(picker, "OnKeyDown", enter);
            Application.DoEvents();
            ThemePreviewControl preview = Field<ThemePreviewControl>(dialog, "_themePreview");
            Label description = Field<Label>(dialog, "_themeDescription");
            Check(enter.Handled && !picker.IsDropDownOpen && picker.SelectedItem.Id == "aurora" &&
                Field<ThemeDefinition>(preview, "_theme").Id == "aurora" &&
                description.Text == ThemeCatalog.Get("aurora").Blurb,
                "Enter commits the highlighted theme and refreshes the description and live preview");

            Call(picker, "OnKeyDown", new KeyEventArgs(Keys.Down));
            Application.DoEvents();
            var escape = new KeyEventArgs(Keys.Escape);
            Call(picker, "OnKeyDown", escape);
            Application.DoEvents();
            Check(escape.Handled && !picker.IsDropDownOpen && picker.SelectedItem.Id == "aurora" &&
                dialog.Visible,
                "Escape closes the open theme list without changing the selection or closing settings");

            picker.OpenDropDown();
            Application.DoEvents();
            Call(picker, "OnKeyDown", new KeyEventArgs(Keys.End));
            Message outsideClick = new Message();
            outsideClick.HWnd = dialog.Handle;
            outsideClick.Msg = 0x0201;
            bool swallowed = picker.PreFilterMessage(ref outsideClick);
            Application.DoEvents();
            Check(!swallowed && !picker.IsDropDownOpen && picker.SelectedItem.Id == "aurora",
                "clicking elsewhere dismisses the list without applying its highlighted row");

            picker.OpenDropDown();
            Application.DoEvents();
            popup = Field<Control>(picker, "_popup");
            int lastRowY = popup.Height - 10;
            IntPtr clickAt = (IntPtr)((lastRowY << 16) | (20 & 0xFFFF));
            Native.SendMessage(popup.Handle, 0x0201, new IntPtr(1), clickAt);
            Application.DoEvents();
            Check(picker.SelectedIndex == 8 && picker.SelectedItem.Id == "frostedglass" &&
                !picker.IsDropDownOpen && dialog.Visible,
                "clicking the last painted theme row selects it and closes the list");

            dialog.MinimumSize = Size.Empty;
            dialog.Size = new Size(940, 380);
            Application.DoEvents();
            picker.OpenDropDown();
            Application.DoEvents();
            popup = Field<Control>(picker, "_popup");
            bool constrainedInside = picker.IsDropDownOpen &&
                picker.VisibleItemCount < ThemeCatalog.All.Length &&
                popup.Parent == dialog && popup.Top >= 0 &&
                popup.Bottom <= dialog.ClientSize.Height;
            int beforeScroll = Field<int>(picker, "_scrollOffset");
            Call(popup, "OnMouseWheel", new MouseEventArgs(MouseButtons.None, 0, 12, 12, 120));
            Application.DoEvents();
            int afterScroll = Field<int>(picker, "_scrollOffset");
            Check(constrainedInside && beforeScroll != afterScroll,
                "when the window is too short the custom list stays inside it and scrolls without a native scrollbar");

            picker.CloseDropDown();
            dialog.Close();
        }
    }

    static void TestSettingsAnimations()
    {
        using (var dialog = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            dialog.StartPosition = FormStartPosition.Manual;
            dialog.Location = new Point(-20000, -20000);
            dialog.ShowInTaskbar = false;
            dialog.UseAnimations = true;
            bool sawOpeningShrink = false;
            dialog.Resize += delegate
            {
                if (!dialog.Visible || !Field<bool>(dialog, "_windowAnimationOpening")) return;
                Rectangle baseBounds = Field<Rectangle>(dialog, "_windowAnimationBase");
                Rectangle startBounds = Field<Rectangle>(dialog, "_windowAnimationStartBounds");
                if (dialog.Width < startBounds.Width && dialog.Width > baseBounds.Width &&
                    dialog.Height < startBounds.Height && dialog.Height > baseBounds.Height)
                    sawOpeningShrink = true;
            };
            dialog.Show();
            Application.DoEvents();
            Rectangle target = Field<Rectangle>(dialog, "_windowAnimationBase");
            Rectangle start = Field<Rectangle>(dialog, "_windowAnimationStartBounds");
            Control motionLayer = Field<Control>(dialog, "_windowMotionLayer");
            bool startsEnlarged = dialog.Visible && Field<bool>(dialog, "_windowAnimationOpening") &&
                motionLayer.Visible && start.Width > target.Width && start.Height > target.Height &&
                dialog.Width > target.Width && dialog.Opacity < 0.999f;
            bool opened = PumpUntil(delegate
            {
                return !Field<bool>(dialog, "_windowAnimationOpening") && dialog.Opacity >= 0.999 &&
                    dialog.Bounds == target;
            }, 1500);
            Check(startsEnlarged && sawOpeningShrink && opened && !motionLayer.Visible &&
                Field<object>(motionLayer, "_frame") == null,
                "opening starts slightly enlarged, shrinks into place and then releases its snapshot");

            Call(dialog, "ShowPage", 2, false);
            Control layer = Field<Control>(dialog, "_pageTransition");
            Check(Field<int>(dialog, "_activePageIndex") == 2 && layer.Visible &&
                Field<Bitmap>(layer, "_outgoing") != null && Field<Bitmap>(layer, "_incoming") != null,
                "switching pages mounts both full-page snapshots under an opaque cover immediately");
            bool sawPartial = false;
            bool sawOpaqueOld = false;
            bool sawOpaqueIncoming = false;
            Stopwatch pageWatch = Stopwatch.StartNew();
            while (layer.Visible && pageWatch.ElapsedMilliseconds < 1200)
            {
                float progress = Field<float>(layer, "_progress");
                if (!sawPartial && progress > 0.25f && progress < 0.80f)
                {
                    sawPartial = true;
                    using (var composed = new Bitmap(layer.Width, layer.Height))
                    {
                        layer.DrawToBitmap(composed, new Rectangle(0, 0, layer.Width, layer.Height));
                        Bitmap outgoing = Field<Bitmap>(layer, "_outgoing");
                        Bitmap incoming = Field<Bitmap>(layer, "_incoming");
                        int offset = (int)Math.Round(layer.Width * (1f - progress));
                        for (int y = 5; y < layer.Height && (!sawOpaqueOld || !sawOpaqueIncoming); y += 11)
                        {
                            for (int x = 0; x < layer.Width && (!sawOpaqueOld || !sawOpaqueIncoming); x += 7)
                            {
                                Color drawn = composed.GetPixel(x, y);
                                if (x < offset && !sawOpaqueOld)
                                {
                                    Color oldPixel = outgoing.GetPixel(
                                        Math.Min(x, outgoing.Width - 1), Math.Min(y, outgoing.Height - 1));
                                    if (SamePixel(drawn, oldPixel)) sawOpaqueOld = true;
                                }
                                if (x > offset && x - offset < incoming.Width && !sawOpaqueIncoming)
                                {
                                    Color oldPixel = outgoing.GetPixel(
                                        Math.Min(x, outgoing.Width - 1), Math.Min(y, outgoing.Height - 1));
                                    Color newPixel = incoming.GetPixel(x - offset, Math.Min(y, incoming.Height - 1));
                                    if (!SamePixel(oldPixel, newPixel) && SamePixel(drawn, newPixel))
                                        sawOpaqueIncoming = true;
                                }
                            }
                        }
                    }
                }
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Application.DoEvents();
            Check(sawPartial && sawOpaqueOld && sawOpaqueIncoming && !layer.Visible &&
                Field<object>(layer, "_incoming") == null && Field<object>(layer, "_outgoing") == null,
                "page push keeps the old page opaque while the incoming page slides over it, with no blank or double-exposed frame");

            QuietButton cancel = Field<QuietButton>(dialog, "_cancelButton");
            int closingResizeEvents = 0;
            EventHandler closingOnResize = delegate
            {
                if (dialog.Visible && Field<bool>(dialog, "_windowAnimationClosing"))
                    closingResizeEvents++;
            };
            dialog.Resize += closingOnResize;
            cancel.PerformClick();
            bool closingAnimated = dialog.Visible && Field<bool>(dialog, "_windowAnimationClosing");
            Rectangle closeBase = Field<Rectangle>(dialog, "_windowAnimationBase");
            Rectangle closeEnd = Field<Rectangle>(dialog, "_windowAnimationEndBounds");
            bool closePrepared = Field<bool>(dialog, "_windowAnimationZoom") &&
                closeEnd.Width < closeBase.Width && closeEnd.Height < closeBase.Height &&
                motionLayer.Visible;
            bool closed = PumpUntil(delegate
            {
                return !dialog.Visible;
            }, 1200);
            dialog.Resize -= closingOnResize;
            Check(closingAnimated && closePrepared && closingResizeEvents > 0 && closed &&
                Field<bool>(dialog, "_allowClose") &&
                dialog.DialogResult == DialogResult.Cancel,
                "canceling shrinks and fades the window away, then still returns DialogResult.Cancel");
        }

        using (var instant = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            instant.StartPosition = FormStartPosition.Manual;
            instant.Location = new Point(-20000, -20000);
            instant.ShowInTaskbar = false;
            instant.UseAnimations = false;
            instant.Show();
            Application.DoEvents();
            Control instantLayer = Field<Control>(instant, "_windowMotionLayer");
            bool fullyShown = instant.Opacity >= 0.999 && !Field<bool>(instant, "_windowAnimationOpening") &&
                !instantLayer.Visible;
            instant.Close();
            Application.DoEvents();
            Check(fullyShown && !instant.Visible && Field<bool>(instant, "_allowClose"),
                "turning animations off keeps the window immediate and fully opaque");
        }

        using (var modal = new SettingsForm(new AppSettings(), 1f, true, true))
        {
            modal.StartPosition = FormStartPosition.Manual;
            modal.Location = new Point(-20000, -20000);
            modal.ShowInTaskbar = false;
            modal.UseAnimations = true;
            System.Windows.Forms.Timer cancelTimer = new System.Windows.Forms.Timer();
            cancelTimer.Interval = 320;
            cancelTimer.Tick += delegate
            {
                cancelTimer.Stop();
                try { Field<QuietButton>(modal, "_cancelButton").PerformClick(); } catch { }
            };
            cancelTimer.Start();
            DialogResult result = modal.ShowDialog();
            cancelTimer.Dispose();
            Check(result == DialogResult.Cancel && !modal.Visible && Field<bool>(modal, "_allowClose"),
                "the modal settings dialog still returns Cancel after its close animation");
        }
    }

    static void TestHighDpiLayout()
    {
        Rectangle[] workAreas =
        {
            new Rectangle(-20000, -20000, 1366, 728),
            new Rectangle(-20000, -20000, 1024, 700),
            new Rectangle(-20000, -20000, 1280, 720)
        };
        float[] requestedScales = { 2.0f, 2.0f, 1.75f };
        for (int pass = 0; pass < workAreas.Length; pass++)
        {
            Rectangle work = workAreas[pass];
            using (var dialog = new SettingsForm(new AppSettings(), requestedScales[pass], true, true,
                null, work))
            {
                dialog.UseAnimations = false;
                dialog.Show();
                Application.DoEvents();
                float effective = Field<float>(dialog, "_scale");
                bool boundsInside = dialog.Left >= work.Left && dialog.Top >= work.Top &&
                    dialog.Right <= work.Right && dialog.Bottom <= work.Bottom;
                bool minimumInside = dialog.MinimumSize.Width <= work.Width &&
                    dialog.MinimumSize.Height <= work.Height;
                bool controlsInside = true;
                string overflow = "";
                Panel[] pages = Field<Panel[]>(dialog, "_pages");
                for (int i = 0; i < pages.Length; i++)
                {
                    Call(dialog, "ShowPage", i, false);
                    Application.DoEvents();
                    foreach (Control child in pages[i].Controls)
                    {
                        if (child.Left < 0 || child.Top < 0 ||
                            child.Right > pages[i].ClientSize.Width + 1 ||
                            child.Bottom > pages[i].ClientSize.Height + 1)
                        {
                            controlsInside = false;
                            overflow = "page " + i + " " + child.GetType().Name + " " + child.Bounds +
                                " in " + pages[i].ClientSize;
                        }
                    }
                }
                QuietButton ok = Field<QuietButton>(dialog, "_okButton");
                QuietButton cancel = Field<QuietButton>(dialog, "_cancelButton");
                bool actionsInside = ok.Left >= 0 && ok.Top >= 0 && ok.Right <= dialog.ClientSize.Width &&
                    ok.Bottom <= dialog.ClientSize.Height && cancel.Right <= dialog.ClientSize.Width &&
                    cancel.Bottom <= dialog.ClientSize.Height;
                Check(boundsInside && minimumInside && controlsInside && actionsInside,
                    "high-DPI small screen " + work.Width + "x" + work.Height + " at " +
                    requestedScales[pass].ToString("0.00") + "x fits its work area with effective scale " +
                    effective.ToString("0.000") + " (" + overflow + ")");
                dialog.Close();
            }
        }
    }

    static void TestTrayMenuArrangement()
    {
        using (var form = new OverlayForm(new Options { Demo = true }, false))
        {
            ContextMenuStrip menu = Field<ContextMenuStrip>(form, "_menu");
            ToolStripMenuItem settings = Field<ToolStripMenuItem>(form, "_settingsItem");
            var top = new List<string>();
            foreach (ToolStripItem item in menu.Items)
                if (item is ToolStripMenuItem) top.Add(item.Text);
            Check(menu.Items.Count > 0 && ReferenceEquals(menu.Items[0], settings) &&
                settings.Text == "打开设置…" && settings.Font.Bold && !menu.ShowCheckMargin,
                "the tray menu opens with one bold, unambiguous Settings action and no check gutter");
            Check(string.Join("|", top.ToArray()) ==
                "打开设置…|隐藏悬浮条|解锁并拖动|重新居中|帮助与诊断|退出 FrameBar",
                "first-level tray actions are limited to settings, overlay use, recovery and exit (" +
                string.Join(" / ", top.ToArray()) + ")");
            ToolStripMenuItem help = Field<ToolStripMenuItem>(form, "_helpItem");
            var secondary = new List<string>();
            foreach (ToolStripItem item in help.DropDownItems)
                if (item is ToolStripMenuItem) secondary.Add(item.Text);
            string joined = string.Join("|", secondary.ToArray());
            Check(help != null && joined.Contains("FPS 采集") && joined.Contains("打开诊断日志") &&
                joined.Contains("复制诊断信息") && joined.Contains("关于 FrameBar") && joined.Contains("第三方许可"),
                "FPS status, diagnostics, about and license are grouped under Help and diagnostics");
            Check(typeof(OverlayForm).GetField("_themeItem", flags) == null &&
                typeof(OverlayForm).GetField("_autoMiniItem", flags) == null &&
                typeof(OverlayForm).GetField("_gameOnlyItem", flags) == null &&
                typeof(OverlayForm).GetField("_startupItem", flags) == null &&
                !joined.Contains("开机自启动") && menu.Items.Count <= 9,
                "theme, auto-mini, game-only and startup settings are no longer duplicated in the tray menu");
        }
    }

    static void TestHelperHardening()
    {
        string missing = Path.Combine(Path.GetTempPath(), "framebar-not-here-" + Guid.NewGuid().ToString("N"));
        bool failedClosed = false;
        try { HelperLoader.HardenDirectory(missing); }
        catch (InvalidOperationException) { failedClosed = true; }
        Check(failedClosed, "helper directory hardening failure is reported instead of silently letting capture continue");

        string helperPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "..", "vendor", "PresentMon-2.6.1-x64.exe"));
        MethodInfo opener = typeof(HelperLoader).GetMethod("TryOpenVerified",
            BindingFlags.Static | BindingFlags.NonPublic);
        FileStream guard = null;
        bool verified = false;
        bool writerBlocked = false;
        bool released = false;
        try
        {
            guard = (FileStream)opener.Invoke(null, new object[] { helperPath });
            verified = guard != null && guard.CanRead;
            if (verified)
            {
                try
                {
                    using (var writer = new FileStream(helperPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    { }
                }
                catch (IOException) { writerBlocked = true; }
            }
            if (guard != null) { guard.Dispose(); guard = null; }
            if (verified)
            {
                try
                {
                    using (var writer = new FileStream(helperPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    { }
                    released = true;
                }
                catch { }
            }
        }
        finally
        {
            if (guard != null) try { guard.Dispose(); } catch { }
        }
        Check(verified && writerBlocked && released,
            "the verified helper handle denies writers while held and releases only after capture lets go");
    }

    static double ChannelLuminance(int channel)
    {
        double c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    static double RelativeLuminance(Color color)
    {
        return 0.2126 * ChannelLuminance(color.R) + 0.7152 * ChannelLuminance(color.G) +
            0.0722 * ChannelLuminance(color.B);
    }

    static double Contrast(Color a, Color b)
    {
        double la = RelativeLuminance(a);
        double lb = RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    static void TestThemes()
    {
        ThemeDefinition[] themes = ThemeCatalog.All;
        Check(themes.Length == 9, "theme catalog offers nine distinct looks including both glass finishes");
        Check(ThemeCatalog.IsKnown("liquidglass") && ThemeCatalog.IsKnown("frostedglass") &&
            ThemeCatalog.Get("liquidglass").Name == "液态玻璃" && ThemeCatalog.Get("frostedglass").Name == "磨砂玻璃",
            "liquid glass and frosted glass are first-class stable theme choices");
        int backdropThemes = 0;
        foreach (ThemeDefinition theme in themes) if (theme.RequiresBackdrop) backdropThemes++;
        Check(backdropThemes == 2 && themes[themes.Length - 2].RequiresBackdrop &&
            themes[themes.Length - 1].RequiresBackdrop,
            "only the two new glass themes ask for live backdrop processing");
        Check(ThemeCatalog.Get("does-not-exist").Id == ThemeCatalog.DefaultId &&
            ThemeCatalog.NormalizeId("AURORA", "invalid") == "aurora" &&
            ThemeCatalog.NormalizeId("invalid", "sakura") == "sakura",
            "theme lookup is case-insensitive and unknown values fall back safely");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>();
        var finishes = new HashSet<int>();
        bool metadataComplete = true;
        bool signaturesUnique = true;
        var surfaceSignatures = new HashSet<int>();
        foreach (ThemeDefinition theme in themes)
        {
            ids.Add(theme.Id);
            names.Add(theme.Name);
            finishes.Add((int)theme.Finish);
            metadataComplete &= !string.IsNullOrEmpty(theme.Id) && !string.IsNullOrEmpty(theme.Name) &&
                !string.IsNullOrEmpty(theme.Blurb);
            signaturesUnique &= theme.CompactCornerFactor >= 0.08f && theme.CompactCornerFactor <= 0.50f &&
                theme.FullCornerRadius >= 8f && theme.GlowAlpha > 0 && theme.BorderAlpha > 0 &&
                theme.BackgroundTop.A == 255 && theme.BackgroundBottom.A == 255;
            surfaceSignatures.Add(theme.BackgroundTop.ToArgb() ^ theme.BackgroundBottom.ToArgb());

            Color top = theme.BackgroundTop;
            Color bottom = theme.BackgroundBottom;
            bool readable =
                Contrast(theme.Ink, top) >= 7.0 && Contrast(theme.Ink, bottom) >= 7.0 &&
                Contrast(theme.Dim, top) >= 4.5 && Contrast(theme.Dim, bottom) >= 4.5 &&
                Contrast(theme.Accent, top) >= 4.5 && Contrast(theme.Accent, bottom) >= 4.5 &&
                Contrast(theme.AccentBright, top) >= 4.5 && Contrast(theme.AccentBright, bottom) >= 4.5 &&
                Contrast(theme.Good, top) >= 4.5 && Contrast(theme.Good, bottom) >= 4.5 &&
                Contrast(theme.Warn, top) >= 4.5 && Contrast(theme.Warn, bottom) >= 4.5 &&
                Contrast(theme.Bad, top) >= 4.5 && Contrast(theme.Bad, bottom) >= 4.5;
            Check(readable, "theme " + theme.Id + " keeps primary, signal and status inks readable over both gradient stops");
        }
        Check(metadataComplete, "every theme has an id, display name and short description");
        Check(ids.Count == themes.Length && names.Count == themes.Length,
            "theme ids and names are unique");
        Check(finishes.Count == themes.Length,
            "each theme has a distinctive surface finish, not only a new accent colour");
        Check(signaturesUnique, "theme corner radii and glow strengths stay within designed bounds");
        Check(surfaceSignatures.Count == themes.Length, "each theme has a distinct two-stop surface gradient");

        string folder = Path.Combine(Path.GetTempPath(), "framebar-theme-render-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var surfaceSamples = new Dictionary<string, string>();
        try
        {
            bool noOuterHalo = true;
            foreach (ThemeDefinition theme in themes)
            {
                using (var form = new OverlayForm(new Options { Demo = true, Theme = theme.Id }, false))
                {
                    AppSettings settings = Field<AppSettings>(form, "_settings");
                    Check(settings.Theme == theme.Id, "--theme override selects " + theme.Id + " for preview rendering");
                    settings.Opacity = 100;
                    string basePath = Path.Combine(folder, theme.Id + ".png");
                    Call(form, "SavePreview", basePath);
                    string compactPath = Path.Combine(folder, theme.Id + "-compact.png");
                    Check(File.Exists(basePath) && File.Exists(compactPath) && new FileInfo(basePath).Length > 10000,
                        "theme " + theme.Id + " renders both the full dashboard and compact strip");
                    using (var bitmap = new Bitmap(compactPath))
                    {
                        float scale = Field<float>(form, "_s");
                        float compactWidth = Field<float>(form, "_compactW");
                        Color outside = bitmap.GetPixel(Math.Max(0, (int)Math.Round(5f * scale)), bitmap.Height / 2);
                        if (outside.A != 0) noOuterHalo = false;
                        int px = (int)Math.Round((16f + compactWidth - 5f) * scale);
                        int py = (int)Math.Round((16f + 15f) * scale);
                        Color pixel = bitmap.GetPixel(Math.Min(bitmap.Width - 1, px), Math.Min(bitmap.Height - 1, py));
                        double average = (pixel.R + pixel.G + pixel.B) / 3.0;
                        bool tonalMatch = theme.IsLight ? average > 165.0 : average < 125.0;
                        Check(pixel.A == 255 && tonalMatch,
                            "theme " + theme.Id + " paints its own " + (theme.IsLight ? "light" : "dark") +
                            " surface (" + pixel.R + "," + pixel.G + "," + pixel.B + ")");
                        surfaceSamples[theme.Id] = pixel.R.ToString("X2") + pixel.G.ToString("X2") + pixel.B.ToString("X2");
                    }
                }
            }
            Check(noOuterHalo, "the transparent rim around every theme stays empty instead of painting an outer shadow ring");
            Check(new HashSet<string>(surfaceSamples.Values).Count == themes.Length,
                "all nine rendered outputs are visibly different at the pixel level");
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch { }
        }

        TestGlassOptics();
    }

    static double AverageLumaGradient(Bitmap bitmap, int inset)
    {
        double sum = 0;
        int n = 0;
        for (int y = inset; y < bitmap.Height - inset; y++)
        {
            for (int x = inset; x < bitmap.Width - inset - 1; x++)
            {
                Color a = bitmap.GetPixel(x, y);
                Color b = bitmap.GetPixel(x + 1, y);
                double la = 0.2126 * a.R + 0.7152 * a.G + 0.0722 * a.B;
                double lb = 0.2126 * b.R + 0.7152 * b.G + 0.0722 * b.B;
                sum += Math.Abs(lb - la);
                n++;
            }
        }
        return n > 0 ? sum / n : 0;
    }

    static void TestGlassOptics()
    {
        ThemeDefinition liquid = ThemeCatalog.Get("liquidglass");
        ThemeDefinition frosted = ThemeCatalog.Get("frostedglass");
        Check(liquid.Finish != frosted.Finish && !liquid.IsLight && frosted.IsLight &&
            liquid.RequiresBackdrop && frosted.RequiresBackdrop,
            "liquid is a transparent dark lens and frosted is a milky light diffusion");

        const int w = 160, h = 48, pad = 24, block = 5;
        using (var pattern = new Bitmap(w + pad * 2, h + pad * 2, PixelFormat.Format32bppArgb))
        {
            for (int y = 0; y < pattern.Height; y++)
                for (int x = 0; x < pattern.Width; x++)
                {
                    bool light = ((x / block) + (y / block)) % 2 == 0;
                    pattern.SetPixel(x, y, light ? Color.FromArgb(255, 250, 245, 235) : Color.FromArgb(255, 12, 18, 32));
                }
            using (var frostedOut = GlassRenderer.Render(pattern, pad, 14f, frosted, 1f))
            using (var liquidOut = GlassRenderer.Render(pattern, pad, 16f, liquid, 1f))
            {
                Check(frostedOut != null && liquidOut != null &&
                    frostedOut.Width == w && frostedOut.Height == h &&
                    liquidOut.Width == w && liquidOut.Height == h,
                    "both glass pipelines emit a surface-sized opaque background layer");
                int frostedAlpha = frostedOut.GetPixel(w / 2, h / 2).A;
                int liquidAlpha = liquidOut.GetPixel(w / 2, h / 2).A;
                Check(frostedAlpha == 255 && liquidAlpha == 255,
                    "glass optics are baked opaque before the user opacity slider is applied");
                double rawGradient = AverageLumaGradient(pattern, pad + 6);
                double frostedGradient = AverageLumaGradient(frostedOut, 6);
                double liquidGradient = AverageLumaGradient(liquidOut, 6);
                Check(rawGradient > 20 && frostedGradient < rawGradient * 0.16 &&
                    liquidGradient > frostedGradient * 1.25,
                    "frosted strongly diffuses high-frequency contrast while liquid remains crisp (" +
                    rawGradient.ToString("0.0") + " -> frosted " + frostedGradient.ToString("0.00") +
                    ", liquid " + liquidGradient.ToString("0.00") + ")");
            }
        }

        // The liquid rim refracts: a vertical edge inside the lens ring must
        // produce channel separation for an opaque neutral source, while the
        // same source in the flat centre stays neutral.
        using (var neutral = new Bitmap(96 + 40, 44 + 40, PixelFormat.Format32bppArgb))
        {
            for (int y = 0; y < neutral.Height; y++)
                for (int x = 0; x < neutral.Width; x++)
                    neutral.SetPixel(x, y, Color.FromArgb(255, 205, 214, 224));
            using (var lens = GlassRenderer.Render(neutral, 20, 18f, liquid, 1f))
            {
                Color rim = lens.GetPixel(18, 22); // near top-left curved shoulder
                int spread = Math.Max(rim.R, Math.Max(rim.G, rim.B)) - Math.Min(rim.R, Math.Min(rim.G, rim.B));
                Check(spread > 0 && lens.GetPixel(48, 22).A == 255,
                    "liquid rim applies chromatic refraction while the lens stays opaque (" + spread + ")");
            }
        }
    }

    static void TestStartupRegistration()
    {
        if (!CanWriteTestRegistry())
        {
            Console.WriteLine("SKIP startup registry checks: HKCU is read-only in this sandboxed runner");
            return;
        }
        string parent = "Software\\FrameBar.Tests." + Guid.NewGuid().ToString("N");
        string keyPath = parent + "\\Run";
        try
        {
            const string exe = @"C:\Program Files\FrameBar\FrameBar.exe";
            const string other = @"D:\Tools\FrameBar.exe";
            var reg = new StartupRegistration(keyPath, "FrameBarTest");
            Check(!reg.IsEnabled(exe) && !reg.HasEntry, "test startup entry starts absent");
            Check(StartupRegistration.BuildCommand(exe) == "\"" + exe + "\" --autostart",
                "startup command quotes the exe path and requests silent autostart");
            string error = reg.Set(true, exe);
            Check(error == "" && reg.IsEnabled(exe) && reg.HasEntry, "startup entry can be enabled for the current user");
            Check(!reg.IsEnabled(other), "startup entry is tied to the current executable path");
            error = reg.Set(false, exe);
            Check(error == "" && !reg.IsEnabled(exe) && !reg.HasEntry, "startup entry can be removed again");
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(parent, false); } catch { }
        }
    }

    static void TestNetworkMonitor()
    {
        int calls = 0;
        Func<NetworkCounters> reader = delegate
        {
            int n = Interlocked.Increment(ref calls);
            if (n == 1) return new NetworkCounters(true, 1000000, 2000000);
            if (n == 2) return new NetworkCounters(true, 1000000 + 2 * 1024 * 1024, 2000000 + 512 * 1024);
            return new NetworkCounters(true, 100, 50); // adapter reset
        };
        using (var monitor = new NetworkMonitor(100, reader))
        {
            Check(WaitForNetwork(monitor, delegate(NetworkSample s)
            {
                return s.State == NetworkState.Ready && s.DownloadBytesPerSecond > 0 && s.UploadBytesPerSecond > 0;
            }, 3000), "byte-counter deltas produce live download and upload rates");
            NetworkSample rate = monitor.Latest;
            Check(rate.UploadBytesPerSecond > 0 && Math.Abs(rate.DownloadBytesPerSecond / rate.UploadBytesPerSecond - 4.0) < 0.01,
                "download and upload rates preserve their respective counter deltas");
            Check(WaitForNetwork(monitor, delegate(NetworkSample s)
            {
                return calls >= 3 && s.State == NetworkState.Ready &&
                    s.DownloadBytesPerSecond == 0 && s.UploadBytesPerSecond == 0;
            }, 3000), "counter reset never produces a negative or wrapped speed");
        }

        using (var offline = new NetworkMonitor(100, delegate { return new NetworkCounters(false, 10, 20); }))
        {
            Check(WaitForNetwork(offline, delegate(NetworkSample s) { return s.State == NetworkState.NoLink; }, 2000),
                "monitor reports no network when no active adapter has a link");
        }

        using (var broken = new NetworkMonitor(100, delegate { throw new InvalidOperationException("counter failure"); }))
        {
            Check(WaitForNetwork(broken, delegate(NetworkSample s) { return s.State == NetworkState.Unavailable; }, 2000),
                "counter failures surface as unavailable instead of fake zero traffic");
        }

        NetworkCounters real = NetworkMonitor.ReadSystemCounters();
        Check(real != null && real.ReceivedBytes >= 0 && real.SentBytes >= 0,
            "real Windows adapter byte counters can be read without elevation");
    }

    static void TestGpuAggregation()
    {
        var previous = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var current = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        previous["gpu0-3d"] = 1000;
        previous["gpu0-video"] = 1000;
        previous["gpu0-copy"] = 1000;
        current["gpu0-3d"] = 1000 + 6000000;    // 60% of one second in 100 ns ticks
        current["gpu0-video"] = 1000 + 5000000; // 50%
        current["gpu0-copy"] = 1000 + 2000000;  // 20%
        float busiest = SystemSampler.ComputeGpuUtilization(previous, current, 1.0);
        Check(Math.Abs(busiest - 60f) < 0.01f, "GPU usage is the busiest engine (60%), not a 130% sum clamped to 100% (" + busiest + ")");

        previous["gpu0-3d"] = 10000000;
        current["gpu0-3d"] = 500; // adapter reset / counter rollback
        current["gpu0-video"] = 1000 + 1000000;
        current.Remove("gpu0-copy");
        busiest = SystemSampler.ComputeGpuUtilization(previous, current, 1.0);
        Check(Math.Abs(busiest - 10f) < 0.01f, "GPU counter reset is ignored instead of wrapping or clamping");
        current["gpu0-video"] = 1000 + 25000000;
        Check(SystemSampler.ComputeGpuUtilization(previous, current, 1.0) == 100f,
            "GPU utilization is capped at 100% for an overloaded engine");

        string pidA = SystemSampler.EngineKey("pid_9340_luid_0x00000000_0x0000f846_phys_0_eng_0_engtype_3d");
        string pidB = SystemSampler.EngineKey("pid_2164_luid_0x00000000_0x0000f846_phys_0_eng_0_engtype_3D");
        string video = SystemSampler.EngineKey("pid_9340_luid_0x00000000_0x0000f846_phys_0_eng_13_engtype_video codec 0");
        Check(pidA != null && pidA == pidB && pidA != video,
            "GPU samples from different processes share one engine key while different engines stay separate");
    }

    static void TestFpsSmoothing()
    {
        using (var smooth = new OverlayForm(new Options { Demo = true }, false))
        {
            MethodInfo updateFps = typeof(OverlayForm).GetMethod("UpdateRealFps", flags);
            FrameStat held = new FrameStat();
            held.Valid = true;
            held.Fps = 144f;
            held.Low1 = 118f;
            held.FrameMs = 6.94f;

            SetField(smooth, "_targetPid", 4242);
            SetField(smooth, "_statPid", 4242);
            SetField(smooth, "_lastStat", held);
            SetField(smooth, "_invalidTicks", 0);
            for (int i = 0; i < 4; i++) updateFps.Invoke(smooth, null);
            Check(Field<FrameStat>(smooth, "_lastStat").Valid, "a momentary missed-frame window does not flash the FPS to a dash");
            updateFps.Invoke(smooth, null);
            Check(!Field<FrameStat>(smooth, "_lastStat").Valid, "stale FPS is cleared after its grace period");

            SetField(smooth, "_targetPid", 5151);
            SetField(smooth, "_statPid", 4242);
            SetField(smooth, "_lastStat", held);
            SetField(smooth, "_invalidTicks", 0);
            for (int i = 0; i < 8; i++) updateFps.Invoke(smooth, null);
            Check(Field<FrameStat>(smooth, "_lastStat").Valid, "the previous reading is held while a new game starts presenting");
            updateFps.Invoke(smooth, null);
            Check(!Field<FrameStat>(smooth, "_lastStat").Valid, "a target that never presents falls back to the waiting state");
        }
    }

    static void TestHideRestoreAndTrayExitFlow()
    {
        Exception uiError = null;
        bool lockedClickThrough = false;
        bool unlockedInteractive = false;
        bool hiddenByHotkey = false;
        bool aliveWhileHidden = false;
        bool trayShowsRestore = false;
        bool visibleAfterMenu = false;
        bool trayShowsHide = false;
        bool completed = false;
        var thread = new Thread(new ThreadStart(delegate
        {
            try
            {
                using (var form = new OverlayForm(new Options { Demo = true }, false))
                {
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-2000, -2000);
                    System.Windows.Forms.Timer timer = null;
                    form.Shown += delegate
                    {
                        timer = new System.Windows.Forms.Timer();
                        timer.Interval = 180;
                        int phase = 0;
                        timer.Tick += delegate
                        {
                            try
                            {
                                if (phase == 1)
                                {
                                    phase = 2;
                                    // Reaching a second tick proves hiding did not
                                    // end the UI message loop or the process.
                                    aliveWhileHidden = !form.Visible && !Field<bool>(form, "_exiting");
                                    trayShowsRestore = Field<ToolStripMenuItem>(form, "_visibilityItem").Text == "显示悬浮条";
                                    // Use the real tray-menu item to restore visibility.
                                    Field<ToolStripMenuItem>(form, "_visibilityItem").PerformClick();
                                    visibleAfterMenu = form.Visible && !Field<bool>(form, "_hidden");
                                    trayShowsHide = Field<ToolStripMenuItem>(form, "_visibilityItem").Text == "隐藏悬浮条";
                                    // Trigger the actual right-click tray Quit item.
                                    Field<ToolStripMenuItem>(form, "_exitItem").PerformClick();
                                    return;
                                }
                                phase = 1;
                                long lockedStyle = Native.GetWindowLongPtr(form.Handle, Native.GWL_EXSTYLE).ToInt64();
                                lockedClickThrough = (lockedStyle & Native.WS_EX_TRANSPARENT) != 0;
                                // A quick lock/unlock cycle verifies normal mouse interaction returns.
                                Call(form, "ToggleLocked");
                                long unlockedStyle = Native.GetWindowLongPtr(form.Handle, Native.GWL_EXSTYLE).ToInt64();
                                unlockedInteractive = (unlockedStyle & Native.WS_EX_TRANSPARENT) == 0;
                                Call(form, "ToggleLocked");

                                IntPtr hideHotkey = new IntPtr(0x4643);
                                Native.SendMessage(form.Handle, Native.WM_HOTKEY, hideHotkey, IntPtr.Zero);
                                hiddenByHotkey = !form.Visible && Field<bool>(form, "_hidden");
                            }
                            catch (Exception ex)
                            {
                                uiError = ex;
                                timer.Stop();
                                try { form.Close(); } catch { }
                            }
                        };
                        timer.Start();
                    };
                    Application.Run(form);
                    if (timer != null) timer.Dispose();
                    completed = true;
                }
            }
            catch (Exception ex) { uiError = ex; }
        }));
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        bool ended = thread.Join(6000);
        Check(uiError == null, "visibility hotkey/menu flow raises no UI error (" + (uiError == null ? "ok" : uiError.Message) + ")");
        Check(lockedClickThrough, "locked strip is fully click-through with no button stealing clicks");
        Check(unlockedInteractive, "unlocking clears click-through for dragging and tray interaction");
        Check(hiddenByHotkey, "display hotkey hides the overlay without exiting the application");
        Check(aliveWhileHidden && trayShowsRestore,
            "hidden overlay keeps its message loop alive and its tray menu offers Show");
        Check(visibleAfterMenu && trayShowsHide,
            "the tray Show item restores the overlay and resets the tray label");
        Check(ended && completed, "the tray Quit command ends the message loop and exits cleanly");
    }

    static void TestTopmostMaintenance()
    {
        const uint raiseFlags = Native.SWP_NOMOVE | Native.SWP_NOSIZE |
            Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
        using (var form = new OverlayForm(new Options { Demo = true }, false))
        using (var game = new Form())
        {
            form.Show();
            Application.DoEvents();
            IntPtr bar = form.Handle;
            long ex = Native.GetWindowLongPtr(bar, Native.GWL_EXSTYLE).ToInt64();
            Check((ex & Native.WS_EX_TOPMOST) != 0, "the bar window is created topmost");

            // Simulate a game that goes borderless full-screen and puts its own
            // window at the front of the topmost band after the bar exists.
            game.Text = "FrameBar topmost probe game";
            game.FormBorderStyle = FormBorderStyle.None;
            game.StartPosition = FormStartPosition.Manual;
            game.Bounds = Screen.FromHandle(bar).Bounds;
            game.ShowInTaskbar = false;
            game.TopMost = true;
            game.Show();
            Application.DoEvents();
            Native.SetWindowPos(game.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, raiseFlags);
            Check(IsWindowAbove(game.Handle, bar),
                "a topmost full-screen game shown later sits above the bar despite the topmost flag");

            IntPtr foregroundBefore = Native.GetForegroundWindow();
            bool raised = (bool)typeof(OverlayForm).GetMethod("EnsureTopmost", flags).Invoke(form, null);
            IntPtr foregroundAfter = Native.GetForegroundWindow();
            Check(raised && IsWindowAbove(bar, game.Handle),
                "EnsureTopmost puts the bar back above a topmost full-screen game");
            Check(foregroundBefore == foregroundAfter,
                "topmost repair uses SWP_NOACTIVATE and does not steal focus");

            // The tray menu is topmost too; the repair must not cover it.
            Native.SetWindowPos(game.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, raiseFlags);
            var menu = new ContextMenuStrip();
            SetField(form, "_openMenu", menu);
            bool raisedWhileMenuOpen = (bool)typeof(OverlayForm).GetMethod("EnsureTopmost", flags).Invoke(form, null);
            Check(!raisedWhileMenuOpen && IsWindowAbove(game.Handle, bar),
                "topmost repair is skipped while the tray menu is open");
            SetField(form, "_openMenu", null);
            menu.Dispose();
            typeof(OverlayForm).GetMethod("EnsureTopmost", flags).Invoke(form, null);
            Check(IsWindowAbove(bar, game.Handle), "topmost repair resumes after the tray menu closes");

            // The real 250 ms tick must do the same repair automatically, not
            // only when the helper happens to be called by hand.
            Native.SetWindowPos(game.Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, raiseFlags);
            var wait = Stopwatch.StartNew();
            while (!IsWindowAbove(bar, game.Handle) && wait.ElapsedMilliseconds < 1500)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
            Check(IsWindowAbove(bar, game.Handle),
                "the regular timer tick repairs the bar's topmost position over a full-screen game");

            // Explorer/game full-screen transitions can also strip the flag.
            Native.SetWindowPos(bar, new IntPtr(-2), 0, 0, 0, 0, raiseFlags);
            ex = Native.GetWindowLongPtr(bar, Native.GWL_EXSTYLE).ToInt64();
            Check((ex & Native.WS_EX_TOPMOST) == 0, "test setup cleared the bar's topmost flag");
            raised = (bool)typeof(OverlayForm).GetMethod("EnsureTopmost", flags).Invoke(form, null);
            ex = Native.GetWindowLongPtr(bar, Native.GWL_EXSTYLE).ToInt64();
            Check(raised && (ex & Native.WS_EX_TOPMOST) != 0 && IsWindowAbove(bar, game.Handle),
                "a bar whose topmost flag was lost gets it back above the game");

            game.Close();
            form.Close();
        }
    }

    static void TestDiagnostics()
    {
        string oldLog = Environment.GetEnvironmentVariable("FRAMEBAR_LOG");
        string temp = Path.Combine(Path.GetTempPath(), "framebar-diag-test-" + Guid.NewGuid().ToString("N") + ".log");
        string oldTemp = temp + ".old";
        try
        {
            Environment.SetEnvironmentVariable("FRAMEBAR_LOG", temp);
            DiagnosticLog.Info("diagnostic-probe-line");
            string first = File.Exists(temp) ? File.ReadAllText(temp) : "";
            Check(first.Contains("[INFO]") && first.Contains("diagnostic-probe-line") &&
                first.Contains("[" + DateTime.Now.Year + "-"),
                "diagnostic log writes timestamped, levelled lines to the configured file");

            File.WriteAllBytes(temp, new byte[DiagnosticLog.MaxBytes]);
            DiagnosticLog.Warn("diagnostic-after-rotation");
            string rotated = File.Exists(temp) ? File.ReadAllText(temp) : "";
            Check(File.Exists(oldTemp) && rotated.Contains("diagnostic-after-rotation") && rotated.Contains("[WARN]"),
                "diagnostic log rotates its previous file to .old instead of growing without bound");
        }
        finally
        {
            Environment.SetEnvironmentVariable("FRAMEBAR_LOG", oldLog);
            try { File.Delete(temp); File.Delete(oldTemp); } catch { }
        }

        string resolved = OverlayForm.ResolveTargetDisplayName(
            Process.GetCurrentProcess().Id, "三角洲行动", "deltaforceclient-win64-shipping");
        Check(resolved == "三角洲行动", "the target's window title gives the friendly capture name");
        string fallback = OverlayForm.ResolveTargetDisplayName(-1, "", "fallbackproc");
        Check(fallback == "fallbackproc", "target name falls back to the process name when no title exists");

        string running = OverlayForm.CaptureStatusText(false, true, 4321, "三角洲行动",
            "deltaforceclient-win64-shipping", "");
        Check(running == "FPS 采集中：三角洲行动", "tray capture row names the measured game (" + running + ")");
        string failing = OverlayForm.CaptureStatusText(false, true, 4321, "三角洲行动",
            "deltaforceclient-win64-shipping", "Access is denied");
        Check(failing.Contains("三角洲行动") && failing.Contains("出错"),
            "capture error row still names the target (" + failing + ")");
        Check(OverlayForm.CaptureStatusText(false, true, 0, "", "", "").Contains("等待游戏窗口"),
            "no target still reads as waiting for a game window");
        Check(OverlayForm.CaptureStatusText(false, false, 4321, "三角洲行动", "x", "").Contains("管理员"),
            "non-admin row keeps the elevation prompt");
    }

    [STAThread]
    static void Main(string[] args)
    {
        string only = args.Length > 0 ? args[0].ToLowerInvariant() : "";
        if (only.Length == 0 || only == "layout") TestLayoutAndInteraction();
        if (only.Length == 0 || only == "opacity") TestSettingsAndOpacity();
        if (only.Length == 0 || only == "themes") TestThemes();
        if (only.Length == 0 || only == "window") TestSettingsWindowChrome();
        if (only.Length == 0 || only == "registry") TestSettingsPersistenceAndForm();
        if (only.Length == 0 || only == "controls") TestQuietControls();
        if (only.Length == 0 || only == "picker") TestThemePicker();
        if (only.Length == 0 || only == "motion") TestSettingsAnimations();
        if (only.Length == 0 || only == "dpi") TestHighDpiLayout();
        if (only.Length == 0 || only == "tray") TestTrayMenuArrangement();
        if (only.Length == 0 || only == "helper") TestHelperHardening();
        if (only.Length == 0 || only == "startup") TestStartupRegistration();
        if (only.Length == 0 || only == "network") TestNetworkMonitor();
        if (only.Length == 0 || only == "gpu") TestGpuAggregation();
        if (only.Length == 0 || only == "fps") TestFpsSmoothing();
        if (only.Length == 0 || only == "exit") TestHideRestoreAndTrayExitFlow();
        if (only.Length == 0 || only == "topmost") TestTopmostMaintenance();
        if (only.Length == 0 || only == "diagnostics") TestDiagnostics();

        Console.WriteLine(failed == 0 ? "ALL MINI STATE TESTS PASSED" : failed + " MINI STATE TEST(S) FAILED");
        Environment.ExitCode = failed;
    }
}
