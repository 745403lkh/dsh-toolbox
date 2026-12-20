using System;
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
                    ? "请安装或开启桥接插件。\n\n在插件安装输入 dsh-toolbox-bridge 即可安装桥接插件。\n安装后重启 DSH，并确认插件开关已打开。"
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
                    else ShowWindow(handle, 5);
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
            root.Children.Add(new TextBlock
            {
                Text = (DshExternalTools.L.IsEnglish ? "Install dsh-toolbox-bridge in DSH for live data. Manage notifications in Settings." : "桥接插件提供数据（未安装时在 DSH 的插件安装里输入 dsh-toolbox-bridge）。通知开关在左侧「设置」里。"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16)
            });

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
            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "Text color (preset or #RRGGBB)" : "字体颜色（下拉预设，或直接输入 #RRGGBB）")));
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

            root.Children.Add(new TextBlock
            {
                Text = (DshExternalTools.L.IsEnglish ? "Drag the edges to resize. Size and position are saved automatically. Default toggle: Ctrl+Alt+H." : "悬浮窗大小：直接拖动窗口边缘调整；位置和大小会自动记住。快捷键默认 Ctrl+Alt+H 显示/隐藏。"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 18)
            });

            root = Section();
            root.Children.Add(Label((DshExternalTools.L.IsEnglish ? "HUD shortcuts" : "悬浮窗快捷键")));
            root.Children.Add(new TextBlock
            {
                Text = (DshExternalTools.L.IsEnglish ? "Global shortcuts take effect immediately unless already in use." : "全局生效；改完立即应用。若与其它程序冲突会注册失败。"),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(107, 114, 128)),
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
                    Foreground = new SolidColorBrush(Color.FromRgb(31, 41, 55))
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
            return new ScrollViewer
            {
                Content = sections,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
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
                Foreground = new SolidColorBrush(Color.FromRgb(31, 41, 55)),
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
