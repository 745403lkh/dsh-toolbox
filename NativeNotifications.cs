using System;
using System.IO;
using System.Windows;
using CommunityToolkit.WinUI.Notifications;

namespace WpfShell
{
    /// <summary>
    /// Windows native toast notifications (WinRT) with the toolbox's own icon.
    /// Uses CommunityToolkit's ToastNotificationManagerCompat so an unpackaged desktop app works.
    /// </summary>
    public static class NativeNotifications
    {
        private static bool initialized;

        /// <summary>Diagnostics for toast display: %LOCALAPPDATA%\dsh-toolbox\notify.log</summary>
        public static void Log(string line)
        {
            try
            {
                string dir = BridgeClient.StateDirectory;
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "notify.log"), DateTime.Now.ToString("HH:mm:ss") + " " + line + "\n");
            }
            catch { }
        }

        /// <summary>(approvalId, outcome) raised when the user clicks 查看并确认 / 拒绝 on an approval toast.</summary>
        public static event Action<string, string> ApprovalChoice;

        public static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            try
            {
                ToastNotificationManagerCompat.OnActivated += delegate (ToastNotificationActivatedEventArgsCompat args)
                {
                    try { OnToastActivated(args.Argument ?? ""); } catch { }
                };
                Log("toast: initialized (OnActivated hooked)");
            }
            catch (Exception error) { Log("toast init error: " + error.Message); }
        }

        private static string Decode(string value)
        {
            try { return Uri.UnescapeDataString(value.Replace('+', ' ')); } catch { return value; }
        }

        private static void OnToastActivated(string argument)
        {
            Log("toast activated arg=" + argument);
            string action = "";
            string id = "";
            // ToastArguments uses ';' between pairs (older builds used '&'): accept both.
            foreach (string part in argument.Split(new char[] { '&', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string key = Decode(part.Substring(0, eq));
                string val = Decode(part.Substring(eq + 1));
                if (key == "action") action = val;
                else if (key == "id") id = val;
            }
            if ((action == "allow" || action == "deny") && !string.IsNullOrEmpty(id))
            {
                Action<string, string> handler = ApprovalChoice;
                if (handler != null) handler(id, action == "allow" ? "allowed-once" : "rejected");
                return;
            }
            if (action == "open" || argument.Length == 0) HudLauncher.FocusDsh();
        }

        private static string IconPath()
        {
            try
            {
                string dir = BridgeClient.StateDirectory;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "toast-icon.png");
                if (!File.Exists(path))
                {
                    System.Windows.Resources.StreamResourceInfo info = Application.GetResourceStream(new Uri("app-256.png", UriKind.Relative));
                    if (info != null && info.Stream != null)
                    {
                        using (Stream input = info.Stream)
                        using (FileStream output = File.Create(path))
                        {
                            input.CopyTo(output);
                        }
                    }
                }
                return File.Exists(path) ? path : null;
            }
            catch { return null; }
        }

        /// <summary>Shows a native Windows toast: title, message and the app icon on the left.</summary>
        public static void Show(string title, string message, bool taskNotification = true)
        {
            try
            {
                Initialize();
                Log("toast Show: " + title);
                ToastContentBuilder builder = new ToastContentBuilder();
                if (taskNotification)
                {
                    builder.AddArgument("action", "open");
                    builder.AddAudio(new Uri("ms-winsoundevent:Notification.Default"));
                    HudLauncher.FlashDsh();
                }
                builder.AddText(title);
                if (!string.IsNullOrEmpty(message)) builder.AddText(message);
                string icon = IconPath();
                if (!string.IsNullOrEmpty(icon))
                {
                    try { builder.AddAppLogoOverride(new Uri(icon), ToastGenericAppLogoCrop.Circle); } catch { }
                }
                builder.Show();
            }
            catch (Exception error) { Log("toast Show error: " + error.Message); }
        }

        private static string TagFor(string approvalId)
        {
            string tag = "ap" + (approvalId ?? "");
            if (tag.Length > 16) tag = tag.Substring(0, 16);
            return tag;
        }

        private static ToastContentBuilder BuildApproval(string approvalId, string toolName, string reason, long expiresAt, string sessionName)
        {
            ToastContentBuilder builder = new ToastContentBuilder();
            builder.AddAudio(new Uri("ms-winsoundevent:Notification.IM"));
            builder.AddArgument("action", "open");
            builder.AddArgument("id", approvalId ?? "");
            string tool = string.IsNullOrEmpty(toolName) ? "操作" : toolName;
            string detail = reason ?? "";
            if (detail.Length > 90) detail = detail.Substring(0, 90) + "…";
            string countdown = "";
            if (expiresAt > 0)
            {
                double remain = (expiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000.0;
                if (remain > 0) countdown = Math.Ceiling(remain).ToString("0") + " 秒内未处理将交回 DSH 窗口";
            }
            string name = (sessionName ?? "").Trim();
            if (name.Length > 30) name = name.Substring(0, 30) + "…";
            // Line 1: where it needs approval (session title when known). Line 2: what + why + countdown.
            builder.AddText(string.IsNullOrEmpty(name) ? "需要授权：" + tool : "需要授权 · " + name);
            string second = string.IsNullOrEmpty(name) ? detail : tool + (detail.Length > 0 ? " · " + detail : "");
            if (countdown.Length > 0) second = second.Length > 0 ? second + " · " + countdown : countdown;
            // The toolkit allows only a small number of text lines per toast: keep it at two.
            if (second.Length > 0) builder.AddText(second);
            string id = approvalId ?? "";
            builder.AddButton(new ToastButton("查看并确认", "action=allow;id=" + Uri.EscapeDataString(id)));
            builder.AddButton(new ToastButton("拒绝", "action=deny;id=" + Uri.EscapeDataString(id)));
            builder.AddButton(new ToastButton("打开 DSH", "action=open"));
            return builder;
        }

        /// <summary>Shows the native approval toast with 查看并确认 / 拒绝 buttons; sessionName is the conversation title when known.</summary>
        public static void ShowApproval(string approvalId, string toolName, string reason, long expiresAt, string sessionName = null)
        {
            try
            {
                Initialize();
                Log("toast ShowApproval: " + approvalId + " tool=" + toolName + " session=" + (sessionName ?? ""));
                HudLauncher.FlashDsh();
                var builder = BuildApproval(approvalId, toolName, reason, expiresAt, sessionName);
                string icon = IconPath();
                if (!string.IsNullOrEmpty(icon))
                {
                    try { builder.AddAppLogoOverride(new Uri(icon), ToastGenericAppLogoCrop.Circle); } catch { }
                }
                string tag = TagFor(approvalId);
                builder.Show(delegate (Windows.UI.Notifications.ToastNotification toast)
                {
                    toast.Tag = tag;
                    toast.Group = "approval";
                });
            }
            catch (Exception error) { Log("toast ShowApproval error: " + error.Message); }
        }

        /// <summary>Removes an approval toast from the screen / notification center.</summary>
        public static void DismissApproval(string approvalId)
        {
            try { ToastNotificationManagerCompat.History.Remove(TagFor(approvalId ?? ""), "approval"); } catch { }
        }
    }
}
