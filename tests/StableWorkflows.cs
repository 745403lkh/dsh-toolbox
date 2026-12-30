using System.Windows;
using System.Windows.Controls;
using WpfShell;
using static WpfTestDriver;

internal static partial class AppearanceChecks
{
    private static void VerifyAbout(MainWindow shell, ThemeKind theme, Action<bool, string> check)
    {
        var page = AboutPage.Create();
        page.Measure(new Size(440, 580));
        page.Arrange(new Rect(0, 0, 440, 580));
        page.UpdateLayout();
        var labels = Descendants<TextBlock>(page).Where(t => t.ActualWidth > 0 && t.ActualHeight > 0).ToList();
        check(shell.Title is "DSH 工具箱 1.5.5" or "DSH Toolbox 1.5.5" &&
            labels.Any(t => t.Text == shell.Title) && labels.All(t => !t.Text.Contains("Preview 1")),
            theme + " stable title and About must show 1.5.5");
        var urls = labels.SelectMany(t => t.Inlines.OfType<System.Windows.Documents.Hyperlink>())
            .Select(link => link.NavigateUri?.AbsoluteUri).ToHashSet();
        const string owner = "https://github.com/Akivelli";
        check(urls.Contains(owner) && urls.Contains(owner + "/dsh-toolbox") &&
            urls.Contains(owner + "/dsh-toolbox/blob/main/LICENSE"),
            theme + " About links must use the current Akivelli repository, author and license");
    }

    private static void VerifyNoticeStack(MainWindow shell, Action<bool, string> check)
    {
        string[] warnings = ["First", "Second", "Third", "Fourth"];
        foreach (string warning in warnings) shell.ShowNotice(warning);
        IEnumerable<TextBlock> Messages() => Descendants<TextBlock>(shell.Notices)
            .Where(t => t.IsVisible && t.ActualHeight > 0 && warnings.Contains(t.Text));
        WaitUntil(() => Messages().Any(t => t.Text == "Fourth"));
        Capture(shell, "notices");
        var messages = Messages().OrderBy(t => t.TranslatePoint(new Point(), shell).Y).ToArray();
        check(messages.Select(t => t.Text).SequenceEqual(warnings.Skip(1)),
            "stable notices show only the three newest messages in order");
        var middle = messages[1];
        middle.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            Environment.TickCount, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.MouseUpEvent, Source = middle });
        WaitUntil(() => !Messages().Any(t => t.Text == "Third"));
        check(Messages().Select(t => t.Text).SequenceEqual(new[] { "Second", "Fourth" }),
            "dismissing the middle notice leaves both neighbours visible");
        Capture(shell, "notice-dismissed");
    }

    private static void VerifyMotionPersistence(Action<bool, string> check)
    {
        // DisplayOptions saves only when a real main window has valid restore bounds.
        var panel = MotionSettings.Create(() => { }, english: true);
        panel.Measure(new Size(390, 800));
        panel.Arrange(new Rect(0, 0, 390, panel.DesiredSize.Height));
        var option = Descendants<CheckBox>(panel).Single(c =>
            System.Windows.Automation.AutomationProperties.GetName(c) == "Page and dialog transitions");
        bool initial = option.IsChecked == true;
        foreach (bool desired in new[] { !initial, initial })
        {
            option.IsChecked = desired;
            option.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            DisplayOptions.Effects = DisplayOptions.Effects with { Transitions = !desired };
            DisplayOptions.LoadEffects();
            check(DisplayOptions.Effects.Transitions == desired, "reloaded transition preference " + desired);
        }
    }

}
