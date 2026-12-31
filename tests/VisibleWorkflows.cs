using System.Windows;
using System.Windows.Controls;
using WpfShell;
using static WpfTestDriver;

internal static partial class AppearanceChecks
{
    private static Rect Bounds(FrameworkElement item, FrameworkElement root) =>
        item.TransformToAncestor(root).TransformBounds(new Rect(item.RenderSize));

    private static bool Shows(DependencyObject root, string text) =>
        Descendants<TextBlock>(root).Any(t => t.IsVisible && t.ActualWidth > 0 && t.Text.Contains(text));

    private static IEnumerable<Button> Actions(Window window, string chinese, string english) =>
        Descendants<Button>(window).Where(b => b.IsVisible && (Equals(b.Content, chinese) || Equals(b.Content, english)));

    private static void VerifyAbout(MainWindow shell, ThemeKind theme, Action<bool, string> check)
    {
        var page = AboutPage.Create();
        page.Measure(new Size(440, 580));
        page.Arrange(new Rect(0, 0, 440, 580));
        page.UpdateLayout();
        // This five-theme pass lays out an unattached page. IsVisible is false until a window is shown.
        var labels = Descendants<TextBlock>(page).Where(t => t.ActualWidth > 0 && t.ActualHeight > 0).ToList();
        check(shell.Title.EndsWith("Preview 1 fix 1 beta 2") && !shell.Title.Contains("1.6.0") &&
            labels.Any(t => t.Text.Contains("WINDOWS") && t.Text.Contains("Preview 1 fix 1 beta 2")) &&
            labels.Any(t => t.Text == "Preview 1 fix 1 beta 2") && !labels.Any(t => t.Text.Contains("1.6.0")),
            theme + " title, About and bundled bridge must show Preview 1 fix 1 beta 2 without internal version");
        Rect Author(string login)
        {
            var link = Descendants<Button>(page).Single(b => Equals(b.ToolTip, "https://github.com/" + login));
            var label = Descendants<TextBlock>(link).Single(t => t.Text == "@" + login);
            var bounds = Bounds(link, page);
            check(link.IsEnabled && bounds.Width > 0 && bounds.Height > 0 &&
                bounds.Left >= 0 && bounds.Right <= page.ActualWidth + 1 &&
                bounds.Contains(Bounds(label, page)), theme + " compact About fits @" + login);
            return bounds;
        }
        check(!Author("Akivelli").IntersectsWith(Author("Youreger")), theme + " author links do not overlap");
    }

