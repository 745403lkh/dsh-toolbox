using System;
using System.Globalization;
using System.Windows.Media;

namespace WpfShell
{
    /// <summary>Colour helpers for the HUD personalisation options.</summary>
    public static class HudColors
    {
        public const string DefaultText = "#E5E7EB";
        public const string DefaultBackground = "#111827";

        public static Color Parse(string hex, Color fallback)
        {
            Color? parsed = TryParse(hex);
            return parsed ?? fallback;
        }

        public static Color? TryParse(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return null;
            string value = hex.Trim();
            if (value.StartsWith("#", StringComparison.Ordinal)) value = value.Substring(1);
            if (value.Length == 3) value = "" + value[0] + value[0] + value[1] + value[1] + value[2] + value[2];
            if (value.Length != 6) return null;
            int rgb;
            if (!int.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) return null;
            return Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
        }

        /// <summary>Normalises user input to "#RRGGBB", or returns null when it is not a colour.</summary>
        public static string Normalize(string hex)
        {
            Color? parsed = TryParse(hex);
            if (!parsed.HasValue) return null;
            return ToHex(parsed.Value);
        }

        public static string ToHex(Color c)
        {
            return "#" + c.R.ToString("X2", CultureInfo.InvariantCulture) + c.G.ToString("X2", CultureInfo.InvariantCulture) + c.B.ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>Blends the text colour toward the background: 100 = full text colour, 0 = background.</summary>
        public static Color Mix(Color text, Color background, int depthPercent)
        {
            double w = Math.Max(0, Math.Min(100, depthPercent)) / 100.0;
            return Color.FromRgb(
                (byte)Math.Round(text.R * w + background.R * (1 - w)),
                (byte)Math.Round(text.G * w + background.G * (1 - w)),
                (byte)Math.Round(text.B * w + background.B * (1 - w)));
        }

        public static bool IsDark(Color c)
        {
            double luminance = (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;
            return luminance < 0.5;
        }

        /// <summary>Near-white chrome text on dark backgrounds, near-black on light ones.</summary>
        public static Color ReadableOn(Color background)
        {
            return IsDark(background) ? Color.FromRgb(243, 244, 246) : Color.FromRgb(17, 24, 39);
        }

        /// <summary>Default conversation text colour for a row kind when no per-part override is set.</summary>
        public static Color ConversationColor(string key, Color background, Color textColor, int textDepth)
        {
            bool dark = IsDark(background);
            Color baseText = Mix(textColor, background, textDepth);
            switch (key)
            {
                case "user": return dark ? Color.FromRgb(147, 197, 253) : Color.FromRgb(29, 78, 216);
                case "think": return Mix(baseText, background, 62);
                case "tool": return dark ? Color.FromRgb(252, 211, 77) : Color.FromRgb(180, 83, 9);
                default: return baseText;
            }
        }

        /// <summary>Faint overlay used for alternate conversation rows on dark and light backgrounds.</summary>
        public static Color StripeColor(Color background)
        {
            Color on = ReadableOn(background);
            return Color.FromArgb(18, on.R, on.G, on.B);
        }
    }

    public sealed class HudColorPart
    {
        public string Key;
        public string Zh;
        public string En;
    }

    /// <summary>The individually colourable HUD parts shown in the HUD settings page.</summary>
    public static class HudColorParts
    {
        public static readonly HudColorPart[] All = new[]
        {
            new HudColorPart { Key = "title", Zh = "标题文字", En = "Title text" },
            new HudColorPart { Key = "status", Zh = "状态文字", En = "Status text" },
            new HudColorPart { Key = "session", Zh = "会话名", En = "Session name" },
            new HudColorPart { Key = "hint", Zh = "底部提示文字", En = "Hint text" },
            new HudColorPart { Key = "button", Zh = "按钮文字", En = "Button text" },
            new HudColorPart { Key = "inputBg", Zh = "输入框背景", En = "Input background" },
            new HudColorPart { Key = "inputText", Zh = "输入框文字", En = "Input text" },
            new HudColorPart { Key = "inputBorder", Zh = "输入框边框", En = "Input border" },
            new HudColorPart { Key = "progress", Zh = "进度条", En = "Progress bar" },
            new HudColorPart { Key = "tree", Zh = "任务树文字", En = "Task tree text" },
            new HudColorPart { Key = "border", Zh = "窗口边框", En = "Window border" },
            new HudColorPart { Key = "user", Zh = "我发送的内容", En = "My messages" },
            new HudColorPart { Key = "think", Zh = "思考内容", En = "Thinking" },
            new HudColorPart { Key = "tool", Zh = "工具调用", En = "Tool calls" },
            new HudColorPart { Key = "ai", Zh = "AI 输出", En = "AI output" }
        };

        public static string Override(HudPrefs prefs, string key)
        {
            if (prefs == null || prefs.PartColors == null) return null;
            string value;
            if (prefs.PartColors.TryGetValue(key, out value) && HudColors.TryParse(value).HasValue)
                return HudColors.Normalize(value);
            return null;
        }
    }
}
