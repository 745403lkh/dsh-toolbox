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

        internal string Summary { get; }

        internal ProfileRestorePlan(ManifestStore store, string backupPath)
        {
            this.store = store;
            path = store.CheckedBackupPath(backupPath);
            original = store.ReadManifestText();
            proposed = File.ReadAllText(path).TrimStart('\uFEFF');
            Summary = new ProfileChange(store, original, proposed, restoring: true).Summary;
        }

        internal void Apply(bool force) => store.RestoreBackup(path, force, original, proposed);
    }
}
