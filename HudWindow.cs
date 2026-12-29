using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DshExternalTools;

namespace WpfShell
{
    /// <summary>
    /// Semi-transparent always-on-top HUD that mirrors the current DSH
    /// conversation and carries a one-line prompt box. Text comes from the
    /// bridge plugin; the same bridge sends the line back into DSH.
    /// </summary>
    public partial class HudWindow : Window
    {
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int index, int value);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int HotkeyBase = 0x4A31;

        private readonly BridgeClient bridge = BridgeService.Client;
        private readonly SolidColorBrush shellBrush = new SolidColorBrush(Color.FromArgb(224, 17, 24, 39));
        private readonly TextBlock statusText;
        private readonly StackPanel conversationPanel;
        private readonly ScrollViewer scroll;
        private readonly TextBox inputBox;
        private readonly SessionComposer composer;
        private readonly Border composerHost;
        private readonly TextBlock sessionLabel;
        private List<HudSessionItem> sessionItems = new List<HudSessionItem>();
        private readonly List<Entry> entries = new List<Entry>();
        private System.Windows.Forms.NotifyIcon tray;
        private readonly HudViewModel hudState = new();
        private string currentSessionId
        {
            get => hudState.SessionId;
            set { if (value != hudState.SessionId) currentLogPath = null; hudState.Select(value); }
        }
        private string currentLogPath;
        private bool clickThrough;
        private bool notifyEnabled = true;
        private int detail = 2;
        private Color textColor = Color.FromRgb(229, 231, 235);
        private Color backgroundColor = Color.FromRgb(17, 24, 39);
        private int textDepth = 100;
        private bool transparentBackground;
        private bool showProgress = true;
        private bool collapseTools;
        private bool showTaskTree = true;
        private bool taskTreeCollapsed;
        private bool steerByDefault;
        private bool followDsh;
        private bool zebraStripes = true;
        private MenuItem collapseToolsItem;
        private Dictionary<string, string> partColors = new Dictionary<string, string>();
        private readonly Dictionary<string, string> timelineBySession = new Dictionary<string, string>();
        private StackPanel progressPanel;
        private TextBlock progressLabel;
        private System.Windows.Controls.ProgressBar progressBar;
        private StackPanel taskTreePanel;
        private StackPanel taskTreeBody;
        private Button taskTreeToggleButton;
        private TextBlock titleText;
        private Border shellBorder;
        private readonly List<Button> hudButtons = new List<Button>();
        private bool manualSession;
        private double opacity = 0.88;
        private double fontSize = 12;
        private IntPtr hwnd;
        private Button fullscreenButton;
        private Edge resizeEdge;
        private Point resizeStart;
        private double resizeStartWidth, resizeStartHeight, resizeStartLeft, resizeStartTop;

        private enum Edge { None, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

        private sealed class Entry
        {
            public string Kind = "ai";
            public string Role;
            public string Name = "";
            private string text = "";
            private StringBuilder streamedText;
            public string Text
            {
                get => streamedText?.ToString() ?? text;
                set { text = value ?? ""; streamedText = null; }
            }

            public void Append(string delta)
            {
                if (string.IsNullOrEmpty(delta)) return;
                streamedText ??= new StringBuilder(text);
                streamedText.Append(delta);
            }

            public string DisplayText(bool collapseTools)
            {
                if (collapseTools && Kind == "tool") return " …";
                int length = streamedText?.Length ?? text.Length;
                int leadingLimit = Kind == "tool" ? 260 : Kind == "result" ? 900 : Kind == "think" ? 1600 : int.MaxValue;
                bool tail = length <= leadingLimit;
                int limit = tail ? 700 : leadingLimit;
                if (length <= limit) return Text;
                int start = tail ? length - limit : 0;
                string portion = streamedText != null ? streamedText.ToString(start, limit) : text.Substring(start, limit);
                return tail ? "…" + portion : portion + "…";
            }
            public bool Done;
        }

        private sealed class HudSessionItem
        {
            public string Id;
            public string Title;
            public string LogPath;
            public DateTime Modified;

            public string Display
            {
                get
                {
                    string title = string.IsNullOrWhiteSpace(Title) ? "未命名会话" : Title;
                    if (title.Length > 26) title = title.Substring(0, 26) + "…";
                    return title + "  ·  " + Modified.ToString("MM-dd HH:mm");
                }
            }

            public override string ToString() { return Display; }
        }

