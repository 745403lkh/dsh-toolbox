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

namespace WpfShell
{
    internal static class WebPage
    {
        internal static FrameworkElement Create(DesktopController controller, Action refresh)
        {
            DshEnvironment.Refresh();
            StackPanel page = Page();
            var lease = new PageLease();
            var gate = new MaintenanceCommandGate(lease, null, () => null);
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
            var start = Btn(T("启动 Web", "Start Web"), () => gate.TryRun(delegate
            {
                try { DshEnvironment.Refresh(); if (gate.IsCurrent) WebHost.Start(); } catch (Exception error) { MessageBox.Show(error.Message); }
            }), true);
            var stop = Btn(T("停止服务", "Stop"), () => gate.TryRun(delegate
            {
                object service = WebHost.ManagedInstance;
                if (service == null) return;
                if (MessageBox.Show(T("停止本工具启动的 Web 服务？已连接的页面会断开。", "Stop the Web service launched here? Clients will disconnect."),
                    "Web DSH", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try { if (gate.IsCurrent && ManagedWebState.SameService(service, WebHost.ManagedInstance)) WebHost.Stop(); } catch (Exception error) { MessageBox.Show(error.Message); }
            }));
            var copy = Btn(T("复制地址", "Copy URL"), delegate { if (gate.IsCurrent && WebHost.Address is string url) Clipboard.SetText(url); });
            var open = Btn(T("浏览器打开", "Open browser"), delegate {
                try { if (gate.IsCurrent && WebHost.Address is string url) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (Exception error) { MessageBox.Show(error.Message); }
            });
            foreach (var button in new[] {start,stop,open,copy}) buttons.Children.Add(button);
            buttons.Children.Add(Btn(T("复制 cmd 命令", "Copy cmd"), delegate { if (gate.IsCurrent) Clipboard.SetText(DshEnvironment.WebCommandDisplay); }));
            buttons.Children.Add(Btn(T("终端启动", "Start in terminal"), () => gate.TryRun(delegate {
                try { if (gate.IsCurrent) DshEnvironment.StartWeb(); } catch (Exception error) { MessageBox.Show(error.Message); }
            })));
            info.Children.Add(state);
            info.Children.Add(address);
            info.Children.Add(buttons);
            info.Children.Add(Hint(T("只管理本工具直接启动的服务。终端启动的服务请在终端关闭。", "Only directly launched services are managed here. Close terminal sessions separately.")));
            page.Children.Add(Card(info));
            page.Children.Add(Card(output));
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            void Sync()
            {
                if (!lease.IsCurrent) return;
                var model = new ManagedWebState(WebHost.Running, DshEnvironment.WebAvailable, WebHost.Address);
                bool active = model.Running;
                state.Text = active ? T("服务进程运行中", "Process running") : T("未托管服务", "No managed service");
                state.Foreground = active ? Success : Muted;
                address.Text = model.Address ?? (active ? T("等待本地地址…", "Waiting for a local URL…") : "—");
                start.IsEnabled = model.CanStart;
                stop.IsEnabled = model.CanStop;
                open.IsEnabled = copy.IsEnabled = model.CanOpen;
                string log = WebHost.Output;
                if (log != output.Text) { output.Text = log; output.ScrollToEnd(); }
            }
            timer.Tick += delegate { Sync(); };
            page.Loaded += delegate { timer.Start(); };
            page.Unloaded += delegate { timer.Stop(); lease.End(); };
            Sync();
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
