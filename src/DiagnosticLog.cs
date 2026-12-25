using System;
using System.IO;
using System.Text;

namespace FrameBar
{
    /// <summary>
    /// Low-volume, user-visible diagnostics. Unlike TraceLog (opt-in verbose
    /// tracing via FRAMEBAR_TRACE), this log is always on so a report from
    /// another machine contains the target, elevation and capture history.
    /// Set FRAMEBAR_LOG to override the default file location.
    /// </summary>
    internal static class DiagnosticLog
    {
        private static readonly object Gate = new object();
        internal const long MaxBytes = 1024 * 1024;

        public static string Version
        {
            get
            {
                try { return typeof(DiagnosticLog).Assembly.GetName().Version.ToString(3); }
                catch { return "?"; }
            }
        }

        public static string FilePath
        {
            get
            {
                string overridePath = Environment.GetEnvironmentVariable("FRAMEBAR_LOG");
                if (!string.IsNullOrEmpty(overridePath)) return overridePath;
                try
                {
                    string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
                    return Path.Combine(Path.Combine(root, "FrameBar"), Path.Combine("logs", "framebar.log"));
                }
                catch { return ""; }
            }
        }

        public static void Info(string message) { Write("INFO", message); }
        public static void Warn(string message) { Write("WARN", message); }
        public static void Error(string message) { Write("ERROR", message); }

        private static void Write(string level, string message)
        {
            string path = FilePath;
            if (string.IsNullOrEmpty(path)) return;
            string text;
            try
            {
                string msg = (message ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
                text = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "] [" + level + "] " +
                    msg.Replace("\n", "\n    ") + Environment.NewLine;
            }
            catch { return; }

            lock (Gate)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    Rotate(path);
                    File.AppendAllText(path, text, new UTF8Encoding(false));
                }
                catch
                {
                    // Diagnostics must never break the overlay.
                }
            }
        }

        private static void Rotate(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length < MaxBytes) return;
                string old = path + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(path, old);
            }
            catch
            {
                // Keep appending when an old log is locked by a viewer.
            }
        }
    }
}
