using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace WpfShell
{
    public partial class HudWindow
    {
        private void AttachApprovals(Grid conversation)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            BridgeEvent shown = null;
            TextBlock heading = null;
            ProgressBar countdown = null;
            long available = 1;
            Button allow = null, reject = null;
            long displayedAt = 0;

            void Update()
            {
                var request = HudViewModel.CanUseLiveActions(bridge.Connected, hudState.Closed)
                    ? BridgeService.NextApproval() : null;
                if (request != shown)
                {
                    shown = request;
                    if (request == null)
                    {
                        timer.Stop();
                        shellBorder.Child = conversation;
                        MinHeight = compact ? 76 : 150;
                        return;
                    }
                    // Each button captures the reviewed request, even if the queue advances mid-click.
                    displayedAt = Environment.TickCount64;
                    MinHeight = 210;
                    var panel = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(25, 34, 49)) };
                    heading = new TextBlock { Foreground = Brushes.Gold, FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(6, 3, 6, 5), TextTrimming = TextTrimming.CharacterEllipsis };
                    heading.MouseLeftButtonDown += delegate { DragMove(); };
                    DockPanel.SetDock(heading, Dock.Top);
                    panel.Children.Add(heading);
                    available = Math.Max(1, request.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    countdown = new ProgressBar { Height = 3, Maximum = available, Value = available,
                        Foreground = Brushes.Gold, Background = Brushes.SlateGray, BorderThickness = new Thickness(0),
                        Margin = new Thickness(6, 0, 6, 3), IsHitTestVisible = false };
                    DockPanel.SetDock(countdown, Dock.Top);
                    panel.Children.Add(countdown);
                    var actions = new StackPanel { Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 5, 0, 0) };
                    void Answer(bool accepted)
                    {
                        if (HudViewModel.CanUseLiveActions(bridge.Connected, hudState.Closed) && HudViewModel.CanAnswer(BridgeService.NextApproval(), request,
                            request.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                            Environment.TickCount64 - displayedAt, accepted, request.ApprovalSource != null))
                            BridgeService.AnswerFromHud(request, accepted);
                    }
                    allow = SmallButton(HudLabel("仅允许本次", "Allow once"), () => Answer(true));
                    reject = SmallButton(HudLabel("拒绝", "Reject"), () => Answer(false));
                    actions.Children.Add(SmallButton(HudLabel("打开 DSH", "Open DSH"), HudLauncher.FocusDsh));
                    actions.Children.Add(reject);
                    actions.Children.Add(allow);
                    DockPanel.SetDock(actions, Dock.Bottom);
                    panel.Children.Add(actions);
                    var details = new TextBlock { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(6, 2, 6, 2), FontSize = 13,
                        Text = (request.ApprovalSource ?? HudLabel("无法核实工作区，请在 DSH 确认", "Workspace unavailable. Review in DSH.")) +
                            "\n" + request.SessionId + "\n" + request.ToolName + "\n" + request.Command +
                            (string.IsNullOrWhiteSpace(request.Reason) || request.Reason == request.Command ? "" :
                                "\n\n" + HudLabel("说明：", "Reason: ") + request.Reason) };
                    panel.Children.Add(new ScrollViewer { Content = details, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                    shellBorder.Child = panel;
                    timer.Start();
                }
                if (request == null) return;
                long remaining = request.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                countdown.Value = Math.Clamp(remaining, 0L, available);
                double seconds = Math.Ceiling(Math.Max(0L, remaining) / 1000.0);
                string caption = HudLabel($"需要授权 · {seconds} 秒后交回 DSH", $"Approval · back to DSH in {seconds}s");
                if (heading.Text != caption) heading.Text = caption;
                // Avoid accepting a click meant for the underlying conversation or previous request.
                reject.IsEnabled = HudViewModel.CanUseLiveActions(bridge.Connected, hudState.Closed) &&
                    HudViewModel.CanAnswer(shown, request, remaining, Environment.TickCount64 - displayedAt, false, false);
                allow.IsEnabled = reject.IsEnabled && request.ApprovalSource != null;
            }
            timer.Tick += delegate { Update(); };
            BridgeService.ApprovalsChanged += Update;
            Closed += delegate { timer.Stop(); BridgeService.ApprovalsChanged -= Update; };
            Update();
        }
    }
}
