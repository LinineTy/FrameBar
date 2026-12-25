using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Windows.Forms;

namespace FrameBar
{
    /// <summary>
    /// Build-time helper that renders the real settings dialog to a PNG for
    /// the README. It never shows a window and never touches the registry.
    /// </summary>
    internal static class SettingsPreviewTool
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.Error.WriteLine("usage: make_settings_preview <out.png> [page 1-5] [open]");
                return 2;
            }
            int page = 2;
            if (args.Length > 1) int.TryParse(args[1], out page);
            bool openThemePicker = args.Length > 2 &&
                string.Equals(args[2], "open", StringComparison.OrdinalIgnoreCase);
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var current = new AppSettings();
                current.Theme = "liquidglass";
                using (var dialog = new SettingsForm(current, 1f, true, true))
                {
                    dialog.UseAnimations = false;
                    // Custom controls and previews only paint once the dialog
                    // has real handles. Park it well
                    // outside the work area so it never flashes on screen.
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = new Point(-20000, -20000);
                    dialog.ShowInTaskbar = false;
                    dialog.Show();
                    if (page >= 2 && page <= 5)
                    {
                        MethodInfo show = typeof(SettingsForm).GetMethod("ShowPage",
                            BindingFlags.Instance | BindingFlags.NonPublic);
                        show.Invoke(dialog, new object[] { page - 1, false });
                    }
                    if (openThemePicker)
                    {
                        QuietThemePicker picker = (QuietThemePicker)typeof(SettingsForm).GetField("_themePicker",
                            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dialog);
                        picker.OpenDropDown();
                    }
                    Application.DoEvents();
                    using (var bitmap = new Bitmap(dialog.Width, dialog.Height, PixelFormat.Format32bppArgb))
                    {
                        // The invisible WS_CAPTION enables Windows' native
                        // taskbar animations. Form.DrawToBitmap otherwise
                        // paints that style as a native title bar into the
                        // preview, even though the real client has no chrome.
                        long style = Native.GetWindowLongPtr(dialog.Handle, Native.GWL_STYLE).ToInt64();
                        Native.SetWindowLongPtr(dialog.Handle, Native.GWL_STYLE,
                            new IntPtr(style & ~0x00C00000L));
                        try
                        {
                            dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
                        }
                        finally
                        {
                            Native.SetWindowLongPtr(dialog.Handle, Native.GWL_STYLE, new IntPtr(style));
                        }
                        if (openThemePicker)
                        {
                            // Form.DrawToBitmap does not observe WinForms z-order
                            // for the separately added list overlay. Composite
                            // that real control over the dialog after it draws.
                            var picker = (QuietThemePicker)typeof(SettingsForm).GetField("_themePicker",
                                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(dialog);
                            Control popup = (Control)typeof(QuietThemePicker).GetField("_popup",
                                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(picker);
                            if (popup != null && popup.Visible)
                            {
                                using (var popupBitmap = new Bitmap(popup.Width, popup.Height,
                                    PixelFormat.Format32bppArgb))
                                {
                                    popup.DrawToBitmap(popupBitmap,
                                        new Rectangle(0, 0, popupBitmap.Width, popupBitmap.Height));
                                    using (Graphics g = Graphics.FromImage(bitmap))
                                        g.DrawImageUnscaled(popupBitmap, popup.Left, popup.Top);
                                }
                            }
                        }
                        bitmap.Save(args[0], ImageFormat.Png);
                    }
                    dialog.Close();
                }
                Console.WriteLine(args[0]);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }
    }
}
