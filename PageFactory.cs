using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    internal static partial class PageFactory
    {
        private static Brush Ink => (Brush)Application.Current.FindResource("InkBrush");
        private static Brush Muted => (Brush)Application.Current.FindResource("MutedBrush");
        private static Brush Line => (Brush)Application.Current.FindResource("LineBrush");
        private static Brush Accent => (Brush)Application.Current.FindResource("AccentInkBrush");
        private static Brush Danger => Theme.Current == ThemeKind.Dark ? Brushes.LightSalmon : new SolidColorBrush(Color.FromRgb(180, 35, 24));
        private static Brush Success => Theme.Current == ThemeKind.Dark ? Brushes.LightGreen : new SolidColorBrush(Color.FromRgb(22, 128, 60));

        private static int sessionEditTab;
        private static SessionArchiveFilter sessionEditArchiveFilter;
        internal static void SelectSessionTab(bool workspace) => sessionEditTab = workspace ? 1 : 0;
        private static string sessionEditSourceId;
        private static string sessionEditTargetId;
        private static HashSet<string> sessionEditSelected = new HashSet<string>();
        private static int sessionEditActiveSide;
        private static string sessionEditWsSourceId;
        private static string sessionEditWsTargetId;

        public static FrameworkElement Create(string id, MainForm controller, Action refresh, out string title)
        {
            switch (id)
            {
                case "plugin": title = T("插件控制", "Plugin Control"); return PluginPage(controller, refresh);
                case "safety": title = T("安全模式", "Safe Mode"); return SafetyPage(controller, refresh);
                case "backup": title = T("备份恢复", "Backup & Restore"); return BackupPage(controller, refresh);
                case "web": title = T("Web 端 DSH", "Web DSH"); return WebPage(controller, refresh);
                case "diagnose": title = T("一键诊断", "Quick Diagnosis"); return DiagnosePage(controller, refresh);
                case "log": title = T("日志分析", "Log Analysis"); return LogPage(controller, refresh);
                case "repair": title = T("修复工具", "Repair Tools"); return RepairPage(controller, refresh);
                case "sessionedit": title = T("会话编辑", "Session Editor"); return SessionEditPage(controller, refresh);
                case "install": title = T("重装 DSH", "Reinstall DSH"); return ReinstallPage(controller, refresh);
                case "hud": title = T("悬浮窗 HUD", "Floating HUD"); return HudPage.Create(controller, refresh);
                case "about": title = T("关于", "About"); return AboutPage();
                default: title = T("工具箱", "Toolbox"); return new StackPanel();
            }
        }

        private static string T(string zh, string en) { return L.IsEnglish ? en : zh; }

        private static TextBlock Heading(string text, double size = 16)
        {
            var title = new TextBlock { Text = text, FontSize = size };
            title.SetResourceReference(FrameworkElement.StyleProperty, "SectionHeading");
            return title;
        }

        private static TextBlock Hint(string text)
        {
            var hint = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return hint;
        }

        internal static Border Card(UIElement child, double top = 0)
        {
            var card = new Border { Margin = new Thickness(0, top, 0, 10), Child = child };
            card.SetResourceReference(FrameworkElement.StyleProperty, "PanelCard");
            return card;
        }

        private static Button Btn(string text, Action click, bool primary = false)
        {
            Button button = new Button
            {
                Content = text,
                Height = 32,
                MinWidth = 86,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(0, 0, 8, 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "ActionStyle");
            if (primary) button.FontWeight = FontWeights.SemiBold;
            if (primary)
            {
                button.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                button.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
                button.SetResourceReference(Control.BorderBrushProperty, "AccentInkBrush");
            }
            Motion.Attach(button);
            button.Click += delegate { click(); };
            return button;
        }

        private static StackPanel Page()
        {
            return new StackPanel { Margin = new Thickness(0) };
        }

        private class PluginRow
        {
            public BundleInfo Bundle;
            public bool? Compatible;
            public string Status { get { return Bundle.Enabled ? T("启用", "Enabled") : T("禁用", "Disabled"); } }
            public string PackageName => Bundle.Name;
            public string Name { get { return string.IsNullOrEmpty(Bundle.DisplayName) ? Bundle.Name : Bundle.DisplayName; } }
            public string Version { get { return Bundle.Version ?? ""; } }
            public string Notes => (Compatible == false ? T("版本冲突 · ", "Incompatible · ") : "") + PluginNotes(Bundle);
            public string UpdateInfo
            {
                get
                {
                    PluginUpdateState state;
                    if (!PluginUpdates.TryGetValue(Bundle.Name ?? "", out state) || !state.Checked) return "";
                    if (!string.IsNullOrEmpty(state.Error)) return T("检查失败", "check failed");
                    if (!state.Updatable) return T("已是最新", "up to date");
                    if (state.Compatible == false) return T("可更新 ", "update ") + state.LatestVersion + T("（更新后不匹配）", " (incompatible after update)");
                    return T("可更新 ", "update ") + state.LatestVersion;
                }
            }
        }

        private static string PluginNotes(BundleInfo bundle)
        {
            List<string> notes = new List<string>();
            if (bundle.Self) notes.Add(T("本工具", "this tool"));
            if (bundle.Protected) notes.Add(T("受保护", "protected"));
            notes.Add(bundle.Official ? T("官方", "official") : T("第三方", "third-party"));
            if (bundle.Builtin) notes.Add(T("内置", "built-in"));
            else if (!bundle.Installed) notes.Add(T("未安装", "not installed"));
            else notes.Add(T("已安装", "installed"));
            return string.Join(" / ", notes.ToArray());
        }

        private static string pluginQuery = "";
        private static int pluginScope;
        private static string lastPlugin;
        private static bool browseSessions { get => DisplayOptions.Reading; set => DisplayOptions.Reading = value; }

        private static void SearchShortcut(FrameworkElement page, TextBox box)
        {
            page.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != System.Windows.Input.Key.F || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
                box.Focus();
                box.SelectAll();
                e.Handled = true;
            };
        }

        private static FrameworkElement PluginPage(MainForm controller, Action refresh)
        {
            controller.RefreshState();
            ProfileSnapshot snapshot = controller.Snapshot;
            List<PluginRow> all = new List<PluginRow>();
            if (snapshot != null && snapshot.Bundles != null)
            {
                foreach (BundleInfo bundle in snapshot.Bundles)
                {
                    var row = new PluginRow { Bundle = bundle };
                    if (!string.IsNullOrEmpty(bundle.PackagePath))
                    {
                        try
                        {
                            using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(bundle.PackagePath, "package.json")));
                            row.Compatible = DshCompatible(manifest.RootElement, DshEnvironment.InstalledVersion);
                        }
                        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { }
                    }
                    all.Add(row);
                }
            }

            DataGrid grid = null;
            StackPanel top = new StackPanel();
            TextBlock summary = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 0, 0, 8) };
            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal };
            TextBox filter = new TextBox { Width = 220, Height = 30, Margin = new Thickness(0, 0, 8, 8), VerticalContentAlignment = VerticalAlignment.Center };
            var search = new Grid();
            search.Children.Add(filter);
            var placeholder = new TextBlock { Text = T("搜索插件、包名或备注", "Search plugins or notes"),
                Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
                Margin = new Thickness(9, 0, 12, 8) };
            search.Children.Add(placeholder);
            System.Windows.Automation.AutomationProperties.SetName(filter, placeholder.Text);
            actions.Children.Add(search);
            var scope = new ComboBox { Width = 130, Height = 30, Margin = new Thickness(0,0,8,8),
                ItemsSource = new[] { T("全部插件", "All plugins"), T("已启用", "Enabled"), T("已禁用", "Disabled"),
                    T("第三方", "Third-party"), T("缺失或冲突", "Missing / conflict") }, SelectedIndex = 0 };
            actions.Children.Add(scope);
            actions.Children.Add(Btn(T("刷新", "Refresh"), delegate { refresh(); }));
            actions.Children.Add(Btn(T("检查全部更新", "Check updates"), async delegate { await CheckAllUpdates(controller, grid, refresh); }, true));
            var more = Btn(T("更多  ▾", "More  ▾"), delegate { });
            var menu = new ContextMenu { PlacementTarget = more, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            void Option(string label, RoutedEventHandler handler)
            {
                var option = new MenuItem { Header = label };
                option.Click += handler;
                menu.Items.Add(option);
            }
            Option(T("检查选中插件", "Check selected"), async delegate { await CheckSelectedUpdate(controller, grid, refresh); });
            Option(T("更新选中插件", "Update selected"), delegate { UpdateSelected(controller, grid, refresh); });
            Option(T("更新所有兼容插件", "Update compatible plugins"), async delegate { await UpdateAllCompatible(controller, grid, refresh); });
            Option(T("打开配置目录", "Open profile"), delegate { if (controller.Store != null) controller.OpenFolder(controller.Store.ProfileDir); });
            more.Click += delegate { menu.IsOpen = true; };
            actions.Children.Add(more);
            top.Children.Add(actions);
            top.Children.Add(summary);
            pluginProgressPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 6) };
            pluginProgressBar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 1, Value = 0 };
            pluginProgressText = new TextBlock { FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 2, 0, 0) };
            pluginProgressPanel.Children.Add(pluginProgressBar);
            pluginProgressPanel.Children.Add(pluginProgressText);
            top.Children.Add(pluginProgressPanel);

            grid = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                CanUserAddRows = false,
                SelectionMode = DataGridSelectionMode.Extended,
                SelectionUnit = DataGridSelectionUnit.FullRow,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                RowHeight = 40,
                Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                BorderBrush = Line,
                BorderThickness = new Thickness(1),
                CanUserResizeRows = false
            };
            grid.SetResourceReference(FrameworkElement.StyleProperty, "PluginGridStyle");
            grid.SetResourceReference(DataGrid.ColumnHeaderStyleProperty, "TableHeader");
            grid.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "LineBrush");
            grid.Columns.Add(TextColumn(T("状态", "Status"), "Status", 78, "Status"));
            var nameColumn = TextColumn(T("插件", "Plugin"), "Name", new DataGridLength(1, DataGridLengthUnitType.Star), "PackageName");
            nameColumn.MinWidth = 134;
            grid.Columns.Add(nameColumn);
            grid.Columns.Add(TextColumn(T("版本", "Version"), "Version", 110, "Version"));
            grid.Columns.Add(TextColumn(T("更新", "Update"), "UpdateInfo", 105, "UpdateInfo"));
            grid.Columns[0].MinWidth = 78;
            grid.Columns[2].MinWidth = 80;
            grid.Columns[3].MinWidth = 85;
            for (int i = 0; i < grid.Columns.Count; i++)
            {
                if (i != 1 && i < DisplayOptions.ColumnWidths.Length && DisplayOptions.ColumnWidths[i] is >= 78 and <= 360)
                    grid.Columns[i].Width = DisplayOptions.ColumnWidths[i];
            }
            grid.PreviewMouseLeftButtonUp += delegate {
                DisplayOptions.ColumnWidths = grid.Columns.Select(c => c.ActualWidth).ToArray();
            };
            grid.BorderThickness = new Thickness(0);
            grid.SetResourceReference(DataGrid.RowBackgroundProperty, "SurfaceBrush");
            grid.Resources[SystemColors.HighlightBrushKey] = Application.Current.FindResource("RowSelection");
            grid.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = Application.Current.FindResource("RowSelection");
            grid.Resources[SystemColors.HighlightTextBrushKey] = Ink;
            grid.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = Ink;
            grid.MouseDoubleClick += delegate { if (grid.SelectedItem != null) ShowSelectedDetails(grid); };

            WrapPanel bottomActions = new WrapPanel { Orientation = Orientation.Horizontal };
            bottomActions.Children.Add(Btn(T("启用选中", "Enable selected"), delegate { ToggleRows(controller, grid, true, refresh); }));
            bottomActions.Children.Add(Btn(T("禁用选中", "Disable selected"), delegate { ToggleRows(controller, grid, false, refresh); }));
            bottomActions.Children.Add(Btn(T("详情", "Details"), delegate { ShowSelectedDetails(grid); }));
            bottomActions.Children.Add(Btn(T("打开目录", "Open folder"), delegate { OpenSelectedFolder(grid); }));
            DockPanel bottomBar = new DockPanel();
            TextBlock bottomHint = new TextBlock { Text = T("对选中的插件：", "Selected plugin:"), FontSize = 11, Foreground = Muted, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) };
            DockPanel.SetDock(bottomHint, Dock.Left);
            bottomBar.Children.Add(bottomHint);
            bottomBar.Children.Add(bottomActions);
            Border bottomCard = Card(bottomBar);
            DockPanel.SetDock(bottomCard, Dock.Bottom);

            var layout = new DockPanel();
            Border toolbar = Card(top);
            DockPanel.SetDock(toolbar, Dock.Top);
            layout.Children.Add(toolbar);
            layout.Children.Add(bottomCard);
            var inspector = Page();
            var detailsPane = new DockPanel();
            DockPanel.SetDock(inspector, Dock.Top);
            detailsPane.Children.Add(inspector);
            var detail = Card(detailsPane);
            detail.Width = 284;
            detail.Margin = new Thickness(12,0,0,10);
            DockPanel.SetDock(detail, Dock.Right);
            layout.Children.Add(detail);
            var table = new Grid();
            table.Children.Add(grid);
            var empty = Hint(T("没有匹配的插件，试试清空搜索或切换筛选条件。", "No matches. Clear the search or change the filter."));
            empty.VerticalAlignment = VerticalAlignment.Center;
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            table.Children.Add(empty);
            layout.Children.Add(Card(table));
            layout.SizeChanged += delegate { detail.Visibility = layout.ActualWidth >= 790 ? Visibility.Visible : Visibility.Collapsed; };
            SearchShortcut(layout, filter);
            layout.PreviewKeyDown += (_, e) => {
                if (e.Key == System.Windows.Input.Key.F5 && !e.IsRepeat) { e.Handled = true; refresh(); }
            };
            void Inspect()
            {
                inspector.Children.Clear();
                if (detailsPane.Children.Count > 1) detailsPane.Children.RemoveAt(1);
                var rows = SelectedRows(grid);
                bottomActions.IsEnabled = rows.Count > 0;
                bottomActions.Children[0].IsEnabled = rows.Any(r => !r.Bundle.Protected && !r.Bundle.Self && !r.Bundle.Enabled);
                bottomActions.Children[1].IsEnabled = rows.Any(r => !r.Bundle.Protected && !r.Bundle.Self && r.Bundle.Enabled);
                bottomActions.Children[3].IsEnabled = rows.Count == 1 && !string.IsNullOrWhiteSpace(rows[0].Bundle.PackagePath);
                bottomHint.Text = T($"已选 {rows.Count} 项", $"{rows.Count} selected");
                if (rows.Count != 1)
                {
                    inspector.Children.Add(Heading(T("插件详情", "Plugin details")));
                    if (rows.Count == 0)
                        inspector.Children.Add(Hint(T("选择插件查看版本和依赖。", "Select a plugin to view its dependencies.")));
                    else
                        detailsPane.Children.Add(new ScrollViewer
                        {
                            Content = Hint(string.Join(Environment.NewLine, rows.Select(r => r.Name))),
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                        });
                    return;
                }
                var row = rows[0];
                lastPlugin = row.PackageName;
                inspector.Children.Add(Heading(row.Name));
                inspector.Children.Add(Hint(row.Status + "  ·  " + row.Notes));
                if (IsNpmUpdatable(row.Bundle))
                {
                    var updates = new WrapPanel();
                    updates.Children.Add(Btn(T("检查此插件", "Check update"), async delegate { await CheckSelectedUpdate(controller, grid, refresh); }));
                    updates.Children.Add(Btn(T("更新此插件", "Update plugin"), delegate { UpdateSelected(controller, grid, refresh); }));
                    inspector.Children.Add(updates);
                }
                else if (row.Bundle.Builtin || row.Bundle.Official)
                    inspector.Children.Add(Hint(T("此组件随 DSH 更新。", "This component is updated with DSH.")));
                detailsPane.Children.Add(PluginDocument.Create(row.Bundle, BuildPluginDetails(row.Bundle), ReadReadme(row.Bundle), true));
            }
            grid.SelectionChanged += delegate { Inspect(); Motion.Enter(inspector, 4); };
            filter.Text = pluginQuery;
            scope.SelectedIndex = pluginScope;

            Action applyFilter = delegate
            {
                placeholder.Visibility = filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                string term = filter.Text.Trim();
                List<PluginRow> visible = new List<PluginRow>();
                foreach (PluginRow row in all)
                {
                    if (scope.SelectedIndex == 1 && !row.Bundle.Enabled ||
                        scope.SelectedIndex == 2 && row.Bundle.Enabled ||
                        scope.SelectedIndex == 3 && row.Bundle.Official ||
                        scope.SelectedIndex == 4 && row.Compatible != false && (row.Bundle.Installed || row.Bundle.Builtin)) continue;
                    if (term.Length == 0 || row.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        row.Bundle.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 || row.Notes.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                        visible.Add(row);
                }
                pluginQuery = filter.Text;
                pluginScope = scope.SelectedIndex;
                grid.ItemsSource = visible;
                grid.SelectedItem = visible.FirstOrDefault(r => r.PackageName == lastPlugin) ?? visible.FirstOrDefault();
                empty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                Inspect();
                int enabled = all.Count(r => r.Bundle.Enabled);
                int conflicts = all.Count(r => r.Compatible == false || !r.Bundle.Installed && !r.Bundle.Builtin);
                summary.Text = T($"共 {all.Count} 个   ·   启用 {enabled}   ·   待排查 {conflicts}   ·   当前显示 {visible.Count}",
                    $"{all.Count} total   ·   {enabled} enabled   ·   {conflicts} need review   ·   {visible.Count} shown");
            };
            filter.TextChanged += delegate { applyFilter(); };
            scope.SelectionChanged += delegate { applyFilter(); };
            applyFilter();
            return layout;
        }

        private static DataGridTextColumn TextColumn(string header, string path, DataGridLength width, string tooltipPath)
        {
            Style style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(7, 0, 4, 0)));
            style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            style.Setters.Add(new Setter(ToolTipService.ToolTipProperty, new System.Windows.Data.Binding(tooltipPath)));
            return new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(path),
                Width = width,
                ElementStyle = style
            };
        }

        private static DataGridTextColumn TextColumn(string header, string path, double width, string tooltipPath)
        {
            return TextColumn(header, path, new DataGridLength(width), tooltipPath);
        }
        private static List<PluginRow> SelectedRows(DataGrid grid)
        {
            List<PluginRow> rows = new List<PluginRow>();
            foreach (object item in grid.SelectedItems) { PluginRow row = item as PluginRow; if (row != null) rows.Add(row); }
            return rows;
        }

        private static void ToggleRows(MainForm controller, DataGrid grid, bool enabled, Action refresh)
        {
            List<PluginRow> rows = SelectedRows(grid);
            if (rows.Count == 0) { MessageBox.Show(T("请先选择插件。", "Select a plugin first.")); return; }
            try
            {
                var changes = rows.Where(r => !r.Bundle.Protected && !r.Bundle.Self && r.Bundle.Enabled != enabled).ToArray();
                if (changes.Length == 0) { MessageBox.Show(T("没有需要更改的可操作插件。", "No eligible changes.")); return; }
                var change = ProfileChange.TogglePlugins(controller.Store, changes.Select(r => r.Bundle.Name).ToArray(), enabled);
                var conflicts = changes.Where(r => r.Compatible == false).Select(r => r.Bundle.Name).ToArray();
                string warning = enabled && conflicts.Length > 0 ? T("与 DSH 版本冲突：", "Incompatible with DSH: ") + string.Join(", ", conflicts) + "\n" : "";
                string affected = string.Join("\n", changes.Select(r => r.Bundle.Name));
                if (MessageBox.Show(warning + affected + T("\n\n写入前自动备份，重启 DSH 生效。", "\n\nBack up first. Restart DSH to apply."),
                    enabled ? T("启用插件", "Enable plugins") : T("禁用插件", "Disable plugins"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                if (!controller.AllowWrite(out bool force)) return;
                change.Apply(force);
                controller.RefreshState();
                refresh();
            }
            catch (Exception error) { MessageBox.Show(error.Message); }
        }

        private static void OpenSelectedFolder(DataGrid grid)
        {
            List<PluginRow> rows = SelectedRows(grid);
            if (rows.Count == 0 || string.IsNullOrEmpty(rows[0].Bundle.PackagePath)) { MessageBox.Show(T("这个插件没有本地包目录。", "No local package folder.")); return; }
            try { Process.Start(new ProcessStartInfo(rows[0].Bundle.PackagePath) { UseShellExecute = true }); } catch (Exception error) { MessageBox.Show(error.Message); }
        }

        private static void ShowSelectedDetails(DataGrid grid)
        {
            List<PluginRow> rows = SelectedRows(grid);
            if (rows.Count == 0) { MessageBox.Show(T("请先选择插件。", "Select a plugin first.")); return; }
            ShowPluginDetails(rows[0].Bundle);
        }

        private static void ShowPluginDetails(BundleInfo bundle)
        {
            Window window = new Window
            {
                Title = T("插件详情", "Plugin details"),
                Width = 760,
                Height = 620,
                Owner = Application.Current.MainWindow,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = (Brush)Application.Current.FindResource("PageBrush")
            };
            Theme.StyleDialog(window);
            Grid root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var header = Theme.DialogTitle(string.IsNullOrEmpty(bundle.DisplayName) ? bundle.Name : bundle.DisplayName + "  ·  " + bundle.Name, "plugin");
            root.Children.Add(Theme.DialogHeader(window, header));
            string readme = ReadReadme(bundle);
            var text = PluginDocument.Create(bundle, BuildPluginDetails(bundle), readme, false);
            Grid.SetRow(text, 1); root.Children.Add(text);
            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            buttons.Children.Add(Btn(T("打开包目录", "Open package folder"), delegate { try { Process.Start(new ProcessStartInfo(bundle.PackagePath) { UseShellExecute = true }); } catch { } }));
            buttons.Children.Add(Btn(T("复制包名", "Copy package name"), delegate { Clipboard.SetText(bundle.Name); }));
            if (readme.Length > 0) buttons.Children.Add(Btn(T("复制 README 摘要", "Copy README excerpt"), () => Clipboard.SetText(readme)));
            buttons.Children.Add(Btn(T("关闭", "Close"), delegate { window.Close(); }));
            Grid.SetRow(buttons, 2); root.Children.Add(buttons);
            window.Content = root;
            window.ShowDialog();
        }

        private static string BuildPluginDetails(BundleInfo bundle)
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine(T("名称      ", "Name      ") + bundle.DisplayName);
            builder.AppendLine(T("包名      ", "Package   ") + bundle.Name);
            builder.AppendLine(T("版本      ", "Version   ") + (string.IsNullOrEmpty(bundle.Version) ? "—" : bundle.Version));
            builder.AppendLine(T("状态      ", "Status    ") + (bundle.Enabled ? T("已启用", "enabled") : T("已禁用", "disabled")));
            builder.AppendLine(T("类型      ", "Kind      ") + PluginNotes(bundle));
            builder.AppendLine(T("安装路径  ", "Path      ") + (string.IsNullOrEmpty(bundle.PackagePath) ? T("未安装或内置", "not installed / built-in") : bundle.PackagePath));
            builder.AppendLine(T("依赖声明  ", "Spec      ") + (string.IsNullOrEmpty(bundle.DependencySpec) ? "—" : bundle.DependencySpec));
            if (!string.IsNullOrEmpty(bundle.PackagePath))
            {
                try
                {
                    using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(bundle.PackagePath, "package.json")));
                    var package = manifest.RootElement;
                    builder.AppendLine("DSH       " + DshRequirementText(package));
                    foreach (string key in new[] { "dependencies", "peerDependencies", "optionalDependencies" })
                    {
                        if (!package.TryGetProperty(key, out var deps) || deps.ValueKind != JsonValueKind.Object) continue;
                        builder.AppendLine(key);
                        foreach (var dep in deps.EnumerateObject()) builder.AppendLine("  " + dep.Name + "  " + dep.Value);
                    }
                }
                catch (Exception ex) { builder.AppendLine(ex.Message); }
            }
            if (!string.IsNullOrEmpty(bundle.Author)) builder.AppendLine(T("作者      ", "Author    ") + bundle.Author);
            if (!string.IsNullOrEmpty(bundle.License)) builder.AppendLine(T("许可      ", "License   ") + bundle.License);
            if (!string.IsNullOrEmpty(bundle.Repository)) builder.AppendLine(T("仓库      ", "Repo      ") + bundle.Repository);
            return builder.ToString().TrimEnd();
        }

        private static string ReadReadme(BundleInfo bundle)
        {
            if (string.IsNullOrEmpty(bundle.PackagePath)) return "";
            string[] names = { "README.md", "README_ZH.md", "README.zh.md", "readme.md" };
            foreach (string name in names)
            {
                string path = Path.Combine(bundle.PackagePath, name);
                if (!File.Exists(path)) continue;
                try
                {
                    const int limit = 7000;
                    using var reader = new StreamReader(path, Encoding.UTF8);
                    var buffer = new char[limit + 1];
                    int length = reader.ReadBlock(buffer, 0, buffer.Length);
                    if (length <= limit) return new string(buffer, 0, length).Trim();
                    int end = char.IsHighSurrogate(buffer[limit - 1]) ? limit - 1 : limit;
                    return new string(buffer, 0, end).TrimEnd() + "\n…";
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
            }
            return "";
        }

        private static async void UpdateSelected(MainForm controller, DataGrid grid, Action refresh)
        {
            List<PluginRow> rows = SelectedRows(grid);
            if (rows.Count == 0) { MessageBox.Show(T("请先选择插件。", "Select a plugin first.")); return; }
            BundleInfo selected = rows[0].Bundle;
            if (selected.Self || selected.Builtin || selected.Official) { MessageBox.Show(T("该插件不走 npm 更新。", "This plugin is not updated through npm.")); return; }
            if (!IsNpmUpdatable(selected)) { MessageBox.Show(T("这个插件不是 npm registry 安装的，无法更新。", "This plugin was not installed from npm registry.")); return; }
            PluginUpdateState state;
            PluginUpdates.TryGetValue(selected.Name ?? "", out state);
            string latest = state != null && state.Checked && !string.IsNullOrEmpty(state.LatestVersion) ? state.LatestVersion : null;
            if (state != null && state.Checked && state.Compatible == false)
            {
                if (MessageBox.Show(T("最新版本 " + state.LatestVersion + " 声明与当前 DSH 不匹配（" + (state.Range ?? "") + "）。更新后可能被 DSH 拒绝。仍要更新吗？",
                        "The latest version " + state.LatestVersion + " is incompatible with this DSH (" + (state.Range ?? "") + "). Continue anyway?"),
                    T("更新插件", "Update plugin"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            }
            string target = latest == null ? T("最新版", "latest") : latest;
            if (MessageBox.Show(T("更新 " + selected.DisplayName + " 到 " + target + "？会先备份 package.json。", "Update " + selected.DisplayName + " to " + target + "? A backup is made first."), T("更新插件", "Update plugin"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!controller.AllowWrite() || controller.Store == null) return;
            string backup;
            try { backup = controller.Store.BackupManifest("更新插件前：" + selected.Name); }
            catch (Exception error) { MessageBox.Show(error.Message); return; }
            SetPluginProgress(true, 0, 0, T("正在更新 ", "Updating ") + selected.Name + "…");
            PnpmRunResult result;
            try
            {
                result = await RunPnpmAddAsync(controller, selected.Name, latest);
            }
            catch (Exception error) { SetPluginProgress(false); MessageBox.Show(error.Message); return; }
            SetPluginProgress(false);
            try { controller.RefreshState(); } catch { }
            if (result.ExitCode == 0) PluginUpdates.Remove(selected.Name ?? "");
            refresh();
            string tail = result.Output.Length > 2600 ? result.Output.Substring(result.Output.Length - 2600) : result.Output;
            MessageBox.Show((result.ExitCode == 0 ? T("更新完成，重启 DSH 后生效。", "Updated; restart DSH.") : T("pnpm 退出码 ", "pnpm exit code ") + result.ExitCode) + "\n\n" + T("备份：", "Backup: ") + backup + (tail.Length == 0 ? "" : "\n\n" + tail), T("更新插件", "Update plugin"), MessageBoxButton.OK, result.ExitCode == 0 ? MessageBoxImage.Information : MessageBoxImage.Error);
        }
        private static FrameworkElement SafetyPage(MainForm controller, Action refresh)
        {
            bool safe = controller.Snapshot != null && controller.Snapshot.SafeMode;
            StackPanel page = Page();
            StackPanel safeCard = new StackPanel();
            safeCard.Children.Add(Heading(T("安全模式", "Safe mode")));
            safeCard.Children.Add(Hint(T("保留当前配置中受保护的组件，暂时停用其他插件。无法识别核心组件时停止写入。", "Keep protected components in this profile and temporarily disable other bundles. Unknown profiles are left unchanged.")));
            safeCard.Children.Add(new TextBlock { Text = safe ? T("安全模式已开启", "Safe mode is on") : T("正常", "Normal"), FontWeight = FontWeights.SemiBold, Foreground = safe ? Danger : Success, Margin = new Thickness(0, 0, 0, 8) });
            var safeButtons = new WrapPanel();
            safeCard.Children.Add(safeButtons);
            safeButtons.Children.Add(Btn(safe ? T("退出安全模式", "Exit safe mode") : T("进入安全模式", "Enter safe mode"), delegate { try { controller.ToggleSafeMode(false); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } }, true));
            safeButtons.Children.Add(Btn(safe ? T("退出并启动", "Exit and start") : T("安全模式并启动", "Enter and start"), delegate { try { controller.ToggleSafeMode(true); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } }));
            safeCard.Children.Add(Hint(safe ? T("下一步 · 重启 DSH 验证，再用二分排查缩小范围。", "Next · Restart DSH to verify, then narrow down the cause with bisect.") :
                T("排查流程   ① 进入安全模式    ② 重启验证    ③ 逐轮排查    ④ 恢复配置", "Enter safe mode   →   Restart   →   Bisect plugins   →   Restore")));
            page.Children.Add(Card(safeCard));
            if (safe && controller.Store != null)
            {
                var bisect = new StackPanel();
                bisect.Children.Add(Heading(T("插件二分排查", "Plugin bisect")));
                try
                {
                    var test = new PluginBisect(controller.Store);
                    if (test.Candidates.Length == 1)
                        bisect.Children.Add(Hint(T("疑似插件（需单独验证）：", "Suspect (verify individually): ") + test.Candidates[0]));
                    else
                    {
                        void Step(bool? failed)
                        {
                            try { test.Advance(failed); controller.RefreshState(); refresh(); }
                            catch (Exception ex) { MessageBox.Show(ex.Message); }
                        }
                        bisect.Children.Add(Hint(test.Started
                            ? T("启动 DSH 复测，退出 DSH 后反馈本轮结果。本轮启用：", "Test DSH, close it, then report the outcome. Enabled this round: ")
                            : T("确认安全模式下故障消失后开始。首轮将启用：", "Start only if safe mode fixed the problem. First trial: ")));
                        bisect.Children.Add(Hint(string.Join(", ", test.Trial)));
                        var buttons = new WrapPanel();
                        if (!test.Started) buttons.Children.Add(Btn(T("开始排查", "Start bisect"), () => Step(null), true));
                        else
                        {
                            buttons.Children.Add(Btn(T("故障复现", "Issue reproduced"), () => Step(true)));
                            buttons.Children.Add(Btn(T("运行正常", "Working normally"), () => Step(false)));
                        }
                        bisect.Children.Add(buttons);
                    }
                    bisect.Children.Add(Hint(T("适用于单个插件引起的稳定故障。退出安全模式可恢复原启动列表中仍已安装的插件。",
                        "For a reproducible, single-plugin fault. Exit safe mode to restore previously enabled plugins that are still installed.")));
                }
                catch (Exception ex) { bisect.Children.Add(Hint(ex.Message)); }
                page.Children.Add(Card(bisect));
            }

            StackPanel config = new StackPanel();
            config.Children.Add(Heading(T("配置文件", "Configuration")));
            config.Children.Add(Hint(T("cordis.patch.yml 损坏时，先备份再重置为 []。不会删除 bundle。", "Reset cordis.patch.yml to [] after a backup. Bundles are not deleted.")));
            StackPanel configButtons = new StackPanel { Orientation = Orientation.Horizontal };
            configButtons.Children.Add(Btn(T("编辑启动配置…", "Edit profile…"), delegate
            {
                try
                {
                    if (controller.Store == null) throw new InvalidOperationException(T("请先选择配置目录。", "Select a profile first."));
                    EditProfile(controller.Store);
                    controller.RefreshState();
                    refresh();
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }));
            configButtons.Children.Add(Btn(T("重置 cordis.patch.yml", "Reset cordis.patch.yml"), delegate { try { controller.ResetPatch(); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } }));
            configButtons.Children.Add(Btn(T("打开配置目录", "Open config folder"), delegate { if (controller.Store != null) controller.OpenFolder(controller.Store.ProfileDir); }));
            configButtons.Children.Add(Btn(T("打开日志目录", "Open log folder"), delegate { controller.OpenLogFolder(null); }));
            config.Children.Add(configButtons);
            page.Children.Add(Card(config));

            StackPanel process = new StackPanel();
            process.Children.Add(Heading(T("进程", "Processes")));
            process.Children.Add(Hint(T("DSH 卡死或端口占用时，结束所有 DeepSeek Harness 进程后重开。", "If DSH hangs or the port is in use, end all DeepSeek Harness processes and start again.")));
            StackPanel processButtons = new StackPanel { Orientation = Orientation.Horizontal };
            processButtons.Children.Add(Btn(T("结束 DSH 进程", "End DSH"), delegate { try { controller.KillDsh(); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } }));
            processButtons.Children.Add(Btn(T("启动 DSH", "Start DSH"), delegate { try { controller.StartDsh(); refresh(); } catch (Exception e) { MessageBox.Show(e.Message); } }));
            process.Children.Add(processButtons);
            page.Children.Add(Card(process));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        private static void EditProfile(ManifestStore store)
        {
            string original = File.ReadAllText(store.ManifestPath);
            var dialog = new Window { Title = T("DSH 启动配置", "DSH startup profile"), Owner = Application.Current.MainWindow,
                Width = 760, Height = 610, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            Theme.StyleDialog(dialog);
            var panel = new DockPanel { Margin = new Thickness(16) };
            var file = Hint(store.ManifestPath + T("\n仅编辑本地 package.json。内容可能包含敏感信息。", "\nLocal package.json only. May contain sensitive information."));
            DockPanel.SetDock(file, Dock.Top);
            panel.Children.Add(file);
            var actions = new WrapPanel();
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            var editor = new TextBox { Text = original, AcceptsReturn = true, AcceptsTab = true,
                FontFamily = new FontFamily("Consolas"), FontSize = 14, Padding = new Thickness(8),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(editor);
            actions.Children.Add(Btn(T("语法高亮预览", "Syntax preview"), delegate
            {
                try
                {
                    var text = JsonSerializer.Serialize(JsonSerializer.Deserialize<JsonElement>(editor.Text),
                        new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                    if (text.Length > 250000) throw new InvalidOperationException(T("配置过大，请使用文本编辑。", "Too large for highlighting."));
                    var block = new TextBlock { FontFamily = editor.FontFamily, FontSize = 14, Padding = new Thickness(12), Foreground = Ink };
                    var tokens = new System.Text.RegularExpressions.Regex("""("(?:\\.|[^"\\])*")(?=\s*:)|"(?:\\.|[^"\\])*"|[\w.+-]+|[^"\w.+-]+""");
                    foreach (System.Text.RegularExpressions.Match token in tokens.Matches(text))
                        block.Inlines.Add(new Run(token.Value) { Foreground = token.Groups[1].Success ? Accent :
                            token.Value.StartsWith('"') ? Success : Ink });
                    var preview = new Window { Owner = dialog, Title = dialog.Title, Width = 700, Height = 510,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner,
                        Content = new ScrollViewer { Content = block, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto } };
                    Theme.StyleDialog(preview);
                    preview.ShowDialog();
                }
                catch (Exception error) { MessageBox.Show(dialog, error.Message); }
            }));
            actions.Children.Add(Btn(T("校验并预览", "Validate & preview"), delegate
            {
                try
                {
                    var change = new ProfileChange(store, original, editor.Text);
                    if (MessageBox.Show(dialog, change.Summary + T("\n\n将备份并替换整个文件。保存后重启 DSH 生效。", "\n\nBack up and replace the entire file? Restart DSH to apply."),
                        dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    change.Apply();
                    dialog.Close();
                }
                catch (Exception ex) { MessageBox.Show(dialog, ex.Message); }
            }, true));
            actions.Children.Add(Btn(T("取消", "Cancel"), () => dialog.Close()));
            dialog.Content = panel;
            dialog.ShowDialog();
        }

        private static FrameworkElement BackupPage(MainForm controller, Action refresh)
        {
            StackPanel page = Page();
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            if (string.IsNullOrEmpty(profile))
            {
                page.Children.Add(Card(new TextBlock { Text = T("未找到 profile，无法备份。", "Profile not found; cannot back up."), Foreground = Danger }));
                return page;
            }

            FullBackupService service = new FullBackupService(profile, FullBackupService.DetectDshHome(profile));
            var workspaces = new List<WorkspaceEntry>();
            StackPanel head = new StackPanel();
            try { workspaces = FullBackupService.ReadWorkspaces(profile); }
            catch (InvalidDataException error)
            {
                head.Children.Add(Hint(T("工作区索引损坏，仍可恢复配置。", "Invalid workspace index. Configuration recovery remains available.") + " " + error.Message));
            }
            head.Children.Add(Heading(T("DSH 全量备份", "DSH full backup")));
            head.Children.Add(Hint(T("配置、会话、附件、插件数据和可选工作区。默认不包含 node_modules、runtime、浏览器 engine 和缓存。", "Configuration, sessions, attachments, plugin data and optional workspaces. node_modules, runtime, browser engine and caches are excluded by default.")));
            head.Children.Add(new TextBlock { Text = T("凭据 .credentials.yaml 本版不包含。", ".credentials.yaml is not included in this release."), Foreground = Muted, FontSize = 10, Margin = new Thickness(0, 2, 0, 0) });
            head.Children.Add(new TextBlock { Text = T("备份位置：", "Backup location: ") + service.BackupRoot, ToolTip = service.BackupRoot, Foreground = Muted, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 4, 0, 10) });
            BackupSchedule schedule;
            try { schedule = BackupSchedule.Load(); }
            catch (Exception error) { schedule = new BackupSchedule(); head.Children.Add(Hint(error.Message)); }
            head.Children.Add(Btn(T("定时配置快照…", "Schedule snapshots…"), delegate
            {
                try { BackupSchedule.Configure(profile); refresh(); }
                catch (Exception error) { MessageBox.Show(error.Message); }
            }));
            if (schedule.Hours > 0)
                head.Children.Add(Hint(T($"每 {schedule.Hours} 小时 · DSH 关闭后执行 · ", $"Every {schedule.Hours} hours · when DSH is closed · ") + schedule.Profile + " → " + schedule.Folder));
            if (BackupSchedule.LastError != null) head.Children.Add(Hint(BackupSchedule.LastError));
            var overview = new WrapPanel();
            page.Children.Add(overview);
            var backupInfo = Card(head);
            page.Children.Add(backupInfo);

            StackPanel modeCard = new StackPanel();
            WrapPanel modeRow = new WrapPanel { Orientation = Orientation.Horizontal };
            modeRow.Children.Add(new TextBlock { Text = T("档位", "Mode"), FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            ComboBox modeCombo = new ComboBox { Width = 220, Height = 30, Margin = new Thickness(0, 0, 10, 8) };
            modeCombo.Items.Add(new ComboBoxItem { Content = T("配置快照（最小）", "Config snapshot (smallest)"), Tag = "Config" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("标准全量", "Standard full"), Tag = "Standard" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("完整全量（含工作区）", "Complete (with workspaces)"), Tag = "Full" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("仓鼠模式（全部）", "Hamster (everything)"), Tag = "Hamster" });
            modeCombo.Items.Add(new ComboBoxItem { Content = T("自定义", "Custom"), Tag = "Custom" });
            modeRow.Children.Add(modeCombo);
            modeCard.Children.Add(modeRow);
            TextBlock modeDesc = new TextBlock { Foreground = Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
            modeCard.Children.Add(modeDesc);

            CheckBox optConfig = Cb(T("Profile 配置", "Profile config"), true);
            CheckBox optSettings = Cb(T("DSH 全局设置", "DSH settings"), true);
            CheckBox optSessions = Cb(T("会话记录", "Sessions"), true);
            CheckBox optAttachments = Cb(T("会话附件", "Attachments"), true);
            CheckBox optPluginData = Cb(T("插件用户数据", "Plugin data"), true);
            CheckBox optIndex = Cb(T("工作区索引", "Workspace index"), true);
            CheckBox optLinked = Cb(T("link: 插件源码", "link: plugin sources"), false);
            CheckBox optWorkspaces = Cb(T("工作区项目文件", "Workspace project files"), false);
            CheckBox optNodeModules = Cb("node_modules", false);
            CheckBox optEngine = Cb(T("浏览器 engine", "Browser engine"), false);
            CheckBox optRuntime = Cb("DSH runtime", false);
            CheckBox optCache = Cb(T("缓存 / 日志", "Cache / logs"), false);

            WrapPanel customBlocks = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            foreach (CheckBox cb in new[] { optConfig, optSettings, optSessions, optAttachments, optPluginData, optIndex, optLinked, optWorkspaces, optNodeModules, optEngine, optRuntime, optCache })
            {
                cb.Margin = new Thickness(0, 0, 14, 6);
                customBlocks.Children.Add(cb);
            }

            StackPanel workspacePanel = new StackPanel { Margin = new Thickness(0, 2, 0, 6) };
            workspacePanel.Children.Add(new TextBlock { Text = T("工作区", "Workspaces"), FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 2, 0, 4) });
            List<CheckBox> workspaceChecks = new List<CheckBox>();
            foreach (WorkspaceEntry workspace in workspaces)
            {
                CheckBox cb = new CheckBox { Content = workspace.Title + "   " + workspace.Path, IsChecked = true, FontSize = 10, Margin = new Thickness(0, 1, 0, 1), ToolTip = workspace.Path, Tag = workspace.Path };
                workspaceChecks.Add(cb);
                workspacePanel.Children.Add(cb);
            }
            if (workspaces.Count == 0) workspacePanel.Children.Add(Hint(T("没有登记的工作区。", "No registered workspaces.")));
            ScrollViewer workspaceScroll = new ScrollViewer { Content = workspacePanel, MaxHeight = 130, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            TextBlock workspaceHint = new TextBlock { Text = T("完整全量/仓鼠模式会包含全部已登记工作区。", "Complete and Hamster modes include all registered workspaces."), Foreground = Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap };
            TextBox excludes = new TextBox { Height = 52, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 11, Margin = new Thickness(0, 4, 0, 4), ToolTip = T("每行一个 glob，例如 **/node_modules/**", "One glob per line, e.g. **/node_modules/**") };

            StackPanel customPanel = new StackPanel();
            customPanel.Children.Add(new TextBlock { Text = T("自定义块", "Custom blocks"), FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
            customPanel.Children.Add(customBlocks);
            customPanel.Children.Add(workspaceScroll);
            customPanel.Children.Add(new TextBlock { Text = T("排除规则（每行一个 glob）", "Exclude rules (one glob per line)"), Foreground = Muted, FontSize = 10, Margin = new Thickness(0, 4, 0, 0) });
            customPanel.Children.Add(excludes);
            customPanel.Visibility = Visibility.Collapsed;
            modeCard.Children.Add(customPanel);
            modeCard.Children.Add(workspaceHint);
            var backupMode = Card(modeCard);
            page.Children.Add(backupMode);

            StackPanel actionCard = new StackPanel();
            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal };
            Button estimate = Btn(T("估算大小", "Estimate"), delegate { });
            Button start = Btn(T("开始备份", "Start backup"), delegate { }, true);
            Button cancel = Btn(T("取消", "Cancel"), delegate { });
            Button openFolder = Btn(T("打开备份目录", "Open backup folder"), delegate
            {
                Directory.CreateDirectory(service.BackupRoot);
                Process.Start(new ProcessStartInfo(service.BackupRoot) { UseShellExecute = true });
            });
            Button refreshList = Btn(T("刷新", "Refresh"), delegate { refresh(); });
            cancel.IsEnabled = false;
            foreach (Button button in new[] { estimate, cancel, openFolder, refreshList }) actions.Children.Add(button);
            actions.Children.Add(start);
            actionCard.Children.Add(actions);
            ProgressBar bar = new ProgressBar { Visibility = Visibility.Collapsed, Height = 6, Margin = new Thickness(0, 8, 0, 4), Minimum = 0, Maximum = 100 };
            TextBlock status = new TextBlock { Text = T("选择档位后先估算，再开始备份。", "Choose a mode, estimate, then start."), Foreground = Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap };
            actionCard.Children.Add(bar);
            actionCard.Children.Add(status);
            page.Children.Add(Card(actionCard));

            StackPanel history = new StackPanel();
            StackPanel legacy = new StackPanel();
            CancellationTokenSource cts = null;
            Action<BackupProgress> onProgress = delegate (BackupProgress p)
            {
                if (p == null || cts == null || cts.IsCancellationRequested) return;
                if (p.Phase == "restore")
                {
                    bar.IsIndeterminate = false;
                    bar.Value = 100.0 * p.FilesDone / Math.Max(1, p.FilesTotal);
                    status.Text = T("正在恢复：", "Restoring: ") + p.FilesDone + " / " + p.FilesTotal + "  " + p.Current;
                    return;
                }
                bar.IsIndeterminate = p.Phase == "estimate";
                if (p.BytesTotal > 0) bar.Value = Math.Min(100, (double)p.BytesDone * 100 / p.BytesTotal);
                status.Text = (p.Phase == "estimate" ? T("估算中：", "Estimating: ") : T("备份中：", "Backing up: ")) + (p.Current ?? "") + "  " + FormatBytes(p.BytesDone) + (p.BytesTotal > 0 ? " / " + FormatBytes(p.BytesTotal) : "");
            };
            Progress<BackupProgress> progress = new Progress<BackupProgress>(onProgress);

            Action<bool> setBusy = delegate (bool busy)
            {
                if (!busy)
                {
                    cts?.Dispose();
                    cts = null;
                    status.Text = "";
                }
                history.IsEnabled = legacy.IsEnabled = refreshList.IsEnabled = backupInfo.IsEnabled = !busy;
                estimate.IsEnabled = !busy;
                start.IsEnabled = !busy;
                cancel.IsEnabled = busy;
                modeCombo.IsEnabled = !busy;
                bar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
                bar.IsIndeterminate = busy;
                if (!busy) bar.Value = 0;
            };

            Func<BackupOptions> collect = delegate
            {
                BackupMode selected = BackupMode.Standard;
                ComboBoxItem item = modeCombo.SelectedItem as ComboBoxItem;
                if (item != null) Enum.TryParse<BackupMode>(Convert.ToString(item.Tag), out selected);
                BackupOptions options = new BackupOptions { Mode = selected };
                if (selected == BackupMode.Custom)
                {
                    options.IncludeConfig = optConfig.IsChecked == true;
                    options.IncludeSettings = optSettings.IsChecked == true;
                    options.IncludeSessions = optSessions.IsChecked == true;
                    options.IncludeAttachments = optAttachments.IsChecked == true;
                    options.IncludePluginData = optPluginData.IsChecked == true;
                    options.IncludeWorkspaceIndex = optIndex.IsChecked == true;
                    options.IncludeLinkedSources = optLinked.IsChecked == true;
                    options.IncludeWorkspaces = optWorkspaces.IsChecked == true;
                    options.IncludeNodeModules = optNodeModules.IsChecked == true;
                    options.IncludeBrowserEngine = optEngine.IsChecked == true;
                    options.IncludeRuntime = optRuntime.IsChecked == true;
                    options.IncludeCache = optCache.IsChecked == true;
                    options.IncludeLogs = optCache.IsChecked == true;
                    options.Workspaces = workspaceChecks.Where(delegate (CheckBox c) { return c.IsChecked == true; }).Select(delegate (CheckBox c) { return Convert.ToString(c.Tag); }).ToList();
                    options.ExcludeGlobs = (excludes.Text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(delegate (string s) { return s.Trim(); }).Where(delegate (string s) { return s.Length > 0; }).ToList();
                }
                else if (selected == BackupMode.Full || selected == BackupMode.Hamster)
                {
                    options.Workspaces = workspaces.Select(delegate (WorkspaceEntry w) { return w.Path; }).ToList();
                }
                return options;
            };

            Action syncMode = delegate
            {
                ComboBoxItem item = modeCombo.SelectedItem as ComboBoxItem;
                string tag = item == null ? "Standard" : Convert.ToString(item.Tag);
                bool custom = tag == "Custom";
                customPanel.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
                if (custom) Motion.Enter(customPanel, 4);
                workspaceHint.Visibility = (tag == "Full" || tag == "Hamster") ? Visibility.Visible : Visibility.Collapsed;
                if (!custom)
                {
                    bool config = tag == "Config";
                    bool all = tag == "Full" || tag == "Hamster";
                    optConfig.IsChecked = true;
                    optSettings.IsChecked = true;
                    optSessions.IsChecked = !config;
                    optAttachments.IsChecked = !config;
                    optPluginData.IsChecked = !config;
                    optIndex.IsChecked = !config;
                    optLinked.IsChecked = all;
                    optWorkspaces.IsChecked = all;
                    optNodeModules.IsChecked = tag == "Hamster";
                    optEngine.IsChecked = tag == "Hamster";
                    optRuntime.IsChecked = tag == "Hamster";
                    optCache.IsChecked = tag == "Hamster";
                }
                workspaceScroll.Visibility = (custom && optWorkspaces.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed;
                if (tag == "Config") modeDesc.Text = T("只备份 profile 配置和 DSH 设置，最小、最快。", "Only profile configuration and DSH settings; smallest and fastest.");
                else if (tag == "Standard") modeDesc.Text = T("配置 + 设置 + 会话 + 附件 + 插件数据；不含工作区、插件源码和依赖。", "Config + settings + sessions + attachments + plugin data; no workspaces, linked sources or dependencies.");
                else if (tag == "Full") modeDesc.Text = T("标准全量 + link 插件源码 + 全部已登记工作区。", "Standard + linked plugin sources + all registered workspaces.");
                else if (tag == "Hamster") modeDesc.Text = T("完整全量 + node_modules、浏览器 engine、runtime、缓存日志。体积可能非常大。", "Complete + node_modules, browser engine, runtime and caches. Can be very large.");
                else modeDesc.Text = T("自己选择块、工作区和排除规则。", "Choose blocks, workspaces and exclude rules.");
            };
            modeCombo.SelectionChanged += delegate { syncMode(); };
            optWorkspaces.Click += delegate { workspaceScroll.Visibility = (optWorkspaces.IsChecked == true) ? Visibility.Visible : Visibility.Collapsed; };
            modeCombo.SelectedIndex = 1;
            syncMode();

            estimate.Click += delegate
            {
                if (cts != null) return;
                BackupOptions options = collect();
                cts = new CancellationTokenSource();
                setBusy(true);
                status.Text = T("正在估算…", "Estimating…");
                Task.Run(delegate
                {
                    try
                    {
                        BackupPlan plan = service.BuildPlan(options, cts.Token, progress);
                        Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            setBusy(false);
                            long free = GetFreeSpace(service.BackupRoot);
                            status.Text = T("预计：", "Estimated: ") + FormatBytes(plan.TotalBytes) + " · " + plan.FileCount + T(" 个文件", " files") + T("；可用空间 ", "; free ") + FormatBytes(free) + (plan.TotalBytes > free ? T("（空间不足）", " (not enough space)") : "");
                            if (plan.Warnings.Count > 0) status.Text += " · " + plan.Warnings.Count + T(" 条警告", " warnings");
                        }));
                    }
                    catch (OperationCanceledException) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); status.Text = T("已取消估算。", "Estimate cancelled."); })); }
                    catch (Exception error) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); MessageBox.Show(error.Message); })); }
                });
            };

            start.Click += delegate
            {
                if (cts != null) return;
                BackupOptions options = collect();
                bool liveData = options.Mode == BackupMode.Standard
                    || options.Mode == BackupMode.Full
                    || options.Mode == BackupMode.Hamster
                    || (options.Mode == BackupMode.Custom && (options.IncludeSessions || options.IncludeWorkspaces));
                if (liveData && ManifestStore.DshProcessCount() > 0)
                {
                    if (MessageBox.Show(T("DSH 正在运行。会话/工作区文件可能不一致，建议先退出 DSH。仍要备份吗？", "DSH is running. Sessions/workspaces may be inconsistent; close DSH first. Back up anyway?"), T("DSH 正在运行", "DSH is running"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                }
                cts = new CancellationTokenSource();
                setBusy(true);
                status.Text = T("准备备份…", "Preparing backup…");
                Task.Run(delegate
                {
                    try
                    {
                        BackupResult result = service.CreateBackup(options, cts.Token, progress);
                        Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            setBusy(false);
                            bool partial = result.Warnings.Count > 0;
                            string message = (partial ? T("备份有警告：", "Backup with warnings: ") : T("备份完成：", "Backup complete: ")) + result.Path + "\n" + FormatBytes(result.Manifest.TotalBytes) + " · " + result.Manifest.FileCount + T(" 个文件", " files");
                            if (result.Warnings.Count > 0) message += "\n\n" + T("警告：", "Warnings: ") + string.Join("\n", result.Warnings.Take(10));
                            MessageBox.Show(message, partial ? T("请检查备份警告", "Check backup warnings") : T("备份完成", "Backup complete"), MessageBoxButton.OK, partial ? MessageBoxImage.Warning : MessageBoxImage.Information);
                            refresh();
                        }));
                    }
                    catch (OperationCanceledException) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); status.Text = T("已取消备份。", "Backup cancelled."); })); }
                    catch (Exception error) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); MessageBox.Show(error.Message, T("备份失败", "Backup failed"), MessageBoxButton.OK, MessageBoxImage.Error); })); }
                });
            };

            cancel.Click += delegate { if (cts != null) { cts.Cancel(); status.Text = T("正在取消…", "Cancelling…"); } };

            history.Children.Add(Heading(T("备份时间线", "Backup history")));
            var manifests = new List<BackupManifest>();
            foreach (string location in schedule.Locations.Append(service.BackupRoot).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { manifests.AddRange(FullBackupService.ListBackups(profile, location)); }
                catch (Exception error) { history.Children.Add(Hint(error.Message)); }
            }
            manifests = manifests.OrderByDescending(m => m.CreatedAt).ToList();
            string lastDay = null;
            if (manifests.Count == 0) history.Children.Add(Hint(T("还没有全量备份。", "No full backups yet.")));
            foreach (BackupManifest manifest in manifests)
            {
                var restoreService = new FullBackupService(profile, FullBackupService.DetectDshHome(profile), Path.GetDirectoryName(manifest.BackupFolder));
                bool dated = DateTimeOffset.TryParse(manifest.CreatedAt, out var created);
                string day = dated ? created.ToLocalTime().ToString("yyyy-MM-dd") : T("日期未知", "Undated");
                if (day != lastDay) { history.Children.Add(Heading(day, 13)); lastDay = day; }
                Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                StackPanel info = new StackPanel();
                info.Children.Add(new TextBlock { Text = (dated ? created.ToLocalTime().ToString("HH:mm:ss") : "") + "   " + (schedule.Automatic.Contains(manifest.BackupFolder) ? T("定时快照", "Scheduled") : manifest.Mode) + " · " + manifest.ProfileDir, Foreground = Ink, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = manifest.ProfileDir });
                info.Children.Add(new TextBlock { Text = FormatBytes(manifest.TotalBytes) + " · " + manifest.FileCount + T(" 个文件", " files"), Foreground = Muted, FontSize = 10 });
                StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                string backupPath = Path.Combine(service.BackupRoot, string.IsNullOrEmpty(manifest.BackupFolder) ? SafeFolderName(manifest.CreatedAt) : manifest.BackupFolder);
                buttons.Children.Add(Btn(T("打开", "Open"), delegate { if (Directory.Exists(backupPath)) Process.Start(new ProcessStartInfo(backupPath) { UseShellExecute = true }); }));
                buttons.Children.Add(Btn(T("预览并恢复", "Review & restore"), async delegate
                {
                    if (cts != null) return;
                    cts = new CancellationTokenSource();
                    setBusy(true);
                    status.Text = T("正在校验备份并对比文件…", "Verifying backup and comparing files…");
                    RestorePreview preview;
                    try { preview = await Task.Run(() => restoreService.PreviewRestore(manifest, backupPath, cts.Token)); }
                    catch (OperationCanceledException) { return; }
                    catch (Exception error) { MessageBox.Show(error.Message); return; }
                    finally { setBusy(false); }
                    if (!page.IsLoaded) return;
                    var changeList = preview.Changed.Select(path => "~ " + path).Concat(preview.Added.Select(path => "+ " + path)).ToArray();
                    if (changeList.Length == 0) { MessageBox.Show(T("文件已一致，无需恢复。", "Files already match.")); return; }
                    var dialog = new Window { Title = T("核对恢复内容", "Review restore"), Width = 700, Height = 430, Owner = Window.GetWindow(page), WindowStartupLocation = WindowStartupLocation.CenterOwner };
                    Theme.StyleDialog(dialog);
                    var panel = new DockPanel { Margin = new Thickness(16) };
                    var title = Heading(T($"覆盖 {preview.Changed.Count()} · 新增 {preview.Added.Count()} · 相同 {preview.Unchanged}", $"Replace {preview.Changed.Count()} · Add {preview.Added.Count()} · Unchanged {preview.Unchanged}"));
                    DockPanel.SetDock(title, Dock.Top);
                    panel.Children.Add(title);
                    var confirm = Btn(T("备份当前文件并恢复", "Back up current files and restore"), () => dialog.DialogResult = true);
                    DockPanel.SetDock(confirm, Dock.Bottom);
                    panel.Children.Add(confirm);
                    panel.Children.Add(new ListBox { ItemsSource = changeList });
                    dialog.Content = panel;
                    if (dialog.ShowDialog() != true) return;
                    if (ManifestStore.DshProcessCount() != 0) { MessageBox.Show(T("请退出 DSH 后恢复。", "Close DSH before restoring.")); return; }
                    cts = new CancellationTokenSource();
                    setBusy(true);
                    status.Text = T("正在恢复…", "Restoring…");
                    await Task.Run(delegate
                    {
                        try
                        {
                            RestoreResult result = restoreService.Restore(manifest, backupPath, cts.Token, progress, preview);
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                setBusy(false);
                                MessageBox.Show(T("恢复完成：", "Restore complete: ") + result.Files + T(" 个文件", " files") + (result.Warnings.Count > 0 ? "\n" + result.Warnings.Count + T(" 条警告", " warnings") : "") + "\n" + T("恢复前安全副本：", "Safety copy: ") + result.SafetyPath, T("恢复完成", "Restore complete"));
                                refresh();
                            }));
                        }
                        catch (OperationCanceledException) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); status.Text = T("已取消恢复。", "Restore cancelled."); })); }
                        catch (Exception error) { Application.Current.Dispatcher.BeginInvoke(new Action(delegate { setBusy(false); MessageBox.Show(error.Message, T("恢复失败", "Restore failed"), MessageBoxButton.OK, MessageBoxImage.Error); })); }
                    });
                }, true));
                buttons.Children.Add(Btn(T("删除", "Delete"), delegate
                {
                    if (MessageBox.Show(T("删除这个全量备份？", "Delete this full backup?") + "\n" + backupPath + "\n\n" + T("会连同该备份目录一起删除，无法恢复。", "The backup folder and its contents will be removed."), T("删除备份", "Delete backup"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    try
                    {
                        restoreService.RemoveSnapshot(manifest);
                        refresh();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }));
                Grid.SetColumn(info, 0); Grid.SetColumn(buttons, 1);
                row.Children.Add(info); row.Children.Add(buttons);
                history.Children.Add(row);
            }
            var timeline = Card(history);
            page.Children.Add(timeline);

            legacy.Children.Add(Heading(T("启动配置历史 · package.json", "Startup profile history · package.json"), 13));
            legacy.Children.Add(Hint(T("目录：", "Folder: ") + controller.Store.BackupDir));
            List<BackupInfo> backups = controller.Store.ListBackups();
            if (backups.Count == 0) legacy.Children.Add(Hint(T("没有旧式备份。", "No legacy backups.")));
            foreach (BackupInfo backup in backups)
            {
                Grid row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                StackPanel info = new StackPanel();
                info.Children.Add(new TextBlock { Text = backup.Name + "  " + FormatBytes(backup.Bytes), Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(backup.Reason)
                        ? T("来源：未记录（旧版本创建的备份）", "Reason: not recorded (backup made by an older version)")
                        : T("来源：", "Reason: ") + backup.Reason,
                    FontSize = 10,
                    Foreground = Muted,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.ToolTip = backup.Path;
                StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                buttons.Children.Add(Btn(T("恢复", "Restore"), delegate
                {
                    try { controller.RestoreBackup(backup); refresh(); }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }));
                buttons.Children.Add(Btn(T("删除", "Delete"), delegate
                {
                    if (MessageBox.Show(T("删除这个旧的 package.json 备份？", "Delete this legacy package.json backup?") + "\n" + backup.Path, T("删除备份", "Delete backup"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                    try
                    {
                        string path = controller.Store.CheckedBackupPath(backup.Path);
                        if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
                        File.Delete(path);
                        refresh();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                }));
                Grid.SetColumn(info, 0); Grid.SetColumn(buttons, 1);
                row.Children.Add(info); row.Children.Add(buttons);
                legacy.Children.Add(row);
            }
            var snapshots = Card(legacy);
            page.Children.Add(snapshots);
            var createTab = Btn(T("新建备份", "New backup"), delegate { });
            var historyTab = Btn(T($"时间线  {manifests.Count}", $"Timeline  {manifests.Count}"), delegate { });
            var configTab = Btn(T("配置历史", "Profile history"), delegate { });
            void Choose(Button chosen)
            {
                if (cts != null) return;
                foreach (var button in new[] { createTab, historyTab, configTab })
                {
                    button.SetResourceReference(Control.BackgroundProperty, button == chosen ? "AccentBrush" : "SurfaceBrush");
                    button.SetResourceReference(Control.ForegroundProperty, button == chosen ? "PrimaryTextBrush" : "InkBrush");
                }
                backupMode.Visibility = backupInfo.Visibility = chosen == createTab ? Visibility.Visible : Visibility.Collapsed;
                timeline.Visibility = chosen == historyTab ? Visibility.Visible : Visibility.Collapsed;
                snapshots.Visibility = chosen == configTab ? Visibility.Visible : Visibility.Collapsed;
                Motion.Enter(chosen == createTab ? backupMode : chosen == historyTab ? timeline : snapshots);
                start.Visibility = estimate.Visibility = chosen == createTab ? Visibility.Visible : Visibility.Collapsed;
                status.Text = chosen == createTab ? T("先估算容量，再开始备份。","Estimate size before backing up.") :
                    chosen == historyTab ? T("选择备份，核对文件差异后恢复。","Review file differences before restoring.") :
                    T("仅恢复启动配置。","Restore the startup profile only.");
            }
            foreach (var button in new[] { createTab, historyTab, configTab })
            {
                button.Click += delegate { Choose(button); };
                overview.Children.Add(button);
            }
            overview.Children.Add(new TextBlock { Text = T("备份占用  ", "Backup size  ") + FormatBytes(manifests.Sum(m => m.TotalBytes)),
                Foreground = Ink, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12,0,0,8) });
            Choose(createTab);
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static CheckBox Cb(string text, bool value)
        {
            return new CheckBox { Content = text, IsChecked = value, FontSize = 11 };
        }

        private static long GetFreeSpace(string path)
        {
            try
            {
                string root = Path.GetPathRoot(Path.GetFullPath(path));
                return string.IsNullOrEmpty(root) ? 0 : new DriveInfo(root).AvailableFreeSpace;
            }
            catch { return 0; }
        }

        private static string SafeFolderName(string createdAt)
        {
            try { return DateTime.Parse(createdAt).ToString("yyyyMMdd-HHmmss"); }
            catch { return createdAt.Replace(":", "-").Replace("T", "-").Replace(".", "-"); }
        }
        private static FrameworkElement DiagnosePage(MainForm controller, Action refresh)
        {
            StackPanel page = Page();
            TextBox report = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 12, Height = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = Line };
            WrapPanel toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
            var issues = Page();
            var reportPanel = new Expander { Header = T("完整报告", "Full report"), Content = report, Foreground = Ink };
            void DisplayFindings(List<DiagItem> items)
            {
                issues.Children.Clear();
                if (items.Count == 0)
                {
                    issues.Children.Add(DiagnosticCard(Heading(T("未获得诊断数据，请检查配置目录。", "No diagnostic data. Check the profile."))));
                    return;
                }
                var summary = new DiagnosisSummary(items);
                var checks = items.OrderBy(i => i.Level == "ERROR" ? 0 : i.Level == "WARN" ? 1 : 2).ToArray();
                var rows = Page();
                var filters = new WrapPanel();
                var options = new List<Button>();
                void Select(int index)
                {
                    for (int i = 0; i < options.Count; i++)
                    {
                        var option = options[i];
                        option.SetResourceReference(Control.BackgroundProperty, i == index ? "RowSelection" : "SurfaceBrush");
                        option.SetResourceReference(Control.BorderBrushProperty, i == index ? "AccentInkBrush" : "LineBrush");
                        option.SetResourceReference(Control.ForegroundProperty, i == index ? "AccentInkBrush" : "MutedBrush");
                        option.FontWeight = i == index ? FontWeights.Bold : FontWeights.Normal;
                    }
                    rows.Children.Clear();
                    foreach (var item in checks)
                    {
                        int type = item.Level == "ERROR" ? 1 : item.Level == "WARN" ? 2 : 3;
                        if (index == 0 ? type == 3 : type != index) continue;
                        rows.Children.Add(FindingCard(item, page));
                    }
                    Motion.Enter(rows);
                    if (rows.Children.Count == 0)
                        rows.Children.Add(DiagnosticCard(Heading(T("未发现错误或警告", "No errors or warnings"))));
                }
                void AddFilter(string label, int count)
                {
                    int key = options.Count;
                    var option = Btn(label + "   " + count, () => Select(key));
                    option.IsEnabled = count > 0 || key == 0;
                    options.Add(option);
                    filters.Children.Add(option);
                }
                AddFilter(T("全部问题", "All issues"), summary.Errors + summary.Warnings);
                AddFilter(T("错误", "Errors"), summary.Errors);
                AddFilter(T("警告", "Warnings"), summary.Warnings);
                AddFilter(T("其他检查", "Other checks"), items.Count - summary.Errors - summary.Warnings);
                issues.Children.Add(filters);
                issues.Children.Add(rows);
                Select(0);
            }
            async Task RunDiagnosis()
            {
                toolbar.IsEnabled = false;
                issues.Children.Clear();
                var loading = Page();
                loading.Children.Add(Heading(T("正在检查配置和依赖…", "Checking configuration…"), 14));
                var progress = new ProgressBar { Height = 4, IsIndeterminate = Motion.Enabled, Value = 50 };
                progress.SetResourceReference(Control.ForegroundProperty, "AccentBrush");
                loading.Children.Add(progress);
                issues.Children.Add(DiagnosticCard(loading));
                while (toolbar.Children.Count > 3) toolbar.Children.RemoveAt(3);
                report.Text = T("正在检查配置和依赖…", "Checking profile and dependencies…");
                ManifestStore store = controller.Store;
                try
                {
                    var items = await Task.Run(() => store?.Diagnose() ?? new List<DiagItem>());
                    report.Text = await Task.Run(() => BuildDiagnosis(store, items));
                    var bom = items.FirstOrDefault(i => i.BomRepair != null)?.BomRepair;
                    if (bom != null)
                    {
                        bool stopped = ManifestStore.DshProcessCount() == 0;
                        var fix = Btn(stopped ? T("移除启动配置 BOM", "Remove profile BOM") :
                            T("请退出 DSH 后重新诊断", "Exit DSH and run again"), async delegate {
                            if (controller.Store?.ManifestPath != store.ManifestPath) { await RunDiagnosis(); return; }
                            if (MessageBox.Show(store.ManifestPath + "\n\n" + T(
                                "备份当前 package.json 并仅移除开头 3 个 BOM 字节？依赖路径和启动顺序保持不变。",
                                "Back up the current package.json and remove only the three BOM bytes? Dependency paths and bundle order will be preserved."),
                                T("确认修复", "Confirm repair"), MessageBoxButton.YesNo, MessageBoxImage.Question,
                                MessageBoxResult.No) != MessageBoxResult.Yes) return;
                            toolbar.IsEnabled = false;
                            try
                            {
                                string backup = await Task.Run(bom.Repair);
                                MessageBox.Show(T("已移除 BOM，写后校验通过。备份位置", "BOM removed and verified. Backup saved in") + "\n" + backup);
                            }
                            catch (Exception error) { MessageBox.Show(error.Message); }
                            finally { await RunDiagnosis(); }
                        }, true);
                        fix.IsEnabled = stopped;
                        toolbar.Children.Add(fix);
                    }
                    else if (store != null && File.Exists(store.ManifestPath))
                    {
                        try
                        {
                            var repair = ProfileChange.Deduplicate(store, out var duplicates);
                            if (repair != null)
                            {
                                report.Text = T("重复启动项", "Duplicate bundles") + " · " + string.Join(", ", duplicates) + Environment.NewLine + report.Text;
                                toolbar.Children.Add(Btn(T("去重并复检", "Deduplicate & recheck"), async delegate
                                {
                                    if (MessageBox.Show(T("备份配置，保留每个启动项的首次出现并移除重复项？", "Back up and keep only the first occurrence of each bundle?") +
                                        Environment.NewLine + string.Join(Environment.NewLine, duplicates), T("确认修复", "Confirm repair"),
                                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                                    toolbar.IsEnabled = false;
                                    try { await Task.Run(() => repair.Apply()); await RunDiagnosis(); }
                                    catch (Exception error) { MessageBox.Show(error.Message); }
                                    finally { toolbar.IsEnabled = true; }
                                }));
                            }
                        }
                        catch (Exception error) { report.Text += Environment.NewLine + error.Message; }
                    }
                    DisplayFindings(items);
                    Motion.Enter(issues);
                }
                catch (Exception ex)
                {
                    report.Text = ex.Message;
                    issues.Children.Clear();
                    issues.Children.Add(DiagnosticCard(Hint(ex.Message)));
                }
                finally { toolbar.IsEnabled = true; }
            }
            toolbar.Children.Add(Btn(T("重新诊断", "Run again"), async delegate { await RunDiagnosis(); }, true));
            toolbar.Children.Add(Btn(T("复制脱敏报告", "Copy redacted report"), delegate
            {
                try { Clipboard.SetText(DiagnosticPrivacy.Redact(report.Text)); MainWindow.Notify(T("已复制脱敏报告", "Redacted report copied")); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }));
            toolbar.Children.Add(Btn(T("导出诊断报告", "Export report"), delegate
            {
                Microsoft.Win32.SaveFileDialog dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Text (*.txt)|*.txt", FileName = "dsh-diagnose.txt" };
                if (dialog.ShowDialog() == true)
                {
                    try { File.WriteAllText(dialog.FileName, DiagnosticPrivacy.Redact(report.Text), new UTF8Encoding(false)); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                }
            }));
            page.Children.Add(toolbar);
            page.Children.Add(Hint(T("复制和导出会隐藏常见凭据及用户主目录。分享前仍请检查内容。", "Copy and export mask common secrets and your home folder. Review before sharing.")));
            page.Children.Add(issues);
            page.Children.Add(DiagnosticCard(reportPanel));
            _ = RunDiagnosis();
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static string BuildDiagnosis(ManifestStore store, List<DiagItem> items)
        {
            StringBuilder builder = new StringBuilder();
            builder.AppendLine("DSH 工具箱 " + Program.DisplayVersion);
            builder.AppendLine(T("时间: ", "Time: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            builder.AppendLine("profile: " + (store == null ? "" : store.ProfileDir));
            builder.AppendLine("manifest: " + (store == null ? "" : store.ManifestPath));
            builder.AppendLine(T("DSH 进程: ", "DSH processes: ") + ManifestStore.DshProcessCount());
            if (store == null)
            {
                builder.AppendLine(T("还没有找到 profile。请在“修复工具”中选择包含 package.json 的目录。", "No profile found. Select a folder containing package.json in Repair tools."));
                return builder.ToString();
            }
            int errors = 0, warnings = 0;
            builder.AppendLine();
            foreach (DiagItem item in items.OrderBy(i => i.Level == "ERROR" ? 0 : i.Level == "WARN" ? 1 : 2))
            {
                builder.AppendLine("[" + item.Level + "] " + L.T(item.Title) + ": " + item.Detail);
                if (item.Level == "ERROR") errors++; else if (item.Level == "WARN") warnings++;
            }
            builder.AppendLine();
            builder.AppendLine(T("汇总: ", "Summary: ") + errors + T(" 个错误, ", " errors, ") + warnings + T(" 个警告", " warnings"));
            return builder.ToString();
        }

        private static FrameworkElement LogPage(MainForm controller, Action refresh)
        {
            StackPanel page = Page();
            ComboBox files = new ComboBox { Height = 30, Margin = new Thickness(0, 0, 8, 8), MinWidth = 260, MaxWidth = 420 };
            TextBox content = new TextBox { IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Consolas"), FontSize = 11, Height = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = Line };
            ListBox findings = new ListBox { Height = 120, Background = (Brush)Application.Current.FindResource("SurfaceBrush"), BorderBrush = Line };
            List<LogFinding> results = new List<LogFinding>();
            List<string> paths = controller.Store == null ? new List<string>() : ManifestStore.FindLogFiles(controller.Store.ProfileDir);
            foreach (string path in paths) files.Items.Add(path);
            string[] tail = Array.Empty<string>();
            var severity = new ComboBox { ItemsSource = new[] { T("所有级别", "All levels"), "ERROR", "WARN", "INFO", "DEBUG" },
                SelectedIndex = 0, MinWidth = 112, Height = 30, Margin = new Thickness(0,0,8,8) };
            var query = new TextBox { Width = 160, Height = 30, Padding = new Thickness(4), Margin = new Thickness(0,0,8,8),
                ToolTip = T("筛选日志文本", "Filter log text") };
            SearchShortcut(page, query);
            var follow = new CheckBox { Content = T("自动滚动", "Follow tail"), IsChecked = true, Margin = new Thickness(6,6,8,6) };
            var styled = new CheckBox { Content = T("高亮", "Highlight"), IsChecked = true, Margin = new Thickness(6,6,8,6) };
            var logView = new ListBox { Height = 360, FontFamily = new FontFamily("Consolas"), FontSize = 12 };
            var item = new FrameworkElementFactory(typeof(LogLineView));
            logView.ItemTemplate = new DataTemplate { VisualTree = item };
            void FilterLog()
            {
                var lines = tail.Where(line =>
                    (severity.SelectedIndex <= 0 || line.Contains((string)severity.SelectedItem, StringComparison.OrdinalIgnoreCase)) &&
                    line.Contains(query.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
                content.Text = string.Join(Environment.NewLine, lines);
                bool highlight = styled.IsChecked == true;
                content.Visibility = highlight ? Visibility.Collapsed : Visibility.Visible;
                logView.Visibility = highlight ? Visibility.Visible : Visibility.Collapsed;
                logView.ItemsSource = highlight ? lines.Select(line => new LogLineView.Entry(line, query.Text)).ToList() : null;
                if (follow.IsChecked == true)
                {
                    if (highlight && lines.Length > 0) logView.ScrollIntoView(logView.Items[lines.Length - 1]);
                    else content.ScrollToEnd();
                }
            }
            styled.Click += delegate { FilterLog(); };
            follow.Click += delegate { FilterLog(); };
            logView.Visibility = Visibility.Collapsed;
            query.TextChanged += delegate { FilterLog(); };
            severity.SelectionChanged += delegate { FilterLog(); };
            int request = 0;
            async Task LoadTail()
            {
                int current = ++request;
                if (files.SelectedItem is not string path) return;
                tail = Array.Empty<string>();
                content.Visibility = Visibility.Visible;
                logView.Visibility = Visibility.Collapsed;
                content.Text = T("读取中…", "Loading…");
                try
                {
                    var preview = await Task.Run(() => ManifestStore.ReadTail(path, 2000).ToArray());
                    if (current == request) { tail = preview; FilterLog(); Motion.Enter(logView.Visibility == Visibility.Visible ? logView : content, 4); }
                }
                catch (Exception error) { if (current == request) content.Text = error.Message; }
            }
            Task loadingTail = Task.CompletedTask;
            files.SelectionChanged += delegate { loadingTail = LoadTail(); };

            WrapPanel toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
            if (files.Items.Count > 0) files.SelectedIndex = 0;
            else
            {
                files.IsEnabled = false;

            }
            toolbar.Children.Add(files);
            toolbar.Children.Add(severity);
            toolbar.Children.Add(query);
            toolbar.Children.Add(styled);
            toolbar.Children.Add(follow);
            toolbar.Children.Add(Btn(T("刷新", "Refresh"), delegate { refresh(); }));
            toolbar.Children.Add(Btn(T("分析", "Analyze"), async delegate
            {
                toolbar.IsEnabled = false;
                try { results = await Task.Run(() => LogAnalyzer.Analyze(paths)); }
                catch (Exception ex) { MessageBox.Show(ex.Message); return; }
                finally { toolbar.IsEnabled = true; }
                List<string> labels = new List<string>();
                foreach (LogFinding finding in results)
                    labels.Add("[" + finding.Severity + "] " + L.T(finding.Title) + " ×" + finding.Count);
                findings.ItemsSource = labels;
                if (labels.Count == 0) findings.ItemsSource = new[] { T("没有匹配到常见错误。", "No common errors matched.") };
            }, true));
            toolbar.Children.Add(Btn(T("复制脱敏预览", "Copy redacted preview"), delegate { if (!string.IsNullOrEmpty(content.Text)) Clipboard.SetText(DiagnosticPrivacy.Redact(content.Text)); }));
            toolbar.Children.Add(Btn(T("打开日志目录", "Open log folder"), delegate { controller.OpenLogFolder(files.SelectedItem as string); }));
            page.Children.Add(toolbar);
            if (files.Items.Count == 0)
            {
                var empty = new StackPanel();
                empty.Children.Add(Heading(T("等待日志文件", "Waiting for logs")));
                empty.Children.Add(Hint(T("启动 DSH 并重现问题，随后刷新列表。", "Start DSH, reproduce the problem and refresh the list.")));
                empty.Children.Add(Btn(T("刷新列表","Refresh logs"), refresh, true));
                empty.Children.Add(Btn(T("打开日志目录","Open log folder"), delegate { controller.OpenLogFolder(null); }));
                page.Children.Remove(toolbar);
                page.Children.Add(Card(empty));
                return page;
            }
            page.Children.Add(Hint(T("预览文件末尾 2 MiB 内的最近 2000 行。", "Preview shows up to 2,000 lines from the last 2 MiB.")));
            var previewGrid = new Grid();
            var monitor = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            DateTime observed = DateTime.MinValue;
            monitor.Tick += delegate
            {
                if (!loadingTail.IsCompleted || follow.IsChecked != true || files.SelectedItem is not string path) return;
                var modified = File.GetLastWriteTimeUtc(path);
                if (modified == observed) return;
                observed = modified;
                loadingTail = LoadTail();
            };
            page.Loaded += delegate { monitor.Start(); };
            page.Unloaded += delegate { monitor.Stop(); request++; };
            previewGrid.Children.Add(content);
            previewGrid.Children.Add(logView);
            page.Children.Add(Card(previewGrid));
            page.Children.Add(Heading(T("分析", "Analysis"), 13));
            page.Children.Add(Card(findings));
            findings.MouseDoubleClick += async delegate
            {
                if (findings.SelectedIndex < 0 || findings.SelectedIndex >= results.Count) return;
                LogFinding finding = results[findings.SelectedIndex];
                styled.IsChecked = false;
                FilterLog();
                severity.SelectedIndex = 0;
                query.Clear();
                files.SelectedItem = finding.File;
                await loadingTail;
                if (!Equals(files.SelectedItem, finding.File)) return;
                int offset = content.Text.IndexOf(finding.Sample, StringComparison.Ordinal);
                if (offset >= 0)
                {
                    content.Select(offset, finding.Sample.Length);
                    content.ScrollToLine(content.GetLineIndexFromCharacterIndex(offset));
                    content.Focus();
                }
                MessageBox.Show(L.T(finding.Suggestion) + "\n\n" + T("样本：", "Sample: ") + "\n" + finding.Sample, L.T(finding.Title));
            };
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        private static FrameworkElement WebPage(MainForm controller, Action refresh)
        {
            DshEnvironment.Refresh();
            StackPanel page = Page();
            StackPanel info = new StackPanel();
            info.Children.Add(Heading(T("Web profile（隔离）", "Web profile (isolated)")));
            info.Children.Add(Hint(T("Web 使用 %DSH_HOME%\\profiles\\web，与 desktop 的插件、设置、会话隔离。", "Web uses %DSH_HOME%\\profiles\\web, isolated from desktop plugins, settings and sessions.")));
            info.Children.Add(new TextBlock { Text = T("当前 DSH: ", "Current DSH: ") + (DshEnvironment.InstalledVersion ?? T("未找到", "not found")), Foreground = Ink, Margin = new Thickness(0, 4, 0, 0) });
            info.Children.Add(new TextBlock { Text = T("CLI: ", "CLI: ") + (DshEnvironment.CliBinPath ?? T("未找到", "not found")), Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            var state = Heading("",14);
            var address = new TextBox { IsReadOnly = true, Margin = new Thickness(0,0,0,10) };
            var output = new TextBox { IsReadOnly = true, Height = 185, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap };
            var buttons = new WrapPanel();
            var start = Btn(T("启动 Web", "Start Web"), delegate
            {
                try { WebHost.Start(); } catch (Exception error) { MessageBox.Show(error.Message); }
            }, true);
            var stop = Btn(T("停止服务", "Stop"), delegate
            {
                if (MessageBox.Show(T("停止本工具启动的 Web 服务？已连接的页面会断开。", "Stop the Web service launched here? Clients will disconnect."),
                    "Web DSH", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try { WebHost.Stop(); } catch (Exception error) { MessageBox.Show(error.Message); }
            });
            var copy = Btn(T("复制地址", "Copy URL"), delegate { if (WebHost.Address != null) Clipboard.SetText(WebHost.Address); });
            var open = Btn(T("浏览器打开", "Open browser"), delegate {
                try { if (WebHost.Address != null) Process.Start(new ProcessStartInfo(WebHost.Address) { UseShellExecute = true }); }
                catch (Exception error) { MessageBox.Show(error.Message); }
            });
            foreach (var button in new[] {start,stop,open,copy}) buttons.Children.Add(button);
            buttons.Children.Add(Btn(T("复制 cmd 命令", "Copy cmd"), delegate { Clipboard.SetText(DshEnvironment.WebCommandDisplay); }));
            buttons.Children.Add(Btn(T("终端启动", "Start in terminal"), delegate {
                try { DshEnvironment.StartWeb(); } catch (Exception error) { MessageBox.Show(error.Message); }
            }));
            info.Children.Add(state);
            info.Children.Add(address);
            info.Children.Add(buttons);
            info.Children.Add(Hint(T("只管理本工具直接启动的服务。终端启动的服务请在终端关闭。", "Only directly launched services are managed here. Close terminal sessions separately.")));
            page.Children.Add(Card(info));
            page.Children.Add(Card(output));
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            void Sync()
            {
                bool active = WebHost.Running;
                state.Text = active ? T("服务进程运行中", "Process running") : T("未托管服务", "No managed service");
                state.Foreground = active ? Success : Muted;
                address.Text = WebHost.Address ?? (active ? T("等待本地地址…", "Waiting for a local URL…") : "—");
                start.IsEnabled = !active && DshEnvironment.WebAvailable;
                stop.IsEnabled = active;
                open.IsEnabled = copy.IsEnabled = active && WebHost.Address != null;
                string log = WebHost.Output;
                if (log != output.Text) { output.Text = log; output.ScrollToEnd(); }
            }
            timer.Tick += delegate { Sync(); };
            page.Loaded += delegate { timer.Start(); };
            page.Unloaded += delegate { timer.Stop(); };
            Sync();
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private sealed class RepairEntry
        {
            public string Title;
            public string Description;
            public Action Open;
        }

        private static FrameworkElement RepairPage(MainForm controller, Action refresh)
        {
            StackPanel page = Page();

            List<RepairEntry> entries = new List<RepairEntry>
            {
                new RepairEntry
                {
                    Title = T("会话打不开 / 对话消失 / 顺序错乱", "Conversation won’t open / disappeared / order error"),
                    Description = T("检查丢失、打不开或消息乱序的会话。", "Check missing, unreadable or out-of-order conversations."),
                    Open = delegate { OpenSessionRepair(controller); }
                },
                new RepairEntry {
                    Title = T("插件启用后无法启动", "Startup failure after enabling plugins"),
                    Description = T("保留核心组件，临时停用第三方插件并分组验证。", "Keep core bundles and isolate third-party plugins."),
                    Open = () => (Window.GetWindow(page) as MainWindow)?.NavigateToTool("safety")
                },
                new RepairEntry {
                    Title = T("配置损坏或需要回退", "Damaged configuration or rollback"),
                    Description = T("打开备份恢复页，在配置历史中预览旧版本。", "Open backups and review a previous profile."),
                    Open = () => (Window.GetWindow(page) as MainWindow)?.NavigateToTool("backup")
                },
                new RepairEntry {
                    Title = T("工作区路径失效", "Missing workspace folder"),
                    Description = T("右键选择重新关联，已移动的项目无需再复制。", "Right-click a workspace to relink its project directory."),
                    Open = delegate { SelectSessionTab(true); (Window.GetWindow(page) as MainWindow)?.NavigateToTool("sessionedit"); }
                }
            };

            StackPanel list = new StackPanel();
            list.Children.Add(Heading(T("可修复的问题", "Repairable issues")));
            Grid searchBox = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            TextBox search = new TextBox
            {
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0)
            };
            TextBlock watermark = new TextBlock
            {
                Text = T("搜索修复项…", "Search repair items…"),
                Foreground = Muted,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            searchBox.Children.Add(search);
            searchBox.Children.Add(watermark);
            list.Children.Add(searchBox);
            SearchShortcut(page, search);
            TextBlock count = new TextBlock { FontSize = 10, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6) };
            StackPanel items = new StackPanel();
            list.Children.Add(count);
            list.Children.Add(items);

            Action render = delegate
            {
                string term = (search.Text ?? "").Trim();
                items.Children.Clear();
                int shown = 0;
                foreach (RepairEntry entry in entries)
                {
                    if (term.Length > 0 &&
                        entry.Title.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0 &&
                        entry.Description.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    shown++;
                    Button button = new Button
                    {
                        HorizontalContentAlignment = HorizontalAlignment.Left,
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                        BorderBrush = Line,
                        BorderThickness = new Thickness(1),
                        Padding = new Thickness(12),
                        Margin = new Thickness(0, 0, 0, 8)
                    };
                    StackPanel body = new StackPanel();
                    body.Children.Add(new TextBlock { Text = entry.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Ink });
                    body.Children.Add(new TextBlock { Text = entry.Description, FontSize = 12, FontWeight = FontWeights.Normal, Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) });
                    button.Content = body;
                    RepairEntry captured = entry;
                    button.Click += delegate { captured.Open(); };
                    items.Children.Add(button);
                }
                count.Text = shown == 0 ? T("没有匹配的修复项。", "No matching repair items.") : T("显示 " + shown + " 个修复项", "Showing " + shown + " repair items");
            };
            search.TextChanged += delegate
            {
                watermark.Visibility = string.IsNullOrWhiteSpace(search.Text) ? Visibility.Visible : Visibility.Collapsed;
                render();
            };
            render();
            page.Children.Add(Card(list));

            StackPanel deps = new StackPanel();
            deps.Children.Add(Heading(T("依赖修复", "Dependency repair")));
            deps.Children.Add(Hint(T("插件目录缺失或 node_modules 损坏时，在 profile 目录执行 pnpm install；会打开终端。", "Run pnpm install in the profile folder when plugins or node_modules are broken; a terminal opens.")));
            deps.Children.Add(Btn(T("打开终端修依赖", "Open terminal"), delegate { controller.OpenPnpmTerminal(); }, true));
            page.Children.Add(Card(deps));

            StackPanel dirs = new StackPanel();
            dirs.Children.Add(Heading(T("目录", "Folders")));
            StackPanel dirButtons = new StackPanel { Orientation = Orientation.Horizontal };
            dirButtons.Children.Add(Btn(T("配置目录", "Config"), delegate { if (controller.Store != null) controller.OpenFolder(controller.Store.ProfileDir); }));
            dirButtons.Children.Add(Btn(T("日志目录", "Logs"), delegate { controller.OpenLogFolder(null); }));
            dirButtons.Children.Add(Btn(T("工具目录", "Tools"), delegate { controller.OpenFolder(AppContext.BaseDirectory); }));
            dirButtons.Children.Add(Btn("README", delegate { controller.OpenReadme(); }));
            dirs.Children.Add(dirButtons);
            page.Children.Add(Card(dirs));

            StackPanel profile = new StackPanel();
            profile.Children.Add(Heading("profile"));
            profile.Children.Add(Hint(controller.Store == null ? T("未找到 profile", "No profile found") : controller.Store.ManifestPath));
            profile.Children.Add(Btn(T("选择 profile 目录…", "Select profile folder…"), delegate { controller.ChooseProfile(); refresh(); }));
            page.Children.Add(Card(profile));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static void OpenSessionRepair(MainForm controller)
        {
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            string dshHome = FullBackupService.DetectDshHome(profile);
            if (string.IsNullOrEmpty(dshHome))
                dshHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
            SessionRepairWindow window = new SessionRepairWindow(dshHome);
            if (Application.Current != null && Application.Current.MainWindow != null)
                window.Owner = Application.Current.MainWindow;
            window.ShowDialog();
        }

        private static SessionEditWorkspace PickSessionEditWorkspace(List<SessionEditWorkspace> workspaces, string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (SessionEditWorkspace ws in workspaces)
                    if (ws.Id == id) return ws;
            return null;
        }

        private static FrameworkElement SessionEditPage(MainForm controller, Action refresh)
        {
            StackPanel page = Page();
            string profile = controller.Store == null ? null : controller.Store.ProfileDir;
            string dshHome = FullBackupService.DetectDshHome(profile);
            if (string.IsNullOrEmpty(dshHome))
                dshHome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dsh");
            SessionEditorService service = new SessionEditorService(dshHome);

            List<SessionEditWorkspace> workspaces;
            try { workspaces = service.ListWorkspaces(includeAvailability: true); }
            catch (Exception error)
            {
                StackPanel failed = new StackPanel();
                failed.Children.Add(Hint(T("读取工作区失败：", "Failed to read workspaces: ") + error.Message));
                page.Children.Add(Card(failed));
                return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            }
            Button tabSessions = new Button
            {
                Content = T("会话编辑", "Session editor"),
                Height = 32, MinWidth = 110, Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(0, 0, 6, 0), FontWeight = FontWeights.SemiBold
            };
            Button tabWorkspaces = new Button
            {
                Content = T("工作区编辑", "Workspace editor"),
                Height = 32, MinWidth = 110, Padding = new Thickness(16, 0, 16, 0),
                FontWeight = FontWeights.SemiBold
            };
            Action styleTabs = delegate
            {
                foreach (Button b in new Button[] { tabSessions, tabWorkspaces })
                {
                    if ((b == tabSessions ? 0 : 1) == sessionEditTab)
                    {
                        b.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
                        b.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
                        b.SetResourceReference(Control.BorderBrushProperty, "AccentInkBrush");
                    }
                    else
                    {
                        b.Background = (Brush)Application.Current.FindResource("SurfaceBrush");
                        b.SetResourceReference(Control.ForegroundProperty, "InkBrush");
                        b.SetResourceReference(Control.BorderBrushProperty, "LineBrush");
                    }
                }
            };
            tabSessions.Click += delegate { sessionEditTab = 0; refresh(); };
            tabWorkspaces.Click += delegate { sessionEditTab = 1; refresh(); };
            styleTabs();
            StackPanel dock = new StackPanel { Orientation = Orientation.Horizontal };
            dock.Children.Add(tabSessions);
            dock.Children.Add(tabWorkspaces);
            var utilities = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            utilities.Children.Add(Btn(T("检查未分组", "Ungrouped"), () => ReviewGroups(service, refresh)));
            utilities.Children.Add(Btn(T("会话回收站", "Deleted sessions"), delegate
            {
                var dialog = new Window { Title = T("会话回收站", "Deleted sessions"), Width = 620, Height = 400,
                    Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                Theme.StyleDialog(dialog);
                var panel = new DockPanel { Margin = new Thickness(16) };
                var list = new ListBox();
                var restore = Btn(T("恢复到原工作区", "Restore to original workspace"), async delegate
                {
                    if (list.SelectedItem is not string entry) return;
                    if (ManifestStore.DshProcessCount() != 0) { MessageBox.Show(T("请先退出 DSH。", "Close DSH first.")); return; }
                    dialog.IsEnabled = false;
                    try { await Task.Run(() => service.RestoreDeleted(entry)); dialog.Close(); refresh(); }
                    catch (Exception ex) { dialog.IsEnabled = true; MessageBox.Show(ex.Message); }
                });
                var purge = Btn(T("永久删除", "Delete permanently"), async delegate
                {
                    if (list.SelectedItem is not string item || MessageBox.Show(dialog,
                        T("永久删除此备份及会话？无法撤销。", "Permanently delete this backup and session? This cannot be undone.") + Environment.NewLine + item,
                        dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    dialog.IsEnabled = false;
                    try { await Task.Run(() => service.PurgeDeleted(item)); list.ItemsSource = service.DeletedSessions(); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    finally { dialog.IsEnabled = true; }
                });
                var actions = new WrapPanel();
                actions.Children.Add(restore);
                actions.Children.Add(purge);
                DockPanel.SetDock(actions, Dock.Bottom);
                panel.Children.Add(actions);
                panel.Children.Add(list);
                dialog.Content = panel;
                try { list.ItemsSource = service.DeletedSessions(); }
                catch (Exception ex) { MessageBox.Show(ex.Message); return; }
                if (list.Items.Count == 0) { MessageBox.Show(T("没有已删除的会话。", "No deleted sessions.")); return; }
                dialog.ShowDialog();
            }));
            utilities.Children.Add(Btn(T("操作历史", "History"), delegate
            {
                var dialog = new Window { Title = T("工作区操作历史", "Workspace history"), Width = 600, Height = 400,
                    Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                Theme.StyleDialog(dialog);
                var panel = new DockPanel { Margin = new Thickness(16) };
                var list = new ListBox();
                var undo = Btn(T("撤销重命名", "Undo rename"), delegate
                {
                    if (list.SelectedItem is not string entry || !controller.AllowWrite()) return;
                    try { service.UndoRename(entry); dialog.Close(); refresh(); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                });
                undo.IsEnabled = false;
                list.SelectionChanged += delegate { undo.IsEnabled = list.SelectedItem is string name && name.EndsWith("-rename-workspace") &&
                    File.Exists(Path.Combine(service.BackupRoot, name, "rename.json")); };
                DockPanel.SetDock(undo, Dock.Bottom);
                panel.Children.Add(undo);
                panel.Children.Add(list);
                dialog.Content = panel;
                try { list.ItemsSource = service.History(); dialog.ShowDialog(); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
            }));
            if (workspaces.Count == 0)
            {
                var empty = new StackPanel();
                bool hasIndex = File.Exists(service.WorkspaceJsonPath);
                empty.Children.Add(Hint(hasIndex
                    ? T("没有找到工作区。可从回收站恢复会话，或在 DSH 中打开会话。",
                        "No workspaces found. Restore a deleted session or open a session in DSH.")
                    : T("没有找到工作区索引。请先在 DSH 中打开会话。", "No workspace index found. Open a session in DSH first.")));
                if (hasIndex) empty.Children.Add(utilities);
                page.Children.Add(Card(empty));
                return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            }
            page.Children.Add(new Border { Child = dock, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 8), Margin = new Thickness(0, 0, 0, 10) });

            page.Children.Add(sessionEditTab == 1
                ? BuildWorkspaceEditTab(controller, refresh, service, workspaces, utilities)
                : BuildSessionEditTab(controller, refresh, service, workspaces, utilities));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static FrameworkElement EditorFooter(WrapPanel actions, WrapPanel utilities)
        {
            var footer = new DockPanel { Margin = actions.Margin };
            actions.Margin = new Thickness(0);
            DockPanel.SetDock(utilities, Dock.Right);
            footer.Children.Add(utilities);
            footer.Children.Add(actions);
            return footer;
        }

        private static FrameworkElement BuildSessionEditTab(MainForm controller, Action refresh, SessionEditorService service, List<SessionEditWorkspace> workspaces, WrapPanel utilities)
        {
            SessionEditWorkspace initLeft = PickSessionEditWorkspace(workspaces, sessionEditSourceId) ?? workspaces[0];
            if (sessionEditSourceId != initLeft.Id) { sessionEditSelected.Clear(); sessionEditActiveSide = 0; }
            sessionEditSourceId = initLeft.Id;
            SessionEditWorkspace initRight = PickSessionEditWorkspace(workspaces, sessionEditTargetId);
            if (initRight == null || initRight.Id == initLeft.Id)
                initRight = workspaces.FirstOrDefault(w => w.Id != initLeft.Id) ?? initLeft;
            sessionEditTargetId = initRight.Id;

            StackPanel body = new StackPanel();
            Grid panes = new Grid();
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            panes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            ComboBox leftCombo = new ComboBox { Height = 30, DisplayMemberPath = "Display", VerticalContentAlignment = VerticalAlignment.Center };
            leftCombo.ItemsSource = workspaces;
            leftCombo.SelectedItem = initLeft;
            ListBox leftList = new ListBox
            {
                Height = 340, DisplayMemberPath = "Display",
                BorderBrush = Line, BorderThickness = new Thickness(1), SelectionMode = SelectionMode.Multiple
            };
            ScrollViewer.SetVerticalScrollBarVisibility(leftList, ScrollBarVisibility.Auto);
            TextBlock leftCount = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
            Button leftSelectAll = Btn(T("全选", "Select all"), delegate { });
            Button leftClear = Btn(T("清空", "Clear"), delegate { });
            StackPanel left = new StackPanel();
            left.Children.Add(leftCombo);
            left.Children.Add(new Border { Height = 6 });
            left.Children.Add(leftList);
            WrapPanel leftTools = new WrapPanel { Orientation = Orientation.Horizontal };
            leftTools.Children.Add(leftSelectAll);
            leftTools.Children.Add(leftClear);
            left.Children.Add(leftTools);
            left.Children.Add(leftCount);
            Grid.SetColumn(left, 0);
            panes.Children.Add(left);

            ComboBox rightCombo = new ComboBox { Height = 30, DisplayMemberPath = "Display", VerticalContentAlignment = VerticalAlignment.Center };
            rightCombo.ItemsSource = workspaces;
            rightCombo.SelectedItem = initRight;
            ListBox rightList = new ListBox
            {
                Height = 340, DisplayMemberPath = "Display",
                BorderBrush = Line, BorderThickness = new Thickness(1), SelectionMode = SelectionMode.Multiple
            };
            ScrollViewer.SetVerticalScrollBarVisibility(rightList, ScrollBarVisibility.Auto);
            TextBlock rightCount = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap };
            Button rightSelectAll = Btn(T("全选", "Select all"), delegate { });
            Button rightClear = Btn(T("清空", "Clear"), delegate { });
            StackPanel right = new StackPanel();
            right.Children.Add(rightCombo);
            right.Children.Add(new Border { Height = 6 });
            right.Children.Add(rightList);
            WrapPanel rightTools = new WrapPanel { Orientation = Orientation.Horizontal };
            rightTools.Children.Add(rightSelectAll);
            rightTools.Children.Add(rightClear);
            right.Children.Add(rightTools);
            right.Children.Add(rightCount);
            Grid.SetColumn(right, 2);
            panes.Children.Add(right);
            var workspaceList = new ListBox { ItemsSource = workspaces, DisplayMemberPath = "ShortDisplay", SelectedItem = initLeft,
                ToolTip = T("会话数显示为可列出数 / 索引登记数，数量相同时只显示一个数字。", "Available / indexed sessions. Equal counts are shown once."),
                Margin = new Thickness(0,0,10,0), VerticalAlignment = VerticalAlignment.Top, Height = 340 };
            panes.ColumnDefinitions.Insert(0, new ColumnDefinition { Width = new GridLength(0) });
            void Split(double share)
            {
                DisplayOptions.LeftShare = Math.Clamp(share, .32, .68);
                panes.ColumnDefinitions[1].Width = new GridLength(DisplayOptions.LeftShare, GridUnitType.Star);
                panes.ColumnDefinitions[3].Width = new GridLength(1 - DisplayOptions.LeftShare, GridUnitType.Star);
            }
            Split(DisplayOptions.LeftShare);
            var splitter = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Stretch, Background = Line, ShowsPreview = true,
                ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                ToolTip = T("拖动调整宽度，双击均分", "Drag to resize. Double-click to reset.") };
            Grid.SetColumn(splitter, 2);
            panes.Children.Add(splitter);
            splitter.DragCompleted += delegate {
                double first = panes.ColumnDefinitions[1].ActualWidth;
                double total = first + panes.ColumnDefinitions[3].ActualWidth;
                if (total > 0) Split(first / total);
            };
            splitter.MouseDoubleClick += delegate { Split(.5); };
            Grid.SetColumn(left, 1);
            Grid.SetColumn(right, 3);
            panes.Children.Add(workspaceList);
            ScrollViewer.SetHorizontalScrollBarVisibility(workspaceList, ScrollBarVisibility.Disabled);
            workspaceList.SetBinding(ToolTipService.ToolTipProperty, new System.Windows.Data.Binding("SelectedItem.Display") { Source = workspaceList });
            workspaceList.Margin = new Thickness(0,6,10,0);
            workspaceList.SelectionChanged += delegate { if (workspaceList.SelectedItem != null) leftCombo.SelectedItem = workspaceList.SelectedItem; };
            leftCombo.SelectionChanged += delegate { workspaceList.SelectedItem = leftCombo.SelectedItem; };
            body.Children.Add(panes);
            var reader = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(14),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 13, Height = 340, Margin = new Thickness(0,36,0,0), VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(reader, 3);
            panes.Children.Add(reader);
            var compose = new SessionComposer { SteerByDefault = HudPrefs.Load().SteerByDefault };
            var recipient = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 6, 0, 0) };
            body.Children.Add(recipient);
            body.Children.Add(compose);
            void SyncRecipient()
            {
                var active = !browseSessions && rightList.SelectedItems.Count == 1 && leftList.SelectedItems.Count == 0
                    ? rightList : leftList;
                var selected = active.SelectedItems.Count == 1 && (browseSessions || leftList.SelectedItems.Count + rightList.SelectedItems.Count == 1)
                    ? active.SelectedItem as SessionConversationInfo : null;
                compose.SelectSession(selected?.Id);
                recipient.Text = selected == null ? T("请选择一个会话发送消息", "Select one conversation to send a message")
                    : T("发送至 ", "Send to ") + selected.Title + "  ·  " + selected.Id;
                recipient.ToolTip = recipient.Text;
            }
            leftList.SelectionChanged += delegate { SyncRecipient(); };
            rightList.SelectionChanged += delegate { SyncRecipient(); };
            int reading = 0;
            async void ReadSelection()
            {
                int ticket = ++reading;
                if (!browseSessions) return;
                if (leftList.SelectedItems.Count != 1 || leftList.SelectedItem is not SessionConversationInfo item)
                {
                    reader.Text = T("选择一条会话，在此阅读最近消息。", "Select one session to read recent messages.");
                    return;
                }
                reader.Text = T("正在读取…", "Reading…");
                try
                {
                    await Task.Delay(160);
                    if (ticket != reading) return;
                    var messages = await Task.Run(() => SessionRepairService.ReadRecentMessages(item.LogPath, 30));
                    if (ticket != reading) return;
                    reader.Text = messages.Count == 0 ? T("暂无文本消息", "No text messages") :
                        string.Join("\n\n", messages.Select(m => m.Role + "\n" + m.Text));
                    reader.ScrollToEnd();
                }
                catch (Exception ex) { if (ticket == reading) reader.Text = ex.Message; }
            }
            leftList.SelectionChanged += delegate { ReadSelection(); };
            compose.TurnEnded += ReadSelection;
            compose.Submitted += (_, text) => {
                if (!browseSessions) return;
                reader.AppendText("\n\n" + T("你", "You") + "\n" + text);
                reader.ScrollToEnd();
            };
            var filters = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var archiveFilter = new ComboBox { Width = 120, Height = 30, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8,0,0,0), ItemsSource = new[] { T("全部会话", "All sessions"), T("未归档", "Unarchived"), T("已归档", "Archived") },
                SelectedIndex = (int)sessionEditArchiveFilter, ToolTip = T("按归档状态筛选", "Filter by archive status") };
            System.Windows.Automation.AutomationProperties.SetName(archiveFilter, T("归档状态", "Archive status"));
            var search = new TextBox { Width = 146, Height = 30, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(5), Margin = new Thickness(6,0,12,0) };
            var since = new DatePicker { Width = 116, Height = 30, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White, Foreground = Brushes.Black };
            var until = new DatePicker { Width = 116, Height = 30, VerticalAlignment = VerticalAlignment.Top, Background = Brushes.White, Foreground = Brushes.Black };
            foreach (var picker in new[] { since, until })
            {
                picker.Language = System.Windows.Markup.XmlLanguage.GetLanguage(L.IsEnglish ? "en-US" : "zh-CN");
                picker.Resources[SystemColors.WindowBrushKey] = Brushes.White;
                picker.Resources[SystemColors.WindowTextBrushKey] = Brushes.Black;
                picker.Resources[SystemColors.ControlTextBrushKey] = Brushes.Black;
                picker.Resources[SystemColors.ControlBrushKey] = Brushes.WhiteSmoke;
                picker.ToolTip = picker == since ? T("起始日期", "Start date") : T("截止日期", "End date");
            }
            filters.Children.Add(Hint(T("标题或 ID", "Title or ID")));
            filters.Children.Add(search);
            filters.Children.Add(Hint(T("修改时间", "Modified")));
            filters.Children.Add(since);
            filters.Children.Add(Hint(" – "));
            filters.Children.Add(until);
            filters.Children.Add(archiveFilter);
            filters.Children.Add(Btn(T("重置筛选", "Reset filters"), () => {
                search.Clear();
                since.SelectedDate = until.SelectedDate = null;
                archiveFilter.SelectedIndex = 0;
            }));
            body.Children.Insert(0, filters);
            // Keep the existing one-row list layout and add a themed badge for archived sessions.
            var rowTemplate = new DataTemplate(typeof(SessionConversationInfo));
            var row = new FrameworkElementFactory(typeof(DockPanel));
            var badge = new FrameworkElementFactory(typeof(TextBlock));
            badge.SetValue(DockPanel.DockProperty, Dock.Right);
            badge.SetValue(TextBlock.TextProperty, T("已归档", "Archived"));
            badge.SetValue(TextBlock.MarginProperty, new Thickness(8,0,0,0));
            badge.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            badge.SetResourceReference(TextBlock.ForegroundProperty, "AccentInkBrush");
            var badgeStyle = new Style(typeof(TextBlock));
            badgeStyle.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
            var archivedTrigger = new DataTrigger { Binding = new System.Windows.Data.Binding(nameof(SessionConversationInfo.IsArchived)), Value = true };
            archivedTrigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible));
            badgeStyle.Triggers.Add(archivedTrigger);
            badge.SetValue(FrameworkElement.StyleProperty, badgeStyle);
            var description = new FrameworkElementFactory(typeof(TextBlock));
            description.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(SessionConversationInfo.Display)));
            description.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            row.AppendChild(badge);
            row.AppendChild(description);
            rowTemplate.VisualTree = row;
            foreach (var list in new[] { leftList, rightList })
            {
                list.DisplayMemberPath = "";
                list.ItemTemplate = rowTemplate;
                VirtualizingPanel.SetIsVirtualizing(list, true);
                VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
                ScrollViewer.SetCanContentScroll(list, true);
            }
            System.ComponentModel.ICollectionView leftView = null;
            System.ComponentModel.ICollectionView rightView = null;
            Button GapButton(ComboBox combo, ListBox list)
            {
                var button = Btn(T("查看差异", "Details"), delegate { });
                button.Visibility = Visibility.Collapsed;
                button.Click += async delegate {
                    if (combo.SelectedItem is not SessionEditWorkspace workspace ||
                        list.ItemsSource is not List<SessionConversationInfo> loaded) return;
                    button.IsEnabled = false;
                    try
                    {
                        var gaps = await Task.Run(() => service.InspectSessionGaps(workspace, loaded));
                        if (combo.SelectedItem != workspace || list.ItemsSource != loaded) return;
                        var lines = new StringBuilder();
                        lines.AppendLine(T("预期日志目录", "Expected log folder")).AppendLine(Path.Combine(
                            service.DshHome, "sessions", SessionEditorService.EncodeWorkspacePath(workspace.Path)));
                        foreach (var gap in gaps)
                        {
                            lines.AppendLine().AppendLine(gap.Id);
                            if (gap.Duplicate) lines.AppendLine(T("索引重复登记", "Duplicate index entry"));
                            else if (gap.OtherLogs.Length == 0) lines.AppendLine(T("未找到可访问的 v4 日志", "No accessible v4 log found"));
                            else lines.AppendLine(T("其他目录存在同 ID 日志，请核对归属", "Same ID in another folder. Verify ownership."))
                                .AppendLine(string.Join("\n", gap.OtherLogs));
                        }
                        var dialog = new Window { Owner = Window.GetWindow(list), Title = T("会话数量差异", "Session count details"),
                            Width = 620, Height = 420, MinWidth = 360, MinHeight = 250, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                        Theme.StyleDialog(dialog);
                        var panel = new DockPanel { Margin = new Thickness(16) };
                        var header = Theme.DialogHeader(dialog, Theme.DialogTitle(dialog.Title, "repair"));
                        DockPanel.SetDock(header, Dock.Top);
                        panel.Children.Add(header);
                        panel.Children.Add(new TextBox { IsReadOnly = true, Text = lines.ToString(), TextWrapping = TextWrapping.Wrap,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 0) });
                        dialog.Content = Theme.DialogFrame(panel);
                        dialog.ShowDialog();
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    finally { button.IsEnabled = true; }
                };
                return button;
            }
            var leftGaps = GapButton(leftCombo, leftList);
            var rightGaps = GapButton(rightCombo, rightList);
            leftTools.Children.Add(leftGaps);
            rightTools.Children.Add(rightGaps);
            void UpdateCount(ListBox list)
            {
                bool first = list == leftList;
                var label = first ? leftCount : rightCount;
                var details = first ? leftGaps : rightGaps;
                var workspace = (first ? leftCombo : rightCombo).SelectedItem as SessionEditWorkspace;
                if (workspace == null || list.ItemsSource is not List<SessionConversationInfo> loaded) return;
                int shown = list.Items.Count, hidden = loaded.Count - shown;
                int missing = workspace.SessionCount - loaded.Count;
                label.Text = T($"{shown} 个会话", $"{shown} sessions");
                if (hidden > 0) label.Text += T($" · 筛选隐藏 {hidden} 条", $" · {hidden} filtered out");
                if (missing > 0) label.Text += T($" · 索引中另有 {missing} 条未列出", $" · {missing} indexed entries unavailable");
                if (missing < 0) label.Text += T(" · 索引已变化，请刷新", " · Index changed, refresh");
                details.Visibility = missing > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            bool matches(SessionConversationInfo item) =>
                item.MatchesArchiveFilter(sessionEditArchiveFilter) &&
                (!since.SelectedDate.HasValue || item.Modified.Date >= since.SelectedDate.Value.Date) &&
                (!until.SelectedDate.HasValue || item.Modified.Date <= until.SelectedDate.Value.Date) &&
                ((item.Title ?? "") + " " + item.Id).Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase);
            void filterLists()
            {
                sessionEditSelected.Clear();
                foreach (var list in new[] { leftList, rightList })
                {
                    list.UnselectAll();
                    if (list.ItemsSource == null) continue;
                    var view = list == leftList ? leftView : rightView;
                    if (view != null) view.Refresh();
                    UpdateCount(list);
                }
            }
            search.TextChanged += delegate { filterLists(); };
            since.SelectedDateChanged += delegate { filterLists(); };
            until.SelectedDateChanged += delegate { filterLists(); };
            archiveFilter.SelectionChanged += delegate
            {
                if (archiveFilter.SelectedIndex < 0) return;
                sessionEditArchiveFilter = (SessionArchiveFilter)archiveFilter.SelectedIndex;
                filterLists();
            };

            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            Button copy = Btn(T("复制到另一侧", "Copy to other side"), delegate { }, true);
            Button move = Btn(T("移动到另一侧", "Move to other side"), delegate { });
            Button delete = Btn(T("删除选中", "Delete selected"), delegate { });
            actions.Children.Add(copy);
            actions.Children.Add(move);
            actions.Children.Add(delete);
            body.Children.Add(EditorFooter(actions, utilities));
            TextBlock status = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(status);

            Button[] actionButtons = new Button[] { copy, move, delete, leftSelectAll, leftClear, rightSelectAll, rightClear };
            Action<bool> setBusy = delegate(bool busy) { foreach (Button b in actionButtons) b.IsEnabled = !busy; };
            Func<SessionEditWorkspace, string> wsName = delegate(SessionEditWorkspace ws)
            {
                if (ws == null) return "";
                return string.IsNullOrEmpty(ws.Title) ? ws.Path : ws.Title;
            };

            bool guard = false;

            Action loadLeft = delegate
            {
                SessionEditWorkspace ws = leftCombo.SelectedItem as SessionEditWorkspace;
                leftList.ItemsSource = null;
                leftGaps.Visibility = Visibility.Collapsed;
                if (ws == null) return;
                leftCount.Text = T("正在加载…", "Loading…");
                System.Threading.Tasks.Task.Run(delegate
                {
                    List<SessionConversationInfo> loaded = null;
                    string error = null;
                    try { loaded = service.ListSessions(ws); }
                    catch (Exception ex) { error = ex.Message; }
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (leftCombo.SelectedItem != ws) return;
                        if (error != null) { leftCount.Text = T("加载失败：", "Failed: ") + error; return; }
                        leftList.ItemsSource = loaded;
                        leftView = System.Windows.Data.CollectionViewSource.GetDefaultView(loaded);
                        leftView.Filter = item => matches(item as SessionConversationInfo);
                        if (sessionEditActiveSide == 0 && sessionEditSourceId == ws.Id && sessionEditSelected.Count > 0)
                        {
                            guard = true;
                            foreach (SessionConversationInfo item in leftList.Items)
                                if (sessionEditSelected.Contains(item.Id)) leftList.SelectedItems.Add(item);
                            guard = false;
                        }
                        UpdateCount(leftList);
                    }));
                });
            };
            Action loadRight = delegate
            {
                SessionEditWorkspace ws = rightCombo.SelectedItem as SessionEditWorkspace;
                rightList.ItemsSource = null;
                rightGaps.Visibility = Visibility.Collapsed;
                if (ws == null) return;
                rightCount.Text = T("正在加载…", "Loading…");
                System.Threading.Tasks.Task.Run(delegate
                {
                    List<SessionConversationInfo> loaded = null;
                    string error = null;
                    try { loaded = service.ListSessions(ws); }
                    catch (Exception ex) { error = ex.Message; }
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (rightCombo.SelectedItem != ws) return;
                        if (error != null) { rightCount.Text = T("加载失败：", "Failed: ") + error; return; }
                        rightList.ItemsSource = loaded;
                        rightView = System.Windows.Data.CollectionViewSource.GetDefaultView(loaded);
                        rightView.Filter = item => matches(item as SessionConversationInfo);
                        if (sessionEditActiveSide == 1 && sessionEditTargetId == ws.Id && sessionEditSelected.Count > 0)
                        {
                            guard = true;
                            foreach (SessionConversationInfo item in rightList.Items)
                                if (sessionEditSelected.Contains(item.Id)) rightList.SelectedItems.Add(item);
                            guard = false;
                        }
                        UpdateCount(rightList);
                    }));
                });
            };

            Action captureSelection = delegate
            {
                sessionEditSelected = new HashSet<string>();
                ListBox active = sessionEditActiveSide == 0 ? leftList : rightList;
                foreach (object o in active.SelectedItems)
                {
                    SessionConversationInfo ci = o as SessionConversationInfo;
                    if (ci != null) sessionEditSelected.Add(ci.Id);
                }
            };

            leftList.SelectionChanged += delegate
            {
                if (guard) return;
                if (leftList.SelectedItems.Count == 0) return;
                guard = true; rightList.UnselectAll(); guard = false;
                sessionEditActiveSide = 0;
                captureSelection();
            };
            rightList.SelectionChanged += delegate
            {
                if (guard) return;
                if (rightList.SelectedItems.Count == 0) return;
                guard = true; leftList.UnselectAll(); guard = false;
                sessionEditActiveSide = 1;
                captureSelection();
            };
            leftCombo.SelectionChanged += delegate
            {
                SessionEditWorkspace now = leftCombo.SelectedItem as SessionEditWorkspace;
                if (now == null) return;
                if (now.Id != sessionEditSourceId) { sessionEditSourceId = now.Id; sessionEditSelected.Clear(); sessionEditActiveSide = 0; }
                loadLeft();
            };
            rightCombo.SelectionChanged += delegate
            {
                SessionEditWorkspace now = rightCombo.SelectedItem as SessionEditWorkspace;
                if (now == null) return;
                if (now.Id != sessionEditTargetId) { sessionEditTargetId = now.Id; sessionEditSelected.Clear(); sessionEditActiveSide = 1; }
                loadRight();
            };
            leftSelectAll.Click += delegate { guard = true; foreach (object item in leftList.Items) leftList.SelectedItems.Add(item); guard = false; if (leftList.SelectedItems.Count > 0) { guard = true; rightList.UnselectAll(); guard = false; sessionEditActiveSide = 0; captureSelection(); } };
            rightSelectAll.Click += delegate { guard = true; foreach (object item in rightList.Items) rightList.SelectedItems.Add(item); guard = false; if (rightList.SelectedItems.Count > 0) { guard = true; leftList.UnselectAll(); guard = false; sessionEditActiveSide = 1; captureSelection(); } };
            leftClear.Click += delegate { guard = true; leftList.UnselectAll(); guard = false; if (sessionEditActiveSide == 0) sessionEditSelected.Clear(); };
            rightClear.Click += delegate { guard = true; rightList.UnselectAll(); guard = false; if (sessionEditActiveSide == 1) sessionEditSelected.Clear(); };

            Func<SessionEditWorkspace> fromWorkspace = delegate
            {
                return sessionEditActiveSide == 0 ? leftCombo.SelectedItem as SessionEditWorkspace : rightCombo.SelectedItem as SessionEditWorkspace;
            };
            Func<SessionEditWorkspace> toWorkspace = delegate
            {
                return sessionEditActiveSide == 0 ? rightCombo.SelectedItem as SessionEditWorkspace : leftCombo.SelectedItem as SessionEditWorkspace;
            };
            Func<List<SessionConversationInfo>> chosen = delegate
            {
                ListBox active = sessionEditActiveSide == 0 ? leftList : rightList;
                List<SessionConversationInfo> list = new List<SessionConversationInfo>();
                foreach (object o in active.SelectedItems) { SessionConversationInfo ci = o as SessionConversationInfo; if (ci != null) list.Add(ci); }
                return list;
            };

            var preview = Btn(T("预览与导出", "Preview & export"), delegate { });
            actions.Children.Add(preview);
            SearchShortcut(body, search);
            var mode = Btn("", delegate { });
            mode.MinWidth = 76;
            delete.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
            delete.Foreground = Danger;
            var controls = setBusy;
            setBusy = busy => {
                controls(busy);
                filters.IsEnabled = panes.IsEnabled = preview.IsEnabled = !busy;
                compose.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
            };
            filters.Children.Insert(0, mode);
            void ArrangePanes()
            {
                bool wide = browseSessions && panes.ActualWidth >= 810;
                workspaceList.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
                panes.ColumnDefinitions[0].Width = new GridLength(wide ? 196 : 0);
                leftCombo.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
                reader.Margin = new Thickness(0,wide ? 6 : 36,0,0);
                double height = Math.Clamp((Window.GetWindow(body)?.ActualHeight ?? 720) - 532, 145, 650);
                reader.Height = leftList.Height = rightList.Height = workspaceList.Height = height;
            }
            Window parent = null;
            void ResizePanes(object sender, SizeChangedEventArgs e) => ArrangePanes();
            panes.SizeChanged += ResizePanes;
            body.Loaded += delegate
            {
                parent = Window.GetWindow(body);
                if (parent != null) parent.SizeChanged += ResizePanes;
                ArrangePanes();
            };
            body.Unloaded += delegate
            {
                if (parent != null) parent.SizeChanged -= ResizePanes;
                reading++;
            };
            void SetMode()
            {
                Motion.Enter(panes);
                mode.Content = browseSessions ? T("双栏整理", "Organize") : T("阅读模式", "Read");
                right.Visibility = copy.Visibility = move.Visibility = browseSessions ? Visibility.Collapsed : Visibility.Visible;
                reader.Visibility = browseSessions ? Visibility.Visible : Visibility.Collapsed;
                SyncRecipient();
                ArrangePanes();
                if (browseSessions && sessionEditActiveSide != 0)
                {
                    rightList.UnselectAll();
                    sessionEditActiveSide = 0;
                    sessionEditSelected.Clear();
                }
                ReadSelection();
            }
            mode.Click += delegate { browseSessions = !browseSessions; SetMode(); };
            SetMode();
            foreach (var list in new[] { leftList, rightList })
                list.PreviewKeyDown += (_, e) =>
                {
                    var button = e.Key == System.Windows.Input.Key.Delete ? delete : e.Key == System.Windows.Input.Key.Enter ? preview : null;
                    if (button == null || !button.IsEnabled || e.IsRepeat || list.SelectedItems.Count == 0) return;
                    e.Handled = true;
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                };
            preview.Click += async delegate
            {
                var selection = chosen();
                if (selection.Count != 1) { MessageBox.Show(T("请选择一个会话。", "Select one session.")); return; }
                var item = selection[0];
                var panel = new DockPanel { Margin = new Thickness(16) };
                var dialog = new Window { Title = item.Title ?? item.Id, Width = 740, Height = 560,
                    Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel };
                Theme.StyleDialog(dialog);
                var export = Btn(T("导出…", "Export…"), delegate { });
                var tools = Btn(T("查看工具事件", "Tool events"), async delegate
                {
                    try
                    {
                        var output = await Task.Run(() => SessionTranscript.ToolPreview(item.LogPath));
                        var eventsWindow = new Window { Owner = dialog, Title = T("最近 100 条工具事件", "Last 100 tool events"), Width = 660, Height = 480,
                            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new TextBox { IsReadOnly = true,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap, Padding = new Thickness(10),
                            Text = output.Length == 0 ? T("没有工具事件。", "No tool events.") : output } };
                        Theme.StyleDialog(eventsWindow);
                        eventsWindow.ShowDialog();
                    }
                    catch (Exception error) { MessageBox.Show(error.Message); }
                });
                DockPanel.SetDock(tools, Dock.Bottom);
                panel.Children.Add(tools);
                DockPanel.SetDock(export, Dock.Bottom);
                panel.Children.Add(export);
                var note = Hint(T("预览最近 100 条文本。Markdown 和 HTML 导出全部对话文本，JSON 包含完整事件，分享前请检查敏感信息。",
                    "Last 100 text messages. Markdown and HTML include all chat text. JSON includes full events. Check for secrets before sharing."));
                DockPanel.SetDock(note, Dock.Top);
                panel.Children.Add(note);
                var box = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                panel.Children.Add(box);
                export.Click += async delegate
                {
                    var picker = new Microsoft.Win32.SaveFileDialog { Filter = "Markdown|*.md|HTML|*.html|JSON|*.json", FileName = "conversation", AddExtension = true };
                    if (picker.ShowDialog(dialog) != true) return;
                    export.IsEnabled = false;
                    try
                    {
                        string path = picker.FileName;
                        string format = new[] { ".md", ".html", ".json" }[picker.FilterIndex - 1];
                        if (!string.Equals(Path.GetExtension(path), format, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException(T("请选择匹配的扩展名。", "Choose the matching file extension."));
                        await Task.Run(() => File.WriteAllText(path, SessionTranscript.Format(item.LogPath, format)));
                        MessageBox.Show(T("已导出到 ", "Exported to ") + path);
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                    finally { export.IsEnabled = true; }
                };
                preview.IsEnabled = false;
                try
                {
                    var lines = await Task.Run(() => SessionRepairService.ReadRecentMessages(item.LogPath, 100));
                    box.Text = lines.Count == 0 ? T("无可读文本。", "No readable text.") :
                        string.Join("\n\n", lines.Select(m => m.Role + "\n" + m.Text));
                    dialog.ShowDialog();
                }
                finally { preview.IsEnabled = true; }
            };
            copy.Click += delegate
            {
                SessionEditWorkspace from = fromWorkspace();
                SessionEditWorkspace to = toWorkspace();
                List<SessionConversationInfo> sel = chosen();
                if (from == null || to == null || sel.Count == 0) { MessageBox.Show(T("请先选一个工作区，再多选至少一个会话（左边或右边都行）。", "Choose a workspace and select at least one session (either side works).")); return; }
                if (from.Id == to.Id) { MessageBox.Show(T("两边的工作区相同，不能复制。", "Both sides show the same workspace; nothing to copy to.")); return; }
                if (!controller.AllowWrite()) return;
                if (MessageBox.Show(T("把选中的 " + sel.Count + " 个会话复制到工作区「" + wsName(to) + "」？\n每个会话生成新 id，原会话保留。", "Copy " + sel.Count + " selected session(s) to \"" + wsName(to) + "\"?\nEach gets a new id; the originals are kept."), T("复制会话", "Copy sessions"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在复制 ", "Copying ") + "0 / " + sel.Count + "…";
                System.Threading.Tasks.Task.Run(delegate
                {
                    int ok = 0;
                    string error = null;
                    try
                    {
                        ok = service.EditSessions(from.Id, to.Id, sel.Select(item => item.Id), true,
                            (done,total) => Application.Current.Dispatcher.BeginInvoke(new Action(() => status.Text = $"{done} / {total}"))).Count;
                    }
                    catch (Exception ex) { error = ex.Message; }
                    string lastError = error;
                    int copied = ok;
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (lastError != null) MessageBox.Show(T("部分或全部复制失败：", "Some copies failed: ") + lastError, T("复制失败", "Copy failed"), MessageBoxButton.OK, MessageBoxImage.Error);
                        else MainWindow.Notify(T("已复制 " + copied + " 个会话。", "Copied " + copied + " sessions."));
                        if (leftCombo.SelectedItem is SessionEditWorkspace) sessionEditSourceId = (leftCombo.SelectedItem as SessionEditWorkspace).Id;
                        if (rightCombo.SelectedItem is SessionEditWorkspace) sessionEditTargetId = (rightCombo.SelectedItem as SessionEditWorkspace).Id;
                        sessionEditSelected = new HashSet<string>();
                        if (lastError == null) foreach (SessionConversationInfo item in sel) sessionEditSelected.Add(item.Id);
                        refresh();
                    }));
                });
            };

            move.Click += delegate
            {
                SessionEditWorkspace from = fromWorkspace();
                SessionEditWorkspace to = toWorkspace();
                List<SessionConversationInfo> sel = chosen();
                if (from == null || to == null || sel.Count == 0) { MessageBox.Show(T("请先选一个工作区，再多选至少一个会话（左边或右边都行）。", "Choose a workspace and select at least one session (either side works).")); return; }
                if (from.Id == to.Id) { MessageBox.Show(T("两边的工作区相同，不能移动。", "Both sides show the same workspace; nothing to move to.")); return; }
                if (!controller.AllowWrite()) return;
                if (MessageBox.Show(T("把选中的 " + sel.Count + " 个会话移动到工作区「" + wsName(to) + "」？", "Move " + sel.Count + " selected session(s) to \"" + wsName(to) + "\"?"), T("移动会话", "Move sessions"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在移动 ", "Moving ") + "0 / " + sel.Count + "…";
                System.Threading.Tasks.Task.Run(delegate
                {
                    int ok = 0;
                    string error = null;
                    try
                    {
                        ok = service.EditSessions(from.Id, to.Id, sel.Select(item => item.Id), false,
                            (done,total) => Application.Current.Dispatcher.BeginInvoke(new Action(() => status.Text = $"{done} / {total}"))).Count;
                    }
                    catch (Exception ex) { error = ex.Message; }
                    string lastError = error;
                    int movedCount = ok;
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (lastError != null) MessageBox.Show(T("部分或全部移动失败：", "Some moves failed: ") + lastError, T("移动失败", "Move failed"), MessageBoxButton.OK, MessageBoxImage.Error);
                        else MainWindow.Notify(T("已移动 " + movedCount + " 个会话。", "Moved " + movedCount + " sessions."));
                        if (leftCombo.SelectedItem is SessionEditWorkspace) sessionEditSourceId = (leftCombo.SelectedItem as SessionEditWorkspace).Id;
                        if (rightCombo.SelectedItem is SessionEditWorkspace) sessionEditTargetId = (rightCombo.SelectedItem as SessionEditWorkspace).Id;
                        sessionEditSelected = new HashSet<string>();
                        refresh();
                    }));
                });
            };

            WireSessionDrag(leftList, rightList, move, copy);
            WireSessionDrag(rightList, leftList, move, copy);
            delete.Click += delegate
            {
                SessionEditWorkspace from = fromWorkspace();
                List<SessionConversationInfo> sel = chosen();
                if (from == null || sel.Count == 0) { MessageBox.Show(T("请先选一个工作区，再多选至少一个会话（左边或右边都行）。", "Choose a workspace and select at least one session (either side works).")); return; }
                if (!controller.AllowWrite()) return;
                if (MessageBox.Show(T("删除选中的 " + sel.Count + " 个会话？\n\n目录会移入备份目录（可以找回）：\n" + service.BackupRoot, "Delete " + sel.Count + " selected session(s)?\n\nTheir folders move to the backup folder (recoverable):\n" + service.BackupRoot), T("删除会话", "Delete sessions"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在删除 ", "Deleting ") + "0 / " + sel.Count + "…";
                System.Threading.Tasks.Task.Run(delegate
                {
                    int ok = 0;
                    string error = null;
                    try
                    {
                        ok = service.EditSessions(from.Id, null, sel.Select(item => item.Id), false,
                            (done,total) => Application.Current.Dispatcher.BeginInvoke(new Action(() => status.Text = $"{done} / {total}"))).Count;
                    }
                    catch (Exception ex) { error = ex.Message; }
                    string lastError = error;
                    int deleted = ok;
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (lastError != null) MessageBox.Show(T("部分或全部删除失败：", "Some deletes failed: ") + lastError, T("删除失败", "Delete failed"), MessageBoxButton.OK, MessageBoxImage.Error);
                        else MainWindow.Notify(T("已删除 " + deleted + " 个会话（移入备份目录）。", "Deleted " + deleted + " session(s) (moved to the backup folder)."));
                        if (leftCombo.SelectedItem is SessionEditWorkspace) sessionEditSourceId = (leftCombo.SelectedItem as SessionEditWorkspace).Id;
                        if (rightCombo.SelectedItem is SessionEditWorkspace) sessionEditTargetId = (rightCombo.SelectedItem as SessionEditWorkspace).Id;
                        sessionEditSelected = new HashSet<string>();
                        refresh();
                    }));
                });
            };

            loadLeft();
            loadRight();
            return Card(body);
        }

        private static FrameworkElement BuildWorkspaceEditTab(MainForm controller, Action refresh, SessionEditorService service, List<SessionEditWorkspace> workspaces, WrapPanel utilities)
        {
            if (PickSessionEditWorkspace(workspaces, sessionEditWsSourceId) == null) sessionEditWsSourceId = null;
            if (PickSessionEditWorkspace(workspaces, sessionEditWsTargetId) == null) sessionEditWsTargetId = null;

            StackPanel body = new StackPanel();
            body.Children.Add(Hint(T("单击选择，双击重命名，拖到另一张卡片选择目标。右键可收藏、迁移或重新关联目录。", "Select a card, double-click to rename, or drag to choose a target. Right-click to star, move or relink.")));

            WrapPanel cards = new WrapPanel { Orientation = Orientation.Horizontal };
            body.Children.Add(cards);

            TextBlock selectedText = new TextBlock { FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(selectedText);

            WrapPanel actions = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            Button merge = Btn(T("合并（源 → 目标）", "Merge (source → target)"), delegate { }, true);
            Button copySessions = Btn(T("复制会话（源 → 目标）", "Copy sessions (source → target)"), delegate { });
            Button deleteWs = Btn(T("删除源工作区", "Delete source workspace"), delegate { });
            Button duplicate = Btn(T("复制工作区…", "Copy workspace…"), delegate { });
            actions.Children.Add(merge);
            actions.Children.Add(copySessions);
            actions.Children.Add(deleteWs);
            actions.Children.Add(duplicate);
            body.Children.Add(EditorFooter(actions, utilities));
            TextBlock status = new TextBlock { Text = "", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap };
            body.Children.Add(status);
            body.Children.Add(new TextBlock { Text = T("工作区改变后需要重启 DSH 才会生效。复制工作区会把原目录整个复制到新目录（默认 <原目录> 副本）。", "Restart DSH after workspace changes. Copy workspace copies the whole directory to a new folder (default: <source> 副本)."), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap });

            Button[] actionButtons = new Button[] { merge, copySessions, deleteWs, duplicate };
            Action<bool> setBusy = delegate(bool busy) { foreach (Button b in actionButtons) b.IsEnabled = !busy; };
            Func<SessionEditWorkspace, string> wsName = delegate(SessionEditWorkspace ws)
            {
                if (ws == null) return "";
                return string.IsNullOrEmpty(ws.Title) ? ws.Path : ws.Title;
            };
            Func<string, SessionEditWorkspace> find = delegate(string id) { return PickSessionEditWorkspace(workspaces, id); };
            Action updateSelectedText = delegate
            {
                SessionEditWorkspace s = find(sessionEditWsSourceId);
                SessionEditWorkspace t = find(sessionEditWsTargetId);
                selectedText.Text = T("源：", "Source: ") + (s == null ? T("未选择", "none") : wsName(s)) + "      " + T("目标：", "Target: ") + (t == null ? T("未选择", "none") : wsName(t));
            };
            updateSelectedText();

            Action<SessionEditWorkspace> rename = ws =>
            {
                var dialog = new Window {
                    Title = T("重命名工作区", "Rename workspace"), Width = 420,
                    Owner = Application.Current.MainWindow, SizeToContent = SizeToContent.Height,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
                };
                Theme.StyleDialog(dialog);
                var panel = new StackPanel { Margin = new Thickness(18) };
                var input = new TextBox { Text = ws.Title, Margin = new Thickness(0, 12, 0, 12), Padding = new Thickness(6) };
                panel.Children.Add(Hint(T("仅修改显示名称，目录和会话保持不变。", "Only the display name changes. Files and sessions stay in place.")));
                panel.Children.Add(input);
                var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                var save = Btn(T("保存", "Save"), () => dialog.DialogResult = true, true);
                save.IsDefault = true;
                save.IsEnabled = false;
                input.TextChanged += delegate { save.IsEnabled = input.Text.Trim().Length > 0 && input.Text.Trim() != ws.Title; };
                buttons.Children.Add(save);
                buttons.Children.Add(Btn(T("取消", "Cancel"), () => dialog.Close()));
                panel.Children.Add(buttons);
                dialog.Content = panel;
                dialog.Loaded += delegate { input.Focus(); input.SelectAll(); };
                if (dialog.ShowDialog() != true) return;
                if (ManifestStore.DshProcessCount() > 0)
                {
                    MessageBox.Show(T("请先退出 DSH 再重命名。", "Close DSH before renaming."));
                    return;
                }
                try { service.RenameWorkspace(ws, input.Text); }
                catch (Exception ex) { MessageBox.Show(ex.Message, dialog.Title); return; }
                refresh();
            };
            async Task CheckJsonEncoding(string project, bool afterCopy)
            {
                var caption = T("检查 JSON 编码", "Check JSON encoding");
                try
                {
                    var files = await Task.Run(() => SessionEditorService.FindJsonBoms(project));
                    if (files.Count == 0)
                    {
                        if (!afterCopy) MessageBox.Show(T("未发现带 UTF-8 BOM 的项目 JSON。检查范围为 16 MiB 以内的 .json 文件，跳过链接、.git 和 node_modules。",
                            "No UTF-8 BOM found in project .json files up to 16 MiB. Links, .git and node_modules are excluded."), caption);
                        return;
                    }
                    var dialog = new Window { Title = caption, Width = 640, Height = 390, MinWidth = 420, MinHeight = 300,
                        Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner };
                    Theme.StyleDialog(dialog);
                    var panel = new DockPanel { Margin = new Thickness(16) };
                    void DockItem(UIElement item, Dock side) { DockPanel.SetDock(item, side); panel.Children.Add(item); }
                    DockItem(Theme.DialogHeader(dialog, Theme.DialogTitle(caption, "repair")), Dock.Top);
                    DockItem(Hint(T($"发现 {files.Count} 个带 UTF-8 BOM 的 JSON 文件，可能导致 DSH 解析失败。请选择要修复的文件。移除 BOM 后仍无法解析的文件仅供查看。",
                        $"{files.Count} JSON files have a UTF-8 BOM that can prevent parsing. Select one to repair. Files that would still fail to parse are read-only.")), Dock.Top);
                    var list = new ListBox { Margin = new Thickness(0, 10, 0, 10) };
                    var repair = Btn(T("备份并移除 BOM", "Back up and remove BOM"), delegate { });
                    repair.IsEnabled = false;
                    DockItem(repair, Dock.Bottom);
                    foreach (var file in files)
                        list.Items.Add(new ListBoxItem { Tag = file, ToolTip = file.Path,
                            Content = (file.Hash == null ? T("[仅查看] ", "[Read only] ") : "") + Path.GetRelativePath(project, file.Path) });
                    list.SelectionChanged += delegate { repair.IsEnabled = (list.SelectedItem as ListBoxItem)?.Tag is JsonBomFile { Hash: not null }; };
                    repair.Click += delegate {
                        if (list.SelectedItem is not ListBoxItem { Tag: JsonBomFile file } row || !controller.AllowWrite()) return;
                        if (MessageBox.Show(dialog, file.Path + "\n\n" + T("备份此文件并只移除开头的 3 个 BOM 字节？",
                            "Back up this file and remove only the first three BOM bytes?"), caption, MessageBoxButton.YesNo,
                            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                        try
                        {
                            var backup = service.RepairJsonBom(project, file);
                            list.Items.Remove(row);
                            MessageBox.Show(dialog, T("已移除 BOM。备份位置", "BOM removed. Backup saved in") + "\n" + backup, caption);
                            if (list.Items.Count == 0) dialog.Close();
                        }
                        catch (Exception ex) { MessageBox.Show(dialog, ex.Message, caption); }
                    };
                    panel.Children.Add(list);
                    dialog.Content = Theme.DialogFrame(panel);
                    dialog.ShowDialog();
                }
                catch (Exception ex) { MessageBox.Show(T("编码检查未完成。", "Encoding check incomplete. ") + ex.Message, caption); }
            }

            bool ConfirmPartialCopy(SessionEditWorkspace ws, int available, string[] issues)
            {
                return Application.Current.Dispatcher.Invoke(() => {
                    var dialog = new Window { Title = T("部分会话无法复制", "Some sessions cannot be copied"),
                        Width = 640, Height = 410, MinWidth = 440, MinHeight = 310, Owner = Application.Current.MainWindow,
                        WindowStartupLocation = WindowStartupLocation.CenterOwner };
                    Theme.StyleDialog(dialog);
                    var panel = new DockPanel { Margin = new Thickness(16) };
                    void DockItem(UIElement item, Dock side) { DockPanel.SetDock(item, side); panel.Children.Add(item); }
                    DockItem(Theme.DialogHeader(dialog, Theme.DialogTitle(dialog.Title, "repair")), Dock.Top);
                    DockItem(Hint(T($"可复制 {available} 条，跳过 {issues.Length} 条。源工作区、索引记录和日志均保留。",
                        $"{available} available, {issues.Length} skipped. Source records and logs will be kept.")), Dock.Top);
                    var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                    var cancel = Btn(T("取消", "Cancel"), () => dialog.DialogResult = false);
                    cancel.IsCancel = true;
                    cancel.IsDefault = true;
                    buttons.Children.Add(cancel);
                    buttons.Children.Add(Btn(available == 0 ? T("仅复制项目文件", "Copy project files only")
                        : T("跳过异常会话并复制", "Skip unavailable and copy"), () => dialog.DialogResult = true));
                    DockItem(buttons, Dock.Bottom);
                    panel.Children.Add(new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 10),
                        Text = Path.Combine(service.DshHome, "sessions", SessionEditorService.EncodeWorkspacePath(ws.Path)) +
                            "\n\n" + string.Join("\n", issues) });
                    dialog.Content = Theme.DialogFrame(panel);
                    return dialog.ShowDialog() == true;
                });
            }
            Action<SessionEditWorkspace> startDuplicate = delegate(SessionEditWorkspace ws)
            {
                if (ws == null) return;
                if (!controller.AllowWrite()) return;
                string title;
                string dir;
                if (!AskWorkspaceCopySettings(ws.Title, ws.Path, out title, out dir)) return;
                if (MessageBox.Show(T("把工作区「" + wsName(ws) + "」的整个目录复制到：\n" + dir + "\n\n然后新建工作区「" + title + "」并把 " + ws.SessionCount + " 个会话全部复制过去（新 id，cwd 改为新目录）。\n目录可能很大，继续？", "Copy the whole directory of \"" + wsName(ws) + "\" to:\n" + dir + "\n\nThen create workspace \"" + title + "\" and copy all " + ws.SessionCount + " sessions (new ids, cwd = new folder).\nThe directory can be large. Continue?"), T("复制工作区", "Copy workspace"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在复制工作区…", "Copying workspace…");
                System.Threading.Tasks.Task.Run(delegate
                {
                    SessionEditResult result = null;
                    string error = null;
                    int skipped = 0;
                    try
                    {
                        result = service.DuplicateWorkspace(ws.Id, title, dir, delegate(int done, int total)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate { status.Text = T("正在复制工作区 ", "Copying workspace ") + done + " / " + total + "…"; }));
                        }, (count, issues) => { skipped = issues.Length; return ConfirmPartialCopy(ws, count, issues); });
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception ex) { error = ex.Message; }
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (error != null) { status.Text = T("复制工作区失败。", "Copy workspace failed."); MessageBox.Show(error, T("复制工作区失败", "Copy workspace failed"), MessageBoxButton.OK, MessageBoxImage.Error); return; }
                        if (result == null) { status.Text = T("已取消复制。", "Copy cancelled."); return; }
                        MessageBox.Show(T($"已复制工作区「{title}」，会话 {result.Count} 条，跳过 {skipped} 条。\n新目录：{dir}",
                            $"Copied workspace \"{title}\". {result.Count} sessions copied, {skipped} skipped.\nNew folder: {dir}"), T("复制完成", "Copy complete"));
                        sessionEditWsSourceId = result.NewWorkspaceId;
                        sessionEditWsTargetId = null;
                        refresh();
                        _ = CheckJsonEncoding(dir, true);
                    }));
                });
            };

            Action<SessionEditWorkspace> deleteWorkspace = delegate(SessionEditWorkspace ws)
            {
                if (ws == null) return;
                if (!controller.AllowWrite()) return;
                if (MessageBox.Show(T("删除工作区「" + wsName(ws) + "」及它的 " + ws.SessionCount + " 个会话？\n\n会话目录会移入备份目录（可以找回），工作区记录和它的会话列表会被删掉。", "Delete workspace \"" + wsName(ws) + "\" and its " + ws.SessionCount + " sessions?\n\nSession folders move to the backup folder (recoverable); the workspace record and its session list are removed."), T("删除工作区", "Delete workspace"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在删除工作区…", "Deleting workspace…");
                System.Threading.Tasks.Task.Run(delegate
                {
                    int count = 0;
                    string error = null;
                    try
                    {
                        count = service.DeleteWorkspace(ws.Id, delegate(int done, int total)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate { status.Text = T("正在删除 ", "Deleting ") + done + " / " + total + "…"; }));
                        });
                    }
                    catch (Exception ex) { error = ex.Message; }
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (error != null) { status.Text = T("删除工作区失败。", "Delete workspace failed."); MessageBox.Show(error, T("删除工作区失败", "Delete workspace failed"), MessageBoxButton.OK, MessageBoxImage.Error); return; }
                        MessageBox.Show(T("工作区已删除，连同 " + count + " 个会话（会话已移入备份）。", "Workspace deleted with " + count + " sessions (moved to the backup folder)."), T("删除完成", "Delete complete"));
                        if (sessionEditWsSourceId == ws.Id) sessionEditWsSourceId = null;
                        if (sessionEditWsTargetId == ws.Id) sessionEditWsTargetId = null;
                        refresh();
                    }));
                });
            };

            merge.Click += delegate
            {
                SessionEditWorkspace from = find(sessionEditWsSourceId);
                SessionEditWorkspace to = find(sessionEditWsTargetId);
                if (from == null || to == null) { MessageBox.Show(T("先选源工作区和目标工作区（点卡片；或把一个卡片拖到另一个上）。", "Pick a source and target workspace (click a card, or drag one card onto another).")); return; }
                if (from.Id == to.Id) { MessageBox.Show(T("源和目标不能是同一个工作区。", "Source and target must differ.")); return; }
                if (!controller.AllowWrite()) return;
                if (MessageBox.Show(T("合并工作区「" + wsName(from) + "」到「" + wsName(to) + "」？\n\n源工作区的 " + from.SessionCount + " 个会话会全部移到目标工作区，然后删除源工作区（源工作区记录会被删掉）。", "Merge workspace \"" + wsName(from) + "\" into \"" + wsName(to) + "\"?\n\nAll " + from.SessionCount + " sessions move to the target, then the source workspace record is removed."), T("合并工作区", "Merge workspace"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在合并工作区…", "Merging workspace…");
                System.Threading.Tasks.Task.Run(delegate
                {
                    int count = 0;
                    string error = null;
                    try
                    {
                        count = service.MergeWorkspace(from.Id, to.Id, delegate(int done, int total)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate { status.Text = T("正在合并 ", "Merging ") + done + " / " + total + "…"; }));
                        });
                    }
                    catch (Exception ex) { error = ex.Message; }
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (error != null) { MessageBox.Show(error, T("合并失败", "Merge failed"), MessageBoxButton.OK, MessageBoxImage.Error); status.Text = T("合并失败。", "Merge failed."); return; }
                        MessageBox.Show(T("已合并 " + count + " 个会话，「" + wsName(from) + "」已删除。", "Merged " + count + " sessions; \"" + wsName(from) + "\" removed."), T("合并完成", "Merge complete"));
                        sessionEditWsSourceId = to.Id;
                        sessionEditWsTargetId = null;
                        refresh();
                    }));
                });
            };

            copySessions.Click += delegate
            {
                SessionEditWorkspace from = find(sessionEditWsSourceId);
                SessionEditWorkspace to = find(sessionEditWsTargetId);
                if (from == null || to == null) { MessageBox.Show(T("先选源工作区和目标工作区（点卡片；或把一个卡片拖到另一个上）。", "Pick a source and target workspace (click a card, or drag one card onto another).")); return; }
                if (from.Id == to.Id) { MessageBox.Show(T("源和目标不能是同一个工作区。", "Source and target must differ.")); return; }
                if (!controller.AllowWrite()) return;
                if (MessageBox.Show(T("把工作区「" + wsName(from) + "」的全部 " + from.SessionCount + " 个会话复制到「" + wsName(to) + "」？\n每个会话生成新的 id，源工作区保留。", "Copy all " + from.SessionCount + " sessions of \"" + wsName(from) + "\" into \"" + wsName(to) + "\"?\nEach gets a new id; the source workspace is kept."), T("复制会话", "Copy sessions"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                setBusy(true);
                status.Text = T("正在复制会话…", "Copying sessions…");
                System.Threading.Tasks.Task.Run(delegate
                {
                    int count = 0, skipped = 0;
                    string error = null;
                    try
                    {
                        count = service.CopyWorkspace(from.Id, to.Id, delegate(int done, int total)
                        {
                            Application.Current.Dispatcher.BeginInvoke(new Action(delegate { status.Text = T("正在复制 ", "Copying ") + done + " / " + total + "…"; }));
                        }, (available, issues) => { skipped = issues.Length; return ConfirmPartialCopy(from, available, issues); });
                    }
                    catch (OperationCanceledException) { count = -1; }
                    catch (Exception ex) { error = ex.Message; }
                    Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        setBusy(false);
                        if (error != null) { MessageBox.Show(error, T("复制失败", "Copy failed"), MessageBoxButton.OK, MessageBoxImage.Error); status.Text = T("复制会话失败。", "Copy sessions failed."); return; }
                        if (count < 0) { status.Text = T("已取消复制。", "Copy cancelled."); return; }
                        MessageBox.Show(T($"已复制 {count} 条会话到「{wsName(to)}」，跳过 {skipped} 条。",
                            $"Copied {count} sessions to \"{wsName(to)}\", skipped {skipped}."), T("复制完成", "Copy complete"));
                        refresh();
                    }));
                });
            };

            deleteWs.Click += delegate { deleteWorkspace(find(sessionEditWsSourceId)); };
            duplicate.Click += delegate { startDuplicate(find(sessionEditWsSourceId)); };

            Action updateCards = updateSelectedText;
            string draggingWorkspace = null;
            DragPreview workspacePreview = null;
            cards.AllowDrop = true;
            var browser = new WorkspaceBrowser(body, cards, service);
            foreach (SessionEditWorkspace ws in workspaces)
            {
                SessionEditWorkspace cardWs = ws;
                bool isSource = ws.Id == sessionEditWsSourceId;
                bool isTarget = ws.Id == sessionEditWsTargetId;
                Border card = new Border
                {
                    Width = 230,
                    Height = 94,
                    Margin = new Thickness(0, 0, 10, 10),
                    Padding = new Thickness(10, 8, 10, 8),
                    BorderBrush = Line,
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(4),
                    Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                    AllowDrop = true,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                void UpdateCardAppearance()
                {
                    bool selected = cardWs.Id == sessionEditWsSourceId || cardWs.Id == sessionEditWsTargetId;
                    card.SetResourceReference(Border.BorderBrushProperty,
                        selected || card.IsMouseOver || card.IsKeyboardFocusWithin ? "AccentInkBrush" : "LineBrush");
                    card.SetResourceReference(Border.BackgroundProperty, selected ? "RowSelection" : "SurfaceBrush");
                }
                card.MouseEnter += (_, _) => UpdateCardAppearance();
                card.MouseLeave += (_, _) => UpdateCardAppearance();
                card.IsKeyboardFocusWithinChanged += (_, _) => UpdateCardAppearance();
                UpdateCardAppearance();
                StackPanel content = new StackPanel();
                content.Children.Add(new TextBlock
                {
                    Text = (isSource ? "【源】" : "") + (isTarget ? "【目标】" : "") + (string.IsNullOrEmpty(ws.Title) ? "（无标题）" : ws.Title),
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                content.Children.Add(new TextBlock
                {
                    Text = ws.SessionCount + T(" 个会话 · ", " sessions · ") + ws.Path,
                    FontSize = 10,
                    Foreground = Muted,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(0, 3, 0, 0)
                });
                card.Focusable = true;
                updateCards += () =>
                {
                    bool source = cardWs.Id == sessionEditWsSourceId;
                    bool target = cardWs.Id == sessionEditWsTargetId;
                    UpdateCardAppearance();
                    ((TextBlock)content.Children[0]).Text = (source ? T("【源】", "[Source] ") : target ? T("【目标】", "[Target] ") : "")
                        + (string.IsNullOrEmpty(cardWs.Title) ? T("（无标题）", "(Untitled)") : cardWs.Title);
                };
                card.ToolTip = ws.Path;
                var pathLabel = (TextBlock)content.Children[1];
                if (string.IsNullOrWhiteSpace(ws.Path))
                    pathLabel.Text = T("未配置目录", "No directory configured");
                card.Child = content;

                Point dragStart = new Point(0, 0);
                bool mouseDown = false;
                bool dragStarted = false;
                card.MouseLeftButtonDown += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e)
                {
                    card.Focus();
                    if (e.ClickCount == 2 && cardWs.Id == sessionEditWsSourceId)
                    {
                        mouseDown = false;
                        e.Handled = true;
                        rename(cardWs);
                        return;
                    }
                    dragStart = e.GetPosition(card); mouseDown = card.CaptureMouse(); dragStarted = false;
                    e.Handled = mouseDown;
                };
                card.MouseMove += delegate(object sender, System.Windows.Input.MouseEventArgs e)
                {
                    if (!mouseDown || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
                    Point now = e.GetPosition(card);
                    if (Math.Abs(now.X - dragStart.X) < 6 && Math.Abs(now.Y - dragStart.Y) < 6) return;
                    mouseDown = false;
                    dragStarted = true;
                    card.ReleaseMouseCapture();
                    draggingWorkspace = cardWs.Id;
                    workspacePreview = DragPreview.Create(card);
                    void Drag() => DragDrop.DoDragDrop(card, new DataObject("DSHToolbox.Workspace", cardWs.Id), DragDropEffects.Move);
                    try { if (workspacePreview != null) workspacePreview.Run(Drag, card); else Drag(); }
                    finally { draggingWorkspace = null; workspacePreview = null; }
                };
                card.MouseLeftButtonUp += delegate(object sender, System.Windows.Input.MouseButtonEventArgs e)
                {
                    if (dragStarted) { dragStarted = false; return; }
                    if (!mouseDown) return;
                    mouseDown = false;
                    card.ReleaseMouseCapture();
                    e.Handled = true;
                    if (!new Rect(card.RenderSize).Contains(e.GetPosition(card))) return;
                    sessionEditWsSourceId = cardWs.Id;
                    if (sessionEditWsTargetId == cardWs.Id) sessionEditWsTargetId = null;
                    updateCards();
                };
                card.LostMouseCapture += (_, _) => mouseDown = false;
                bool CanDrop(DragEventArgs e) => draggingWorkspace != null && draggingWorkspace != cardWs.Id
                    && Equals(e.Data.GetData("DSHToolbox.Workspace"), draggingWorkspace);
                card.DragOver += (_, e) =>
                {
                    e.Effects = CanDrop(e) ? DragDropEffects.Move : DragDropEffects.None;
                    if (e.Effects == DragDropEffects.Move) workspacePreview?.Highlight(card);
                    e.Handled = true;
                };
                card.Drop += (_, e) =>
                {
                    if (!CanDrop(e)) return;
                    sessionEditWsSourceId = draggingWorkspace;
                    sessionEditWsTargetId = cardWs.Id;
                    e.Handled = true;
                    updateCards();
                };

                ContextMenu menu = new ContextMenu();
                MenuItem miSource = new MenuItem { Header = T("设为源工作区", "Set as source") };
                miSource.Click += delegate { sessionEditWsSourceId = cardWs.Id; if (sessionEditWsTargetId == cardWs.Id) sessionEditWsTargetId = null; updateCards(); };
                MenuItem miTarget = new MenuItem { Header = T("设为目标工作区", "Set as target") };
                miTarget.Click += delegate { sessionEditWsTargetId = cardWs.Id; if (sessionEditWsSourceId == cardWs.Id) sessionEditWsSourceId = null; updateCards(); };
                MenuItem miDuplicate = new MenuItem { Header = T("复制工作区…", "Copy workspace…") };
                miDuplicate.Click += delegate { startDuplicate(cardWs); };
                MenuItem miDelete = new MenuItem { Header = T("删除工作区", "Delete workspace") };
                miDelete.Click += delegate { deleteWorkspace(cardWs); };
                var miRename = new MenuItem { Header = T("重命名…", "Rename…"), InputGestureText = "F2" };
                miRename.Click += delegate { rename(cardWs); };
                menu.Items.Add(miRename);
                var jsonCheck = new MenuItem { Header = T("检查 JSON 编码…", "Check JSON encoding…") };
                jsonCheck.Click += async delegate { await CheckJsonEncoding(cardWs.Path, false); };
                menu.Items.Add(jsonCheck);
                var relink = new MenuItem { Header = T("重新关联目录…", "Relink directory…") };
                relink.Click += async delegate
                {
                    if (ManifestStore.DshProcessCount() > 0) { MessageBox.Show(T("请先退出 DSH。", "Close DSH first.")); return; }
                    var picker = new Microsoft.Win32.OpenFolderDialog();
                    if (picker.ShowDialog() != true) return;
                    string folder = picker.FolderName;
                    if (MessageBox.Show(cardWs.Path + "\n→ " + folder + "\n\n" + cardWs.SessionCount +
                        T(" 个会话将复制到新路径对应的存储位置。保留原会话，不移动项目文件。继续？",
                          " sessions will be copied to the new session store. Originals and project files stay in place. Continue?"),
                        relink.Header.ToString(), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    setBusy(true);
                    cards.IsEnabled = false;
                    status.Text = T("正在重新关联…", "Relinking…");
                    try
                    {
                        string backup = await Task.Run(() => service.RelinkWorkspace(cardWs, folder));
                        MessageBox.Show(T("已重新关联。索引备份位于\n", "Relinked. Index backup at\n") + backup);
                        refresh();
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message, relink.Header.ToString()); }
                    finally { cards.IsEnabled = true; setBusy(false); status.Text = ""; }
                };
                menu.Items.Add(relink);
                var migrate = new MenuItem { Header = T("迁移项目文件与会话…", "Move project and sessions…") };
                migrate.Click += async delegate
                {
                    if (!Directory.Exists(cardWs.Path)) { MessageBox.Show(T("目录不可访问，请用重新关联。", "Folder unavailable. Use Relink instead.")); return; }
                    var picker = new Microsoft.Win32.OpenFolderDialog { Title = T("选择新的父目录", "Choose a new parent folder") };
                    if (picker.ShowDialog() != true) return;
                    string parent = picker.FolderName;
                    string target = Path.Combine(parent, Path.GetFileName(Path.TrimEndingDirectorySeparator(cardWs.Path)));
                    if (MessageBox.Show(cardWs.Path + "\n→ " + target + "\n\n" + cardWs.SessionCount +
                        T(" 个会话。请先关闭项目和 DSH。原目录将移到新位置，跨盘时保留原文件副本。继续？",
                        " sessions. Close the project and DSH first. The project folder will move. Cross-drive moves retain a copy. Continue?"),
                        migrate.Header.ToString(), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    using var cancelMove = new CancellationTokenSource();
                    var stop = Btn(T("取消复制", "Cancel copy"), cancelMove.Cancel);
                    actions.Children.Add(stop);
                    cards.IsEnabled = false;
                    setBusy(true);
                    status.Text = T("迁移并校验中…", "Moving and verifying…");
                    try
                    {
                        var result = await Task.Run(() => service.MigrateWorkspace(cardWs, parent, cancelMove.Token));
                        MessageBox.Show(T("迁移完成。索引备份位于\n", "Moved. Index backup at\n") + result.Backup +
                            (result.Archive == null ? "" : T("\n原项目副本\n", "\nOriginal project copy\n") + result.Archive));
                        refresh();
                    }
                    catch (OperationCanceledException) { MessageBox.Show(T("已取消迁移。", "Move cancelled.")); }
                    catch (Exception ex) { MessageBox.Show(ex.Message, migrate.Header.ToString()); }
                    finally { actions.Children.Remove(stop); cards.IsEnabled = true; setBusy(false); status.Text = ""; }
                };
                menu.Items.Add(migrate);
                menu.Items.Add(miSource);
                menu.Items.Add(miTarget);
                menu.Items.Add(new Separator());
                menu.Items.Add(miDuplicate);
                menu.Items.Add(miDelete);
                card.ContextMenu = menu;
                card.Focusable = true;
                card.KeyDown += (_, e) =>
                {
                    if (e.IsRepeat) return;
                    if (e.Key == System.Windows.Input.Key.F2) { e.Handled = true; rename(cardWs); }
                    if (e.Key == System.Windows.Input.Key.Delete) { e.Handled = true; deleteWorkspace(cardWs); }
                };
                browser.Register(cardWs, card, content, menu, pathLabel);
            }
            browser.Start();

            return Card(body);
        }

        private static bool AskWorkspaceCopySettings(string sourceTitle, string sourcePath, out string newTitle, out string newDir)
        {
            string path = (sourcePath ?? "").TrimEnd('\\', '/');
            string leaf = Path.GetFileName(path);
            string parent = Path.GetDirectoryName(path);
            string defaultTitle = string.IsNullOrEmpty(sourceTitle) ? leaf : sourceTitle;
            string defaultDir = Path.Combine(string.IsNullOrEmpty(parent) ? path : parent, leaf + " 副本");
            newTitle = defaultTitle + " 副本";
            newDir = defaultDir;
            string titleValue = newTitle;
            string dirValue = newDir;

            Window dialog = new Window
            {
                Title = T("复制工作区", "Copy workspace"),
                Width = 560,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                Background = (Brush)Application.Current.FindResource("SurfaceBrush"),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI")
            };
            Theme.StyleDialog(dialog);
            if (Application.Current != null && Application.Current.MainWindow != null)
                dialog.Owner = Application.Current.MainWindow;

            StackPanel panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new TextBlock
            {
                Text = T("把原目录整个复制到新目录，再新建一条工作区记录（新路径）并复制全部会话。", "Copy the whole original folder to a new folder, create a new workspace record (new path) and copy all sessions."),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Muted,
                Margin = new Thickness(0, 0, 0, 10)
            });
            panel.Children.Add(new TextBlock { Text = T("新工作区名称", "New workspace name"), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 0, 0, 2) });
            TextBox titleBox = new TextBox { Text = defaultTitle + " 副本", Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 0, 6, 0) };
            panel.Children.Add(titleBox);
            panel.Children.Add(new TextBlock { Text = T("新目录", "New folder"), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 8, 0, 2) });
            Grid dirRow = new Grid();
            dirRow.ColumnDefinitions.Add(new ColumnDefinition());
            dirRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBox dirBox = new TextBox { Text = defaultDir, Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 0, 6, 0) };
            Grid.SetColumn(dirBox, 0);
            dirRow.Children.Add(dirBox);
            Button browse = new Button { Content = T("浏览…", "Browse…"), Height = 30, MinWidth = 72, Margin = new Thickness(6, 0, 0, 0) };
            Grid.SetColumn(browse, 1);
            dirRow.Children.Add(browse);
            panel.Children.Add(dirRow);
            browse.Click += delegate
            {
                System.Windows.Forms.FolderBrowserDialog picker = new System.Windows.Forms.FolderBrowserDialog();
                picker.Description = T("选择父目录（会在里面创建新目录）", "Pick a parent folder (a new folder is created inside)");
                try { picker.SelectedPath = Path.GetDirectoryName(dirBox.Text); } catch { }
                if (picker.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    string leafName = Path.GetFileName((dirBox.Text ?? "").TrimEnd('\\', '/'));
                    if (string.IsNullOrEmpty(leafName)) leafName = leaf + " 副本";
                    dirBox.Text = Path.Combine(picker.SelectedPath, leafName);
                }
            };
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            Button ok = new Button { Content = T("复制", "Copy"), Width = 84, Height = 30, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            Button cancel = new Button { Content = T("取消", "Cancel"), Width = 84, Height = 30, IsCancel = true };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);
            ok.Click += delegate
            {
                string t = (titleBox.Text ?? "").Trim();
                string d = (dirBox.Text ?? "").Trim();
                if (t.Length == 0) { MessageBox.Show(dialog, T("请输入新工作区名称。", "Enter the new workspace name.")); return; }
                if (d.Length == 0) { MessageBox.Show(dialog, T("请输入新目录。", "Enter the new folder.")); return; }
                try { d = Path.GetFullPath(d); } catch (Exception error) { MessageBox.Show(dialog, error.Message); return; }
                titleValue = t;
                dirValue = d;
                dialog.DialogResult = true;
            };
            dialog.Content = panel;
            bool acknowledged = dialog.ShowDialog() == true;
            if (acknowledged) { newTitle = titleValue; newDir = dirValue; }
            return acknowledged;
        }

        private static FrameworkElement ReinstallPage(MainForm controller, Action refresh)
        {
            DshEnvironment.Refresh();
            StackPanel page = Page();
            StackPanel current = new StackPanel();
            current.Children.Add(Heading(T("当前安装", "Current install")));
            current.Children.Add(new TextBlock { Text = T("版本: ", "Version: ") + (DshEnvironment.InstalledVersion ?? T("未找到", "not found")), Foreground = Ink, Margin = new Thickness(0, 2, 0, 0) });
            current.Children.Add(new TextBlock { Text = L.T(DshEnvironment.StateText) + "  ·  " + DshEnvironment.SupportedLabel, Foreground = DshEnvironment.State == DshVersionState.Matched ? Success : Danger, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 0) });
            current.Children.Add(Hint(DshEnvironment.ReinstallAllowed ? T("版本匹配，可以打开安装包覆盖安装。个人 profile 不会被删除。", "Version matches; the installer may be opened. Personal profile is not removed.") : T("当前 DSH 版本不在验证范围内，重装入口已禁用，避免装错版本。", "Current DSH version is outside the verified range; reinstall is disabled to avoid the wrong version.")));
            page.Children.Add(Card(current));

            StackPanel action = new StackPanel();
            action.Children.Add(Heading(T("打开安装包覆盖安装", "Open installer to reinstall")));
            action.Children.Add(Hint(T("不会自动卸载；安装器可能要求管理员权限。", "Nothing is uninstalled automatically; the installer may require administrator rights.")));
            string found = DshEnvironment.FindInstaller();
            action.Children.Add(new TextBlock { Text = T("自动查找: ", "Auto-detect: ") + (found ?? T("未找到", "not found")), Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
            Button open = Btn(found == null ? T("选择安装包…", "Select installer…") : T("打开安装包", "Open installer"), delegate
            {
                if (!DshEnvironment.ReinstallAllowed) { MessageBox.Show(T("版本不匹配，重装入口已禁用。", "Version mismatch; reinstall is disabled.")); return; }
                string installer = DshEnvironment.FindInstaller();
                if (string.IsNullOrEmpty(installer))
                {
                    Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Installer (*.exe)|*.exe|All files (*.*)|*.*", CheckFileExists = true };
                    if (dialog.ShowDialog() != true) return;
                    installer = dialog.FileName;
                }
                if (!DshEnvironment.LooksLikeInstaller(installer)) { MessageBox.Show(T("这个文件看起来不是 DSH 安装包。", "This file does not look like a DSH installer.")); return; }
                if (ManifestStore.DshProcessCount() > 0 && MessageBox.Show(T("DSH 正在运行。安装器通常要求先退出 DSH。仍要打开吗？", "DSH is running. The installer usually requires it to be closed. Open anyway?"), T("DSH 正在运行", "DSH is running"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                try { Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true }); }
                catch (Exception error) { MessageBox.Show(error.Message); }
            }, true);
            open.IsEnabled = DshEnvironment.ReinstallAllowed;
            buttons.Children.Add(open);
            buttons.Children.Add(Btn(T("重新检测版本", "Check version again"), delegate { DshEnvironment.Refresh(); refresh(); }));
            buttons.Children.Add(Btn(T("打开安装目录", "Open install folder"), delegate { try { string exe = ManifestStore.FindDshExecutable(); if (!string.IsNullOrEmpty(exe)) Process.Start(new ProcessStartInfo(Path.GetDirectoryName(exe)) { UseShellExecute = true }); } catch { } }));
            action.Children.Add(buttons);
            page.Children.Add(Card(action));
            return page;
        }
        private static FrameworkElement AboutPage()
        {
            StackPanel page = Page();
            StackPanel hero = new StackPanel();
            hero.Children.Add(Heading(T("DSH 工具箱 ", "DSH Toolbox ") + Program.DisplayVersion, 22));
            hero.Children.Add(Hint(T("便携版 · 独立运行", "Portable · Standalone")));
            page.Children.Add(Card(hero));

            StackPanel info = new StackPanel();
            info.Children.Add(new TextBlock { Text = "EXE: " + (Environment.ProcessPath ?? ""), Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 11 });
            info.Children.Add(new TextBlock { Text = "profile: " + (ManifestStore.ResolveProfile(null) ?? T("未找到", "not found")), Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
            info.Children.Add(new TextBlock { Text = T("DSH: ", "DSH: ") + (DshEnvironment.InstalledVersion ?? T("未找到", "not found")) + T("（验证 ", " (verified ") + DshEnvironment.SupportedLabel + "）", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0) });
            info.Children.Add(new TextBlock { Text = T("受保护插件（不能禁用）:", "Protected plugins (cannot be disabled):"), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 8, 0, 0) });
            info.Children.Add(new TextBlock { Text = string.Join(", ", ManifestStore.ProtectedNames), FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            page.Children.Add(Card(info));

            StackPanel links = new StackPanel();
            links.Children.Add(Heading(T("链接与许可", "Links and licenses"), 13));
            links.Children.Add(Link("项目 / Project", "https://github.com/745403lkh/dsh-toolbox"));
            links.Children.Add(Link("作者 / Author", "https://github.com/745403lkh"));
            links.Children.Add(Link("MIT License", "https://github.com/745403lkh/dsh-toolbox/blob/main/LICENSE"));
            links.Children.Add(Hint(T("本项目以 MIT 许可证开源。界面基于 WPF 与 .NET 构建；WPF 和 .NET 由 Microsoft 以 MIT 许可证提供，本项目与 Microsoft 无隶属或官方背书关系。自包含发布包含 .NET 运行时，请保留 LICENSE-MIT.txt、dotnet-LICENSE.txt 与 dotnet-ThirdPartyNotices.txt。", "This project is MIT-licensed. The shell is built with WPF and .NET; WPF and .NET are provided by Microsoft under MIT. This project is not affiliated with or endorsed by Microsoft. Self-contained builds include the .NET runtime; keep LICENSE-MIT.txt, dotnet-LICENSE.txt and dotnet-ThirdPartyNotices.txt.")));
            page.Children.Add(Card(links));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static TextBlock Link(string label, string url)
        {
            TextBlock block = new TextBlock { FontSize = 11, Margin = new Thickness(0, 2, 0, 2) };
            Hyperlink link = new Hyperlink(new Run(label + ": " + url)) { NavigateUri = new Uri(url) };
            link.RequestNavigate += delegate { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
            block.Inlines.Add(link);
            return block;
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }

        // ---- plugin update checks (npm registry) ------------------------------

        private sealed class PluginUpdateState
        {
            public bool Checked;
            public string LatestVersion;
            public bool Updatable;
            public bool? Compatible;   // true / false; null = no engines.dsh declared
            public string Range;
            public string Error;
        }

        private static readonly Dictionary<string, PluginUpdateState> PluginUpdates = new Dictionary<string, PluginUpdateState>(StringComparer.OrdinalIgnoreCase);
        private static readonly System.Net.Http.HttpClient NpmHttp = CreateNpmHttpClient();
        private static bool updateChecking;
        private static Panel pluginProgressPanel;
        private static ProgressBar pluginProgressBar;
        private static TextBlock pluginProgressText;

        private static void SetPluginProgress(bool visible, int total = 0, int done = 0, string text = "")
        {
            try
            {
                if (pluginProgressPanel == null) return;
                pluginProgressPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (!visible) return;
                pluginProgressBar.Maximum = Math.Max(1, total);
                pluginProgressBar.Value = Math.Max(0, Math.Min(pluginProgressBar.Maximum, done));
                pluginProgressText.Text = text ?? "";
            }
            catch { }
        }

        private static System.Net.Http.HttpClient CreateNpmHttpClient()
        {
            var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            try { client.DefaultRequestHeaders.UserAgent.ParseAdd("dsh-toolbox/1.5.5"); } catch { }
            return client;
        }

        private static bool IsNpmUpdatable(BundleInfo bundle)
        {
            if (bundle == null || bundle.Self || bundle.Builtin || bundle.Official) return false;
            string spec = bundle.DependencySpec ?? "";
            if (!System.Text.RegularExpressions.Regex.IsMatch(bundle.Name ?? "", @"\A(?:@[a-z0-9][a-z0-9._-]*/)?[a-z0-9][a-z0-9._-]*\z")) return false;
            return System.Text.RegularExpressions.Regex.IsMatch(spec, @"\A(?:latest|\*|[~^]?\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)\z");
        }

        private static async Task<PluginUpdateState> CheckPluginUpdateAsync(BundleInfo bundle)
        {
            PluginUpdateState state = new PluginUpdateState { Checked = true };
            try
            {
                string url = "https://registry.npmjs.org/" + Uri.EscapeDataString(bundle.Name ?? "");
                string json;
                using (var response = await NpmHttp.GetAsync(url))
                {
                    if (!response.IsSuccessStatusCode) { state.Error = "HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture); return state; }
                    json = await response.Content.ReadAsStringAsync();
                }
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    JsonElement root = doc.RootElement;
                    JsonElement latest;
                    if (!root.TryGetProperty("dist-tags", out JsonElement tags) || !tags.TryGetProperty("latest", out latest) || latest.ValueKind != JsonValueKind.String)
                    { state.Error = "no latest tag"; return state; }
                    state.LatestVersion = latest.GetString();
                    state.Updatable = CompareSemver(state.LatestVersion, bundle.Version ?? "") > 0;
                    if (root.TryGetProperty("versions", out JsonElement versions) && versions.ValueKind == JsonValueKind.Object &&
                        versions.TryGetProperty(state.LatestVersion, out JsonElement versionDoc) && versionDoc.ValueKind == JsonValueKind.Object)
                    {
                        state.Range = DshRequirementText(versionDoc);
                        state.Compatible = DshCompatible(versionDoc, DshEnvironment.InstalledVersion ?? "");
                    }
                }
            }
            catch (Exception error) { state.Error = error.Message; }
            return state;
        }

        /// <summary>
        /// DSH's own compatibility rule: an own engines.dsh decides alone; otherwise every
        /// @deepseek-ai/dsh* peerDependency must match the runtime, prereleases included.
        /// </summary>
        private static bool? DshCompatible(JsonElement versionDoc, string runtime)
        {
            if (string.IsNullOrEmpty(runtime)) return null;
            if (versionDoc.TryGetProperty("engines", out JsonElement engines) && engines.ValueKind == JsonValueKind.Object &&
                engines.TryGetProperty("dsh", out JsonElement dsh) && dsh.ValueKind == JsonValueKind.String)
                return SemverSatisfies(dsh.GetString(), runtime);
            if (!versionDoc.TryGetProperty("peerDependencies", out JsonElement peers) || peers.ValueKind != JsonValueKind.Object) return true;
            foreach (JsonProperty prop in peers.EnumerateObject())
            {
                if (prop.Name != "@deepseek-ai/dsh" && !prop.Name.StartsWith("@deepseek-ai/dsh-", StringComparison.Ordinal)) continue;
                if (prop.Value.ValueKind != JsonValueKind.String) return false;
                string range = prop.Value.GetString();
                if (range == "workspace:^" || range == "workspace:~" || range == "workspace:*") continue;
                bool? ok = SemverSatisfies(range, runtime);
                if (ok != true) return false;
            }
            return true;
        }

        private static string DshRequirementText(JsonElement versionDoc)
        {
            if (versionDoc.TryGetProperty("engines", out JsonElement engines) && engines.ValueKind == JsonValueKind.Object &&
                engines.TryGetProperty("dsh", out JsonElement dsh) && dsh.ValueKind == JsonValueKind.String)
                return "engines.dsh " + dsh.GetString();
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            if (versionDoc.TryGetProperty("peerDependencies", out JsonElement peers) && peers.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty prop in peers.EnumerateObject())
                {
                    if (prop.Name != "@deepseek-ai/dsh" && !prop.Name.StartsWith("@deepseek-ai/dsh-", StringComparison.Ordinal)) continue;
                    if (builder.Length > 0) builder.Append("; ");
                    builder.Append(prop.Name).Append(' ').Append(prop.Value.ToString());
                }
            }
            return builder.ToString();
        }

        private static async Task CheckSelectedUpdate(MainForm controller, DataGrid grid, Action refresh)
        {
            List<PluginRow> rows = SelectedRows(grid);
            if (rows.Count == 0) { MessageBox.Show(T("请先选择插件。", "Select a plugin first.")); return; }
            BundleInfo bundle = rows[0].Bundle;
            if (!IsNpmUpdatable(bundle)) { MessageBox.Show(T("这个插件不是 npm registry 安装的，无法检查更新。", "This plugin was not installed from npm registry.")); return; }
            SetPluginProgress(true, 0, 0, T("正在检查更新…", "Checking update…"));
            PluginUpdateState state = await CheckPluginUpdateAsync(bundle);
            SetPluginProgress(false);
            PluginUpdates[bundle.Name] = state;
            refresh();
            if (!string.IsNullOrEmpty(state.Error)) MessageBox.Show(T("检查更新失败：", "Update check failed: ") + state.Error);
        }

        private static async Task CheckAllUpdates(MainForm controller, DataGrid grid, Action refresh)
        {
            if (updateChecking) return;
            updateChecking = true;
            try
            {
                ProfileSnapshot snapshot = controller.Snapshot;
                List<BundleInfo> targets = new List<BundleInfo>();
                if (snapshot != null && snapshot.Bundles != null)
                    foreach (BundleInfo bundle in snapshot.Bundles) if (IsNpmUpdatable(bundle)) targets.Add(bundle);
                if (targets.Count == 0) { MessageBox.Show(T("没有可从 npm 检查更新的插件。", "No npm-managed plugins to check.")); return; }
                Task<PluginUpdateState>[] tasks = targets.Select(bundle => CheckPluginUpdateAsync(bundle)).ToArray();
                PluginUpdateState[] results = new PluginUpdateState[targets.Count];
                List<Task<PluginUpdateState>> pendingTasks = new List<Task<PluginUpdateState>>(tasks);
                SetPluginProgress(true, targets.Count, 0, T("正在检查更新 ", "Checking updates ") + "0/" + targets.Count);
                int finishedCount = 0;
                while (pendingTasks.Count > 0)
                {
                    Task<PluginUpdateState> finishedTask = await Task.WhenAny(pendingTasks);
                    pendingTasks.Remove(finishedTask);
                    int index = Array.IndexOf(tasks, finishedTask);
                    PluginUpdateState completed = await finishedTask;
                    if (index >= 0) { results[index] = completed; PluginUpdates[targets[index].Name] = completed; }
                    finishedCount++;
                    SetPluginProgress(true, targets.Count, finishedCount, T("正在检查更新 ", "Checking updates ") + finishedCount + "/" + targets.Count);
                }
                SetPluginProgress(false);
                refresh();
                int updates = 0, mismatch = 0, errors = 0;
                foreach (PluginUpdateState state in results)
                {
                    if (!string.IsNullOrEmpty(state.Error)) { errors++; continue; }
                    if (!state.Updatable) continue;
                    updates++;
                    if (state.Compatible == false) mismatch++;
                }
                MessageBox.Show(T("检查完成：" + targets.Count + " 个插件，可更新 " + updates + " 个" +
                        (mismatch > 0 ? "（其中 " + mismatch + " 个更新后不匹配）" : "") + (errors > 0 ? "，" + errors + " 个检查失败" : "") + "。",
                        "Check done: " + targets.Count + " plugin(s), " + updates + " updatable" +
                        (mismatch > 0 ? " (" + mismatch + " incompatible after update)" : "") + (errors > 0 ? ", " + errors + " failed" : "") + "."),
                    T("检查更新", "Check updates"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception error) { MessageBox.Show(error.Message); }
            finally { SetPluginProgress(false); updateChecking = false; }
        }

        private static async Task UpdateAllCompatible(MainForm controller, DataGrid grid, Action refresh)
        {
            if (controller.Snapshot == null || controller.Snapshot.Bundles == null) return;
            List<BundleInfo> targets = new List<BundleInfo>();
            List<string> skipped = new List<string>();
            foreach (BundleInfo bundle in controller.Snapshot.Bundles)
            {
                PluginUpdateState state;
                if (!PluginUpdates.TryGetValue(bundle.Name ?? "", out state) || !state.Checked || !state.Updatable || !string.IsNullOrEmpty(state.Error)) continue;
                if (!IsNpmUpdatable(bundle)) continue;
                if (state.Compatible != true) { skipped.Add(bundle.Name); continue; }
                targets.Add(bundle);
            }
            if (targets.Count == 0)
            {
                MessageBox.Show(T("没有可一键更新的插件：只有「可更新且与当前 DSH 匹配」的才会更新。",
                    "Nothing to update: only plugins that are updatable and compatible with this DSH are updated."), T("一键更新", "Update all"));
                return;
            }
            string names = string.Join("\n", targets.Select(bundle => "  " + bundle.Name + " → " + PluginUpdates[bundle.Name].LatestVersion).ToArray());
            if (MessageBox.Show(T("将一键更新 " + targets.Count + " 个与当前 DSH 匹配的插件：\n" + names + "\n\n会先备份 profile 的 package.json；更新后需要重启 DSH。继续吗？",
                    "Update " + targets.Count + " compatible plugin(s):\n" + names + "\n\nA profile package.json backup is made first; restart DSH afterwards. Continue?"),
                T("一键更新", "Update all"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!controller.AllowWrite() || controller.Store == null) return;
            string backup;
            try { backup = controller.Store.BackupManifest("一键更新插件前"); }
            catch (Exception error) { MessageBox.Show(T("备份失败，未执行更新：", "Backup failed, nothing updated: ") + error.Message); return; }
            List<string> done = new List<string>();
            List<string> failed = new List<string>();
            SetPluginProgress(true, targets.Count, 0, T("准备更新…", "Preparing updates…"));
            int progressed = 0;
            foreach (BundleInfo bundle in targets)
            {
                try
                {
                    SetPluginProgress(true, targets.Count, progressed, T("正在更新 ", "Updating ") + bundle.Name + " (" + (progressed + 1) + "/" + targets.Count + ")…");
                    PnpmRunResult result = await RunPnpmAddAsync(controller, bundle.Name, PluginUpdates[bundle.Name].LatestVersion);
                    if (result.ExitCode == 0) { done.Add(bundle.Name); PluginUpdates.Remove(bundle.Name); }
                    else failed.Add(bundle.Name + " (pnpm exit " + result.ExitCode + ")");
                }
                catch (Exception error) { failed.Add(bundle.Name + ": " + error.Message); }
                progressed++;
                SetPluginProgress(true, targets.Count, progressed, T("已更新 ", "Updated ") + progressed + "/" + targets.Count);
            }
            SetPluginProgress(false);
            try { controller.RefreshState(); } catch { }
            refresh();
            MessageBox.Show(T("一键更新完成：成功 " + done.Count + " 个，失败 " + failed.Count + " 个。" +
                    (skipped.Count > 0 ? "\n已跳过不匹配的：" + string.Join("、", skipped.ToArray()) : "") +
                    (failed.Count > 0 ? "\n失败：" + string.Join("；", failed.ToArray()) : "") + "\n\n备份：" + backup,
                    "Update all finished: " + done.Count + " succeeded, " + failed.Count + " failed." +
                    (skipped.Count > 0 ? "\nSkipped incompatible: " + string.Join(", ", skipped.ToArray()) : "") +
                    (failed.Count > 0 ? "\nFailed: " + string.Join("; ", failed.ToArray()) : "") + "\n\nBackup: " + backup),
                T("一键更新", "Update all"), MessageBoxButton.OK, failed.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }

        private sealed class PnpmRunResult
        {
            public int ExitCode;
            public string Output = "";
        }

        private static string FindNodeExe()
        {
            return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
                .Select(dir => dir.Trim().Trim('"')).Where(Path.IsPathFullyQualified)
                .Select(dir => Path.Combine(dir, "node.exe"))
                .FirstOrDefault(path => File.Exists(path));
        }

        /// <summary>DSH's own plugin manager uses pnpm; the bundled copy is the same one it runs.</summary>
        private static string FindPnpmEntry()
        {
            try
            {
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string runtimes = Path.Combine(home, ".dsh", "dsh-runtimes");
                if (Directory.Exists(runtimes))
                {
                    foreach (string dir in Directory.GetDirectories(runtimes))
                    {
                        foreach (string file in new[] { "pnpm.cjs", "pnpm.mjs" })
                        {
                            string candidate = Path.Combine(dir, "dependencies", "pnpm", "bin", file);
                            if (File.Exists(candidate)) return candidate;
                        }
                    }
                }
                string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                foreach (string file in new[] { "pnpm.cjs", "pnpm.mjs" })
                {
                    string candidate = Path.Combine(roaming, "npm", "node_modules", "pnpm", "bin", file);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        private static async Task<PnpmRunResult> RunPnpmAddAsync(MainForm controller, string name, string version)
        {
            string node = FindNodeExe();
            string pnpm = FindPnpmEntry();
            if (node == null) throw new FileNotFoundException("找不到 Node.js。");
            if (pnpm == null) throw new FileNotFoundException("找不到 pnpm（DSH 插件管理器也依赖它）。");
            var info = new ProcessStartInfo(node)
            {
                WorkingDirectory = controller.Store.ProfileDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            info.ArgumentList.Add(pnpm);
            info.ArgumentList.Add("add");
            info.ArgumentList.Add(name + "@" + (string.IsNullOrEmpty(version) ? "latest" : version));
            info.ArgumentList.Add("--save");
            using (var process = Process.Start(info))
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3)))
            {
                Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                Task<string> stderr = process.StandardError.ReadToEndAsync();
                using var registration = timeout.Token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch { } });
                try { await process.WaitForExitAsync(timeout.Token); }
                catch (OperationCanceledException) { throw new TimeoutException("pnpm 更新超时，已终止。"); }
                string output = (await stdout) + "\n" + (await stderr);
                return new PnpmRunResult { ExitCode = process.ExitCode, Output = output ?? "" };
            }
        }

        // ---- semver: compare versions and check engines.dsh -------------------

        private struct SemVer
        {
            public int Major, Minor, Patch;
            public string[] Pre;
            public bool Valid;
        }

        private static SemVer ParseSemver(string text)
        {
            SemVer value = new SemVer { Valid = false, Pre = new string[0] };
            if (string.IsNullOrEmpty(text)) return value;
            string s = text.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);
            string pre = "";
            int dash = s.IndexOf('-');
            if (dash >= 0) { pre = s.Substring(dash + 1); s = s.Substring(0, dash); }
            string[] parts = s.Split('.');
            if (parts.Length < 1 || parts.Length > 3) return value;
            int major, minor = 0, patch = 0;
            if (!int.TryParse(parts[0], out major)) return value;
            if (parts.Length > 1 && !int.TryParse(parts[1], out minor)) return value;
            if (parts.Length > 2 && !int.TryParse(parts[2], out patch)) return value;
            value.Major = major; value.Minor = minor; value.Patch = patch;
            value.Pre = pre.Length == 0 ? new string[0] : pre.Split('.');
            value.Valid = true;
            return value;
        }

        private static int CompareSemver(SemVer a, SemVer b)
        {
            int c = a.Major.CompareTo(b.Major); if (c != 0) return c;
            c = a.Minor.CompareTo(b.Minor); if (c != 0) return c;
            c = a.Patch.CompareTo(b.Patch); if (c != 0) return c;
            bool ap = a.Pre.Length > 0, bp = b.Pre.Length > 0;
            if (!ap && !bp) return 0;
            if (!ap) return 1;
            if (!bp) return -1;
            int n = Math.Min(a.Pre.Length, b.Pre.Length);
            for (int i = 0; i < n; i++)
            {
                int an, bn;
                bool aNum = int.TryParse(a.Pre[i], out an), bNum = int.TryParse(b.Pre[i], out bn);
                if (aNum && bNum) { c = an.CompareTo(bn); if (c != 0) return c; }
                else if (aNum) return -1;
                else if (bNum) return 1;
                else { c = string.CompareOrdinal(a.Pre[i], b.Pre[i]); if (c != 0) return c; }
            }
            return a.Pre.Length.CompareTo(b.Pre.Length);
        }

        private static int CompareSemver(string a, string b)
        {
            SemVer va = ParseSemver(a), vb = ParseSemver(b);
            if (!va.Valid || !vb.Valid) return 0;
            return CompareSemver(va, vb);
        }

        private static SemVer CaretUpper(SemVer value)
        {
            if (value.Major > 0) return new SemVer { Major = value.Major + 1, Pre = new[] { "0" }, Valid = true };
            if (value.Minor > 0) return new SemVer { Major = 0, Minor = value.Minor + 1, Pre = new[] { "0" }, Valid = true };
            return new SemVer { Major = 0, Minor = 0, Patch = value.Patch + 1, Pre = new[] { "0" }, Valid = true };
        }

        private static bool? SemverSatisfies(string range, string version)
        {
            if (string.IsNullOrWhiteSpace(range)) return null;
            SemVer v = ParseSemver(version);
            if (!v.Valid) return null;
            string[] groups = range.Trim().Split(new[] { "||" }, StringSplitOptions.None);
            bool any = false;
            foreach (string group in groups)
            {
                string[] tokens = group.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (tokens.Length == 0) continue;
                any = true;
                bool ok = true;
                foreach (string raw in tokens)
                {
                    string token = raw, op = "";
                    if (token.StartsWith(">=", StringComparison.Ordinal)) { op = ">="; token = token.Substring(2); }
                    else if (token.StartsWith("<=", StringComparison.Ordinal)) { op = "<="; token = token.Substring(2); }
                    else if (token.StartsWith(">", StringComparison.Ordinal)) { op = ">"; token = token.Substring(1); }
                    else if (token.StartsWith("<", StringComparison.Ordinal)) { op = "<"; token = token.Substring(1); }
                    else if (token.StartsWith("^", StringComparison.Ordinal)) { op = "^"; token = token.Substring(1); }
                    else if (token.StartsWith("~", StringComparison.Ordinal)) { op = "~"; token = token.Substring(1); }
                    else if (token.StartsWith("=", StringComparison.Ordinal)) token = token.Substring(1);
                    if (token == "*" || token == "x" || token == "X" || token == "latest" || token.Length == 0) continue;
                    SemVer c = ParseSemver(token);
                    if (!c.Valid) return null;
                    int cmp = CompareSemver(v, c);
                    if (op == ">=") ok &= cmp >= 0;
                    else if (op == "<=") ok &= cmp <= 0;
                    else if (op == ">") ok &= cmp > 0;
                    else if (op == "<") ok &= cmp < 0;
                    else if (op == "^") ok &= cmp >= 0 && CompareSemver(v, CaretUpper(c)) < 0;
                    else if (op == "~") ok &= cmp >= 0 && CompareSemver(v, new SemVer { Major = c.Major, Minor = c.Minor + 1, Pre = new[] { "0" }, Valid = true }) < 0;
                    else ok &= cmp == 0;
                    if (!ok) break;
                }
                // DSH's own compatibility check passes includePrerelease: true.
                if (ok) return true;
            }
            return any ? false : null;
        }
    }
}
