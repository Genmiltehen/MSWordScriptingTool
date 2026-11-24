using System.Text;

namespace Md2Docx.Preprocessor;

/// <summary>
/// Оборачивает латинские слова/термины в курсив (ГОСТ), не трогая код, ссылки
/// и уже выделенный текст.
/// </summary>
public static class ForeignTextProcessor
{
    public static string Process(string markdown)
    {
        var result = new StringBuilder(markdown.Length + 64);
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
        var sb = new StringBuilder(line.Length + 16);
        var i = 0;

        while (i < line.Length)
        {
            var c = line[i];

            // Инлайн-код копируется дословно.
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

            // Адрес ссылки/изображения — не текст документа.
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

            if (IsLatinLetter(c))
            {
                var start = i;
                while (i < line.Length && IsWordChar(line[i]))
                {
                    i++;
                }

                var word = line[start..i];
                while (word.EndsWith(".", StringComparison.Ordinal))
                {
                    word = word[..^1];
                    i--;
                }

                if (word.Length == 0 || IsInsideEmphasis(line, start))
                {
                    sb.Append(word);
                }
                else
                {
                    sb.Append('*').Append(word).Append('*');
                }

                continue;
            }

            sb.Append(c);
            i++;
        }

        return sb.ToString();
    }

    private static bool IsInsideEmphasis(string line, int position)
    {
        var stars = 0;
        var underscores = 0;

        for (var i = 0; i < position; i++)
        {
            if (line[i] == '*')
            {
                stars++;
            }
            else if (line[i] == '_')
            {
                underscores++;
            }
        }

        return stars % 2 != 0 || underscores % 2 != 0;
    }

    private static bool IsLatinLetter(char c) =>
        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '\u00C0' and <= '\u00FF');

    private static bool IsWordChar(char c) =>
        IsLatinLetter(c) || char.IsAsciiDigit(c) || c is '+' or '#' or '_' or '.';
}
