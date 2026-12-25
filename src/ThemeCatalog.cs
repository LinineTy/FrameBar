using System;
using System.Drawing;

namespace FrameBar
{
    internal enum ThemeFinish
    {
        Classic,
        Aurora,
        Blossom,
        Canopy,
        Scanlines,
        Parchment,
        Frost,
        LiquidGlass,
        FrostedGlass
    }

    /// <summary>
    /// One complete skin for the overlay. The palette drives ink, signal and
    /// status colours, while the finish controls the non-colour details such as
    /// silhouette, glow and texture. ThemePreviewControl uses the same values.
    /// </summary>
    internal sealed class ThemeDefinition
    {
        public string Id;
        public string Name;
        public string Blurb;
        public ThemeFinish Finish;
        public bool IsLight;
        public Color BackgroundTop;
        public Color BackgroundBottom;
        public Color Ink;
        public Color Dim;
        public Color Faint;
        public Color Accent;
        public Color AccentBright;
        public Color Warn;
        public Color Bad;
        public Color Good;
        public Color Secondary;
        public Color SheenColor;
        public float CompactCornerFactor;
        public float FullCornerRadius;
        public int GlowAlpha;
        public int SheenAlpha;
        public int TopLineAlpha;
        public int HairlineAlpha;
        public int BorderAlpha;
        public int ShadowAlpha;
        // Derived rather than separately maintained: the preview, settings
        // swatches and live overlay must all agree on which finishes sample
        // the desktop.
        public bool RequiresBackdrop
        {
            get { return GlassRenderer.IsGlassFinish(Finish); }
        }
    }

    internal static class ThemeCatalog
    {
        public const string DefaultId = "graphite";

