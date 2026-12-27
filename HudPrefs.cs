using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace WpfShell
{
    /// <summary>Shared HUD preferences: written by the settings window and by the HUD itself.</summary>
    public class HudPrefs
    {
        public double? Left { get; set; }
        public double? Top { get; set; }
        public double Width { get; set; } = 520;
        public double Height { get; set; } = 250;
        public double Opacity { get; set; } = 0.88;
        public double FontSize { get; set; } = 12;
        public bool ClickThrough { get; set; }
        public bool Notify { get; set; } = true;
        public DateTimeOffset? QuietUntil { get; set; }
        public bool QuietNight { get; set; }
        public List<string> MutedSessions { get; set; } = new List<string>();

        public bool NotifyCompletion(string session, DateTimeOffset localTime) =>
            Notify && !(QuietUntil > localTime) && !(QuietNight && (localTime.Hour >= 22 || localTime.Hour < 8))
            && MutedSessions?.Contains(session) != true;
        // 0 = concise (chat only), 1 = standard (+ thinking, tool names), 2 = detailed (+ arguments, results)
        public int Detail { get; set; } = 2;
        public Dictionary<string, HotkeySpec> Hotkeys { get; set; } = new Dictionary<string, HotkeySpec>();
        public string TextColor { get; set; } = "#E5E7EB";
        public string BackgroundColor { get; set; } = "#111827";
        // 0..100: how strongly the text colour is applied (lower blends toward the background)
        public int TextDepth { get; set; } = 100;
        public bool TransparentBackground { get; set; }
        // Task-tree top area: progress bar and tree can be shown independently; the tree can collapse to the active step.
        public bool ShowProgress { get; set; } = true;
        public bool ShowTaskTree { get; set; } = true;
        public bool TaskTreeCollapsed { get; set; }
        // Per-part HUD colours (#RRGGBB). Missing or empty = automatic (the old derived colours).
        public Dictionary<string, string> PartColors { get; set; } = new Dictionary<string, string>();
        // HUD composer: default Enter = steer (插话) instead of queue.
        public bool SteerByDefault { get; set; }
        // HUD follows whichever session DSH is currently active in, even after a manual pick.
        public bool FollowDshSession { get; set; }
        // Alternating row background in the conversation list.
        public bool ZebraStripes { get; set; } = true;
        // Collapse tool arguments and results to the tool name only.
        public bool CollapseTools { get; set; }

        public static string FilePath
        {
            get { return Path.Combine(BridgeClient.StateDirectory, "hud.json"); }
        }

        public static HudPrefs Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    HudPrefs prefs = JsonSerializer.Deserialize<HudPrefs>(File.ReadAllText(FilePath, Encoding.UTF8));
                    if (prefs != null) return prefs;
                }
            }
            catch { }
            return new HudPrefs();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(BridgeClient.StateDirectory);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this), new UTF8Encoding(false));
                Saved?.Invoke();
            }
            catch { }
        }

        /// <summary>Raised after a save so an open HUD applies opacity/font/notify/click-through at once.</summary>
        public static event Action Saved;
    }
}
