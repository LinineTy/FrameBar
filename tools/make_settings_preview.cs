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
                Console.Error.WriteLine("usage: make_settings_preview <out.png> [page 1-5]");
                return 2;
            }
            int page = 2;
            if (args.Length > 1) int.TryParse(args[1], out page);
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                var current = new AppSettings();
                current.Theme = "liquidglass";
                using (var dialog = new SettingsForm(current, 1f, true, true))
                {
                    dialog.UseAnimations = false;
                    // Owner-drawn ComboBox items and custom previews only paint
                    // once the controls have real handles. Park the dialog well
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
                    Application.DoEvents();
                    using (var bitmap = new Bitmap(dialog.Width, dialog.Height, PixelFormat.Format32bppArgb))
                    {
                        dialog.DrawToBitmap(bitmap, new Rectangle(0, 0, bitmap.Width, bitmap.Height));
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
