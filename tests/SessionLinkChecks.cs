using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfShell;

internal static class SessionLinkChecks
{
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    internal static void Seed(string home)
    {
        var paths = new SessionStoragePaths(home);
        Directory.CreateDirectory(Path.GetDirectoryName(paths.Index));
        var table = new JsonObject();
        var ids = new JsonArray();
        foreach (var (workspace, title, topics) in new[]
        {
            ("design", "产品设计", new[] { "首页配色与图标设计", "动效节奏与页面切换" }),
            ("dev", "工具箱开发", new[] { "桥接插件开发笔记", "离线备份验证" })
        })
        {
            string project = Directory.CreateDirectory(Path.Combine(home, "examples", workspace)).FullName;
            var members = new JsonArray();
            ids.Add(workspace);
            table[workspace] = new JsonObject { ["title"] = title, ["path"] = project, ["sessionIds"] = members };
            for (int index = 0; index < topics.Length; index++)
            {
                string id = $"session-{workspace}-{index}";
                members.Add(id);
                var folder = Directory.CreateDirectory(Path.Combine(paths.WorkspaceDirectory(WorkspaceFormat.ProjectKey(project)), id)).FullName;
                SessionRepairService.WriteEventsForEdit(Path.Combine(folder, "session.v4.jsonl.zstd"), [
                    new JsonObject { ["type"] = "session", ["id"] = id, ["cwd"] = project },
                    new JsonObject { ["type"] = "session/title", ["seq"] = 1, ["data"] = new JsonObject { ["title"] = topics[index] } },
                    new JsonObject { ["type"] = "user/message", ["seq"] = 2, ["data"] = new JsonObject {
                        ["source"] = new JsonObject { ["kind"] = "user" },
                        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = "本地示例 · " + topics[index] })
                    } },
                    new JsonObject { ["type"] = "assistant/message", ["seq"] = 3, ["data"] = new JsonObject {
                        ["message"] = new JsonObject { ["content"] = new JsonArray(new JsonObject {
                            ["type"] = "text", ["text"] = "这是本地示例，可以在阅读和批量整理之间切换。"
                        }) }
                    } }
                ]);
            }
        }
        File.WriteAllText(paths.Index, JsonSerializer.Serialize(new {
            unit = new { name = "workspace", version = 2 },
            global = new { workspaceIds = ids, archivedSessionIds = new[] { "session-dev-1" } },
            tables = new { workspaces = table }
        }));
    }

    internal static void Run(MainWindow shell, string home, string profile, Action<bool, string> check)
    {
        Seed(home);
        var paths = new SessionStoragePaths(home);
        var before = File.ReadAllText(paths.Index);
        var hits = SessionDirectory.Read(profile, default);
        var recent = SessionDirectory.Recent(profile, default);
        check(recent.Length == 3 && recent.All(row => row.Link.SessionId != "session-dev-1"),
            "recent sessions exclude archived logs");
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void WaitUntil(Func<bool> ready)
        {
            var frame = new DispatcherFrame();
            int attempts = 0;
            var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            poll.Tick += (_, _) => { if (ready() || ++attempts > 160) frame.Continue = false; };
            poll.Start();
            Dispatcher.PushFrame(frame);
            poll.Stop();
        }
        void Home() => Click(shell.Navigation.Children.OfType<Button>().Single(b => b.Tag as string == "home"));
        Home();
        WaitUntil(() => shell.RecentSessions.Children.Count == 3);
        check(shell.RecentSessions.Children.Count == 3, "home shows three recent cards");
        AppearanceChecks.Capture(shell, "overview");
        Click(shell.RecentToggle);
        check(shell.RecentSessions.Children.Count == 0 && DisplayOptions.HideRecentSessions, "privacy toggle clears titles");
        Click(shell.RecentToggle);
        WaitUntil(() => shell.RecentSessions.Children.Count == 3);
        Click(Descendants<Button>(shell.RecentSessions).First(button => button.Tag is SessionLink));
        WaitFor(recent[0].Link.SessionId);
        Home();
        check(shell.HomeView.IsVisible, "return from recent session");
        check(hits.Length == 4 && SessionHit.Search(hits, "工具箱 备份").Single().Link.SessionId == "session-dev-1",
            "cross-workspace search by title and workspace");


        // Exercise the actual modal palette and keyboard path, with a bounded timeout.
        bool submitted = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        int ticks = 0;
        timer.Tick += (_, _) =>
        {
            var dialog = shell.OwnedWindows.OfType<Window>().FirstOrDefault(w => w.IsVisible);
            if (++ticks > 75) { timer.Stop(); dialog?.Close(); return; }
            if (dialog == null || ticks < 6) return;
            var list = Descendants<ListBox>(dialog).FirstOrDefault();
            var field = Descendants<TextBox>(dialog).FirstOrDefault();
            if (list?.Items.Count != 4 || field == null) return;
            timer.Stop();
            if (Environment.GetEnvironmentVariable("DSH_TEST_RENDER") == "1")
            {
                var root = (FrameworkElement)dialog.Content;
                var target = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                target.Render(root);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(target));
                using var file = File.Create("sessions.png");
                png.Save(file);
            }
            field.Text = "session-dev-1";
            field.Focus();
            submitted = list.Items.Count == 1;
            dialog.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(dialog),
                Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            if (dialog.IsVisible) dialog.Close();
        };
        timer.Start();
        shell.FindSessionButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        timer.Stop();
        check(submitted && shell.ModuleView.IsVisible, "session palette accepts exact ID via Enter");

        bool Selected(string id) => Descendants<ListBox>(shell.PageHost)
            .Any(list => list.SelectedItem is SessionConversationInfo info && info.Id == id && list.SelectedItems.Count == 1);
        void WaitFor(string id)
        {
            WaitUntil(() => Selected(id));
            check(Selected(id), "select and reveal " + id);
        }
        WaitFor("session-dev-1");
        AppearanceChecks.Capture(shell, "reader");
        var transcript = Descendants<RichTextBox>(shell.PageHost).Single();
        WaitUntil(() => transcript.Document.Blocks.Count == 4);
        check(transcript.IsReadOnly && transcript.Document.Blocks.Count == 4, "reader renders selectable user and assistant text");
        double normalWidth = shell.Width;
        shell.Width = shell.MinWidth;
        shell.UpdateLayout();
        check(Descendants<ComboBox>(shell.PageHost).Any(c => c.IsVisible && c.SelectedItem is SessionEditWorkspace),
            "narrow reading view exposes the workspace picker");
        shell.Width = normalWidth;
        shell.UpdateLayout();
        check(shell.OpenLinkedSession("session-design-0"), "bridge navigation opens a different workspace");
        WaitFor("session-design-0");
        var composer = Descendants<SessionComposer>(shell.PageHost).Single();
        Button Mode(bool reading) => Descendants<Button>(shell.PageHost).Single(x => x.Tag is ValueTuple<int,bool> tag &&
            tag.Item1 == 0 && tag.Item2 == reading);
        var sessions = Descendants<ListBox>(shell.PageHost).First(list => list.SelectedItem is SessionConversationInfo);
        check(sessions.SelectionMode == SelectionMode.Single, "reading replaces previous selection");
        sessions.SelectedIndex = sessions.SelectedIndex == 0 ? 1 : 0;
        check(sessions.SelectedItems.Count == 1 && Selected("session-design-1"), "second click switches reader");
        Click(Mode(false));
        check(sessions.SelectionMode == SelectionMode.Multiple, "organizer allows multiple sessions");
        sessions.SelectAll();
        check(sessions.SelectedItems.Count == 2, "batch selection holds both source IDs");
        check(!composer.IsVisible && Descendants<TextBlock>(shell.PageHost).Any(t =>
            t.Text.Contains("产品设计   →   工具箱开发")), "batch shows source and target instead of message input");
        AppearanceChecks.Capture(shell, "organize");
        var right = Descendants<ListBox>(shell.PageHost).Single(list => list.IsVisible && list != sessions &&
            list.Items.OfType<SessionConversationInfo>().Any());
        right.SelectedIndex = 0;
        check(sessions.SelectedItems.Count == 0 && Descendants<TextBlock>(shell.PageHost).Any(t =>
            t.Text.Contains("工具箱开发   →   产品设计")), "right selection reverses direction and clears source");
        sessions.SelectAll();
        Click(Mode(true));
        check(sessions.SelectionMode == SelectionMode.Single && sessions.SelectedItems.Count == 0,
            "return to reading clears ambiguous batch");
        sessions.SelectedIndex = 0;
        string chosen = ((SessionConversationInfo)sessions.SelectedItem).Id;
        composer.Input.Text = "fixture draft";
        Click(Mode(false));
        check(composer.IsVisible && !shell.OpenLinkedSession("session-dev-1") && Selected(chosen) &&
            composer.Input.Text == "fixture draft", "draft blocks mode switch and incoming link");
        composer.Input.Clear();
        Home();
        check(!shell.OpenLinkedSession("absent") && shell.HomeView.IsVisible, "missing link leaves home intact");
        check(File.ReadAllText(paths.Index) == before, "search and navigation leave session index intact");
    }
}
