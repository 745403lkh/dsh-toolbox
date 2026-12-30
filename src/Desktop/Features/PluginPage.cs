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
using static WpfShell.PageControls;
using static WpfShell.PluginPackages;

namespace WpfShell
{
    internal sealed class PluginPage
    {
        private class PluginRow
        {
            public Dictionary<string, PluginUpdateState> Updates;
            public BundleInfo Bundle;
            public bool? Compatible;
            public string Status { get { return Bundle.Enabled ? T("启用", "Enabled") : T("禁用", "Disabled"); } }
            public string PackageName => Bundle.Name;
            public string Name { get { return string.IsNullOrEmpty(Bundle.DisplayName) ? Bundle.Name : Bundle.DisplayName; } }
            public string Version { get { return (Bundle.Name == BridgeInstaller.PackageName ? BridgeClient.VersionLabel(Bundle.Version) : Bundle.Version) ?? ""; } }
            public string Notes => (Compatible == false ? T("版本冲突 · ", "Incompatible · ") : "") + PluginNotes(Bundle);
            public string UpdateInfo
            {
                get
                {
                    PluginUpdateState state;
                    if (!Updates.TryGetValue(Bundle.Name ?? "", out state) || !state.Checked) return "";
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

        private static readonly PageStates<PluginPageState> States = new();
        private readonly PluginPageState state;
        private readonly PageLease lease;
        private readonly string approvedProfile;
        private PluginPage(PluginPageState state, PageLease lease, string profile)
        { this.state = state; this.lease = lease; approvedProfile = profile; }
        private string pluginQuery { get => state.Query; set => state.Query = value; }
        private int pluginScope { get => state.Scope; set => state.Scope = value; }
        private string lastPlugin { get => state.Selected; set => state.Selected = value; }
        private Dictionary<string, PluginUpdateState> PluginUpdates => state.Updates;

        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            controller.RefreshState();
            var (state, lease) = States.Begin(controller, controller.Store?.ProfileDir);
            var view = new PluginPage(state, lease, controller.Store?.ProfileDir).Build(controller, refresh);
            view.Unloaded += (_, _) => lease.End();
            return view;
        }

        private FrameworkElement Build(DesktopController controller, Action refresh)
        {
            ProfileSnapshot snapshot = controller.Snapshot;
            List<PluginRow> all = new List<PluginRow>();
            if (snapshot != null && snapshot.Bundles != null)
            {
                foreach (BundleInfo bundle in snapshot.Bundles)
                {
                    var row = new PluginRow { Bundle = bundle, Updates = PluginUpdates };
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
            Option(T("更新选中插件", "Update selected"), async delegate { await UpdateSelected(controller, grid, refresh); });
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
                    updates.Children.Add(Btn(T("更新此插件", "Update plugin"), async delegate { await UpdateSelected(controller, grid, refresh); }));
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

        private void ToggleRows(DesktopController controller, DataGrid grid, bool enabled, Action refresh)
        {
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || state.Updating || updateChecking) return;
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
                if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) ||
                    !controller.AllowWrite(out bool force) || !FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir)) return;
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
            builder.AppendLine(T("版本      ", "Version   ") + (string.IsNullOrEmpty(bundle.Version) ? "—" : bundle.Name == BridgeInstaller.PackageName ? BridgeClient.VersionLabel(bundle.Version) : bundle.Version));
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

        private async Task UpdateSelected(DesktopController controller, DataGrid grid, Action refresh)
        {
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || state.Updating || updateChecking) return;
            state.Updating = true;
            try { await UpdateSelectedCore(controller, grid, refresh); }
            finally { state.Updating = false; }
        }

