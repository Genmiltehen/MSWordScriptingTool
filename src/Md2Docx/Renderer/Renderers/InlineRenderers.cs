using A = DocumentFormat.OpenXml.Drawing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using WP = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Md2Docx.Renderer.Renderers;

public sealed class LiteralInlineRenderer : MarkdownObjectRenderer<DocxRenderer, LiteralInline>
{
    protected override void Write(DocxRenderer renderer, LiteralInline obj) =>
        renderer.WriteText(obj.Content.ToString());
}

public sealed class EmphasisInlineRenderer : MarkdownObjectRenderer<DocxRenderer, EmphasisInline>
{
    protected override void Write(DocxRenderer renderer, EmphasisInline obj)
    {
        var savedBold = renderer.Bold;
        var savedItalic = renderer.Italic;

        if (obj.DelimiterCount >= 2)
        {
            renderer.Bold = true;
        }
        else
        {
            renderer.Italic = true;
        }

        renderer.WriteChildren(obj);

        renderer.Bold = savedBold;
        renderer.Italic = savedItalic;
    }
}

public sealed class CodeInlineRenderer : MarkdownObjectRenderer<DocxRenderer, CodeInline>
{
    protected override void Write(DocxRenderer renderer, CodeInline obj)
    {
        var saved = renderer.CharacterStyle;
        renderer.CharacterStyle = renderer.StyleId("inlineCode");
        renderer.WriteText(obj.Content);
        renderer.CharacterStyle = saved;
    }
}

public sealed class LineBreakInlineRenderer : MarkdownObjectRenderer<DocxRenderer, LineBreakInline>
{
    protected override void Write(DocxRenderer renderer, LineBreakInline obj) => renderer.WriteBreak();
}

public sealed class LinkInlineRenderer : MarkdownObjectRenderer<DocxRenderer, LinkInline>
{
    protected override void Write(DocxRenderer renderer, LinkInline obj)
    {
        if (obj.IsImage)
        {
            ImageWriter.Write(renderer, obj);
            return;
        }

        var text = MarkdownTextHelper.PlainText(obj);
        var url = obj.Url ?? string.Empty;

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var relationship = renderer.Part.AddHyperlinkRelationship(uri, true);
            var hyperlink = new Hyperlink { Id = relationship.Id };
            hyperlink.Append(new Run(
                new RunProperties(new RunStyle { Val = renderer.StyleId("link") }),
                new Text(text) { Space = SpaceProcessingModeValues.Preserve }));

            var paragraph = renderer.CurrentParagraph ?? renderer.AddParagraph("body");
            paragraph.Append(hyperlink);
            return;
        }

        renderer.WriteText(text);
    }
}

public sealed class HtmlBlockRenderer : MarkdownObjectRenderer<DocxRenderer, HtmlBlock>
{
    protected override void Write(DocxRenderer renderer, HtmlBlock obj)
    {
        // HTML-блоки намеренно игнорируются: конвертер работает с Markdown/AST.
    }
}

public sealed class HtmlInlineRenderer : MarkdownObjectRenderer<DocxRenderer, HtmlInline>
{
    protected override void Write(DocxRenderer renderer, HtmlInline obj)
    {
        // HTML-инлайны намеренно игнорируются.
    }
}

public sealed class ThematicBreakRenderer : MarkdownObjectRenderer<DocxRenderer, ThematicBreakBlock>
{
    protected override void Write(DocxRenderer renderer, ThematicBreakBlock obj)
    {
        // Горизонтальные линии в ГОСТ-документах не используются.
    }
}

internal static class ImageWriter
{
    public static void Write(DocxRenderer renderer, LinkInline obj)
    {
        var url = obj.Url ?? string.Empty;
        var path = Path.IsPathRooted(url)
            ? url
            : Path.GetFullPath(Path.Combine(renderer.SourceDirectory, url));

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Изображение не найдено: {path}", path);
        }

        var imagePart = renderer.Part.AddImagePart(ImagePartTypeFor(path));
        using (var stream = File.OpenRead(path))
        {
            imagePart.FeedData(stream);
        }

        var relationshipId = renderer.Part.GetIdOfPart(imagePart);
        var (width, height) = ImageSize.Read(path);
        var maxWidth = (long)(renderer.Config.Rules.Image.MaxWidthCm * 360000);

        if (maxWidth > 0 && width > maxWidth)
        {
            var scale = (double)maxWidth / width;
            width = maxWidth;
            height = (long)(height * scale);
        }

        var paragraph = renderer.CurrentParagraph ?? renderer.AddParagraph("imageCaption");
        var properties = paragraph.GetFirstChild<ParagraphProperties>();
        var style = properties?.GetFirstChild<ParagraphStyleId>();
        if (style is not null)
        {
            style.Val = renderer.StyleId("imageCaption");
        }

        paragraph.Append(new Run(BuildDrawing(relationshipId, width, height, Path.GetFileName(path))));
    }

    private static DocumentFormat.OpenXml.Wordprocessing.Drawing BuildDrawing(
        string relationshipId, long width, long height, string name)
    {
        var inline = new WP.Inline(
            new WP.Extent { Cx = width, Cy = height },
            new WP.DocProperties { Id = 1U, Name = "Picture 1", Description = name },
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
                ) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }));

        return new DocumentFormat.OpenXml.Wordprocessing.Drawing(inline);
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
