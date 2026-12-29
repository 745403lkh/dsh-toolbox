using static WpfShell.PageControls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Documents;
using System.Windows.Media;

namespace WpfShell
{
    internal sealed partial class SessionEditPage
    {
        // Highlight a valid drop target without moving or repainting a live visual of the source.
        private sealed class DragPreview : Adorner
        {
            private readonly Pen outline;
            private FrameworkElement target;

            private DragPreview(FrameworkElement root, FrameworkElement source) : base(root)
            {
                outline = new Pen((Brush)source.FindResource("AccentInkBrush"), 2);
                IsHitTestVisible = false;
            }

            private void Track(object sender, DragEventArgs e)
            {
                if (target == null) return;
                Point pointer = e.GetPosition(AdornedElement);
                if (!target.IsVisible || !AdornedElement.IsAncestorOf(target) ||
                    !new Rect(target.TranslatePoint(new Point(), AdornedElement), target.RenderSize).Contains(pointer))
                    Clear();
            }

            private void Leave(object sender, DragEventArgs e)
            {
                if (!new Rect(AdornedElement.RenderSize).Contains(e.GetPosition(AdornedElement)))
                    Clear();
            }

            private void Clear()
            {
                if (target == null) return;
                target = null;
                InvalidateVisual();
            }

            public void Highlight(FrameworkElement destination)
            {
                if (target == destination) return;
                target = destination;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext dc)
            {
                if (target == null || !target.IsVisible || !AdornedElement.IsAncestorOf(target)) return;
                var bounds = new Rect(target.TranslatePoint(new Point(), AdornedElement), target.RenderSize);
                if (bounds.Width < 2 || bounds.Height < 2) return;
                bounds.Inflate(-1, -1);
                dc.DrawRoundedRectangle(null, outline, bounds, 4, 4);
            }

            internal static DragPreview Create(FrameworkElement source) =>
                Window.GetWindow(source)?.Content is FrameworkElement root ? new DragPreview(root, source) : null;

            internal void Run(Action drag, UIElement dragSource)
            {
                var layer = AdornerLayer.GetAdornerLayer(AdornedElement);
                if (layer == null) { drag(); return; }
                layer.Add(this);
                AdornedElement.PreviewDragOver += Track;
                AdornedElement.PreviewDragLeave += Leave;
                GiveFeedbackEventHandler feedback = (_, e) => { if (e.Effects == DragDropEffects.None) Clear(); };
                dragSource.GiveFeedback += feedback;
                try { drag(); }
                finally
                {
                    AdornedElement.PreviewDragOver -= Track;
                    AdornedElement.PreviewDragLeave -= Leave;
                    dragSource.GiveFeedback -= feedback;
                    layer.Remove(this);
                    Clear();
                }
            }
        }

