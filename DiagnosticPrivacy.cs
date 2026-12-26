using System;
using System.Text.RegularExpressions;

namespace WpfShell
{
    public static class DiagnosticPrivacy
    {
        private static readonly Regex Secret = new Regex(
            @"(?im)\b(?:authorization|cookie|password|passwd|secret|(?:access[_-]?|refresh[_-]?)?token|(?:x[_-]?)?api[_-]?key)[""']?\s*[:=][^\r\n]*|\bBearer\s+\S+|\bsk-[\w-]{8,}|(?<=://)[^/\s@]+@",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        public static string Redact(string text)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
                text = text.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase)
                    .Replace(home.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            return Secret.Replace(text, "[REDACTED]");
        }
    }
}
