using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Config;
using Md2Docx.Pipeline.Model;
using Md2Docx.Renderer.Renderers;
using OoxmlTableCell = DocumentFormat.OpenXml.Wordprocessing.TableCell;
using OoxmlTableRow = DocumentFormat.OpenXml.Wordprocessing.TableRow;

namespace Md2Docx.Renderer;

/// <summary>
/// Финал пайплайна: DocBlock[] → OOXML. Не зависит от Markdig —
/// разбор входного текста выполняется на предыдущих этапах.
/// </summary>
public sealed class DocxRenderer(MainDocumentPart part, MappingConfig config, StyleResolver styles)
{
    private readonly Stack<Paragraph> _paragraphs = new();

    public MainDocumentPart Part { get; } = part;
    public MappingConfig Config { get; } = config;
    public StyleResolver Styles { get; } = styles;
    public Body Body { get; } = part.Document?.Body
                                ?? throw new InvalidOperationException("DOCX не содержит Body.");
    public string SourceDirectory { get; init; } = Directory.GetCurrentDirectory();

    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public string? CharacterStyle { get; set; }

    public Paragraph? CurrentParagraph => _paragraphs.Count > 0 ? _paragraphs.Peek() : null;

    public void Render(IReadOnlyList<DocBlock> blocks)
    {
        foreach (var block in blocks)
        {
            WriteBlock(block);
        }
    }

    public string StyleId(string key) => Styles.Resolve(Config.Styles.ByKey(key));

    public Paragraph AddParagraph(string key)
    {
        var paragraph = new Paragraph(
            new ParagraphProperties(new ParagraphStyleId { Val = StyleId(key) }));
        Body.Append(paragraph);
        _paragraphs.Push(paragraph);
        return paragraph;
    }

    public void PushParagraph(Paragraph paragraph) => _paragraphs.Push(paragraph);

    public void PopParagraph()
    {
        if (_paragraphs.Count > 0)
        {
            _paragraphs.Pop();
        }
    }

    public void WriteText(string text)
    {
        var run = new Run();
        var properties = new RunProperties();

        if (Bold)
        {
            properties.Append(new Bold());
        }

        if (Italic)
        {
            properties.Append(new Italic());
        }

        if (!string.IsNullOrEmpty(CharacterStyle))
        {
            properties.Append(new RunStyle { Val = CharacterStyle });
        }

        if (properties.ChildElements.Count > 0)
        {
            run.Append(properties);
        }

        run.Append(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        TargetParagraph().Append(run);
    }

    public void WriteBreak() => TargetParagraph().Append(new Run(new Break()));

    private void WriteBlock(DocBlock block)
    {
        switch (block)
        {
            case BlankBlock:
                break;
            case HeadingBlock heading:
                WriteHeading(heading);
                break;
            case ParagraphBlock paragraph:
                WriteParagraph(paragraph);
                break;
            case CodeBlock code:
                WriteCode(code);
                break;
            case ImageBlock image:
                WriteImage(image);
                break;
            case ListBlock list:
                WriteList(list);
                break;
            case TableBlock table:
                WriteTable(table);
                break;
            default:
                break;
        }
    }

    private void WriteHeading(HeadingBlock heading)
    {
        var key = heading.Level switch
        {
            1 => "heading1",
            2 => "heading2",
            _ => "heading3"
        };
        AddParagraph(key);

        if (heading.Level == 3 && TrySplitThirdLevel(heading.Inlines, out var number, out var rest))
        {
            var rule = Config.Rules.Heading3;
            Bold = rule.NumberBold;
            Italic = rule.NumberItalic;
            WriteText(number + " ");
            Bold = false;
            Italic = false;
            WriteText(rest);
        }
        else
        {
            WriteInlines(heading.Inlines);
        }

        PopParagraph();
    }

    private bool TrySplitThirdLevel(IReadOnlyList<InlineNode> inlines, out string number, out string rest)
    {
        number = string.Empty;
        rest = string.Empty;

        var pattern = Config.Rules.Heading3.PrefixRegex;
        if (string.IsNullOrEmpty(pattern))
        {
            return false;
        }

        var match = Regex.Match(InlineText.Plain(inlines), pattern);
        if (!match.Success || match.Groups.Count < 3)
        {
            return false;
        }

        number = match.Groups[1].Value;
        rest = match.Groups[2].Value;
        return true;
    }

    private void WriteParagraph(ParagraphBlock paragraph)
    {
        AddParagraph(paragraph.IsCaption ? "imageCaption" : "body");
        WriteInlines(paragraph.Inlines);
        PopParagraph();
    }

    private void WriteCode(CodeBlock code)
    {
        if (!string.IsNullOrWhiteSpace(code.Caption))
        {
            AddParagraph("body");
            WriteText(code.Caption);
            PopParagraph();
        }

        AddParagraph("codeBlock");
        var lines = code.Content.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                WriteBreak();
            }

            WriteText(lines[i]);
        }

