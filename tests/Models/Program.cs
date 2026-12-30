// Pure model and registry fixture checks. No runtime DSH calls are authorized.
internal static class ModelChecksEntryPoint
{
    private static void Main()
    {
        var enhanced = new WpfShell.MotionPreferences(WpfShell.MotionLevel.Enhanced);
        var stage = enhanced.Entry(WpfShell.MotionLevel.Enhanced, 3);
        if (stage.Delay <= 0 || stage.Distance < 16 || stage.Duration < 260 ||
            enhanced.Entry(WpfShell.MotionLevel.Enhanced, 40).Delay > 140 ||
            enhanced.Entry(WpfShell.MotionLevel.Light, 1).Distance != 0 ||
            enhanced.Entry(WpfShell.MotionLevel.Off, 1).Duration != 0 ||
            (enhanced with { Transitions = false }).Entry(WpfShell.MotionLevel.Enhanced, 1).Duration != 0)
            throw new Exception("Page motion must stagger, bound delays and respect reduced motion");
        Console.WriteLine("PASS page motion respects transition and accessibility limits");
        PageStateChecks.Run();
        FeatureViewModelChecks.Run();
        MaintenanceViewModelChecks.Run();
        SessionCommandChecks.Run();
        HudViewModelChecks.Run();
        BridgeCenterChecks.Run();
    }
}

namespace DshExternalTools
{
    internal static class Program { public const string Version = "fixture"; public const string DisplayVersion = "fixture"; }
    internal static class DshEnvironment { public const string InstalledVersion = "fixture"; }
    internal static class ManifestStore
    {
        public static List<string> ReadTail(string path, int count) => throw new InvalidOperationException("Model checks cannot read real DSH logs.");
        public static int DshProcessCount() => throw new InvalidOperationException("Model checks cannot inspect real DSH processes.");
    }
}
