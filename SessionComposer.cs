using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DshExternalTools;

namespace WpfShell
{
    internal sealed class SessionComposer : StackPanel
    {
        private static string T(string zh, string en) => L.IsEnglish ? en : zh;
        private readonly BridgeClient bridge = BridgeService.Client;
        private readonly ReplyHistory history = new();
        private sealed record Attachment(string name, string mediaType, byte[] bytes);
        private sealed class Draft
        {
            internal string Text = "";
            internal readonly List<Attachment> Files = new();
            internal bool Sending;
        }
        private readonly Dictionary<string, Draft> drafts = new();
        private Draft draft = new();
        private string sessionId;
        private readonly HudViewModel composerState = new();
        private int refresh;
        private int suggestionRequest;
        private JsonNode state;
        private readonly Button permission, add, model, effort, usage, send;
        private readonly Button bridgeAction;
        private bool missingComposer;
        private readonly StackPanel chips = new() { Orientation = Orientation.Horizontal };
        private readonly TextBlock notice = new() { TextWrapping = TextWrapping.Wrap, MaxHeight = 45, FontSize = 11, Visibility = Visibility.Collapsed };
        private readonly TextBlock placeholder = new() { Margin = new Thickness(10, 0, 0, 0), Opacity = .62,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly Popup popup = new() { Placement = PlacementMode.Top, StaysOpen = false, AllowsTransparency = true };
        private readonly ListBox suggestions = new() { MaxHeight = 170, DisplayMemberPath = "Label" };
        private sealed record Suggestion(string Name, string Label);
        private Suggestion[] commands;
        internal readonly TextBox Input = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8, 5, 8, 5),
            VerticalContentAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1), MaxHeight = 82, MinHeight = 30 };
        internal bool HasDraft => draft.Sending || draft.Files.Count > 0 || Input.Text.Length > 0;
        internal bool HasAnyDraft => HasDraft || drafts.Values.Any(item =>
            item.Sending || item.Files.Count != 0 || item.Text.Length != 0);
        internal bool SteerByDefault;
        internal event Action<string, string> Submitted;
        internal event Action TurnEnded;

        public SessionComposer()
        {
            Margin = new Thickness(0, 6, 0, 0);
            SetResourceReference(TextElement.ForegroundProperty, "InkBrush");
            Button ActionButton(string text, string hint, Action action)
            {
                var b = new Button { Content = text, ToolTip = hint, Padding = new Thickness(5, 2, 5, 2),
                    FontSize = 12, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent, Cursor = Cursors.Hand, Height = 26, MinWidth = 0 };
                b.SetResourceReference(StyleProperty, "ComposerAction");
                b.SetBinding(Control.ForegroundProperty, new System.Windows.Data.Binding { Path = new PropertyPath(TextElement.ForegroundProperty), Source = this });
                b.Click += delegate { action(); };
                return b;
            }
            permission = ActionButton(T("权限", "Permissions"), T("会话权限", "Session permissions"), Permissions);
            add = ActionButton("＋", T("添加图片或文件", "Attach files or images"), PickFiles);
            add.FontSize = 17;
            model = ActionButton(T("模型", "Model"), T("选择模型，DSH 也会保存为默认模型", "DSH also saves the selection as default"), Models);
            effort = ActionButton(T("思考", "Effort"), T("思考强度", "Reasoning effort"), Efforts);
            usage = ActionButton("◔ —", T("上下文用量 · 点击刷新", "Context usage · refresh"), UsageMenu);
            send = ActionButton("↵", T("发送 · Shift+Enter 换行 · Ctrl+Enter 插话", "Send · Shift+Enter newline · Ctrl+Enter steer"), () => Submit(SteerByDefault));
            send.FontSize = 17;
            send.Width = 36;
            Input.SetResourceReference(Control.TemplateProperty, "ComposerInput");
            Input.SetResourceReference(Control.BackgroundProperty, "TileBrush");
            Input.SetResourceReference(Control.ForegroundProperty, "InkBrush");
            Input.SetResourceReference(Control.BorderBrushProperty, "LineBrush");
            Input.SetResourceReference(TextBoxBase.CaretBrushProperty, "InkBrush");
            placeholder.Text = T("输入 / 以使用命令", "Type / for commands");
            var editor = new Grid { Children = { Input, placeholder, send } };
            send.HorizontalAlignment = HorizontalAlignment.Right;
            send.Margin = new Thickness(0, 0, 2, 0);
            send.SetBinding(Control.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = Input });
            Input.Padding = new Thickness(8, 5, 36, 5);
            placeholder.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = Input });
            var tools = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var b in new[] { permission, add, usage, effort, model })
            {
                DockPanel.SetDock(b, b == permission || b == add ? Dock.Left : Dock.Right);
                tools.Children.Add(b);
            }
            model.HorizontalAlignment = HorizontalAlignment.Right;
            var fileStrip = new ScrollViewer { Content = chips, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 42 };
            Children.Add(fileStrip);
            Children.Add(editor);
            Children.Add(tools);
            bridgeAction = ActionButton("", "", RepairBridge);
            bridgeAction.Visibility = Visibility.Collapsed;
            bridgeAction.HorizontalAlignment = HorizontalAlignment.Left;
            bridgeAction.Background = new SolidColorBrush(Color.FromRgb(33, 85, 151));
            bridgeAction.Foreground = Brushes.White;
            bridgeAction.ClearValue(StyleProperty);
            bridgeAction.SetResourceReference(StyleProperty, "ActionStyle");
            bridgeAction.BorderThickness = new Thickness(1);
            Children.Add(bridgeAction);
            Children.Add(notice);
            popup.PlacementTarget = Input;
            popup.Child = suggestions;
            suggestions.PreviewMouseLeftButtonUp += (_, e) => {
                if (ItemsControl.ContainerFromElement(suggestions, e.OriginalSource as DependencyObject) is ListBoxItem item)
                    Choose((Suggestion)item.DataContext);
            };
            Input.PreviewKeyDown += Keys;
            Input.TextChanged += delegate {
                draft.Text = Input.Text;
                placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                UpdateEnabled();
                Suggest();
            };
            Input.AllowDrop = true;
            Input.PreviewDragOver += (_, e) => {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; }
            };
            Input.PreviewDrop += (_, e) => {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { e.Handled = true; Attach(files); }
            };
            Loaded += delegate {
                bridge.ConnectionChanged += Connection;
                bridge.EventReceived += Receive;
                Refresh();
            };
            Unloaded += delegate {
                bridge.ConnectionChanged -= Connection;
                bridge.EventReceived -= Receive;
                popup.IsOpen = false;
                refresh++;
            };
            UpdateEnabled();
        }

        private void Connection() => Dispatcher.BeginInvoke(new Action(() => {
            commands = null;
            suggestionRequest++;
            popup.IsOpen = false;
            Refresh();
        }));
        private void Receive(BridgeEvent ev)
        {
            if (ev.Type != "turn-end" && ev.Type != "composer-changed") return;
            Dispatcher.BeginInvoke(new Action(() => {
                if (!IsLoaded || sessionId != ev.SessionId) return;
                Refresh();
                if (ev.Type == "turn-end") TurnEnded?.Invoke();
            }));
        }

        internal void SelectSession(string id)
        {
            if (id == sessionId) return;
            if (sessionId != null && !HasDraft) drafts.Remove(sessionId);
            sessionId = id;
            composerState.Select(id);
            if (id == null) draft = new();
            else if (!drafts.TryGetValue(id, out draft)) drafts[id] = draft = new();
            commands = null;
            suggestionRequest++;
            popup.IsOpen = false;
            Input.Text = draft.Text;
            Input.IsUndoEnabled = false;
            Input.IsUndoEnabled = true;
            Input.CaretIndex = Input.Text.Length;
            RenderFiles();
            Notice(null);
            ShowState(null);
            Refresh();
        }

        private void Notice(string text)
        {
            notice.Text = text;
            notice.ToolTip = text;
            notice.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateEnabled()
        {
            IsEnabled = sessionId != null;
            Input.IsReadOnly = draft.Sending;
            add.IsEnabled = !draft.Sending && !missingComposer;
            chips.IsEnabled = !draft.Sending;
            send.IsEnabled = !draft.Sending && (draft.Files.Count > 0 || !string.IsNullOrWhiteSpace(Input.Text));
            permission.IsEnabled = model.IsEnabled = !draft.Sending;
            effort.IsEnabled = !draft.Sending && Reasoning()?["efforts"]?.AsArray().Count > 0;
        }

        private void ShowBridgeAction(bool missing)
        {
            missingComposer = missing;
            bridgeAction.Visibility = missing ? Visibility.Visible : Visibility.Collapsed;
            if (!missing) return;
            string profile = MainWindow.ComposerProfile;
            bool ready = BridgeInstaller.IsInstalled(profile) && BridgeInstaller.Intact(profile) &&
                BridgeInstaller.InstalledVersion(profile) == BridgeClient.ExpectedVersion;
            string version = BridgeClient.VersionLabel(bridge.BridgeVersion) ?? "?";
            bridgeAction.Content = ready
                ? T($"运行中 {version} · 已安装新版，查看重启说明", $"{version} · Restart instructions")
                : T($"运行中 {version} · 更新桥接以启用输入工具", $"{version} · Update bridge for input tools");
            bridgeAction.ToolTip = T("当前桥接缺少输入框接口。普通文本仍可发送。", "Composer API unavailable. Plain text still works.") +
                "\n" + profile;
            bridgeAction.Tag = ready;
        }

        private async void RepairBridge()
        {
            if (bridgeAction.Tag is true)
            {
                MessageBox.Show(Window.GetWindow(this), T(
                    "磁盘上的桥接已更新，但当前连接仍缺少输入框接口。请保存会话，完全退出并重新启动 DSH。若仍无效，请核对 DSH 使用的配置路径。",
                    "The updated bridge is on disk. Save your work, fully exit DSH and reopen it. If the issue persists, check the active profile.") +
                    "\n\n" + MainWindow.ComposerProfile, "DSH");
                return;
            }
            bridgeAction.IsEnabled = false;
            try { await MainWindow.RepairComposerAsync(Window.GetWindow(this)); }
            catch (Exception ex) { Notice(ex.Message); }
            finally { bridgeAction.IsEnabled = true; Refresh(); }
        }

        private async void Refresh()
        {
            int ticket = ++refresh;
            if (sessionId == null || !IsLoaded) return;
            if (!bridge.Connected) { ShowBridgeAction(false); ShowState(null); Notice(T("等待 DSH 桥接连接", "Waiting for DSH bridge")); return; }
            try
            {
                await Task.Delay(180);
                if (ticket != refresh) return;
                var result = await bridge.ComposeAsync(new { action = "state", sessionId });
                if (ticket != refresh) return;
                if (state == null) Notice(null);
                ShowBridgeAction(false);
                ShowState(result);
            }
            catch (Exception ex)
            {
                if (ticket != refresh) return;
                ShowBridgeAction(ex is NotSupportedException);
                ShowState(null);
                Notice(missingComposer ? null : ex.Message);
            }
        }

        private static string Label(string key, string name) => key switch {
            "read-only" => T("仅可查看", "Read only"), "workspace-write" => T("工作区内修改", "Workspace write"),
            "danger-full-access" => T("完全权限", "Full access"), "auto-review" => T("自动审查", "Auto review"),
            _ => name ?? key
        };
        private JsonNode Route() => state?["groups"]?.AsArray().FirstOrDefault(g => g["id"]?.ToString() == state["current"]?["provider"]?.ToString())?
            ["models"]?.AsArray().FirstOrDefault(m => m["id"]?.ToString() == state["current"]?["model"]?.ToString());
        private JsonNode Reasoning() => Route()?["reasoning"];
        private string EffortId => state?["current"]?["reasoningEffort"]?.ToString() ?? Reasoning()?["defaultEffort"]?.ToString();

        private void ShowState(JsonNode value)
        {
            state = value;
            var permissions = state?["permissions"];
            var key = permissions?["currentValue"]?.ToString();
            string name = permissions?["options"]?.AsArray().FirstOrDefault(p => p["value"]?.ToString() == key)?["name"]?.ToString();
            permission.Content = Label(key, name) ?? T("权限", "Permissions");
            var route = Route();
            var title = route?["name"]?.ToString() ?? state?["current"]?["model"]?.ToString() ?? T("模型", "Model");
            model.Content = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = title };
            var selected = Reasoning()?["efforts"]?.AsArray().FirstOrDefault(e => e["id"]?.ToString() == EffortId);
            effort.Content = selected?["name"]?.ToString() ?? EffortId ?? T("思考", "Effort");
            var used = state?["used"]?.GetValue<double>();
            var max = state?["capacity"]?.GetValue<double>();
            bool known = used.HasValue && max > 0;
            double percent = known ? Math.Clamp(Math.Floor(100 * used.Value / max.Value + .5), 0, 100) : 0;
            var gauge = new StackPanel { Orientation = Orientation.Horizontal };
            var ring = new Grid { Width = 14, Height = 14, Margin = new Thickness(0, 0, 4, 0) };
            var ink = new SolidColorBrush(percent >= 90 ? Color.FromRgb(226, 118, 77) : Color.FromRgb(90, 174, 112));
            ring.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = ink, Opacity = .35, StrokeThickness = 3 });
            if (percent > 0)
            {
                double a = Math.Min(percent, 99.99) * Math.PI / 50;
                var arc = new PathFigure { StartPoint = new Point(7, 1.5), IsClosed = false };
                arc.Segments.Add(new ArcSegment(new Point(7 + 5.5 * Math.Sin(a), 7 - 5.5 * Math.Cos(a)),
                    new Size(5.5, 5.5), 0, percent > 50, SweepDirection.Clockwise, true));
                ring.Children.Add(new System.Windows.Shapes.Path { Stroke = ink, StrokeThickness = 3, Data = new PathGeometry(new[] { arc }) });
            }
            gauge.Children.Add(ring);
            gauge.Children.Add(new TextBlock { Text = known ? $"{percent}%" : "—", Foreground = ink });
            usage.Content = gauge;
            usage.ToolTip = known ? $"{used:N0} / {max:N0} tokens" : T("上下文用量未知 · 点击刷新", "Context unknown · refresh");
            UpdateEnabled();
        }

        private void UsageMenu()
        {
            var menu = Menu(usage);
            if (state?["used"] != null && state["capacity"] != null)
                menu.Items.Add(new MenuItem { Header = usage.ToolTip, IsEnabled = false });
            if (state?["breakdown"] is JsonObject info)
                foreach (var pair in new[] { ("systemTokens", T("系统", "System")), ("toolsTokens", T("工具", "Tools")), ("messageTokens", T("消息", "Messages")) })
                    if (info[pair.Item1] != null)
                        menu.Items.Add(new MenuItem { Header = pair.Item2 + "  " + info[pair.Item1], IsEnabled = false });
            Option(menu, T("刷新用量", "Refresh usage"), false, Refresh);
            menu.IsOpen = true;
        }

        private ContextMenu Menu(Button button) => new() { PlacementTarget = button, Placement = PlacementMode.Top };
        private void Option(ContextMenu menu, string text, bool check, Action action, string hint = null)
        {
            var id = sessionId;
            var item = new MenuItem { Header = text, IsChecked = check, ToolTip = hint };
            item.Click += delegate { if (id == sessionId && !draft.Sending) action(); };
            menu.Items.Add(item);
        }

        private void RetryMenu(ContextMenu menu)
        {
            menu.Items.Add(new MenuItem { Header = T("DSH 暂未返回选项", "No options returned by DSH"), IsEnabled = false });
            Option(menu, T("重新加载", "Reload"), false, Refresh);
            if (missingComposer || !BridgeInstaller.Intact(MainWindow.ComposerProfile))
                Option(menu, T("检查并修复桥接", "Check and repair bridge"), false, RepairBridge);
            menu.IsOpen = true;
        }

        private void Permissions()
        {
            var menu = Menu(permission);
            var p = state?["permissions"];
            if (p?["options"] is not JsonArray options) { RetryMenu(menu); return; }
            foreach (var item in options)
            {
                var key = item["value"].ToString();
                if (key == "custom") continue;
                Option(menu, Label(key, item["name"]?.ToString()), key == p["currentValue"]?.ToString(),
                    () => Submit(false, "/permission " + key), item["description"]?.ToString());
            }
            if (menu.HasItems) menu.IsOpen = true;
            else RetryMenu(menu);
        }

        private void Models()
        {
            var menu = Menu(model);
            if (state?["groups"] is not JsonArray groups) { RetryMenu(menu); return; }
            foreach (var group in groups)
            foreach (var route in group["models"].AsArray())
            {
                var provider = group["id"].ToString();
                var id = route["id"].ToString();
                Option(menu, group["name"] + " · " + route["name"], route == Route(),
                    () => SelectModel(provider, id, route == Route() ? EffortId : route["reasoning"]?["defaultEffort"]?.ToString()),
                    T("DSH 将同步保存默认模型", "DSH also saves this default"));
            }
            if (menu.HasItems) menu.IsOpen = true;
            else RetryMenu(menu);
        }

        private void Efforts()
        {
            var menu = Menu(effort);
            var current = state["current"];
            foreach (var item in Reasoning()["efforts"].AsArray())
            {
                var id = item["id"].ToString();
                Option(menu, item["name"].ToString(), id == EffortId,
                    () => SelectModel(current["provider"].ToString(), current["model"].ToString(), id), item["description"]?.ToString());
            }
            menu.IsOpen = menu.HasItems;
        }

        private async void SelectModel(string provider, string model, string reasoningEffort)
        {
            var target = draft;
            target.Sending = true;
            UpdateEnabled();
            try
            {
                await bridge.ComposeAsync(new { action = "model", sessionId, provider, model, reasoningEffort });
                if (draft == target) { Notice(null); Refresh(); }
            }
            catch (Exception ex) { if (draft == target) Notice(ex.Message); }
            finally { target.Sending = false; UpdateEnabled(); }
        }

        private async void Suggest()
        {
            int request = ++suggestionRequest;
            popup.IsOpen = false;
            if (!Input.IsKeyboardFocused || !Input.Text.StartsWith('/') || Input.Text.Any(char.IsWhiteSpace) || sessionId == null) return;
            var target = draft;
            try
            {
                if (commands == null)
                {
                    await Task.Delay(140);
                    if (request != suggestionRequest || target != draft || !Input.IsKeyboardFocused) return;
                    var result = await bridge.ComposeAsync(new { action = "commands", sessionId });
                    if (request != suggestionRequest || target != draft || !Input.IsKeyboardFocused) return;
                    commands = result["commands"].AsArray().Select(c => new Suggestion(c["name"].ToString(),
                        "/" + c["name"] + "  " + c["hint"] + "  " + c["description"])).ToArray();
                }
                suggestions.ItemsSource = commands.Where(c => c.Name.StartsWith(Input.Text[1..], StringComparison.OrdinalIgnoreCase)).ToList();
                suggestions.SelectedIndex = 0;
                suggestions.Width = Math.Max(250, Input.ActualWidth);
                popup.IsOpen = suggestions.HasItems;
            }
            catch (Exception ex) { if (request == suggestionRequest && target == draft) Notice(ex.Message); }
        }

        private void Choose(Suggestion entry)
        {
            popup.IsOpen = false;
            Input.Text = "/" + entry.Name + " ";
            Input.CaretIndex = Input.Text.Length;
            Input.Focus();
        }

        private void Keys(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.ImeProcessed || draft.Sending || sessionId == null) return;
            if (e.Key == Key.Escape) suggestionRequest++;
            if (popup.IsOpen && Keyboard.Modifiers == ModifierKeys.None)
            {
                if (e.Key == Key.Escape) { popup.IsOpen = false; e.Handled = true; return; }
                if (e.Key is Key.Up or Key.Down)
                {
                    suggestions.SelectedIndex = (suggestions.SelectedIndex + (e.Key == Key.Up ? -1 : 1) + suggestions.Items.Count) % suggestions.Items.Count;
                    suggestions.ScrollIntoView(suggestions.SelectedItem);
                    e.Handled = true;
                    return;
                }
                if (e.Key is Key.Tab or Key.Enter && suggestions.SelectedItem is Suggestion choice)
                {
                    e.Handled = true;
                    if (e.Key == Key.Enter && Input.Text == "/" + choice.Name) Submit(SteerByDefault);
                    else Choose(choice);
                    return;
                }
            }
            if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control)
            {
                try
                {
                    if (Clipboard.ContainsFileDropList()) { e.Handled = true; Attach(Clipboard.GetFileDropList().Cast<string>()); }
                    else if (Clipboard.ContainsImage())
                    {
                        e.Handled = true;
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(Clipboard.GetImage()));
                        using var buffer = new MemoryStream();
                        encoder.Save(buffer);
                        AddFile(new("clipboard.png", "image/png", buffer.ToArray()));
                    }
                }
                catch (Exception ex) { Notice(ex.Message); }
                return;
            }
            if (e.Key is Key.Up or Key.Down && Keyboard.Modifiers == ModifierKeys.None && Input.LineCount <= 1)
            {
                Input.Text = history.Browse(sessionId, Input.Text, e.Key == Key.Up);
                Input.CaretIndex = Input.Text.Length;
                e.Handled = true;
            }
            if (e.Key == Key.Enter && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Control)
            {
                e.Handled = true;
                if (!e.IsRepeat) Submit(SteerByDefault || Keyboard.Modifiers == ModifierKeys.Control);
            }
        }

        private void PickFiles()
        {
            var target = draft;
            var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true };
            if (picker.ShowDialog(Window.GetWindow(this)) == true && target == draft) Attach(picker.FileNames);
        }

        private const int Limit = 12 * 1024 * 1024;
        private void Attach(IEnumerable<string> paths)
        {
            if (draft.Sending || missingComposer) return;
            try
            {
                foreach (string path in paths)
                {
                    using var stream = File.OpenRead(path);
                    if (stream.Length > Limit) throw new IOException(T("附件总计最多 12 MiB", "12 MiB total attachment limit"));
                    var bytes = new byte[stream.Length];
                    stream.ReadExactly(bytes);
                    string type = Path.GetExtension(path).ToLowerInvariant() switch {
                        ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", ".gif" => "image/gif", _ => null };
                    AddFile(new(Path.GetFileName(path), type, bytes));
                }
            }
            catch (Exception ex) { Notice(ex.Message); }
        }

        private void AddFile(Attachment file)
        {
            if (draft.Files.Count >= 8 || file.bytes.Length == 0 || draft.Files.Sum(f => f.bytes.Length) + file.bytes.Length > Limit)
                throw new IOException(T("最多 8 个非空附件，总计 12 MiB", "Up to 8 non-empty attachments, 12 MiB total"));
            draft.Files.Add(file);
            RenderFiles();
        }

        private void RenderFiles()
        {
            chips.Children.Clear();
            foreach (var file in draft.Files)
            {
                var b = new Button { Content = new TextBlock { Text = file.name, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 82 },
                    ToolTip = file.name + T(" · 点击移除", " · Click to remove"), Padding = new Thickness(4, 1, 4, 1),
                    FontSize = 11, Margin = new Thickness(0, 0, 4, 2), Height = 22 };
                b.Click += delegate { draft.Files.Remove(file); RenderFiles(); };
                chips.Children.Add(b);
            }
            UpdateEnabled();
        }

        private async void Submit(bool steer, string preset = null)
        {
            string id = sessionId;
            var target = draft;
            long selection = composerState.Selection;
            string text = preset ?? Input.Text.Trim();
            if (!IsLoaded || id == null || target.Sending || (text.Length == 0 && target.Files.Count == 0)) return;
            bool permissionChange = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() == "/permission" && text.Length > 11;
            if (permissionChange)
            {
                var risk = text.EndsWith("danger-full-access", StringComparison.Ordinal)
                    ? T("\n完全权限可在沙箱外执行操作，无需逐次审批。", "\nFull access can run outside the sandbox without approval.") : "";
                if (MessageBox.Show(Window.GetWindow(this), T("确认切换当前会话权限？", "Change permissions for this session?") +
                    "\n" + id + "\n" + text + risk, "DSH", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes ||
                    target != draft || !composerState.IsCurrent(selection) || !IsLoaded || target.Sending) return;
            }
            popup.IsOpen = false;
            suggestionRequest++;
            target.Sending = true;
            UpdateEnabled();
            Notice(T("正在提交…", "Sending…"));
            try
            {
                bool command = text.StartsWith('/');
                string result = null;
                if (!command && target.Files.Count == 0)
                {
                    string error = await bridge.SendAsync(id, text, steer);
                    if (error != null) throw new InvalidOperationException(error);
                }
                else
                {
                    var files = (preset == null ? target.Files : new List<Attachment>()).Select(f => new { f.name, f.mediaType, data = f.bytes }).ToArray();
                    var response = await bridge.ComposeAsync(new { action = "submit", sessionId = id, text, files,
                        mode = steer ? "steer" : "queue", confirmPermission = permissionChange });
                    result = response["result"]?.ToString();
                }
                if (preset == null)
                {
                    var echo = text + string.Concat(target.Files.Select(f => " [" + f.name + "]"));
                    if (text.Length > 0) history.Record(id, text);
                    target.Files.Clear();
                    target.Text = "";
                    if (target == draft)
                    {
                        Input.Clear();
                        RenderFiles();
                        Submitted?.Invoke(id, echo);
                    }
                }
                if (target == draft)
                {
                    Notice(result);
                    if (command) Refresh();
                }
            }
            catch (Exception ex) { if (target == draft) Notice(ex.Message); }
            finally { target.Sending = false; UpdateEnabled(); }
        }
    }
}
