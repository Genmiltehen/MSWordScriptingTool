using System.Text.RegularExpressions;

namespace Md2Docx.Preprocessor;

/// <summary>
/// Приводит отступы между блоками к ГОСТ-виду:
/// H1/H2 — пустая строка после (H2 — ещё и перед), H3 — без пустых строк после,
/// рисунок и его подпись — пустые строки со всех сторон.
/// </summary>
public static class MarkdownSpacingProcessor
{
    private static readonly Regex CaptionRegex = new(
        @"^Рисунок\s+\d+(?:\.\d+)*\s*[–-]\s*.*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Process(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').ToList();

        // H3 не добавляет пустую строку после себя: 1.2.1 и 1.2.2 идут подряд.
        for (var i = 0; i < lines.Count; i++)
        {
            if (!IsCode(lines, i) && Category(lines[i]) == BlockCategory.H3)
            {
                while (i + 1 < lines.Count && lines[i + 1].Length == 0 && !IsCode(lines, i + 1))
                {
                    lines.RemoveAt(i + 1);
                }
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (IsCode(lines, i))
            {
                continue;
            }

            var category = Category(lines[i]);
            if (category is BlockCategory.H2 or BlockCategory.Image)
            {
                i = EnsureBlankBefore(lines, i);
                i = EnsureBlankAfter(lines, i);
            }
            else if (category is BlockCategory.H1 or BlockCategory.Caption)
            {
                i = EnsureBlankAfter(lines, i);
            }
        }

        return string.Join('\n', lines);
    }

    private static bool IsCode(IReadOnlyList<string> lines, int index) => MarkCodeLines(lines)[index];

    private static bool[] MarkCodeLines(IReadOnlyList<string> lines)
    {
        var result = new bool[lines.Count];
        var inFence = false;

        for (var i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) ||
                trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                result[i] = true;
                inFence = !inFence;
                continue;
            }

            result[i] = inFence;
        }

        return result;
    }

    private static BlockCategory Category(string line) =>
        line.StartsWith("### ", StringComparison.Ordinal)
            ? BlockCategory.H3
            : line.StartsWith("## ", StringComparison.Ordinal)
                ? BlockCategory.H2
                : line.StartsWith("# ", StringComparison.Ordinal)
                    ? BlockCategory.H1
                    : line.StartsWith("![", StringComparison.Ordinal)
                        ? BlockCategory.Image
                        : CaptionRegex.IsMatch(line)
                            ? BlockCategory.Caption
                            : BlockCategory.None;

    private static int EnsureBlankBefore(List<string> lines, int index)
    {
        if (index == 0 || IsCode(lines, index - 1))
        {
            return index;
        }

        if (lines[index - 1].Length != 0)
        {
            lines.Insert(index, string.Empty);
            return index + 1;
        }

        while (index > 1 && lines[index - 2].Length == 0 && !IsCode(lines, index - 2))
        {
            lines.RemoveAt(index - 2);
            index--;
        }

        return index;
    }

    private static int EnsureBlankAfter(List<string> lines, int index)
    {
        if (index + 1 >= lines.Count)
        {
            lines.Add(string.Empty);
            return index;
        }

        if (lines[index + 1].Length != 0)
        {
            lines.Insert(index + 1, string.Empty);
            return index + 1;
        }

        while (index + 2 < lines.Count && lines[index + 2].Length == 0 && !IsCode(lines, index + 2))
        {
            lines.RemoveAt(index + 2);
        }

        return index;
    }

    private enum BlockCategory
    {
        None,
        H1,
        H2,
        H3,
        Image,
        Caption
    }
}
