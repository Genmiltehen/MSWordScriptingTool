using System.Text;
using Md2Docx.Pipeline.Model;

namespace Md2Docx.Pipeline.Serialization;

/// <summary>
/// Обратный проход IR → Markdown для флага -E (аналог clang -E).
/// Сериализует тот же граф блоков, который пойдёт в DOCX.
/// </summary>
public sealed class MarkdownSerializer
{
    public string Serialize(IEnumerable<DocBlock> blocks)
    {
        var sb = new StringBuilder();
        foreach (var block in blocks)
        {
            switch (block)
            {
                case BlankBlock:
                    sb.AppendLine();
                    break;
                case HeadingBlock heading:
                    sb.Append('#', heading.Level).Append(' ').AppendLine(SerializeInlines(heading.Inlines));
                    break;
                case ParagraphBlock paragraph:
                    sb.AppendLine(SerializeInlines(paragraph.Inlines));
                    break;
                case CodeBlock code:
                    WriteCode(sb, code);
                    break;
                case ImageBlock image:
                    sb.Append("![").Append(image.Alt).Append("](").Append(image.Url).AppendLine(")");
                    break;
                case ListBlock list:
                    WriteList(sb, list);
                    break;
                case TableBlock table:
                    WriteTable(sb, table);
                    break;
                default:
                    break;
            }
        }

        return sb.ToString().TrimEnd('\r', '\n') + "\n";
    }

    private static void WriteCode(StringBuilder sb, CodeBlock code)
    {
        if (!string.IsNullOrWhiteSpace(code.Caption))
        {
            sb.AppendLine(code.Caption).AppendLine();
        }

        var fence = code.Content.Contains("```", StringComparison.Ordinal) ? "````" : "```";
        sb.Append(fence).AppendLine(code.Language);
        sb.AppendLine(code.Content.TrimEnd());
        sb.AppendLine(fence);
    }

    private static void WriteList(StringBuilder sb, ListBlock list)
    {
        foreach (var item in list.Items)
        {
            sb.Append("- ").AppendLine(SerializeInlines(item.Inlines));
        }
    }

    private static void WriteTable(StringBuilder sb, TableBlock table)
    {
        for (var i = 0; i < table.Rows.Count; i++)
        {
            var cells = table.Rows[i].Cells;
            sb.Append("| ")
                .Append(string.Join(" | ", cells.Select(cell => SerializeInlines(cell.Inlines))))
                .AppendLine(" |");

            if (i == 0)
            {
                sb.Append("| ").Append(string.Join(" | ", cells.Select(_ => "---"))).AppendLine(" |");
            }
        }
    }

    private static string SerializeInlines(IReadOnlyList<InlineNode> inlines) =>
        string.Concat(inlines.Select(SerializeInline));

    private static string SerializeInline(InlineNode node) => node switch
    {
        TextInline text => text.Text,
        StyleInline style => (style.Bold ? "**" : "*")
                             + SerializeInlines(style.Children)
                             + (style.Bold ? "**" : "*"),
        CodeInline code => "`" + code.Text + "`",
        LinkInline link => $"[{link.Text}]({link.Url})",
        ImageInline image => $"![{image.Alt}]({image.Url})",
        LineBreakInline => " ",
        _ => string.Empty
    };
}
