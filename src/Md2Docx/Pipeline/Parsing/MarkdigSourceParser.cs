using System.Text.RegularExpressions;
using Markdig;
using Md2Docx.Config;
using Md2Docx.Pipeline.Model;
using MdBlock = Markdig.Syntax.Block;
using MdCell = Markdig.Extensions.Tables.TableCell;
using MdCode = Markdig.Syntax.CodeBlock;
using MdCodeInline = Markdig.Syntax.Inlines.CodeInline;
using MdContainer = Markdig.Syntax.Inlines.ContainerInline;
using MdEmphasis = Markdig.Syntax.Inlines.EmphasisInline;
using MdFencedCode = Markdig.Syntax.FencedCodeBlock;
using MdHeading = Markdig.Syntax.HeadingBlock;
using MdLineBreak = Markdig.Syntax.Inlines.LineBreakInline;
using MdLink = Markdig.Syntax.Inlines.LinkInline;
using MdList = Markdig.Syntax.ListBlock;
using MdListItem = Markdig.Syntax.ListItemBlock;
using MdLiteral = Markdig.Syntax.Inlines.LiteralInline;
using MdParagraph = Markdig.Syntax.ParagraphBlock;
using MdRow = Markdig.Extensions.Tables.TableRow;
using MdTable = Markdig.Extensions.Tables.Table;

namespace Md2Docx.Pipeline.Parsing;

/// <summary>
/// Адаптер Markdown → общее IR. Markdig остаётся только на этом этапе:
/// дальше пайплайн работает с типизированными DocBlock.
/// </summary>
public sealed class MarkdigSourceParser(MappingConfig config)
{
    private readonly MarkdownPipeline _pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();
    private readonly Regex? _captionRegex = string.IsNullOrEmpty(config.Rules.Image.CaptionRegex)
        ? null
        : new Regex(config.Rules.Image.CaptionRegex, RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public IReadOnlyList<DocBlock> Parse(string markdown)
    {
        var document = Markdown.Parse(markdown, _pipeline);
        var blocks = new List<DocBlock>();
        foreach (var block in document)
        {
            WriteBlock(block, blocks);
        }

        return blocks;
    }

    private void WriteBlock(MdBlock block, List<DocBlock> blocks)
    {
        switch (block)
        {
            case MdHeading heading:
                blocks.Add(new HeadingBlock(heading.Level, ConvertInlines(heading.Inline)));
                break;
            case MdFencedCode fenced:
                blocks.Add(new CodeBlock(fenced.Info ?? string.Empty, Normalize(fenced.Lines.ToString())));
                break;
            case MdCode code:
                blocks.Add(new CodeBlock(string.Empty, Normalize(code.Lines.ToString())));
                break;
            case MdParagraph paragraph:
                WriteParagraph(paragraph, blocks);
                break;
            case MdList list:
                blocks.Add(ConvertList(list));
                break;
            case MdTable table:
                blocks.Add(ConvertTable(table));
                break;
            default:
                // HTML-блоки и горизонтальные линии в ГОСТ-документах не используются.
                break;
        }
    }

    private void WriteParagraph(MdParagraph paragraph, List<DocBlock> blocks)
    {
        var inlines = ConvertInlines(paragraph.Inline);
        if (inlines.Count == 1 && inlines[0] is ImageInline image)
        {
            blocks.Add(new ImageBlock(image.Url, image.Alt));
            return;
        }

        var isCaption = _captionRegex?.IsMatch(InlineText.Plain(inlines)) == true;
        blocks.Add(new ParagraphBlock(inlines, isCaption));
    }

    private static ListBlock ConvertList(MdList list)
    {
        var items = new List<ListItem>();
        foreach (var item in list.OfType<MdListItem>())
        {
            var inlines = new List<InlineNode>();
            foreach (var child in item)
            {
                if (child is MdParagraph paragraph)
                {
                    inlines.AddRange(ConvertInlines(paragraph.Inline));
                }
            }

            items.Add(new ListItem(inlines));
        }

        return new ListBlock(items);
    }

    private static TableBlock ConvertTable(MdTable table)
    {
        var rows = new List<TableRow>();
        foreach (var mdRow in table.OfType<MdRow>())
        {
            var cells = new List<TableCell>();
            foreach (var mdCell in mdRow.OfType<MdCell>())
            {
                var inlines = new List<InlineNode>();
                foreach (var cellBlock in mdCell)
                {
                    if (cellBlock is MdParagraph paragraph)
                    {
                        inlines.AddRange(ConvertInlines(paragraph.Inline));
                    }
                }

                cells.Add(new TableCell(inlines));
            }

            rows.Add(new TableRow(cells));
        }

        return new TableBlock(rows);
    }

    private static IReadOnlyList<InlineNode> ConvertInlines(MdContainer? container)
    {
        var result = new List<InlineNode>();
        if (container is null)
        {
            return result;
        }

        foreach (var inline in container)
        {
            switch (inline)
            {
                case MdLiteral literal:
                    result.Add(new TextInline(literal.Content.ToString()));
                    break;
                case MdEmphasis emphasis:
                    result.Add(new StyleInline(
                        emphasis.DelimiterCount >= 2,
                        emphasis.DelimiterCount == 1,
                        ConvertInlines(emphasis)));
                    break;
                case MdCodeInline code:
                    result.Add(new CodeInline(code.Content));
                    break;
                case MdLink link when link.IsImage:
                    result.Add(new ImageInline(
                        link.Url ?? string.Empty, InlineText.Plain(ConvertInlines(link))));
                    break;
                case MdLink link:
                    result.Add(new LinkInline(
                        InlineText.Plain(ConvertInlines(link)), link.Url ?? string.Empty));
                    break;
                case MdLineBreak:
                    result.Add(new LineBreakInline());
                    break;
                case MdContainer nested:
                    result.AddRange(ConvertInlines(nested));
                    break;
                default:
                    break;
            }
        }

        return result;
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
}
