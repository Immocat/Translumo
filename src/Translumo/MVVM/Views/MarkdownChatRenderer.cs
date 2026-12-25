using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownBlock = Markdig.Syntax.Block;
using DocumentList = System.Windows.Documents.List;

namespace Translumo.MVVM.Views
{
    internal static class MarkdownChatRenderer
    {
        private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();

        public static Section Render(string markdown, Run style, double lineHeight, TextAlignment alignment,
            string footer = null)
        {
            var section = new Section
            {
                FontFamily = style.FontFamily,
                Foreground = style.Foreground,
                FontSize = style.FontSize,
                LineHeight = lineHeight,
                TextAlignment = alignment
            };
            AppendBlocks(Markdown.Parse(markdown, Pipeline), section.Blocks, style.FontSize);
            if (!string.IsNullOrEmpty(footer))
            {
                section.Blocks.Add(new Paragraph(new Run(footer))
                {
                    FontSize = style.FontSize * 0.8,
                    LineHeight = double.NaN,
                    Margin = new Thickness(0, 4, 0, 2)
                });
            }
            return section;
        }

        private static void AppendBlocks(ContainerBlock container, BlockCollection blocks, double fontSize)
        {
            foreach (MarkdownBlock block in container)
            {
                switch (block)
                {
                    case HeadingBlock heading:
                        var title = CreateParagraph(heading);
                        title.FontWeight = FontWeights.Bold;
                        title.FontSize = fontSize + (heading.Level <= 2 ? 3 : 1);
                        title.Margin = new Thickness(0, 7, 0, 3);
                        blocks.Add(title);
                        break;
                    case ListBlock list:
                        var rendered = new DocumentList
                        {
                            MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                            Margin = new Thickness(0, 2, 0, 4),
                            Padding = new Thickness(22, 0, 0, 0)
                        };
                        if (list.IsOrdered && int.TryParse(list.OrderedStart, out var start) && start > 0)
                        {
                            rendered.StartIndex = start;
                        }
                        foreach (var item in list)
                        {
                            if (item is ListItemBlock itemBlock)
                            {
                                var entry = new ListItem();
                                AppendBlocks(itemBlock, entry.Blocks, fontSize);
                                rendered.ListItems.Add(entry);
                            }
                        }
                        blocks.Add(rendered);
                        break;
                    case QuoteBlock quote:
                        var quoted = new Section { Padding = new Thickness(12, 0, 0, 0), FontStyle = FontStyles.Italic };
                        AppendBlocks(quote, quoted.Blocks, fontSize);
                        blocks.Add(quoted);
                        break;
                    case CodeBlock code:
                        blocks.Add(new Paragraph(CodeRun(code.Lines.ToString())) { Margin = new Thickness(8, 3, 0, 5) });
                        break;
                    case ThematicBreakBlock:
                        blocks.Add(new Paragraph { Margin = new Thickness(0, 5, 0, 5) });
                        break;
                    case LeafBlock leaf:
                        blocks.Add(CreateParagraph(leaf));
                        break;
                }
            }
        }

        private static Paragraph CreateParagraph(LeafBlock block)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 4) };
            if (block.Inline != null)
            {
                AppendInlines(block.Inline, paragraph.Inlines);
            }
            else
            {
                paragraph.Inlines.Add(new Run(block.Lines.ToString()));
            }
            return paragraph;
        }

        private static void AppendInlines(ContainerInline container, InlineCollection target)
        {
            foreach (var item in container)
            {
                switch (item)
                {
                    case LiteralInline literal:
                        target.Add(new Run(literal.Content.ToString()));
                        break;
                    case CodeInline code:
                        target.Add(CodeRun(code.Content));
                        break;
                    case LineBreakInline lineBreak:
                        target.Add(lineBreak.IsHard ? new LineBreak() : new Run(" "));
                        break;
                    case EmphasisInline emphasis:
                        Span styled = emphasis.DelimiterCount == 2 ? new Bold() : new Italic();
                        AppendInlines(emphasis, styled.Inlines);
                        target.Add(styled);
                        break;
                    case AutolinkInline link:
                        target.Add(new Run(link.Url));
                        break;
                    case HtmlEntityInline entity:
                        target.Add(new Run(entity.Transcoded.ToString()));
                        break;
                    case ContainerInline children:
                        // Links and images contribute only their label. Nothing is fetched or opened.
                        AppendInlines(children, target);
                        break;
                }
            }
        }

        private static Run CodeRun(string text) => new(text) { FontFamily = new FontFamily("Consolas") };
    }
}
