using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Pipeline.Model;
using A = DocumentFormat.OpenXml.Drawing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using WP = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace Md2Docx.Renderer.Renderers;

internal static class ImageWriter
{
    public static void Write(DocxRenderer renderer, ImageBlock image)
    {
        var path = Path.IsPathRooted(image.Url)
            ? image.Url
            : Path.GetFullPath(Path.Combine(renderer.SourceDirectory, image.Url));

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
        var style = paragraph.GetFirstChild<ParagraphProperties>()?.GetFirstChild<ParagraphStyleId>();
        style?.Val = renderer.StyleId("imageCaption");

        paragraph.Append(new Run(BuildDrawing(relationshipId, width, height, Path.GetFileName(path))));
    }

    private static Drawing BuildDrawing(string relationshipId, long width, long height, string name)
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
