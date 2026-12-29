using System;
using WpfShell;

internal static class HudViewModelChecks
{
    internal static void Run()
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            Console.WriteLine("PASS HUD model: " + name);
        }
        var model = new HudViewModel();
        Check(HudViewModel.CanUseLiveActions(true, false) && !HudViewModel.CanUseLiveActions(false, false) &&
            !HudViewModel.CanUseLiveActions(true, true), "live actions require an open connected HUD");
        model.Select("a");
        var selection = model.Selection;
        var first = model.BeginHistory();
        model.Select("b");
        model.Select("a");
        Check(!model.IsCurrent(selection) && !model.CanApplyHistory(first), "A-B-A invalidates old work");
        var second = model.BeginHistory();
        var third = model.BeginHistory();
        Check(!model.CanApplyHistory(second) && model.CanApplyHistory(third), "latest history request wins");
        model.CurrentLiveEvent();
        Check(!model.CanApplyHistory(third), "live stream prevents historical overwrite");
        var cat1 = model.BeginCatalog();
        var cat2 = model.BeginCatalog();
        Check(!model.CanApplyCatalog(cat1) && model.CanApplyCatalog(cat2), "latest catalog wins");
        Check(!model.IsCurrentSession("b") && model.IsCurrentSession("a"), "status recipient isolated");
        var request = new object();
        Check(!HudViewModel.CanAnswer(new object(), request, 1000, 800, true, true), "replaced approval cannot be answered");
        Check(!HudViewModel.CanAnswer(request, request, 0, 800, true, true) &&
            !HudViewModel.CanAnswer(request, request, 1000, 499, true, true), "expired and accidental click rejected");
        Check(!HudViewModel.CanAnswer(request, request, 1000, 500, true, false) &&
            HudViewModel.CanAnswer(request, request, 1000, 500, false, false), "unverified source cannot be approved");
        Check(HudViewModel.CanAnswer(request, request, 1000, 500, true, true), "current reviewed approval accepted");
        var final = model.BeginHistory();
        model.Close();
        Check(!model.CanApplyHistory(final) && !model.CanApplyCatalog(cat2) && !model.IsCurrentSession("a"), "closed HUD drops read callbacks");
    }
}
