using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace FrameBar
{
    internal static class Program
    {
        private const string MutexName = "Local\\FrameBar.Overlay.SingleInstance";

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static void Main(string[] args)
        {
            TraceLog.Write("Main start args=" + string.Join(" ", args));
            Options opts = Options.Parse(args);
            try { SetProcessDPIAware(); } catch { }

            bool isAdmin = IsAdministrator();

            // FPS is measured with an ETW trace. FPS capture therefore needs
            // elevation, while CPU / GPU / RAM work fine at normal privilege.
            // A logon entry must not show a UAC prompt at every sign-in. Startup
            // launches this user-level overlay silently; FPS can still be enabled
            // later from the tray with "restart as administrator".
            if (!isAdmin && !opts.Demo && !opts.NoElevate && !opts.Preview && !opts.AutoStart)
            {
                try
                {
                    var psi = new ProcessStartInfo(Application.ExecutablePath, "--elevated")
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                        WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                    };
                    Process.Start(psi);
                    return;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // UAC was cancelled or elevation is unavailable. Continue
                    // with the system metrics; FPS can be enabled from the tray.
                }
                catch
                {
                    // Keep the overlay usable even if the shell launch failed.
                }
            }

            bool createdNew = false;
            Mutex mutex = null;
            int attempts = opts.Elevated ? 40 : 1;
            // Preview rendering is a short-lived diagnostic and must also work
            // while the interactive overlay is open.
            if (!opts.Preview)
            {
                for (int i = 0; i < attempts; i++)
                {
                    try
                    {
                        mutex = new Mutex(true, MutexName, out createdNew);
                        if (createdNew) break;
                        mutex.Dispose();
                        mutex = null;
                    }
                    catch (AbandonedMutexException)
                    {
                        createdNew = true;
                        break;
                    }
                    if (i + 1 < attempts) Thread.Sleep(100);
                }
            }

            if (!createdNew && !opts.Preview)
            {
                if (opts.AutoStart) return;
                MessageBox.Show(
                    "FrameBar 已经在运行。\n\n右下角托盘图标右键可以操作它。",
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                TraceLog.Write("before EnableVisualStyles");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    TraceLog.Write("THREAD EXCEPTION " + e.Exception);
                    MessageBox.Show("FrameBar 遇到一个错误：\n\n" + e.Exception.Message,
                        "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                };
                if (opts.Preview)
                {
                    using (var preview = new OverlayForm(opts, isAdmin))
                        preview.SavePreview(opts.PreviewPath);
                    return;
                }
                TraceLog.Write("before new OverlayForm");
                var overlay = new OverlayForm(opts, isAdmin);
                TraceLog.Write("before Application.Run");
                Application.Run(overlay);
                TraceLog.Write("after Application.Run");
            }
            catch (Exception ex)
            {
                TraceLog.Write("FATAL " + ex.ToString());
                throw;
            }
            finally
            {
                try { if (mutex != null) mutex.ReleaseMutex(); } catch { }
                try { if (mutex != null) mutex.Dispose(); } catch { }
            }
        }

        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
