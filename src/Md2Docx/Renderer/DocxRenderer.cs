using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Markdig.Renderers;
using Markdig.Syntax;
using Md2Docx.Config;
using Md2Docx.Renderer.Renderers;

namespace Md2Docx.Renderer;

/// <summary>Рендерер Markdig, строящий OOXML напрямую через Open XML SDK.</summary>
public sealed class DocxRenderer : RendererBase
{
    private readonly Stack<Paragraph> _paragraphs = new();

    public MainDocumentPart Part { get; }
    public MappingConfig Config { get; }
    public StyleResolver Styles { get; }
    public Body Body { get; }
    public string SourceDirectory { get; init; } = Directory.GetCurrentDirectory();

    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public string? CharacterStyle { get; set; }

    public Paragraph? CurrentParagraph => _paragraphs.Count > 0 ? _paragraphs.Peek() : null;

    public DocxRenderer(MainDocumentPart part, MappingConfig config, StyleResolver styles)
    {
        Part = part;
        Config = config;
        Styles = styles;
        Body = part.Document?.Body ?? throw new InvalidOperationException("DOCX не содержит Body.");

        ObjectRenderers.Add(new HeadingRenderer());
        ObjectRenderers.Add(new TableRenderer());
        ObjectRenderers.Add(new ListRenderer());
        ObjectRenderers.Add(new ParagraphRenderer());
        ObjectRenderers.Add(new CodeBlockRenderer());
        ObjectRenderers.Add(new LiteralInlineRenderer());
        ObjectRenderers.Add(new EmphasisInlineRenderer());
        ObjectRenderers.Add(new CodeInlineRenderer());
        ObjectRenderers.Add(new LinkInlineRenderer());
        ObjectRenderers.Add(new LineBreakInlineRenderer());
        ObjectRenderers.Add(new HtmlBlockRenderer());
        ObjectRenderers.Add(new HtmlInlineRenderer());
        ObjectRenderers.Add(new ThematicBreakRenderer());
    }

    public override object Render(MarkdownObject markdownObject)
    {
        Write(markdownObject);
        return markdownObject;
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

    public void AppendRun(Run run) => TargetParagraph().Append(run);

    public void WriteBreak()
    {
        TargetParagraph().Append(new Run(new Break()));
    }

    private Paragraph TargetParagraph() => CurrentParagraph ?? AddParagraph("body");
}
