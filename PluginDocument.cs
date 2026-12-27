using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DshExternalTools;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Md = Markdig.Syntax;
using InlineMd = Markdig.Syntax.Inlines;
using Tables = Markdig.Extensions.Tables;

namespace WpfShell
{
    internal static class PluginDocument
    {
        private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
            .UsePipeTables().UseEmphasisExtras(EmphasisExtraOptions.Strikethrough).Build();
        private static readonly FontFamily Mono = new("Consolas, Microsoft YaHei UI");
        private static Brush Color(string key) => (Brush)Application.Current.FindResource(key);

        internal static RichTextBox Create(BundleInfo bundle, string metadata, string readme, bool compact)
        {
            var doc = new FlowDocument
            {
                PagePadding = compact ? new Thickness(0, 0, 6, 0) : new Thickness(16, 10, 16, 12),
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = compact ? 12.5 : 14, Foreground = Color("InkBrush"),
                TextAlignment = TextAlignment.Left, LineHeight = compact ? 20 : 23
            };
            var details = new Paragraph(new Run(metadata)) { FontSize = 12, LineHeight = 19,
                Foreground = Color("MutedBrush"), Margin = new Thickness(0, 6, 0, 12) };
            if (!compact) doc.Blocks.Add(details);
            if (!string.IsNullOrWhiteSpace(bundle.Description))
                Append(doc.Blocks, bundle.Description);
            if (!string.IsNullOrEmpty(readme))
            {
                doc.Blocks.Add(SectionLabel(L.IsEnglish ? "README excerpt" : "README 摘要"));
                Append(doc.Blocks, readme);
            }
            if (compact)
            {
                doc.Blocks.Add(SectionLabel(L.IsEnglish ? "Package details" : "包信息"));
                doc.Blocks.Add(details);
            }
            return new RichTextBox(doc)
            {
                IsReadOnly = true, IsDocumentEnabled = true, IsUndoEnabled = false,
                Background = compact ? Brushes.Transparent : Color("SurfaceBrush"),
                BorderThickness = new Thickness(0), Padding = new Thickness(0),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
        }

        private static Paragraph SectionLabel(string label) => new(new Run(label))
        {
            BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Color("LineBrush"),
            Padding = new Thickness(0, 8, 0, 0), Margin = new Thickness(0, 10, 0, 6),
            Foreground = Color("MutedBrush"), FontSize = 12, FontWeight = FontWeights.SemiBold
        };

        // Construct only native document elements. Never load embedded HTML, XAML or image URLs.
        private static void Append(BlockCollection output, string markdown)
        {
            var section = new Section();
            try
            {
                RenderBlocks(section.Blocks, Markdown.Parse(markdown, Pipeline));
                if (section.Blocks.Count > 0) output.Add(section);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                output.Add(new Paragraph(new Run(markdown)));
            }
        }

        private static void RenderBlocks(BlockCollection output, Md.ContainerBlock blocks)
        {
            foreach (var block in blocks)
            {
                switch (block)
                {
                    case Md.HeadingBlock heading:
                        var title = Text(heading);
                        title.FontSize = heading.Level switch { 1 => 18, 2 => 16, _ => 14 };
                        title.FontWeight = FontWeights.Bold;
                        title.LineHeight = title.FontSize + 9;
                        title.Margin = new Thickness(0, 9, 0, 4);
                        output.Add(title);
                        break;
                    case Md.ParagraphBlock paragraph:
                        output.Add(Text(paragraph));
                        break;
                    case Md.CodeBlock code:
                        output.Add(new Paragraph(new Run(code.Lines.ToString()))
                        {
                            FontFamily = Mono, FontSize = 12.5, LineHeight = 18,
                            Background = Color("RowSelection"), Padding = new Thickness(9, 7, 9, 7),
                            Margin = new Thickness(0, 4, 0, 9)
                        });
                        break;
                    case Md.ThematicBreakBlock:
                        output.Add(new Paragraph { BorderBrush = Color("LineBrush"),
                            BorderThickness = new Thickness(0, 1, 0, 0), LineHeight = 2,
                            Margin = new Thickness(0, 8, 0, 4) });
                        break;
                    case Md.QuoteBlock quote:
                        var note = new Section { BorderThickness = new Thickness(3, 0, 0, 0),
                            BorderBrush = Color("AccentBrush"), Padding = new Thickness(9, 0, 0, 0),
                            Foreground = Color("MutedBrush"), Margin = new Thickness(0, 4, 0, 8) };
                        RenderBlocks(note.Blocks, quote);
                        output.Add(note);
                        break;
                    case Md.ListBlock list:
                        var items = new List { MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                            Margin = new Thickness(0, 0, 0, 5), Padding = new Thickness(21, 0, 0, 0) };
                        if (int.TryParse(list.OrderedStart, out int start) && start > 0) items.StartIndex = start;
                        foreach (Md.ListItemBlock entry in list)
                        {
                            var item = new ListItem();
                            RenderBlocks(item.Blocks, entry);
                            items.ListItems.Add(item);
                        }
                        output.Add(items);
                        break;
                    case Tables.Table table:
                        var grid = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 8) };
                        var rows = new TableRowGroup();
                        grid.RowGroups.Add(rows);
                        foreach (Tables.TableRow row in table)
                        {
                            var line = new TableRow();
                            if (row.IsHeader) { line.FontWeight = FontWeights.Bold; line.Background = Color("RowSelection"); }
                            foreach (Tables.TableCell cell in row)
                            {
                                var field = new TableCell { BorderBrush = Color("LineBrush"),
                                    BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(4, 4, 4, 0) };
                                RenderBlocks(field.Blocks, cell);
                                line.Cells.Add(field);
                            }
                            rows.Rows.Add(line);
                        }
                        output.Add(grid);
                        break;
                    case Md.HtmlBlock html:
                        output.Add(new Paragraph(new Run(html.Lines.ToString())) { Foreground = Color("MutedBrush") });
                        break;
                }
            }
        }

