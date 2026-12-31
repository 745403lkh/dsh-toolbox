using System;
using System.Text.RegularExpressions;

namespace WpfShell
{
    // Stable, RC and legacy SemVer previews keep SemVer. Technical previews use bare previewN
    // because the core version of the next release is deliberately undecided.
    internal static class BridgeReleaseVersion
    {
        private static readonly Regex SemVer = new Regex(
            @"\A((?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))(?:-(preview|rc)\.([1-9][0-9]*))?\z",
            RegexOptions.CultureInvariant);
        private static readonly Regex TechnicalPreview = new Regex(@"\Apreview([1-9][0-9]*)(?:-?fix([1-9][0-9]*))?(?:-?beta([1-9][0-9]*))?\z", RegexOptions.CultureInvariant);

        internal static bool TryParse(string text, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
            var match = SemVer.Match(text);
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

        private static bool TryParseTechnicalPreview(string text, out (int Preview, int Fix, int Beta) key)
        {
            key = default;
            if (string.IsNullOrEmpty(text) || text.Length > 64) return false;
            var match = TechnicalPreview.Match(text);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, out int preview) || preview <= 0) return false;
            int fix = 0;
            if (match.Groups[2].Success && (!int.TryParse(match.Groups[2].Value, out fix) || fix <= 0)) return false;
            int beta = 0;
            if (match.Groups[3].Success && (!int.TryParse(match.Groups[3].Value, out beta) || beta <= 0)) return false;
            key = (preview, fix, beta);
            return true;
        }

        internal static bool IsValid(string text) =>
            TryParseTechnicalPreview(text, out _) || TryParse(text, out _);

        /// <summary>
        /// True when an existing bridge may be replaced by the bundled bridge (equality included).
        /// Technical previews order among themselves by preview number then optional fix number
        /// (preview1 < preview1fix1 < preview2); a technical preview and a SemVer
        /// stable/RC/legacy preview may replace each other because the next core version is unknown.
        /// Unknown versions never qualify.
        /// </summary>
        internal static bool CanReplace(string existing, string bundled)
        {
            bool existingPreview = TryParseTechnicalPreview(existing, out var existingKey);
            bool bundledPreview = TryParseTechnicalPreview(bundled, out var bundledKey);
            bool existingSemVer = TryParse(existing, out var existingVersion);
            bool bundledSemVer = TryParse(bundled, out var bundledVersion);
            if (existingPreview && bundledPreview) return existingKey.CompareTo(bundledKey) <= 0;
            if (!existingPreview && !bundledPreview && existingSemVer && bundledSemVer) return existingVersion <= bundledVersion;
            return (existingPreview && bundledSemVer) || (existingSemVer && bundledPreview);
        }

        internal static bool IsSame(string existing, string bundled) =>
            !string.IsNullOrEmpty(existing) && string.Equals(existing, bundled, StringComparison.Ordinal);
    }
}
