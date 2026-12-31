using System;
using WpfShell;

internal static class BridgeCenterChecks
{
    internal static void Run()
    {
        static void Check(bool value, string name)
        {
            if (!value) throw new InvalidOperationException(name);
            Console.WriteLine("PASS bridge center: " + name);
        }
        var target = new BridgeCenterTarget("C:/fixture", "manifest-a", "1.5.4", true, true, false);
        Check(BridgeCenterRules.CanInstall(target, "1.5.5"), "older installation can update");
        Check(!BridgeCenterRules.CanInstall(target with { Version = "2.0.0" }, "1.5.5"), "newer installation cannot downgrade");
        Check(!BridgeCenterRules.CanInstall(target with { Version = "1.5.5" }, "1.5.5") &&
            BridgeCenterRules.CanInstall(target with { Version = "1.5.5", Intact = false }, "1.5.5"), "repair requires damaged files");
        Check(!BridgeCenterRules.CanInstall(target with { Version = null, Intact = false }, "1.5.5"), "unknown installed version is protected");
        Check(BridgeCenterRules.CanReinstall(target with { Version = "1.5.5" }, "1.5.5") &&
            !BridgeCenterRules.CanReinstall(target with { Version = "2.0.0" }, "1.5.5"), "explicit reinstall cannot downgrade");
        Check(BridgeCenterRules.SameTarget(target, target with { Profile = "c:/FIXTURE" }) &&
            !BridgeCenterRules.SameTarget(target, target with { Fingerprint = "manifest-b" }) &&
            !BridgeCenterRules.SameTarget(target, target with { Profile = "C:/other" }), "confirmation binds profile and file identity");
        Check(!BridgeCenterRules.CanExecute(target, target, 1) && BridgeCenterRules.CanExecute(target, target, 0), "running DSH blocks writes");
        Check(!BridgeCenterRules.CanExecute(target, target with { Migrate = true }, 0), "migration changes invalidate confirmation");
        Check(BridgeCenterRules.CanInstall(target with { Version = null, Missing = true, Intact = false }, "1.5.5"),
            "missing package with stale registration is repairable");
        Check(!BridgeCenterRules.CanRemove(target with { Standalone = true }) && BridgeCenterRules.CanRemove(target),
            "independent plugin directories cannot be uninstalled as links");
        const string rc = "1.6.0-rc.1";
        Check(BridgeCenterRules.CanInstall(target with { Version = "1.5.5" }, rc) &&
            BridgeCenterRules.CanInstall(target with { Version = rc }, "1.6.0"), "stable to RC and RC to stable upgrades");
        Check(!BridgeCenterRules.CanReinstall(target with { Version = "1.6.0" }, rc) &&
            !BridgeCenterRules.CanInstall(target with { Version = "1.6.0-rc.10" }, "1.6.0-rc.2"), "RC never downgrades a stable or newer RC");
        Check(BridgeCenterRules.CanReinstall(target with { Version = rc }, rc) &&
            !BridgeCenterRules.CanInstall(target with { Version = "1.6.0-rc.x" }, rc), "same RC repair and unknown versions blocked");
        const string preview = "preview1-fix1";
        Check(BridgeCenterRules.CanInstall(target with { Version = "1.5.5" }, preview) &&
            BridgeCenterRules.CanReinstall(target with { Version = preview }, preview), "technical preview installs over stable and repairs itself");
        Check(BridgeCenterRules.CanInstall(target with { Version = preview }, rc) &&
            BridgeCenterRules.CanInstall(target with { Version = rc }, preview) &&
            BridgeCenterRules.CanInstall(target with { Version = "1.6.0-preview.1" }, preview) &&
            !BridgeCenterRules.CanInstall(target with { Version = preview }, preview), "technical previews have no core and only same-version intact bridge is skipped");
        Check(!BridgeCenterRules.CanInstall(target with { Version = "preview10" }, "preview2") &&
            !BridgeCenterRules.CanReinstall(target with { Version = "preview2" }, preview) &&
            !BridgeCenterRules.CanInstall(target with { Version = "preview.x" }, preview) &&
            !BridgeCenterRules.CanInstall(target with { Version = "unknown" }, preview), "numeric preview order and unknown versions blocked");
        Check(BridgeCenterRules.CanInstall(target with { Version = "preview1" }, preview) &&
            BridgeCenterRules.CanReinstall(target with { Version = "preview1" }, preview) &&
            !BridgeCenterRules.CanInstall(target with { Version = "preview1-fix2" }, preview) &&
            BridgeCenterRules.CanInstall(target with { Version = preview }, "preview2"), "preview fix orders after its base and before the next preview");
        Check(BridgeCenterRules.CanInstall(target with { Version = preview }, "preview1-fix1-beta2") &&
            !BridgeCenterRules.CanInstall(target with { Version = "preview1-fix1-beta2" }, preview) &&
            BridgeCenterRules.CanInstall(target with { Version = "preview1fix1" }, preview), "preview beta orders after its fix base, legacy compact identifiers still parse");
        Check(BridgeCenterRules.CanInstall(target with { Version = "1.6.0-preview.1" }, "1.6.0-rc.1") &&
            !BridgeCenterRules.CanInstall(target with { Version = "1.6.0-rc.1" }, "1.6.0-preview.1") &&
            !BridgeCenterRules.CanInstall(target with { Version = "1.6.0" }, "1.6.0-preview.1"), "legacy SemVer previews still order below RC and stable");
        var loads = new BridgeCenterLoads();
        int first = loads.Begin(), second = loads.Begin();
        Check(!loads.IsCurrent(first) && loads.IsCurrent(second), "latest refresh wins");
        loads.Close();
        Check(!loads.IsCurrent(second), "closed window rejects callbacks");
    }
}