        private async Task UpdateSelectedCore(DesktopController controller, DataGrid grid, Action refresh)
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
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || !controller.AllowWrite() ||
                !FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir)) return;
            string profileDir = controller.Store.ProfileDir;
            string backup;
            try { backup = controller.Store.BackupManifest("更新插件前：" + selected.Name); }
            catch (Exception error) { MessageBox.Show(error.Message); return; }
            SetPluginProgress(true, 0, 0, T("正在更新 ", "Updating ") + selected.Name + "…");
            PnpmRunResult result;
            try
            {
                result = await RunPnpmAddAsync(profileDir, selected.Name, latest);
            }
            catch (Exception error) { SetPluginProgress(false); if (lease.IsCurrent) MessageBox.Show(error.Message); return; }
            if (result.ExitCode == 0) PluginUpdates.Remove(selected.Name ?? "");
            if (!lease.IsCurrent) return;
            SetPluginProgress(false);
            try { controller.RefreshState(); } catch { }
            refresh();
            string tail = result.Output.Length > 2600 ? result.Output.Substring(result.Output.Length - 2600) : result.Output;
            MessageBox.Show((result.ExitCode == 0 ? T("更新完成，重启 DSH 后生效。", "Updated; restart DSH.") : T("pnpm 退出码 ", "pnpm exit code ") + result.ExitCode) + "\n\n" + T("备份：", "Backup: ") + backup + (tail.Length == 0 ? "" : "\n\n" + tail), T("更新插件", "Update plugin"), MessageBoxButton.OK, result.ExitCode == 0 ? MessageBoxImage.Information : MessageBoxImage.Error);
        }

        // ---- plugin update checks (npm registry) ------------------------------

        private bool updateChecking;
        private Panel pluginProgressPanel;
        private ProgressBar pluginProgressBar;
        private TextBlock pluginProgressText;

        private void SetPluginProgress(bool visible, int total = 0, int done = 0, string text = "")
        {
            try
            {
                if (!lease.IsCurrent || pluginProgressPanel == null) return;
                pluginProgressPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (!visible) return;
                pluginProgressBar.Maximum = Math.Max(1, total);
                pluginProgressBar.Value = Math.Max(0, Math.Min(pluginProgressBar.Maximum, done));
                pluginProgressText.Text = text ?? "";
            }
            catch { }
        }

        private async Task CheckSelectedUpdate(DesktopController controller, DataGrid grid, Action refresh)
        {
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || updateChecking || state.Updating) return;
            updateChecking = true;
            try { await CheckSelectedUpdateCore(controller, grid, refresh); }
            finally { updateChecking = false; if (lease.IsCurrent) SetPluginProgress(false); }
        }

        private async Task CheckSelectedUpdateCore(DesktopController controller, DataGrid grid, Action refresh)
        {
            List<PluginRow> rows = SelectedRows(grid);
            if (rows.Count == 0) { MessageBox.Show(T("请先选择插件。", "Select a plugin first.")); return; }
            BundleInfo bundle = rows[0].Bundle;
            if (!IsNpmUpdatable(bundle)) { MessageBox.Show(T("这个插件不是 npm registry 安装的，无法检查更新。", "This plugin was not installed from npm registry.")); return; }
            SetPluginProgress(true, 0, 0, T("正在检查更新…", "Checking update…"));
            PluginUpdateState state = await CheckPluginUpdateAsync(bundle, lease.Token);
            if (!lease.IsCurrent) return;
            SetPluginProgress(false);
            PluginUpdates[bundle.Name] = state;
            refresh();
            if (!string.IsNullOrEmpty(state.Error)) MessageBox.Show(T("检查更新失败：", "Update check failed: ") + state.Error);
        }

        private async Task CheckAllUpdates(DesktopController controller, DataGrid grid, Action refresh)
        {
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || updateChecking || state.Updating) return;
            updateChecking = true;
            try
            {
                ProfileSnapshot snapshot = controller.Snapshot;
                List<BundleInfo> targets = new List<BundleInfo>();
                if (snapshot != null && snapshot.Bundles != null)
                    foreach (BundleInfo bundle in snapshot.Bundles) if (IsNpmUpdatable(bundle)) targets.Add(bundle);
                if (targets.Count == 0) { MessageBox.Show(T("没有可从 npm 检查更新的插件。", "No npm-managed plugins to check.")); return; }
                int finishedCount = 0;
                SetPluginProgress(true, targets.Count, 0, T("正在检查更新 ", "Checking updates ") + "0/" + targets.Count);
                var progress = new Progress<int>(count =>
                {
                    if (!updateChecking || !lease.IsCurrent || count <= finishedCount) return;
                    finishedCount = count;
                    SetPluginProgress(true, targets.Count, count, T("正在检查更新 ", "Checking updates ") + count + "/" + targets.Count);
                });
                var results = await CheckBatchAsync(targets, lease.Token, progress);
                if (!lease.IsCurrent) return;
                for (int i = 0; i < targets.Count; i++) PluginUpdates[targets[i].Name] = results[i];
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
            catch (Exception error) { if (lease.IsCurrent) MessageBox.Show(error.Message); }
            finally { if (lease.IsCurrent) SetPluginProgress(false); updateChecking = false; }
        }

        private async Task UpdateAllCompatible(DesktopController controller, DataGrid grid, Action refresh)
        {
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || state.Updating || updateChecking) return;
            state.Updating = true;
            try { await UpdateAllCompatibleCore(controller, grid, refresh); }
            finally { state.Updating = false; }
        }

        private async Task UpdateAllCompatibleCore(DesktopController controller, DataGrid grid, Action refresh)
        {
            if (controller.Snapshot == null || controller.Snapshot.Bundles == null) return;
            var plan = PluginUpdatePlan.Compatible(controller.Snapshot.Bundles, PluginUpdates);
            var targets = plan.Targets;
            var skipped = plan.Skipped;
            if (targets.Count == 0)
            {
                MessageBox.Show(T("没有可一键更新的插件：只有「可更新且与当前 DSH 匹配」的才会更新。",
                    "Nothing to update: only plugins that are updatable and compatible with this DSH are updated."), T("一键更新", "Update all"));
                return;
            }
            string names = string.Join("\n", targets.Select(bundle => "  " + bundle.Name + " → " + (bundle.Name == BridgeInstaller.PackageName ? BridgeClient.VersionLabel(bundle.Version) : bundle.Version)).ToArray());
            if (MessageBox.Show(T("将一键更新 " + targets.Count + " 个与当前 DSH 匹配的插件：\n" + names + "\n\n会先备份 profile 的 package.json；更新后需要重启 DSH。继续吗？",
                    "Update " + targets.Count + " compatible plugin(s):\n" + names + "\n\nA profile package.json backup is made first; restart DSH afterwards. Continue?"),
                T("一键更新", "Update all"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            if (!FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir) || !controller.AllowWrite() ||
                !FeaturePageRules.CanCommit(lease, approvedProfile, controller.Store?.ProfileDir)) return;
            string profileDir = controller.Store.ProfileDir;
            string backup;
            try { backup = controller.Store.BackupManifest("一键更新插件前"); }
            catch (Exception error) { MessageBox.Show(T("备份失败，未执行更新：", "Backup failed, nothing updated: ") + error.Message); return; }
            List<string> done = new List<string>();
            List<string> failed = new List<string>();
            SetPluginProgress(true, targets.Count, 0, T("准备更新…", "Preparing updates…"));
            int progressed = 0;
            foreach (PluginUpdateTarget bundle in targets)
            {
                try
                {
                    SetPluginProgress(true, targets.Count, progressed, T("正在更新 ", "Updating ") + bundle.Name + " (" + (progressed + 1) + "/" + targets.Count + ")…");
                    PnpmRunResult result = await RunPnpmAddAsync(profileDir, bundle.Name, bundle.Version);
                    if (result.ExitCode == 0) { done.Add(bundle.Name); PluginUpdates.Remove(bundle.Name); }
                    else failed.Add(bundle.Name + " (pnpm exit " + result.ExitCode + ")");
                }
                catch (Exception error) { failed.Add(bundle.Name + ": " + error.Message); }
                progressed++;
                SetPluginProgress(true, targets.Count, progressed, T("已更新 ", "Updated ") + progressed + "/" + targets.Count);
            }
            if (!lease.IsCurrent) return;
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
    }
}
