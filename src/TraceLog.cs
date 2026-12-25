using System;
using System.IO;

namespace FrameBar
{
    /// <summary>Opt-in diagnostics used while developing the overlay.</summary>
    internal static class TraceLog
    {
        private static readonly string FilePath = Environment.GetEnvironmentVariable("FRAMEBAR_TRACE");
        public static readonly bool Enabled = !string.IsNullOrEmpty(FilePath);
        public static void Write(string message)
        {
            if (!Enabled) return;
            try { File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine); }
            catch { }
        }
    }
}
