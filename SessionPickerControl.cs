using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace WpfShell
{
    /// <summary>
    /// Reusable workspace + conversation selector. Future repair or diagnostic
    /// pages can embed this control instead of rebuilding session discovery.
    /// </summary>
    public class WorkspaceSessionPicker : UserControl
    {
        private static Brush Muted => (Brush)Application.Current.FindResource("MutedBrush");
        private readonly SessionCatalog catalog;
        private readonly ComboBox workspaces;
        private readonly TextBox search;
        private readonly ListBox sessions;
        private readonly TextBlock empty;
        private readonly TextBlock workspaceInfo;
        private List<SessionConversationInfo> currentSessions = new List<SessionConversationInfo>();
        private bool loading;

        public event Action<SessionConversationInfo> SelectionChanged;

        public WorkspaceSessionPicker(string dshHome)
        {
            catalog = new SessionCatalog(dshHome);
            Grid root = new Grid { Margin = new Thickness(0) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            workspaces = new ComboBox
            {
                Height = 30,
                DisplayMemberPath = "Display",
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            workspaces.SelectionChanged += delegate { if (!loading) LoadSessions(); };
            top.Children.Add(workspaces);
            Button refresh = new Button { Content = "刷新", Height = 30, MinWidth = 62, Padding = new Thickness(10, 0, 10, 0) };
            refresh.Click += delegate { Reload(); };
            Grid.SetColumn(refresh, 1);
            top.Children.Add(refresh);
            root.Children.Add(top);

            workspaceInfo = new TextBlock
            {
                FontSize = 11,
                Foreground = Muted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(workspaceInfo, 1);
            root.Children.Add(workspaceInfo);

            Grid searchBox = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            search = new TextBox { Height = 30, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0) };
            TextBlock searchHint = new TextBlock
            {
                Text = "搜索标题、工作区或会话 ID…",
                FontSize = 11,
                Foreground = Muted,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            search.TextChanged += delegate
            {
                searchHint.Visibility = string.IsNullOrWhiteSpace(search.Text) ? Visibility.Visible : Visibility.Collapsed;
                ApplyFilter();
            };
            searchBox.Children.Add(search);
            searchBox.Children.Add(searchHint);
            Grid.SetRow(searchBox, 2);
            root.Children.Add(searchBox);

            sessions = new ListBox
            {
                MinHeight = 220,
                BorderThickness = new Thickness(1)
            };
            ScrollViewer.SetVerticalScrollBarVisibility(sessions, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(sessions, ScrollBarVisibility.Disabled);
            DataTemplate template = new DataTemplate(typeof(SessionConversationInfo));
            FrameworkElementFactory body = new FrameworkElementFactory(typeof(StackPanel));
            body.SetValue(StackPanel.MarginProperty, new Thickness(2, 3, 2, 3));
            FrameworkElementFactory title = new FrameworkElementFactory(typeof(TextBlock));
            title.SetBinding(TextBlock.TextProperty, new Binding("TitleDisplay"));
            title.SetValue(TextBlock.FontSizeProperty, 12.0);
            title.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            FrameworkElementFactory meta = new FrameworkElementFactory(typeof(TextBlock));
            meta.SetBinding(TextBlock.TextProperty, new Binding("MetaDisplay"));
            meta.SetValue(TextBlock.FontSizeProperty, 10.0);
            meta.SetValue(TextBlock.ForegroundProperty, Muted);
            meta.SetValue(TextBlock.MarginProperty, new Thickness(0, 2, 0, 0));
            body.AppendChild(title);
            body.AppendChild(meta);
            template.VisualTree = body;
            sessions.ItemTemplate = template;
            sessions.SelectionChanged += delegate
            {
                SessionConversationInfo selected = SelectedSession;
                if (SelectionChanged != null) SelectionChanged(selected);
            };
            Grid.SetRow(sessions, 3);
            root.Children.Add(sessions);

            empty = new TextBlock
            {
                Text = "",
                FontSize = 11,
                Foreground = Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            };
            Grid.SetRow(empty, 4);
            root.Children.Add(empty);
            Content = root;
            Loaded += delegate { Reload(); };
        }

        public SessionConversationInfo SelectedSession
        {
            get { return sessions.SelectedItem as SessionConversationInfo; }
        }

        public string DshHome { get { return catalog.DshHome; } }

        public void Reload()
        {
            loading = true;
            string selectedWorkspace = null;
            SessionWorkspaceInfo oldWorkspace = workspaces.SelectedItem as SessionWorkspaceInfo;
            if (oldWorkspace != null) selectedWorkspace = oldWorkspace.Id;
            System.Threading.Tasks.Task.Run(delegate
            {
                List<SessionWorkspaceInfo> list = null;
                string error = null;
                try
                {
                    list = catalog.ListWorkspaces();
                    var ungrouped = new SessionEditorService(catalog.DshHome).ListUngroupedSessions(false);
                    if (ungrouped.Count > 0)
                        list.Add(new SessionWorkspaceInfo { Id = ":ungrouped", Name = DshExternalTools.L.IsEnglish ? "Ungrouped" : "未分组",
                            SessionCount = ungrouped.Count });
                }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (error != null) { loading = false; empty.Text = error; return; }
                            workspaces.ItemsSource = list;
                            if (list.Count == 0)
                            {
                                sessions.ItemsSource = null;
                                currentSessions.Clear();
                                workspaceInfo.Text = "";
                                empty.Text = "没有找到会话工作区：" + catalog.SessionsRoot;
                                loading = false;
                                return;
                            }
                            int index = 0;
                            if (selectedWorkspace != null)
                            {
                                int found = list.FindIndex(w => w.Id == selectedWorkspace);
                                if (found >= 0) index = found;
                            }
                            workspaces.SelectedIndex = index;
                            loading = false;
                            LoadSessions();
                        }
                        catch (Exception ex) { loading = false; empty.Text = ex.Message; }
                    }));
                }
                catch { }
            });
        }

        private void LoadSessions()
        {
            SessionWorkspaceInfo workspace = workspaces.SelectedItem as SessionWorkspaceInfo;
            if (workspace == null)
            {
                sessions.ItemsSource = null;
                workspaceInfo.Text = "";
                return;
            }
            string workspaceId = workspace.Id;
            {
                currentSessions = new List<SessionConversationInfo>();
                sessions.ItemsSource = null;
                workspaceInfo.Text = workspace.Label + "  ·  正在加载会话…";
                empty.Text = "";
                System.Threading.Tasks.Task.Run(delegate
                {
                    List<SessionConversationInfo> loaded = null;
                    string error = null;
                    try { loaded = workspaceId == ":ungrouped"
                        ? new SessionEditorService(catalog.DshHome).ListUngroupedSessions(true)
                        : catalog.ListSessions(workspaceId, true); }
                    catch (Exception ex) { error = ex.Message; }
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            SessionWorkspaceInfo current = workspaces.SelectedItem as SessionWorkspaceInfo;
                            if (current == null || current.Id != workspaceId) return;
                            if (error != null)
                            {
                                currentSessions = new List<SessionConversationInfo>();
                                sessions.ItemsSource = null;
                                workspaceInfo.Text = current.Label;
                                empty.Text = error;
                                return;
                            }
                            currentSessions = loaded;
                            workspaceInfo.Text = current.Label + "  ·  " + currentSessions.Count + " 个会话";
                            ApplyFilter();
                        }));
                    }
                    catch { }
                });
            }
        }

        private void ApplyFilter()
        {
            string term = search.Text == null ? "" : search.Text.Trim();
            List<SessionConversationInfo> visible = new List<SessionConversationInfo>();
            foreach (SessionConversationInfo session in currentSessions)
            {
                if (term.Length == 0 ||
                    session.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    session.TitleDisplay.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    session.WorkspaceName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)
                    visible.Add(session);
            }
            sessions.ItemsSource = visible;
            empty.Text = visible.Count == 0
                ? (currentSessions.Count == 0 ? "这个工作区还没有会话。" : "没有匹配的会话。")
                : "";
        }
    }
}
