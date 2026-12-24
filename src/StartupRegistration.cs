using System;
using Microsoft.Win32;

namespace FrameBar
{
    /// <summary>
    /// A per-user logon entry (the standard HKCU Run key, never a machine-wide
    /// service). The key path is injectable so tests never touch real startup.
    /// </summary>
    internal sealed class StartupRegistration
    {
        private readonly string _keyPath;
        private readonly string _valueName;

        public StartupRegistration()
            : this("Software\\Microsoft\\Windows\\CurrentVersion\\Run", "FrameBar")
        {
        }

        internal StartupRegistration(string keyPath, string valueName)
        {
            _keyPath = keyPath;
            _valueName = valueName;
        }

        public static string BuildCommand(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath)) throw new ArgumentException("exePath");
            return "\"" + exePath.Trim() + "\" --autostart";
        }

        public bool IsEnabled(string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_keyPath, false))
                {
                    if (key == null) return false;
                    string value = key.GetValue(_valueName) as string;
                    return value != null &&
                        string.Equals(value.Trim(), BuildCommand(exePath), StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        public bool HasEntry
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_keyPath, false))
                    {
                        return key != null && key.GetValue(_valueName) != null;
                    }
                }
                catch { return false; }
            }
        }

        /// <summary>Returns an empty string on success, otherwise a readable error.</summary>
        public string Set(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath))
                {
                    if (key == null) return "无法打开当前用户的启动项。";
                    if (enabled)
                        key.SetValue(_valueName, BuildCommand(exePath), RegistryValueKind.String);
                    else if (key.GetValue(_valueName) != null)
                        key.DeleteValue(_valueName, false);
                    return "";
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }
    }
}
