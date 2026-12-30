using System.IO;
using DshExternalTools;

namespace WpfShell
{
    internal sealed class ProfileRestorePlan
    {
        private readonly ManifestStore store;
        private readonly string path;
        private readonly string original;
        private readonly string proposed;

        internal ProfileChange Change { get; }
        internal string Summary => Change.Summary;
        internal string Target => store.ManifestPath;
        internal string Source => path;
        internal bool Identical => original == proposed;

        internal ProfileRestorePlan(ManifestStore store, string backupPath)
        {
            this.store = store;
            path = store.CheckedBackupPath(backupPath);
            original = store.ReadManifestText();
            proposed = File.ReadAllText(path).TrimStart('\uFEFF');
            Change = new ProfileChange(store, original, proposed, restoring: true);
        }

        internal void Apply(bool force) => store.RestoreBackup(path, force, original, proposed);
    }
}
