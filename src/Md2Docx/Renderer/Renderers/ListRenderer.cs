using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Markdig.Renderers;
using Markdig.Syntax;

namespace Md2Docx.Renderer.Renderers;

/// <summary>Списки выводятся текстом с префиксом «– »; все строки, кроме последней, заканчиваются на «;».</summary>
public sealed class ListRenderer : MarkdownObjectRenderer<DocxRenderer, ListBlock>
{
    protected override void Write(DocxRenderer renderer, ListBlock obj)
    {
        var prefix = renderer.Config.Rules.BulletList.Prefix;
        var last = obj.Count - 1;

        for (var index = 0; index < obj.Count; index++)
        {
            var item = (ListItemBlock)obj[index];
            renderer.AddParagraph("body");
            renderer.WriteText(prefix);

            foreach (var child in item)
            {
                if (child is ParagraphBlock paragraph && paragraph.Inline is not null)
                {
                    renderer.WriteChildren(paragraph.Inline);
                }
                else
                {
                    renderer.Write(child);
                }
            }

            TrimTrailingPunctuation(renderer.CurrentParagraph!);
            renderer.WriteText(index == last ? "." : ";");
            renderer.PopParagraph();
        }
    }

    private static void TrimTrailingPunctuation(Paragraph paragraph)
    {
        var text = paragraph.Descendants<Text>().LastOrDefault();
        if (text?.Text is null)
        {
            return;
        }

        var trimmed = text.Text.TrimEnd('.', ',', ';', ':');
        if (trimmed.Length != text.Text.Length)
        {
            text.Text = trimmed;
            text.Space = SpaceProcessingModeValues.Preserve;
        }
    }
}