        private static Paragraph Text(Md.LeafBlock block)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 6) };
            if (block.Inline != null) RenderInlines(paragraph.Inlines, block.Inline);
            return paragraph;
        }

        private static void RenderInlines(InlineCollection output, InlineMd.ContainerInline inlines, bool insideLink = false)
        {
            foreach (var inline in inlines)
            {
                switch (inline)
                {
                    case InlineMd.LiteralInline literal: output.Add(new Run(literal.Content.ToString())); break;
                    case InlineMd.HtmlEntityInline entity: output.Add(new Run(entity.Transcoded.ToString())); break;
                    case InlineMd.LineBreakInline br: output.Add(br.IsHard ? new LineBreak() : new Run(" ")); break;
                    case InlineMd.CodeInline code:
                        output.Add(new Run(code.Content) { FontFamily = Mono, Background = Color("RowSelection") });
                        break;
                    case InlineMd.EmphasisInline emphasis:
                        Span styled = emphasis.DelimiterChar == '~' ? new Span { TextDecorations = TextDecorations.Strikethrough }
                            : emphasis.DelimiterCount >= 2 ? new Bold() : new Italic();
                        RenderInlines(styled.Inlines, emphasis, insideLink);
                        output.Add(styled);
                        break;
                    case InlineMd.LinkInline link:
                        var label = insideLink ? new Span() : Link(link.Url);
                        if (link.IsImage) label.Inlines.Add(new Run(L.IsEnglish ? "Image" : "图片"));
                        if (link.IsImage && link.FirstChild != null) label.Inlines.Add(new Run(" · "));
                        if (link.FirstChild != null) RenderInlines(label.Inlines, link, insideLink || label is Hyperlink);
                        else if (!link.IsImage) label.Inlines.Add(new Run(link.Url));
                        output.Add(label);
                        break;
                    case InlineMd.AutolinkInline auto:
                        var address = insideLink ? new Span() : Link(auto.Url);
                        address.Inlines.Add(new Run(auto.Url));
                        output.Add(address);
                        break;
                    case InlineMd.ContainerInline nested: RenderInlines(output, nested, insideLink); break;
                }
            }
        }

        private static Span Link(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
                uri.UserInfo.Length != 0) return new Span { ToolTip = url };
            var link = new Hyperlink { Foreground = Color("AccentInkBrush"), ToolTip = uri.AbsoluteUri };
            link.Click += (_, _) =>
            {
                string prompt = L.IsEnglish ? "Open in browser?" : "在浏览器中打开？";
                if (MessageBox.Show(uri.AbsoluteUri, prompt, MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
                try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
                catch (System.ComponentModel.Win32Exception ex) { MessageBox.Show(ex.Message); }
            };
            return link;
        }
    }
}
