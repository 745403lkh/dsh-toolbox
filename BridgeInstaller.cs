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
                return DshExternalTools.ProfileLocations.ResolveProfile(null);
            }
        }

        private static readonly string[] Files =
            { "package.json", "cordis.patch.yml", "README.md", "icon.png", "lib/index.js", "lib/settings.js", "lib/composer.js", "lib/client.js" };

        private static Stream Embedded(string file) =>
            typeof(BridgeInstaller).Assembly.GetManifestResourceStream("Bridge." + Path.GetFileName(file))
            ?? throw new InvalidDataException("Missing embedded bridge file: " + file);

        public static string InstalledVersion(string profile)
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(profile, "node_modules", PackageName, "package.json")));
                return doc.RootElement.GetProperty("name").GetString() == PackageName
                    ? doc.RootElement.GetProperty("version").GetString() : null;
            }
            catch { return null; }
        }

        public static bool Intact(string profile)
        {
            string folder = Path.Combine(profile, "node_modules", PackageName);
            try
            {
                string version = InstalledVersion(profile);
                if (version == null) return false;
                foreach (string file in new[] { "package.json", "lib/index.js", "lib/settings.js", "lib/composer.js", "lib/client.js", "cordis.patch.yml" })
                {
                    string path = Path.Combine(folder, file);
                    if (!File.Exists(path)) return false;
                    if (version != BridgeClient.ExpectedVersion) continue;
                    using var expected = Embedded(file);
                    using var actual = File.OpenRead(path);
                    if (actual.Length != expected.Length ||
                        !System.Security.Cryptography.SHA256.HashData(actual).AsSpan().SequenceEqual(
                            System.Security.Cryptography.SHA256.HashData(expected))) return false;
                }
                return true;
            }
            catch { return false; }
        }

        // Never write into the live package. Switch the junction only after extraction succeeds.
        private static void Extract(string folder)
        {
            Directory.CreateDirectory(Path.Combine(folder, "lib"));
            foreach (string file in Files)
            {
                using var input = Embedded(file);
                using var output = new FileStream(Path.Combine(folder, file), FileMode.CreateNew, FileAccess.Write);
                input.CopyTo(output);
            }
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "package.json")));
            if (doc.RootElement.GetProperty("name").GetString() != PackageName ||
                doc.RootElement.GetProperty("version").GetString() != BridgeClient.ExpectedVersion)
                throw new InvalidDataException("Embedded bridge version mismatch.");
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

        public static bool CanMigratePackage(string profile)
        {
            try
            {
                string modules = Path.Combine(profile, "node_modules");
                string folder = Path.Combine(modules, PackageName);
                return Directory.Exists(folder) &&
                    !File.GetAttributes(modules).HasFlag(FileAttributes.ReparsePoint) &&
                    !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint) &&
                    !File.GetAttributes(Path.Combine(folder, "package.json")).HasFlag(FileAttributes.ReparsePoint) &&
                    BridgeReleaseVersion.TryParse(InstalledVersion(profile), out var version) &&
                    BridgeReleaseVersion.TryParse(BridgeClient.ExpectedVersion, out var bundled) && version <= bundled;
            }
            catch { return false; }
        }

        public static bool Install(string profile, out string message, bool migratePackage = false, Action verifyTarget = null, Action verifyState = null)
        {
            message = "";
            try
            {
                string pkgPath = Path.Combine(profile, "package.json");
                if (!File.Exists(pkgPath)) { message = "找不到 profile: " + pkgPath; return false; }
                using var lease = DshExternalTools.ToolboxWriteLock.Profile(profile);
                verifyTarget?.Invoke();

                string original = File.ReadAllText(pkgPath, Encoding.UTF8).TrimStart('\uFEFF');
                JsonObject root = JsonNode.Parse(original) as JsonObject;
                if (root?["dsh"]?["profile"]?["bundles"] is not JsonArray)
                    throw new InvalidDataException("无效的 profile 配置");
                string target = Path.GetFullPath(Path.Combine(BridgeClient.StateDirectory, "bridge-packages",
                    BridgeClient.ExpectedVersion + "-" + Guid.NewGuid().ToString("N")));

                string modules = Path.Combine(profile, "node_modules");
                Directory.CreateDirectory(modules);
                string link = Path.Combine(modules, PackageName);

                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string backup = pkgPath + ".bak-toolbox-" + stamp;
                backup += "-" + Guid.NewGuid().ToString("N");
                File.Copy(pkgPath, backup, false);

                JsonObject dependencies = root["dependencies"] as JsonObject;
                if (dependencies == null) { dependencies = new JsonObject(); root["dependencies"] = dependencies; }
                // Keep pnpm's offline source independent of the active junction. Cleaning
                // node_modules through the junction must never erase the reinstall source.
                string source = target + "-source";
                dependencies[PackageName] = "file:" + source.Replace('\\', '/');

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
                string packageBackup = migratePackage ? backup + ".bridge" : null;
                try
                {
                    Extract(source);
                    Extract(target);
                    CommitProfile(pkgPath, original, output, link, target, packageBackup, verifyTarget, verifyState);
                }
                catch
                {
                    try
                    {
                        foreach (string folder in new[] { target, source })
                        {
                            if (!Directory.Exists(folder) || string.Equals(new DirectoryInfo(link).LinkTarget, folder, StringComparison.OrdinalIgnoreCase)) continue;
                            foreach (string file in Files) File.Delete(Path.Combine(folder, file));
                            Directory.Delete(Path.Combine(folder, "lib"));
                            Directory.Delete(folder);
                        }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    throw;
                }

                message = "桥接插件已安装（版本 " + BridgeClient.ExpectedVersion + "）。\n重启 DSH 后生效；之后打开悬浮窗，标题栏显示「已连接」即可用。\n\n备份：" + backup;
                if (packageBackup != null) message += "\n原插件目录：" + packageBackup;
                return true;
            }
            catch (Exception error)
            {
                message = error.Message;
                return false;
            }
        }

        public static bool Uninstall(string profile, out string message, Action verifyTarget = null, Action verifyState = null)
        {
            message = "";
            try
            {
                string pkgPath = Path.Combine(profile, "package.json");
                if (!File.Exists(pkgPath)) { message = "找不到 profile: " + pkgPath; return false; }
                using var lease = DshExternalTools.ToolboxWriteLock.Profile(profile);
                verifyTarget?.Invoke();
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
                CommitProfile(pkgPath, original, output, link, null, null, verifyTarget, verifyState);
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

        private static void CommitProfile(string path, string original, string output, string link, string target, string packageBackup, Action verifyTarget, Action verifyState)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, output, new UTF8Encoding(false));
                using var verify = JsonDocument.Parse(File.ReadAllText(temp));
                if (File.ReadAllText(path).TrimStart('\uFEFF') != original)
                    throw new IOException("配置已变化，请重试。");
                if (packageBackup != null && !CanMigratePackage(Path.GetDirectoryName(path)))
                    throw new IOException("原桥接目录已变化或无法识别，未替换。");
                verifyTarget?.Invoke();
                string previous = packageBackup ?? link + "." + Guid.NewGuid().ToString("N");
                bool moved = packageBackup != null || new DirectoryInfo(link).LinkTarget != null;
                if (moved) Directory.Move(link, previous);
                else if (Directory.Exists(link) || File.Exists(link))
                    throw new IOException("此处已有普通文件或目录，已保留: " + link);
                bool created = false;
                try
                {
                    if (target != null)
                    {
                        CreateJunction(Path.GetFullPath(link), target);
                        created = true;
                        string profile = Path.GetDirectoryName(path);
                        if (InstalledVersion(profile) != BridgeClient.ExpectedVersion || !Intact(profile))
                            throw new IOException("桥接目录联接校验失败，已取消安装。");
                    }
                    if (File.ReadAllText(path).TrimStart('\uFEFF') != original)
                        throw new IOException("配置已变化，请重试。");
                    verifyState?.Invoke();
                    File.Replace(temp, path, null);
                }
                catch
                {
                    if (created) RemoveLinkOrDirectory(link);
                    if (moved) Directory.Move(previous, link);
                    throw;
                }
                if (moved && packageBackup == null)
                {
                    try { RemoveLinkOrDirectory(previous); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        private static void CreateJunction(string link, string target)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /v:off /c mklink /J \"%DSH_LINK%\" \"%DSH_TARGET%\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            info.Environment["DSH_LINK"] = link;
            info.Environment["DSH_TARGET"] = target;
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
