using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    /// <summary>Toolbox settings window: notification switch, language and the About entry.</summary>
    public class SettingsWindow : Window
    {
        internal event Action ThemeChanged;
        private bool loading = true;
        private readonly CheckBox notifyBox;
        private readonly ComboBox languageBox;

        public SettingsWindow(Action onLanguageChanged = null, Action onAbout = null)
        {
            Title = (L.IsEnglish ? "DSH Toolbox · Settings" : "DSH 工具箱 · 设置");
            Width = 480;
            Height = 600;
            MinWidth = 420;
            MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            Resources[typeof(Button)] = FindResource("ActionStyle");
            SetResourceReference(BackgroundProperty, "PageBrush");
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            HudPrefs prefs = HudPrefs.Load();

            StackPanel root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            root.Children.Add(Theme.DialogTitle(L.IsEnglish ? "Settings" : "设置", "settings"));
            root.Children.Add(Hint(new TextBlock
            {
                Text = (L.IsEnglish ? "Changes are saved locally. Use HUD settings for appearance and shortcuts." : "修改自动保存在本机。悬浮窗外观和快捷键可在侧栏「悬浮窗设置」中调整。"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 16)
            }));

            root.Children.Add(Label(L.IsEnglish ? "Toolbox theme" : "工具箱主题"));
            var themeBox = new ComboBox
            {
                Name = "ThemePicker",
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16),
                ItemsSource = L.IsEnglish
                    ? new[] { "Blue Archive", "Classic", "Minecraft (MC)", "DeepSeek Whale", "Dark", "Follow Windows" }
                    : new[] { "蔚蓝档案（BA）", "原版", "方块像素（MC）", "蓝鲸娘（DeepSeek）", "深色", "跟随系统" },
                SelectedIndex = (int)Theme.Preference
            };
            themeBox.SelectionChanged += delegate
            {
                if (themeBox.SelectedIndex < 0) return;
                Theme.Apply((ThemeKind)themeBox.SelectedIndex);
                Resources[typeof(Button)] = FindResource("ActionStyle");
                ThemeChanged?.Invoke();
                try { Theme.Save(); }
                catch (Exception error)
                {
                    MessageBox.Show(this, "无法保存主题偏好：" + error.Message);
                }
            };
            root.Children.Add(themeBox);
            var scale = new ComboBox {
                ItemsSource = L.IsEnglish ? new[] { "Compact · 90%", "Standard · 100%", "Large · 110%", "Large · 125%" }
                    : new[] { "紧凑 · 90%", "标准 · 100%", "大字 · 110%", "大字 · 125%" },
                SelectedIndex = DisplayOptions.Index, Height = 30, Margin = new Thickness(0,0,0,12)
            };
            root.Children.Add(Hint(new TextBlock { Text = L.IsEnglish ? "Main window scale" : "主窗口缩放" }));
            root.Children.Add(scale);
            scale.SelectionChanged += delegate {
                if (Application.Current.MainWindow is MainWindow window && scale.SelectedIndex >= 0)
                    DisplayOptions.Apply(window, scale.SelectedIndex);
            };
            var live = new Button { Content = L.IsEnglish ? "DSH live settings · Models, permissions, MCP" : "DSH 在线设置 · 模型、权限与 MCP", Height = 34, Margin = new Thickness(0,0,0,12) };
            live.Click += delegate { new LiveSettingsWindow { Owner = this }.ShowDialog(); };
            root.Children.Add(live);
            var network = new Button { Content = L.IsEnglish ? "Network · Proxies and endpoints" : "网络设置 · 代理与接口地址", Height = 32, Margin = new Thickness(0,0,0,10) };
            network.Click += delegate { NetworkOptions.ShowEditor(this); };
            root.Children.Add(network);

            root.Children.Add(Label((L.IsEnglish ? "Notifications" : "通知")));
            notifyBox = new CheckBox
            {
                Content = (L.IsEnglish ? "Notify me about approvals and completed tasks" : "通知：等待授权 / 任务完成时提醒（Windows 系统通知）"),
                IsChecked = prefs.Notify,
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 4)
            };
            notifyBox.Checked += delegate { SaveFlag(); };
            notifyBox.Unchecked += delegate { SaveFlag(); };
            root.Children.Add(notifyBox);
            root.Children.Add(Hint(new TextBlock
            {
                Text = (L.IsEnglish ? "When off, DSH handles approval prompts and task notifications are muted." : "关闭后桥接插件不再接管授权请求，DSH 桌面弹窗照常出现，也不弹任务完成通知。"),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16)
            }));

            var night = new CheckBox { Content = L.IsEnglish ? "Mute completion alerts from 22:00 to 08:00" : "夜间免打扰（22:00 至次日 08:00，仅任务完成通知）", IsChecked = prefs.QuietNight };
            night.Click += delegate { var current = HudPrefs.Load(); current.QuietNight = night.IsChecked == true; current.Save(); };
            root.Children.Add(night);
            var quiet = new Button { Margin = new Thickness(0,8,0,16), Height = 30 };
            void LabelQuiet(HudPrefs current)
            {
                quiet.Content = current.QuietUntil > DateTimeOffset.Now
                    ? (L.IsEnglish ? "Resume alerts · muted until " : "取消临时静音 · 静音至 ") + current.QuietUntil.Value.ToLocalTime().ToString("HH:mm")
                    : (L.IsEnglish ? "Mute completion alerts for one hour" : "静音任务完成通知 1 小时");
            }
            LabelQuiet(prefs);
            quiet.Click += delegate
            {
                var current = HudPrefs.Load();
                current.QuietUntil = current.QuietUntil > DateTimeOffset.Now ? null : DateTimeOffset.Now.AddHours(1);
                current.Save();
                LabelQuiet(current);
            };
            root.Children.Add(quiet);
            root.Children.Add(Label((L.IsEnglish ? "Language" : "语言")));
            languageBox = new ComboBox
            {
                Height = 30,
                Width = 200,
                HorizontalAlignment = HorizontalAlignment.Left,
                FontSize = 12,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };
            languageBox.Items.Add((L.IsEnglish ? "System default" : "跟随系统"));
            languageBox.Items.Add("中文");
            languageBox.Items.Add("English");
            languageBox.SelectedIndex = L.Mode == L.LanguageMode.Chinese ? 1 : (L.Mode == L.LanguageMode.English ? 2 : 0);
            languageBox.SelectionChanged += delegate
            {
                if (loading) return;
                L.LanguageMode mode = languageBox.SelectedIndex == 1 ? L.LanguageMode.Chinese
                    : (languageBox.SelectedIndex == 2 ? L.LanguageMode.English : L.LanguageMode.System);
                L.SetMode(mode);
                App.ApplyLanguageDictionary();
                if (onLanguageChanged != null) onLanguageChanged();
            };
            root.Children.Add(languageBox);

            root.Children.Add(Label((L.IsEnglish ? "About" : "关于")));
            StackPanel aboutRow = new StackPanel { Orientation = Orientation.Horizontal };
            Button aboutButton = new Button
            {
                Content = (L.IsEnglish ? "About DSH Toolbox…" : "关于 DSH 工具箱…"),
                Height = 30,
                MinWidth = 120,
                Padding = new Thickness(14, 0, 14, 0),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
            aboutButton.Click += delegate
            {
                Close();
                if (onAbout != null) onAbout();
            };
            aboutRow.Children.Add(aboutButton);
            aboutRow.Children.Add(Hint(new TextBlock
            {
                Text = (L.IsEnglish ? "Version " : "版本 ") + DshExternalTools.Program.DisplayVersion,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            }));
            root.Children.Add(aboutRow);

            var body = PageFactory.Card(root);
            body.Padding = new Thickness(0);
            body.Margin = new Thickness(12);
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            loading = false;
        }

        private static TextBlock Hint(TextBlock hint)
        {
            hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return hint;
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(31, 41, 55)),
                Margin = new Thickness(0, 0, 0, 5)
            };
        }

        private void SaveFlag()
        {
            if (loading) return;
            HudPrefs prefs = HudPrefs.Load();
            prefs.Notify = notifyBox.IsChecked == true;
            prefs.Save();
        }
    }
}
