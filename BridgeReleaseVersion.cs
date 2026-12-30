using System;
using System.Text.RegularExpressions;

namespace WpfShell
{
    // Only toolbox stable, preview and RC versions are eligible for automatic replacement.
    internal static class BridgeReleaseVersion
    {
        internal static bool TryParse(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
            var match = Regex.Match(text, @"\A((?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))(?:-(preview|rc)\.([1-9][0-9]*))?\z");
            if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var core)) return false;
            // Separate numeric ranges preserve preview < RC < stable for each core.
            const int rcOffset = int.MaxValue / 2;
            int rank = int.MaxValue;
            if (match.Groups[2].Success)
            {
                if (!int.TryParse(match.Groups[3].Value, out int number) || number > rcOffset) return false;
                rank = match.Groups[2].Value == "rc" ? rcOffset + number : number;
            }
            version = new Version(core.Major, core.Minor, core.Build, rank);
            return true;
        }
    }
}
