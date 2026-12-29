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
    internal static class AboutPage
    {
        internal static FrameworkElement Create()
        {
            StackPanel page = Page();
            StackPanel hero = new StackPanel();
            hero.Children.Add(Heading(T("DSH 工具箱 ", "DSH Toolbox ") + Program.DisplayVersion, 22));
            hero.Children.Add(Hint(T("便携版 · 独立运行", "Portable · Standalone")));
            page.Children.Add(Card(hero));

            StackPanel info = new StackPanel();
            info.Children.Add(new TextBlock { Text = "EXE: " + (Environment.ProcessPath ?? ""), Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 11 });
            info.Children.Add(new TextBlock { Text = "profile: " + (ManifestStore.ResolveProfile(null) ?? T("未找到", "not found")), Foreground = Muted, TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 4, 0, 0) });
            info.Children.Add(new TextBlock { Text = T("DSH: ", "DSH: ") + (DshEnvironment.InstalledVersion ?? T("未找到", "not found")) + T("（兼容目标 ", " (target ") + DshEnvironment.SupportedLabel + "）", FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 4, 0, 0) });
            info.Children.Add(new TextBlock { Text = T("受保护插件（不能禁用）:", "Protected plugins (cannot be disabled):"), FontSize = 11, Foreground = Muted, Margin = new Thickness(0, 8, 0, 0) });
            info.Children.Add(new TextBlock { Text = string.Join(", ", ManifestStore.ProtectedNames), FontSize = 11, Foreground = Muted, TextWrapping = TextWrapping.Wrap });
            page.Children.Add(Card(info));

            StackPanel links = new StackPanel();
            links.Children.Add(Heading(T("链接与许可", "Links and licenses"), 13));
            links.Children.Add(Link("项目 / Project", "https://github.com/745403lkh/dsh-toolbox"));
            links.Children.Add(Link("作者 / Author", "https://github.com/745403lkh"));
            links.Children.Add(Link("MIT License", "https://github.com/745403lkh/dsh-toolbox/blob/main/LICENSE"));
            links.Children.Add(Hint(T("本项目以 MIT 许可证开源。界面基于 WPF 与 .NET 构建；WPF 和 .NET 由 Microsoft 以 MIT 许可证提供，本项目与 Microsoft 无隶属或官方背书关系。自包含发布包含 .NET 运行时，请保留 LICENSE-MIT.txt、dotnet-LICENSE.txt 与 dotnet-ThirdPartyNotices.txt。", "This project is MIT-licensed. The shell is built with WPF and .NET; WPF and .NET are provided by Microsoft under MIT. This project is not affiliated with or endorsed by Microsoft. Self-contained builds include the .NET runtime; keep LICENSE-MIT.txt, dotnet-LICENSE.txt and dotnet-ThirdPartyNotices.txt.")));
            page.Children.Add(Card(links));
            return new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        private static TextBlock Link(string label, string url)
        {
            TextBlock block = new TextBlock { FontSize = 11, Margin = new Thickness(0, 2, 0, 2) };
            Hyperlink link = new Hyperlink(new Run(label + ": " + url)) { NavigateUri = new Uri(url) };
            link.RequestNavigate += delegate { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
            block.Inlines.Add(link);
            return block;
        }
    }
}
