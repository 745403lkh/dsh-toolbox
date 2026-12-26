using System;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
#if WPF_SHELL
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
#endif
using DshExternalTools;

namespace WpfShell
{
    public sealed class BackupSchedule
    {
        public string Profile { get; set; }
        public string Folder { get; set; } = FullBackupService.DefaultBackupRoot;
        public int Hours { get; set; }
        public int Keep { get; set; } = 10;
        public int Days { get; set; }
        public int LimitMB { get; set; }
        public DateTimeOffset Last { get; set; }
        public List<string> Automatic { get; set; } = new();
        public List<string> Locations { get; set; } = new();
        private static string FileName => Path.Combine(BridgeClient.StateDirectory, "schedule.json");
        private static readonly object Gate = new();
        internal static string LastError;

        public bool Due(DateTimeOffset now) => Hours > 0 && (now - Last).TotalHours >= Hours;

        public IEnumerable<BackupManifest> Expired(IEnumerable<BackupManifest> history, DateTimeOffset now)
        {
            // Older manifests may have a date only. Never let an unreadable date displace a good snapshot.
            static DateTimeOffset? Parse(string value) =>
                DateTimeOffset.TryParseExact(value, new[] { "yyyy-MM-dd", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
            decimal total = 0;
            int count = 0;
            foreach (var (entry, date) in history.Where(x => Automatic.Contains(x.BackupFolder) && x.TotalBytes >= 0)
                .Select(x => (Entry: x, Date: Parse(x.CreatedAt))).Where(x => x.Date.HasValue)
                .OrderByDescending(x => x.Date))
            {
                total += entry.TotalBytes;
                if (++count == 1) continue;
                if (count > Math.Max(1, Keep) || (LimitMB > 0 && total > (long)LimitMB * 1024 * 1024) ||
                    (Days > 0 && (now - date.Value).TotalDays > Days))
                    yield return entry;
            }
        }

        internal static BackupSchedule Load()
        {
            if (!File.Exists(FileName)) return new BackupSchedule();
            var plan = JsonSerializer.Deserialize<BackupSchedule>(File.ReadAllText(FileName));
            if (plan == null || plan.Automatic == null || plan.Locations == null || plan.Keep < 1 ||
                plan.Hours < 0 || plan.Days < 0 || plan.LimitMB < 0 || string.IsNullOrWhiteSpace(plan.Folder))
                throw new InvalidDataException("定时备份配置无效，请检查 " + FileName);
            return plan;
        }

        private void Save()
        {
            Directory.CreateDirectory(BridgeClient.StateDirectory);
            string temp = FileName + "." + Guid.NewGuid().ToString("N");
            try { File.WriteAllText(temp, JsonSerializer.Serialize(this)); File.Move(temp, FileName, true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static void Tick()
        {
            if (!Monitor.TryEnter(Gate)) return;
            try
            {
                if (!File.Exists(FileName)) return;
                using var lease = ToolboxWriteLock.Acquire(BridgeClient.StateDirectory, "schedule.lock");
                var schedule = Load();
                if (!schedule.Due(DateTimeOffset.Now) || string.IsNullOrWhiteSpace(schedule.Profile)) return;
                var profile = schedule.Profile;
                if (!File.Exists(Path.Combine(profile, "package.json")) || ManifestStore.DshProcessCount() > 0) return;
                var service = new FullBackupService(profile, FullBackupService.DetectDshHome(profile), schedule.Folder);
                var result = service.CreateBackup(new BackupOptions { Mode = BackupMode.Config }, CancellationToken.None, null);
                schedule.Automatic.Add(result.Path);
                schedule.Last = DateTimeOffset.Now;
                schedule.Save();
                LastError = null;
                if (result.Warnings.Count != 0) return;
                // An incomplete or unrestorable snapshot must never evict the last good one.
                var preview = service.PreviewRestore(result.Manifest, result.Path, CancellationToken.None);
                if (!result.Manifest.Items.Any(item => item.Category == "config" && item.RelativeTarget == "package.json") ||
                    preview.Unchanged != result.Manifest.FileCount)
                    throw new IOException("新快照与当前配置不一致，已保留历史备份。");
                var history = FullBackupService.ListBackups(profile, schedule.Folder);
                var expired = schedule.Expired(history, schedule.Last).ToList();
                if (!history.Any(x => x.BackupFolder == result.Path && x.ManifestHash == result.Manifest.ManifestHash) ||
                    expired.Any(x => x.BackupFolder == result.Path))
                    throw new IOException("无法确认新快照或创建时间，已保留历史备份。");
                foreach (var old in expired)
                {
                    service.RemoveSnapshot(old);
                    schedule.Automatic.Remove(old.BackupFolder);
                }
                schedule.Save();
            }
            catch (Exception ex) { LastError = ex.Message; }
            finally { Monitor.Exit(Gate); }
        }

        internal void UpdateSettings(string profile, string folder, int hours, int keep, int days, int limitMB)
        {
            using var lease = ToolboxWriteLock.Acquire(BridgeClient.StateDirectory, "schedule.lock");
            var updated = Load();
            // Merge the latest run history, but never overwrite another dialog's settings.
            if (updated.Profile != Profile || updated.Folder != Folder || updated.Hours != Hours ||
                updated.Keep != Keep || updated.Days != Days || updated.LimitMB != LimitMB)
                throw new IOException("计划已被修改，请重新打开设置。");
            if (updated.Profile != profile || updated.Folder != folder) updated.Last = default;
            updated.Profile = profile;
            updated.Folder = folder;
            if (!updated.Locations.Contains(folder)) updated.Locations.Add(folder);
            updated.Hours = hours; updated.Keep = keep; updated.Days = days; updated.LimitMB = limitMB;
            updated.Save();
            LastError = null;
        }

#if WPF_SHELL
        internal static void Start(Window owner)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
            timer.Tick += delegate { _ = Task.Run(Tick); };
            owner.Closed += delegate { timer.Stop(); };
            timer.Start();
            _ = Task.Run(Tick);
        }

        internal static void Configure(string profile)
        {
            var s = Load();
            string T(string zh, string en) => L.IsEnglish ? en : zh;
            var panel = new StackPanel { Margin = new Thickness(20) };
            var dialog = new Window { Owner = Application.Current.MainWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 540, SizeToContent = SizeToContent.Height, Content = panel, Title = T("定时配置快照", "Scheduled config snapshots") };
            Theme.StyleDialog(dialog);
            panel.Children.Add(new TextBlock { Text = T("工具箱运行时每 5 分钟检查一次。DSH 退出后才执行。只清理本计划在所选位置创建的快照，至少保留最新一份。", "Checks every five minutes while the toolbox runs. Waits for DSH to close. Retention applies only to scheduled snapshots here. The newest is kept."), TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = T("保存后使用此配置（替换原计划）", "Saving replaces the schedule with this profile") + "\n" + profile, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,10,0,6) });
            var folder = new Button { Content = s.Folder, Padding = new Thickness(6), ToolTip = T("选择存储目录", "Choose destination") };
            folder.Click += delegate
            {
                var picker = new Microsoft.Win32.OpenFolderDialog();
                if (picker.ShowDialog(dialog) == true) folder.Content = picker.FolderName;
            };
            panel.Children.Add(folder);
            TextBox Number(string label, int value)
            {
                var row = new DockPanel { Margin = new Thickness(0,10,0,0) };
                var field = new TextBox { Text = value.ToString(), Width = 90, Padding = new Thickness(4) };
                DockPanel.SetDock(field, Dock.Right);
                row.Children.Add(field);
                row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
                panel.Children.Add(row);
                return field;
            }
            var hours = Number(T("间隔小时数（0 关闭）", "Hours between snapshots (0 disables)"), s.Hours);
            var keep = Number(T("最多保留份数", "Snapshots to keep"), s.Keep);
            var days = Number(T("最多保留天数（0 不限）", "Age limit in days (0 unlimited)"), s.Days);
            var mb = Number(T("容量上限 MiB（0 不限）", "Size limit in MiB (0 unlimited)"), s.LimitMB);
            var save = new Button { Content = T("保存计划", "Save schedule"), Margin = new Thickness(0,16,0,0), Height = 32 };
            save.Click += delegate
            {
                if (!int.TryParse(hours.Text, out int h) || h < 0 || !int.TryParse(keep.Text, out int k) || k < 1 ||
                    !int.TryParse(days.Text, out int d) || d < 0 || !int.TryParse(mb.Text, out int m) || m < 0)
                { MessageBox.Show(T("请填写非负整数，至少保留一份。", "Enter nonnegative integers and keep at least one snapshot.")); return; }
                if (!Monitor.TryEnter(Gate)) { MessageBox.Show(T("正在备份，请稍后再试。", "Backup in progress. Retry shortly.")); return; }
                try
                {
                    s.UpdateSettings(profile, (string)folder.Content, h, k, d, m);
                    dialog.DialogResult = true;
                }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
                finally { Monitor.Exit(Gate); }
            };
            panel.Children.Add(save);
            if (dialog.ShowDialog() == true) _ = Task.Run(Tick);
        }
#endif
    }
}
