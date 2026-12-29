using System.Collections.Generic;
using System.ComponentModel;

namespace WpfShell
{
    internal sealed class ShellViewModel : INotifyPropertyChanged
    {
        private readonly List<string> recent = new();
        private int revision;
        public event PropertyChangedEventHandler PropertyChanged;
        public string ActiveId { get; private set; } = "home";
        public string Title { get; private set; } = "";
        internal IReadOnlyList<string> Recent => recent;
        internal bool IsCurrent(int ticket) => revision == ticket;

        // Navigation is committed only once the replacement view has been created.
        internal int Display(string id, string title)
        {
            revision++;
            ActiveId = id;
            Title = title;
            if (id != "home" && id != "about")
            {
                recent.Remove(id);
                recent.Insert(0, id);
                if (recent.Count > 2) recent.RemoveAt(2);
            }
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActiveId)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
            return revision;
        }
    }
}
