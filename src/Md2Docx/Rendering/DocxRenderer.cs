using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Configuration;
using Md2Docx.Evaluation;
using A = DocumentFormat.OpenXml.Drawing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using WP = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace Md2Docx.Rendering;

/// <summary>Преобразует промежуточную модель документа в новый DOCX без шаблона.</summary>
public static class DocxRenderer
{
    private const int PageWidthTwips = 11906;
    private const int TopMarginTwips = 2 * 567;
    private const int BottomMarginTwips = 2 * 567;
    private const int LeftMarginTwips = 3 * 567;
    private const int RightMarginTwips = 1 * 567;
    private const int ContentWidthTwips = PageWidthTwips - LeftMarginTwips - RightMarginTwips;

    public static void Render(
        DocumentModel model,
        string outputPath,
        ConversionOptions options,
        DiagnosticBag? diagnostics = null)
    {
        diagnostics ??= new DiagnosticBag();
        var fullOutput = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullOutput);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var document = WordprocessingDocument.Create(fullOutput, WordprocessingDocumentType.Document);
        var part = document.AddMainDocumentPart();
        part.Document = new Document(new Body());

        var stylesPart = part.AddNewPart<StyleDefinitionsPart>();
        stylesPart.Styles = new Styles();
        foreach (var style in options.StyleDefinitions.Values)
        {
            stylesPart.Styles.Append((Style)style.CloneNode(true));
        }

        var engine = new Engine(part, options, diagnostics);
        foreach (var block in model.Blocks)
        {
            engine.Write(block);
        }

        var body = part.Document.Body!;

        // Поля макета: слева 3 см, справа 1 см, сверху и снизу по 2 см (1 см = 567 twips).
        body.Append(new SectionProperties(
            new PageSize { Width = PageWidthTwips, Height = 16838 },
            new PageMargin
            {
                Top = TopMarginTwips,
                Right = RightMarginTwips,
                Bottom = BottomMarginTwips,
                Left = LeftMarginTwips,
                Header = 720,
                Footer = 720,
                Gutter = 0
            }));

