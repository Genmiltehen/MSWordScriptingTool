using System.Text.RegularExpressions;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Md2Docx.Renderer.Renderers;

public sealed class ParagraphRenderer : MarkdownObjectRenderer<DocxRenderer, ParagraphBlock>
{
    protected override void Write(DocxRenderer renderer, ParagraphBlock obj)
    {
        var text = MarkdownTextHelper.PlainText(obj.Inline);
        var captionRegex = renderer.Config.Rules.Image.CaptionRegex;
        var isCaption = !string.IsNullOrEmpty(captionRegex) && Regex.IsMatch(text, captionRegex);

        _ = renderer.AddParagraph(isCaption ? "imageCaption" : "body");
        renderer.WriteChildren(obj.Inline!);
        renderer.PopParagraph();
    }
}
