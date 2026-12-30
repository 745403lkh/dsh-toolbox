using System;
using System.Text.RegularExpressions;

namespace WpfShell
{
    // Only toolbox stable and RC versions are eligible for automatic replacement.
    internal static class BridgeReleaseVersion
    {
        internal static bool TryParse(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
            var match = Regex.Match(text, @"\A((?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))(?:-rc\.([1-9][0-9]*))?\z");
            if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var core)) return false;
            // Stable sorts above every RC of the same core version.
            int rank = int.MaxValue;
            if (match.Groups[2].Success && (!int.TryParse(match.Groups[2].Value, out rank) || rank == int.MaxValue))
                return false;
            version = new Version(core.Major, core.Minor, core.Build, rank);
            return true;
        }
    }
}
