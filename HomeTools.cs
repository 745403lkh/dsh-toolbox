using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Review")]

namespace WpfShell
{
    internal static class HomeToolOptions
    {
        internal static readonly string[] Tools = { "SessionEdit", "Plugin", "Backup", "Safety", "Log", "Hud",
            "Web", "Diagnose", "Repair", "Install" };
        internal static List<string> Defaults() => Tools.Take(6).ToList();
        private static string Location => Path.Combine(BridgeClient.StateDirectory, "home-tools.json");

        internal static List<string> Load()
        {
            try
            {
                if (File.Exists(Location))
                {
                    var saved = JsonSerializer.Deserialize<string[]>(File.ReadAllText(Location));
                    if (saved != null)
                    {
                        var valid = saved.Where(id => Tools.Contains(id)).Distinct().ToList();
                        if (saved.Length == 0 || valid.Count > 0) return valid;
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
            return Defaults();
        }

        internal static void Place(List<string> items, string key, int? position)
        {
            items.Remove(key);
            if (position.HasValue) items.Insert(Math.Clamp(position.Value, 0, items.Count), key);
        }

        internal static void Save(List<string> selection)
        {
            Directory.CreateDirectory(BridgeClient.StateDirectory);
            string temp = Location + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(selection));
                File.Move(temp, Location, true);
            }
            finally { File.Delete(temp); }
        }
    }

    public partial class MainWindow
    {
        private List<string> pinned = HomeToolOptions.Load();

        private void ResizeHomeTools()
        {
            int columns = pinned.Count == 4 ? 2 : Math.Clamp(pinned.Count, 1, 3);
            HomeTools.Columns = columns;
            int rows = Math.Max(2, (pinned.Count + columns - 1) / columns);
            double height = Math.Clamp((WorkspaceSurface.ActualHeight - 494) / rows, 70, 88);
            foreach (FrameworkElement card in HomeTools.Children) card.MinHeight = height;
        }

        private void RenderHomeTools()
        {
            HomeTools.Children.Clear();
            foreach (string key in pinned)
            {
                string id = key.ToLowerInvariant();
                var icon = new Image();
                icon.SetResourceReference(Image.SourceProperty, "Icon." + id);
                icon.SetResourceReference(WidthProperty, "CardSymbolSize");
                icon.SetResourceReference(HeightProperty, "CardSymbolSize");
                var box = new Border { Child = icon, CornerRadius = new CornerRadius(10),
                    Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
                box.SetResourceReference(Border.BackgroundProperty, "CardSymbolFill");
                box.SetResourceReference(Border.PaddingProperty, "CardSymbolBox");
                box.SetResourceReference(Border.BorderThicknessProperty, "CardSymbolEdge");
                box.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
                var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
                label.SetResourceReference(TextBlock.TextProperty, "Card" + key + "Title");
                label.SetResourceReference(TextBlock.FontSizeProperty, "CardTitleSize");
                var hint = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.Normal,
                    TextWrapping = TextWrapping.Wrap, MaxHeight = 34, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 0) };
                hint.SetResourceReference(TextBlock.TextProperty, "Card" + key + "Desc");
                hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, hint } };
                var card = new Button { Tag = id, Content = new DockPanel { Children = { box, text } },
                    HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(16, 9, 16, 9) };
                card.SetResourceReference(StyleProperty, "CardButtonStyle");
                card.SetResourceReference(AutomationProperties.NameProperty, "Card" + key + "Title");
                card.SetResourceReference(ToolTipProperty, "Card" + key + "Desc");
                if (id == "hud") card.Click += HudCard_Click;
                else card.Click += Module_Click;
                Motion.Attach(card, true);
                if (id != "hud")
                {
                    HomeTools.Children.Add(new Grid { Children = { card } });
                    continue;
                }

