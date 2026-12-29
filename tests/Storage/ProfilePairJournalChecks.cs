using System.Diagnostics;
using System.Text;
using DshExternalTools;

internal static class ProfilePairJournalChecks
{
    private const int CrashCode = 75;
    private static readonly byte[] Before = new byte[] { 0xef, 0xbb, 0xbf }.Concat(Encoding.UTF8.GetBytes("{\"fixture\":\"old\"}\r\n")).ToArray();
    private static readonly byte[] After = Encoding.UTF8.GetBytes("{\"fixture\":\"new\"}\n");
    private static readonly byte[] OldRecord = Encoding.UTF8.GetBytes("{\"old\":true}");
    private static readonly byte[] NewRecord = Encoding.UTF8.GetBytes("{\"new\":true}");

    private sealed class Fixture(string profile)
    {
        internal string Profile => profile;
        internal string Manifest => Path.Combine(Profile, "package.json");
        internal string Record => Path.Combine(Profile, ".dsh-external-tools", "safe-mode.json");
        internal string Marker => ToolboxWriteLock.ProfileManifestJournal(Profile);
        internal void Set(string path, byte[] value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (value == null) { if (File.Exists(path)) File.Delete(path); }
            else File.WriteAllBytes(path, value);
        }
        internal bool Matches(string path, byte[] value) => value == null ? !File.Exists(path) :
            File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(value);
    }

    internal static int Child(string profile, string phase)
    {
        var f = new Fixture(profile);
        f.Set(f.Manifest, Before);
        byte[] oldRecord = phase == "enter" || phase == "enter-committed" ? null : OldRecord;
        byte[] newRecord = phase == "exit" ? null : NewRecord;
        f.Set(f.Record, oldRecord);
        using var lease = ToolboxWriteLock.Profile(profile);
        var journal = ProfilePairJournal.Begin(profile, Before, After, oldRecord, newRecord);
        if (phase == "enter")
        {
            f.Set(f.Record, newRecord);
            Environment.Exit(CrashCode);
        }
        f.Set(f.Manifest, After);
        if (phase == "exit" || phase == "bisect") Environment.Exit(CrashCode);
        f.Set(f.Record, newRecord);
        journal.MarkCommitted();
        Environment.Exit(CrashCode);
        return 1;
    }

    private static Fixture Crash(string root, string phase)
    {
        var start = StorageChild.StartInfo("--profile-pair-crash", root);
        start.ArgumentList.Add(phase);
        using var child = Process.Start(start) ?? throw new IOException("Could not start profile fixture");
        if (!child.WaitForExit(30000)) { child.Kill(); throw new TimeoutException("Profile fixture timed out."); }
        if (child.ExitCode != CrashCode) throw new IOException("Profile checkpoint was not reached: " + child.ExitCode);
        return new Fixture(root);
    }

    private static bool Resolve(Fixture f)
    {
        using var lease = ToolboxWriteLock.Profile(f.Profile, allowPendingManifest: true);
        return ProfilePairJournal.Resolve(f.Profile);
    }

    private static bool Rejected(Action act)
    {
        try { act(); return false; }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { return true; }
    }

    internal static void Run(string root, Action<bool, string> check)
    {
        foreach (string phase in new[] { "enter", "exit", "bisect" })
        {
            var f = Crash(Path.Combine(root, phase), phase);
            check(ProfilePairJournal.HasPending(f.Profile) && Rejected(() => { using var blocked = ToolboxWriteLock.Profile(f.Profile); }),
                "interrupted safe-mode " + phase + " blocks other profile writers");
            check(!Resolve(f) && f.Matches(f.Manifest, Before) &&
                f.Matches(f.Record, phase == "enter" ? null : OldRecord) && !ProfilePairJournal.HasPending(f.Profile),
                "interrupted safe-mode " + phase + " restores both files and exact BOM");
        }
        var committed = Crash(Path.Combine(root, "committed"), "enter-committed");
        check(Resolve(committed) && committed.Matches(committed.Manifest, After) &&
            committed.Matches(committed.Record, NewRecord) && !ProfilePairJournal.HasPending(committed.Profile),
            "committed profile edit is verified after real process exit");
        var conflict = Crash(Path.Combine(root, "conflict"), "bisect");
        var external = Encoding.UTF8.GetBytes("external record");
        conflict.Set(conflict.Record, external);
        check(Rejected(() => Resolve(conflict)) && ProfilePairJournal.HasPending(conflict.Profile) &&
            conflict.Matches(conflict.Manifest, After) && conflict.Matches(conflict.Record, external),
            "unrelated safe-mode change prevents any profile rollback");
        var damaged = Crash(Path.Combine(root, "damaged"), "exit");
        var bytes = File.ReadAllBytes(damaged.Marker);
        bytes[bytes.Length - 1] ^= 1;
        File.WriteAllBytes(damaged.Marker, bytes);
        check(Rejected(() => Resolve(damaged)) && ProfilePairJournal.HasPending(damaged.Profile) &&
            damaged.Matches(damaged.Manifest, After) && damaged.Matches(damaged.Record, OldRecord),
            "configuration recovery refuses a damaged journal without touching files");
    }
}
