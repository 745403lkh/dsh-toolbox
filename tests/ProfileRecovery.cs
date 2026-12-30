using DshExternalTools;
using WpfShell;

static class ProfileRecovery
{
    internal static void Run(string root)
    {
        int failures = 0;
        void Check(bool ok, string name)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
        }
        bool Refused(Action action)
        {
            try { action(); return false; }
            catch (Exception e) when (e is IOException or InvalidOperationException or InvalidDataException) { return true; }
        }
        var store = new ManifestStore(Directory.CreateDirectory(Path.Combine(root, "profile")).FullName);
        var malformed = """{"dependencies":{"extra":"1"},"dsh":{"profile":{"bundles":"invalid"}}}""";
        File.WriteAllText(store.ManifestPath, malformed);
        Check(Refused(() => store.SetEnabled("extra", true, false)) && File.ReadAllText(store.ManifestPath) == malformed,
            "invalid startup list is never replaced on enable");
        var mixed = """{"dsh":{"profile":{"bundles":["@deepseek-ai/dsh-base","extra",42]}}}""";
        File.WriteAllText(store.ManifestPath, mixed);
        Check(Refused(() => store.EnterSafeMode(false)) && !File.Exists(store.SafeModePath) && File.ReadAllText(store.ManifestPath) == mixed,
            "safe mode preserves unrecognized entries by refusing the edit");
        var valid = """{"dependencies":{"extra":"1"},"dsh":{"profile":{"bundles":["@deepseek-ai/dsh-base","extra"]}}}""";
        File.WriteAllText(store.ManifestPath, valid);
        Check(Refused(() => store.EnterSafeMode(false, "stale confirmed manifest")) &&
            File.ReadAllText(store.ManifestPath) == valid && !File.Exists(store.SafeModePath),
            "safe mode rejects a stale reviewed startup list");
        string oldStateDir = Environment.GetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR");
        string oldHome = Environment.GetEnvironmentVariable("DSH_HOME");
        string oldProfile = Environment.GetEnvironmentVariable("DSH_PROFILE_DIR");
        try
        {
            var firstState = Path.Combine(root, "scope-A");
            var secondState = Path.Combine(root, "scope-B");
            var home = Directory.CreateDirectory(Path.Combine(root, "scoped-home")).FullName;
            var envProfile = Directory.CreateDirectory(Path.Combine(home, "profiles", "desktop")).FullName;
            File.WriteAllText(Path.Combine(envProfile, "package.json"), "{}");
            Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", firstState);
            Environment.SetEnvironmentVariable("DSH_HOME", home);
            Environment.SetEnvironmentVariable("DSH_PROFILE_DIR", envProfile);
            ManifestStore.SaveProfile(store.ProfileDir);
            Check(File.Exists(Path.Combine(firstState, "profile.txt")) &&
                BridgeInstaller.DefaultProfile == store.ProfileDir, "bridge and shell respect a scoped saved profile");
            Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", secondState);
            Check(BridgeInstaller.DefaultProfile == envProfile && ManifestStore.ResolveProfile(null) == envProfile,
                "isolated profile selection does not leak across state scopes");
            var ownLog = Path.Combine(Directory.CreateDirectory(Path.Combine(home, "logs")).FullName, "test.log");
            File.WriteAllText(ownLog, "fixture");
            var logs = ManifestStore.FindLogFiles(envProfile);
            Check(logs.Count == 1 && logs[0] == ownLog, "custom DSH home reads only scoped logs");
        }
        finally
        {
            Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", oldStateDir);
            Environment.SetEnvironmentVariable("DSH_HOME", oldHome);
            Environment.SetEnvironmentVariable("DSH_PROFILE_DIR", oldProfile);
        }
        var context = new ProfileContext();
        context.Refresh(store.ProfileDir);
        Check(context.Snapshot?.ProfileDir == store.ProfileDir, "read profile without a window");
        var missing = Path.Combine(root, "profile-missing");
        context.Refresh(missing);
        Check(context.Store.ProfileDir == missing && context.Snapshot == null, "missing profile clears previous snapshot");
        context.Refresh(store.ProfileDir);
        var invalid = Directory.CreateDirectory(Path.Combine(root, "profile-invalid")).FullName;
        File.WriteAllText(Path.Combine(invalid, "package.json"), "{");
        try { context.Refresh(invalid); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or InvalidOperationException) { }
        Check(context.Store.ProfileDir == invalid && context.Snapshot == null, "broken profile clears previous snapshot");
        Directory.CreateDirectory(store.BackupDir);
        var nested = Directory.CreateDirectory(Path.Combine(store.BackupDir, "other")).FullName;
        string copy = Path.Combine(nested, "package.backup-other.json");
        File.WriteAllText(copy, valid);
        Check(Refused(() => store.RestoreBackup(copy, false)), "only restore direct profile history entries");