                // Keep the settings hit area independent of the launch button.
                card.Padding = new Thickness(12, 9, 52, 9);
                var settings = new Button
                {
                    Content = "\uE713", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16,
                    Padding = new Thickness(0), Width = 32, Height = 32, Margin = new Thickness(0, 0, 20, 10),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
                };
                settings.SetResourceReference(ToolTipProperty, "NavHud");
                settings.SetResourceReference(AutomationProperties.NameProperty, "NavHud");
                settings.Click += (_, _) => OpenHudSettings();
                Motion.Attach(settings);
                card.MinHeight = 0;
                HomeTools.Children.Add(new Grid { Children = { card, settings } });
            }
            ResizeHomeTools();
        }

        private List<string> draft;
        private Button dragTile;
        private Point dragStart;
        private Point pressPoint;
        private List<string> preview;
        private bool validDrop;

        private void CustomizeTools_Click(object sender, RoutedEventArgs e)
        {
            draft = pinned.ToList();
            ShowToolEditor(true);
            RenderEditor();
            HomeToolsScroll.ScrollToTop();
            Motion.Enter(ToolEditor, -10);
        }

        private void ShowToolEditor(bool editing)
        {
            foreach (var item in new FrameworkElement[] { HealthAction, ContinueSection, ToolsHeader, HomeTools, RecentTools, ProfileRow })
                item.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
            ToolEditor.Visibility = EditActions.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        }

        private void CloseToolEditor()
        {
            draft = null;
            EndToolDrag();
            PinnedGrid.Children.Clear();
            AvailableGrid.Children.Clear();
            ShowToolEditor(false);
            HomeToolsScroll.ScrollToTop();
            CustomizeToolsButton.Focus();
        }

        private void ResetTools_Click(object sender, RoutedEventArgs e)
        {
            var before = ToolPositions();
            draft = HomeToolOptions.Defaults();
            RenderEditor();
            AnimateTools(before);
        }

        private void CancelTools_Click(object sender, RoutedEventArgs e) => CloseToolEditor();

        private void DoneTools_Click(object sender, RoutedEventArgs e)
        {
            try { HomeToolOptions.Save(draft); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, error.Message, S("CustomizeTools"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            pinned = draft;
            CloseToolEditor();
            RenderHomeTools();
            Motion.Enter(HomeTools);
        }

        private void RenderEditor(string focusKey = null)
        {
            PinnedGrid.Children.Clear();
            AvailableGrid.Children.Clear();
            var layout = preview ?? draft;
            PinnedCount.Text = $"{layout.Count} / {HomeToolOptions.Tools.Length}";
            int available = HomeToolOptions.Tools.Length - layout.Count;
            AvailableCount.Text = available.ToString();
            AvailableGrid.Columns = available is 5 or 6 or 9 ? 3 : 4;
            EmptyPinned.Visibility = layout.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyAvailable.Visibility = layout.Count == HomeToolOptions.Tools.Length ? Visibility.Visible : Visibility.Collapsed;
            foreach (string key in layout.Concat(HomeToolOptions.Tools.Except(layout)))
            {
                bool selected = layout.Contains(key);
                var group = selected ? PinnedGrid : AvailableGrid;
                if (preview != null && Equals(dragTile.Tag, key))
                {
                    var gap = new Border { Height = selected ? 66 : 56, Margin = new Thickness(0, 0, 10, 10),
                        BorderThickness = new Thickness(1.5), Opacity = .65 };
                    gap.SetResourceReference(Border.CornerRadiusProperty, "ModuleRadius");
                    gap.SetResourceReference(Border.BorderBrushProperty, "AccentInkBrush");
                    gap.SetResourceReference(Border.BackgroundProperty, "RowSelection");
                    group.Children.Add(gap);
                    continue;
                }
                var icon = new Image { Width = selected ? 28 : 23, Height = selected ? 28 : 23, Margin = new Thickness(0, 0, selected ? 11 : 8, 0) };
                icon.SetResourceReference(Image.SourceProperty, "Icon." + key.ToLowerInvariant());
                var title = new TextBlock { FontSize = selected ? 14 : 13, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                    TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
                title.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
                title.SetResourceReference(TextBlock.TextProperty, "Card" + key + "Title");
                var tile = new Button { Tag = key, DataContext = selected, Height = selected ? 66 : 56,
                    Style = (Style)ToolEditor.FindResource("EditTile"),
                    Content = new DockPanel { Children = { icon, title } } };
                tile.SetResourceReference(ToolTipProperty, "ToolDrag");
                AutomationProperties.SetName(tile, S(selected ? "ToolRemove" : "ToolAdd") + " " + S("Card" + key + "Title"));
                tile.Click += (_, _) => ChangeTool(key, selected ? null : draft.Count);
                tile.PreviewMouseLeftButtonDown += StartToolDrag;
                tile.PreviewKeyDown += (_, args) =>
                {
                    if (dragTile != null || !selected || Keyboard.Modifiers != ModifierKeys.Control) return;
                    int delta = args.Key switch { Key.Left => -1, Key.Right => 1,
                        Key.Up => -PinnedGrid.Columns, Key.Down => PinnedGrid.Columns, _ => 0 };
                    if (delta == 0) return;
                    args.Handled = true;
                    ChangeTool(key, draft.IndexOf(key) + delta);
                };
                group.Children.Add(tile);
                if (key == focusKey) tile.Focus();
            }
        }

        // Sample the current visual positions, including any slide still in progress.
        private IEnumerable<FrameworkElement> EditorItems() =>
            PinnedGrid.Children.OfType<Button>().Concat(AvailableGrid.Children.OfType<Button>())
                .Concat(DragLayer.Children.OfType<Button>()).Cast<FrameworkElement>().Append(ToolDivider);

        private Dictionary<string, Point> ToolPositions() => EditorItems().ToDictionary(
            item => item.Tag as string ?? item.Name, item => item.TranslatePoint(new Point(), ToolEditor));

        private void AnimateTools(Dictionary<string, Point> before)
        {
            ToolDivider.RenderTransform = Transform.Identity;
            ToolEditor.UpdateLayout();
            foreach (var item in EditorItems())
            {
                if (item == dragTile || !before.TryGetValue(item.Tag as string ?? item.Name, out var origin)) continue;
                Motion.SlideFrom(item, origin - item.TranslatePoint(new Point(), ToolEditor));
            }
        }

        private void ChangeTool(string key, int? index)
        {
            if (dragTile != null) return;
            var before = ToolPositions();
            HomeToolOptions.Place(draft, key, index);
            RenderEditor(key);
            AnimateTools(before);
        }

        private void StartToolDrag(object sender, MouseButtonEventArgs e)
        {
            var tile = (Button)sender;
            tile.Focus();
            // Capture on the stable parent so rearranging children cannot interrupt the drag.
            if (!ToolEditor.CaptureMouse()) return;
            e.Handled = true;
            dragTile = tile;
            validDrop = false;
            dragStart = e.GetPosition(tile);
            pressPoint = e.GetPosition(ToolEditor);
        }

        private void ToolCaptureLost(object sender, MouseEventArgs e)
        {
            if (dragTile != null && !ToolEditor.IsMouseCaptured) EndToolDrag();
        }

        private void PreviewToolPosition(Point point)
        {
            string key = (string)dragTile.Tag;
            var next = draft.ToList();
            validDrop = new Rect(ToolEditor.RenderSize).Contains(point);
            if (validDrop && point.Y <= PinnedGrid.ActualHeight)
            {
                int columns = PinnedGrid.Columns;
                int rows = Math.Max(1, (PinnedGrid.Children.Count + columns - 1) / columns);
                double column = point.X * columns / PinnedGrid.ActualWidth;
                int index = Math.Min(rows - 1, (int)(point.Y * rows / PinnedGrid.ActualHeight)) * columns
                    + Math.Min(columns - 1, (int)column);
                if (!draft.Contains(key) && index == draft.Count - 1 && column % 1 > .5) index++;
                HomeToolOptions.Place(next, key, index);
            }
            else if (validDrop && point.Y >= AvailableGrid.TranslatePoint(new Point(), ToolEditor).Y)
                HomeToolOptions.Place(next, key, null);
            else if (validDrop && preview != null)
                return; // Keep the last insertion point while crossing the section heading.

            if (preview != null && preview.SequenceEqual(next)) return;
            var before = ToolPositions();
            if (preview == null)
            {
                ToolEditor.MinHeight = ToolEditor.ActualHeight;
                dragTile.Width = dragTile.ActualWidth;
                Motion.Lift(dragTile);
                dragTile.Margin = new Thickness(0);
                dragTile.Opacity = .93;
                ToolTipService.SetIsEnabled(dragTile, false);
                ToolEditor.Focus();
                ((Panel)dragTile.Parent).Children.Remove(dragTile);
                DragLayer.Children.Add(dragTile);
            }
            preview = next;
            dragTile.DataContext = preview.Contains(key);
            RenderEditor();
            AnimateTools(before);
        }

        private void MoveToolDrag(object sender, MouseEventArgs e)
        {
            if (dragTile == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { EndToolDrag(); return; }
            var point = e.GetPosition(ToolEditor);
            var delta = point - pressPoint;
            if (preview == null && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            PreviewToolPosition(point);
            Canvas.SetLeft(dragTile, point.X - dragStart.X);
            Canvas.SetTop(dragTile, point.Y - dragStart.Y);
            double y = e.GetPosition(HomeToolsScroll).Y;
            if (y < 22) HomeToolsScroll.LineUp();
            else if (y > HomeToolsScroll.ActualHeight - 22) HomeToolsScroll.LineDown();
        }

        private void FinishToolDrag(object sender, MouseButtonEventArgs e)
        {
            if (dragTile == null) return;
            e.Handled = true;
            string key = (string)dragTile.Tag;
            bool click = preview == null && new Rect(dragTile.RenderSize).Contains(e.GetPosition(dragTile));
            EndToolDrag(new Rect(ToolEditor.RenderSize).Contains(e.GetPosition(ToolEditor)));
            if (click) ChangeTool(key, draft.Contains(key) ? null : draft.Count);
        }

        private void EndToolDrag(bool commit = false)
        {
            var tile = dragTile;
            dragTile = null;
            if (ToolEditor.IsMouseCaptured) ToolEditor.ReleaseMouseCapture();
            if (preview == null) return;
            var before = ToolPositions();
            if (commit && validDrop) draft = preview;
            preview = null;
            ToolEditor.MinHeight = 0;
            DragLayer.Children.Clear();
            if (draft == null) return;
            RenderEditor((string)tile.Tag);
            AnimateTools(before);
        }
    }
}
