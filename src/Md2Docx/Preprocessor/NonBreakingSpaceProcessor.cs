using System.Text;

namespace Md2Docx.Preprocessor;

/// <summary>
/// Оборачивает тире «–» в неразрывные пробелы (U+00A0), кроме начала строки.
/// Код и адреса ссылок не трогаются.
/// </summary>
public static class NonBreakingSpaceProcessor
{
    private const char Nbsp = '\u00A0';

    public static string Process(string markdown)
    {
        var result = new StringBuilder(markdown.Length + 32);
        var inFence = false;

        foreach (var line in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) ||
                trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                result.Append(line).Append('\n');
                continue;
            }

            result.Append(inFence ? line : ProcessLine(line)).Append('\n');
        }

        var text = result.ToString();
        return markdown.EndsWith('\n') ? text : text.TrimEnd('\n');
    }

    private static string ProcessLine(string line)
    {
        var sb = new StringBuilder(line.Length + 8);
        var i = 0;

        while (i < line.Length)
        {
            var c = line[i];

            if (c == '`')
            {
                var end = line.IndexOf('`', i + 1);
                if (end < 0)
                {
                    sb.Append(line, i, line.Length - i);
                    break;
                }

                sb.Append(line, i, end - i + 1);
                i = end + 1;
                continue;
            }

            if (c == '(' && i > 0 && line[i - 1] == ']')
            {
                var end = line.IndexOf(')', i + 1);
                if (end < 0)
                {
                    sb.Append(line, i, line.Length - i);
                    break;
                }

                sb.Append(line, i, end - i + 1);
                i = end + 1;
                continue;
            }

            if (c != '–')
            {
                sb.Append(c);
                i++;
                continue;
            }

            // Перед тире: обычный пробел заменяем на NBSP, не-пробел — дополняем NBSP.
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

            // После тире: всегда NBSP (в конце строки тоже, чтобы не висело).
            if (i + 1 < line.Length)
            {
                if (line[i + 1] == ' ')
                {
                    sb.Append(Nbsp);
                    i++;
                }
                else if (line[i + 1] != Nbsp)
                {
                    sb.Append(Nbsp);
                }
            }
            else
            {
                sb.Append(Nbsp);
            }

            i++;
        }

        return sb.ToString();
    }
}
