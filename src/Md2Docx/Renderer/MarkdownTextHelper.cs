using System.Text;
using Markdig.Syntax.Inlines;

namespace Md2Docx.Renderer;

public static class MarkdownTextHelper
{
    public static string PlainText(ContainerInline? container)
    {
        if (container is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    _ = sb.Append(literal.Content.ToString());
                    break;
                case ContainerInline nested:
                    _ = sb.Append(PlainText(nested));
                    break;
                default:
                    break;
            }
        }

        return sb.ToString();
    }
}