        PopParagraph();
    }

    private void WriteImage(ImageBlock image)
    {
        AddParagraph("imageCaption");
        ImageWriter.Write(this, image);
        PopParagraph();
    }

    private void WriteList(ListBlock list)
    {
        var prefix = Config.Rules.BulletList.Prefix;
        foreach (var item in list.Items)
        {
            AddParagraph("body");
            WriteText(prefix);
            WriteInlines(item.Inlines);
            PopParagraph();
        }
    }

    private void WriteTable(TableBlock table)
    {
        var ooxmlTable = new Table(
            new TableProperties(
                new TableStyle { Val = StyleId("table") },
                new TableIndentation { Width = 0, Type = TableWidthUnitValues.Dxa }));

        var columnCount = table.Rows.Count > 0 ? table.Rows[0].Cells.Count : 1;
        var grid = new TableGrid();
        for (var i = 0; i < columnCount; i++)
        {
            grid.Append(new GridColumn { Width = "5000" });
        }

        ooxmlTable.Append(grid);

        for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            var row = new OoxmlTableRow();
            if (rowIndex == 0)
            {
                row.Append(new TableRowProperties(new TableHeader()));
            }

            foreach (var cell in table.Rows[rowIndex].Cells)
            {
                var paragraph = new Paragraph(
                    new ParagraphProperties(
                        new ParagraphStyleId { Val = StyleId("body") },
                        new Indentation { FirstLine = "0", Left = "0", Right = "0" }));

                PushParagraph(paragraph);
                WriteInlines(cell.Inlines);
                PopParagraph();
                row.Append(new OoxmlTableCell(paragraph));
            }

            ooxmlTable.Append(row);
        }

        Body.Append(ooxmlTable);
    }

    private void WriteInlines(IReadOnlyList<InlineNode> inlines)
    {
        foreach (var inline in inlines)
        {
            WriteInline(inline);
        }
    }

    private void WriteInline(InlineNode inline)
    {
        switch (inline)
        {
            case TextInline text:
                WriteText(text.Text);
                break;
            case StyleInline style:
                WriteStyled(style);
                break;
            case CodeInline code:
                WriteCodeInline(code);
                break;
            case LinkInline link:
                WriteHyperlink(link);
                break;
            case ImageInline image:
                ImageWriter.Write(this, new ImageBlock(image.Url, image.Alt));
                break;
            case LineBreakInline:
                WriteBreak();
                break;
            default:
                break;
        }
    }

    private void WriteStyled(StyleInline style)
    {
        var savedBold = Bold;
        var savedItalic = Italic;
        Bold |= style.Bold;
        Italic |= style.Italic;
        WriteInlines(style.Children);
        Bold = savedBold;
        Italic = savedItalic;
    }

    private void WriteCodeInline(CodeInline code)
    {
        var saved = CharacterStyle;
        CharacterStyle = StyleId("inlineCode");
        WriteText(code.Text);
        CharacterStyle = saved;
    }

    private void WriteHyperlink(LinkInline link)
    {
        if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var uri))
        {
            WriteText(link.Text);
            return;
        }

        var relationship = Part.AddHyperlinkRelationship(uri, true);
        var hyperlink = new Hyperlink { Id = relationship.Id };
        hyperlink.Append(new Run(
            new RunProperties(new RunStyle { Val = StyleId("link") }),
            new Text(link.Text) { Space = SpaceProcessingModeValues.Preserve }));

        (CurrentParagraph ?? AddParagraph("body")).Append(hyperlink);
    }

    private Paragraph TargetParagraph() => CurrentParagraph ?? AddParagraph("body");
}
