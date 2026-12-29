using System;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DshExternalTools;

namespace WpfShell
{
    public partial class MainWindow : Window
    {
        private readonly DesktopController controller;
        private readonly ShellViewModel shell = new();
        private string activeId => shell.ActiveId;
        private System.Windows.Forms.NotifyIcon appTray;
        private bool exiting;

        public MainWindow() : this(true) { }

        internal MainWindow(bool startDesktopServices)
        {
            InitializeComponent();
#if ISOLATED_PREVIEW
            PreviewLabel.Text = L.IsEnglish ? "Preview  /  Local fixture" : "预览模式  /  本地测试配置";
            PreviewLabel.Visibility = Visibility.Visible;
#endif
            ModuleTitle.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(ShellViewModel.Title)) { Source = shell });
            Theme.WindowFrame(this);
            StateChanged += delegate { UpdateFrame(); UpdateDecorations(); };
            Activated += delegate { UpdateDecorations(); };
            Deactivated += delegate { UpdateDecorations(); };
            IsVisibleChanged += delegate { UpdateDecorations(); };
            Navigation.SizeChanged += delegate { PositionMarker(false); };
            RailButtons.SizeChanged += delegate { PositionMarker(false); };
            HomeView.IsVisibleChanged += delegate
            {
                UpdateDecorations();
                if (!HomeView.IsVisible) ClearRecentSessions();
            };
            IsVisibleChanged += delegate
            {
                if (IsLoaded && IsVisible && HomeView.IsVisible) LoadRecentSessions();
            };
            SystemParameters.StaticPropertyChanged += OnSystemDisplayChanged;
            Closed += delegate
            {
                SystemParameters.StaticPropertyChanged -= OnSystemDisplayChanged;
                bridgeTimer?.Stop();
                bridgeTimer = null;
                bridgeLifetime.Cancel();
            };
            DisplayOptions.Restore(this);
            UpdateFrame();
            if (DisplayOptions.CompactRail) ToggleRail(null, null);
            RecentTools.AddHandler(Button.ClickEvent, new RoutedEventHandler((_, e) =>
            {
                if (e.Source is Button b && b.Tag is string id) OpenModule(id);
            }));
            Activated += delegate { if (Theme.RefreshSystem()) { ApplyTheme(); SetActive(activeId); } };
            PreviewKeyDown += (sender, e) =>
            {
                if (activeId == "home" && draft != null && e.Key == System.Windows.Input.Key.Escape)
                { e.Handled = true; if (dragTile != null) EndToolDrag(); else CloseToolEditor(); return; }
                if (activeId != "home" && e.Key == System.Windows.Input.Key.Escape &&
                    !e.Handled && e.OriginalSource is not System.Windows.Controls.Primitives.TextBoxBase)
                { e.Handled = true; ShowHome(); return; }
                if (e.Key != System.Windows.Input.Key.K ||
                    System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control) return;
                e.Handled = true;
                if (!e.IsRepeat) ShowCommands();
            };
            ApplyTheme();
            RenderHomeTools();
            Motion.Attach(HealthAction);
            Motion.Attach(RecentToggle);
            Motion.Attach(FindSessionButton);
            WorkspaceSurface.SizeChanged += (sender, e) =>
            {
                double rowHeight = Math.Clamp(Math.Floor((e.NewSize.Height - 265) / 11), 29, 36);
                foreach (UIElement element in Navigation.Children)
                    if (element is Button button && button.Tag is string) button.Height = rowHeight;
                ResizeHomeTools();
            };
            controller = new DesktopController(this);
            ApplyWallpaper();
            SetupWallpaperMenu();
            Loaded += delegate
            {
                if (startDesktopServices && appTray == null) SetupAppTray();
                string start = "home";
                foreach (string arg in Environment.GetCommandLineArgs())
                    if (arg.StartsWith("--page=", StringComparison.OrdinalIgnoreCase)) start = arg.Substring(7);
                if (string.IsNullOrEmpty(start) || start == "home") { SetActive("home"); RefreshHome(); }
                else { controller.RefreshState(); OpenModule(start); }
                if (HomeView.IsVisible) RevealHome();
                if (!startDesktopServices) return;
                StartBridgePill();
                BackupSchedule.Start(this);
            };
        }

        private void UpdateFrame()
        {
            bool full = WindowState == WindowState.Maximized;
            WindowFrame.Margin = full ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            MaximizeWindow.Content = full ? "\uE923" : "\uE922";
            MaximizeWindow.SetResourceReference(ToolTipProperty, full ? "RestoreLabel" : "MaximizeLabel");
        }

        private void Pin_Click(object sender, RoutedEventArgs e)
        {
            Topmost = !Topmost;
            PinWindow.Content = Topmost ? "\uE77A" : "\uE718";
            PinWindow.SetResourceReference(ToolTipProperty, Topmost ? "UnpinWindowLabel" : "PinWindowLabel");
            PinWindow.SetResourceReference(Control.ForegroundProperty, Topmost ? "AccentInkBrush" : "InkBrush");
            if (Topmost) PinWindow.SetResourceReference(Control.BackgroundProperty, "RowSelection");
            else PinWindow.ClearValue(Control.BackgroundProperty);
        }

        private void Minimize_Click(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
        private void Maximize_Click(object sender, RoutedEventArgs e)
        {
            if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
            else SystemCommands.MaximizeWindow(this);
        }
        private void Hide_Click(object sender, RoutedEventArgs e) => Close();

        private void ApplyTheme()
        {
            Resources[typeof(Button)] = FindResource("ActionStyle");
            if (Theme.Current == ThemeKind.BA)
                FullRail.Resources[typeof(Button)] = FindResource("RailActionStyle");
            else
                FullRail.Resources.Remove(typeof(Button));
            UpdateDecorations();
        }

        private string S(string key)
        {
            object value = TryFindResource(key);
            return value == null ? key : value.ToString();
        }

        private void RefreshHome()
        {
            ClearRecentSessions();
            UpdateRecentToggle();
            FooterProfile.Text = L.IsEnglish ? "Profile not found" : "未找到配置目录";
            FooterDsh.Text = "DSH: " + (DshEnvironment.InstalledVersion ?? "—");
            int request = ++healthRequest;
            HealthDot.Fill = Brushes.SlateGray;
            HealthText.Text = L.IsEnglish ? "Profile unavailable" : "配置不可用";
            try
            {
                controller.RefreshState();
                ProfileSnapshot snapshot = controller.Snapshot;
                if (snapshot == null)
                {
                    StatDshValue.Text = "—";
                    StatBackupValue.Text = "—";
                    StatSafetyValue.Text = "—";
                    return;
                }

                StatDshValue.Text = L.IsEnglish ? snapshot.DshProcessCount.ToString() : snapshot.DshProcessCount + " 个";
                StatBackupValue.Text = L.IsEnglish ? snapshot.BackupCount.ToString() : snapshot.BackupCount + " 份";
                StatSafetyValue.Text = snapshot.SafeMode ? S("StatSafeOn") : S("StatNormal");
                if (controller.Store != null) FooterProfile.Text = controller.Store.ProfileDir;
                LoadRecentSessions();
                if (controller.Store != null) _ = CheckHealth(controller.Store, request);
            }
            catch
            {
                StatDshValue.Text = "—";
                StatBackupValue.Text = "—";
                StatSafetyValue.Text = "—";
            }
        }

        private int healthRequest;
        private async Task CheckHealth(ManifestStore store, int request)
        {
            HealthText.Text = L.IsEnglish ? "Checking DSH…" : "正在检查 DSH…";
            try
            {
                var summary = await Task.Run(() => new DiagnosisSummary(store.Diagnose()));
                if (request != healthRequest) return;
                HealthDot.Fill = summary.Errors > 0 ? Brushes.Crimson : summary.Warnings > 0 ? Brushes.DarkOrange : Brushes.SeaGreen;
                HealthText.Text = L.IsEnglish
                    ? $"{summary.Errors} error{(summary.Errors == 1 ? "" : "s")} · {summary.Warnings} warning{(summary.Warnings == 1 ? "" : "s")}"
                    : $"{summary.Errors} 个错误 · {summary.Warnings} 个警告";
                Motion.Enter(HealthText, 3);
            }
            catch
            {
                if (request == healthRequest) HealthText.Text = L.IsEnglish ? "Check failed · Retry in diagnostics" : "检查未完成，请重试";
            }
        }

        internal void NavigateToTool(string id, bool? workspace = null) => OpenModule(id, workspace);

        private void Profile_Click(object sender, RoutedEventArgs e)
        {
            if (controller.Store == null) OpenModule("repair");
            else controller.OpenFolder(controller.Store.ProfileDir);
        }

        private void ToggleRail(object sender, RoutedEventArgs e)
        {
            bool compact = FullRail.Visibility == Visibility.Visible;
            DisplayOptions.CompactRail = compact;
            FullRail.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            NarrowRail.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            RailWidth.Width = new GridLength(compact ? 64 : 220);
            BrandRail.Width = RailWidth.Width.Value;
            Motion.Enter(compact ? NarrowRail : FullRail, 3);
            SetActive(activeId);
        }

        private void RenderRail()
        {
            RailButtons.Children.Clear();
            void Add(object content, string title, RoutedEventHandler handler, string id = null)
            {
                var b = new Button { Content = content, Tag = id, ToolTip = title, Height = 34,
                    Padding = new Thickness(0), Margin = new Thickness(0,0,0,3) };
                System.Windows.Automation.AutomationProperties.SetName(b, title);
                if (Theme.Current == ThemeKind.BA)
                {
                    b.SetResourceReference(StyleProperty, "NavButtonStyle");
                    b.HorizontalContentAlignment = HorizontalAlignment.Center;
                }
                SetRailSelection(b, id != null && id == activeId);
                b.Click += handler;
                RailButtons.Children.Add(b);
            }
            object ActionIcon(string fallback, string glyph)
            {
                if (Theme.Current != ThemeKind.BA) return fallback;
                if (glyph.StartsWith("Icon.", StringComparison.Ordinal))
                    return new Image { Source = (ImageSource)FindResource(glyph), Width = 20, Height = 20 };
                return new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16, Text = glyph };
            }
            Add(ActionIcon("☰", "\uE700"), S("ExpandRail"), ToggleRail);
            Add(ActionIcon("⌕", "\uE721"), S("QuickSearch"), Search_Click);
            foreach (var b in Navigation.Children.OfType<Button>())
            {
                if (b.Tag is not string id || b.Content is not StackPanel row) continue;
                var label = row.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? id;
                Add(new Image { Source = row.Children.OfType<Image>().First().Source, Width = 20, Height = 20 }, label, Nav_Click, id);
            }
            Add(ActionIcon("⚙", "Icon.settings"), S("SettingsLabel"), Settings_Click);
            Add(ActionIcon("⏻", "Icon.exit"), S("ExitLabel"), Exit_Click);
        }

        private static void SetRailSelection(Button button, bool active)
        {
            bool ba = Theme.Current == ThemeKind.BA;
            System.Windows.Controls.Primitives.Selector.SetIsSelected(button, ba && active);
            if (active && !ba) button.SetResourceReference(Control.BackgroundProperty, "SelectionBrush");
            else button.ClearValue(Control.BackgroundProperty);
        }

        private void SetActive(string id, bool animate = false)
        {
            bool changed = activeId != id;
            if (changed) shell.Display(id, "");
            // Resolve navigation from the logical tree even before WPF creates the control templates.
            foreach (UIElement child in Navigation.Children)
            {
                if (child is not Button button || button.Tag is not string page) continue;
                bool active = page == id;
                if (button.Content is StackPanel row && row.Children[0] is Image icon)
                {
                    string prefix = active && (Theme.Current is ThemeKind.Whale or ThemeKind.Classic or ThemeKind.Dark) ? "Selected." : "Icon.";
                    icon.SetResourceReference(Image.SourceProperty, prefix + (page == "home" ? "overview" : page));
                }
                button.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                SetRailSelection(button, active);
                button.SetResourceReference(Control.ForegroundProperty, active ? "ActiveNavInk" : "NavInk");
            }
            if (NarrowRail.Visibility == Visibility.Visible) RenderRail();
            PositionMarker(changed || animate);
        }

        private System.Collections.Generic.IReadOnlyList<string> recent => shell.Recent;

        private void RenderRecent()
        {
            RecentTools.Children.Clear();
            if (recent.Count == 0) return;
            RecentTools.Children.Add(new TextBlock { Text = L.IsEnglish ? "Recent" : "最近使用", VerticalAlignment = VerticalAlignment.Center });
            foreach (string id in recent)
            {
                var button = Navigation.Children.OfType<Button>().FirstOrDefault(b => Equals(b.Tag, id));
                if (button?.Content is not StackPanel row) continue;
                var label = row.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
                if (!string.IsNullOrEmpty(label)) RecentTools.Children.Add(new Button { Content = label, Tag = id,
                    Padding = new Thickness(7,2,7,2), Margin = new Thickness(6,0,0,0), FontSize = 12, Height = 24 });
            }
        }

        private void RevealHome()
        {
            Motion.Reveal(OverviewBanner, returning: true);
            Motion.Reveal(HealthAction, 1, true);
            int order = 2;
            foreach (FrameworkElement tile in HomeTools.Children)
                Motion.Reveal(tile, order++, true);
        }

        private void ShowHome()
        {
            PageHost.Content = null;
            ModuleView.Visibility = Visibility.Collapsed;
            HomeView.Visibility = Visibility.Visible;
            RenderRecent();
            RevealHome();
            HomeToolsScroll.ScrollToTop();
            SetActive("home");
            RefreshHome();
        }

        internal bool OpenLinkedSession(string id, SessionLink expected = null, string expectedProfile = null)
        {
            if (exiting || !IsLoaded || !IsEnabled || System.Windows.Interop.ComponentDispatcher.IsThreadModal ||
                !SessionLink.Valid(id)) return false;
            ShowMainWindow();
            if (draft != null || SessionEditPage.Busy(controller))
            {
                ShowNotice(L.IsEnglish ? "Finish editing or save your draft before switching." : "请先处理当前草稿或等待编辑完成，再切换会话。");
                return false;
            }
            var profile = controller.Store?.ProfileDir;
            try
            {
                if (!string.IsNullOrEmpty(profile) && (expectedProfile == null ||
                    string.Equals(profile, expectedProfile, StringComparison.OrdinalIgnoreCase)))
                {
                    var target = SessionDirectory.Locate(profile, id);
                    if (target != null && (expected == null || target == expected))
                    {
                        OpenModule("sessionedit", false, target);
                        return true;
                    }
                }
            }
            catch (Exception error) when (error is System.IO.IOException or InvalidOperationException or
                UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or System.IO.InvalidDataException)
            {
                ShowNotice(L.IsEnglish ? "Could not read the workspace index." : "无法读取工作区索引，请检查当前配置。");
                return false;
            }
            ShowNotice(L.IsEnglish ? "No unique local match. Check the session and profile." : "未找到唯一匹配的本地会话，请检查配置和会话位置。");
            return false;
        }

        private void OpenModule(string id, bool? workspace = null, SessionLink link = null)
        {
            try
            {
                string title;
                int ticket = -1;
                var next = PageFactory.Create(id, controller, delegate { if (shell.IsCurrent(ticket)) OpenModule(id); }, out title, workspace, link);
                PageHost.Content = next;
                ModuleIcon.SetResourceReference(Image.SourceProperty, "TitleIcon." + id);
                healthRequest++;
                if (draft != null) CloseToolEditor();
                HomeView.Visibility = Visibility.Collapsed;
                ModuleView.Visibility = Visibility.Visible;
                Motion.Reset(ModuleTitle);
                Motion.Reset(PageHost);
                if (activeId != id)
                {
                    Motion.Reveal(ModuleTitle);
                    Motion.Reveal(PageHost, 2);
                }
                bool navigating = activeId != id;
                ticket = shell.Display(id, title);
                SetActive(id, navigating);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.ToString(), "Module failed to load", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>Called from the HUD header's 设置 button: bring this window up and show the HUD settings.</summary>
        public void OpenHudSettings()
        {
            try
            {
                if (!IsVisible) Show();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
                OpenModule("hud");
            }
            catch { }
        }

        private void Nav_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string id = button == null ? "home" : button.Tag as string;
            if (string.IsNullOrEmpty(id) || id == "home") ShowHome();
            else if (id != activeId) OpenModule(id);
        }

        private void Module_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            string id = button == null ? string.Empty : button.Tag as string;
            if (!string.IsNullOrEmpty(id)) OpenModule(id);
        }

        private async void HudCard_Click(object sender, RoutedEventArgs e)
        {
            await HudLauncher.TryOpenAsync(this, CurrentProfile());
        }

        private void Link_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch { }
            e.Handled = true;
        }
        private void Back_Click(object sender, RoutedEventArgs e)
        {
            ShowHome();
        }

        private string CurrentProfile()
        {
            return (controller.Store == null || string.IsNullOrEmpty(controller.Store.ProfileDir))
                ? BridgeInstaller.DefaultProfile : controller.Store.ProfileDir;
        }

        private DispatcherTimer bridgeTimer;
        private readonly CancellationTokenSource bridgeLifetime = new();
        private bool bridgeChecking;

        private SettingsWindow settingsWindow;

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            if (settingsWindow == null || !settingsWindow.IsLoaded)
            {
                settingsWindow = new SettingsWindow(
                    delegate { ReloadForLanguage(); },
                    delegate { OpenModule("about"); });
                settingsWindow.ThemeChanged += delegate
                {
                    ApplyTheme();
                    UpdateLayout();
                    SetActive(activeId);
                };
                settingsWindow.Closed += delegate { settingsWindow = null; };
                settingsWindow.Show();
            }
            else
            {
                settingsWindow.Activate();
            }
        }

        private void StartBridgePill()
        {
            if (bridgeTimer != null || bridgeLifetime.IsCancellationRequested) return;
            bridgeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            bridgeTimer.Tick += async delegate { await RefreshBridgePill(); };
            bridgeTimer.Start();
            _ = RefreshBridgePill();
        }

        private async Task RefreshBridgePill()
        {
            if (bridgeChecking || bridgeLifetime.IsCancellationRequested) return;
            bridgeChecking = true;
            try
            {
                string profile = CurrentProfile();
                BridgeState state = await BridgeProbe.CheckAsync(profile, bridgeLifetime.Token);
                if (bridgeLifetime.IsCancellationRequested ||
                    !string.Equals(profile, CurrentProfile(), StringComparison.OrdinalIgnoreCase)) return;
                if (state == BridgeState.Running)
                {
                    BridgeDot.Fill = new SolidColorBrush(Color.FromRgb(34, 197, 94));
                    BridgePillText.Text = L.IsEnglish ? "Bridge: online" : "桥接插件：运行中";
                }
                else if (state == BridgeState.Stopped)
                {
                    BridgeDot.Fill = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                    BridgePillText.Text = L.IsEnglish ? "Bridge: offline" : "桥接插件：未运行";
                }
                else
                {
                    BridgeDot.Fill = new SolidColorBrush(Color.FromRgb(156, 163, 175));
                    BridgePillText.Text = L.IsEnglish ? "Bridge: not installed" : "桥接插件：未安装";
                }
                BridgePill.SetResourceReference(Border.BackgroundProperty, "RowSelection");
                BridgePillText.SetResourceReference(TextBlock.ForegroundProperty, "InkBrush");
                BridgeHint.Text = L.IsEnglish ? "Click to install offline" : "点击桥接状态即可离线安装";
                BridgeHint.Visibility = state == BridgeState.NotInstalled ? Visibility.Visible : Visibility.Collapsed;
            }
            catch { }
            finally { bridgeChecking = false; }
        }

        private void ReloadForLanguage()
        {
            string current = activeId;
            PageHost.Content = null;
            if (string.IsNullOrEmpty(current) || current == "home")
            {
                HomeView.Visibility = Visibility.Visible;
                ModuleView.Visibility = Visibility.Collapsed;
                RenderRecent();
                SetActive("home");
                RefreshHome();
            }
            else
            {
                controller.RefreshState();
                OpenModule(current);
            }
        }

        // ---- wallpaper easter egg: drop an image on the home page ---------------------

        private static readonly string[] WallpaperExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        private static string WallpaperDirectory
        {
            get { return BridgeClient.StateDirectory; }
        }

        private static string FindWallpaperFile()
        {
            try
            {
                foreach (string ext in WallpaperExtensions)
                {
                    string path = System.IO.Path.Combine(WallpaperDirectory, "wallpaper" + ext);
                    if (System.IO.File.Exists(path)) return path;
                }
            }
            catch { }
            return null;
        }

        private void ApplyWallpaper()
        {
            try
            {
                string path = FindWallpaperFile();
                if (path == null)
                {
                    WallpaperImage.Source = null;
                    WallpaperImage.Visibility = Visibility.Collapsed;
                    WallpaperVeil.Visibility = Visibility.Collapsed;
                    return;
                }
                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path);
                bitmap.EndInit();
                bitmap.Freeze();
                WallpaperImage.Source = bitmap;
                WallpaperImage.Visibility = Visibility.Visible;
                WallpaperVeil.Visibility = Visibility.Visible;
            }
            catch
            {
                WallpaperImage.Source = null;
                WallpaperImage.Visibility = Visibility.Collapsed;
                WallpaperVeil.Visibility = Visibility.Collapsed;
            }
        }

        private void SetupWallpaperMenu()
        {
            MenuItem removeWallpaper = new MenuItem { Header = "移除壁纸" };
            removeWallpaper.Click += delegate
            {
                try
                {
                    foreach (string ext in WallpaperExtensions) System.IO.File.Delete(System.IO.Path.Combine(WallpaperDirectory, "wallpaper" + ext));
                }
                catch { }
                ApplyWallpaper();
            };
            MenuItem chooseWallpaper = new MenuItem { Header = "选择壁纸图片…" };
            chooseWallpaper.Click += delegate
            {
                Microsoft.Win32.OpenFileDialog dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "选择壁纸图片",
                    Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|所有文件|*.*"
                };
                if (dialog.ShowDialog(this) == true) ApplyWallpaperFile(dialog.FileName);
            };
            ContextMenu menu = new ContextMenu();
            menu.Items.Add(chooseWallpaper);
            menu.Items.Add(removeWallpaper);
            menu.Opened += delegate { removeWallpaper.IsEnabled = FindWallpaperFile() != null; };
            HomeView.ContextMenu = menu;
        }

        private void ApplyWallpaperFile(string file)
        {
            try
            {
                string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
                System.IO.Directory.CreateDirectory(WallpaperDirectory);
                if (Array.IndexOf(WallpaperExtensions, ext) < 0) throw new System.IO.InvalidDataException("不支持的图片类型。");
                string target = System.IO.Path.Combine(WallpaperDirectory, "wallpaper" + ext);
                string temp = target + "." + Guid.NewGuid().ToString("N");
                try
                {
                    System.IO.File.Copy(file, temp);
                    using (var input = System.IO.File.OpenRead(temp))
                        BitmapDecoder.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    System.IO.File.Move(temp, target, true);
                }
                finally { System.IO.File.Delete(temp); }
                foreach (string other in WallpaperExtensions)
                    if (other != ext) System.IO.File.Delete(System.IO.Path.Combine(WallpaperDirectory, "wallpaper" + other));
                ApplyWallpaper();
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "壁纸设置失败：" + error.Message, "DSH 工具箱", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ---- app tray: the close button minimizes here so notifications keep working ----------

        private static System.Drawing.Icon AppIcon()
        {
            try
            {
                string exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                if (icon != null) return icon;
            }
            catch { }
            return System.Drawing.SystemIcons.Application;
        }

        private void SetupAppTray()
        {
            try
            {
                appTray = new System.Windows.Forms.NotifyIcon();
                appTray.Icon = AppIcon();
                appTray.Text = "DSH 工具箱";
                System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
                menu.Items.Add("打开主窗口", null, delegate { ShowMainWindow(); });
                menu.Items.Add("显示 / 隐藏悬浮窗", null, delegate { HudWindow.ToggleHudVisibility(); });
                menu.Items.Add("切换点击穿透", null, delegate { HudWindow.ToggleClickThroughIfAny(); });
                menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
                menu.Items.Add("退出 DSH 工具箱", null, delegate { ExitApplication(); });
                appTray.ContextMenuStrip = menu;
                appTray.DoubleClick += delegate { ShowMainWindow(); };
                appTray.Visible = true;
            }
            catch { }
        }

        private void ShowMainWindow()
        {
            try
            {
                if (!IsVisible) Show();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
            }
            catch { }
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            ExitApplication();
        }

        private void ExitApplication()
        {
            exiting = true;
            try { if (appTray != null) { appTray.Visible = false; appTray.Dispose(); appTray = null; } } catch { }
            try { Application.Current.Shutdown(); } catch { }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            DisplayOptions.Save(this);
            if (!exiting)
            {
                e.Cancel = true;
                Hide();
                try { if (appTray != null) appTray.ShowBalloonTip(2000, "DSH 工具箱", "已最小化到托盘，仍在后台接收通知；右键托盘图标可退出。", System.Windows.Forms.ToolTipIcon.None); } catch { }
                return;
            }
            try { if (appTray != null) { appTray.Visible = false; appTray.Dispose(); appTray = null; } } catch { }
            base.OnClosing(e);
        }
    }
}
