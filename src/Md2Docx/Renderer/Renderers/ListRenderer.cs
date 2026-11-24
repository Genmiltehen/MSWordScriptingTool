using Markdig.Renderers;
using Markdig.Syntax;

namespace Md2Docx.Renderer.Renderers;

/// <summary>Списки выводятся текстом с префиксом «– », как в старом документе.</summary>
public sealed class ListRenderer : MarkdownObjectRenderer<DocxRenderer, ListBlock>
{
    protected override void Write(DocxRenderer renderer, ListBlock obj)
    {
        var prefix = renderer.Config.Rules.BulletList.Prefix;

        foreach (var item in obj)
        {
            _ = renderer.AddParagraph("body");
            renderer.WriteText(prefix);

            foreach (var child in (ListItemBlock)item)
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

            renderer.PopParagraph();
        }
    }
}
