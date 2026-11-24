using System.Text;
using Md2Docx.Config;
using Md2Docx.Pipeline.Model;

namespace Md2Docx.Pipeline.Formatting;

/// <summary>
/// Этап 4 пайплайна: применяет ГОСТ-правила уже к типизированным блокам —
/// курсив латиницы, NBSP вокруг тире, знаки конца списка и пустые строки.
/// </summary>
public sealed class GostFormatter(MappingConfig config)
{
    private const char Nbsp = '\u00A0';
    private readonly MappingConfig _config = config;

    public IReadOnlyList<DocBlock> Format(IReadOnlyList<DocBlock> blocks)
    {
        var formatted = new List<DocBlock>(blocks.Count);
        foreach (var block in blocks)
        {
            formatted.Add(block switch
            {
                HeadingBlock heading => heading with { Inlines = FormatInlines(heading.Inlines) },
                ParagraphBlock paragraph => paragraph with { Inlines = FormatInlines(paragraph.Inlines) },
                ListBlock list => FormatList(list),
                TableBlock table => new TableBlock([.. table.Rows.Select(FormatRow)]),
                _ => block
            });
        }

        return ApplySpacing(formatted);
    }

    private IReadOnlyList<InlineNode> FormatInlines(IReadOnlyList<InlineNode> inlines)
    {
        var result = new List<InlineNode>(inlines.Count);
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case TextInline text:
                    result.AddRange(FormatText(text.Text, italicize: true));
                    break;
                case StyleInline style:
                    result.Add(style with { Children = FormatInlines(style.Children) });
                    break;
                case LinkInline link:
                    result.Add(link with { Text = InlineText.Plain(FormatText(link.Text, italicize: false)) });
                    break;
                default:
                    result.Add(inline);
                    break;
            }
        }

        return result;
    }

    private IReadOnlyList<InlineNode> FormatText(string text, bool italicize)
    {
        var withNbsp = ApplyDashNbsp(text);
        if (!italicize || !_config.Preprocessor.ItalicizeForeignText)
        {
            return [new TextInline(withNbsp)];
        }

        var result = new List<InlineNode>();
        var i = 0;
        while (i < withNbsp.Length)
        {
            if (!IsLatinLetter(withNbsp[i]))
            {
                var start = i++;
                while (i < withNbsp.Length && !IsLatinLetter(withNbsp[i]))
                {
                    i++;
                }

                result.Add(new TextInline(withNbsp[start..i]));
                continue;
            }

            var wordStart = i;
            while (i < withNbsp.Length && IsWordChar(withNbsp[i]))
            {
                i++;
            }

            var word = withNbsp[wordStart..i];
            var stem = word.TrimEnd('.');
            if (stem.Length > 0)
            {
                result.Add(new StyleInline(false, true, [new TextInline(stem)]));
            }

            if (stem.Length < word.Length)
            {
                result.Add(new TextInline(word[stem.Length..]));
            }
        }

        return result;
    }

    private static string ApplyDashNbsp(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '–')
            {
                sb.Append(c);
                continue;
            }

            if (sb.Length > 0)
            {
                if (sb[^1] == ' ')
                {
                    sb[^1] = Nbsp;
                }
                else if (sb[^1] != Nbsp)
                {
                    sb.Append(Nbsp);
                }
            }

            sb.Append(c);

            if (i + 1 < text.Length)
            {
                if (text[i + 1] == ' ')
                {
                    sb.Append(Nbsp);
                    i++;
                }
                else if (text[i + 1] != Nbsp)
                {
                    sb.Append(Nbsp);
                }
            }
            else
            {
                sb.Append(Nbsp);
            }
        }

        return sb.ToString();
    }

    private ListBlock FormatList(ListBlock list)
    {
        var items = new List<ListItem>(list.Items.Count);
        for (var i = 0; i < list.Items.Count; i++)
        {
            var inlines = FormatInlines(list.Items[i].Inlines);
            var terminator = i == list.Items.Count - 1 ? "." : ";";
            items.Add(new ListItem(AppendTerminator(inlines, terminator)));
        }

        return new ListBlock(items);
    }

    private TableRow FormatRow(TableRow row) =>
        new([.. row.Cells.Select(cell => new TableCell(FormatInlines(cell.Inlines)))]);

    private static IReadOnlyList<InlineNode> AppendTerminator(
        IReadOnlyList<InlineNode> inlines, string terminator)
    {
        var result = inlines.ToList();
        if (result.Count == 0)
        {
            result.Add(new TextInline(terminator));
            return result;
        }

        switch (result[^1])
        {
            case TextInline text:
                result[^1] = new TextInline(text.Text.TrimEnd('.', ',', ';', ':') + terminator);
                break;
            case StyleInline style:
                result[^1] = style with { Children = AppendTerminator(style.Children, terminator) };
                break;
            default:
                result.Add(new TextInline(terminator));
                break;
        }

        return result;
    }

    private static IReadOnlyList<DocBlock> ApplySpacing(IReadOnlyList<DocBlock> blocks)
    {
        var result = new List<DocBlock>(blocks.Count + 4);
        foreach (var block in blocks)
        {
            if (NeedsBlankBefore(block) && result.Count > 0 && result[^1] is not BlankBlock)
            {
                result.Add(new BlankBlock());
            }

            result.Add(block);
            if (NeedsBlankAfter(block))
            {
                result.Add(new BlankBlock());
            }
        }

        return result;
    }

    private static bool NeedsBlankBefore(DocBlock block) =>
        block is HeadingBlock { Level: 2 } or ImageBlock or ParagraphBlock { IsCaption: true };

    private static bool NeedsBlankAfter(DocBlock block) =>
        block is HeadingBlock { Level: 1 or 2 } or ImageBlock or ParagraphBlock { IsCaption: true };

    private static bool IsLatinLetter(char c) =>
        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '\u00C0' and <= '\u00FF');

    private static bool IsWordChar(char c) =>
        IsLatinLetter(c) || char.IsAsciiDigit(c) || c is '+' or '#' or '_' or '.';
}
