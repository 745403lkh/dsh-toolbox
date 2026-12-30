using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using static WpfShell.PageControls;

namespace WpfShell
{
    internal partial class RestoreReviewWindow : Window
    {
        private readonly RestoreReviewModel model;
        private readonly DispatcherTimer debounce = new() { Interval = TimeSpan.FromMilliseconds(140) };
        private ReviewFilter selected;

        private static IEnumerable<ReviewItem> Plugins(IEnumerable<string> enabled, IEnumerable<string> disabled, bool order)
        {
            const string path = "package.json  /  dsh.profile.bundles";
            foreach (string name in enabled) yield return new(ReviewKind.Enable, name, path);
            foreach (string name in disabled) yield return new(ReviewKind.Disable, name, path);
            if (order) yield return new(ReviewKind.Reorder, T("已有插件的启动顺序变化", "Existing plugins will start in a different order"), path);
        }

        internal static RestoreReviewModel Prepare(RestorePreview preview)
        {
            var plugins = preview.PluginChanges;
            return new RestoreReviewModel(preview.Changed.Select(p => ReviewItem.File(ReviewKind.Replace, p))
                .Concat(preview.Added.Select(p => ReviewItem.File(ReviewKind.Add, p)))
                .Concat(Plugins(plugins.Enabled, plugins.Disabled, plugins.StartupOrderChanged))
                .Concat(preview.UnchangedPaths.Select(p => ReviewItem.File(ReviewKind.Same, p))));
        }

        internal static RestoreReviewWindow Full(Window owner, RestorePreview preview, RestoreReviewModel model, BackupManifest manifest)
        {
            string Count(int? count) => count?.ToString("N0") ?? T("待核对", "unknown");
            var plugin = preview.PluginChanges;
            int indexFiles = preview.SessionWorkspaceChanges.Where(a => a.Area == "workspace-index").Sum(a => a.Added + a.Changed);
            var window = new RestoreReviewWindow(owner, model, preview.BackupPath, manifest.ProfileDir, false);
            if (DateTimeOffset.TryParse(manifest.CreatedAt, out var date)) window.Stamp.Text = date.ToLocalTime().ToString("yyyy-MM-dd  HH:mm");
            window.Impact.Text = T($"新增 {preview.AddedCount:N0}    覆盖 {preview.ChangedCount:N0}    相同 {preview.Unchanged:N0}    删除 0",
                $"Add {preview.AddedCount:N0}    Replace {preview.ChangedCount:N0}    Unchanged {preview.Unchanged:N0}    Delete 0");
            window.Explanation.Text = T($"会话 {Count(preview.AffectedSessionCount)}   ·   工作区 {Count(preview.AffectedWorkspaceCount)}",
                $"Sessions {Count(preview.AffectedSessionCount)}   ·   Workspaces {Count(preview.AffectedWorkspaceCount)}") +
                (indexFiles > 0 ? T("   ·   工作区索引将更新", "   ·   Workspace index will change") : "") +
                (plugin.Available ? T($"   ·   插件启用 {plugin.Enabled.Count} / 停用 {plugin.Disabled.Count}",
                    $"   ·   Plugins enabled {plugin.Enabled.Count} / disabled {plugin.Disabled.Count}") : "");
            var notes = new List<string>();
            if (!plugin.Available) notes.Add(T("无法解析插件列表，请先核对配置。", "Plugin comparison unavailable. Check the profile first."));
            if (plugin.StartupOrderChanged) notes.Add(T("插件启动顺序将变化。", "Plugin startup order will change."));
            if (manifest.Warnings?.Count > 0) notes.Add(T($"快照含 {manifest.Warnings.Count} 条警告，可能不完整。", $"Snapshot has {manifest.Warnings.Count} warnings and may be incomplete."));
            window.Warn(string.Join(" ", notes));
            return window;
        }

        internal static RestoreReviewWindow Profile(Window owner, ProfileRestorePlan plan)
        {
            var diff = plan.Change;
            var rows = new[] { ReviewItem.File(plan.Identical ? ReviewKind.Same : ReviewKind.Replace, plan.Target) }
                .Concat(diff.Fields.Select(field => new ReviewItem(ReviewKind.Field, field, "package.json")))
                .Concat(Plugins(diff.Enabled, diff.Disabled, diff.Reordered));
            var window = new RestoreReviewWindow(owner, new RestoreReviewModel(rows), plan.Source, plan.Target, true);
            window.Impact.Text = T("仅替换启动配置 package.json", "Only the startup profile package.json will be replaced");
            window.Explanation.Text = diff.CanCompare
                ? T($"变更字段 {diff.Fields.Length}   ·   启用 {diff.Enabled.Length}   ·   停用 {diff.Disabled.Length}",
                    $"Changed fields {diff.Fields.Length}   ·   Enable {diff.Enabled.Length}   ·   Disable {diff.Disabled.Length}")
                : T("当前配置无法解析，无法比较字段。", "The current profile cannot be parsed for comparison.");
            if (!diff.CanCompare || diff.Reordered) window.Warn(!diff.CanCompare
                ? T("恢复会替换整个配置文件。", "Restoring replaces the entire file.")
                : T("插件启动顺序将变化。", "Plugin startup order will change."));
            return window;
        }

