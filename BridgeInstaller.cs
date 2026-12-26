using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WpfShell
{
    /// <summary>
    /// Installs / removes the dsh-toolbox-bridge plugin in a DSH profile without
    /// PowerShell. Writes package.json as UTF-8 WITHOUT a BOM — a BOM made DSH's
    /// JSON.parse fail on startup (beta1 installer bug) — and verifies the result.
    /// </summary>
    public static class BridgeInstaller
    {
        public const string PackageName = "dsh-toolbox-bridge";

        private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
        };

        public static string StoreDir { get { return Path.Combine(BridgeClient.StateDirectory, "bridge"); } }

        public static string DefaultProfile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh", "profiles", "desktop");
            }
        }

        public static string FindSource()
        {
            string beside = Path.Combine(AppContext.BaseDirectory, "bridge");
            if (File.Exists(Path.Combine(beside, "package.json")) && File.Exists(Path.Combine(beside, "lib", "index.js")) && File.Exists(Path.Combine(beside, "lib", "settings.js"))) return beside;
            try
            {
                DirectoryInfo dir = new DirectoryInfo(AppContext.BaseDirectory);
                for (int i = 0; i < 5 && dir != null; i++, dir = dir.Parent)
                {
                    string candidate = Path.Combine(dir.FullName, "bridge");
                    if (File.Exists(Path.Combine(candidate, "package.json")) && File.Exists(Path.Combine(candidate, "lib", "index.js")) && File.Exists(Path.Combine(candidate, "lib", "settings.js"))) return candidate;
                }
            }
            catch { }
            return null;
        }

        public static bool IsInstalled(string profile)
        {
            try
            {
                string pkg = Path.Combine(profile, "package.json");
                if (!File.Exists(pkg)) return false;
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(pkg, Encoding.UTF8)))
                {
                    if (!doc.RootElement.TryGetProperty("dsh", out JsonElement dsh)) return false;
                    if (!dsh.TryGetProperty("profile", out JsonElement p)) return false;
                    if (!p.TryGetProperty("bundles", out JsonElement bundles) || bundles.ValueKind != JsonValueKind.Array) return false;
                    foreach (JsonElement item in bundles.EnumerateArray())
                        if (item.ValueKind == JsonValueKind.String && item.GetString() == PackageName) return true;
                }
            }
            catch { }
            return false;
        }

        public static bool Install(string profile, out string message)
        {
            message = "";
            try
            {
                string source = FindSource();
                if (source == null) { message = "找不到 bridge 目录（应与工具箱放在同一目录）"; return false; }
                string pkgPath = Path.Combine(profile, "package.json");
                if (!File.Exists(pkgPath)) { message = "找不到 profile: " + pkgPath; return false; }

                if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(StoreDir), StringComparison.OrdinalIgnoreCase))
                    throw new IOException("桥接安装源与目标相同。");
                string original = File.ReadAllText(pkgPath, Encoding.UTF8).TrimStart('\uFEFF');
                JsonObject root = JsonNode.Parse(original) as JsonObject;
                if (root?["dsh"]?["profile"]?["bundles"] is not JsonArray)
                    throw new InvalidDataException("无效的 profile 配置");
                Directory.CreateDirectory(StoreDir);
                foreach (string file in new[] { "package.json", "cordis.patch.yml", "README.md", "icon.png" })
                {
                    string from = Path.Combine(source, file);
                    if (!File.Exists(from)) continue;
                    string to = Path.Combine(StoreDir, file);
                    if (File.Exists(to)) { File.SetAttributes(to, FileAttributes.Normal); File.Delete(to); }
                    File.Copy(from, to, true);
                }
                string sourceLib = Path.Combine(source, "lib");
                string targetLib = Path.Combine(StoreDir, "lib");
                if (!Directory.Exists(sourceLib)) throw new DirectoryNotFoundException("bridge/lib 不存在");
                Directory.CreateDirectory(targetLib);
                if (new DirectoryInfo(targetLib).LinkTarget != null) throw new IOException("桥接目录不能是链接。");
                foreach (var file in new[] { "settings.js", "index.js" })
                    File.Copy(Path.Combine(sourceLib, file), Path.Combine(targetLib, file), true);

                string modules = Path.Combine(profile, "node_modules");
                Directory.CreateDirectory(modules);
                string link = Path.Combine(modules, PackageName);

                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string backup = pkgPath + ".bak-toolbox-" + stamp;
                backup += "-" + Guid.NewGuid().ToString("N");
                File.Copy(pkgPath, backup, false);

                JsonObject dependencies = root["dependencies"] as JsonObject;
                if (dependencies == null) { dependencies = new JsonObject(); root["dependencies"] = dependencies; }
                dependencies[PackageName] = "link:" + StoreDir.Replace('\\', '/');

                JsonObject dsh = root["dsh"] as JsonObject;
                if (dsh == null) { dsh = new JsonObject(); root["dsh"] = dsh; }
                JsonObject dshProfile = dsh["profile"] as JsonObject;
                if (dshProfile == null) { dshProfile = new JsonObject(); dsh["profile"] = dshProfile; }
                JsonArray bundles = dshProfile["bundles"] as JsonArray;
                if (bundles == null) { bundles = new JsonArray(); dshProfile["bundles"] = bundles; }
                bool present = false;
                foreach (JsonNode item in bundles)
                {
                    if (item is JsonValue value && value.TryGetValue<string>(out string name) && name == PackageName) { present = true; break; }
                }
                if (!present) bundles.Add(PackageName);

                string output = root.ToJsonString(WriteOptions);
                CommitProfile(pkgPath, original, output, link, true);

                message = "桥接插件已安装（版本 " + BridgeClient.ExpectedVersion + "）。\n重启 DSH 后生效；之后打开悬浮窗，标题栏显示「已连接」即可用。\n\n备份：" + backup;
                return true;
            }
            catch (Exception error)
            {
                message = error.Message;
                return false;
            }
        }

        public static bool Uninstall(string profile, out string message)
        {
            message = "";
            try
            {
                string pkgPath = Path.Combine(profile, "package.json");
                if (!File.Exists(pkgPath)) { message = "找不到 profile: " + pkgPath; return false; }
                string link = Path.Combine(profile, "node_modules", PackageName);

                string original = File.ReadAllText(pkgPath, Encoding.UTF8).TrimStart('\uFEFF');
                JsonObject root = JsonNode.Parse(original) as JsonObject;
                if (root == null) throw new InvalidDataException("package.json 不是 JSON 对象");
                if (root["dependencies"] is JsonObject dependencies) dependencies.Remove(PackageName);
                if (root["dsh"] is JsonObject dsh && dsh["profile"] is JsonObject dshProfile && dshProfile["bundles"] is JsonArray bundles)
                {
                    for (int i = bundles.Count - 1; i >= 0; i--)
                    {
                        if (bundles[i] is JsonValue value && value.TryGetValue<string>(out string name) && name == PackageName) bundles.RemoveAt(i);
                    }
                }
                string backup = pkgPath + ".bak-toolbox-uninstall-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                backup += "-" + Guid.NewGuid().ToString("N");
                File.Copy(pkgPath, backup, false);
                string output = root.ToJsonString(WriteOptions);
                CommitProfile(pkgPath, original, output, link, false);
                message = "桥接插件已移除，重启 DSH 后生效。";
                return true;
            }
            catch (Exception error)
            {
                message = error.Message;
                return false;
            }
        }

        private static void RemoveLinkOrDirectory(string path)
        {
            if (new DirectoryInfo(path).LinkTarget != null)
            {
                Directory.Delete(path, false);
                return;
            }
            if (Directory.Exists(path) || File.Exists(path))
                throw new IOException("此处已有普通文件或目录，已保留: " + path);
        }

        private static void CommitProfile(string path, string original, string output, string link, bool install)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, output, new UTF8Encoding(false));
                using var verify = JsonDocument.Parse(File.ReadAllText(temp));
                if (File.ReadAllText(path).TrimStart('\uFEFF') != original)
                    throw new IOException("配置已变化，请重试。");
                string previous = link + "." + Guid.NewGuid().ToString("N");
                bool moved = new DirectoryInfo(link).LinkTarget != null;
                if (moved) Directory.Move(link, previous);
                else if (Directory.Exists(link) || File.Exists(link))
                    throw new IOException("此处已有普通文件或目录，已保留: " + link);
                bool created = false;
                try
                {
                    if (install)
                    {
                        RunCommand("cmd.exe", "/c mklink /J \"" + link + "\" \"" + StoreDir + "\"");
                        created = true;
                    }
                    if (File.ReadAllText(path).TrimStart('\uFEFF') != original)
                        throw new IOException("配置已变化，请重试。");
                    File.Replace(temp, path, null);
                }
                catch
                {
                    if (created) RemoveLinkOrDirectory(link);
                    if (moved) Directory.Move(previous, link);
                    throw;
                }
                if (moved) RemoveLinkOrDirectory(previous);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static void RunCommand(string file, string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (Process process = Process.Start(info))
            {
                if (!process.WaitForExit(15000))
                {
                    process.Kill(true);
                    throw new TimeoutException("创建桥接目录联接超时。");
                }
                if (process.ExitCode != 0) throw new IOException(process.StandardError.ReadToEnd());
            }
        }
    }
}