    // SessionLinkChecks just rejected a draft switch and then a missing session on Home.
    private static void VerifyNotice(MainWindow shell, Action<bool, string> check)
    {
        WaitUntil(() => Shows(shell.Notices, "未找到唯一匹配") || Shows(shell.Notices, "No unique local match"));
        Capture(shell, "notice");
        var root = (FrameworkElement)shell.Content;
        var texts = Descendants<TextBlock>(shell.Notices).Where(t => t.IsVisible && t.Text.Length > 1).ToList();
        check(texts.Count == 1 && (texts[0].Text.Contains("未找到唯一匹配") || texts[0].Text.Contains("No unique local match")),
            "only latest session warning is shown");
        var box = Bounds(texts.Single(), root);
        check(box.Height > 0 && box.Width > 0 && box.Right <= root.ActualWidth && box.Bottom <= root.ActualHeight &&
            root.ActualWidth - box.Right < 100 && root.ActualHeight - box.Bottom < 85,
            "session warning must be rendered at bottom right, actual " + box + " in " + root.RenderSize);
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

    private static void VerifyBridge(MainWindow shell, string sandbox, Action<bool, string> check)
    {
        var profile = Directory.CreateDirectory(Path.Combine(sandbox, "bridge-test")).FullName;
        var file = Path.Combine(profile, "package.json");
        const string valid = """{"dsh":{"profile":{"bundles":[]}}}""";
        File.WriteAllText(file, valid);
        var window = new BridgeCenterWindow(shell, () => profile);
        window.Show();
        try
        {
            var refresh = Actions(window, "刷新", "Refresh").Single();
            WaitUntil(() => refresh.IsEnabled && Shows(window, profile));
            check(Shows(window, "Preview 1 fix 1 beta 2") && !Shows(window, "1.6.0"), "bridge center displays Preview 1 fix 1 beta 2");
            Capture(window, "bridge");
            File.WriteAllText(file, "{}");
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => refresh.IsEnabled && (Shows(window, "无法读取配置") || Shows(window, "Cannot read profile")));
            check(!Actions(window, "安装桥接", "Install").Single().IsEnabled &&
                !Actions(window, "卸载", "Uninstall").Single().IsEnabled
                && !Shows(window, "Preview 1 fix 1 beta 2"), "invalid profile clears stale installation and blocks writes");
            Capture(window, "bridge-invalid");
            File.WriteAllText(file, valid);
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => refresh.IsEnabled && Shows(window, "Preview 1 fix 1 beta 2"));
            check(!Shows(window, "无法读取配置") && !Shows(window, "Cannot read profile") && File.ReadAllText(file) == valid,
                "refresh recovers after profile repair without writing");
            Capture(window, "bridge-recovered");
        }
        finally { window.Close(); }
    }

    private static void VerifyComparison(MainWindow shell, string sandbox, Action<bool, string> check)
    {
        string home = Path.Combine(sandbox, "comparison");
        string profile = Directory.CreateDirectory(Path.Combine(home, "profiles", "demo")).FullName;
        string package = Path.Combine(profile, "package.json");
        string log = Path.Combine(Directory.CreateDirectory(Path.Combine(home, "sessions", "project", "demo")).FullName,
            "session.v4.jsonl.zstd");
        const string saved = """{"dsh":{"profile":{"bundles":["calendar"]}}}""";
        const string live = """{"dsh":{"profile":{"bundles":["notes"]}}}""";
        File.WriteAllText(package, saved);
        File.WriteAllText(log, "fixture");
        var service = new FullBackupService(profile, home, Path.Combine(sandbox, "snapshots"));
        var backup = service.CreateBackup(new BackupOptions { Mode = BackupMode.Custom, IncludeConfig = true,
            IncludeSessions = true, IncludeAttachments = false, IncludePluginData = false,
            IncludeWorkspaceIndex = false, IncludeSettings = false }, default, null);
        RestoreReviewWindow Open()
        {
            var preview = service.PreviewRestore(backup.Manifest, backup.Path, default);
            var dialog = RestoreReviewWindow.Full(shell, preview, RestoreReviewWindow.Prepare(preview), backup.Manifest);
            dialog.Show();
            return dialog;
        }
        var same = Open();
        try
        {
            check(!Actions(same, "备份当前文件并恢复", "Back up and restore").Any() &&
                (Shows(same, "无需恢复") || Shows(same, "Files already match")), "matching snapshot offers no restore");
            Capture(same, "comparison-identical");
        }
        finally { same.Close(); }
        File.WriteAllText(package, live);
        File.Delete(log);
        var compare = Open();
        try
        {
            bool FileShown(string path) => Shows(compare.Results, Path.GetFileName(path));
            WaitUntil(() => FileShown(package) && FileShown(log));
            check(Actions(compare, "备份当前文件并恢复", "Back up and restore").Single().IsEnabled,
                "real changed snapshot offers restore");
            Capture(compare, "comparison");
            compare.Query.Text = "session.v4";
            WaitUntil(() => FileShown(log) && !FileShown(package));
            Capture(compare, "comparison-search");
            check(compare.Results.Items.Count == 1 && compare.ClearSearch.IsVisible, "typing alone narrows to the session");
            compare.ClearSearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => FileShown(package) && FileShown(log));
            check(compare.Query.Text == "" && compare.Results.Items.Count == 2, "clear restores both visible files");
            Capture(compare, "comparison-cleared");
            var plugins = Descendants<Button>(compare).Single(b => b.Content is string label &&
                (label.StartsWith("插件") || label.StartsWith("Plugins")));
            plugins.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            WaitUntil(() => Shows(compare.Results, "calendar") && Shows(compare.Results, "notes"));
            bool HasAction(string name, string zh, string en) =>
                Descendants<ListBoxItem>(compare.Results).Any(row => Shows(row, name) && (Shows(row, zh) || Shows(row, en)));
            check(HasAction("calendar", "启用", "Enable") && HasAction("notes", "停用", "Disable"),
                "plugin preview identifies which plugin is enabled and which is disabled");
            Capture(compare, "comparison-plugins");
        }
        finally { compare.Close(); }
        check(File.ReadAllText(package) == live && !File.Exists(log), "closing comparison preserves current files");
    }
}
