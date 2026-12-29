using static WpfShell.PageControls;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    internal static partial class DiagnosePage
    {
        private static Border DiagnosticCard(UIElement content)
        {
            var card = Card(content);
            card.Padding = new Thickness(16, 14, 16, 14);
            card.BorderThickness = new Thickness(1);
            card.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
            return card;
        }

        private static Border FindingCard(DiagItem item, FrameworkElement owner)
        {
            bool error = item.Level == "ERROR", warning = item.Level == "WARN";
            string tone = error ? "Error" : warning ? "Warning" : "Info";
            var line = new DockPanel();
            var icon = new TextBlock {
                FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 18,
                Text = error ? "\uEA39" : warning ? "\uE7BA" : "\uE946",
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            icon.SetResourceReference(TextBlock.ForegroundProperty, tone + "Ink");
            var tile = new Border { Width = 38, Height = 38, Child = icon, Margin = new Thickness(0,0,14,0),
                VerticalAlignment = VerticalAlignment.Center };
            tile.SetResourceReference(Border.BackgroundProperty, tone + "Tint");
            tile.SetResourceReference(Border.CornerRadiusProperty, "ModuleRadius");
            line.Children.Add(tile);
            string route = new DiagnosisSummary(new[] { item }).Routes.FirstOrDefault();
            if (route != null)
            {
                var jump = Btn(route switch {
                    "plugin" => T("查看插件", "Plugins"), "safety" => T("安全模式", "Safe mode"),
                    "backup" => T("查看备份", "Backups"), "log" => T("查看日志", "Logs"),
                    _ => T("修复工具", "Repair tools") } + "  →", () => (Window.GetWindow(owner) as MainWindow)?.NavigateToTool(route));
                jump.Margin = new Thickness(12,0,0,0);
                jump.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(jump, Dock.Right);
                line.Children.Add(jump);
            }
            var content = Page();
            var header = new DockPanel { Margin = new Thickness(0,0,0,5) };
            var badge = new TextBlock { Text = error ? T("错误", "Error") : warning ? T("警告", "Warning") : item.Level,
                FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0,0,10,0), VerticalAlignment = VerticalAlignment.Center };
            badge.SetResourceReference(TextBlock.ForegroundProperty, tone + "Ink");
            header.Children.Add(badge);
            var name = Heading(L.T(item.Title), 14);
            name.Margin = new Thickness(0);
            header.Children.Add(name);
            content.Children.Add(header);
            var detail = Hint(item.Detail);
            detail.Margin = new Thickness(0);
            detail.TextWrapping = TextWrapping.Wrap;
            content.Children.Add(detail);
            line.Children.Add(content);
            return DiagnosticCard(line);
        }
    }
}
