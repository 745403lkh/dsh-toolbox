using System;
using System.Globalization;

namespace WpfShell
{
    /// <summary>One DSH workspace as stored in storages/workspace.json.</summary>
    public class SessionEditWorkspace
    {
        public string Id;
        public string Path;
        public string Title;
        public int SessionCount;
        internal string[] IndexedIds = Array.Empty<string>();
        internal string[] Directories;
        internal int? AvailableCount;
        private string CountLabel => AvailableCount.HasValue && AvailableCount != SessionCount
            ? $"{AvailableCount}/{SessionCount}" : SessionCount.ToString(CultureInfo.InvariantCulture);

        public string Label => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileName(Path) : Title;
        public string SessionsLabel => CountLabel;
        public string ShortDisplay => Label + "  ·  " + CountLabel;

        public string Display
        {
            get
            {
                string name = string.IsNullOrEmpty(Title) ? Path : Title;
                return name + "  (" + CountLabel + ")  ·  " + Path;
            }
        }

        public override string ToString() { return Display; }
    }

    public class SessionEditResult
    {
        public int Count;
        public string BackupDir;
        public string NewWorkspaceId;
    }

}
