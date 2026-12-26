using System.Text.Json;
using System.Diagnostics;
using WpfShell;
using DshExternalTools;

static class StorageChild
{
    internal static ProcessStartInfo StartInfo(string command, string root)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
        };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
            start.ArgumentList.Add(typeof(StorageChild).Assembly.Location);
        start.ArgumentList.Add(command);
        start.ArgumentList.Add(root);
        return start;
    }
}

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
        plan.Keep = 10;
        plan.LimitMB = 1;
        newer.TotalBytes = older.TotalBytes = long.MaxValue;
        check(plan.Expired([older, newer, manual], DateTimeOffset.Now).SequenceEqual([older]),
            "size limit keeps newest even when totals exceed a signed 64-bit counter");
        var legacy = new BackupManifest { BackupFolder = "old", CreatedAt = "2025-08-01" };
        plan.LimitMB = 0;
        plan.Days = 30;
        check(plan.Expired([legacy, newer, manual], DateTimeOffset.Parse("2025-11-03T12:00:00Z")).SequenceEqual([legacy]),
            "age limit handles legacy date-only manifests and ignores manual backups");
        plan.Keep = 1;
        plan.Days = 0;
        plan.Automatic.Clear();
        void Save() => File.WriteAllText(file, JsonSerializer.Serialize(plan));
        const string good = """{"dsh":{"profile":{"bundles":[]}}}""";
        File.WriteAllText(package, good);
        plan.Keep = 0;
        Save();
        BackupSchedule.Tick();
        check(BackupSchedule.LastError != null && !Directory.Exists(folder), "invalid retention refuses to run");
        plan.Keep = 1;
        Save();
        ManifestStore.Running = 1;
        BackupSchedule.Tick();
        check(!Directory.Exists(folder), "schedule defers while DSH is running");
        ManifestStore.Running = 0;
        // Pause another instance after it has read the due schedule.
        var start = StorageChild.StartInfo("--schedule-child", root);
        using (var child = Process.Start(start))
        {
            try
            {
                if (child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult() != "loaded")
                    throw new Exception("Schedule child did not load");
                BackupSchedule.Tick();
            }
            finally
            {
                child.StandardInput.Close();
                if (!child.WaitForExit(15000)) { child.Kill(); throw new TimeoutException(); }
            }
            check(child.ExitCode == 0 && FullBackupService.ListBackups(profile, folder).Count == 1,
                "two running instances create one scheduled snapshot without orphans");
        }
        BackupSchedule.Tick();
        var stale = BackupSchedule.Load();
        plan.UpdateSettings(profile, folder, 2, 1, 0, 0);
        try { stale.UpdateSettings(profile, folder, 3, 1, 0, 0); }
        catch (IOException) { }
        plan = BackupSchedule.Load();
        check(plan.Hours == 2 && plan.Automatic.Count == 1 && plan.Last != default,
            "stale dialog cannot overwrite settings and recent run history survives a save");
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
