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

        internal static string ComposerProfile => Application.Current?.MainWindow is MainWindow main
            ? main.CurrentProfile() : BridgeInstaller.DefaultProfile;

        internal static async Task RepairComposerAsync(Window owner)
        {
            string profile = ComposerProfile;
            if (Version.TryParse(BridgeInstaller.InstalledVersion(profile), out var installed) &&
                installed > Version.Parse(BridgeClient.ExpectedVersion))
            {
                MessageBox.Show(owner, BridgeLabel("已安装的桥接版本较新，请检查 DSH 配置路径并更新工具箱。",
                    "A newer bridge is installed. Check the DSH profile and update the toolbox.") + "\n" + profile);
                return;
            }
            await ChangeBridgeAsync(profile, BridgeLabel("更新输入框桥接", "Update composer bridge"), false, owner);
        }

        private static async Task ChangeBridgeAsync(string profile, string title, bool uninstall, Window owner = null)
        {
            owner ??= Application.Current.MainWindow;
            var main = Application.Current.MainWindow as MainWindow;
            bool migrate = !uninstall && BridgeInstaller.CanMigratePackage(profile);
            string migration = migrate ? BridgeLabel(
                "检测到独立安装的桥接插件。将完整移出并保留原插件目录，改用工具箱内置版本。\n\n",
                "The existing standalone bridge folder will be moved to a backup and replaced with the bundled bridge.\n\n") : "";
            if (MessageBox.Show(owner, profile + "\n\n" + migration + BridgeLabel(
                "工具箱将备份当前配置。完成后请保存会话并重启 DSH。",
                "The current profile will be backed up. After the change, save your session and restart DSH."),
                title, MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
                return;
            if (main != null) main.BridgeMenuButton.IsEnabled = false;
            try
            {
                var result = await Task.Run(() =>
                {
                    bool ok = uninstall ? BridgeInstaller.Uninstall(profile, out string message)
                        : BridgeInstaller.Install(profile, out message, migrate);
                    return (ok, message);
                });
                if (main != null) await main.RefreshBridgePill();
                MessageBox.Show(owner.IsLoaded ? owner : Application.Current.MainWindow, result.message, title, MessageBoxButton.OK,
                    result.ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            finally { if (main != null) main.BridgeMenuButton.IsEnabled = true; }
        }
    }
}