        private void Warn(string text)
        {
            Attention.Text = text;
            Attention.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private RestoreReviewWindow(Window owner, RestoreReviewModel model, string source, string target, bool profile)
        {
            InitializeComponent();
            Owner = owner;
            Theme.StyleDialog(this);
            this.model = model;
            Title = T("备份差异预览", "Backup comparison");
            Headline.Text = model.FileChanges == 0 ? T("文件已一致，无需恢复", "Files already match")
                : T($"将恢复 {model.FileChanges:N0} 个文件", $"Restore {model.FileChanges:N0} file(s)");
            SourcePath.Text = T("快照   ", "Snapshot   ") + source;
            TargetPath.Text = T("目标   ", "Target   ") + target;
            Placeholder.Text = T("搜索名称或路径   Ctrl+F", "Find name or path   Ctrl+F");
            AutomationProperties.SetName(Query, Placeholder.Text);
            AutomationProperties.SetName(ClearSearch, T("清空搜索", "Clear search"));
            ClearSearch.Click += (_, _) => { Query.Clear(); Query.Focus(); };
            SearchShortcut(this, Query);
            debounce.Tick += (_, _) => RefreshRows();
            Closed += (_, _) => debounce.Stop();
            Query.TextChanged += (_, _) =>
            {
                Placeholder.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                ClearSearch.Visibility = Query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
                debounce.Stop();
                debounce.Start();
            };
            void Tab(ReviewFilter filter, string label)
            {
                int count = model.Count(filter);
                if (count == 0) return;
                var button = Btn(label + "  " + count.ToString("N0"), () => Select(filter));
                button.Tag = filter;
                button.Name = "Filter" + filter;
                button.Margin = new Thickness(0, 2, 5, 2);
                button.Padding = new Thickness(9, 0, 9, 0);
                button.MinWidth = 0;
                Filters.Children.Add(button);
            }
            Tab(ReviewFilter.Changes, T("变更", "Changes"));
            if (!profile && model.Count(ReviewFilter.Add) > 0 && model.Count(ReviewFilter.Replace) > 0)
            {
                Tab(ReviewFilter.Add, T("新增", "New"));
                Tab(ReviewFilter.Replace, T("覆盖", "Replace"));
            }
            Tab(ReviewFilter.Fields, T("字段", "Fields"));
            Tab(ReviewFilter.Plugins, T("插件", "Plugins"));
            Tab(ReviewFilter.Same, T("相同", "Same"));
            var cancel = Btn(T("关闭", "Close"), () => Close());
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0);
            Actions.Children.Add(cancel);
            if (model.FileChanges != 0)
            {
                var restore = Btn(T("备份当前文件并恢复", "Back up and restore"), () => DialogResult = true, true);
                restore.Name = "ConfirmRestore";
                restore.Margin = new Thickness(8, 0, 0, 0);
                Actions.Children.Add(restore);
            }
            Select(model.FileChanges == 0 ? ReviewFilter.Same :
                profile && model.Count(ReviewFilter.Fields) > 0 ? ReviewFilter.Fields : ReviewFilter.Changes);
        }

        private void Select(ReviewFilter filter)
        {
            selected = filter;
            foreach (Button button in Filters.Children)
            {
                bool chosen = Equals(button.Tag, filter);
                button.SetResourceReference(BackgroundProperty, chosen ? "AccentBrush" : "SurfaceBrush");
                button.SetResourceReference(ForegroundProperty, chosen ? "PrimaryTextBrush" : "InkBrush");
                button.FontWeight = chosen ? FontWeights.Bold : FontWeights.Normal;
            }
            RefreshRows();
            if (IsLoaded) Motion.Enter(Results, 3);
        }

        private sealed record Row(string Name, string Detail, string Label, Brush Tint, Brush Ink);
        private void RefreshRows()
        {
            debounce.Stop();
            var rows = model.Filter(selected, Query.Text);
            var warning = (Brush)FindResource("WarningTint");
            var subtle = (Brush)FindResource("RowSelection");
            var warningInk = (Brush)FindResource("WarningInk");
            var accent = Accent;
            string Label(ReviewKind kind) => kind switch
            {
                ReviewKind.Add => T("新增", "Add"),
                ReviewKind.Replace => T("覆盖", "Replace"),
                ReviewKind.Same => T("相同", "Same"),
                ReviewKind.Enable => T("启用", "Enable"),
                ReviewKind.Disable => T("停用", "Disable"),
                ReviewKind.Reorder => T("顺序", "Order"),
                _ => T("字段变更", "Field")
            };
            Results.ItemsSource = rows.Select(row => {
                bool caution = row.Kind is ReviewKind.Disable or ReviewKind.Replace;
                return new Row(row.Name, row.Detail, Label(row.Kind), caution ? warning : subtle, caution ? warningInk : accent);
            }).ToArray();
            Empty.Text = rows.Length == 0 ? T("没有匹配项，试试其他分类或关键词。", "No matches. Try another category or search term.") : "";
            Scope.Text = model.FileChanges == 0 ? T("不会写入任何文件。", "No files will be written.") :
                T($"显示 {rows.Length:N0} 项。筛选不影响恢复范围，目标独有文件会保留。",
                    $"Showing {rows.Length:N0}. Filters do not limit restore. Other files are kept.");
        }
    }
}
