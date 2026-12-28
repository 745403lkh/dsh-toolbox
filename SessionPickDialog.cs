using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DshExternalTools;

namespace WpfShell
{
    /// <summary>Dialog that reuses WorkspaceSessionPicker (the repair window's picker) for the HUD.</summary>
    public class SessionPickDialog : Window
    {
        private readonly WorkspaceSessionPicker picker;

        public SessionConversationInfo Selected
        {
            get { return picker.SelectedSession; }
        }

        public SessionPickDialog(string dshHome, string currentSessionId)
        {
            Title = "切换会话";
            Width = 520;
            Height = 520;
            MinWidth = 420;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Theme.StyleDialog(this);
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            root.Children.Add(Theme.DialogHeader(this, Theme.DialogTitle(Title, "hud")));

            picker = new WorkspaceSessionPicker(dshHome);
            Grid.SetRow(picker, 1);
            root.Children.Add(picker);

            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Button ok = new Button { Content = "确定", Width = 84, Height = 30, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            Button cancel = new Button { Content = "取消", Width = 84, Height = 30, IsCancel = true };
            ok.Click += delegate
            {
                if (picker.SelectedSession == null)
                {
                    MessageBox.Show(this, "请先选一个会话。", "切换会话");
                    return;
                }
                DialogResult = true;
            };
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 2);
            root.Children.Add(buttons);

            Content = Theme.DialogFrame(root);
        }
    }
}
