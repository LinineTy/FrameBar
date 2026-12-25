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
            DiagnosticLog.Info("FrameBar " + DiagnosticLog.Version + " 启动：管理员=" + isAdmin +
                "，演示=" + opts.Demo + "，开机自启动=" + opts.AutoStart +
                "，参数=" + (args.Length > 0 ? string.Join(" ", args) : "(无)") +
                "，OS=" + Environment.OSVersion.VersionString);
            DiagnosticLog.Info("诊断日志：" + DiagnosticLog.FilePath);

            // Check for an existing instance before asking for elevation. A
            // second double-click must not show a UAC prompt or wait four
            // seconds just to report that FrameBar is already running.
            // --elevated is the hand-off child of RetryElevated and therefore
            // intentionally starts while its parent still holds the mutex.
            if (!opts.Elevated && !opts.Preview && AnotherInstanceExists())
            {
                DiagnosticLog.Info("已有 FrameBar 实例在运行，本次启动退出。");
                if (opts.AutoStart) return;
                MessageBox.Show(
                    "FrameBar 已经在运行。\n\n右下角托盘图标右键可以操作它。",
                    "FrameBar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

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
                    DiagnosticLog.Info("正在请求管理员权限重新启动。");
                    Process.Start(psi);
                    return;
                }
                catch (System.ComponentModel.Win32Exception ex)
                {
                    // UAC was cancelled or elevation is unavailable. Continue
                    // with the system metrics; FPS can be enabled from the tray.
                    DiagnosticLog.Warn("未获得管理员权限（Win32=" + ex.NativeErrorCode +
                        "），继续以普通权限运行；FPS 不可用。");
                }
                catch (Exception ex)
                {
                    // Keep the overlay usable even if the shell launch failed.
                    DiagnosticLog.Warn("无法启动管理员实例：" + ex.Message + "；继续以普通权限运行；FPS 不可用。");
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
                        try { mutex = Mutex.OpenExisting(MutexName); } catch { }
                        break;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // An instance owned by another Windows account can have
                        // a DACL this user cannot open. Treat it as "already in
                        // use" instead of crashing before any message can show.
                        createdNew = false;
                        break;
                    }
                    catch (System.IO.IOException)
                    {
                        createdNew = false;
                        break;
                    }
                    if (i + 1 < attempts) Thread.Sleep(100);
                }
            }

            if (!createdNew && !opts.Preview)
            {
                DiagnosticLog.Info("已有 FrameBar 实例在运行，本次启动退出。");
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
                    DiagnosticLog.Error("未处理的界面异常：" + e.Exception);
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
                DiagnosticLog.Info("FrameBar 已退出。");
            }
            catch (Exception ex)
            {
                TraceLog.Write("FATAL " + ex.ToString());
                DiagnosticLog.Error("致命错误：" + ex);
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

        private static bool AnotherInstanceExists()
        {
            try
            {
                using (Mutex existing = Mutex.OpenExisting(MutexName)) return true;
            }
            catch (WaitHandleCannotBeOpenedException) { return false; }
            catch (UnauthorizedAccessException) { return true; }
            catch (System.IO.IOException) { return true; }
        }
    }
}
