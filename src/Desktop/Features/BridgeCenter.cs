using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DshExternalTools;
using static WpfShell.PageControls;

namespace WpfShell
{
    internal static class BridgeCenterOperations
    {
        private static int changing;

        internal static BridgeCenterTarget Capture(string profile)
        {
            if (string.IsNullOrWhiteSpace(profile)) throw new InvalidDataException(T("未选择配置。", "No profile selected."));
            profile = Path.GetFullPath(profile);
            foreach (string directory in new[] { profile, Path.Combine(profile, "node_modules") })
                if (new DirectoryInfo(directory).LinkTarget != null)
                    throw new IOException(T("配置或依赖目录已重定向，暂停修改。", "The profile or dependency directory is redirected. Changes paused."));
            string manifest = Path.Combine(profile, "package.json");
            byte[] bytes = File.ReadAllBytes(manifest);
            int offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            using (var doc = JsonDocument.Parse(bytes.AsMemory(offset)))
            {
                if (!doc.RootElement.TryGetProperty("dsh", out var dsh) ||
                    !dsh.TryGetProperty("profile", out var p) || !p.TryGetProperty("bundles", out var bundles) ||
                    bundles.ValueKind != JsonValueKind.Array)
                    throw new InvalidDataException(T("配置缺少插件列表。", "The profile has no bundle list."));
            }
            var fingerprint = new StringBuilder(Convert.ToHexString(SHA256.HashData(bytes)));
            string folder = Path.Combine(profile, "node_modules", BridgeInstaller.PackageName);
            bool missing = !Directory.Exists(folder) && !File.Exists(folder) && new DirectoryInfo(folder).LinkTarget == null;
            if (!missing && BridgeInstaller.InstalledVersion(profile) == null)
                throw new InvalidDataException(T("现有桥接目录无法识别，已保留。", "The existing bridge directory could not be identified and has been preserved."));
            fingerprint.Append('|').Append(new DirectoryInfo(folder).LinkTarget ?? "");
            foreach (string file in new[] { "package.json", "cordis.patch.yml", "lib/index.js", "lib/settings.js", "lib/composer.js", "lib/client.js" })
            {
                string path = Path.Combine(folder, file);
                fingerprint.Append('|').Append(file).Append(':');
                if (!File.Exists(path)) { fingerprint.Append("missing"); continue; }
                using var stream = File.OpenRead(path);
                fingerprint.Append(Convert.ToHexString(SHA256.HashData(stream)));
            }
            bool installed = BridgeInstaller.IsInstalled(profile);
            return new BridgeCenterTarget(profile, fingerprint.ToString(), BridgeInstaller.InstalledVersion(profile),
                installed, BridgeInstaller.Intact(profile), BridgeInstaller.CanMigratePackage(profile),
                missing, !missing && new DirectoryInfo(folder).LinkTarget == null);
        }

