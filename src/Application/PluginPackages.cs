using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DshExternalTools;

namespace WpfShell
{
    internal sealed class PluginUpdateState
    {
        internal bool Checked;
        internal string LatestVersion;
        internal bool Updatable;
        internal bool? Compatible;
        internal string Range;
        internal string Error;
    }

    internal static class PluginPackages
    {
        private static readonly System.Net.Http.HttpClient NpmHttp = CreateNpmHttpClient();

        private static System.Net.Http.HttpClient CreateNpmHttpClient()
        {
            var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            try { client.DefaultRequestHeaders.UserAgent.ParseAdd("dsh-toolbox/" + Program.Version); } catch { }
            return client;
        }

        internal static bool IsNpmUpdatable(BundleInfo bundle)
        {
            if (bundle == null || bundle.Self || bundle.Builtin || bundle.Official) return false;
            string spec = bundle.DependencySpec ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(bundle.Name ?? "", @"\A(?:@[a-z0-9][a-z0-9._-]*/)?[a-z0-9][a-z0-9._-]*\z")) return false;
            return System.Text.RegularExpressions.Regex.IsMatch(spec, @"\A(?:latest|\*|[~^]?\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)\z");
        }

        // Read-only registry requests: at most four at once; results remain aligned with input.
        internal const int CheckConcurrency = 4;
        internal static async Task<PluginUpdateState[]> CheckBatchAsync(IReadOnlyList<BundleInfo> targets,
            CancellationToken token, IProgress<int> progress = null,
            Func<BundleInfo, CancellationToken, Task<PluginUpdateState>> read = null)
        {
            read ??= CheckPluginUpdateAsync;
            var results = new PluginUpdateState[targets.Count];
            int completed = 0;
            var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = CheckConcurrency };
            await Parallel.ForEachAsync(Enumerable.Range(0, targets.Count), options, async (index, stop) =>
            {
                stop.ThrowIfCancellationRequested();
                results[index] = await read(targets[index], stop).ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                progress?.Report(Interlocked.Increment(ref completed));
            }).ConfigureAwait(false);
            return results;
        }

        internal static async Task<PluginUpdateState> CheckPluginUpdateAsync(BundleInfo bundle, CancellationToken token)
        {
            PluginUpdateState state = new PluginUpdateState { Checked = true };
            try
            {
                string url = "https://registry.npmjs.org/" + Uri.EscapeDataString(bundle.Name ?? "");
                string json;
                using (var response = await NpmHttp.GetAsync(url, token).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode) { state.Error = "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture); return state; }
                    json = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
                }
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    JsonElement root = doc.RootElement;
                    JsonElement latest;
                    if (!root.TryGetProperty("dist-tags", out JsonElement tags) || !tags.TryGetProperty("latest", out latest) || latest.ValueKind != JsonValueKind.String)
                    { state.Error = "no latest tag"; return state; }
                    state.LatestVersion = latest.GetString();
                    state.Updatable = CompareSemver(state.LatestVersion, bundle.Version ?? "") > 0;
                    if (root.TryGetProperty("versions", out JsonElement versions) && versions.ValueKind == JsonValueKind.Object &&
                        versions.TryGetProperty(state.LatestVersion, out JsonElement versionDoc) && versionDoc.ValueKind == JsonValueKind.Object)
                    {
                        state.Range = DshRequirementText(versionDoc);
                        state.Compatible = DshCompatible(versionDoc, DshEnvironment.InstalledVersion ?? "");
                    }
                }
            }
            catch (Exception error) { state.Error = error.Message; }
            return state;
        }

        /// <summary>
        /// DSH's own compatibility rule: an own engines.dsh decides alone; otherwise every
        /// @deepseek-ai/dsh* peerDependency must match the runtime, prereleases included.
        /// </summary>
        internal static bool? DshCompatible(JsonElement versionDoc, string runtime)
        {
            if (string.IsNullOrEmpty(runtime)) return null;
            if (versionDoc.TryGetProperty("engines", out JsonElement engines) && engines.ValueKind == JsonValueKind.Object &&
                engines.TryGetProperty("dsh", out JsonElement dsh) && dsh.ValueKind == JsonValueKind.String)
                return SemverSatisfies(dsh.GetString(), runtime);
            if (!versionDoc.TryGetProperty("peerDependencies", out JsonElement peers) || peers.ValueKind != JsonValueKind.Object) return true;
            foreach (JsonProperty prop in peers.EnumerateObject())
            {
                if (prop.Name != "@deepseek-ai/dsh" && !prop.Name.StartsWith("@deepseek-ai/dsh-", StringComparison.Ordinal)) continue;
                if (prop.Value.ValueKind != JsonValueKind.String) return false;
                string range = prop.Value.GetString();
                if (range == "workspace:^" || range == "workspace:~" || range == "workspace:*") continue;
                bool? ok = SemverSatisfies(range, runtime);
                if (ok != true) return false;
            }
            return true;
        }

        internal static string DshRequirementText(JsonElement versionDoc)
        {
            if (versionDoc.TryGetProperty("engines", out JsonElement engines) && engines.ValueKind == JsonValueKind.Object &&
                engines.TryGetProperty("dsh", out JsonElement dsh) && dsh.ValueKind == JsonValueKind.String)
                return "engines.dsh " + dsh.GetString();
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            if (versionDoc.TryGetProperty("peerDependencies", out JsonElement peers) && peers.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty prop in peers.EnumerateObject())
                {
                    if (prop.Name != "@deepseek-ai/dsh" && !prop.Name.StartsWith("@deepseek-ai/dsh-", StringComparison.Ordinal)) continue;
                    if (builder.Length > 0) builder.Append("; ");
                    builder.Append(prop.Name).Append(' ').Append(prop.Value.ToString());
                }
            }
            return builder.ToString();
        }

        internal sealed class PnpmRunResult
        {
            public int ExitCode;
            public string Output = "";
        }

        private static string FindNodeExe()
        {
            return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
                .Select(dir => dir.Trim().Trim('"')).Where(Path.IsPathFullyQualified)
                .Select(dir => Path.Combine(dir, "node.exe"))
                .FirstOrDefault(path => File.Exists(path));
        }

        /// <summary>DSH's own plugin manager uses pnpm; the bundled copy is the same one it runs.</summary>
        private static string FindPnpmEntry()
        {
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string runtimes = Path.Combine(home, ".dsh", "dsh-runtimes");
                if (Directory.Exists(runtimes))
                {
                    foreach (string dir in Directory.GetDirectories(runtimes))
                    {
                        foreach (string file in new[] { "pnpm.cjs", "pnpm.mjs" })
                        {
                            string candidate = Path.Combine(dir, "dependencies", "pnpm", "bin", file);
                            if (File.Exists(candidate)) return candidate;
                        }
                    }
                }
                string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                foreach (string file in new[] { "pnpm.cjs", "pnpm.mjs" })
                {
                    string candidate = Path.Combine(roaming, "npm", "node_modules", "pnpm", "bin", file);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        internal static async Task<PnpmRunResult> RunPnpmAddAsync(string profileDir, string name, string version)
        {
            string node = FindNodeExe();
            string pnpm = FindPnpmEntry();
            if (node == null) throw new FileNotFoundException("找不到 Node.js。");
            if (pnpm == null) throw new FileNotFoundException("找不到 pnpm（DSH 插件管理器也依赖它）。");
            var info = new ProcessStartInfo(node)
            {
                WorkingDirectory = profileDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            info.ArgumentList.Add(pnpm);
            info.ArgumentList.Add("add");
            info.ArgumentList.Add(name + "@" + (string.IsNullOrEmpty(version) ? "latest" : version));
            info.ArgumentList.Add("--save");
            using (var process = Process.Start(info))
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            {
                Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                Task<string> stderr = process.StandardError.ReadToEndAsync();
                using var registration = timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch { } });
                try { await process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { throw new TimeoutException("pnpm 更新超时，已终止。"); }
                string output = (await stdout) + "\n" + (await stderr);
                return new PnpmRunResult { ExitCode = process.ExitCode, Output = output ?? "" };
            }
        }

        // ---- semver: compare versions and check engines.dsh -------------------

        private struct SemVer
        {
            public int Major, Minor, Patch;
            public string[] Pre;
            public bool Valid;
        }

        private static SemVer ParseSemver(string text)
        {
            SemVer value = new SemVer { Valid = false, Pre = new string[0] };
            if (string.IsNullOrEmpty(text)) return value;
            string s = text.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);
            string pre = "";
            int dash = s.IndexOf('-');
            if (dash >= 0) { pre = s.Substring(dash + 1); s = s.Substring(0, dash); }
            string[] parts = s.Split('.');
            if (parts.Length < 1 || parts.Length > 3) return value;
            int major, minor = 0, patch = 0;
            if (!int.TryParse(parts[0], out major)) return value;
            if (parts.Length > 1 && !int.TryParse(parts[1], out minor)) return value;
            if (parts.Length > 2 && !int.TryParse(parts[2], out patch)) return value;
            value.Major = major; value.Minor = minor; value.Patch = patch;
            value.Pre = pre.Length == 0 ? new string[0] : pre.Split('.');
            value.Valid = true;
            return value;
        }

        private static int CompareSemver(SemVer a, SemVer b)
        {
            int c = a.Major.CompareTo(b.Major); if (c != 0) return c;
            c = a.Minor.CompareTo(b.Minor); if (c != 0) return c;
            c = a.Patch.CompareTo(b.Patch); if (c != 0) return c;
            bool ap = a.Pre.Length > 0, bp = b.Pre.Length > 0;
            if (!ap && !bp) return 0;
            if (!ap) return 1;
            if (!bp) return -1;
            int n = Math.Min(a.Pre.Length, b.Pre.Length);
            for (int i = 0; i < n; i++)
            {
                int an, bn;
                bool aNum = int.TryParse(a.Pre[i], out an), bNum = int.TryParse(b.Pre[i], out bn);
                if (aNum && bNum) { c = an.CompareTo(bn); if (c != 0) return c; }
                else if (aNum) return -1;
                else if (bNum) return 1;
                else { c = string.CompareOrdinal(a.Pre[i], b.Pre[i]); if (c != 0) return c; }
            }
            return a.Pre.Length.CompareTo(b.Pre.Length);
        }

        private static int CompareSemver(string a, string b)
        {
            SemVer va = ParseSemver(a), vb = ParseSemver(b);
            if (!va.Valid || !vb.Valid) return 0;
            return CompareSemver(va, vb);
        }

        private static SemVer CaretUpper(SemVer value)
        {
            if (value.Major > 0) return new SemVer { Major = value.Major + 1, Pre = new[] { "0" }, Valid = true };
            if (value.Minor > 0) return new SemVer { Major = 0, Minor = value.Minor + 1, Pre = new[] { "0" }, Valid = true };
            return new SemVer { Major = 0, Minor = 0, Patch = value.Patch + 1, Pre = new[] { "0" }, Valid = true };
        }

        private static bool? SemverSatisfies(string range, string version)
        {
            if (string.IsNullOrWhiteSpace(range)) return null;
            SemVer v = ParseSemver(version);
            if (!v.Valid) return null;
            string[] groups = range.Trim().Split(new[] { "||" }, StringSplitOptions.None);
            bool any = false;
            foreach (string group in groups)
            {
                string[] tokens = group.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0) continue;
                any = true;
                bool ok = true;
                foreach (string raw in tokens)
                {
                    string token = raw, op = "";
                    if (token.StartsWith(">=", StringComparison.Ordinal)) { op = ">="; token = token.Substring(2); }
                    else if (token.StartsWith("<=", StringComparison.Ordinal)) { op = "<="; token = token.Substring(2); }
                    else if (token.StartsWith(">", StringComparison.Ordinal)) { op = ">"; token = token.Substring(1); }
                    else if (token.StartsWith("<", StringComparison.Ordinal)) { op = "<"; token = token.Substring(1); }
                    else if (token.StartsWith("^", StringComparison.Ordinal)) { op = "^"; token = token.Substring(1); }
                    else if (token.StartsWith("~", StringComparison.Ordinal)) { op = "~"; token = token.Substring(1); }
                    else if (token.StartsWith("=", StringComparison.Ordinal)) token = token.Substring(1);
                    if (token == "*" || token == "x" || token == "X" || token == "latest" || token.Length == 0) continue;
                    SemVer c = ParseSemver(token);
                    if (!c.Valid) return null;
                    int cmp = CompareSemver(v, c);
                    if (op == ">=") ok &= cmp >= 0;
                    else if (op == "<=") ok &= cmp <= 0;
                    else if (op == ">") ok &= cmp > 0;
                    else if (op == "<") ok &= cmp < 0;
                    else if (op == "^") ok &= cmp >= 0 && CompareSemver(v, CaretUpper(c)) < 0;
                    else if (op == "~") ok &= cmp >= 0 && CompareSemver(v, new SemVer { Major = c.Major, Minor = c.Minor + 1, Pre = new[] { "0" }, Valid = true }) < 0;
                    else ok &= cmp == 0;
                    if (!ok) break;
                }
                // DSH's own compatibility check passes includePrerelease: true.
                if (ok) return true;
            }
            return any ? false : null;
        }
    }
}
