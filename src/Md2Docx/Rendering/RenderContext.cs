using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Configuration;
using Md2Docx.Evaluation;

namespace Md2Docx.Rendering;

/// <summary>
/// Хук жизненного цикла рендера. Позволяет библиотеке добавить части DOCX,
/// колонтитулы, numbering.xml, relationships и т. п.
/// </summary>
public interface IRenderExtension
{
    void BeforeRender(RenderContext context)
    {
    }

    void AfterRender(RenderContext context)
    {
    }
}

/// <summary>Доступ к документу и частям на этапе рендера.</summary>
public sealed class RenderContext
{
    private readonly MainDocumentPart _mainPart;

    internal RenderContext(
        WordprocessingDocument document,
        MainDocumentPart mainPart,
        DocumentModel model,
        ConversionOptions options,
        DiagnosticBag diagnostics)
    {
        Document = document;
        _mainPart = mainPart;
        Model = model;
        Options = options;
        Diagnostics = diagnostics;
    }

    public WordprocessingDocument Document { get; }

    public MainDocumentPart MainPart => _mainPart;

    public Body Body => _mainPart.Document!.Body!;

    public DocumentModel Model { get; }

    public ConversionOptions Options { get; }

    public DiagnosticBag Diagnostics { get; }

    public bool FieldUpdateRequested { get; private set; }

    public void RequestFieldUpdate() => FieldUpdateRequested = true;

    public Styles Styles
    {
        get
        {
            var part = _mainPart.StyleDefinitionsPart
                       ?? _mainPart.AddNewPart<StyleDefinitionsPart>();
            part.Styles ??= new Styles();
            return part.Styles;
        }
    }

    public Settings Settings
    {
        get
        {
            var part = _mainPart.DocumentSettingsPart
                       ?? _mainPart.AddNewPart<DocumentSettingsPart>();
            part.Settings ??= new Settings();
            return part.Settings;
        }
    }

    public NumberingDefinitionsPart Numbering
    {
        get
        {
            var part = _mainPart.NumberingDefinitionsPart
                       ?? _mainPart.AddNewPart<NumberingDefinitionsPart>();
            part.Numbering ??= new Numbering();
            return part;
        }
    }

    public string? ResolveStyleId(string logicalKey) =>
        Options.Styles.TryGetValue(logicalKey, out var styleId) ? styleId : null;

    public string AddImage(string path)
    {
        var imagePart = _mainPart.AddImagePart(ImagePartTypeFor(path));
        using (var stream = File.OpenRead(path))
        {
            imagePart.FeedData(stream);
        }

        return _mainPart.GetIdOfPart(imagePart);
    }

    public string AddHyperlink(Uri uri) =>
        _mainPart.AddHyperlinkRelationship(uri, true).Id;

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
