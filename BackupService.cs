using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WpfShell
{
    public enum BackupMode
    {
        Config,
        Standard,
        Full,
        Hamster,
        Custom
    }

    public class WorkspaceEntry
    {
        public string Path;
        public string Title;
        public bool Selected;
    }

    public class BackupOptions
    {
        public BackupMode Mode = BackupMode.Standard;
        public bool IncludeConfig = true;
        public bool IncludeSettings = true;
        public bool IncludeSessions = true;
        public bool IncludeAttachments = true;
        public bool IncludePluginData = true;
        public bool IncludeWorkspaceIndex = true;
        public bool IncludeLinkedSources;
        public bool IncludeWorkspaces;
        public bool IncludeNodeModules;
        public bool IncludeBrowserEngine;
        public bool IncludeRuntime;
        public bool IncludeCache;
        public bool IncludeLogs;
        public List<string> Workspaces = new List<string>();
        public List<string> ExcludeGlobs = new List<string>();
        public string CredentialPassword;
    }

    public class BackupItem
    {
        public string Id;
        public string Name;
        public string Category;
        public string Kind;
        public string SourcePath;
        public string TargetRoot;
        public string RelativeTarget;
        public long Bytes;
        public int FileCount;
        public Dictionary<string, string> Hashes;
        [System.Text.Json.Serialization.JsonIgnore]
        public List<string> PlannedFiles = new List<string>();
        public int SkippedCount;
        public bool Included = true;
        public string Note;
    }

    public class BackupManifest
    {
        internal string ManifestHash;
        public int SchemaVersion = 1;
        public string CreatedAt;
        public string AppVersion;
        public string DshVersion;
        public string Mode;
        public string ProfileDir;
        public string DshHome;
        public string BackupFolder;
        public long TotalBytes;
        public int FileCount;
        public List<BackupItem> Items = new List<BackupItem>();
        public List<string> Warnings = new List<string>();
        public string Notes;
    }

    public class BackupProgress
    {
        public string Phase;
        public string Current;
        public long BytesDone;
        public long BytesTotal;
        public int FilesDone;
        public int FilesTotal;
    }

    public class BackupPlan
    {
        public BackupOptions Options;
        public List<BackupItem> Items = new List<BackupItem>();
        public List<string> Warnings = new List<string>();
        public long TotalBytes;
        public int FileCount;
    }

    public class BackupResult
    {
        public string Path;
        public BackupManifest Manifest;
        public List<string> Warnings = new List<string>();
    }

    public class RestoreResult
    {
        public int Files;
        public List<string> Warnings = new List<string>();
        public string SafetyPath;
    }

    public sealed class RestorePreview
    {
        internal readonly Dictionary<string, (string Existing, string Saved)> Files = new(StringComparer.OrdinalIgnoreCase);
        internal string ProfilePath;
        internal string HomePath;
        internal string ManifestFileHash;
        internal string ManifestValueHash;
        public string BackupPath { get; internal set; }
        public IEnumerable<string> Added => Files.Where(x => x.Value.Existing == null).Select(x => x.Key);
        public IEnumerable<string> Changed => Files.Where(x => x.Value.Existing != null && x.Value.Existing != x.Value.Saved).Select(x => x.Key);
        public IEnumerable<string> UnchangedPaths => Files.Where(x => x.Value.Existing == x.Value.Saved).Select(x => x.Key);
        public int Unchanged => Files.Count(x => x.Value.Existing == x.Value.Saved);
        public int AddedCount => Files.Count(x => x.Value.Existing == null);
        public int ChangedCount => Files.Count(x => x.Value.Existing != null && x.Value.Existing != x.Value.Saved);
        // Restore overlays snapshot files. Files present only at the destination are retained.
        public int DeletedCount => 0;
        public int? AffectedSessionCount { get; internal set; }
        public int? AffectedWorkspaceCount { get; internal set; }
        public RestorePluginChanges PluginChanges { get; internal set; } = new RestorePluginChanges();
        public IReadOnlyList<RestoreAreaChanges> SessionWorkspaceChanges { get; internal set; } = Array.Empty<RestoreAreaChanges>();
    }

    public sealed class RestorePluginChanges
    {
        public bool Available { get; internal set; } = true;
        public bool StartupOrderChanged { get; internal set; }
        public IReadOnlyList<string> Enabled { get; internal set; } = Array.Empty<string>();
        public IReadOnlyList<string> Disabled { get; internal set; } = Array.Empty<string>();
    }

    public sealed class RestoreAreaChanges
    {
        public string Area { get; internal set; }
        public int Added { get; internal set; }
        public int Changed { get; internal set; }
        public int Unchanged { get; internal set; }
        public int Deleted => 0;
    }

    public partial class FullBackupService
    {
        private static readonly string[] WorkspaceSkip = { ".git", "node_modules", "dist", "build", ".next", "target", ".venv", "venv", "__pycache__" };
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            IncludeFields = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly string profileDir;
        private readonly string dshHome;
        private readonly string backupRoot;
        private bool catalogOnly;
        private bool catalogWorkspaces;

        private static string Full(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        private static bool Same(string a, string b) => string.Equals(Full(a), Full(b), StringComparison.OrdinalIgnoreCase);
        private static bool ContainsPath(string root, string path)
        {
            string rel = Path.GetRelativePath(root, path);
            return !Path.IsPathRooted(rel) && rel != ".." && !rel.StartsWith(".." + Path.DirectorySeparatorChar);
        }

        private static void CheckPath(string path)
        {
            for (string current = Full(path); current != null; current = Path.GetDirectoryName(current))
            {
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("不允许链接或目录联接: " + current);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        private static string Hash(string file)
        {
            using var input = File.OpenRead(file);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
        }

        private static string ManifestHash(string text) =>
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));

        public static string DefaultBackupRoot
        {
            get
            {
                return SessionStoragePaths.ToolboxFolder("dsh-external-tools", "full-backups");
            }
        }

        /// <summary>Electron userData directory that carries the desktop shell's own settings.</summary>
        private static string DesktopAppDir
        {
            get
            {
                string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(roaming, "@deepseek-ai", "dsh-desktop");
            }
        }

        public FullBackupService(string profileDir, string dshHome, string backupRoot = null)
        {
            this.profileDir = Path.GetFullPath(profileDir);
            this.dshHome = Path.GetFullPath(dshHome);
            this.backupRoot = string.IsNullOrEmpty(backupRoot) ? DefaultBackupRoot : Path.GetFullPath(backupRoot);
        }

        public static string DetectDshHome(string profileDir)
        {
            DirectoryInfo profile = new DirectoryInfo(Path.GetFullPath(profileDir));
            if (profile.Parent != null && profile.Parent.Parent != null) return profile.Parent.Parent.FullName;
            return profile.Parent == null ? profile.FullName : profile.Parent.FullName;
        }

        public string BackupRoot
        {
            get { return backupRoot; }
        }

        public static List<WorkspaceEntry> ReadWorkspaces(string profileDir)
        {
            List<WorkspaceEntry> result = new List<WorkspaceEntry>();
            string dshHome = DetectDshHome(profileDir);
            string path = Path.Combine(dshHome, "storages", "workspace.json");
            if (!File.Exists(path)) return result;
            try
            {
                var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)).AsObject();
                var workspaces = root["tables"]?["workspaces"]?.AsObject();
                if (workspaces == null) return result;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in workspaces)
                {
                    if (pair.Value is not System.Text.Json.Nodes.JsonObject ws) continue;
                    foreach (string directory in WorkspaceFormat.Directories(root, ws))
                    {
                        if (!seen.Add(directory)) continue;
                        string title = ws["title"]?.GetValue<string>();
                        result.Add(new WorkspaceEntry { Path = directory, Title = string.IsNullOrEmpty(title) ? Path.GetFileName(directory) : title, Selected = true });
                    }
                }
            }
            catch (Exception error) when (error is IOException or JsonException or InvalidOperationException)
            {
                throw new InvalidDataException("工作区索引读取失败，无法确认备份范围。", error);
            }
            return result;
        }

        public static List<BackupManifest> ListBackups(string profileDir, string backupRoot = null)
        {
            List<BackupManifest> result = new List<BackupManifest>();
            string root = string.IsNullOrEmpty(backupRoot) ? DefaultBackupRoot : backupRoot;
            if (!Directory.Exists(root)) return result;
            CheckPath(root);
            foreach (string dir in Directory.GetDirectories(root))
            {
                string manifest = Path.Combine(dir, "manifest.json");
                try
                {
                    CheckPath(dir);
                    if (!File.Exists(manifest)) continue;
                    CheckPath(manifest);
                    string text = File.ReadAllText(manifest, Encoding.UTF8);
                    BackupManifest value = JsonSerializer.Deserialize<BackupManifest>(text, JsonOptions);
                    if (value != null && value.Items != null && value.Items.All(i => i != null) && !dir.EndsWith(".partial", StringComparison.OrdinalIgnoreCase) && Same(value.ProfileDir, profileDir))
                    {
                        value.BackupFolder = Full(dir);
                        value.ManifestHash = ManifestHash(text);
                        result.Add(value);
                    }
                }
                catch { }
            }
            result.Sort(delegate (BackupManifest a, BackupManifest b) { return string.Compare(b.CreatedAt, a.CreatedAt, StringComparison.Ordinal); });
            return result;
        }

        private void ApplyMode(BackupOptions options)
        {
            if (options.Mode == BackupMode.Config)
            {
                options.IncludeConfig = true;
                options.IncludeSettings = true;
                options.IncludeSessions = false;
                options.IncludeAttachments = false;
                options.IncludePluginData = false;
                options.IncludeWorkspaceIndex = false;
                options.IncludeLinkedSources = false;
                options.IncludeWorkspaces = false;
                options.IncludeNodeModules = false;
                options.IncludeBrowserEngine = false;
                options.IncludeRuntime = false;
                options.IncludeCache = false;
                options.IncludeLogs = false;
            }
            else if (options.Mode == BackupMode.Standard)
            {
                options.IncludeConfig = true;
                options.IncludeSettings = true;
                options.IncludeSessions = true;
                options.IncludeAttachments = true;
                options.IncludePluginData = true;
                options.IncludeWorkspaceIndex = true;
                options.IncludeLinkedSources = false;
                options.IncludeWorkspaces = false;
                options.IncludeNodeModules = false;
                options.IncludeBrowserEngine = false;
                options.IncludeRuntime = false;
                options.IncludeCache = false;
                options.IncludeLogs = false;
            }
            else if (options.Mode == BackupMode.Full || options.Mode == BackupMode.Hamster)
            {
                options.IncludeConfig = true;
                options.IncludeSettings = true;
                options.IncludeSessions = true;
                options.IncludeAttachments = true;
                options.IncludePluginData = true;
                options.IncludeWorkspaceIndex = true;
                options.IncludeLinkedSources = true;
                options.IncludeWorkspaces = true;
                if (options.Mode == BackupMode.Hamster)
                {
                    options.IncludeNodeModules = true;
                    options.IncludeBrowserEngine = true;
                    options.IncludeRuntime = true;
                    options.IncludeCache = true;
                    options.IncludeLogs = true;
                }
            }
        }

        public BackupPlan BuildPlan(BackupOptions options, CancellationToken token, IProgress<BackupProgress> progress = null)
        {
            ApplyMode(options);
            BackupPlan plan = new BackupPlan { Options = options };
            if (catalogOnly && !catalogWorkspaces) options.IncludeWorkspaces = false;
            if (options.IncludeWorkspaces)
            {
                if (options.Workspaces == null || (options.Workspaces.Count == 0 && options.Mode != BackupMode.Custom)) options.Workspaces = ReadWorkspaces(profileDir).Select(delegate (WorkspaceEntry w) { return w.Path; }).ToList();
            }

            if (options.IncludeConfig)
            {
                foreach (string name in new[] { "package.json", "pnpm-lock.yaml", "pnpm-workspace.yaml", "cordis.yml", "cordis.patch.yml", "gro.ngilp-hsd-versions.json" })
                {
                    AddFile(plan, "config-" + SafeId(name), name, "config", Path.Combine(profileDir, name), profileDir, name, options, token, progress);
                }
                AddDir(plan, "config-plugin-manager", ".plugin-manager", "config", Path.Combine(profileDir, ".plugin-manager"), profileDir, ".plugin-manager", options, token, progress);
            }

            if (options.IncludeSettings)
            {
                // 0.3.x keeps the runtime settings in settings.json; the YAML files are the
                // 0.2.x layout and its migration source, so both are offered.
                foreach (string name in new[] { "settings.yaml", "settings.json", "settings.yaml.imported" })
                {
                    AddFile(plan, "settings-" + SafeId(name), name, "settings", Path.Combine(dshHome, name), dshHome, name, options, token, progress);
                }
                string desktopDir = Path.Combine(DesktopAppDir, "desktop");
                AddFile(plan, "settings-desktop", "desktop settings.json", "settings",
                    Path.Combine(desktopDir, "settings.json"), desktopDir, "settings.json", options, token, progress);
            }

            if (options.IncludeSessions)
            {
                AddDir(plan, "sessions", "sessions", "sessions", Path.Combine(dshHome, "sessions"), dshHome, "sessions", options, token, progress);
            }
            if (options.IncludeAttachments)
            {
                AddDir(plan, "attachments", "attachments", "attachments", Path.Combine(dshHome, "attachments"), dshHome, "attachments", options, token, progress);
            }
            if (options.IncludePluginData)
            {
                AddDir(plan, "plugin-storages", "storages", "plugin-data", Path.Combine(dshHome, "storages"), dshHome, "storages", options, token, progress);
                foreach (string name in new[] { "ai-search", "ai-analyze", "dsh-ai-article", "dsh-ai-cut", "dsh_wechat", "wechat", "whale-audio", "whale-bubble-imgs", "whale-roles", "office-kit" })
                {
                    AddDir(plan, "plugin-" + SafeId(name), name, "plugin-data", Path.Combine(dshHome, name), dshHome, name, options, token, progress);
                }
            }
            // The restore catalog also needs the standalone index from custom backups.
            if (options.IncludeWorkspaceIndex && (!options.IncludePluginData || catalogOnly))
            {
                AddFile(plan, "workspace-index", "workspace.json", "workspace-index", Path.Combine(dshHome, "storages", "workspace.json"), dshHome, Path.Combine("storages", "workspace.json"), options, token, progress);
            }

            if (options.IncludeLinkedSources)
            {
                foreach (string source in ReadLinkedSources(plan.Warnings))
                {
                    if (!catalogOnly && !Directory.Exists(source)) { plan.Warnings.Add("linked source missing: " + source); continue; }
                    AddDir(plan, "linked-" + SafeId(Path.GetFileName(source)), Path.GetFileName(source), "linked-source", source, Path.GetDirectoryName(source), Path.GetFileName(source), options, token, progress, true);
                }
            }

            if (options.IncludeWorkspaces)
            {
                foreach (string path in options.Workspaces)
                {
                    token.ThrowIfCancellationRequested();
                    if (!catalogOnly && !Directory.Exists(path)) { plan.Warnings.Add("workspace missing: " + path); continue; }
                    AddDir(plan, "workspace-" + SafeId(Path.GetFileName(path)), path, "workspace", path, Path.GetDirectoryName(path), Path.GetFileName(path), options, token, progress, true);
                }
            }

            if (options.IncludeNodeModules)
                AddDir(plan, "node-modules", "node_modules", "advanced", Path.Combine(profileDir, "node_modules"), profileDir, "node_modules", options, token, progress);
            if (options.IncludeBrowserEngine)
                AddDir(plan, "browser-engine", "browser engine", "advanced", Path.Combine(dshHome, "storages", "dsh-ai-browser", "engine"), dshHome, Path.Combine("storages", "dsh-ai-browser", "engine"), options, token, progress);
            if (options.IncludeRuntime)
                AddDir(plan, "runtime", "DSH runtime", "advanced", Path.Combine(dshHome, "dsh-runtimes"), dshHome, "dsh-runtimes", options, token, progress);
            if (options.IncludeCache)
            {
                AddDir(plan, "cache", "cache", "advanced", Path.Combine(dshHome, "cache"), dshHome, "cache", options, token, progress);
                AddDir(plan, "profile-cache", "profile cache", "advanced", Path.Combine(profileDir, "cache"), profileDir, "cache", options, token, progress);
            }
            if (options.IncludeLogs)
            {
                AddDir(plan, "logs", "logs", "advanced", Path.Combine(dshHome, "logs"), dshHome, "logs", options, token, progress);
                AddFile(plan, "log-hub", "hub.log", "advanced", Path.Combine(profileDir, "hub.log"), profileDir, "hub.log", options, token, progress);
                string operations = Path.Combine(DesktopAppDir, "plugin-operations");
                AddFile(plan, "log-plugin-operations", "plugin operations", "advanced",
                    Path.Combine(operations, "operations.jsonl"), operations, "operations.jsonl", options, token, progress);
            }

            plan.Items = plan.Items.Where(delegate (BackupItem i) { return i.Included; }).ToList();
            if (plan.Items.Select(i => i.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != plan.Items.Count)
                throw new InvalidDataException("重复的备份 ID");
            plan.TotalBytes = plan.Items.Sum(delegate (BackupItem i) { return i.Bytes; });
            plan.FileCount = plan.Items.Sum(delegate (BackupItem i) { return i.FileCount; });
            return plan;
        }

        private List<string> ReadLinkedSources(List<string> warnings)
        {
            List<string> result = new List<string>();
            string path = Path.Combine(profileDir, "package.json");
            if (!File.Exists(path)) return result;
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8)))
                {
                    JsonElement deps;
                    if (!doc.RootElement.TryGetProperty("dependencies", out deps)) return result;
                    foreach (JsonProperty property in deps.EnumerateObject())
                    {
                        string spec = property.Value.GetString() ?? "";
                        if (!spec.StartsWith("link:", StringComparison.OrdinalIgnoreCase) && !spec.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue;
                        string raw = spec.Substring(5);
                        string full = Path.IsPathRooted(raw) ? raw : Path.GetFullPath(Path.Combine(profileDir, raw));
                        if (!result.Contains(full, StringComparer.OrdinalIgnoreCase)) result.Add(full);
                    }
                }
            }
            catch (Exception error) { warnings.Add("dependencies: " + error.Message); }
            return result;
        }

        private void AddFile(BackupPlan plan, string id, string name, string category, string source, string targetRoot, string relativeTarget, BackupOptions options, CancellationToken token, IProgress<BackupProgress> progress)
        {
            if (catalogOnly) { plan.Items.Add(new BackupItem { Id = id, Kind = "file", SourcePath = Full(source), Category = category }); return; }
            if (!File.Exists(source)) return;
            CheckPath(source);
            token.ThrowIfCancellationRequested();
            FileInfo file = new FileInfo(source);
            plan.Items.Add(new BackupItem { Id = id, Name = name, Category = category, Kind = "file", SourcePath = source, TargetRoot = targetRoot, RelativeTarget = relativeTarget, Bytes = file.Length, FileCount = 1 });
            if (progress != null) progress.Report(new BackupProgress { Phase = "estimate", Current = name, BytesDone = file.Length, BytesTotal = file.Length, FilesDone = 1, FilesTotal = 1 });
        }

        private void AddDir(BackupPlan plan, string id, string name, string category, string source, string targetRoot, string relativeTarget, BackupOptions options, CancellationToken token, IProgress<BackupProgress> progress, bool allowWorkspaceSkip = false)
        {
            source = Full(source);
            if (allowWorkspaceSkip)
            {
                id += "-" + Guid.NewGuid().ToString("N");
                targetRoot = Path.GetDirectoryName(source);
                relativeTarget = Path.GetFileName(source);
            }
            if (catalogOnly) { plan.Items.Add(new BackupItem { Id = id, Kind = "dir", SourcePath = source, Category = category }); return; }
            if (!Directory.Exists(source)) return;
            CheckPath(source);
            CheckPath(backupRoot);
            if (ContainsPath(source, backupRoot) || ContainsPath(backupRoot, source))
                throw new IOException("备份目录与来源重叠: " + source);
            token.ThrowIfCancellationRequested();
            BackupItem item = new BackupItem { Id = id, Name = name, Category = category, Kind = "dir", SourcePath = source, TargetRoot = targetRoot, RelativeTarget = relativeTarget };
            long bytes = 0;
            int files = 0;
            foreach (string file in EnumerateFiles(source, source, options, category, allowWorkspaceSkip, token, id == "plugin-storages"))
            {
                item.PlannedFiles.Add(file);
                bytes += new FileInfo(file).Length;
                files++;
                if (files % 200 == 0 && progress != null) progress.Report(new BackupProgress { Phase = "estimate", Current = name, BytesDone = bytes, BytesTotal = bytes, FilesDone = files, FilesTotal = files });
            }
            item.Bytes = bytes;
            item.FileCount = files;
            plan.Items.Add(item);
        }

        private IEnumerable<string> EnumerateFiles(string root, string current, BackupOptions options, string category, bool allowWorkspaceSkip, CancellationToken token, bool storages)
        {
            token.ThrowIfCancellationRequested();
            string[] entries = Directory.GetFileSystemEntries(current);
            foreach (string entry in entries)
            {
                token.ThrowIfCancellationRequested();
                string relative = Path.GetRelativePath(root, entry).Replace('\\', '/');
                // The engine has its own item. The root workspace index has an independent checkbox.
                if (storages && (relative.Equals("dsh-ai-browser/engine", StringComparison.OrdinalIgnoreCase) ||
                    (!options.IncludeWorkspaceIndex && relative.Equals("workspace.json", StringComparison.OrdinalIgnoreCase)))) continue;
                if (ShouldSkip(relative, category, options, allowWorkspaceSkip)) continue;
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    Path.GetFileName(entry).Equals(".credentials.yaml", StringComparison.OrdinalIgnoreCase)) continue;
                if ((attributes & FileAttributes.Directory) != 0)
                {
                    foreach (string nested in EnumerateFiles(root, entry, options, category, allowWorkspaceSkip, token, storages)) yield return nested;
                }
                else yield return entry;
            }
        }

        private bool ShouldSkip(string relative, string category, BackupOptions options, bool allowWorkspaceSkip)
        {
            if (string.IsNullOrEmpty(relative)) return false;
            if (allowWorkspaceSkip && (category == "workspace" || category == "linked-source") && !options.IncludeNodeModules)
            {
                foreach (string segment in relative.Split('/')) if (WorkspaceSkip.Contains(segment, StringComparer.OrdinalIgnoreCase)) return true;
            }
            foreach (string glob in options.ExcludeGlobs)
            {
                if (GlobMatch(relative, glob)) return true;
            }
            return false;
        }

        private static bool GlobMatch(string path, string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern)) return false;
            string regex = "^" + System.Text.RegularExpressions.Regex.Escape(pattern.Replace('\\', '/')).Replace("\\*\\*", ".*").Replace("\\*", "[^/]*").Replace("\\?", ".") + "$";
            return System.Text.RegularExpressions.Regex.IsMatch(path, regex, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        public BackupResult CreateBackup(BackupOptions options, CancellationToken token, IProgress<BackupProgress> progress)
        {
            CheckPath(profileDir);
            if (!Directory.Exists(profileDir)) throw new IOException("配置目录不存在，无法创建备份。");
            using var profileLock = DshExternalTools.ToolboxWriteLock.Profile(profileDir);
            using var workspaceLock = DshExternalTools.ToolboxWriteLock.Workspace(dshHome);
            BackupPlan plan = BuildPlan(options, token, progress);
            CheckPath(BackupRoot);
            long free = GetFreeSpace(BackupRoot);
            if (free > 0 && plan.TotalBytes + 16L * 1024 * 1024 > free) throw new IOException("备份空间不足。需要 " + plan.TotalBytes + " 字节，可用 " + free + " 字节。");
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N");
            string staging = Path.Combine(BackupRoot, stamp + ".partial");
            string final = Path.Combine(BackupRoot, stamp);
            Directory.CreateDirectory(staging);
            long total = plan.TotalBytes;
            int totalFiles = plan.FileCount;
            long done = 0;
            int doneFiles = 0;
            List<string> warnings = new List<string>(plan.Warnings);
            try
            {
                foreach (BackupItem item in plan.Items)
                {
                    token.ThrowIfCancellationRequested();
                    string itemRoot = Path.Combine(staging, "items", item.Id, "files");
                    Directory.CreateDirectory(itemRoot);
                    item.Hashes = new Dictionary<string, string>();
                    item.Bytes = 0;
                    if (item.Kind == "file") item.PlannedFiles.Add(item.SourcePath);
                    foreach (string file in item.PlannedFiles)
                    {
                        token.ThrowIfCancellationRequested();
                        CheckPath(file);
                        string rel = item.Kind == "file" ? Path.GetFileName(file) : Path.GetRelativePath(item.SourcePath, file);
                        string target = Path.Combine(itemRoot, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        File.Copy(file, target, false);
                        item.Hashes.Add(rel, Hash(target));
                        long bytes = new FileInfo(target).Length;
                        item.Bytes += bytes;
                        done += bytes;
                        doneFiles++;
                        progress?.Report(new BackupProgress { Phase = "backup", Current = item.Name, BytesDone = done, BytesTotal = total, FilesDone = doneFiles, FilesTotal = totalFiles });
                    }
                    item.FileCount = item.Hashes.Count;
                }
                token.ThrowIfCancellationRequested();
                BackupManifest manifest = new BackupManifest
                {
                    CreatedAt = DateTime.Now.ToString("o"),
                    AppVersion = DshExternalTools.Program.DisplayVersion,
                    DshVersion = DshExternalTools.DshEnvironment.InstalledVersion,
                    Mode = options.Mode.ToString(),
                    ProfileDir = profileDir,
                    DshHome = dshHome,
                    SchemaVersion = 2,
                    TotalBytes = done,
                    FileCount = doneFiles,
                    BackupFolder = Path.GetFileName(final),
                    Items = plan.Items,
                    Warnings = warnings
                };
                string text = JsonSerializer.Serialize(manifest, JsonOptions);
                File.WriteAllText(Path.Combine(staging, "manifest.json"), text, new UTF8Encoding(false));
                manifest.ManifestHash = ManifestHash(text);
                Directory.Move(staging, final);
                manifest.BackupFolder = final;
                return new BackupResult { Path = final, Manifest = manifest, Warnings = warnings };
            }
            catch
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch { }
                throw;
            }
        }

        private static IEnumerable<string> Inventory(string root, CancellationToken token)
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(root))
            {
                token.ThrowIfCancellationRequested();
                CheckPath(entry);
                if (Directory.Exists(entry))
                {
                    foreach (string file in Inventory(entry, token)) yield return file;
                }
                else yield return entry;
            }
        }

        public void RemoveSnapshot(BackupManifest manifest)
        {
            CheckPath(profileDir);
            CheckPath(dshHome);
            using var profileLock = Directory.Exists(profileDir) ? DshExternalTools.ToolboxWriteLock.Profile(profileDir) : null;
            using var workspaceLock = Directory.Exists(dshHome) ? DshExternalTools.ToolboxWriteLock.Workspace(dshHome) : null;
            string folder = Full(manifest.BackupFolder);
            if (!Same(Path.GetDirectoryName(folder), backupRoot) || !Same(manifest.ProfileDir, profileDir) ||
                !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(folder), @"^\d{8}-\d{6}-[a-f0-9]{32}$"))
                throw new IOException("不是本配置创建的快照目录。");
            CheckPath(folder);
            string manifestFile = Path.Combine(folder, "manifest.json");
            CheckPath(manifestFile);
            if (manifest.SchemaVersion != 2 || manifest.ManifestHash != ManifestHash(File.ReadAllText(manifestFile, Encoding.UTF8)))
                throw new IOException("快照清单已变化或不支持安全清理，请检查备份目录。");
            var files = Inventory(folder, CancellationToken.None).ToArray();
            var recorded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in manifest.Items)
            {
                if (item.Hashes == null || item.Hashes.Count != item.FileCount) throw new IOException("文件校验记录不完整。");
                foreach (var pair in item.Hashes)
                    recorded.Add(Path.Combine(folder, "items", item.Id, "files", pair.Key), pair.Value);
            }
            foreach (string file in files)
                if (!Same(file, manifestFile) &&
                    (!recorded.Remove(file, out string expected) || Hash(file) != expected))
                    throw new IOException("快照中存在新增或已修改的文件，已停止清理。");
            if (recorded.Count != 0 || files.Length - 1 != manifest.FileCount)
                throw new IOException("快照中缺少文件，已停止清理。");
            if (!files.Contains(Path.Combine(folder, "manifest.json")) || files.Any(path =>
                !Same(path, Path.Combine(folder, "manifest.json")) && !ContainsPath(Path.Combine(folder, "items"), path)))
                throw new IOException("目录中包含其他文件，已停止清理。");
            foreach (string file in files) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(folder, true);
        }

        private static void Install(string source, string target, string expected, string previous = null)
        {
            CheckPath(target);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(source, temp, false);
                using (var durable = new FileStream(temp, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
                    durable.Flush(true);
                if (Hash(temp) != expected) throw new IOException("复制校验失败: " + source);
                // Copying large files takes time. Recheck the destination immediately before replacing it.
                CheckPath(target);
                if (previous != null && Hash(target) != previous)
                    throw new IOException("目标在复制时发生变化: " + target);
                File.Move(temp, target, previous != null);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public RestorePreview PreviewRestore(BackupManifest manifest, string backupPath, CancellationToken token)
        {
            var preview = new RestorePreview();
            RestoreCore(manifest, backupPath, token, null, preview, true);
            return preview;
        }

        // The caller may hold an editable manifest. Bind approval to both the exact
        // on-disk manifest and the value that was actually used to build the plan.
        private static string RestoreManifestValueHash(BackupManifest manifest) =>
            ManifestHash(JsonSerializer.Serialize(manifest, JsonOptions));

        private static string CheckRestoreManifest(BackupManifest manifest, string backupPath)
        {
            string path = Path.Combine(backupPath, "manifest.json");
            CheckPath(path);
            byte[] bytes = File.ReadAllBytes(path);
            string text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            var disk = JsonSerializer.Deserialize<BackupManifest>(text, JsonOptions)
                ?? throw new InvalidDataException("备份清单无法读取。");
            // The history reader replaces BackupFolder with the absolute directory.
            disk.BackupFolder = manifest.BackupFolder;
            if (RestoreManifestValueHash(disk) != RestoreManifestValueHash(manifest) ||
                (manifest.ManifestHash != null && manifest.ManifestHash != ManifestHash(text)))
                throw new IOException("备份清单已变化，请重新预览。");
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        }

        private static string[] ReadStartupBundles(string path, string expectedHash)
        {
            if (expectedHash == null) return Array.Empty<string>();
            CheckPath(path);
            byte[] bytes = File.ReadAllBytes(path);
            if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) != expectedHash)
                throw new IOException("配置在预览期间发生变化，请重新预览。");
            using var doc = JsonDocument.Parse(bytes.AsMemory(bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0));
            var bundles = doc.RootElement.GetProperty("dsh").GetProperty("profile").GetProperty("bundles");
            if (bundles.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
            var names = bundles.EnumerateArray().Select(x => x.GetString()).ToArray();
            if (names.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 256 || x.Any(char.IsControl)) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new InvalidDataException();
            return names;
        }

        private void DescribeRestore(RestorePreview preview, BackupManifest manifest,
            Dictionary<string, (string source, string hash, string copy)> jobs, CancellationToken token)
        {
            string package = Full(Path.Combine(profileDir, "package.json"));
            if (jobs.TryGetValue(package, out var packageJob))
            {
                try
                {
                    var before = ReadStartupBundles(package, preview.Files[package].Existing);
                    var after = ReadStartupBundles(packageJob.source, packageJob.hash);
                    var oldSet = new HashSet<string>(before, StringComparer.Ordinal);
                    var newSet = new HashSet<string>(after, StringComparer.Ordinal);
                    preview.PluginChanges = new RestorePluginChanges
                    {
                        Enabled = Array.AsReadOnly(after.Where(x => !oldSet.Contains(x)).ToArray()),
                        Disabled = Array.AsReadOnly(before.Where(x => !newSet.Contains(x)).ToArray()),
                        StartupOrderChanged = !before.Where(newSet.Contains).SequenceEqual(after.Where(oldSet.Contains))
                    };
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or InvalidDataException or FormatException)
                {
                    preview.PluginChanges = new RestorePluginChanges { Available = false };
                }
            }

            var areas = new Dictionary<string, (int added, int changed, int same)>(StringComparer.Ordinal);
            var sessions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var workspaces = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool unknownSessions = false, unknownWorkspaces = false;
            var paths = new SessionStoragePaths(dshHome);
            string sessionRoot = Full(paths.Sessions);
            string index = Full(paths.Index);
            var workspaceRoots = manifest.Items.Where(x => x.Category == "workspace" || x.Category == "linked-source")
                .OrderByDescending(x => x.SourcePath.Length).ToArray();
            foreach (var (target, hashes) in preview.Files)
            {
                token.ThrowIfCancellationRequested();
                string area = null;
                string workspaceRoot = null;
                if (Same(target, index)) area = "workspace-index";
                else if (ContainsPath(sessionRoot, target)) area = "sessions";
                else
                {
                    var item = workspaceRoots.FirstOrDefault(x => ContainsPath(x.SourcePath, target));
                    if (item != null) { area = item.Category; workspaceRoot = item.SourcePath; }
                }
                if (area == null) continue;
                bool added = hashes.Existing == null, changed = !added && hashes.Existing != hashes.Saved;
                var counts = areas.GetValueOrDefault(area);
                if (added) counts.added++; else if (changed) counts.changed++; else counts.same++;
                areas[area] = counts;
                if (!added && !changed) continue;
                if (area == "workspace-index") { unknownSessions = true; unknownWorkspaces = true; }
                else if (area == "sessions")
                {
                    // Session folders use encoded workspace paths. Without an
                    // independently bound index snapshot their workspace owners
                    // cannot be counted reliably.
                    unknownWorkspaces = true;
                    string[] parts = Path.GetRelativePath(sessionRoot, target).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (parts.Length < 3 || parts[1].EndsWith('.') ||
                        parts[1].Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '.' || c == '_' || c == '-')))
                        unknownSessions = true;
                    else sessions.Add(parts[0] + Path.DirectorySeparatorChar + parts[1]);
                }
                else if (area == "workspace") workspaces.Add(Full(workspaceRoot));
            }
            preview.SessionWorkspaceChanges = Array.AsReadOnly(areas.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new RestoreAreaChanges { Area = x.Key, Added = x.Value.added, Changed = x.Value.changed,
                    Unchanged = x.Value.same }).ToArray());
            preview.AffectedSessionCount = unknownSessions ? null : sessions.Count;
            preview.AffectedWorkspaceCount = unknownWorkspaces ? null : workspaces.Count;
        }

        public RestoreResult Restore(BackupManifest manifest, string backupPath, CancellationToken token, IProgress<BackupProgress> progress,
            RestorePreview expected = null) => RestoreCore(manifest, backupPath, token, progress, expected, false);

        private Dictionary<string, (string source, string hash, string copy)> PrepareRestoreJobs(
            BackupManifest manifest, string backupPath, string safety, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!Same(Path.GetDirectoryName(Full(backupPath)), BackupRoot) ||
                !Same(manifest.ProfileDir, profileDir) || !Same(manifest.DshHome, dshHome) ||
                (manifest.SchemaVersion != 1 && manifest.SchemaVersion != 2))
                throw new InvalidDataException("备份来源或版本不匹配");
            CheckPath(backupPath);
            // Build the destination allowlist from this profile, including currently missing files.
            var catalog = new FullBackupService(profileDir, dshHome, backupRoot) { catalogOnly = true, catalogWorkspaces = manifest.Items.Any(item => item.Category == "workspace") };
            var allowed = catalog.BuildPlan(new BackupOptions { Mode = BackupMode.Hamster }, token).Items;
            CheckPath(safety);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var jobs = new Dictionary<string, (string source, string hash, string copy)>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in manifest.Items)
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(item.Id) || !ids.Add(item.Id) || item.Id != Path.GetFileName(item.Id) ||
                    item.Id.EndsWith(".") || item.Id.EndsWith(" ") || item.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException("备份 ID 重复或无效: " + item.Id);
                var match = allowed.FirstOrDefault(x => x.Category == item.Category && x.Kind == item.Kind &&
                    Same(x.SourcePath, item.SourcePath) && (x.Id == item.Id || x.Category == "workspace" || x.Category == "linked-source"));
                if (match == null || !Same(match.SourcePath, Path.Combine(item.TargetRoot, item.RelativeTarget)))
                    throw new InvalidDataException("当前配置未确认此还原路径: " + item.SourcePath);
                string root = Path.Combine(backupPath, "items", item.Id, "files");
                CheckPath(root);
                if (ContainsPath(match.SourcePath, safety) || ContainsPath(match.SourcePath, BackupRoot) ||
                    ContainsPath(BackupRoot, match.SourcePath) || ContainsPath(safety, match.SourcePath))
                    throw new IOException("还原路径与备份重叠: " + match.SourcePath);
                long bytes = 0;
                int count = 0;
                foreach (var file in Inventory(root, token))
                {
                    string rel = Path.GetRelativePath(root, file);
                    if ((item.Kind == "file" && rel != Path.GetFileName(match.SourcePath)) ||
                        Path.GetFileName(file).Equals(".credentials.yaml", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("意外的备份内容: " + rel);
                    string target = item.Kind == "file" ? match.SourcePath : Path.Combine(match.SourcePath, rel);
                    CheckPath(target);
                    if (Same(target, Path.Combine(profileDir, "package.json")))
                    {
                        using var json = JsonDocument.Parse(File.ReadAllText(file));
                        if (json.RootElement.ValueKind != JsonValueKind.Object ||
                            !json.RootElement.TryGetProperty("dsh", out var dsh) || dsh.ValueKind != JsonValueKind.Object ||
                            !dsh.TryGetProperty("profile", out var profile) || profile.ValueKind != JsonValueKind.Object ||
                            !profile.TryGetProperty("bundles", out var bundles) || bundles.ValueKind != JsonValueKind.Array ||
                            bundles.EnumerateArray().Any(b => b.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(b.GetString())))
                            throw new InvalidDataException("备份中的 profile 配置无效。");
                    }
                    string hash = Hash(file);
                    if (manifest.SchemaVersion == 2 && (item.Hashes == null || !item.Hashes.TryGetValue(rel, out var saved) || hash != saved))
                        throw new InvalidDataException("备份校验失败: " + file);
                    if (jobs.TryGetValue(target, out var prior) && prior.hash != hash)
                        throw new InvalidDataException("多份备份内容冲突: " + target);
                    jobs[target] = (file, hash, Path.Combine(safety, item.Id, rel));
                    bytes += new FileInfo(file).Length;
                    count++;
                }
                if (count != item.FileCount || bytes != item.Bytes || (item.Kind == "file" && count != 1))
                    throw new InvalidDataException("备份缺失或大小不符: " + item.Name);
            }

            return jobs;
        }

        private RestoreResult RestoreCore(BackupManifest manifest, string backupPath, CancellationToken token,
            IProgress<BackupProgress> progress, RestorePreview expected, bool previewOnly)
        {
            string restoreId = Guid.NewGuid().ToString("N");
            string safety = RestoreSafetyPath(restoreId);
            if (previewOnly)
            {
                if (!Same(Path.GetDirectoryName(Full(backupPath)), BackupRoot))
                    throw new InvalidDataException("备份来源或版本不匹配");
                expected.BackupPath = Full(backupPath);
                expected.ProfilePath = Full(profileDir);
                expected.HomePath = Full(dshHome);
                expected.ManifestFileHash = CheckRestoreManifest(manifest, backupPath);
                expected.ManifestValueHash = RestoreManifestValueHash(manifest);
            }
            if (previewOnly)
            {
                var previewJobs = PrepareRestoreJobs(manifest, backupPath, safety, token);
                foreach (var (target, job) in previewJobs)
                {
                    token.ThrowIfCancellationRequested();
                    expected.Files.Add(target, (ExistingRestoreHash(target), job.hash));
                }
                DescribeRestore(expected, manifest, previewJobs, token);
                token.ThrowIfCancellationRequested();
                if (CheckRestoreManifest(manifest, backupPath) != expected.ManifestFileHash)
                    throw new IOException("备份清单在预览期间发生变化，请重新预览。");
                return null;
            }
            using var profileLock = DshExternalTools.ToolboxWriteLock.Profile(profileDir);
            using var workspaceLock = DshExternalTools.ToolboxWriteLock.Workspace(dshHome);
            if (DshExternalTools.ManifestStore.DshProcessCount() != 0)
                throw new InvalidOperationException("请先退出 DSH。");
            var jobs = PrepareRestoreJobs(manifest, backupPath, safety, token);
            if (expected != null)
            {
                token.ThrowIfCancellationRequested();
                if (!Same(expected.BackupPath, backupPath) || !Same(expected.ProfilePath, profileDir) ||
                    !Same(expected.HomePath, dshHome) || expected.ManifestValueHash != RestoreManifestValueHash(manifest) ||
                    expected.ManifestFileHash != CheckRestoreManifest(manifest, backupPath))
                    throw new IOException("备份或恢复目标已变化，请重新预览。");
                if (jobs.Count != expected.Files.Count) throw new IOException("恢复清单已变化。");
                foreach (var (target, job) in jobs.ToArray())
                {
                    token.ThrowIfCancellationRequested();
                    if (!expected.Files.TryGetValue(target, out var reviewed) || reviewed.Saved != job.hash ||
                        Directory.Exists(target) || reviewed.Existing != (File.Exists(target) ? Hash(target) : null))
                        throw new IOException("文件在预览后发生变化，请重新检查: " + target);
                    if (reviewed.Existing == reviewed.Saved) jobs.Remove(target);
                }
            }
            Directory.CreateDirectory(safety);
            var originals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (target, job) in jobs)
            {
                token.ThrowIfCancellationRequested();
                if (Directory.Exists(target)) throw new IOException("目标为目录: " + target);
                string hash = File.Exists(target) ? Hash(target) : null;
                if (expected != null && (!expected.Files.TryGetValue(target, out var reviewed) ||
                    reviewed.Existing != hash || reviewed.Saved != job.hash))
                    throw new IOException("文件在预览后发生变化，请重新检查: " + target);
                if (hash == null) continue;
                Install(target, job.copy, hash);
                originals.Add(target, hash);
            }
            var journal = BeginRestoreJournal(restoreId, manifest, backupPath, jobs, originals);
            int written = 0;
            try
            {
                foreach (var (target, job) in jobs)
                {
                    token.ThrowIfCancellationRequested();
                    if (DshExternalTools.ManifestStore.DshProcessCount() != 0)
                        throw new InvalidOperationException("恢复期间 DSH 启动，请先退出 DSH。");
                    CheckPath(target);
                    originals.TryGetValue(target, out var hash);
                    Install(job.source, target, job.hash, hash);
                    written++;
                    RestoreJournalCheckpoint?.Invoke("file-written");
                    progress?.Report(new BackupProgress { Phase = "restore", Current = target, FilesDone = written, FilesTotal = jobs.Count });
                    token.ThrowIfCancellationRequested();
                }
                if (DshExternalTools.ManifestStore.DshProcessCount() != 0)
                    throw new InvalidOperationException("恢复期间 DSH 启动，请先退出 DSH。");
                journal.Committed = true;
                WriteRestoreMarker(WorkspaceRestoreMarker, journal, false);
                RestoreJournalCheckpoint?.Invoke("restore-committed");
            }
            catch (Exception error)
            {
                try
                {
                    // The persisted home marker is authoritative if the commit
                    // write succeeded but the worker was interrupted afterwards.
                    if (ResolveRestoreJournal(ReadRestoreJournal(), jobs))
                        return new RestoreResult { Files = written, SafetyPath = safety };
                }
                catch (Exception recovery)
                {
                    throw new AggregateException("备份恢复未完成，请检查恢复记录及安全副本：" + safety, error, recovery);
                }
                if (error is OperationCanceledException) throw;
                throw new IOException(error.Message + "\n已写入 " + written + "，已核对回滚。\n安全副本: " + safety, error);
            }
            if (!ResolveRestoreJournal(journal, jobs)) throw new IOException("全量备份恢复未提交，已恢复原状态。");
            return new RestoreResult { Files = written, SafetyPath = safety };
        }

        private static long GetFreeSpace(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                return string.IsNullOrEmpty(root) ? 0 : new DriveInfo(root).AvailableFreeSpace;
            }
            catch { return 0; }
        }

        private static string SafeId(string value)
        {
            StringBuilder builder = new StringBuilder();
            foreach (char c in value)
            {
                if (char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.') builder.Append(c);
                else builder.Append('_');
            }
            return builder.Length == 0 ? "item" : builder.ToString();
        }
    }
}
