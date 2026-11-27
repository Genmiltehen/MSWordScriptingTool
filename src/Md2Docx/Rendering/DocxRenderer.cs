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
        const int topMargin = 2 * 567;
        const int bottomMargin = 2 * 567;
        const int leftMargin = 3 * 567;
        const int rightMargin = 1 * 567;

        body.Append(new SectionProperties(
            new PageSize { Width = 11906, Height = 16838 },
            new PageMargin
            {
                Top = topMargin,
                Right = rightMargin,
                Bottom = bottomMargin,
                Left = leftMargin,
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
            var properties = new RunProperties();
            if (run.Bold) properties.Append(new Bold());
            if (run.Italic) properties.Append(new Italic());

            return new Run(
                properties,
                new Text(run.Text) { Space = SpaceProcessingModeValues.Preserve });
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
