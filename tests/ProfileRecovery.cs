using DshExternalTools;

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
        Directory.CreateDirectory(store.BackupDir);
        var nested = Directory.CreateDirectory(Path.Combine(store.BackupDir, "other")).FullName;
        string copy = Path.Combine(nested, "package.backup-other.json");
        File.WriteAllText(copy, valid);
        Check(Refused(() => store.RestoreBackup(copy, false)), "only restore direct profile history entries");

        string patch = Path.Combine(store.ProfileDir, "cordis.patch.yml");
        File.WriteAllText(patch, "first");
        store.ResetPatchLayer();
        File.WriteAllText(patch, "second");
        bool twice = !Refused(store.ResetPatchLayer);
        Check(twice && File.ReadAllText(patch).Trim() == "[]" &&
            Directory.GetFiles(store.BackupDir, "cordis.patch-*.yml").Select(File.ReadAllText).Order().SequenceEqual(["first","second"]),
            "rapid patch resets preserve both originals");

        string one = store.BackupManifest("before test");
        string two = store.BackupManifest("second test");
        var history = store.ListBackups().ToDictionary(x => x.Path);
        Check(history[one].Reason == "before test" && history[two].Reason == "second test",
            "profile history retains previous and latest backup reasons");
        Check(Refused(() => store.WriteManifest("{}", "stale")) && File.ReadAllText(store.ManifestPath) == valid &&
            !Directory.EnumerateFiles(store.ProfileDir, "*.tmp").Any(), "stale writes preserve disk state and clean staging");
        // Large original keeps the final read open long enough to exercise competing writers.
        var original = valid + new string(' ', 2 * 1024 * 1024);
        File.WriteAllText(store.ManifestPath, original);
        using (var ready = new Barrier(2))
        {
            Task<bool> Writer(string value) => Task.Factory.StartNew(() =>
            {
                var instance = new ManifestStore(store.ProfileDir);
                if (!ready.SignalAndWait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                return !Refused(() => instance.WriteManifest(value, original));
            }, TaskCreationOptions.LongRunning);
            var first = Writer(valid);
            var second = Writer(valid + Environment.NewLine);
            Check(first.Result != second.Result && File.ReadAllText(store.ManifestPath) == (first.Result ? valid : valid + Environment.NewLine) &&
                !Directory.EnumerateFiles(store.ProfileDir, "*.tmp").Any(), "one winner when two editors commit the same revision");
        }
        store.SetEnabled("extra", false, false);
        store.RestoreBackup(one, false);
        Check(store.GetBundles(store.ReadDoc()).SequenceEqual(["@deepseek-ai/dsh-base","extra"]),
            "restore a verified direct history entry");
        store.EnterSafeMode(false);
        var record = File.ReadAllText(store.SafeModePath);
        File.WriteAllText(store.SafeModePath, "{}");
        Check(Refused(() => store.ExitSafeMode(false)) && File.Exists(store.SafeModePath),
            "incomplete recovery record is not discarded");
        File.WriteAllText(store.SafeModePath, record);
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
