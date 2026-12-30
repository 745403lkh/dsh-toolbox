using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfShell;

internal static class AppearanceChecks
{
    public static void Run(bool showWindow)
    {
        Exception failure = null;
        var thread = new Thread(() =>
        {
            try { CheckOnDispatcher(showWindow); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new InvalidOperationException("WPF checks failed", failure);
    }

    static void CheckOnDispatcher(bool showWindow)
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("PASS " + name);
        }
        var state = Directory.CreateTempSubdirectory("toolbox-ui-");
        Environment.SetEnvironmentVariable("DSH_TOOLBOX_STATE_DIR", state.FullName);
        try
        {
            Check(HudWindow.EdgeDelta(-1911, -1500, -1920, 0, 1.5) == -6 &&
                HudWindow.EdgeDelta(30, 1900, 0, 1920, 1.25) == 0 &&
                HudWindow.EdgeDelta(1500, 1910, 0, 1920, 1.25) == 8, "HUD snap respects DPI and negative monitor coordinates");
            var navigation = new ShellViewModel();
            int original = navigation.Display("plugin", "Plugins");
            navigation.Display("sessionedit", "Sessions");
            int latest = navigation.Display("plugin", "Plugins");
            Check(navigation.IsCurrent(latest) && !navigation.IsCurrent(original) &&
                navigation.Recent.SequenceEqual(new[] { "plugin", "sessionedit" }), "returning to a page rejects its old callbacks");
            navigation.Display("home", "");
            Check(!navigation.IsCurrent(latest) && navigation.Title == "", "home invalidates module callbacks");
            var options = new MotionPreferences(MotionLevel.Enhanced);
            Check(options.Effective(false, false, 2, false) == MotionLevel.Off &&
                options.Effective(true, true, 2, false) == MotionLevel.Off, "respect Windows motion and contrast settings");
            Check(options.Effective(true, false, 0, false) == MotionLevel.Light &&
                options.Effective(true, false, 2, true) == MotionLevel.Light, "remote and software fallback");
            Check(SpringEase.Sample(0) == 0 && SpringEase.Sample(1) == 1 && SpringEase.Sample(.5) > 1,
                "spring returns to its exact endpoint");
            var settings = Path.Combine(state.FullName, "window.json");
            File.WriteAllText(settings, """{"Animate":false}""");
            DisplayOptions.LoadEffects();
            Check(!DisplayOptions.Animate, "legacy animation preference");
            File.WriteAllText(settings, """{"Effects":{"Level":42,"Speed":10}}""");
            DisplayOptions.LoadEffects();
            Check(DisplayOptions.Effects.Level == MotionLevel.Standard && DisplayOptions.Effects.Speed == 1.5,
                "invalid motion preferences bounded");
            // Pumping a visible window must not run App.OnStartup or start the real bridge.
            if (showWindow)
            {
                // Unlike Application.Run, the STA harness has no dispatcher context by default.
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
                var visibleApp = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                foreach (string resource in new[] { "Strings.zh.xaml", "SharedSurfaces.xaml" })
                    visibleApp.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = Theme.ResourceUri(resource) });
                Theme.Load();
                Theme.Apply(ThemeKind.Whale);
                File.WriteAllText(settings, """{"Scale":0,"Width":1100,"Height":740,"Effects":{"Level":3,"Speed":1}}""");
                DisplayOptions.LoadEffects();
                try { VerifyModuleRoutes(state.FullName, Check, true); }
                finally { visibleApp.Shutdown(); }
                return;
            }
            var app = new App();
            app.InitializeComponent();
            Theme.Load();
            foreach (var theme in new[] { ThemeKind.Whale, ThemeKind.BA, ThemeKind.MC, ThemeKind.Dark, ThemeKind.Classic })
            {
                Theme.Apply(theme);
                var shell = new MainWindow();
                var root = (FrameworkElement)shell.Content;
                root.Measure(new Size(1000, 620));
                root.Arrange(new Rect(0, 0, 1000, 620));
                root.UpdateLayout();
                Check(shell.Navigation.Children.OfType<Button>().Count(b => b.Tag is string) >= 10 &&
                    shell.FullMarker.ActualWidth > 0, theme + " shell and navigation");
                Check(shell.Title.Contains("Preview 1") && !shell.Title.Contains("1.6.0") &&
                    BridgeClient.VersionLabel(BridgeClient.ExpectedVersion) == "Preview 1" &&
                    BridgeClient.VersionLabel("1.5.5") == "1.5.5", theme + " preview display name and previous bridge version");
                var about = AboutPage.Create();
                about.Measure(new Size(440, 580));
                about.Arrange(new Rect(0, 0, 440, 580));
                Check(about.ActualWidth == 440, theme + " compact about layout");
                foreach (var notice in new[] { "first", "second", "third", "fourth" }) shell.ShowNotice(notice);
                Check(shell.Notices.Children.Count == 1 &&
                    System.Windows.Automation.AutomationProperties.GetName(shell.Notices.Children[0]) == "fourth",
                    theme + " only latest notice visible");
                foreach (bool english in new[] { false, true })
                {
                    DisplayOptions.Effects = new MotionPreferences();
                    var panel = (StackPanel)MotionSettings.Create(() => { }, english);
                    panel.Measure(new Size(390, 800));
                    panel.Arrange(new Rect(0, 0, 390, panel.DesiredSize.Height));
                    var details = (StackPanel)panel.Children[1];
                    var tray = ((StackPanel)panel.Children[0]).Children.OfType<Border>().Single();
                    var modes = ((Panel)tray.Child).Children.OfType<RadioButton>().ToArray();
                    modes[0].IsChecked = true;
                    Check(!details.IsEnabled && !Motion.Enabled, theme + (english ? " English off" : " Chinese off"));
                    modes[3].IsChecked = true;
                    var switches = details.Children.OfType<CheckBox>().ToList();
                    Check(details.IsEnabled && switches.Count == 6 &&
                        switches.All(c => c.Template.FindName("Thumb", c) is Border), theme + (english ? " English switches" : " Chinese switches"));
                    if (Environment.GetEnvironmentVariable("DSH_TEST_RENDER") == "1")
                    {
                        var frame = new Border { Background = (Brush)app.FindResource("PageBrush"), Child = panel,
                            Padding = new Thickness(24, 14, 24, 10), SnapsToDevicePixels = true, UseLayoutRounding = true };
                        TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Display);
                        frame.Measure(new Size(438, 800));
                        frame.Arrange(new Rect(0, 0, 438, frame.DesiredSize.Height));
                        frame.UpdateLayout();
                        var target = new RenderTargetBitmap(438, (int)Math.Ceiling(frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                        target.Render(frame);
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(target));
                        using var file = File.Create("motion-" + theme + (english ? "-en" : "-zh") + ".png");
                        png.Save(file);
                    }
                }
            }
            VerifyModuleRoutes(state.FullName, Check);
            app.Shutdown();
        }
        finally { state.Delete(true); }
    }

    // Exercise the same WPF routed-button events as the sidebar on Windows.
    private static void VerifyModuleRoutes(string sandbox, Action<bool, string> check, bool showWindow = false)
    {
        string priorHome = Environment.GetEnvironmentVariable("DSH_HOME");
        string priorProfile = Environment.GetEnvironmentVariable("DSH_PROFILE_DIR");
        try
        {
            string home = Directory.CreateDirectory(Path.Combine(sandbox, "dsh")).FullName;
            string profile = Directory.CreateDirectory(Path.Combine(home, "profiles", "desktop")).FullName;
            string manifest = Path.Combine(profile, "package.json");
            const string original = """{"name":"fixture","dependencies":{},"dsh":{"profile":{"bundles":[]}}}""";
            File.WriteAllText(manifest, original);
            Environment.SetEnvironmentVariable("DSH_HOME", home);
            Environment.SetEnvironmentVariable("DSH_PROFILE_DIR", profile);
            var shell = new MainWindow(startDesktopServices: false);
            if (showWindow)
            {
                shell.ShowActivated = false;
                shell.Show();
            }
            var windowHandle = new System.Windows.Interop.WindowInteropHelper(shell).EnsureHandle();
            check(windowHandle != IntPtr.Zero, "native WPF window handle created");
            var root = (FrameworkElement)shell.Content;
            void Layout()
            {
                if (showWindow)
                {
                    shell.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    return;
                }
                root.Measure(new Size(960, 610));
                root.Arrange(new Rect(0, 0, 960, 610));
                root.UpdateLayout();
            }
            Layout();
            if (showWindow) check(shell.IsVisible && shell.IsLoaded && root.ActualWidth > 0, "visible WPF shell loaded");
            if (showWindow)
            {
                check(shell.FooterProfile.Text == profile, "home resolves only the fixture profile");
                double RightEdge(FrameworkElement element) => element.TranslatePoint(new Point(element.ActualWidth, 0), root).X;
                check(Math.Abs(RightEdge(shell.BrandRail) - RightEdge(shell.FullRail)) < 1 && shell.OverviewBanner.IsVisible,
                    "title and sidebar share one aligned rail");
                if (Environment.GetEnvironmentVariable("DSH_TEST_RENDER") == "1")
                {
                    var frame = new System.Windows.Threading.DispatcherFrame();
                    var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
                    timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                    timer.Start();
                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                    var target = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    target.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(target));
                    using var file = File.Create("overview.png");
                    png.Save(file);
                }
                check(HudLauncher.TryOpenAsync(shell, profile).GetAwaiter().GetResult() && HudWindow.HasHud,
                    "offline HUD opens without a bridge");
                Layout();
                var hud = Application.Current.Windows.OfType<HudWindow>().Single();
                check(hud.IsVisible && !BridgeService.Client.Connected && !hud.ComposerEnabled,
                    "offline HUD disables input");
                hud.Close();
                SessionLinkChecks.Run(shell, home, profile, check);
            }
            var routes = shell.Navigation.Children.OfType<Button>().Where(b => b.Tag is string).ToDictionary(b => (string)b.Tag);
            void Click(string id) => routes[id].RaiseEvent(new RoutedEventArgs(Button.ClickEvent, routes[id]));
            shell.ShowNotice("session-only");
            Click("plugin");
            check(shell.Notices.Children.Count == 0, "page notices clear on navigation");
            if (showWindow && Motion.Transitions && Motion.Level == MotionLevel.Enhanced)
                check(shell.PageHost.RenderTransform is TranslateTransform move && move.HasAnimatedProperties,
                    "enhanced navigation starts a compositor transform");
            foreach (var id in new[] { "sessionedit", "plugin", "backup", "log", "safety", "diagnose", "repair", "web", "install", "hud", "about" })
            {
                object old = shell.PageHost.Content;
                if (id == "about") shell.NavigateToTool(id); else Click(id);
                Layout();
                if (showWindow && id is "backup" or "log" or "diagnose") Capture(shell, id);
                if (showWindow) check(shell.PageHost.Content is FrameworkElement page && page.IsVisible &&
                    page.ActualWidth > 0 && page.ActualHeight > 0, "visible layout " + id);
                check(shell.ModuleView.Visibility == Visibility.Visible && shell.PageHost.Content is FrameworkElement &&
                    !ReferenceEquals(old, shell.PageHost.Content) && !string.IsNullOrWhiteSpace(shell.ModuleTitle.Text),
                    "sidebar loads " + id);
            }
            if (showWindow)
            {
                Capture(shell, "about");
                shell.ShowNotice("已复制版本信息，未包含本地路径。");
                Capture(shell, "notice");
                check(shell.Notices.HorizontalAlignment == HorizontalAlignment.Right &&
                    shell.Notices.VerticalAlignment == VerticalAlignment.Bottom, "notices align bottom right");
                shell.Notices.Children.Clear();
                var bridge = new BridgeCenterWindow(shell, () => profile);
                bridge.Show();
                Capture(bridge, "bridge");
                check(bridge.IsLoaded && bridge.ActualWidth > 0, "bridge management window opens");
                bridge.Close();
                var preview = new RestorePreview { BackupPath = Path.Combine(sandbox, "backup"), PluginChanges = new RestorePluginChanges { Enabled = new[] { "example" } } };
                preview.Files["profile/package.json"] = ("old", "new");
                preview.Files["sessions/demo.jsonl"] = (null, "new");
                preview.Files["workspace/index.json"] = ("same", "same");
                var snapshot = new BackupManifest { ProfileDir = profile, CreatedAt = DateTimeOffset.Now.ToString("O") };
                var compare = RestoreReviewWindow.Full(shell, preview, RestoreReviewWindow.Prepare(preview), snapshot);
                compare.Show();
                Capture(compare, "comparison");
                check(compare.Results.Items.Count == 2 && compare.Actions.Children.Count == 2, "comparison opens with changed files");
                compare.Query.Text = "demo";
                ((Button)compare.Filters.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(compare.Results.Items.Count == 1, "comparison filters visible results");
                compare.ClearSearch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(compare.Query.Text == "", "comparison clears search");
                compare.Close();
                preview = new RestorePreview { BackupPath = sandbox };
                preview.Files["profile/package.json"] = ("same", "same");
                var same = RestoreReviewWindow.Full(shell, preview, RestoreReviewWindow.Prepare(preview), snapshot);
                same.Show();
                check(same.Actions.Children.Count == 1, "unchanged snapshot offers close only");
                same.Close();
                VerifyBaRail(check);
            }
            Environment.SetEnvironmentVariable("DSH_PROFILE_DIR", Path.Combine(home, "profiles", "missing"));
            Click("home");
            Layout();
            check(shell.HomeView.Visibility == Visibility.Visible && shell.PageHost.Content == null, "home clears previous module");
            check(shell.HealthText.Text != null && shell.StatDshValue.Text == "—", "missing profile clears the home snapshot");
            check(File.ReadAllText(manifest) == original, "browsing all modules does not mutate the fixture manifest");
        }
        finally
        {
            Environment.SetEnvironmentVariable("DSH_PROFILE_DIR", priorProfile);
            Environment.SetEnvironmentVariable("DSH_HOME", priorHome);
        }
    }

    internal static void Capture(Window shell, string name, int scale = 1)
    {
        if (Environment.GetEnvironmentVariable("DSH_TEST_RENDER") != "1") return;
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(740) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
        var root = (FrameworkElement)shell;
        var target = new RenderTargetBitmap((int)root.ActualWidth * scale, (int)root.ActualHeight * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        target.Render(root);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using var file = File.Create(name + ".png");
        png.Save(file);
    }

    private static void VerifyBaRail(Action<bool, string> check)
    {
        var previous = Theme.Preference;
        Theme.Apply(ThemeKind.BA);
        var shell = new MainWindow(startDesktopServices: false) { ShowActivated = false };
        void Layout() => shell.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        void Verify(Panel panel, Border marker, string id, bool expanded)
        {
            var selected = panel.Children.OfType<Button>().Single(System.Windows.Controls.Primitives.Selector.GetIsSelected);
            var surface = (Border)selected.Template.FindName("surface", selected);
            var slashes = (FrameworkElement)selected.Template.FindName("slashes", selected);
            check(selected.Tag as string == id && surface.Background is LinearGradientBrush &&
                slashes.IsVisible == expanded && selected.FocusVisualStyle != null, "BA selection and focus " + id);
            var left = marker.TranslatePoint(new Point(), selected).X;
            check(marker.IsVisible && left >= 0 && left + marker.ActualWidth <= selected.ActualWidth,
                "BA marker inside " + id);
        }
        try
        {
            shell.Show();
            Layout();
            Click(shell.Navigation.Children.OfType<Button>().Single(b => b.Tag as string == "backup"));
            Layout();
            Verify(shell.Navigation, shell.FullMarker, "backup", true);
            Capture(shell, "ba-sidebar", 2);
            Click(shell.Navigation.Children.OfType<DockPanel>().First().Children.OfType<Button>().First());
            Layout();
            Verify(shell.RailButtons, shell.CompactMarker, "backup", false);
            Click(shell.RailButtons.Children.OfType<Button>().Single(b => b.Tag as string == "web"));
            Layout();
            Verify(shell.RailButtons, shell.CompactMarker, "web", false);
            Capture(shell, "ba-compact", 2);
            Click((Button)shell.RailButtons.Children[0]);
            Layout();
            Verify(shell.Navigation, shell.FullMarker, "web", true);
        }
        finally
        {
            shell.Close();
            Theme.Apply(previous);
        }
    }
}
