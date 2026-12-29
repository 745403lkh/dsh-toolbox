using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using DshExternalTools;

namespace WpfShell
{
    public static class WebHost
    {
        private static Process host;
        private static readonly Queue<string> lines = new();
        private static string url;
        public static bool Running => host != null && !host.HasExited;
        internal static object ManagedInstance => Running ? host : null;
        public static string Address { get { lock (lines) return Running ? url : null; } }
        public static string Output { get { lock (lines) return string.Join(Environment.NewLine, lines); } }

        public static string LocalUrl(string line)
        {
            var match = Regex.Match(line, @"https?://(?:127\.0\.0\.1|localhost|\[::1\]):\d{1,5}(?=[/\s]|$)[^\s\x1b]*", RegexOptions.IgnoreCase);
            return Uri.TryCreate(match.Value, UriKind.Absolute, out var uri) && uri.IsLoopback && uri.Port > 0 &&
                uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0 ? uri.AbsoluteUri : null;
        }

        public static void Start()
        {
            if (Running || !DshEnvironment.WebAvailable) return;
            var info = new ProcessStartInfo(DshEnvironment.Executable) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
            info.ArgumentList.Add(DshEnvironment.CliBinPath);
            info.ArgumentList.Add("web");
            info.ArgumentList.Add("--port");
            info.ArgumentList.Add("0");
            info.Environment["ELECTRON_RUN_AS_NODE"] = "1";
            info.Environment["DSH_HOME"] = DshEnvironment.HomeDir;
            info.Environment["DSH_INSTALL_DIR"] = DshEnvironment.InstallDir;
            var next = new Process { StartInfo = info };
            void Capture(object sender, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                lock (lines)
                {
                    if (host != next) return;
                    var text = e.Data.Length > 2048 ? e.Data[..2048] : e.Data;
                    url ??= LocalUrl(text);
                    lines.Enqueue(DiagnosticPrivacy.Redact(text));
                    if (lines.Count > 150) lines.Dequeue();
                }
            }
            next.OutputDataReceived += Capture;
            next.ErrorDataReceived += Capture;
            if (!next.Start()) { next.Dispose(); return; }
            host?.Dispose();
            lock (lines) { host = next; lines.Clear(); url = null; }
            next.BeginOutputReadLine();
            next.BeginErrorReadLine();
        }

        public static void Stop()
        {
            if (Running) host.Kill();
        }
    }
}
