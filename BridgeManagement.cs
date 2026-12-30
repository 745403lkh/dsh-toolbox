using System;
using System.Threading.Tasks;
using System.Windows;
using DshExternalTools;

namespace WpfShell
{
    public partial class MainWindow
    {
        private void ManageBridge_Click(object sender, RoutedEventArgs e)
        {
            new BridgeCenterWindow(this, CurrentProfile).ShowDialog();
            _ = RefreshBridgePill();
        }

        internal static string ComposerProfile => Application.Current?.MainWindow is MainWindow main
            ? main.CurrentProfile() : BridgeInstaller.DefaultProfile;

        internal static async Task RepairComposerAsync(Window owner)
        {
            try
            {
                string profile = ComposerProfile;
                var target = await Task.Run(() => BridgeCenterOperations.Capture(profile));
                if (!BridgeCenterRules.CanInstall(target, BridgeClient.ExpectedVersion) &&
                    !BridgeCenterRules.CanReinstall(target, BridgeClient.ExpectedVersion))
                {
                    if (owner.IsLoaded) MessageBox.Show(owner, L.IsEnglish
                        ? "The installed bridge is current, newer, or cannot be safely identified. Check the bridge center."
                        : "桥接已是当前版本、版本较新或无法安全识别，请检查桥接管理中心。");
                    return;
                }
                await BridgeCenterOperations.ChangeAsync(owner, target, false, () => ComposerProfile, true);
            }
            catch (Exception error)
            {
                if (owner.IsLoaded) MessageBox.Show(owner, error.Message);
            }
        }
    }
}