        internal static async Task ChangeAsync(Window owner, BridgeCenterTarget confirmed, bool uninstall, Func<string> currentProfile, bool reinstall = false)
        {
            if (confirmed == null || Interlocked.CompareExchange(ref changing, 1, 0) != 0) return;
            string title = uninstall ? T("卸载桥接", "Uninstall bridge") : T("安装或修复桥接", "Install or repair bridge");
            try
            {
                bool Allowed() => owner.IsLoaded && string.Equals(Path.GetFullPath(currentProfile()), confirmed.Profile, StringComparison.OrdinalIgnoreCase);
                if (!Allowed()) return;
                if (await Task.Run(() => ManifestStore.DshProcessCount()) != 0)
                {
                    if (owner.IsLoaded) MessageBox.Show(owner, T("请先保存会话并退出 DSH，再修改桥接。", "Save your sessions and exit DSH before changing the bridge."), title);
                    return;
                }
                string migration = !uninstall && confirmed.Migrate ? T("现有独立插件目录将移至备份。\n\n", "The standalone plugin folder will be moved to a backup.\n\n") : "";
                if (!Allowed() || MessageBox.Show(owner, confirmed.Profile + "\n\n" + migration + T("将备份配置。完成后请重新启动 DSH。", "The profile will be backed up. Restart DSH afterwards."),
                    title, MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
                var current = await Task.Run(() => Capture(confirmed.Profile));
                int processes = await Task.Run(() => ManifestStore.DshProcessCount());
                if (!Allowed() || !BridgeCenterRules.CanExecute(confirmed, current, processes) ||
                    (uninstall ? !BridgeCenterRules.CanRemove(current) : !(BridgeCenterRules.CanInstall(current, BridgeClient.ExpectedVersion) ||
                        (reinstall && BridgeCenterRules.CanReinstall(current, BridgeClient.ExpectedVersion)))))
                {
                    if (owner.IsLoaded) MessageBox.Show(owner, T("配置或 DSH 运行状态已变化，请刷新后重新确认。", "The profile or DSH state changed. Refresh and confirm again."), title);
                    return;
                }
                var result = await Task.Run(() =>
                {
                    void VerifyState()
                    {
                        if (ManifestStore.DshProcessCount() != 0 ||
                            File.Exists(Path.Combine(confirmed.Profile, ".dsh-external-tools", "safe-mode.json")))
                            throw new IOException(T("请退出 DSH 并解除安全模式后重试。", "Exit DSH and leave safe mode before retrying."));
                    }
                    void VerifyTarget()
                    {
                        VerifyState();
                        if (!BridgeCenterRules.SameTarget(confirmed, Capture(confirmed.Profile)))
                            throw new IOException(T("安装目标已变化，请刷新后重试。", "The installation changed. Refresh and retry."));
                    }
                    bool ok = uninstall ? BridgeInstaller.Uninstall(confirmed.Profile, out string message, VerifyTarget, VerifyState) :
                        BridgeInstaller.Install(confirmed.Profile, out message, confirmed.Migrate, VerifyTarget, VerifyState);
                    return (ok, message);
                });
                if (owner.IsLoaded) MessageBox.Show(owner, result.message, title, MessageBoxButton.OK,
                    result.ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (Exception error)
            {
                if (owner.IsLoaded) MessageBox.Show(owner, error.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { Interlocked.Exchange(ref changing, 0); }
        }
    }

    // The installation profile and the discovered host are independent. The probe never exposes credentials.
    internal sealed class BridgeCenterWindow : Window
    {
        private readonly Func<string> currentProfile;
        private readonly BridgeCenterLoads loads = new();
        private readonly CancellationTokenSource lifetime = new();
        private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(8) };
        private readonly TextBlock status = new() { Name = "BridgeCenterStatus", FontSize = 19, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock profileText = new() { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock installText = new() { TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock connectionText = new() { TextWrapping = TextWrapping.Wrap };
        private readonly WrapPanel capabilities = new();
        private bool blocked;
        private readonly TextBlock help = new() { TextWrapping = TextWrapping.Wrap };
        private readonly Button refresh, install, uninstall, hud;
        private BridgeCenterTarget target;
        private bool reading, changing;

        internal BridgeCenterWindow(Window owner, Func<string> currentProfile)
        {
            this.currentProfile = currentProfile;
            Owner = owner;
            Title = T("桥接管理中心", "Bridge management center");
            Width = 650; Height = 550; MinWidth = 460; MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Theme.StyleDialog(this);
            var root = new StackPanel { Margin = new Thickness(22) };
            var header = new DockPanel();
            refresh = Btn(T("刷新", "Refresh"), () => _ = RefreshAsync());
            refresh.Name = "BridgeCenterRefresh";
            DockPanel.SetDock(refresh, Dock.Right);
            header.Children.Add(refresh);
            header.Children.Add(Heading(Title, 23));
            root.Children.Add(header);
            var overview = new StackPanel();
            status.Text = T("正在检查连接…", "Checking connection…");
            overview.Children.Add(status);
            connectionText.Margin = new Thickness(0, 6, 0, 6);
            overview.Children.Add(connectionText);
            overview.Children.Add(capabilities);
            var connection = Card(overview);
            connection.SetResourceReference(Border.BackgroundProperty, "RowSelection");
            root.Children.Add(connection);
            var package = new StackPanel();
            package.Children.Add(Heading(T("本地插件", "Local plugin")));
            package.Children.Add(Hint(T("安装目标可能与在线服务使用的配置不同。", "This is the installation target. The online host's profile is not established.")));
            package.Children.Add(profileText);
            installText.Margin = new Thickness(0, 6, 0, 0);
            package.Children.Add(installText);
            root.Children.Add(Card(package));
            var actions = new StackPanel();
            actions.Children.Add(Heading(T("操作与排查", "Actions and troubleshooting")));
            help.Foreground = Muted; help.Margin = new Thickness(0, 0, 0, 10);
            actions.Children.Add(help);
            var buttons = new WrapPanel();
            install = Btn(T("安装 / 修复", "Install / repair"), () => _ = ChangeAsync(false), true); install.Name = "BridgeCenterInstall";
            uninstall = Btn(T("卸载", "Uninstall"), () => _ = ChangeAsync(true)); uninstall.Name = "BridgeCenterUninstall";
            hud = Btn(T("打开 HUD 测试", "Open HUD test"), () => _ = OpenHudAsync()); hud.Name = "BridgeCenterHud";
            foreach (var button in new[] { install, uninstall, hud }) buttons.Children.Add(button);
            actions.Children.Add(buttons);
            root.Children.Add(Card(actions));
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Loaded += async (_, _) => { await RefreshAsync(); if (!lifetime.IsCancellationRequested) timer.Start(); };
            timer.Tick += async (_, _) => await RefreshAsync();
            Closed += (_, _) => { timer.Stop(); loads.Close(); lifetime.Cancel(); };
            SetButtons();
        }

        private void SetButtons()
        {
            refresh.IsEnabled = !reading && !changing;
            install.IsEnabled = !blocked && !reading && !changing && BridgeCenterRules.CanInstall(target, BridgeClient.ExpectedVersion);
            uninstall.IsEnabled = !blocked && !reading && !changing && BridgeCenterRules.CanRemove(target);
            hud.IsEnabled = !changing;
        }

        private async Task RefreshAsync()
        {
            if (reading || changing || lifetime.IsCancellationRequested) return;
            reading = true;
            target = null;
            int ticket = loads.Begin();
            string profile = currentProfile();
            SetButtons();
            try
            {
                var capture = Task.Run(() => (Target: BridgeCenterOperations.Capture(profile),
                    Running: ManifestStore.DshProcessCount() != 0,
                    Safe: File.Exists(Path.Combine(profile, ".dsh-external-tools", "safe-mode.json"))));
                var probe = BridgeProbe.DiscoverAsync(lifetime.Token);
                BridgeCenterTarget result = null;
                string failure = null;
                bool running = false, safe = false;
                try { (result, running, safe) = await capture; } catch (Exception error) { failure = error.Message; }
                var peer = await probe;
                if (!loads.IsCurrent(ticket) || !string.Equals(profile, currentProfile(), StringComparison.OrdinalIgnoreCase)) return;
                target = result;
                blocked = running || safe;
                install.Content = result?.Installed != true ? T("安装桥接", "Install") :
                    result.Version != null && result.Version != BridgeClient.ExpectedVersion ? T("更新桥接", "Update") : T("修复桥接", "Repair");
                profileText.Text = profile;
                installText.Text = result == null ? T("无法读取配置：", "Cannot read profile: ") + failure :
                    T("已安装版本：", "Installed version: ") + (result.Installed ? BridgeClient.VersionLabel(result.Version) ?? T("未知", "unknown") : T("未安装", "not installed")) +
                    "  ·  " + T("内置版本：", "Bundled: ") + BridgeClient.DisplayVersion +
                    (result.Installed && !result.Intact ? T("  ·  文件不完整", "  ·  Files incomplete") : "");
                status.Text = peer == null ? T("未发现在线服务", "No reachable service found") : T("服务健康检查通过", "Service health check passed");
                status.Foreground = peer == null ? Muted : Success;
                connectionText.Text = peer == null ? T("服务可能尚未启动，或发现信息已失效。", "The service may be stopped or its discovery information may be stale.") :
                    T("发现的桥接版本：", "Discovered bridge version: ") + BridgeClient.VersionLabel(peer.Version);
                capabilities.Children.Clear();
                void Feature(string name, bool? enabled)
                {
                    var label = new TextBlock { Text = (enabled == true ? "✓  " : enabled == false ? "×  " : "–  ") + name,
                        Foreground = enabled == true ? Success : Muted, FontSize = 12 };
                    var badge = new Border { Child = label, Padding = new Thickness(9, 4, 9, 4),
                        Margin = new Thickness(0, 4, 6, 0), CornerRadius = new CornerRadius(8),
                        ToolTip = enabled == true ? T("可用", "Available") : enabled == false ? T("不可用", "Unavailable") : T("尚未连接", "Offline") };
                    badge.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
                    capabilities.Children.Add(badge);
                }
                var c = peer?.Capabilities;
                Feature(T("事件", "Events"), c?.Events);
                Feature(T("发送", "Send"), c?.Send);
                Feature(T("审批", "Approval"), c?.Approval);
                Feature(T("时间线", "Timeline"), c?.Timeline);
                Feature(T("通知", "Notifications"), c?.Notifications);
                Feature(T("输入框", "Composer"), c?.Composer);
                Feature(T("设置", "Settings"), c?.Settings);
                help.Text = safe ? T("安全模式下暂停安装和卸载。请先恢复正常模式。", "Leave safe mode before installing or removing the plugin.") :
                    running ? T("更改插件前请保存会话并退出 DSH。退出后可点击刷新。", "Save sessions and quit DSH before making changes, then refresh.") :
                    result == null ? T("检查配置路径及读取权限。仍可离线预览 HUD。", "Check the profile and file permissions. HUD preview is available offline.") :
                    result.Standalone && !BridgeCenterRules.CanInstall(result, BridgeClient.ExpectedVersion)
                    ? T("检测到独立安装的插件。请在 DSH 中管理或卸载，工具箱会保留原目录。", "Standalone installation. Manage or remove it in DSH. The original folder is preserved.") :
                    result.Installed && !BridgeCenterRules.CanInstall(result, BridgeClient.ExpectedVersion)
                    ? T("已保留当前版本。启动或重启 DSH 后，连接状态将自动刷新。", "Keeping the installed version. Connection status refreshes automatically after DSH starts.")
                    : T("工具箱会在修改前备份配置。安装后启动 DSH 即可连接，也可先离线预览 HUD。", "The profile is backed up before changes. Start DSH after installation or preview the HUD offline.");
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (loads.IsCurrent(ticket))
                {
                    target = null;
                    capabilities.Children.Clear();
                    connectionText.Text = installText.Text = profileText.Text = help.Text = "";
                    status.Foreground = Danger;
                    status.Text = T("检查失败：", "Check failed: ") + error.Message;
                }
            }
            finally { reading = false; if (loads.IsCurrent(ticket)) SetButtons(); }
        }

        private async Task ChangeAsync(bool remove)
        {
            if (changing || reading || target == null) return;
            changing = true; SetButtons();
            try { await BridgeCenterOperations.ChangeAsync(this, target, remove, currentProfile); }
            finally { changing = false; if (!lifetime.IsCancellationRequested) await RefreshAsync(); }
        }

        private async Task OpenHudAsync()
        {
            string profile = currentProfile();
            await HudLauncher.TryOpenAsync(this, profile, () => !lifetime.IsCancellationRequested &&
                string.Equals(profile, currentProfile(), StringComparison.OrdinalIgnoreCase));
        }
    }
}