        string patch = Path.Combine(store.ProfileDir, "cordis.patch.yml");
        File.WriteAllText(patch, "first");
        var firstPatch = store.ReadPatchSnapshot();
        store.ResetPatchLayer();
        File.WriteAllText(patch, "second");
        Check(Refused(() => store.ResetPatchLayer(false, firstPatch, true)) && File.ReadAllText(patch) == "second" &&
            Directory.GetFiles(store.BackupDir, "cordis.patch-*.yml").Length == 1,
            "reviewed patch drift refuses replacement before backup");
        bool twice = !Refused(store.ResetPatchLayer);
        Check(twice && File.ReadAllText(patch).Trim() == "[]" &&
            Directory.GetFiles(store.BackupDir, "cordis.patch-*.yml").Select(File.ReadAllText).Order().SequenceEqual(["first","second"]),
            "rapid patch resets preserve both originals");

        string one = store.BackupManifest("before test");
        string two = store.BackupManifest("second test");
        var plan = new ProfileRestorePlan(store, one);
        File.WriteAllText(store.ManifestPath, valid + " ");
        Check(Refused(() => plan.Apply(false)) && File.ReadAllText(store.ManifestPath) == valid + " ",
            "restore rejects changed profile after preview");
        File.WriteAllText(store.ManifestPath, valid);
        File.WriteAllText(one, valid + " ");
        Check(Refused(() => plan.Apply(false)) && File.ReadAllText(store.ManifestPath) == valid &&
            store.ListBackups().Count == 2, "restore rejects changed backup before writing");
        File.WriteAllText(one, valid);
        var reviewed = File.ReadAllBytes(two);
        var replacement = valid.Replace("extra", "other");
        File.WriteAllText(two, replacement);
        Check(Refused(() => store.DeleteBackup(two, reviewed)) && File.ReadAllText(two) == replacement,
            "same-size replacement is not deleted after confirmation");
        File.WriteAllText(two, valid);
        var history = store.ListBackups().ToDictionary(x => x.Path);
        Check(history[one].Reason == "before test" && history[two].Reason == "second test",
            "profile history retains previous and latest backup reasons");
        Check(Refused(() => store.CommitManifest("stale", valid, "stale test", false)) && File.ReadAllText(store.ManifestPath) == valid &&
            store.ListBackups().Count == 2 && !Directory.EnumerateFiles(store.ProfileDir, "*.tmp").Any(),
            "stale writes preserve disk state without creating history");
        using (ToolboxWriteLock.Profile(store.ProfileDir))
        {
            Check(Refused(() => store.CommitManifest(valid, valid + " ", "busy", true)) &&
                Refused(() => store.BackupManifest()) && Refused(store.ResetPatchLayer) && Refused(() => store.DeleteBackup(two, reviewed)) &&
                store.ListBackups().Count == 2 && Directory.GetFiles(store.BackupDir, "cordis.patch-*.yml").Length == 2,
                "busy profile blocks forced edits, backups and patch resets before creating history");
        }
        store.DeleteBackup(two, reviewed);
        Check(!File.Exists(two) && File.Exists(one), "retry removes only the reviewed backup");
        // Large original keeps the final read open long enough to exercise competing writers.
        var original = valid + new string(' ', 2 * 1024 * 1024);
        File.WriteAllText(store.ManifestPath, original);
        using (var ready = new Barrier(2))
        {
            Task<bool> Writer(string value) => Task.Factory.StartNew(() =>
            {
                var instance = new ManifestStore(store.ProfileDir);
                if (!ready.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                return !Refused(() => instance.CommitManifest(original, value, "concurrent edit", false));
            }, TaskCreationOptions.LongRunning);
            var first = Writer(valid);
            var second = Writer(valid + Environment.NewLine);
            Check(first.Result != second.Result && File.ReadAllText(store.ManifestPath) == (first.Result ? valid : valid + Environment.NewLine) &&
                !Directory.EnumerateFiles(store.ProfileDir, "*.tmp").Any(), "one winner when two editors commit the same revision");
            var captures = store.ListBackups().Where(b => b.Reason == "concurrent edit").ToArray();
            Check(captures.Length == 1 && File.ReadAllText(captures[0].Path) == original,
                "only the winning edit backs up the replaced revision");
        }
        store.SetEnabled("extra", false, false);
        string beforeRestore = File.ReadAllText(store.ManifestPath);
        var restore = new ProfileRestorePlan(store, one);
        Check((restore.Summary.Contains("启用：extra") || restore.Summary.Contains("Enable: extra")) &&
            File.ReadAllText(store.ManifestPath) == beforeRestore, "restore preview names the plugin to enable without writing");
        restore.Apply(false);
        Check(store.GetBundles(store.ReadDoc()).SequenceEqual(["@deepseek-ai/dsh-base","extra"]),
            "restore a verified direct history entry");
        store.EnterSafeMode(false);
        var record = File.ReadAllText(store.SafeModePath);
        var safe = File.ReadAllText(store.ManifestPath);
        var count = store.ListBackups().Count;
        Check(Refused(() => store.CommitManifest(safe, valid, "stale record", true, record + " ", record)) &&
            Refused(() => new ProfileChange(store, safe, valid).Apply(true)) && store.ListBackups().Count == count,
            "force does not bypass a stale recovery record or active safe mode");
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(store.ManifestPath, safe, new System.Text.UTF8Encoding(true));
            var bytes = File.ReadAllBytes(store.ManifestPath);
            using (File.Open(store.SafeModePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Check(Refused(() => store.ExitSafeMode(false)) && File.ReadAllBytes(store.ManifestPath).SequenceEqual(bytes) &&
                    File.ReadAllText(store.SafeModePath) == record && store.ListBackups().Count == count + 1 &&
                    store.ListBackups().Any(b => File.ReadAllBytes(b.Path).SequenceEqual(bytes)),
                    "failed safe-mode archive rolls back exact bytes and keeps a retryable record");
            }
        }
        File.WriteAllText(store.SafeModePath, "{}");
        Check(Refused(() => store.ExitSafeMode(false)) && File.Exists(store.SafeModePath),
            "incomplete recovery record is not discarded");
        File.WriteAllText(store.SafeModePath, record);
        Check(Refused(() => store.ExitSafeMode(false, store.ReadManifestText(), "stale confirmed record")) &&
            File.ReadAllText(store.SafeModePath) == record, "safe-mode exit rejects stale reviewed recovery record");
        store.ExitSafeMode(false);
        Check(!File.Exists(store.SafeModePath) && store.GetBundles(store.ReadDoc()).SequenceEqual(["@deepseek-ai/dsh-base","extra"]),
            "successful retry restores startup order and archives the record");
        var outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
        var redirected = new ManifestStore(Directory.CreateDirectory(Path.Combine(root, "redirected")).FullName);
        File.WriteAllText(redirected.ManifestPath, valid);
        if (OperatingSystem.IsWindows())
        {
            var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /v:off /c mklink /J \"%TEST_LINK%\" \"%TEST_TARGET%\"") { UseShellExecute = false };
            start.Environment["TEST_LINK"] = redirected.ToolsDir;
            start.Environment["TEST_TARGET"] = outside;
            using var process = System.Diagnostics.Process.Start(start);
            process.WaitForExit();
            if (process.ExitCode != 0) throw new IOException("Cannot create junction fixture");
        }
        else Directory.CreateSymbolicLink(redirected.ToolsDir, outside);
        try
        {
            Check(Refused(() => redirected.SetEnabled("extra", false, false)) &&
                File.ReadAllText(redirected.ManifestPath) == valid && !Directory.EnumerateFileSystemEntries(outside).Any(),
                "redirected tools directory stops edit before backup or log writes");
        }
        finally { Directory.Delete(redirected.ToolsDir); }
        if (!OperatingSystem.IsWindows())
        {
            var target = Path.Combine(outside, "original.yml");
            File.WriteAllText(target, "preserve");
            var link = Path.Combine(redirected.ProfileDir, "cordis.patch.yml");
            File.CreateSymbolicLink(link, target);
            Check(Refused(redirected.ResetPatchLayer) && File.ReadAllText(target) == "preserve", "do not truncate linked patch");
        }
        if (failures != 0) throw new Exception($"{failures} profile checks failed");
    }
}