        document.Save();
        WarnValidation(document, diagnostics);
    }

    private static void WarnValidation(WordprocessingDocument document, DiagnosticBag diagnostics)
    {
        var errors = new OpenXmlValidator(FileFormatVersions.Office2016).Validate(document).ToList();
        if (errors.Count == 0) return;

        diagnostics.Warning($"OpenXML validation: {errors.Count} error(s).", SourcePosition.Start);
        foreach (var error in errors.Take(10))
        {
            diagnostics.Warning($"  {error.Description} ({error.Path?.XPath})", SourcePosition.Start);
        }
    }

    private sealed class Engine
    {
        private readonly MainDocumentPart _part;
        private readonly ConversionOptions _options;
        private readonly DiagnosticBag _diagnostics;
        private uint _nextDrawingId = 1;

        public Engine(MainDocumentPart part, ConversionOptions options, DiagnosticBag diagnostics)
        {
            _part = part;
            _options = options;
            _diagnostics = diagnostics;
        }

        public void Write(DocumentBlock block)
        {
            switch (block)
            {
                case ParagraphBlock paragraph:
                    WriteParagraph(paragraph);
                    break;
                case ListBlock list:
                    WriteList(list);
                    break;
                case CodeBlock code:
                    WriteCode(code);
                    break;
                case ImageBlock image:
                    WriteImage(image);
                    break;
                case PageBreakBlock:
                    WritePageBreak();
                    break;
                case TableBlock table:
                    WriteTable(table);
                    break;
            }
        }

        private void WriteParagraph(ParagraphBlock block)
        {
            var paragraph = NewParagraph(block.StyleKey ?? "body");
            foreach (var run in block.Runs)
            {
                paragraph.Append(BuildRun(run));
            }
            _part.Document!.Body!.Append(paragraph);
        }

        private void WriteList(ListBlock block)
        {
            foreach (var item in block.Items)
            {
                var paragraph = NewParagraph(block.StyleKey ?? "body");
                paragraph.Append(BuildRun(new TextRun(block.Prefix + item)));
                _part.Document!.Body!.Append(paragraph);
            }
        }

        private void WriteCode(CodeBlock block)
        {
            var paragraph = NewParagraph(block.StyleKey ?? "codeBlock");
            var lines = block.Text.Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var text = new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve };
                var run = new Run(text);
                if (i < lines.Length - 1) run.Append(new Break());
                paragraph.Append(run);
            }
            _part.Document!.Body!.Append(paragraph);
        }

        private void WriteImage(ImageBlock block)
        {
            if (!File.Exists(block.Path))
            {
                _diagnostics.Warning($"Изображение не найдено: {block.Path}", SourcePosition.Start);
                return;
            }

            var imagePart = _part.AddImagePart(ImagePartTypeFor(block.Path));
            using (var stream = File.OpenRead(block.Path))
            {
                imagePart.FeedData(stream);
            }
            var relationshipId = _part.GetIdOfPart(imagePart);
            var (width, height) = ImageSize.Read(block.Path);
            var maxWidth = (long)(_options.MaxImageWidthCm * 360000);
            if (maxWidth > 0 && width > maxWidth)
            {
                var scale = (double)maxWidth / width;
                width = maxWidth;
                height = (long)(height * scale);
            }

            var paragraph = NewParagraph("imageCaption");
            paragraph.Append(new Run(BuildDrawing(relationshipId, width, height, Path.GetFileName(block.Path), _nextDrawingId++)));
            _part.Document!.Body!.Append(paragraph);
        }

        private void WriteTable(TableBlock block)
        {
            var table = new Table();

            var tableProperties = new TableProperties();
            var styleId = ResolveStyle(block.StyleKey ?? "table");
            if (styleId is not null)
            {
                tableProperties.Append(new TableStyle { Val = styleId });
            }
            tableProperties.Append(
                new TableWidth { Type = TableWidthUnitValues.Pct, Width = "5000" },
                new TableLayout { Type = TableLayoutValues.Fixed });
            table.Append(tableProperties);

            var widths = ResolveColumnWidths(block.ColumnWidthPercent);
            table.Append(new TableGrid(
                widths.Select(width => new GridColumn { Width = width.ToString(System.Globalization.CultureInfo.InvariantCulture) })));

            foreach (var row in block.Rows)
            {
                var tableRow = new TableRow();
                if (row.Cells.Count > 0 && row.Cells[0].IsHeader)
                {
                    tableRow.Append(new TableRowProperties(new TableHeader()));
                }

                var column = 0;
                foreach (var cell in row.Cells)
                {
                    var width = 0;
                    for (var i = column; i < Math.Min(column + cell.ColumnSpan, widths.Count); i++)
                    {
                        width += widths[i];
                    }

                    var tableCell = new TableCell();
                    var cellProperties = new TableCellProperties(
                        new TableCellWidth
                        {
                            Type = TableWidthUnitValues.Dxa,
                            Width = width.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        });
                    if (cell.ColumnSpan > 1)
                    {
                        cellProperties.Append(new GridSpan { Val = cell.ColumnSpan });
                    }
                    if (cell.IsVerticalContinuation)
                    {
                        cellProperties.Append(new VerticalMerge());
                    }
                    else if (cell.RowSpan > 1)
                    {
                        cellProperties.Append(new VerticalMerge { Val = MergedCellValues.Restart });
                    }
                    tableCell.Append(cellProperties);

                    var paragraph = NewParagraph(cell.IsHeader ? "tableHeader" : "tableCell");
                    if (cell.Alignment is { } alignment)
                    {
                        paragraph.GetFirstChild<ParagraphProperties>()!.Append(
                            new Justification { Val = alignment switch
                            {
                                TableCellAlignment.Left => JustificationValues.Left,
                                TableCellAlignment.Center => JustificationValues.Center,
                                TableCellAlignment.Right => JustificationValues.Right,
                                _ => JustificationValues.Both
                            }});
                    }
                    if (!cell.IsVerticalContinuation)
                    {
                        foreach (var run in cell.Runs)
                        {
                            paragraph.Append(BuildRun(run));
                        }
                    }
                    tableCell.Append(paragraph);
                    tableRow.Append(tableCell);
                    column += cell.ColumnSpan;
                }

                table.Append(tableRow);
            }

            var body = _part.Document!.Body!;
            body.Append(table);
            // Таблица не должна быть последним блоком перед sectPr.
            body.Append(new Paragraph());
        }

        private static List<int> ResolveColumnWidths(IReadOnlyList<int> percents)
        {
            if (percents.Count == 0) return [ContentWidthTwips];

            var total = percents.Sum();
            if (total <= 0)
            {
                var equal = ContentWidthTwips / percents.Count;
                var widths = Enumerable.Repeat(equal, percents.Count).ToList();
                widths[^1] += ContentWidthTwips - widths.Sum();
                return widths;
            }

            var result = percents
                .Select(percent => (int)Math.Round((double)ContentWidthTwips * percent / total))
                .ToList();
            result[^1] += ContentWidthTwips - result.Sum();
            return result;
        }

        private void WritePageBreak() =>
            _part.Document!.Body!.Append(new Paragraph(new Run(new Break { Type = BreakValues.Page })));

        private Paragraph NewParagraph(string? styleKey)
        {
            var properties = new ParagraphProperties();
            var styleId = ResolveStyle(styleKey);
            if (styleId is not null)
            {
                properties.Append(new ParagraphStyleId { Val = styleId });
            }
            return new Paragraph(properties);
        }

        private string? ResolveStyle(string? key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            if (!_options.Styles.TryGetValue(key, out var styleId))
            {
                _diagnostics.Warning($"Неизвестный логический ключ стиля «{key}».", SourcePosition.Start);
                return null;
            }
            if (!_options.StyleDefinitions.ContainsKey(styleId))
            {
                _diagnostics.Warning($"Стиль «{styleId}» не определён в конфиге.", SourcePosition.Start);
                return null;
            }
            return styleId;
        }

        private static Run BuildRun(TextRun run)
        {
            // Порядок детей w:rPr важен для валидатора OpenXML.
            var properties = new RunProperties();
            if (run.Bold) properties.Append(new Bold());
            if (run.Italic) properties.Append(new Italic());
            if (run.StrikeThrough) properties.Append(new Strike());
            if (run.Underline) properties.Append(new Underline { Val = UnderlineValues.Single });

            var result = new Run(properties);
            var lines = run.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) result.Append(new Break());
                if (lines[i].Length > 0)
                {
                    result.Append(new Text(lines[i]) { Space = SpaceProcessingModeValues.Preserve });
                }
            }
            return result;
        }

        private static Drawing BuildDrawing(string relationshipId, long width, long height, string name, uint id)
        {
            var inline = new WP.Inline(
                new WP.Extent { Cx = width, Cy = height },
                new WP.DocProperties { Id = id, Name = "Picture", Description = name },
                new WP.NonVisualGraphicFrameDrawingProperties(
                    new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = 0U, Name = name },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = width, Cy = height }),
                                new A.PresetGeometry(new A.AdjustValueList())
                                {
                                    Preset = A.ShapeTypeValues.Rectangle
                                }))
                    )
                    {
                        Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture"
                    }));
            return new Drawing(inline);
        }

        private static PartTypeInfo ImagePartTypeFor(string path) =>
            Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".jpg" or ".jpeg" => ImagePartType.Jpeg,
                ".gif" => ImagePartType.Gif,
                ".bmp" => ImagePartType.Bmp,
                ".tif" or ".tiff" => ImagePartType.Tiff,
                _ => ImagePartType.Png
            };
    }
}
