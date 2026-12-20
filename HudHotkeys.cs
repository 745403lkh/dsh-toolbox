using System;
using System.Collections.Generic;

namespace WpfShell
{
    public class HotkeySpec
    {
        public int Mods { get; set; }
        public int Key { get; set; }
    }

    public class HotkeyInfo
    {
        public string Id;
        public string Label;
        public int DefaultMods;
        public int DefaultKey;
    }

    /// <summary>Every HUD hotkey, its default combo and display helpers.</summary>
    public static class HudHotkeys
    {
        public const int MOD_ALT = 0x1;
        public const int MOD_CONTROL = 0x2;
        public const int MOD_SHIFT = 0x4;
        public const int MOD_WIN = 0x8;

        public static readonly HotkeyInfo[] All = new HotkeyInfo[]
        {
            new HotkeyInfo { Id = "toggle", Label = "显示 / 隐藏悬浮窗", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0x48 },
            new HotkeyInfo { Id = "fullscreen", Label = "全屏 / 还原", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0x46 },
            new HotkeyInfo { Id = "through", Label = "切换点击穿透", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0x54 },
            new HotkeyInfo { Id = "session", Label = "切换会话", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0x53 },
            new HotkeyInfo { Id = "fontUp", Label = "字号放大", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0xBB },
            new HotkeyInfo { Id = "fontDown", Label = "字号缩小", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0xBD },
            new HotkeyInfo { Id = "opacityUp", Label = "更不透明", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0xDD },
            new HotkeyInfo { Id = "opacityDown", Label = "更透明", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0xDB },
            new HotkeyInfo { Id = "collapse", Label = "折叠 / 展开任务树", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0x4B },
            new HotkeyInfo { Id = "input", Label = "聚焦悬浮窗输入框（纯键盘输入）", DefaultMods = MOD_CONTROL | MOD_ALT, DefaultKey = 0x49 },
        };

        public static readonly (string text, int mods)[] ModifierOptions = new (string, int)[]
        {
            ("Ctrl + Alt", MOD_CONTROL | MOD_ALT),
            ("Ctrl + Shift", MOD_CONTROL | MOD_SHIFT),
            ("Alt + Shift", MOD_ALT | MOD_SHIFT),
            ("Ctrl + Alt + Shift", MOD_CONTROL | MOD_ALT | MOD_SHIFT),
            ("Ctrl + Alt + Win", MOD_CONTROL | MOD_ALT | MOD_WIN),
            ("Ctrl + Shift + Win", MOD_CONTROL | MOD_SHIFT | MOD_WIN),
            ("Alt + Shift + Win", MOD_ALT | MOD_SHIFT | MOD_WIN),
        };

        public static readonly int[] KeyCodes = BuildKeys();

        private static int[] BuildKeys()
        {
            List<int> list = new List<int>();
            for (int c = 0x41; c <= 0x5A; c++) list.Add(c);
            for (int c = 0x30; c <= 0x39; c++) list.Add(c);
            for (int c = 0x70; c <= 0x7B; c++) list.Add(c);
            list.AddRange(new int[] { 0xBB, 0xBD, 0xDB, 0xDD, 0xBA, 0xDE, 0xBC, 0xBE, 0xBF, 0x20, 0x21, 0x22, 0x23, 0x24, 0x2D, 0x2E });
            return list.ToArray();
        }

        public static HotkeySpec Resolve(HudPrefs prefs, HotkeyInfo info)
        {
            HotkeySpec spec = null;
            if (prefs != null && prefs.Hotkeys != null)
            {
                prefs.Hotkeys.TryGetValue(info.Id, out spec);
            }
            if (spec == null || spec.Key <= 0) spec = new HotkeySpec { Mods = info.DefaultMods, Key = info.DefaultKey };
            if (spec.Mods == 0) spec.Mods = info.DefaultMods;
            return spec;
        }

        public static void Set(HudPrefs prefs, string id, int mods, int key)
        {
            if (prefs.Hotkeys == null) prefs.Hotkeys = new Dictionary<string, HotkeySpec>();
            prefs.Hotkeys[id] = new HotkeySpec { Mods = mods, Key = key };
        }

        public static string KeyName(int key)
        {
            if (key >= 0x30 && key <= 0x39) return ((char)key).ToString();
            if (key >= 0x41 && key <= 0x5A) return ((char)key).ToString();
            if (key >= 0x70 && key <= 0x7B) return "F" + (key - 0x70 + 1);
            switch (key)
            {
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0xBB: return "=";
                case 0xBD: return "-";
                case 0xBA: return ";";
                case 0xBC: return ",";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xDB: return "[";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            return "0x" + key.ToString("X2");
        }

        /// <summary>[Ctrl+Alt+H] style description.</summary>
        public static string Describe(int mods, int key)
        {
            List<string> parts = new List<string>();
            if ((mods & MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mods & MOD_ALT) != 0) parts.Add("Alt");
            if ((mods & MOD_SHIFT) != 0) parts.Add("Shift");
            if ((mods & MOD_WIN) != 0) parts.Add("Win");
            parts.Add(KeyName(key));
            return "[" + string.Join("+", parts) + "]";
        }

        public static string DescribeCurrent(HudPrefs prefs, string id)
        {
            foreach (HotkeyInfo info in All)
            {
                if (info.Id == id)
                {
                    HotkeySpec spec = Resolve(prefs, info);
                    return Describe(spec.Mods, spec.Key);
                }
            }
            return "";
        }
    }
}
