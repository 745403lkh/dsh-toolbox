using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DshExternalTools;
using static WpfShell.PageControls;

namespace WpfShell
{
    internal static class AboutPage
    {
        private const string Project = "https://github.com/Akivelli/dsh-toolbox";

        private static Button Link(string label, string url, bool primary = false)
        {
            var button = Btn(label + "  ↗", () =>
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch (Exception error) { MessageBox.Show(error.Message, label); }
            }, primary);
            button.ToolTip = url;
            return button;
        }

        private static BitmapImage Asset(string file) =>
            new(new Uri("pack://application:,,,/" + typeof(AboutPage).Assembly.GetName().Name + ";component/" + file));

        private static Button Author(string login, string image)
        {
            var button = Link(login, "https://github.com/" + login);
            button.Height = 86;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Ellipse { Width = 52, Height = 52, Fill = new ImageBrush(Asset("icons/" + image)) { Stretch = Stretch.UniformToFill } });
            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
            name.Children.Add(new TextBlock { Text = "@" + login, FontSize = 16, FontWeight = FontWeights.SemiBold });
            name.Children.Add(new TextBlock { Text = T("GitHub 主页  ↗", "GitHub profile  ↗"), FontSize = 12, Margin = new Thickness(0, 3, 0, 0), Opacity = .8 });
            row.Children.Add(name);
            button.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(button, login + " GitHub");
            return button;
        }

        internal static FrameworkElement Create()
        {
            var page = Page();
            var hero = new DockPanel { Margin = new Thickness(10, 4, 10, 4) };
            var art = new Rectangle { Fill = new ImageBrush(Asset("app-256.png")) { Viewbox = new Rect(.027, .027, .946, .946) }, RadiusX = 23, RadiusY = 23, Width = 106, Height = 106, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(art, Dock.Right);
            hero.Children.Add(art);
            var intro = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            intro.Children.Add(new TextBlock { Text = "WINDOWS    /    " + Program.DisplayVersion, Foreground = Accent, FontSize = 12, FontWeight = FontWeights.Bold });
            intro.Children.Add(Heading(T("DSH 工具箱", "DSH Toolbox"), 29));
            intro.Children.Add(Hint(T("管理插件、整理会话，随时备份与恢复工作区。", "Manage plugins, organize sessions and back up your workspaces.")));
            var links = new WrapPanel();
            links.Children.Add(Link(T("项目仓库", "Repository"), Project, true));
            links.Children.Add(Link(T("更新日志", "Changelog"), Project + "/blob/main/CHANGELOG.md"));
            links.Children.Add(Link(T("反馈问题", "Report an issue"), Project + "/issues"));
            links.Children.Add(Link(T("发布版本", "Releases"), Project + "/releases"));
            intro.Children.Add(links);
            hero.Children.Add(intro);
            var banner = Card(hero);
            banner.SetResourceReference(Border.BackgroundProperty, "RowSelection");
            page.Children.Add(banner);
            page.Children.Add(Heading(T("共同开发", "Developers")));
            var people = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -8, 6) };
            people.Children.Add(Author("Akivelli", "akivelli.jpg"));
            people.Children.Add(Author("Youreger", "youreger.png"));
            people.SizeChanged += (_, _) => people.Columns = people.ActualWidth < 480 ? 1 : 2;
            page.Children.Add(people);

            string dsh = DshEnvironment.InstalledVersion ?? T("未找到", "Not found");
            var info = new StackPanel();
            var row = new DockPanel();
            var copy = Btn(T("复制版本信息", "Copy versions"), () =>
            {
                try
                {
                    Clipboard.SetText("DSH Toolbox " + Program.DisplayVersion + Environment.NewLine + "DSH " + dsh +
                        Environment.NewLine + T("内置桥接 ", "Bundled bridge ") + BridgeClient.ExpectedVersion +
                        Environment.NewLine + ".NET " + Environment.Version);
                    MainWindow.Notify(T("已复制版本信息，未包含本地路径。", "Copied versions without local paths."));
                }
                catch (Exception error) { MainWindow.Notify(error.Message); }
            });
            DockPanel.SetDock(copy, Dock.Right);
            row.Children.Add(copy);
            row.Children.Add(Heading(T("运行环境", "Environment")));
            info.Children.Add(row);
            var versions = new WrapPanel();
            void Version(string title, string value)
            {
                var item = new StackPanel { MinWidth = 115, Margin = new Thickness(0, 0, 26, 6) };
                item.Children.Add(new TextBlock { Text = title, Foreground = Muted, FontSize = 12 });
                item.Children.Add(Heading(value, 15));
                versions.Children.Add(item);
            }
            Version("DSH", dsh);
            Version(T("兼容目标", "Target"), DshEnvironment.SupportedLabel);
            Version(T("内置桥接", "Bundled bridge"), BridgeClient.ExpectedVersion);
            Version(".NET", Environment.Version.ToString());
            info.Children.Add(versions);
            var paths = new StackPanel { Margin = new Thickness(6, 10, 0, 0) };
            paths.Children.Add(Hint(T("程序路径   ", "Executable   ") + Environment.ProcessPath));
            paths.Children.Add(Hint(T("当前配置   ", "Profile   ") + (ManifestStore.ResolveProfile(null) ?? T("未找到", "Not found"))));
            paths.Children.Add(Hint(T("受保护插件（不能禁用）   ", "Protected plugins (cannot be disabled)   ") + string.Join(", ", ManifestStore.ProtectedNames)));
            info.Children.Add(new Expander { Header = T("本地路径与受保护插件", "Local paths and protected plugins"), Content = paths, Foreground = Ink });
            page.Children.Add(Card(info));
            var licenses = new StackPanel { Margin = new Thickness(6, 10, 0, 0) };
            licenses.Children.Add(Link("MIT License", Project + "/blob/main/LICENSE"));
            licenses.Children.Add(Hint(T("本项目以 MIT 许可证开源。界面基于 WPF 与 .NET 构建；WPF 和 .NET 由 Microsoft 以 MIT 许可证提供，本项目与 Microsoft 无隶属或官方背书关系。自包含发布包含 .NET 运行时，请保留 LICENSE-MIT.txt、dotnet-LICENSE.txt 与 dotnet-ThirdPartyNotices.txt。", "This project is MIT-licensed. The shell is built with WPF and .NET, provided by Microsoft under MIT. This project is not affiliated with or endorsed by Microsoft. Self-contained builds include the .NET runtime. Keep LICENSE-MIT.txt, dotnet-LICENSE.txt and dotnet-ThirdPartyNotices.txt.")));
            licenses.Children.Add(Link("Markdig · BSD-2-Clause", Project + "/blob/main/markdig-LICENSE.txt"));
            page.Children.Add(Card(new Expander { Header = T("开源许可与致谢", "Licenses and acknowledgments"), Foreground = Ink, Content = licenses }));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
