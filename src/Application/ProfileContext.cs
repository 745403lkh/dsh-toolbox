using System.IO;
using DshExternalTools;

namespace WpfShell
{
    internal sealed class ProfileContext
    {
        internal ManifestStore Store { get; private set; }
        internal ProfileSnapshot Snapshot { get; private set; }

        internal void Refresh(string directory = null)
        {
            // A failed profile switch must never expose the previous profile's state.
            Store = null;
            Snapshot = null;
            DshEnvironment.Refresh();
            Store = new ManifestStore(directory);
            if (File.Exists(Store.ManifestPath))
                Snapshot = Store.Describe();
        }
    }
}
