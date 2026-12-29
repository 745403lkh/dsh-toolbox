using System;
using System.Linq;
using WpfShell;

internal static class MaintenanceViewModelChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS maintenance model: " + name);
        }
        string profile = "D:/profile";
        var lease = new PageLease();
        var gate = new MaintenanceCommandGate(lease, profile, () => profile);
        int count = 0;
        Check(gate.TryRun(() => { count++; Check(!gate.TryRun(() => count++), "modal reentrancy blocked"); }) && count == 1 && gate.TryRun(() => count++), "write gate released after completion");
        profile = "D:/new";
        Check(!gate.IsCurrent && !gate.TryRun(() => count++), "profile switch invalidates old command");
        profile = "d:/PROFILE";
        lease.End();
        Check(!gate.TryRun(() => count++), "detached page cannot run commands");
        var items = new[] { new RepairItem("session", "Session", "Messages"), new RepairItem("backup", "Backup", "Restore") };
        Check(RepairPageModel.Filter(items, "  restore ").Single().Id == "backup" && RepairPageModel.Filter(items, null).Count() == 2, "repair filters title and description");
        var instance = new object();
        Check(ManagedWebState.SameService(instance, instance) && !ManagedWebState.SameService(instance, new object()) && !ManagedWebState.SameService(null, null), "stop confirms the same managed process instance");
        var pending = new ManagedWebState(true, true, null);
        Check(!pending.CanStart && pending.CanStop && !pending.CanOpen && new ManagedWebState(true, true, "http://localhost:42").CanOpen && !new ManagedWebState(false, true, "http://localhost:42").CanOpen, "Web buttons reflect running state and address");
        var process = new DshProcessIdentity(42, DateTime.UtcNow);
        Check(process == process with { } && process != process with { StartedUtc = process.StartedUtc.AddSeconds(1) } &&
            process != process with { Id = 43 }, "process confirmation excludes restarted or reused process IDs");
        var install = new InstallerIdentity("1.5", "D:/app.exe", true);
        Check(install.Matches(new InstallerIdentity("1.5", "d:/APP.exe", true)) && !install.Matches(install with { Version = "1.6" }) && !install.Matches(install with { Allowed = false }), "installer approval bound to current installation");
        var file = new InstallerFile("D:/installer.exe", 20, DateTime.UtcNow);
        Check(file.Matches(file) && !file.Matches(file with { Length = 22 }) && !file.Matches(file with { LastWriteUtc = file.LastWriteUtc.AddSeconds(1) }), "installer file metadata drift rejected");
    }
}
