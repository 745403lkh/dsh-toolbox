using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace WpfShell
{
    /// <summary>Shared "open the HUD" check: the HUD only works when the bridge plugin is running.</summary>
    public static class HudLauncher
    {
        public static string ProfileOf(DshExternalTools.MainForm controller)
        {
            return (controller == null || controller.Store == null || string.IsNullOrEmpty(controller.Store.ProfileDir))
                ? BridgeInstaller.DefaultProfile : controller.Store.ProfileDir;
        }

        public static async Task<bool> TryOpenAsync(Window owner, string profile)
        {
            BridgeState state = await BridgeProbe.CheckAsync(profile);
            if (state != BridgeState.Running)
            {
                string body = state == BridgeState.NotInstalled
                    ? "请安装或开启桥接插件。\n\n点击工具箱顶部的桥接状态，选择「离线安装」。\n安装后重启 DSH，并确认插件开关已打开。"
                    : "请安装或开启桥接插件。\n\n桥接插件已安装但没有运行：请确认 DSH 已启动、插件开关已打开，然后重试。";
                MessageBox.Show(owner ?? Application.Current.MainWindow, body, "DSH 工具箱", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }
            HudWindow.ShowOrActivate();
            return true;
        }

        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int command);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);

        /// <summary>Bring the DSH window to the front without un-maximizing it (used when a toast is clicked).</summary>
        public static void FocusDsh()
        {
            try
            {
                foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcessesByName("DeepSeek Harness"))
                {
                    IntPtr handle = process.MainWindowHandle;
                    if (handle == IntPtr.Zero) continue;
                    if (IsIconic(handle)) ShowWindow(handle, 9);
                    SetForegroundWindow(handle);
                    break;
                }
            }
            catch { }
        }
    }

    /// <summary>The "悬浮窗 HUD" module page in the toolbox: open the HUD and edit its appearance.</summary>
    public static class HudPage
    {
        public static FrameworkElement Create(DshExternalTools.MainForm controller, Action refresh)
        {
            HudPrefs prefs = HudPrefs.Load();
            bool loading = true;

            var sections = new StackPanel();
            StackPanel Section()
            {
                var group = new StackPanel();
                sections.Children.Add(PageFactory.Card(group));
                return group;
            }
            StackPanel root = Section();

            Button open = new Button
            {
                Content = (DshExternalTools.L.IsEnglish ? "Open HUD" : "打开悬浮窗"),
                Height = 34,
                MinWidth = 120,
                HorizontalAlignment = HorizontalAlignment.Left,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(0, 0, 0, 6)
            };
            open.SetResourceReference(Control.BackgroundProperty, "AccentBrush");
            open.SetResourceReference(Control.ForegroundProperty, "PrimaryTextBrush");
            open.Click += async delegate
            {
                await HudLauncher.TryOpenAsync(Window.GetWindow(open), HudLauncher.ProfileOf(controller));
            };
            root.Children.Add(open);

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "HUD detail level" : "悬浮窗内容详细度")));
            ComboBox detailBox = new ComboBox
            {
                Height = 30,
                FontSize = 12,
                Width = 320,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 16),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            detailBox.Items.Add((DshExternalTools.L.IsEnglish ? "Compact — conversation only" : "简洁 — 只看对话（你 / AI）"));
            detailBox.Items.Add((DshExternalTools.L.IsEnglish ? "Standard — reasoning and tool names" : "标准 — 加思考与工具名"));
            detailBox.Items.Add((DshExternalTools.L.IsEnglish ? "Detailed — include tool arguments and results" : "详细 — 加工具参数与结果"));
            detailBox.SelectedIndex = Math.Max(0, Math.Min(2, prefs.Detail));
            detailBox.SelectionChanged += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.Detail = detailBox.SelectedIndex;
                p.Save();
            };
            root.Children.Add(detailBox);

            root = Section();
            PreviewControls preview = BuildPreview();
            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "Live preview" : "实时预览")));
            root.Children.Add(preview.Shell);
            Action previewRefresh = delegate { ApplyPreviewColors(preview, HudPrefs.Load()); };
            previewRefresh();
            Action onPrefsSavedForPreview = delegate { previewRefresh(); };
            HudPrefs.Saved += onPrefsSavedForPreview;

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "Body text color (preset or #RRGGBB)" : "正文文字颜色（下拉预设，或直接输入 #RRGGBB）")));
            root.Children.Add(ColorRow(prefs.TextColor,
                new string[] { "浅灰", "白色", "浅蓝", "浅绿", "浅黄", "粉色", "橙色", "紫色" },
                new string[] { "#E5E7EB", "#FFFFFF", "#BFDBFE", "#BBF7D0", "#FDE68A", "#FBCFE8", "#FDBA74", "#C4B5FD" },
                delegate (string hex) { HudPrefs p = HudPrefs.Load(); p.TextColor = hex; p.Save(); },
                delegate { return loading; }));

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "Background color (preset or #RRGGBB)" : "背景颜色（下拉预设，或直接输入 #RRGGBB）")));
            root.Children.Add(ColorRow(prefs.BackgroundColor,
                new string[] { "深蓝", "黑色", "深紫", "深绿", "深灰", "深棕", "藏青", "暗紫" },
                new string[] { "#111827", "#000000", "#1E1B4B", "#052E16", "#1F2937", "#3B2A20", "#0F172A", "#3B0764" },
                delegate (string hex) { HudPrefs p = HudPrefs.Load(); p.BackgroundColor = hex; p.Save(); },
                delegate { return loading; }));

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "Colour per part (pick Auto to clear)" : "逐部件颜色（点「自动」恢复默认推导色）")));
            string[] partPresets = new string[] { "#FFFFFF", "#E5E7EB", "#BFDBFE", "#93C5FD", "#60A5FA", "#BBF7D0", "#86EFAC", "#FDE68A", "#FDBA74", "#FBCFE8", "#C4B5FD", "#94A3B8", "#111827", "#000000" };
            foreach (HudColorPart part in HudColorParts.All)
            {
                StackPanel partRow = new StackPanel { Orientation = Orientation.Horizontal };
                partRow.Children.Add(new TextBlock
                {
                    Text = DshExternalTools.L.IsEnglish ? part.En : part.Zh,
                    Width = 100,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromRgb(55, 65, 81)),
                    Margin = new Thickness(0, 0, 6, 0)
                });
                string partKey = part.Key;
                FrameworkElement partColor = ColorRow(HudColorParts.Override(prefs, partKey) ?? "", new string[0], partPresets,
                    delegate (string hex)
                    {
                        HudPrefs p = HudPrefs.Load();
                        if (p.PartColors == null) p.PartColors = new Dictionary<string, string>();
                        p.PartColors[partKey] = hex;
                        p.Save();
                    },
                    delegate { return loading; });
                partRow.Children.Add(partColor);
                Button auto = new Button
                {
                    Content = (DshExternalTools.L.IsEnglish ? "Auto" : "自动"),
                    Height = 26,
                    MinWidth = 44,
                    Padding = new Thickness(6, 0, 6, 0),
                    FontSize = 11,
                    Margin = new Thickness(4, 0, 0, 12),
                    VerticalAlignment = VerticalAlignment.Top
                };
                auto.Click += delegate
                {
                    HudPrefs p = HudPrefs.Load();
                    if (p.PartColors != null) p.PartColors.Remove(partKey);
                    p.Save();
                    refresh();
                };
                partRow.Children.Add(auto);
                root.Children.Add(partRow);
            }

            CheckBox transparentBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Transparent background" : "透明背景（不显示底色，只显示文字）"),
                IsChecked = prefs.TransparentBackground,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 14)
            };
            transparentBox.Checked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.TransparentBackground = transparentBox.IsChecked == true;
                p.Save();
            };
            transparentBox.Unchecked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.TransparentBackground = transparentBox.IsChecked == true;
                p.Save();
            };
            root.Children.Add(transparentBox);

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "Text intensity (100% for original color)" : "文字深浅（相对背景，100% 为原色）")));
            root.Children.Add(SliderRow(20, 100, Math.Max(20, Math.Min(100, prefs.TextDepth)), "%",
                delegate (double value) { HudPrefs p = HudPrefs.Load(); p.TextDepth = (int)Math.Round(value); p.Save(); },
                delegate { return loading; }));

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "HUD opacity" : "悬浮窗透明度")));
            root.Children.Add(SliderRow(30, 100, Math.Max(30, Math.Min(100, prefs.Opacity * 100)), "%",
                delegate (double value) { HudPrefs p = HudPrefs.Load(); p.Opacity = value / 100.0; p.Save(); },
                delegate { return loading; }));

            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "HUD font size" : "悬浮窗字号")));
            root.Children.Add(SliderRow(10, 20, Math.Max(10, Math.Min(20, prefs.FontSize)), " px",
                delegate (double value) { HudPrefs p = HudPrefs.Load(); p.FontSize = Math.Round(value); p.Save(); },
                delegate { return loading; }, 1));

            CheckBox throughBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Click through the HUD (use the toggle hotkey to restore interaction)" : "悬浮窗点击穿透（只看不挡鼠标；用「显示/隐藏」快捷键恢复）"),
                IsChecked = prefs.ClickThrough,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 10)
            };
            throughBox.Checked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ClickThrough = throughBox.IsChecked == true;
                p.Save();
            };
            throughBox.Unchecked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ClickThrough = throughBox.IsChecked == true;
                p.Save();
            };
            root.Children.Add(throughBox);

            CheckBox progressBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Show the progress bar at the top of the HUD" : "顶部显示进度条"),
                IsChecked = prefs.ShowProgress,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            progressBox.Checked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ShowProgress = progressBox.IsChecked == true;
                p.Save();
            };
            progressBox.Unchecked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ShowProgress = progressBox.IsChecked == true;
                p.Save();
            };
            root.Children.Add(progressBox);

            CheckBox taskTreeBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Show the task tree below the progress bar (collapsible to the active step)" : "进度条下面显示任务树（可折叠为只显示正在做的那一步）"),
                IsChecked = prefs.ShowTaskTree,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 14)
            };
            taskTreeBox.Checked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ShowTaskTree = taskTreeBox.IsChecked == true;
                p.Save();
            };
            taskTreeBox.Unchecked += delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ShowTaskTree = taskTreeBox.IsChecked == true;
                p.Save();
            };
            root.Children.Add(taskTreeBox);

            CheckBox steerBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Send with steer (插话) by default instead of queueing" : "发消息默认用「插话」(steer)，而不是排队"),
                IsChecked = prefs.SteerByDefault,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            RoutedEventHandler saveSteer = delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.SteerByDefault = steerBox.IsChecked == true;
                p.Save();
            };
            steerBox.Checked += saveSteer;
            steerBox.Unchecked += saveSteer;
            root.Children.Add(steerBox);

            CheckBox followBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Follow DSH's active session (even after picking one manually)" : "跟随 DSH 的当前会话（手动选过也继续跟随）"),
                IsChecked = prefs.FollowDshSession,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            RoutedEventHandler saveFollow = delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.FollowDshSession = followBox.IsChecked == true;
                p.Save();
            };
            followBox.Checked += saveFollow;
            followBox.Unchecked += saveFollow;
            root.Children.Add(followBox);

            CheckBox zebraBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Alternate row shading in the conversation list" : "对话列表隔行区分（隔行淡底色）"),
                IsChecked = prefs.ZebraStripes,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8)
            };
            RoutedEventHandler saveZebra = delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.ZebraStripes = zebraBox.IsChecked == true;
                p.Save();
            };
            zebraBox.Checked += saveZebra;
            zebraBox.Unchecked += saveZebra;
            root.Children.Add(zebraBox);

            CheckBox collapseToolsBox = new CheckBox
            {
                Content = (DshExternalTools.L.IsEnglish ? "Collapse tool arguments and results (show tool names only)" : "折叠工具参数和结果（只显示工具名）"),
                IsChecked = prefs.CollapseTools,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 14)
            };
            RoutedEventHandler saveCollapse = delegate
            {
                if (loading) return;
                HudPrefs p = HudPrefs.Load();
                p.CollapseTools = collapseToolsBox.IsChecked == true;
                p.Save();
            };
            collapseToolsBox.Checked += saveCollapse;
            collapseToolsBox.Unchecked += saveCollapse;
            root.Children.Add(collapseToolsBox);

            root.Children.Add(new TextBlock
            {
                Text = (DshExternalTools.L.IsEnglish ? "Drag the edges to resize. Size and position are saved automatically. Default toggle: Ctrl+Alt+H." : "悬浮窗大小：直接拖动窗口边缘调整；位置和大小会自动记住。快捷键默认 Ctrl+Alt+H 显示/隐藏。"),
                FontSize = 11,
                Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 18)
            });

            root = Section();
            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "HUD shortcuts" : "悬浮窗快捷键")));
            root.Children.Add(new TextBlock
            {
                Text = (DshExternalTools.L.IsEnglish ? "Global shortcuts take effect immediately unless already in use." : "全局生效；改完立即应用。若与其它程序冲突会注册失败。"),
                FontSize = 11,
                Foreground = (Brush)Application.Current.FindResource("MutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });
            foreach (HotkeyInfo info in HudHotkeys.All)
            {
                HotkeySpec spec = HudHotkeys.Resolve(prefs, info);
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 5), Width = 440, HorizontalAlignment = HorizontalAlignment.Left };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
                row.Children.Add(new TextBlock
                {
                    Text = info.Label,
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = (Brush)Application.Current.FindResource("InkBrush")
                });
                ComboBox modBox = new ComboBox
                {
                    Height = 26,
                    FontSize = 11,
                    Margin = new Thickness(4, 0, 4, 0),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                foreach (var option in HudHotkeys.ModifierOptions) modBox.Items.Add(option.text);
                int modIndex = 0;
                for (int i = 0; i < HudHotkeys.ModifierOptions.Length; i++)
                    if (HudHotkeys.ModifierOptions[i].mods == spec.Mods) { modIndex = i; break; }
                modBox.SelectedIndex = modIndex;
                ComboBox keyBox = new ComboBox
                {
                    Height = 26,
                    FontSize = 11,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                foreach (int code in HudHotkeys.KeyCodes) keyBox.Items.Add(HudHotkeys.KeyName(code));
                int keyIndex = Array.IndexOf(HudHotkeys.KeyCodes, spec.Key);
                keyBox.SelectedIndex = keyIndex >= 0 ? keyIndex : 0;
                Grid.SetColumn(modBox, 1);
                row.Children.Add(modBox);
                Grid.SetColumn(keyBox, 2);
                row.Children.Add(keyBox);
                modBox.SelectionChanged += delegate
                {
                    if (loading) return;
                    SaveHotkey(info, modBox, keyBox);
                };
                keyBox.SelectionChanged += delegate
                {
                    if (loading) return;
                    SaveHotkey(info, modBox, keyBox);
                };
                root.Children.Add(row);
            }

            loading = false;
            ScrollViewer viewer = new ScrollViewer
            {
                Content = sections,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            viewer.Unloaded += delegate { HudPrefs.Saved -= onPrefsSavedForPreview; };
            var shell = new DockPanel();
            var nav = new WrapPanel { Margin = new Thickness(0,0,0,10) };
            DockPanel.SetDock(nav, Dock.Top);
            shell.Children.Add(nav);
            shell.Children.Add(viewer);
            void Switch(int index)
            {
                for (int i = 0; i < sections.Children.Count; i++)
                {
                    sections.Children[i].Visibility = i == index ? Visibility.Visible : Visibility.Collapsed;
                    var tab = (Button)nav.Children[i];
                    tab.SetResourceReference(Control.BackgroundProperty, i == index ? "AccentBrush" : "SurfaceBrush");
                    tab.SetResourceReference(Control.ForegroundProperty, i == index ? "PrimaryTextBrush" : "InkBrush");
                }
                viewer.ScrollToTop();
            }
            foreach (var label in DshExternalTools.L.IsEnglish ? new[] { "Content", "Appearance & preview", "Shortcuts" } :
                new[] { "显示内容", "外观与实时预览", "快捷键" })
            {
                int index = nav.Children.Count;
                var button = new Button { Content = label, MinWidth = 98, Height = 32, Margin = new Thickness(0,0,8,0) };
                button.Click += delegate { Switch(index); };
                nav.Children.Add(button);
            }
            Switch(0);
            return shell;
        }

        private sealed class PreviewControls
        {
            public Border Shell;
            public TextBlock Title, Status, Session, ProgressLabel, TreeLine, Text, Hint;
            public ProgressBar Bar;
            public TextBox Input;
        }

        private static PreviewControls BuildPreview()
        {
            PreviewControls p = new PreviewControls();
            p.Shell = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 14),
                BorderThickness = new Thickness(1),
                MaxWidth = 520,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            StackPanel stack = new StackPanel();
            StackPanel header = new StackPanel { Orientation = Orientation.Horizontal };
            p.Title = new TextBlock { Text = "DSH 工具箱 · 悬浮窗", FontSize = 12, FontWeight = FontWeights.SemiBold };
            p.Status = new TextBlock { Text = "已连接 · v" + BridgeClient.ExpectedVersion, FontSize = 11, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            header.Children.Add(p.Title);
            header.Children.Add(p.Status);
            stack.Children.Add(header);
            p.Session = new TextBlock { Text = "当前会话：示例会话  ·  example", FontSize = 11, Margin = new Thickness(0, 4, 0, 2) };
            stack.Children.Add(p.Session);
            p.ProgressLabel = new TextBlock { Text = "示例任务树 · 45%", FontSize = 10, Margin = new Thickness(0, 4, 0, 2) };
            stack.Children.Add(p.ProgressLabel);
            p.Bar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100, Value = 45, BorderThickness = new Thickness(0) };
            stack.Children.Add(p.Bar);
            p.TreeLine = new TextBlock { Text = "▶ 正在做的那一步 · 45%", FontSize = 11, Margin = new Thickness(0, 4, 0, 4) };
            stack.Children.Add(p.TreeLine);
            p.Text = new TextBlock { Text = "AI：这是一段正文预览，改颜色会立刻显示在这里。", FontSize = 12, TextWrapping = TextWrapping.Wrap };
            stack.Children.Add(p.Text);
            p.Input = new TextBox { Text = "输入一句话发给当前会话…", FontSize = 12, Margin = new Thickness(0, 6, 0, 0), IsReadOnly = true };
            stack.Children.Add(p.Input);
            p.Hint = new TextBlock { Text = "Enter 发送到当前会话 · 快捷键可在工具箱「设置」里调整 · 托盘可切换穿透", FontSize = 10, Margin = new Thickness(0, 4, 0, 0) };
            stack.Children.Add(p.Hint);
            p.Shell.Child = stack;
            return p;
        }

        private static Color PartOr(HudPrefs prefs, string key, Color fallback)
        {
            string hex = HudColorParts.Override(prefs, key);
            return hex == null ? fallback : HudColors.Parse(hex, fallback);
        }

        private static void ApplyPreviewColors(PreviewControls p, HudPrefs prefs)
        {
            Color background = HudColors.Parse(prefs.BackgroundColor, HudColors.Parse(HudColors.DefaultBackground, Colors.Black));
            Color textColor = HudColors.Parse(prefs.TextColor, HudColors.Parse(HudColors.DefaultText, Colors.White));
            byte alpha = prefs.TransparentBackground ? (byte)0 : (byte)Math.Max(60, Math.Min(255, prefs.Opacity * 255));
            p.Shell.Background = new SolidColorBrush(Color.FromArgb(alpha, background.R, background.G, background.B));
            Color on = HudColors.ReadableOn(background);
            p.Shell.BorderBrush = new SolidColorBrush(PartOr(prefs, "border", Color.FromArgb(60, on.R, on.G, on.B)));
            p.Title.Foreground = new SolidColorBrush(PartOr(prefs, "title", on));
            p.Status.Foreground = new SolidColorBrush(PartOr(prefs, "status", Color.FromRgb(134, 239, 172)));
            p.Session.Foreground = new SolidColorBrush(PartOr(prefs, "session", HudColors.Mix(on, background, 85)));
            p.Hint.Foreground = new SolidColorBrush(PartOr(prefs, "hint", HudColors.Mix(on, background, 65)));
            p.Text.Foreground = new SolidColorBrush(PartOr(prefs, "ai", HudColors.Mix(textColor, background, prefs.TextDepth)));
            p.Text.FontSize = Math.Max(10, prefs.FontSize);
            p.Input.Foreground = new SolidColorBrush(PartOr(prefs, "inputText", on));
            p.Input.Background = new SolidColorBrush(PartOr(prefs, "inputBg", Color.FromArgb(30, on.R, on.G, on.B)));
            p.Input.BorderBrush = new SolidColorBrush(PartOr(prefs, "inputBorder", Color.FromArgb(80, on.R, on.G, on.B)));
            p.ProgressLabel.Foreground = new SolidColorBrush(PartOr(prefs, "progress", Color.FromRgb(191, 219, 254)));
            p.Bar.Foreground = new SolidColorBrush(PartOr(prefs, "progress", Color.FromRgb(96, 165, 250)));
            p.TreeLine.Foreground = new SolidColorBrush(PartOr(prefs, "tree", Color.FromRgb(147, 197, 253)));
        }

        private static void SaveHotkey(HotkeyInfo info, ComboBox modBox, ComboBox keyBox)
        {
            int modIndex = modBox.SelectedIndex;
            int keyIndex = keyBox.SelectedIndex;
            if (modIndex < 0 || keyIndex < 0 || keyIndex >= HudHotkeys.KeyCodes.Length) return;
            HudPrefs prefs = HudPrefs.Load();
            HudHotkeys.Set(prefs, info.Id, HudHotkeys.ModifierOptions[modIndex].mods, HudHotkeys.KeyCodes[keyIndex]);
            prefs.Save();
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.FindResource("InkBrush"),
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private static FrameworkElement ColorRow(string current, string[] names, string[] hexes, Action<string> apply, Func<bool> isLoading)
        {
            StackPanel panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            ComboBox presets = new ComboBox { Width = 176, Height = 26, FontSize = 11, VerticalContentAlignment = VerticalAlignment.Center };
            for (int i = 0; i < hexes.Length; i++) presets.Items.Add((i < names.Length ? names[i] + "  " : "") + hexes[i]);
            int index = Array.FindIndex(hexes, delegate (string h) { return string.Equals(h, current, StringComparison.OrdinalIgnoreCase); });
            if (index >= 0) presets.SelectedIndex = index;
            TextBox hexBox = new TextBox { Width = 96, Height = 26, FontSize = 11, Margin = new Thickness(8, 0, 0, 0), Text = current };
            presets.SelectionChanged += delegate
            {
                if (isLoading() || presets.SelectedIndex < 0) return;
                hexBox.Text = hexes[presets.SelectedIndex];
            };
            hexBox.TextChanged += delegate
            {
                if (isLoading()) return;
                string normalized = HudColors.Normalize(hexBox.Text);
                if (normalized != null) apply(normalized);
            };
            row.Children.Add(presets);
            row.Children.Add(hexBox);
            panel.Children.Add(row);
            return panel;
        }

        private static FrameworkElement SliderRow(double min, double max, double value, string suffix, Action<double> apply, Func<bool> isLoading, double tick = 0)
        {
            Grid row = new Grid { Margin = new Thickness(0, 0, 0, 14), Width = 420, HorizontalAlignment = HorizontalAlignment.Left };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Slider slider = new Slider { Minimum = min, Maximum = max, Value = value, VerticalAlignment = VerticalAlignment.Center };
            if (tick > 0) { slider.IsSnapToTickEnabled = true; slider.TickFrequency = tick; }
            TextBlock valueText = new TextBlock { Width = 46, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(55, 65, 81)), FontSize = 11 };
            valueText.Text = Math.Round(slider.Value) + suffix;
            slider.ValueChanged += delegate
            {
                valueText.Text = Math.Round(slider.Value) + suffix;
                if (isLoading()) return;
                apply(slider.Value);
            };
            row.Children.Add(slider);
            Grid.SetColumn(valueText, 1);
            row.Children.Add(valueText);
            return row;
        }
    }
}