        public HudWindow()
        {
            Title = "DSH 工具箱 · 悬浮窗";
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            Width = 520;
            Height = 250;
            MinWidth = 360;
            MinHeight = 150;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            TryRestoreSettings();

            Grid grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 4), Background = Brushes.Transparent };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.MouseLeftButtonDown += delegate { try { DragMove(); SnapToWorkArea(); } catch (InvalidOperationException) { } };
            var heading = new DockPanel { ClipToBounds = true };
            var badge = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 6, 0) };
            badge.SetResourceReference(Image.SourceProperty, "Icon.hud");
            badge.SetResourceReference(VisibilityProperty, "IconVisibility");
            heading.Children.Add(badge);
            titleText = new TextBlock
            {
                Text = "DSH 工具箱 · 悬浮窗",
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleText.TextTrimming = TextTrimming.CharacterEllipsis;
            statusText = new TextBlock
            {
                Text = "连接中…",
                Foreground = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
                FontSize = 11,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(statusText, Dock.Right);
            heading.Children.Add(statusText);
            heading.Children.Add(titleText);
            header.Children.Add(heading);

            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
            Button settingsButton = SmallButton("\uE713", OpenHudSettings);
            settingsButton.FontFamily = new FontFamily("Segoe MDL2 Assets");
            settingsButton.FontSize = 14;
            settingsButton.ToolTip = L.IsEnglish ? "HUD settings" : "悬浮窗设置";
            System.Windows.Automation.AutomationProperties.SetName(settingsButton, (string)settingsButton.ToolTip);
            Button switchSession = SmallButton("切换会话", delegate { OpenSessionPicker(); });
            buttons.Children.Add(switchSession);
            Button through = SmallButton("穿透", delegate { SetClickThrough(!clickThrough); });
            fullscreenButton = SmallButton("全屏", delegate { ToggleFullscreen(); });
            buttons.Children.Add(fullscreenButton);
            Button close = SmallButton("关闭", delegate { Close(); });
            buttons.Children.Add(through);
            buttons.Children.Add(settingsButton);
            buttons.Children.Add(close);
            hudButtons.Add(settingsButton);
            hudButtons.Add(switchSession);
            hudButtons.Add(through);
            hudButtons.Add(fullscreenButton);
            hudButtons.Add(close);
            var more = SmallButton("⋯", ShowHudActions);
            more.ToolTip = L.IsEnglish ? "Compact view, sessions and replies" : "迷你模式、多会话、快捷回复";
            hudButtons.Add(more);
            buttons.Children.Insert(0, more);
            moreButton = more;
            Grid.SetColumn(buttons, 1);
            header.Children.Add(buttons);
            grid.Children.Add(header);

            sessionLabel = new TextBlock
            {
                Margin = new Thickness(0, 0, 0, 4),
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Text = "当前会话：—"
            };
            Grid.SetRow(sessionLabel, 1);
            grid.Children.Add(sessionLabel);

            // Task-tree top area: progress bar first, the tree below it (both switchable in the HUD settings).
            StackPanel timelineArea = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
            progressPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 2), Visibility = Visibility.Collapsed };
            progressLabel = new TextBlock
            {
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                Margin = new Thickness(0, 0, 0, 2),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            progressBar = new System.Windows.Controls.ProgressBar
            {
                Height = 6,
                Minimum = 0,
                Maximum = 100,
                BorderThickness = new Thickness(0),
                Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                Foreground = new SolidColorBrush(Color.FromRgb(96, 165, 250))
            };
            progressPanel.Children.Add(progressLabel);
            progressPanel.Children.Add(progressBar);
            timelineArea.Children.Add(progressPanel);

            taskTreePanel = new StackPanel { Margin = new Thickness(0, 0, 0, 2), Visibility = Visibility.Collapsed };
            taskTreeToggleButton = SmallButton("任务树 ▾", delegate { ToggleTaskTree(); });
            taskTreeToggleButton.HorizontalAlignment = HorizontalAlignment.Left;
            taskTreePanel.Children.Add(taskTreeToggleButton);
            taskTreeBody = new StackPanel();
            ScrollViewer taskScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 150,
                Content = taskTreeBody
            };
            taskTreePanel.Children.Add(taskScroll);
            timelineArea.Children.Add(taskTreePanel);
            Grid.SetRow(timelineArea, 2);
            grid.Children.Add(timelineArea);

            scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 4, 0)
            };
            conversationPanel = new StackPanel();
            var options = new ContextMenu();
            collapseToolsItem = new MenuItem
            {
                Header = DshExternalTools.L.IsEnglish ? "Collapse tool output" : "折叠工具参数和结果",
                IsCheckable = true,
                IsChecked = collapseTools
            };
            collapseToolsItem.Click += delegate
            {
                collapseTools = collapseToolsItem.IsChecked;
                HudPrefs p = HudPrefs.Load();
                p.CollapseTools = collapseTools;
                p.Save();
                Render();
            };
            options.Items.Add(collapseToolsItem);
            conversationPanel.ContextMenu = options;
            scroll.Content = conversationPanel;
            Grid.SetRow(scroll, 4);
            grid.Children.Add(scroll);

            composer = new SessionComposer { SteerByDefault = steerByDefault };
            inputBox = composer.Input;
            composer.Submitted += (id, text) => { if (hudState.IsCurrentSession(id)) { hudState.CurrentLiveEvent(); AddEntry(HudLabel("你", "You"), text, true); } };
            composerHost = new Border { Child = composer };
            Grid.SetRow(composerHost, 5);
            grid.Children.Add(composerHost);
            AttachMonitor(grid, timelineArea);

            shellBorder = new Border
            {
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(8),
                Padding = new Thickness(12, 8, 12, 10),
                Background = shellBrush,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = grid
            };
            var shadow = new Border {
                CornerRadius = shellBorder.CornerRadius, Margin = shellBorder.Margin,
                BorderBrush = shellBrush, BorderThickness = new Thickness(4),
                IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect {
                    BlurRadius = 10, ShadowDepth = 2, Direction = 270, Opacity = 0.55, Color = Colors.Black
                }
            };
            Content = new Grid { Children = { shadow, shellBorder } };
            StateChanged += delegate {
                bool full = WindowState == WindowState.Maximized;
                shadow.Visibility = full ? Visibility.Collapsed : Visibility.Visible;
                shellBorder.Margin = new Thickness(full ? 0 : 8);
                shellBorder.CornerRadius = new CornerRadius(full ? 0 : 5);
            };
            AttachApprovals(grid);
            ApplyOpacity();

            HudPrefs.Saved += OnPrefsSaved;
            LoadSessions();

            bridge.EventReceived += OnBridgeEventThread;
            bridge.ConnectionChanged += OnBridgeConnectionChanged;
            UpdateStatus(); // the client may already be connected before this window exists

            // The main window owns the single app tray icon; a standalone --hud run keeps its own.
            if (!(Application.Current != null && Application.Current.MainWindow is MainWindow)) SetupTray();
            SourceInitialized += OnSourceReady;
            Closed += delegate { teardown(); };
            PreviewMouseLeftButtonDown += WindowPreviewMouseDown;
            PreviewMouseMove += WindowPreviewMouseMove;
            PreviewMouseLeftButtonUp += WindowPreviewMouseUp;
            StateChanged += delegate { UpdateFullscreenButton(); };
        }

        private static HudWindow instance;

        internal bool ComposerEnabled => composerHost.IsEnabled;

        public static bool HasHud { get { return instance != null && instance.IsLoaded; } }

        /// <summary>App-tray helper: show/activate the HUD, or toggle its visibility if it is already open.</summary>
        public static void ToggleHudVisibility()
        {
            if (instance == null || !instance.IsLoaded) { ShowOrActivate(); return; }
            instance.ToggleShow();
        }

        /// <summary>App-tray helper: toggle click-through on the open HUD (no-op when there is none).</summary>
        public static void ToggleClickThroughIfAny()
        {
            if (instance != null && instance.IsLoaded) instance.ToggleClickThrough();
        }

        /// <summary>Single HUD: repeated clicks reuse the same window instead of opening duplicates.</summary>
        public static HudWindow ShowOrActivate()
        {
            if (instance != null && instance.IsLoaded)
            {
                if (!instance.IsVisible) instance.Show();
                if (instance.WindowState == WindowState.Minimized) instance.WindowState = WindowState.Normal;
                instance.Activate();
                return instance;
            }
            instance = new HudWindow();
            instance.Closed += delegate { instance = null; };
            instance.Show();
            return instance;
        }

        private static Button SmallButton(string text, Action click)
        {
            Button button = new Button
            {
                Content = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6, 2, 6, 2),
                Cursor = Cursors.Hand
            };
            button.SetResourceReference(StyleProperty, "HudButton");
            Motion.Attach(button);
            button.Click += delegate { click(); };
            return button;
        }

        private void OnBridgeConnectionChanged()
        {
            try { Dispatcher.BeginInvoke(new Action(() => {
                if (hudState.Closed) return;
                UpdateStatus();
                if (bridge.Connected) RequestTimelineForCurrent();
            })); } catch { }
        }

        private void ApplyOpacity()
        {
            Color c = backgroundColor;
            byte alpha = transparentBackground ? (byte)0 : (byte)Math.Max(60, Math.Min(255, opacity * 255));
            shellBrush.Color = Color.FromArgb(alpha, c.R, c.G, c.B);
            inputBox.FontSize = fontSize;
            ApplyChromeColors();
            Render();
        }

        private Brush PartBrush(string key, Brush fallback)
        {
            string hex;
            if (partColors != null && partColors.TryGetValue(key, out hex))
            {
                Color? parsed = HudColors.TryParse(hex);
                if (parsed.HasValue) return new SolidColorBrush(parsed.Value);
            }
            return fallback;
        }

        /// <summary>Fixed chrome (title, buttons, hints, input) flips light/dark with the background unless a part colour overrides it.</summary>
        private void ApplyChromeColors()
        {
            Color on = HudColors.ReadableOn(backgroundColor);
            Brush onBrush = new SolidColorBrush(on);
            if (titleText != null) titleText.Foreground = PartBrush("title", onBrush);
            composer.SetValue(TextElement.ForegroundProperty, PartBrush("hint", onBrush));
            if (sessionLabel != null) sessionLabel.Foreground = PartBrush("session", new SolidColorBrush(HudColors.Mix(on, backgroundColor, 85)));
            Brush buttonBrush = PartBrush("button", onBrush);
            foreach (Button button in hudButtons) button.Foreground = buttonBrush;
            inputBox.Foreground = PartBrush("inputText", onBrush);
            inputBox.CaretBrush = inputBox.Foreground;
            inputBox.Background = PartBrush("inputBg", new SolidColorBrush(Color.FromArgb(30, on.R, on.G, on.B)));
            inputBox.BorderBrush = PartBrush("inputBorder", new SolidColorBrush(Color.FromArgb(80, on.R, on.G, on.B)));
            if (shellBorder != null) shellBorder.BorderBrush = PartBrush("border", new SolidColorBrush(Color.FromArgb(60, on.R, on.G, on.B)));
        }

        private static string LatestSessionId()
        {
            try
            {
                LoginSafe();
                SessionCatalog catalog = new SessionCatalog(DshExternalTools.DshEnvironment.HomeDir);
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                foreach (SessionWorkspaceInfo workspace in catalog.ListWorkspaces())
                {
                    foreach (SessionConversationInfo session in catalog.ListSessions(workspace.Id, false))
                    {
                        if (session.Modified > bestTime)
                        {
                            bestTime = session.Modified;
                            best = session.Id;
                        }
                    }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        private static void LoginSafe()
        {
        }

        private void SetupTray()
        {
            tray = new System.Windows.Forms.NotifyIcon();
            tray.Icon = LoadTrayIcon();
            tray.Text = "DSH 工具箱 · 悬浮窗";
            tray.Visible = true;
            System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("显示 / 隐藏悬浮窗 " + HudHotkeys.DescribeCurrent(HudPrefs.Load(), "toggle"), null, delegate { ToggleShow(); });
            menu.Items.Add("切换点击穿透", null, delegate { ToggleClickThrough(); });
            menu.Items.Add("退出悬浮窗", null, delegate { tray.Visible = false; Close(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ToggleShow(); };
            tray.BalloonTipClicked += delegate { HudLauncher.FocusDsh(); };
        }

        private static System.Drawing.Icon LoadTrayIcon()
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

        private void OnSourceReady(object sender, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            HwndSource source = HwndSource.FromHwnd(hwnd);
            if (source != null) source.AddHook(WndProc);
            RegisterHotkeys();
            if (clickThrough) ApplyClickThrough();
        }

        /// <summary>Registers all HUD hotkeys from hud.json (falls back to defaults).</summary>
        private void RegisterHotkeys()
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                HudPrefs prefs = HudPrefs.Load();
                for (int i = 0; i < HudHotkeys.All.Length; i++)
                {
                    UnregisterHotKey(hwnd, HotkeyBase + i);
                    HotkeySpec spec = HudHotkeys.Resolve(prefs, HudHotkeys.All[i]);
                    _ = RegisterHotKey(hwnd, HotkeyBase + i, (uint)spec.Mods, (uint)spec.Key);
                }
            }
            catch { }
        }

        private IntPtr WndProc(IntPtr hwndValue, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == 0x0312)
            {
                int index = wParam.ToInt32() - HotkeyBase;
                if (index >= 0 && index < HudHotkeys.All.Length)
                {
                    handled = true;
                    try { HandleHotkey(HudHotkeys.All[index].Id); } catch { }
                }
            }
            return IntPtr.Zero;
        }

        private void HandleHotkey(string id)
        {
            switch (id)
            {
                case "toggle":
                    if (clickThrough)
                    {
                        SetClickThrough(false);
                        Show();
                        Activate();
                    }
                    else
                    {
                        ToggleShow();
                    }
                    break;
                case "fullscreen": ToggleFullscreen(); break;
                case "through": ToggleClickThrough(); break;
                case "session": if (IsVisible) OpenSessionPicker(); break;
                case "fontUp": AdjustFont(1); break;
                case "fontDown": AdjustFont(-1); break;
                case "opacityUp": AdjustOpacity(0.05); break;
                case "opacityDown": AdjustOpacity(-0.05); break;
                case "collapse": ToggleTaskTree(); break;
                case "input": FocusHudInput(); break;
            }
        }

        /// <summary>Global hotkey: show/activate the HUD and put the caret in the input box (keyboard only).</summary>
        private void FocusHudInput()
        {
            try
            {
                if (!IsVisible) Show();
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Activate();
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    inputBox.Focus();
                    Keyboard.Focus(inputBox);
                    inputBox.CaretIndex = inputBox.Text.Length;
                }), System.Windows.Threading.DispatcherPriority.Input);
            }
            catch { }
        }

        private void AdjustFont(int delta)
        {
            fontSize = Math.Max(10, Math.Min(20, fontSize + delta));
            ApplyOpacity();
            SaveSettings();
        }

        private void AdjustOpacity(double delta)
        {
            opacity = Math.Max(0.3, Math.Min(1.0, Math.Round((opacity + delta) * 100) / 100));
            ApplyOpacity();
            SaveSettings();
        }

        private void ToggleFullscreen()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            UpdateFullscreenButton();
        }

        private void UpdateFullscreenButton()
        {
            if (fullscreenButton != null) fullscreenButton.Content = WindowState == WindowState.Maximized ? "还原" : "全屏";
        }

        private void ToggleShow()
        {
            if (IsVisible) Hide(); else { Show(); Activate(); }
        }

        private void ToggleClickThrough()
        {
            SetClickThrough(!clickThrough);
            try
            {
                if (clickThrough)
                    NativeNotifications.Show("点击穿透：开", "鼠标可以穿过悬浮窗；用「显示 / 隐藏」快捷键可恢复操作。", false);
                else
                    NativeNotifications.Show("点击穿透：关", "现在可以操作悬浮窗。", false);
            }
            catch { }
            if (IsVisible == false && clickThrough) Show();
        }

        private void SetClickThrough(bool value)
        {
            clickThrough = value;
            ApplyClickThrough();
            SaveSettings();
        }

        private void ApplyClickThrough()
        {
            if (hwnd == IntPtr.Zero) return;
            int style = GetWindowLong(hwnd, GWL_EXSTYLE);
            style = clickThrough ? (style | WS_EX_TRANSPARENT) : (style & ~WS_EX_TRANSPARENT);
            SetWindowLong(hwnd, GWL_EXSTYLE, style);
        }

        private readonly object eventGate = new object();
        private readonly Queue<BridgeEvent> pendingEvents = new Queue<BridgeEvent>();
        private bool eventDrainScheduled;
        private bool eventsClosed;
        private DispatcherTimer streamRenderTimer;

        private void OnBridgeEventThread(BridgeEvent ev)
        {
            lock (eventGate)
            {
                if (eventsClosed) return;
                pendingEvents.Enqueue(ev);
                if (eventDrainScheduled) return;
                eventDrainScheduled = true;
            }
            ScheduleEventDrain();
        }

        private void ScheduleEventDrain()
        {
            try
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(DrainEvents));
            }
            catch (InvalidOperationException)
            {
                lock (eventGate) { pendingEvents.Clear(); eventDrainScheduled = false; }
            }
        }

        private void DrainEvents()
        {
            // Yield to input and approval UI between batches while preserving event order.
            for (int i = 0; i < 128; i++)
            {
                BridgeEvent ev;
                lock (eventGate)
                {
                    if (eventsClosed || pendingEvents.Count == 0)
                    {
                        eventDrainScheduled = false;
                        return;
                    }
                    ev = pendingEvents.Dequeue();
                }
                OnBridgeEvent(ev);
            }
            lock (eventGate)
            {
                if (eventsClosed || pendingEvents.Count == 0)
                {
                    eventDrainScheduled = false;
                    return;
                }
            }
            ScheduleEventDrain();
        }

        private void RequestStreamRender()
        {
            if (streamRenderTimer == null)
            {
                streamRenderTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(33)
                };
                streamRenderTimer.Tick += delegate
                {
                    streamRenderTimer.Stop();
                    Render();
                };
            }
            if (!streamRenderTimer.IsEnabled) streamRenderTimer.Start();
        }

        /// <summary>Follow the latest streaming session unless the user pinned one via the picker.</summary>
        private bool FollowSession(BridgeEvent ev)
        {
            if (string.IsNullOrEmpty(ev.SessionId) || hudState.Closed) return false;
            if (string.IsNullOrEmpty(currentSessionId)) { currentSessionId = ev.SessionId; UpdateSessionLabel(); RequestTimelineForCurrent(); }
            if ((!manualSession || followDsh) && !composer.HasDraft && !string.IsNullOrEmpty(ev.SessionId) && ev.SessionId != currentSessionId)
            {
                currentSessionId = ev.SessionId;
                entries.Clear();
                UpdateSessionLabel();
                RequestTimelineForCurrent();
            }
            return ev.SessionId == currentSessionId;
        }

        private void OnBridgeEvent(BridgeEvent ev)
        {
            try
            {
                if (ev.Type == "toolbox-open-session") return;
                TrackActivity(ev);
                if (ev.Type == "assistant-delta" || ev.Type == "reasoning-delta" || ev.Type == "tool-call" || ev.Type == "tool-result")
                {
                    if (!FollowSession(ev)) return;
                    hudState.CurrentLiveEvent();
                    if (ev.Type == "assistant-delta")
                    {
                        Entry last = entries.Count > 0 ? entries[entries.Count - 1] : null;
                        if (last == null || last.Kind != "ai" || last.Done)
                        {
                            last = new Entry { Kind = "ai", Role = "AI" };
                            entries.Add(last);
                        }
                        last.Append(ev.Text);
                    }
                    else if (ev.Type == "reasoning-delta")
                    {
                        Entry last = entries.Count > 0 ? entries[entries.Count - 1] : null;
                        if (last == null || last.Kind != "think" || last.Done)
                        {
                            last = new Entry { Kind = "think", Role = "思考" };
                            entries.Add(last);
                        }
                        last.Append(ev.Text);
                    }
                    else if (ev.Type == "tool-call")
                    {
                        entries.Add(new Entry
                        {
                            Kind = "tool",
                            Name = string.IsNullOrEmpty(ev.Name) ? "tool" : ev.Name,
                            Text = ev.Arguments ?? "",
                            Done = true
                        });
                    }
                    else
                    {
                        string text = string.IsNullOrEmpty(ev.Error) ? (ev.Text ?? "") : "出错：" + ev.Error;
                        entries.Add(new Entry { Kind = "result", Text = text, Done = true });
                    }
                    TrimEntries();
                    RequestStreamRender();
                }
                else if (ev.Type == "turn-end")
                {
                    string reason = string.IsNullOrEmpty(ev.Reason) ? "completed" : ev.Reason;
                    if (hudState.IsCurrentSession(ev.SessionId)) { hudState.CurrentLiveEvent(); if (entries.Count > 0) entries[entries.Count - 1].Done = true; }
                    if (ev.SessionId == currentSessionId)
                    {
                        if (reason == "completed")
                        {
                            statusText.Text = "任务完成 · " + bridge.StatusNote;
                        }
                        else
                        {
                            statusText.Text = reason == "aborted" ? "本轮已中止" : "本轮结束（" + reason + "）";
                        }
                    }
                }
                else if (ev.Type == "approval")
                {
                    NativeNotifications.Log("hud: approval event " + ev.ApprovalId + " tool=" + ev.ToolName + " notifyEnabled=" + notifyEnabled);
                    if (hudState.IsCurrentSession(ev.SessionId)) statusText.Text = HudLabel("等待授权", "Approval pending");
                }
                else if (ev.Type == "approval-ended")
                {
                    NativeNotifications.Log("hud: approval-ended " + ev.ApprovalId + " outcome=" + ev.Outcome);
                    if (hudState.IsCurrentSession(ev.SessionId)) statusText.Text = ev.Outcome == "delegated" ? "已交回 DSH 窗口确认" : bridge.StatusNote;
                }
                else if (ev.Type == "timeline")
                {
                    if (!string.IsNullOrEmpty(ev.SessionId) && !string.IsNullOrEmpty(ev.Timeline))
                    {
                        timelineBySession[ev.SessionId] = ev.Timeline;
                        if (ev.SessionId == currentSessionId) UpdateTimelineUi();
                    }
                }
                else if (ev.Type == "bridge-error")
                {
                    statusText.Text = "桥接插件错误：" + (ev.Error ?? "");
                }
            }
            catch { }
        }

        private void AddEntry(string role, string text, bool done)
        {
            entries.Add(new Entry { Kind = role == "AI" ? "ai" : "user", Role = role, Text = text, Done = done });
            TrimEntries();
            Render();
        }

        private void TrimEntries()
        {
            const int keep = 60;
            while (entries.Count > keep) entries.RemoveAt(0);
        }

        // ---- task tree (dsh-timeline) -----------------------------------------

        private sealed class TimelineTaskNode
        {
            public string Id;
            public string Parent;
            public string Title;
            public string Status = "pending";
            public string Priority;
            public double Done;
            public double Total = 1;
            public double TimeShare = 1;
            public double Progress;
            public int Depth;
            public List<TimelineTaskNode> Children = new List<TimelineTaskNode>();
        }

        private sealed class TimelineViewInfo
        {
            public string Title = "";
            public double Progress;
            public List<TimelineTaskNode> Roots = new List<TimelineTaskNode>();
            public List<TimelineTaskNode> Flat = new List<TimelineTaskNode>();
        }

        private void ToggleTaskTree()
        {
            taskTreeCollapsed = !taskTreeCollapsed;
            HudPrefs p = HudPrefs.Load();
            p.TaskTreeCollapsed = taskTreeCollapsed;
            p.Save();
        }

        private static string TimelineString(JsonElement element, string name)
        {
            return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        private static TimelineViewInfo ReadTimeline(string json)
        {
            try
            {
                using (JsonDocument doc = JsonDocument.Parse(json))
                {
                    JsonElement root = doc.RootElement;
                    string activeId = TimelineString(root, "activeTreeId");
                    JsonElement chosen = default;
                    if (root.TryGetProperty("trees", out JsonElement trees) && trees.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement tree in trees.EnumerateArray())
                        {
                            if (chosen.ValueKind != JsonValueKind.Object) chosen = tree;
                            if (activeId != null && TimelineString(tree, "id") == activeId) { chosen = tree; break; }
                        }
                    }
                    if (chosen.ValueKind != JsonValueKind.Object) return null;

                    TimelineViewInfo info = new TimelineViewInfo();
                    info.Title = TimelineString(chosen, "title") ?? "";
                    Dictionary<string, TimelineTaskNode> byId = new Dictionary<string, TimelineTaskNode>();
                    List<TimelineTaskNode> nodes = new List<TimelineTaskNode>();
                    if (chosen.TryGetProperty("tasks", out JsonElement tasks) && tasks.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement task in tasks.EnumerateArray())
                        {
                            TimelineTaskNode node = new TimelineTaskNode();
                            node.Id = TimelineString(task, "id");
                            if (string.IsNullOrEmpty(node.Id)) continue;
                            node.Parent = TimelineString(task, "parent");
                            node.Title = TimelineString(task, "title") ?? "";
                            node.Status = TimelineString(task, "status") ?? "pending";
                            node.Priority = TimelineString(task, "priority");
                            if (task.TryGetProperty("done", out JsonElement done) && done.ValueKind == JsonValueKind.Array && done.GetArrayLength() >= 2)
                            {
                                node.Done = done[0].GetDouble();
                                node.Total = done[1].GetDouble();
                                if (node.Total <= 0) node.Total = 1;
                            }
                            if (task.TryGetProperty("timeShare", out JsonElement share) && share.ValueKind == JsonValueKind.Number)
                                node.TimeShare = share.GetDouble();
                            nodes.Add(node);
                            byId[node.Id] = node;
                        }
                    }
                    foreach (TimelineTaskNode node in nodes)
                    {
                        TimelineTaskNode parent;
                        if (!string.IsNullOrEmpty(node.Parent) && byId.TryGetValue(node.Parent, out parent)) parent.Children.Add(node);
                        else info.Roots.Add(node);
                    }
                    info.Roots.RemoveAll(delegate (TimelineTaskNode node) { return node.Status == "retired"; });
                    foreach (TimelineTaskNode node in info.Roots) MeasureTimeline(node);
                    FlattenTimeline(info.Roots, 0, info.Flat);
                    double largest = 0, weightSum = 0, weighted = 0;
                    foreach (TimelineTaskNode node in info.Roots) largest = Math.Max(largest, node.TimeShare);
                    if (largest <= 0) largest = 1;
                    foreach (TimelineTaskNode node in info.Roots)
                    {
                        double weight = Math.Max(0.0001, node.TimeShare) / largest;
                        weightSum += weight;
                        weighted += weight * node.Progress;
                    }
                    info.Progress = weightSum > 0 ? Math.Max(0, Math.Min(1, weighted / weightSum)) : 0;
                    return info;
                }
            }
            catch { return null; }
        }

        private static double MeasureTimeline(TimelineTaskNode node)
        {
            List<TimelineTaskNode> children = new List<TimelineTaskNode>();
            foreach (TimelineTaskNode child in node.Children)
                if (child.Status != "retired") children.Add(child);
            if (children.Count == 0)
            {
                node.Progress = node.Status == "done" ? 1 : Math.Max(0, Math.Min(1, node.Done / node.Total));
                return node.Progress;
            }
            double largest = 0;
            foreach (TimelineTaskNode child in children) largest = Math.Max(largest, child.TimeShare);
            if (largest <= 0) largest = 1;
            double weightSum = 0, weighted = 0;
            bool allDone = true;
            foreach (TimelineTaskNode child in children)
            {
                double progress = MeasureTimeline(child);
                double weight = Math.Max(0.0001, child.TimeShare) / largest;
                weightSum += weight;
                weighted += weight * progress;
                if (child.Status != "done") allDone = false;
            }
            double value = weightSum > 0 ? weighted / weightSum : 0;
            if (allDone) value = 1;
            node.Progress = Math.Max(0, Math.Min(1, value));
            return node.Progress;
        }

        private static void FlattenTimeline(List<TimelineTaskNode> nodes, int depth, List<TimelineTaskNode> flat)
        {
            foreach (TimelineTaskNode node in nodes)
            {
                if (node.Status == "retired") continue;
                node.Depth = depth;
                flat.Add(node);
                FlattenTimeline(node.Children, depth + 1, flat);
            }
        }

        private static string TimelineGlyph(string status)
        {
            switch (status)
            {
                case "done": return "✓";
                case "active": return "▶";
                case "blocked": return "✕";
                case "paused": return "‖";
                case "pending": return "○";
                default: return "·";
            }
        }

        private void AddTimelineLine(string text, int depth, string status)
        {
            Color color = Color.FromRgb(203, 213, 225);
            if (status == "done") color = Color.FromRgb(148, 163, 184);
            else if (status == "active") color = Color.FromRgb(147, 197, 253);
            else if (status == "blocked") color = Color.FromRgb(252, 165, 165);
            Brush treeBrush = PartBrush("tree", null);
            taskTreeBody.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = treeBrush ?? new SolidColorBrush(color),
                FontSize = Math.Max(10, fontSize - 2),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(depth * 12, 0, 0, 1)
            });
        }

        private void UpdateTimelineUi()
        {
            try
            {
                string json = null;
                if (!string.IsNullOrEmpty(currentSessionId)) timelineBySession.TryGetValue(currentSessionId, out json);
                TimelineViewInfo info = string.IsNullOrEmpty(json) ? null : ReadTimeline(json);
                progressPanel.Visibility = showProgress && info != null ? Visibility.Visible : Visibility.Collapsed;
                taskTreePanel.Visibility = showTaskTree && info != null ? Visibility.Visible : Visibility.Collapsed;
                if (info == null) return;
                if (showProgress)
                {
                    progressBar.Value = Math.Max(0, Math.Min(100, info.Progress * 100));
                    progressLabel.Text = (string.IsNullOrEmpty(info.Title) ? "任务树" : info.Title) + " · " + (info.Progress * 100).ToString("0.#") + "%";
                    progressBar.Foreground = PartBrush("progress", new SolidColorBrush(Color.FromRgb(96, 165, 250)));
                    progressLabel.Foreground = PartBrush("progress", new SolidColorBrush(Color.FromRgb(191, 219, 254)));
                }
                if (!showTaskTree) return;
                taskTreeToggleButton.Content = taskTreeCollapsed ? "任务树 ▸" : "任务树 ▾";
                taskTreeBody.Children.Clear();
                if (taskTreeCollapsed)
                {
                    TimelineTaskNode active = null;
                    foreach (TimelineTaskNode node in info.Flat)
                        if (node.Status == "active" && (active == null || node.Depth > active.Depth)) active = node;
                    if (active == null) { AddTimelineLine("正在做：暂无进行中的任务", 0, "pending"); return; }
                    AddTimelineLine("正在做：" + (string.IsNullOrEmpty(active.Priority) ? "" : active.Priority + " ") + active.Title +
                        " · " + (active.Progress * 100).ToString("0.#") + "%", 0, "active");
                    return;
                }
                foreach (TimelineTaskNode node in info.Flat)
                {
                    string text = TimelineGlyph(node.Status) + " " + (string.IsNullOrEmpty(node.Priority) ? "" : node.Priority + " ") + node.Title +
                        " · " + (node.Progress * 100).ToString("0.#") + "%";
                    AddTimelineLine(text, node.Depth, node.Status);
                }
            }
            catch { }
        }

        private void RequestTimelineForCurrent()
        {
            string sid = currentSessionId;
            long selection = hudState.Selection;
            if (hudState.Closed) return;
            if (!bridge.Connected) { UpdateTimelineUi(); return; }
            if (string.IsNullOrEmpty(sid)) { UpdateTimelineUi(); return; }
            if (timelineBySession.ContainsKey(sid)) { UpdateTimelineUi(); return; }
            UpdateTimelineUi();
            System.Threading.Tasks.Task.Run(async delegate
            {
                string json = await bridge.FetchTimelineAsync(sid);
                try
                {
                    _ = Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!hudState.IsCurrent(selection) || !bridge.Connected || string.IsNullOrEmpty(json)) return;
                        if (timelineBySession.ContainsKey(sid)) return;
                        timelineBySession[sid] = json ?? "";
                        UpdateTimelineUi();
                    }));
                }
                catch { }
            });
        }

        private void Render()
        {
            streamRenderTimer?.Stop();
            if (conversationPanel == null) return;
            conversationPanel.Children.Clear();
            int shown = 0;
            int start = Math.Max(0, entries.Count - 40);
            for (int i = start; i < entries.Count; i++)
            {
                Entry entry = entries[i];
                if (detail <= 0 && (entry.Kind == "think" || entry.Kind == "tool" || entry.Kind == "result")) continue;
                if (detail <= 1 && entry.Kind == "result") continue;
                if (collapseTools && entry.Kind == "result") continue;
                string text = entry.DisplayText(collapseTools);

                string prefix;
                string colorKey;
                switch (entry.Kind)
                {
                    case "user": prefix = "你： "; colorKey = "user"; break;
                    case "think": prefix = "💭 思考： "; colorKey = "think"; break;
                    case "tool":
                        prefix = "🔧 操作 " + (string.IsNullOrEmpty(entry.Name) ? "" : entry.Name);
                        if (detail >= 2 && !collapseTools) prefix += "： ";
                        colorKey = "tool";
                        break;
                    case "result": prefix = "↳ 结果： "; colorKey = "tool"; break;
                    default: prefix = "AI： "; colorKey = "ai"; break;
                }

                TextBlock block = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = fontSize,
                    LineHeight = fontSize * 1.45
                };
                block.Inlines.Add(new Run(prefix) { Foreground = ConversationBrush(colorKey), FontWeight = FontWeights.SemiBold });
                block.Inlines.Add(new Run(text.TrimEnd()) { Foreground = ConversationBrush(colorKey) });
                Border row = new Border
                {
                    Child = block,
                    Padding = new Thickness(4, 2, 4, 2),
                    CornerRadius = new CornerRadius(3),
                    ContextMenu = conversationPanel.ContextMenu
                };
                if (shown > 0) row.Margin = new Thickness(0, 2, 0, 0);
                if (zebraStripes && shown % 2 == 1) row.Background = StripeBrush();
                conversationPanel.Children.Add(row);
                shown++;
            }
            if (shown == 0)
            {
                conversationPanel.Children.Add(new TextBlock
                {
                    Text = "等待 DSH 输出…",
                    FontSize = fontSize,
                    LineHeight = fontSize * 1.45,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = new SolidColorBrush(HudColors.Mix(textColor, backgroundColor, textDepth)),
                    ContextMenu = conversationPanel.ContextMenu
                });
            }
            scroll.ScrollToEnd();
        }

        /// <summary>Text colour for a kind of conversation row; a per-part colour overrides the theme-derived default.</summary>
        private Brush ConversationBrush(string key)
        {
            Brush custom = PartBrush(key, null);
            if (custom != null) return custom;
            return new SolidColorBrush(HudColors.ConversationColor(key, backgroundColor, textColor, textDepth));
        }

        /// <summary>Faint overlay for the alternate conversation rows, readable on both dark and light backgrounds.</summary>
        private Brush StripeBrush()
        {
            return new SolidColorBrush(HudColors.StripeColor(backgroundColor));
        }

        private void UpdateStatus()
        {
            bool live = HudViewModel.CanUseLiveActions(bridge.Connected, hudState.Closed);
            composerHost.IsEnabled = live;
            statusText.Text = live ? bridge.StatusNote : HudLabel("离线 · 仅本地查看", "Offline · local view only");
            bool dark = HudColors.IsDark(backgroundColor);
            Brush statusBrush = PartBrush("status", null);
            if (statusBrush != null)
                statusText.Foreground = statusBrush;
            else if (bridge.Connected)
                statusText.Foreground = new SolidColorBrush(dark ? Color.FromRgb(134, 239, 172) : Color.FromRgb(21, 128, 61));
            else
                statusText.Foreground = new SolidColorBrush(dark ? Color.FromRgb(252, 165, 165) : Color.FromRgb(185, 28, 28));
            if (bridge.Connected)
            {
                try { var sync = bridge.SetNotificationsAsync(notifyEnabled); } catch { }
            }
        }

        private void LoadSessions()
        {
            long catalogTicket = hudState.BeginCatalog();
            long historyTicket = hudState.History;
            System.Threading.Tasks.Task.Run(delegate
            {
                List<HudSessionItem> items = new List<HudSessionItem>();
                try
                {
                    SessionCatalog catalog = new SessionCatalog(DshExternalTools.DshEnvironment.HomeDir);
                    foreach (SessionWorkspaceInfo workspace in catalog.ListWorkspaces())
                    {
                        foreach (SessionConversationInfo session in catalog.ListSessions(workspace.Id, false))
                        {
                            items.Add(new HudSessionItem
                            {
                                Id = session.Id,
                                Title = null,
                                LogPath = session.LogPath,
                                Modified = session.Modified
                            });
                        }
                    }
                    items.Sort(delegate (HudSessionItem a, HudSessionItem b) { return b.Modified.CompareTo(a.Modified); });
                    if (items.Count > 0) items[0].Title = SessionRepairService.ReadTitle(items[0].LogPath);
                }
                catch { }
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        try
                        {
                            if (!hudState.CanApplyCatalog(catalogTicket)) return;
                            bool canLoadHistory = hudState.CanApplyHistory(historyTicket);
                            sessionItems = items;
                            if (currentSessionId == null && items.Count > 0) currentSessionId = items[0].Id;
                            HudSessionItem selected = null;
                            foreach (HudSessionItem item in items)
                            {
                                if (item.Id == currentSessionId) { selected = item; break; }
                            }
                            UpdateSessionLabel();
                            if (selected != null && canLoadHistory) ShowSession(selected.LogPath);
                            RequestTimelineForCurrent();
                        }
                        catch { }
                    }));
                }
                catch { }
            });
        }

        private void UpdateSessionLabel(string knownTitle = null)
        {
            composer.SelectSession(currentSessionId);
            string title = knownTitle;
            foreach (HudSessionItem item in sessionItems)
            {
                if (item.Id != currentSessionId) continue;
                title ??= item.Title;
                if (title == null) LoadSessionTitle(item);
                else item.Title = title;
                break;
            }
            if (string.IsNullOrEmpty(title)) title = "未命名会话";
            string shortId = currentSessionId ?? "";
            if (shortId.StartsWith("session-", StringComparison.Ordinal)) shortId = shortId.Substring(8);
            if (shortId.Length > 8) shortId = shortId.Substring(0, 8);
            sessionLabel.Text = "当前会话：" + title + "  ·  " + shortId;
        }

        private async void LoadSessionTitle(HudSessionItem item)
        {
            long selection = hudState.Selection;
            string title;
            try { title = await System.Threading.Tasks.Task.Run(() => SessionRepairService.ReadTitle(item.LogPath)); } catch { return; }
            if (hudState.IsCurrent(selection) && item.Id == currentSessionId && title != null && item.Title == null && sessionItems.Contains(item))
                UpdateSessionLabel(title);
        }

        /// <summary>The 设置 button: bring up the main window's HUD settings page (or start it with --hud-settings).</summary>
        private void OpenHudSettings()
        {
            try
            {
                foreach (Window window in Application.Current.Windows)
                {
                    MainWindow main = window as MainWindow;
                    if (main != null) { main.OpenHudSettings(); return; }
                }
                string exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--hud-settings") { UseShellExecute = false });
            }
            catch { }
        }

        /// <summary>Reuses the same WorkspaceSessionPicker control as the repair window.</summary>
        private void OpenSessionPicker()
        {
            try
            {
                SessionPickDialog dialog = new SessionPickDialog(DshExternalTools.DshEnvironment.HomeDir, currentSessionId);
                dialog.Owner = this;
                bool? result = dialog.ShowDialog();
                if (result != true || dialog.Selected == null) return;
                manualSession = true;
                currentSessionId = dialog.Selected.Id;
                UpdateSessionLabel(dialog.Selected.Title);
                ShowSession(dialog.Selected.LogPath);
                RequestTimelineForCurrent();
            }
            catch (Exception error)
            {
                statusText.Text = "切换会话失败：" + error.Message;
            }
        }

        private void ShowSession(string logPath)
        {
            long historyTicket = hudState.BeginHistory();
            currentLogPath = logPath;
            entries.Clear();
            Render();
            if (string.IsNullOrEmpty(logPath)) return;
            System.Threading.Tasks.Task.Run(delegate
            {
                List<SessionMessage> messages = new List<SessionMessage>();
                try { messages.AddRange(SessionRepairService.ReadRecentMessages(logPath, 8)); } catch { }
                try
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (!hudState.CanApplyHistory(historyTicket) || logPath != currentLogPath) return;
                        entries.Clear();
                        foreach (SessionMessage message in messages)
                        {
                            entries.Add(new Entry
                            {
                                Kind = message.Role == "AI" ? "ai" : "user",
                                Role = message.Role == "AI" ? "AI" : "你",
                                Text = message.Text ?? "",
                                Done = true
                            });
                        }
                        TrimEntries();
                        Render();
                    }));
                }
                catch { }
            });
        }

        private void OnPrefsSaved()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                HudPrefs prefs = HudPrefs.Load();
                if (prefs.Opacity >= 0.3 && prefs.Opacity <= 1) opacity = prefs.Opacity;
                if (prefs.FontSize >= 10 && prefs.FontSize <= 20) fontSize = prefs.FontSize;
                detail = Math.Max(0, Math.Min(2, prefs.Detail));
                textColor = HudColors.Parse(prefs.TextColor, textColor);
                backgroundColor = HudColors.Parse(prefs.BackgroundColor, backgroundColor);
                textDepth = Math.Max(0, Math.Min(100, prefs.TextDepth));
                transparentBackground = prefs.TransparentBackground;
                showProgress = prefs.ShowProgress;
                showTaskTree = prefs.ShowTaskTree;
                taskTreeCollapsed = prefs.TaskTreeCollapsed;
                steerByDefault = prefs.SteerByDefault;
                followDsh = prefs.FollowDshSession;
                zebraStripes = prefs.ZebraStripes;
                collapseTools = prefs.CollapseTools;
                if (collapseToolsItem != null) collapseToolsItem.IsChecked = collapseTools;
                if (followDsh) manualSession = false;
                composer.SteerByDefault = steerByDefault;
                partColors = prefs.PartColors ?? new Dictionary<string, string>();
                bool notifyChanged = notifyEnabled != prefs.Notify;
                notifyEnabled = prefs.Notify;
                if (clickThrough != prefs.ClickThrough) SetClickThrough(prefs.ClickThrough);
                ApplyOpacity();
                Render();
                UpdateTimelineUi();
                UpdateStatus();
                RegisterHotkeys();
                if (notifyChanged && bridge.Connected)
                {
                    try { var sync = bridge.SetNotificationsAsync(notifyEnabled); } catch { }
                }
            }));
        }

        private void TryRestoreSettings()
        {
            try
            {
                HudPrefs prefs = HudPrefs.Load();
                if (prefs == null) return;
                if (prefs.Width >= MinWidth) Width = prefs.Width;
                if (prefs.Height >= MinHeight) Height = prefs.Height;
                if (prefs.Left.HasValue && prefs.Top.HasValue)
                {
                    double left = prefs.Left.Value;
                    double top = prefs.Top.Value;
                    if (left > SystemParameters.VirtualScreenLeft - Width && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth)
                    {
                        Left = left;
                        Top = top;
                        WindowStartupLocation = WindowStartupLocation.Manual;
                    }
                }
                if (prefs.Opacity >= 0.3 && prefs.Opacity <= 1) opacity = prefs.Opacity;
                if (prefs.FontSize >= 10 && prefs.FontSize <= 20) fontSize = prefs.FontSize;
                clickThrough = prefs.ClickThrough;
                notifyEnabled = prefs.Notify;
                detail = Math.Max(0, Math.Min(2, prefs.Detail));
                textColor = HudColors.Parse(prefs.TextColor, textColor);
                backgroundColor = HudColors.Parse(prefs.BackgroundColor, backgroundColor);
                textDepth = Math.Max(0, Math.Min(100, prefs.TextDepth));
                transparentBackground = prefs.TransparentBackground;
                showProgress = prefs.ShowProgress;
                showTaskTree = prefs.ShowTaskTree;
                taskTreeCollapsed = prefs.TaskTreeCollapsed;
                steerByDefault = prefs.SteerByDefault;
                followDsh = prefs.FollowDshSession;
                zebraStripes = prefs.ZebraStripes;
                collapseTools = prefs.CollapseTools;
                partColors = prefs.PartColors ?? new Dictionary<string, string>();
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                HudPrefs prefs = HudPrefs.Load();
                // While maximized Width/Height are the screen size: keep the restored (windowed) bounds.
                Rect bounds = WindowState == WindowState.Maximized ? RestoreBounds : new Rect(Left, Top, Width, Height);
                prefs.Left = bounds.Left;
                prefs.Top = bounds.Top;
                prefs.Width = bounds.Width;
                prefs.Height = compact ? expandedHeight : bounds.Height;
                prefs.Opacity = opacity;
                prefs.FontSize = fontSize;
                prefs.ClickThrough = clickThrough;
                prefs.Notify = notifyEnabled;
                prefs.Detail = detail;
                prefs.TextColor = HudColors.ToHex(textColor);
                prefs.BackgroundColor = HudColors.ToHex(backgroundColor);
                prefs.TextDepth = textDepth;
                prefs.TransparentBackground = transparentBackground;
                prefs.ShowProgress = showProgress;
                prefs.ShowTaskTree = showTaskTree;
                prefs.TaskTreeCollapsed = taskTreeCollapsed;
                prefs.ZebraStripes = zebraStripes;
                prefs.CollapseTools = collapseTools;
                prefs.Save();
            }
            catch { }
        }

        private Point ToDip(Point screenPoint)
        {
            try
            {
                PresentationSource source = PresentationSource.FromVisual(this);
                if (source != null && source.CompositionTarget != null)
                    return source.CompositionTarget.TransformFromDevice.Transform(screenPoint);
            }
            catch { }
            return screenPoint;
        }

        private Edge HitEdge(Point p)
        {
            const double b = 12;
            bool left = p.X <= b;
            bool right = p.X >= ActualWidth - b;
            bool top = p.Y <= b;
            bool bottom = p.Y >= ActualHeight - b;
            if (left && top) return Edge.TopLeft;
            if (right && top) return Edge.TopRight;
            if (left && bottom) return Edge.BottomLeft;
            if (right && bottom) return Edge.BottomRight;
            if (left) return Edge.Left;
            if (right) return Edge.Right;
            if (top) return Edge.Top;
            if (bottom) return Edge.Bottom;
            return Edge.None;
        }

        private static bool Has(Edge edge, Edge side)
        {
            if (side == Edge.Left) return edge == Edge.Left || edge == Edge.TopLeft || edge == Edge.BottomLeft;
            if (side == Edge.Right) return edge == Edge.Right || edge == Edge.TopRight || edge == Edge.BottomRight;
            if (side == Edge.Top) return edge == Edge.Top || edge == Edge.TopLeft || edge == Edge.TopRight;
            return edge == Edge.Bottom || edge == Edge.BottomLeft || edge == Edge.BottomRight;
        }

        private static Cursor CursorFor(Edge edge)
        {
            switch (edge)
            {
                case Edge.Left:
                case Edge.Right: return Cursors.SizeWE;
                case Edge.Top:
                case Edge.Bottom: return Cursors.SizeNS;
                case Edge.TopLeft:
                case Edge.BottomRight: return Cursors.SizeNWSE;
                case Edge.TopRight:
                case Edge.BottomLeft: return Cursors.SizeNESW;
                default: return null;
            }
        }

        /// <summary>Borderless transparent windows do not get the OS resize border, so drag-resize by hand.</summary>
        private void WindowPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (clickThrough) return;
            if (WindowState == WindowState.Maximized) return;
            Point p = e.GetPosition(this);
            Edge edge = HitEdge(p);
            if (edge == Edge.None) return;
            resizeEdge = edge;
            resizeStart = ToDip(PointToScreen(p));
            resizeStartWidth = Width;
            resizeStartHeight = Height;
            resizeStartLeft = Left;
            resizeStartTop = Top;
            CaptureMouse();
            e.Handled = true;
        }

        private void WindowPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                if (Cursor != null) Cursor = null;
                return;
            }
            if (resizeEdge == Edge.None)
            {
                Cursor wanted = CursorFor(HitEdge(e.GetPosition(this)));
                if (wanted != null || Cursor != null) Cursor = wanted;
                return;
            }
            Point sp = ToDip(PointToScreen(e.GetPosition(this)));
            double dx = sp.X - resizeStart.X;
            double dy = sp.Y - resizeStart.Y;
            if (Has(resizeEdge, Edge.Left))
            {
                double width = Math.Max(MinWidth, resizeStartWidth - dx);
                Left = resizeStartLeft + (resizeStartWidth - width);
                Width = width;
            }
            if (Has(resizeEdge, Edge.Right)) Width = Math.Max(MinWidth, resizeStartWidth + dx);
            if (Has(resizeEdge, Edge.Top))
            {
                double height = Math.Max(MinHeight, resizeStartHeight - dy);
                Top = resizeStartTop + (resizeStartHeight - height);
                Height = height;
            }
            if (Has(resizeEdge, Edge.Bottom)) Height = Math.Max(MinHeight, resizeStartHeight + dy);
            e.Handled = true;
        }

        private void WindowPreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (resizeEdge == Edge.None) return;
            resizeEdge = Edge.None;
            ReleaseMouseCapture();
            e.Handled = true;
            SaveSettings();
        }

        private void teardown()
        {
            hudState.Close();
            lock (eventGate) { eventsClosed = true; pendingEvents.Clear(); }
            streamRenderTimer?.Stop();
            HudPrefs.Saved -= OnPrefsSaved;
            SaveSettings();
            try
            {
                if (hwnd != IntPtr.Zero)
                    for (int i = 0; i < HudHotkeys.All.Length; i++) UnregisterHotKey(hwnd, HotkeyBase + i);
            }
            catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
            try { bridge.EventReceived -= OnBridgeEventThread; } catch { }
            try { bridge.ConnectionChanged -= OnBridgeConnectionChanged; } catch { }
        }
    }
}
