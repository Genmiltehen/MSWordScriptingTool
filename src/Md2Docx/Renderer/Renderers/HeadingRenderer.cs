using System.Text.RegularExpressions;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Md2Docx.Renderer.Renderers;

public sealed class HeadingRenderer : MarkdownObjectRenderer<DocxRenderer, HeadingBlock>
{
    protected override void Write(DocxRenderer renderer, HeadingBlock obj)
    {
        if (obj.Level == 3)
        {
            RenderThirdLevel(renderer, obj);
            return;
        }

        var key = obj.Level == 1 ? "heading1" : obj.Level == 2 ? "heading2" : "heading3";
        _ = renderer.AddParagraph(key);
        renderer.WriteChildren(obj.Inline!);
        renderer.PopParagraph();
    }

    private static void RenderThirdLevel(DocxRenderer renderer, HeadingBlock obj)
    {
        _ = renderer.AddParagraph("heading3");
        var rule = renderer.Config.Rules.Heading3;
        var text = MarkdownTextHelper.PlainText(obj.Inline);
        var match = string.IsNullOrEmpty(rule.PrefixRegex)
            ? null
            : Regex.Match(text, rule.PrefixRegex);

        if (match is { Success: true } && match.Groups.Count >= 3)
        {
            renderer.Bold = rule.NumberBold;
            renderer.Italic = rule.NumberItalic;
            renderer.WriteText(match.Groups[1].Value + " ");
            renderer.Bold = false;
            renderer.Italic = false;
            renderer.WriteText(match.Groups[2].Value);
        }
        else
        {
            renderer.WriteChildren(obj.Inline!);
        }

        renderer.PopParagraph();
    }
}
