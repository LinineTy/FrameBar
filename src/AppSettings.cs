using System;
using Microsoft.Win32;

namespace FrameBar
{
    internal sealed class AppSettings
    {
        private const string KeyPath = "Software\\FrameBar";
        private readonly string _keyPath;
        public const int MinOpacity = 20;
        public const int MaxOpacity = 100;
        public const int DefaultOpacity = 82;
        public const int MinCompactHeight = 24;
        public const int MaxCompactHeight = 44;
        public const int DefaultCompactHeight = 30;
        public const int MinNetIntervalMs = 500;
        public const int MaxNetIntervalMs = 10000;
        public const int DefaultNetIntervalMs = 1000;

        public bool AutoMini = true;
        public bool GameOnly = true;
        public bool TipShown;
        public int Opacity = DefaultOpacity;
        public int CompactHeight = DefaultCompactHeight;
        public bool ShowFps = true;
        public bool ShowFpsSparkline = true;
        public bool ShowFrameTime;
        public bool ShowLow = true;
        public bool ShowCpu = true;
        public bool ShowGpu = true;
        public bool ShowRam;
        public bool ShowTime = true;
        public bool ShowNetwork = true;
        public bool ShowSeconds;
        public bool Use24Hour = true;
        public int NetIntervalMs = DefaultNetIntervalMs;
        public string Theme = ThemeCatalog.DefaultId;
        public int X = int.MinValue;
        public int Y = int.MinValue;

        internal AppSettings()
            : this(KeyPath)
        {
        }

        /// <summary>The path is injectable so persistence tests never touch user settings.</summary>
        internal AppSettings(string keyPath)
        {
            _keyPath = keyPath;
        }

        public bool HasPosition
        {
            get { return X != int.MinValue && Y != int.MinValue; }
        }

        public AppSettings Clone()
        {
            return (AppSettings)MemberwiseClone();
        }

        public bool HasCompactField
        {
            get { return ShowFps || ShowFrameTime || ShowLow || ShowCpu || ShowGpu || ShowRam || ShowTime || ShowNetwork; }
        }

        private static bool ReadFlag(RegistryKey key, string name, bool fallback)
        {
            return Convert.ToInt32(key.GetValue(name, fallback ? 1 : 0)) != 0;
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }

        public static AppSettings Load()
        {
            return Load(KeyPath);
        }

        internal static AppSettings Load(string keyPath)
        {
            var s = new AppSettings(keyPath);
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(keyPath, false))
                {
                    if (key == null) return s;
                    s.AutoMini = Convert.ToInt32(key.GetValue("AutoMini", 1)) != 0;
                    s.GameOnly = Convert.ToInt32(key.GetValue("GameOnly", 1)) != 0;
                    s.TipShown = Convert.ToInt32(key.GetValue("TipShown", 0)) != 0;
                    s.Opacity = Clamp(Convert.ToInt32(key.GetValue("Opacity", DefaultOpacity)),
                        MinOpacity, MaxOpacity);
                    s.CompactHeight = Clamp(Convert.ToInt32(key.GetValue("CompactHeight", DefaultCompactHeight)),
                        MinCompactHeight, MaxCompactHeight);
                    s.ShowFps = ReadFlag(key, "ShowFps", true);
                    s.ShowFpsSparkline = ReadFlag(key, "ShowFpsSparkline", true);
                    s.ShowFrameTime = ReadFlag(key, "ShowFrameTime", false);
                    s.ShowLow = ReadFlag(key, "ShowLow", true);
                    s.ShowCpu = ReadFlag(key, "ShowCpu", true);
                    s.ShowGpu = ReadFlag(key, "ShowGpu", true);
                    s.ShowRam = ReadFlag(key, "ShowRam", false);
                    s.ShowTime = ReadFlag(key, "ShowTime", true);
                    s.ShowNetwork = ReadFlag(key, "ShowNetwork", true);
                    s.ShowSeconds = ReadFlag(key, "ShowSeconds", false);
                    s.Use24Hour = ReadFlag(key, "Use24Hour", true);
                    s.NetIntervalMs = Clamp(Convert.ToInt32(key.GetValue("NetIntervalMs", DefaultNetIntervalMs)),
                        MinNetIntervalMs, MaxNetIntervalMs);
                    s.Theme = ThemeCatalog.NormalizeId(
                        Convert.ToString(key.GetValue("Theme", ThemeCatalog.DefaultId)), ThemeCatalog.DefaultId);
                    object x = key.GetValue("X");
                    object y = key.GetValue("Y");
                    if (x != null && y != null)
                    {
                        s.X = Convert.ToInt32(x);
                        s.Y = Convert.ToInt32(y);
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(_keyPath))
                {
                    if (key == null) return;
                    key.SetValue("AutoMini", AutoMini ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("GameOnly", GameOnly ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("TipShown", TipShown ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("Opacity", Opacity, RegistryValueKind.DWord);
                    key.SetValue("CompactHeight", CompactHeight, RegistryValueKind.DWord);
                    key.SetValue("ShowFps", ShowFps ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowFpsSparkline", ShowFpsSparkline ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowFrameTime", ShowFrameTime ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowLow", ShowLow ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowCpu", ShowCpu ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowGpu", ShowGpu ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowRam", ShowRam ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowTime", ShowTime ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowNetwork", ShowNetwork ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("ShowSeconds", ShowSeconds ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("Use24Hour", Use24Hour ? 1 : 0, RegistryValueKind.DWord);
                    // Remove names from early, unreleased builds of this version.
                    key.DeleteValue("ShowCloseButton", false);
                    key.DeleteValue("ShowHideButton", false);
                    key.DeleteValue("NetHost", false);
                    key.DeleteValue("NetPort", false);
                    key.SetValue("NetIntervalMs", NetIntervalMs, RegistryValueKind.DWord);
                    key.SetValue("Theme", ThemeCatalog.NormalizeId(Theme, ThemeCatalog.DefaultId),
                        RegistryValueKind.String);
                    if (HasPosition)
                    {
                        key.SetValue("X", X, RegistryValueKind.DWord);
                        key.SetValue("Y", Y, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
        }
    }
}
