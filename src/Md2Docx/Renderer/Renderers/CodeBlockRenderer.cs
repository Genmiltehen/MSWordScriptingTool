using Markdig.Renderers;
using Markdig.Syntax;

namespace Md2Docx.Renderer.Renderers;

public sealed class CodeBlockRenderer : MarkdownObjectRenderer<DocxRenderer, CodeBlock>
{
    protected override void Write(DocxRenderer renderer, CodeBlock obj)
    {
        _ = renderer.AddParagraph("codeBlock");

        var text = obj.Lines.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                renderer.WriteBreak();
            }

            renderer.WriteText(lines[i]);
        }

        renderer.PopParagraph();
    }
}
