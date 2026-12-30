using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using DshExternalTools;

namespace WpfShell
{
    internal sealed class DesktopController
    {
        private readonly Window owner;
        private readonly ProfileContext profile = new ProfileContext();
        internal ManifestStore Store => profile.Store;
        internal ProfileSnapshot Snapshot => profile.Snapshot;

        internal DesktopController(Window owner)
        {
            this.owner = owner;
        }

        internal void RefreshState()
        {
            try { profile.Refresh(); }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, L.T("读取失败"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal bool AllowWrite()
        {
            bool force;
            return AllowWrite(out force);
        }

        internal bool AllowWrite(out bool force)
        {
            force = false;
            if (ManifestStore.DshProcessCount() == 0) return true;
            force = MessageBox.Show(owner,
                L.IsEnglish
                    ? "DSH is running. Changes may be overwritten or lost. Close DSH first if possible. Force this operation only?"
                    : "DSH 正在运行，修改可能被覆盖或丢失。建议退出 DSH 后重试。仅本次强制写入？",
                L.T("强制写入"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
            return force;
        }

        internal bool RestoreBackup(BackupInfo backup, Func<bool> stillCurrent)
        {
            if (backup == null || !stillCurrent()) return false;
            var store = Store;
            var plan = new ProfileRestorePlan(store, backup.Path);
            if (RestoreReviewWindow.Profile(owner, plan).ShowDialog() != true || plan.Identical ||
                !stillCurrent() || !ReferenceEquals(store, Store) || !AllowWrite(out bool forceRestoreBackup) ||
                !stillCurrent() || !ReferenceEquals(store, Store)) return false;
            try
            {
                plan.Apply(forceRestoreBackup);
                RefreshState();
                MessageBox.Show(owner, L.IsEnglish ? "Profile restored. Restart DSH to verify." : "已恢复备份。请重启 DSH 验证。",
                    L.IsEnglish ? "Done" : "完成", MessageBoxButton.OK, MessageBoxImage.Information);
                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, L.IsEnglish ? "Restore failed" : "恢复失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }
        }

        internal void ResetPatch(Func<bool> stillCurrent = null)
        {
            var target = Store;
            if (target == null || (stillCurrent != null && !stillCurrent())) return;
            byte[] expectedPatch = target.ReadPatchSnapshot();
            if (MessageBox.Show(owner,
                "把 cordis.patch.yml 重置为 []？\n\n会先备份原文件。这会清空用户 patch 层，但不会删除 bundle。",
                "重置 patch 层", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }
            if ((stillCurrent != null && !stillCurrent()) || !AllowWrite(out bool force) || (stillCurrent != null && !stillCurrent())) return;
            try
            {
                target.ResetPatchLayer(force, expectedPatch, true);
                RefreshState();
                MessageBox.Show(owner, "cordis.patch.yml 已重置为 []。\n原文件已备份。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "重置失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void ToggleSafeMode(bool startAfter, Func<bool> stillCurrent = null)
        {
            var target = Store;
            if (target == null || Snapshot == null || (stillCurrent != null && !stillCurrent())) return;
            string original = target.ReadManifestText();
            if (Snapshot.SafeMode)
            {
                string record = File.ReadAllText(target.SafeModePath, System.Text.Encoding.UTF8).TrimStart('\uFEFF');
                if (MessageBox.Show(owner, "退出安全模式并恢复之前停用的插件？\n\n当前配置会先备份。",
                    "退出安全模式", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    return;
                }
                bool forceExitSafeMode; if ((stillCurrent != null && !stillCurrent()) || !AllowWrite(out forceExitSafeMode) || (stillCurrent != null && !stillCurrent())) return;
                try
                {
                    string message = target.ExitSafeMode(forceExitSafeMode, original, record);
                    RefreshState();
                    MessageBox.Show(owner, message, "已退出安全模式", MessageBoxButton.OK, MessageBoxImage.Information);
                    if (startAfter && (stillCurrent == null || stillCurrent())) StartDsh();
                }
                catch (Exception error)
                {
                    MessageBox.Show(owner, error.Message, "退出失败", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return;
            }

            var selectedBundles = target.GetBundles((Dictionary<string, object>)ManifestStore.Parse(original));
            string impact = (L.IsEnglish ? "Keep: " : "保留：") + string.Join(", ", selectedBundles.FindAll(target.IsProtected).ToArray())
                + "\n\n" + (L.IsEnglish ? "Temporarily disable: " : "临时停用：") + string.Join(", ", selectedBundles.FindAll(name => !target.IsProtected(name)).ToArray());
            if (MessageBox.Show(owner, impact + (L.IsEnglish ? "\n\nBack up and continue?" : "\n\n备份后继续？"),
                L.T("进入安全模式"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }
            bool forceEnterSafeMode; if ((stillCurrent != null && !stillCurrent()) || !AllowWrite(out forceEnterSafeMode) || (stillCurrent != null && !stillCurrent())) return;
            try
            {
                string message = target.EnterSafeMode(forceEnterSafeMode, original);
                RefreshState();
                MessageBox.Show(owner, message + "\n\n现在可以启动 DSH 验证。", "已进入安全模式", MessageBoxButton.OK, MessageBoxImage.Information);
                if (startAfter && (stillCurrent == null || stillCurrent())) StartDsh();
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "进入失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void OpenPnpmTerminal(Func<bool> stillCurrent = null)
        {
            var target = Store;
            if (target == null || (stillCurrent != null && !stillCurrent())) return;
            if (MessageBox.Show(owner,
                "将打开命令提示符，在 profile 目录执行：\n\npnpm install --prefer-offline\n\n可能需要几分钟并访问网络。继续？",
                "修复依赖", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }
            try
            {
                if (stillCurrent != null && !stillCurrent()) return;
                ProcessStartInfo info = new ProcessStartInfo("cmd.exe");
                info.WorkingDirectory = target.ProfileDir;
                info.Arguments = "/d /k pnpm install --prefer-offline";
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "无法打开终端", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void KillDsh(Func<bool> stillCurrent = null)
        {
            if (stillCurrent != null && !stillCurrent()) return;
            var approved = new HashSet<DshProcessIdentity>();
            foreach (Process process in ManifestStore.DshProcesses())
            {
                try { approved.Add(new DshProcessIdentity(process.Id, process.StartTime.ToUniversalTime())); }
                catch { /* Process exited or could not be safely identified. */ }
                finally { process.Dispose(); }
            }
            if (approved.Count == 0)
            {
                MessageBox.Show(owner, "没有可确认的正在运行 DSH 进程。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (MessageBox.Show(owner,
                "结束 " + approved.Count + " 个 DeepSeek Harness 进程？\n\n未保存的会话可能丢失。",
                "结束 DSH", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes ||
                (stillCurrent != null && !stillCurrent())) return;
            int killed = 0;
            foreach (Process process in ManifestStore.DshProcesses())
            {
                try
                {
                    // Do not terminate a newly started process or a reused PID that
                    // did not exist in the set presented to the user.
                    if (!approved.Contains(new DshProcessIdentity(process.Id, process.StartTime.ToUniversalTime()))) continue;
                    process.Kill(); killed++;
                }
                catch { }
                finally { process.Dispose(); }
            }
            System.Threading.Thread.Sleep(400);
            RefreshState();
            MessageBox.Show(owner, "已请求结束 " + killed + " 个进程。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        internal void StartDsh()
        {
            string executable = ManifestStore.FindDshExecutable();
            if (executable == null)
            {
                MessageBox.Show(owner,
                    "没有找到 DeepSeek Harness.exe。\n\n可以从开始菜单启动 DSH，或设置 DSH_NODE_EXECUTABLE 环境变量。",
                    "未找到 DSH", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(executable);
                info.UseShellExecute = true;
                info.WorkingDirectory = Path.GetDirectoryName(executable);
                Process.Start(info);
                MessageBox.Show(owner, "已启动：\n" + executable, "启动 DSH", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void ChooseProfile(Func<bool> stillCurrent = null)
        {
            if (stillCurrent != null && !stillCurrent()) return;
            var dialog = new Microsoft.Win32.OpenFolderDialog();
            dialog.Title = "选择包含 package.json 的 DSH profile 目录";
            if (Store != null && Directory.Exists(Store.ProfileDir)) dialog.InitialDirectory = Store.ProfileDir;
            if (dialog.ShowDialog(owner) != true || (stillCurrent != null && !stillCurrent())) return;
            string directory = dialog.FolderName;
            if (!File.Exists(Path.Combine(directory, "package.json")))
            {
                MessageBox.Show(owner, "该目录没有 package.json，不是 DSH profile。", "无效目录", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ManifestStore.SaveProfile(directory);
            RefreshState();
        }

        internal void OpenFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                MessageBox.Show(owner, "目录不存在：" + path, "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("explorer.exe");
                info.Arguments = "\"" + path + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "打开失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        internal void OpenLogFolder(string selectedPath)
        {
            string path = selectedPath;
            if (string.IsNullOrEmpty(path) && Store != null)
            {
                List<string> logs = ManifestStore.FindLogFiles(Store.ProfileDir);
                if (logs.Count > 0) path = logs[0];
            }
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                OpenFolder(Path.GetDirectoryName(path));
                return;
            }
            if (Store != null) OpenFolder(Store.ProfileDir);
        }

        internal void OpenReadme()
        {
            string readme = Path.Combine(AppContext.BaseDirectory, "README.md");
            if (!File.Exists(readme))
            {
                MessageBox.Show(owner, "没有找到 README.md。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(readme);
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "打开失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
