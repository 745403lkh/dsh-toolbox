using System.Text.Json;
using WpfShell;
using DshExternalTools;

static class ScheduleChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        BridgeClient.StateDirectory = root;
        var file = Path.Combine(root, "schedule.json");
        var profile = Directory.CreateDirectory(Path.Combine(root, "profiles", "demo")).FullName;
        var package = Path.Combine(profile, "package.json");
        var folder = Path.Combine(root, "backups");
        var plan = new BackupSchedule { Profile = profile, Folder = folder, Hours = 1, Keep = 1 };
        var older = new BackupManifest { BackupFolder = "old", CreatedAt = "2025-11-02T01:50:00-04:00" };
        var newer = new BackupManifest { BackupFolder = "new", CreatedAt = "2025-11-02T01:10:00-05:00" };
        var unknown = new BackupManifest { BackupFolder = "unknown", CreatedAt = "unknown" };
        var manual = new BackupManifest { BackupFolder = "manual", CreatedAt = "2025-08-01" };
        plan.Automatic.AddRange(["old", "new", "unknown"]);
        check(plan.Expired([older, newer, manual], DateTimeOffset.Now).SequenceEqual([older]),
            "retention compares instants across DST fallback");
        check(plan.Expired([older, newer, unknown, manual], DateTimeOffset.Now).SequenceEqual([older]),
            "unknown dates neither displace valid snapshots nor qualify for cleanup");
        plan.Automatic.Clear();
        void Save() => File.WriteAllText(file, JsonSerializer.Serialize(plan));
        const string good = """{"dsh":{"profile":{"bundles":[]}}}""";
        File.WriteAllText(package, good);
        Save();
        ManifestStore.Running = 1;
        BackupSchedule.Tick();
        check(!Directory.Exists(folder), "schedule defers while DSH is running");
        ManifestStore.Running = 0;
        BackupSchedule.Tick();
        plan = BackupSchedule.Load();
        var first = plan.Automatic.Single();
        check(Directory.Exists(first) && !plan.Due(DateTimeOffset.Now), "scheduled snapshot saved and tracked");
        plan.Last = default;
        Save();
        File.WriteAllText(package, "{}");
        BackupSchedule.Tick();
        check(Directory.Exists(first) && BackupSchedule.LastError != null,
            "unrestorable profile cannot evict last good snapshot");
        plan = BackupSchedule.Load();
        plan.Last = default;
        Save();
        File.WriteAllText(package, good);
        BackupSchedule.Tick();
        check(!Directory.Exists(first) && BackupSchedule.Load().Automatic.Count == 1 && BackupSchedule.LastError == null,
            "cleanup resumes after profile recovery");
    }
}