        private static readonly ThemeDefinition[] Definitions =
        {
            new ThemeDefinition
            {
                Id = "graphite",
                Name = "石墨余烬",
                Blurb = "炭黑底、琥珀高光，经典暖色",
                Finish = ThemeFinish.Classic,
                BackgroundTop = Color.FromArgb(29, 29, 32),
                BackgroundBottom = Color.FromArgb(11, 11, 13),
                Ink = Color.FromArgb(243, 239, 232),
                Dim = Color.FromArgb(166, 159, 148),
                Faint = Color.FromArgb(94, 88, 79),
                Accent = Color.FromArgb(255, 198, 109),
                AccentBright = Color.FromArgb(255, 228, 178),
                Warn = Color.FromArgb(255, 198, 109),
                Bad = Color.FromArgb(255, 119, 103),
                Good = Color.FromArgb(142, 204, 165),
                Secondary = Color.FromArgb(255, 183, 137),
                SheenColor = Color.FromArgb(255, 244, 225),
                CompactCornerFactor = 0.34f,
                FullCornerRadius = 22f,
                GlowAlpha = 20,
                SheenAlpha = 18,
                TopLineAlpha = 34,
                HairlineAlpha = 22,
                BorderAlpha = 27,
                ShadowAlpha = 6
            },
            new ThemeDefinition
            {
                Id = "aurora",
                Name = "极光青岚",
                Blurb = "深海蓝底、冰青与远紫极光",
                Finish = ThemeFinish.Aurora,
                BackgroundTop = Color.FromArgb(16, 30, 55),
                BackgroundBottom = Color.FromArgb(7, 17, 31),
                Ink = Color.FromArgb(230, 248, 250),
                Dim = Color.FromArgb(147, 189, 197),
                Faint = Color.FromArgb(87, 124, 132),
                Accent = Color.FromArgb(114, 227, 242),
                AccentBright = Color.FromArgb(187, 252, 255),
                Warn = Color.FromArgb(255, 209, 132),
                Bad = Color.FromArgb(255, 137, 150),
                Good = Color.FromArgb(115, 232, 190),
                Secondary = Color.FromArgb(139, 128, 255),
                SheenColor = Color.FromArgb(216, 251, 255),
                CompactCornerFactor = 0.42f,
                FullCornerRadius = 25f,
                GlowAlpha = 27,
                SheenAlpha = 22,
                TopLineAlpha = 42,
                HairlineAlpha = 25,
                BorderAlpha = 36,
                ShadowAlpha = 7
            },
            new ThemeDefinition
            {
                Id = "sakura",
                Name = "樱雾暮色",
                Blurb = "梅子暗底、玫瑰粉与蜜桃高光",
                Finish = ThemeFinish.Blossom,
                BackgroundTop = Color.FromArgb(43, 25, 39),
                BackgroundBottom = Color.FromArgb(21, 13, 21),
                Ink = Color.FromArgb(255, 240, 238),
                Dim = Color.FromArgb(212, 165, 176),
                Faint = Color.FromArgb(142, 98, 112),
                Accent = Color.FromArgb(255, 146, 174),
                AccentBright = Color.FromArgb(255, 211, 224),
                Warn = Color.FromArgb(255, 208, 140),
                Bad = Color.FromArgb(255, 127, 153),
                Good = Color.FromArgb(151, 216, 193),
                Secondary = Color.FromArgb(255, 181, 142),
                SheenColor = Color.FromArgb(255, 228, 238),
                CompactCornerFactor = 0.50f,
                FullCornerRadius = 27f,
                GlowAlpha = 24,
                SheenAlpha = 20,
                TopLineAlpha = 38,
                HairlineAlpha = 24,
                BorderAlpha = 34,
                ShadowAlpha = 7
            },
            new ThemeDefinition
            {
                Id = "canopy",
                Name = "松间晴岚",
                Blurb = "冷杉绿底、叶脉黄绿与松石绿",
                Finish = ThemeFinish.Canopy,
                BackgroundTop = Color.FromArgb(23, 43, 36),
                BackgroundBottom = Color.FromArgb(8, 24, 18),
                Ink = Color.FromArgb(235, 246, 232),
                Dim = Color.FromArgb(165, 197, 173),
                Faint = Color.FromArgb(104, 133, 116),
                Accent = Color.FromArgb(214, 232, 121),
                AccentBright = Color.FromArgb(242, 255, 190),
                Warn = Color.FromArgb(255, 209, 130),
                Bad = Color.FromArgb(255, 144, 125),
                Good = Color.FromArgb(123, 223, 192),
                Secondary = Color.FromArgb(164, 212, 122),
                SheenColor = Color.FromArgb(242, 255, 216),
                CompactCornerFactor = 0.28f,
                FullCornerRadius = 17f,
                GlowAlpha = 21,
                SheenAlpha = 15,
                TopLineAlpha = 32,
                HairlineAlpha = 23,
                BorderAlpha = 32,
                ShadowAlpha = 7
            },
            new ThemeDefinition
            {
                Id = "terminal",
                Name = "终端夜绿",
                Blurb = "近黑底、荧光绿与细扫描线",
                Finish = ThemeFinish.Scanlines,
                BackgroundTop = Color.FromArgb(10, 20, 15),
                BackgroundBottom = Color.FromArgb(3, 10, 6),
                Ink = Color.FromArgb(212, 255, 227),
                Dim = Color.FromArgb(127, 219, 162),
                Faint = Color.FromArgb(71, 125, 92),
                Accent = Color.FromArgb(108, 255, 159),
                AccentBright = Color.FromArgb(196, 255, 214),
                Warn = Color.FromArgb(247, 210, 120),
                Bad = Color.FromArgb(255, 128, 108),
                Good = Color.FromArgb(125, 255, 196),
                Secondary = Color.FromArgb(61, 207, 153),
                SheenColor = Color.FromArgb(182, 255, 208),
                CompactCornerFactor = 0.10f,
                FullCornerRadius = 9f,
                GlowAlpha = 15,
                SheenAlpha = 10,
                TopLineAlpha = 32,
                HairlineAlpha = 23,
                BorderAlpha = 42,
                ShadowAlpha = 7
            },
            new ThemeDefinition
            {
                Id = "paper",
                Name = "晨纸朱砂",
                Blurb = "暖米白纸感、朱砂红与墨褐字",
                Finish = ThemeFinish.Parchment,
                IsLight = true,
                BackgroundTop = Color.FromArgb(251, 245, 234),
                BackgroundBottom = Color.FromArgb(238, 225, 207),
                Ink = Color.FromArgb(48, 42, 36),
                Dim = Color.FromArgb(98, 87, 75),
                Faint = Color.FromArgb(130, 117, 102),
                Accent = Color.FromArgb(170, 64, 31),
                AccentBright = Color.FromArgb(146, 58, 33),
                Warn = Color.FromArgb(138, 82, 12),
                Bad = Color.FromArgb(164, 58, 54),
                Good = Color.FromArgb(30, 109, 80),
                Secondary = Color.FromArgb(242, 190, 126),
                SheenColor = Color.FromArgb(255, 252, 244),
                CompactCornerFactor = 0.21f,
                FullCornerRadius = 15f,
                GlowAlpha = 26,
                SheenAlpha = 82,
                TopLineAlpha = 110,
                HairlineAlpha = 28,
                BorderAlpha = 52,
                ShadowAlpha = 9
            },
            new ThemeDefinition
            {
                Id = "frost",
                Name = "雾蓝清晨",
                Blurb = "冷雾浅蓝、墨蓝字与湖光高光",
                Finish = ThemeFinish.Frost,
                IsLight = true,
                BackgroundTop = Color.FromArgb(241, 248, 255),
                BackgroundBottom = Color.FromArgb(216, 232, 245),
                Ink = Color.FromArgb(20, 43, 64),
                Dim = Color.FromArgb(65, 94, 116),
                Faint = Color.FromArgb(111, 133, 152),
                Accent = Color.FromArgb(23, 104, 151),
                AccentBright = Color.FromArgb(19, 84, 120),
                Warn = Color.FromArgb(140, 85, 19),
                Bad = Color.FromArgb(173, 65, 68),
                Good = Color.FromArgb(23, 102, 87),
                Secondary = Color.FromArgb(98, 180, 232),
                SheenColor = Color.FromArgb(252, 254, 255),
                CompactCornerFactor = 0.40f,
                FullCornerRadius = 24f,
                GlowAlpha = 32,
                SheenAlpha = 92,
                TopLineAlpha = 116,
                HairlineAlpha = 28,
                BorderAlpha = 46,
                ShadowAlpha = 9
            },
            new ThemeDefinition
            {
                Id = "liquidglass",
                Name = "液态玻璃",
                Blurb = "澄透水蓝、弧面折射与流银高光",
                Finish = ThemeFinish.LiquidGlass,
                BackgroundTop = Color.FromArgb(18, 31, 54),
                BackgroundBottom = Color.FromArgb(7, 16, 32),
                Ink = Color.FromArgb(244, 251, 255),
                Dim = Color.FromArgb(174, 201, 226),
                Faint = Color.FromArgb(116, 149, 180),
                Accent = Color.FromArgb(91, 221, 255),
                AccentBright = Color.FromArgb(208, 247, 255),
                Warn = Color.FromArgb(255, 204, 121),
                Bad = Color.FromArgb(255, 134, 144),
                Good = Color.FromArgb(117, 244, 211),
                Secondary = Color.FromArgb(124, 134, 255),
                SheenColor = Color.FromArgb(244, 251, 255),
                CompactCornerFactor = 0.50f,
                FullCornerRadius = 32f,
                GlowAlpha = 36,
                SheenAlpha = 42,
                TopLineAlpha = 185,
                HairlineAlpha = 32,
                BorderAlpha = 58,
                ShadowAlpha = 11
            },
            new ThemeDefinition
            {
                Id = "frostedglass",
                Name = "磨砂玻璃",
                Blurb = "冰雾乳白、细砂漫射与霜边高光",
                Finish = ThemeFinish.FrostedGlass,
                IsLight = true,
                BackgroundTop = Color.FromArgb(239, 246, 252),
                BackgroundBottom = Color.FromArgb(211, 227, 241),
                Ink = Color.FromArgb(11, 23, 37),
                Dim = Color.FromArgb(38, 57, 78),
                Faint = Color.FromArgb(85, 104, 124),
                Accent = Color.FromArgb(0, 96, 136),
                AccentBright = Color.FromArgb(0, 75, 112),
                Warn = Color.FromArgb(128, 74, 0),
                Bad = Color.FromArgb(155, 38, 59),
                Good = Color.FromArgb(0, 98, 77),
                Secondary = Color.FromArgb(116, 180, 220),
                SheenColor = Color.FromArgb(255, 255, 255),
                CompactCornerFactor = 0.48f,
                FullCornerRadius = 26f,
                GlowAlpha = 24,
                SheenAlpha = 96,
                TopLineAlpha = 212,
                HairlineAlpha = 42,
                BorderAlpha = 74,
                ShadowAlpha = 10
            }
        };

        internal static ThemeDefinition[] All
        {
            get { return (ThemeDefinition[])Definitions.Clone(); }
        }

        internal static ThemeDefinition Get(string id)
        {
            for (int i = 0; i < Definitions.Length; i++)
            {
                if (string.Equals(Definitions[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return Definitions[i];
            }
            return Definitions[0];
        }

        internal static bool IsKnown(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < Definitions.Length; i++)
            {
                if (string.Equals(Definitions[i].Id, id, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal static string NormalizeId(string id, string fallback)
        {
            if (IsKnown(id)) return Get(id).Id;
            if (IsKnown(fallback)) return Get(fallback).Id;
            return DefaultId;
        }

        internal static int IndexOf(string id)
        {
            for (int i = 0; i < Definitions.Length; i++)
            {
                if (string.Equals(Definitions[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }
    }
}
