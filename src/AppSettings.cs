using System;
using System.Globalization;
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

        /// <summary>
        /// Reads one registry value without letting a bad type or bad text
        /// abort the rest of the settings. Strings are accepted when they hold
        /// a number (or a boolean for switches), QWord values are bounded to
        /// Int32 before clamping. A missing or malformed value simply behaves
        /// as if that one value were absent.
        /// </summary>
        private static bool TryReadInt32(Func<string, object> read, string name, out int value)
        {
            value = 0;
            try
            {
                object raw = read(name);
                if (raw == null) return false;
                if (raw is int)
                {
                    value = (int)raw;
                    return true;
                }
                if (raw is long)
                {
                    long wide = (long)raw;
                    value = wide > int.MaxValue ? int.MaxValue : (wide < int.MinValue ? int.MinValue : (int)wide);
                    return true;
                }
                if (raw is short || raw is ushort || raw is byte || raw is sbyte)
                {
                    value = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
                    return true;
                }
                string text = raw as string;
                if (text == null) return false;
                text = text.Trim();
                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                    return true;
                bool flag;
                if (bool.TryParse(text, out flag))
                {
                    value = flag ? 1 : 0;
                    return true;
                }
                value = 0;
                return false;
            }
            catch
            {
                value = 0;
                return false;
            }
        }

        private static int ReadInt(Func<string, object> read, string name, int fallback)
        {
            int value;
            return TryReadInt32(read, name, out value) ? value : fallback;
        }

        private static bool ReadFlag(Func<string, object> read, string name, bool fallback)
        {
            int value;
            return TryReadInt32(read, name, out value) ? value != 0 : fallback;
        }

        private static string ReadTheme(Func<string, object> read, string name, string fallback)
        {
            try
            {
                object raw = read(name);
                string text = raw as string;
                if (text == null) return fallback;
                return ThemeCatalog.NormalizeId(text, fallback);
            }
            catch
            {
                return fallback;
            }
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
                    ReadStoredValues(s, delegate(string name)
                    {
                        return key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    });
                }
            }
            catch { }
            return s;
        }

        /// <summary>
        /// Same parsing path as the registry loader, fed by an in-memory
        /// reader. This keeps malformed-value coverage independent of registry
        /// permissions in restricted test environments.
        /// </summary>
        internal static AppSettings LoadFromReader(Func<string, object> read, string keyPath)
        {
            var s = new AppSettings(keyPath);
            try { ReadStoredValues(s, read); }
            catch { }
            return s;
        }

        private static void ReadStoredValues(AppSettings s, Func<string, object> read)
        {
            s.AutoMini = ReadFlag(read, "AutoMini", true);
            s.GameOnly = ReadFlag(read, "GameOnly", true);
            s.TipShown = ReadFlag(read, "TipShown", false);
            s.Opacity = Clamp(ReadInt(read, "Opacity", DefaultOpacity), MinOpacity, MaxOpacity);
            s.CompactHeight = Clamp(ReadInt(read, "CompactHeight", DefaultCompactHeight),
                MinCompactHeight, MaxCompactHeight);
            s.ShowFps = ReadFlag(read, "ShowFps", true);
            s.ShowFpsSparkline = ReadFlag(read, "ShowFpsSparkline", true);
            s.ShowFrameTime = ReadFlag(read, "ShowFrameTime", false);
            s.ShowLow = ReadFlag(read, "ShowLow", true);
            s.ShowCpu = ReadFlag(read, "ShowCpu", true);
            s.ShowGpu = ReadFlag(read, "ShowGpu", true);
            s.ShowRam = ReadFlag(read, "ShowRam", false);
            s.ShowTime = ReadFlag(read, "ShowTime", true);
            s.ShowNetwork = ReadFlag(read, "ShowNetwork", true);
            s.ShowSeconds = ReadFlag(read, "ShowSeconds", false);
            s.Use24Hour = ReadFlag(read, "Use24Hour", true);
            s.NetIntervalMs = Clamp(ReadInt(read, "NetIntervalMs", DefaultNetIntervalMs),
                MinNetIntervalMs, MaxNetIntervalMs);
            s.Theme = ReadTheme(read, "Theme", ThemeCatalog.DefaultId);
            int x, y;
            if (TryReadInt32(read, "X", out x) && TryReadInt32(read, "Y", out y))
            {
                s.X = x;
                s.Y = y;
            }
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
