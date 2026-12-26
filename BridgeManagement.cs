using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DshExternalTools;

namespace WpfShell
{
    public partial class MainWindow
    {
        private static string BridgeLabel(string zh, string en) => L.IsEnglish ? en : zh;

        private void ManageBridge_Click(object sender, RoutedEventArgs e)
        {
            string profile = CurrentProfile();
            string version = BridgeInstaller.InstalledVersion(profile);
            bool installed = BridgeInstaller.IsInstalled(profile);
            bool intact = installed && BridgeInstaller.Intact(profile);
            bool knownVersion = Version.TryParse(version, out var current);
            var bundled = Version.Parse(BridgeClient.ExpectedVersion);
            var menu = new ContextMenu { PlacementTarget = BridgeMenuButton, Placement = PlacementMode.Bottom };
            menu.Items.Add(new MenuItem
            {
                Header = BridgeLabel("已安装", "Installed") + "  " + (version ?? "—") +
                    "    ·    " + BridgeLabel("内置", "Bundled") + "  " + bundled,
                IsEnabled = false
            });
            menu.Items.Add(new Separator());
            void Add(string title, Action action)
            {
                var item = new MenuItem { Header = title };
                item.Click += (_, _) => action();
                menu.Items.Add(item);
            }

            string install = BridgeLabel("离线安装", "Install offline");
            if (!installed || !intact || (knownVersion && current < bundled))
            {
                if (installed)
                    install = !intact ? BridgeLabel("用内置版本修复", "Repair with bundled version")
                        : BridgeLabel("更新到内置版本", "Update to bundled version");
                if (!knownVersion || current <= bundled)
                    Add(install, () => _ = ChangeBridgeAsync(profile, install, false));
            }
            Add(BridgeLabel("查看连接状态和配置路径", "Connection status and profile path"), () =>
                MessageBox.Show(this, $"{BridgePillText.Text}\n\n{profile}\n\n" +
                    BridgeLabel("若已安装却未连接，请检查 DSH 中的插件开关，并在保存会话后重启 DSH。",
                        "If the bridge is installed but offline, check that it is enabled in DSH. Save your session and restart DSH."),
                    S("ManageBridge")));
            if (installed)
                Add(BridgeLabel("卸载", "Uninstall"), () => _ = ChangeBridgeAsync(profile, BridgeLabel("卸载", "Uninstall"), true));
            BridgeMenuButton.ContextMenu = menu;
            menu.IsOpen = true;
        }

        private async Task ChangeBridgeAsync(string profile, string title, bool uninstall)
        {
            if (MessageBox.Show(this, profile + "\n\n" + BridgeLabel(
                "工具箱将备份当前配置。完成后请保存会话并重启 DSH。",
                "The current profile will be backed up. After the change, save your session and restart DSH."),
                title, MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
                return;
            BridgeMenuButton.IsEnabled = false;
            try
            {
                var result = await Task.Run(() =>
                {
                    bool ok = uninstall ? BridgeInstaller.Uninstall(profile, out string message)
                        : BridgeInstaller.Install(profile, out message);
                    return (ok, message);
                });
                await RefreshBridgePill();
                MessageBox.Show(this, result.message, title, MessageBoxButton.OK,
                    result.ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            finally { BridgeMenuButton.IsEnabled = true; }
        }
    }
}