        private static void WireSessionDrag(ListBox from, ListBox to, Button move, Button copy)
        {
            object marker = new object();
            DragPreview feedback = null;
            const string format = "DSHToolbox.SessionList";
            Point start = default;
            ListBoxItem pressed = null;
            from.ToolTip = T("拖到另一侧移动，按住 Ctrl 拖动复制。", "Drag across to move. Hold Ctrl to copy.");
            from.PreviewMouseLeftButtonDown += (_, e) =>
            {
                pressed = ItemsControl.ContainerFromElement(from, e.OriginalSource as DependencyObject) as ListBoxItem;
                start = e.GetPosition(from);
            };
            from.PreviewMouseLeftButtonUp += delegate { pressed = null; };
            from.PreviewMouseMove += (_, e) =>
            {
                if (!to.IsVisible || pressed == null || e.LeftButton != MouseButtonState.Pressed || !move.IsEnabled || !copy.IsEnabled) return;
                var delta = e.GetPosition(from) - start;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance) return;
                feedback = DragPreview.Create(pressed);
                pressed.IsSelected = true;
                pressed = null;
                from.ReleaseMouseCapture();
                void Drag() => DragDrop.DoDragDrop(from, new DataObject(format, marker), DragDropEffects.Copy | DragDropEffects.Move);
                try { if (feedback != null) feedback.Run(Drag, from); else Drag(); }
                finally { feedback = null; }
            };
            to.AllowDrop = true;
            to.DragOver += (_, e) =>
            {
                e.Effects = !ReferenceEquals(e.Data.GetData(format), marker) ? DragDropEffects.None :
                    e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) ? DragDropEffects.Copy : DragDropEffects.Move;
                if (e.Effects != DragDropEffects.None) feedback?.Highlight(to);
                e.Handled = true;
            };
            to.Drop += (_, e) =>
            {
                if (!ReferenceEquals(e.Data.GetData(format), marker)) return;
                e.Handled = true;
                var action = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) ? copy : move;
                if (feedback != null) feedback.Visibility = Visibility.Hidden;
                if (action.IsEnabled) action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
        }

        private sealed class WorkspaceBrowser
        {
            private sealed class CardEntry
            {
                internal SessionEditWorkspace Workspace;
                internal Border View;
                internal TextBlock Details, PathLabel;
                internal DateTime Last;
            }
            private readonly List<CardEntry> entries = new();
            private readonly WrapPanel cards;
            private readonly SessionEditorService service;
            private readonly PageLease lease;
            private readonly TextBox query = new() { Width = 210, Padding = new Thickness(6), Margin = new Thickness(8,0,10,0) };
            private readonly ComboBox order = new() { Width = 130, SelectedIndex = 0, VerticalContentAlignment = VerticalAlignment.Center };
            private readonly CheckBox starred = new() { Content = T("仅收藏", "Starred"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12,0,12,0) };
            private readonly HashSet<string> stars;
            private bool metadataReady;
            private static string Favorites => Path.Combine(BridgeClient.StateDirectory, "workspace-stars.json");

            internal WorkspaceBrowser(StackPanel page, WrapPanel cards, SessionEditorService service, PageLease lease)
            {
                this.cards = cards;
                this.service = service;
                this.lease = lease;
                try { stars = JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(Favorites)) ?? new(); }
                catch { stars = new(); }
                var tools = new WrapPanel { Margin = new Thickness(0,4,0,10) };
                tools.Children.Add(Hint(T("名称或路径", "Name or path")));
                tools.Children.Add(query);
                order.ItemsSource = new[] { T("最近会话", "Recent chat"), T("名称", "Name"), T("会话数", "Session count") };
                order.SelectedIndex = 0;
                tools.Children.Add(order);
                tools.Children.Add(starred);
                SearchShortcut(page, query);
                var wide = new CheckBox { Content = T("列表", "List"), VerticalAlignment = VerticalAlignment.Center };
                tools.Children.Add(wide);
                void Resize()
                {
                    double width = Math.Max(180, cards.ActualWidth - 10);
                    foreach (var entry in entries) entry.View.Width = wide.IsChecked == true ? width : Math.Min(230, width);
                }
                wide.Click += delegate { Resize(); };
                cards.SizeChanged += delegate { Resize(); };
                page.Children.Insert(1, tools);
                query.TextChanged += delegate { Render(); };
                order.SelectionChanged += delegate { Render(); };
                starred.Click += delegate { Render(); };
            }

            internal void Register(SessionEditWorkspace ws, Border card, StackPanel content, ContextMenu menu, TextBlock path)
            {
                var detail = new TextBlock { FontSize = 11, Foreground = Muted, Margin = new Thickness(0,5,0,0), TextTrimming = TextTrimming.CharacterEllipsis };
                content.Children.Add(detail);
                var entry = new CardEntry { Workspace = ws, View = card, Details = detail, PathLabel = path };
                entries.Add(entry);
                string key = service.DshHome + "|" + ws.Id;
                var favorite = new MenuItem { Header = T("收藏工作区", "Star workspace"), IsCheckable = true, IsChecked = stars.Contains(key) };
                favorite.Click += delegate
                {
                    try
                    {
                        if (favorite.IsChecked) stars.Add(key); else stars.Remove(key);
                        Directory.CreateDirectory(BridgeClient.StateDirectory);
                        File.WriteAllText(Favorites, JsonSerializer.Serialize(stars));
                        Render();
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                };
                menu.Items.Insert(0, favorite);
                var size = new MenuItem { Header = T("计算项目大小", "Calculate project size") };
                size.Click += async delegate
                {
                    size.IsEnabled = false;
                    try
                    {
                        long bytes = await Task.Run(() => new DirectoryInfo(ws.Path).EnumerateFiles("*", new EnumerationOptions
                        { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint }).Sum(f => f.Length));
                        if (lease.IsCurrent) MessageBox.Show(ws.Path + "\n" + FormatBytes(bytes), T("项目文件（不含链接）", "Project files excluding links"));
                    }
                    catch (Exception ex) { if (lease.IsCurrent) MessageBox.Show(ex.Message); }
                    finally { if (lease.IsCurrent) size.IsEnabled = true; }
                };
                menu.Items.Insert(1, size);
            }

            internal async void Start()
            {
                cards.Children.Add(Hint(T("正在读取工作区…", "Loading workspaces…")));
                try
                {
                var metadata = await Task.Run(() =>
                {
                    var catalog = new SessionCatalog(service.DshHome);
                    return entries.Select(entry =>
                    {
                        string path = entry.Workspace.Path;
                        DateTime last = default;
                        try
                        {
                            if (!string.IsNullOrEmpty(path))
                                last = catalog.ListSessions(SessionEditorService.EncodeWorkspacePath(path)).FirstOrDefault()?.Modified ?? default;
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                        return (entry, last, available: Directory.Exists(path));
                    }).ToArray();
                });
                if (!lease.IsCurrent) return;
                foreach (var (entry,last,available) in metadata)
                {
                    entry.Last = last;
                    if (!available && !string.IsNullOrEmpty(entry.Workspace.Path))
                    {
                        entry.PathLabel.Text = T("目录不可访问 · ", "Unavailable · ") + entry.Workspace.Path;
                        entry.PathLabel.Foreground = Brushes.DarkOrange;
                    }
                }
                metadataReady = true;
                Render();
                }
                catch (Exception ex)
                {
                    if (lease.IsCurrent)
                    {
                        cards.Children.Clear();
                        cards.Children.Add(Hint(T("读取工作区失败：", "Failed to read workspaces: ") + ex.Message));
                    }
                }
            }

            private void Render()
            {
                if (!metadataReady) return;
                bool Star(CardEntry x) => stars.Contains(service.DshHome + "|" + x.Workspace.Id);
                var results = entries.Where(x => (!starred.IsChecked.GetValueOrDefault() || Star(x)) &&
                    (x.Workspace.Title + " " + x.Workspace.Path).Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase));
                var sorted = results.OrderByDescending(Star);
                sorted = order.SelectedIndex switch
                {
                    1 => sorted.ThenBy(x => x.Workspace.Title),
                    2 => sorted.ThenByDescending(x => x.Workspace.SessionCount),
                    _ => sorted.ThenByDescending(x => x.Last)
                };
                var visible = sorted.ToList();
                foreach (var entry in visible)
                    entry.Details.Text = (Star(entry) ? "★  " : "") + (entry.Last == default ? T("暂无会话记录", "No recorded activity") : entry.Last.ToString("yyyy-MM-dd HH:mm"));
                if (visible.Count > 0 && cards.Children.Cast<UIElement>().SequenceEqual(visible.Select(e => e.View))) return;
                cards.Children.Clear();
                foreach (var entry in visible) cards.Children.Add(entry.View);
                if (visible.Count == 0) cards.Children.Add(Hint(T("没有匹配的工作区。", "No matching workspaces.")));
            }
        }
    }
}
