using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static WpfShell.PageControls;

namespace WpfShell
{
    // Read-only FlowDocument keeps message text selectable without interpreting markup.
    internal sealed class SessionReader : Border
    {
        private readonly TextBlock heading = new() { FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly FlowDocument document = new() { PagePadding = new Thickness(14, 10, 14, 10), FontSize = 13 };
        private readonly RichTextBox transcript;
        private readonly Button copy;
        private string selectedId;

        internal SessionReader()
        {
            VerticalAlignment = VerticalAlignment.Top;
            BorderBrush = Line;
            BorderThickness = new Thickness(1);
            SetResourceReference(CornerRadiusProperty, "FieldRadius");
            SetResourceReference(BackgroundProperty, "SurfaceBrush");
            var header = new DockPanel { Margin = new Thickness(12, 6, 8, 6) };
            copy = Btn(T("复制 ID", "Copy ID"), CopyId);
            copy.Height = 25;
            copy.MinWidth = 0;
            copy.FontSize = 11;
            copy.Margin = new Thickness(6, 0, 0, 0);
            copy.Padding = new Thickness(8, 0, 8, 0);
            DockPanel.SetDock(copy, Dock.Right);
            header.Children.Add(copy);
            header.Children.Add(heading);
            var cap = new Border { Child = header, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(cap, Dock.Top);
            transcript = new RichTextBox(document)
            {
                IsReadOnly = true, IsUndoEnabled = false, IsDocumentEnabled = false, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Foreground = Ink, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Child = new DockPanel { Children = { cap, transcript } };
            Select(null);
        }

        private void CopyId()
        {
            if (selectedId == null) return;
            try { Clipboard.SetText(selectedId); MainWindow.Notify(T("已复制会话 ID", "Session ID copied")); }
            catch (System.Runtime.InteropServices.ExternalException)
            { MainWindow.Notify(T("剪贴板正忙，请重试。", "Clipboard busy. Try again.")); }
        }

        internal void Select(SessionConversationInfo item)
        {
            selectedId = item?.Id;
            heading.Text = item?.TitleDisplay ?? T("会话预览", "Conversation preview");
            heading.ToolTip = item?.Id;
            copy.IsEnabled = item != null;
            Status(item == null ? T("选择会话，查看最近 30 条消息。", "Select a conversation to read its last 30 messages.")
                : T("正在读取…", "Reading…"));
        }

        internal void Status(string text)
        {
            document.Blocks.Clear();
            document.Blocks.Add(new Paragraph(new Run(text)) { Foreground = Muted, Margin = new Thickness(0, 8, 0, 0) });
        }

        internal void ShowMessages(IReadOnlyList<SessionMessage> messages)
        {
            if (messages.Count == 0) { Status(T("暂无文本消息", "No text messages")); return; }
            document.Blocks.Clear();
            foreach (var message in messages) Append(message.Role == "AI", message.Text);
            transcript.ScrollToEnd();
            Motion.Enter(transcript, 4);
        }

        internal void Append(bool assistant, string text)
        {
            var role = new Paragraph(new Run(assistant ? "AI" : T("你", "You")))
            {
                Foreground = assistant ? Muted : Accent, FontWeight = FontWeights.SemiBold,
                FontSize = 12, Margin = new Thickness(0, 0, 0, 4)
            };
            document.Blocks.Add(role);
            var paragraph = new Paragraph(new Run(text)) { Foreground = Ink, LineHeight = 21,
                Margin = new Thickness(0, 0, 0, 14) };
            if (!assistant)
            {
                paragraph.SetResourceReference(TextElement.BackgroundProperty, "RowSelection");
                paragraph.Padding = new Thickness(9, 6, 9, 6);
            }
            document.Blocks.Add(paragraph);
        }

        internal void Submitted(string text)
        {
            Append(false, text);
            transcript.ScrollToEnd();
        }
    }
}
