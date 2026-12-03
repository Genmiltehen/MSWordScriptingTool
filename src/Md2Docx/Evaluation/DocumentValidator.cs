using System.Text;
using System.Text.RegularExpressions;

namespace Md2Docx.Evaluation;

/// <summary>
/// Пост-проверка документа. Сейчас нормализует тире/дефисы: в ГОСТ есть
/// только тире «–» и дефис «-», остальные символы — ошибка набора.
/// </summary>
public static class DocumentValidator
{
    private static readonly HashSet<char> DashCharacters =
    [
        '—', '–', '−', '‒', '―', '⸺', '⸻', '‐', '‑', '﹘', '﹣', '－', '⁃', '-'
    ];

    public static void Validate(
        DocumentModel document,
        DiagnosticBag diagnostics,
        string? sourceName = null,
        bool normalizeDashes = true)
    {
        if (!normalizeDashes)
        {
            return;
        }

        for (var i = 0; i < document.Blocks.Count; i++)
        {
            switch (document.Blocks[i])
            {
                case ParagraphBlock paragraph:
                    NormalizeRuns(paragraph.Runs, diagnostics, sourceName);
                    break;

                case ListBlock list:
                    {
                        var items = new List<ListItem>(list.Items.Count);
                        var changed = false;
                        foreach (var item in list.Items)
                        {
                            var normalized = NormalizeText(item.Text, out var report);
                            if (normalized != item.Text)
                            {
                                changed = true;
                                Warn(report, diagnostics, sourceName, SourcePosition.Start);
                            }

                            items.Add(item with { Text = normalized });
                        }

                        string? caption = list.Caption;
                        if (caption is not null)
                        {
                            var normalizedCaption = NormalizeText(caption, out var captionReport);
                            if (normalizedCaption != caption)
                            {
                                changed = true;
                                caption = normalizedCaption;
                                Warn(captionReport, diagnostics, sourceName, SourcePosition.Start);
                            }
                        }

                        if (changed)
                        {
                            document.Blocks[i] = list with { Items = items, Caption = caption };
                        }

                        break;
                    }

                case TableBlock table:
                    foreach (var row in table.Rows)
                    {
                        foreach (var cell in row.Cells)
                        {
                            NormalizeRuns(cell.Runs, diagnostics, sourceName);
                        }
                    }

                    break;
            }
        }
    }

    private static void NormalizeRuns(
        List<TextRun> runs,
        DiagnosticBag diagnostics,
        string? sourceName)
    {
        foreach (var run in runs)
        {
            var normalized = NormalizeText(run.Text, out var report);
            if (normalized == run.Text)
            {
                continue;
            }

            run.Text = normalized;
            var position = run.SourceOffset >= 0
                ? new SourcePosition(1, 1, run.SourceOffset)
                : SourcePosition.Start;
            Warn(report, diagnostics, sourceName, position);
        }
    }

    private static string NormalizeText(string text, out DashReport report)
    {
        report = new DashReport();
        if (string.IsNullOrEmpty(text)
            || text.Contains("://", StringComparison.Ordinal)
            || text.Contains("www.", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var current = text[i];
            if (!DashCharacters.Contains(current) || current is '-' or '–')
            {
                builder.Append(current);
                continue;
            }

            var previous = i > 0 ? text[i - 1] : '\0';
            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            var leftSpace = previous == '\0' || char.IsWhiteSpace(previous);
            var rightSpace = next == '\0' || char.IsWhiteSpace(next);
            var leftWord = char.IsLetterOrDigit(previous);
            var rightWord = char.IsLetterOrDigit(next);

            char replacement;
            if (current is '—' or '‒' or '―' or '﹘' && leftWord && rightWord)
            {
                replacement = '–';
            }
            else if (leftSpace || rightSpace)
            {
                replacement = '–';
            }
            else if (leftWord && rightWord)
            {
                replacement = '-';
            }
            else
            {
                replacement = '-';
            }

            builder.Append(replacement);
            report.Add(current, replacement);
        }

        var result = builder.ToString();
        var beforeSpacing = result;

        // Дефис с пробелами между словами — это тире.
        result = Regex.Replace(
            result,
            @"(?<=[A-Za-zА-Яа-яЁё])\s+-\s+(?=[A-Za-zА-Яа-яЁё])",
            "–");

        // Тире между словами без пробелов: добавляем NBSP с двух сторон.
        result = Regex.Replace(
            result,
            @"(?<=[A-Za-zА-Яа-яЁё])–(?=[A-Za-zА-Яа-яЁё])",
            "\u00A0–\u00A0");

        // Пробелы вокруг тире заменяем на NBSP, чтобы перенос не отрывал тире
        // от соседнего текста. Несколько пробелов схлопываются в один NBSP.
        result = Regex.Replace(result, @"[ \t\u00A0]+–", "\u00A0–");
        result = Regex.Replace(result, @"–[ \t\u00A0]+", "–\u00A0");

        if (result != beforeSpacing)
        {
            report.SpacingChanged = true;
        }

        return result;
    }

    private static void Warn(
        DashReport report,
        DiagnosticBag diagnostics,
        string? sourceName,
        SourcePosition position)
    {
        if (report.IsEmpty)
        {
            return;
        }

        var parts = new List<string>();
        foreach (var pair in report.Replacements.OrderBy(item => item.Key.From))
        {
            parts.Add($"«{pair.Key.From}» → «{pair.Key.To}» ({pair.Value})");
        }

        if (report.SpacingChanged)
        {
            parts.Add("пробелы вокруг тире");
        }

        diagnostics.Warning(
            $"Нормализованы тире/дефисы: {string.Join("; ", parts)}.",
            position,
            sourceName,
            0,
            "docsrc.dash-normalized");
    }

    private sealed class DashReport
    {
        public Dictionary<(char From, char To), int> Replacements { get; } = [];

        public bool SpacingChanged { get; set; }

        public bool IsEmpty => Replacements.Count == 0 && !SpacingChanged;

        public void Add(char from, char to)
        {
            var key = (from, to);
            Replacements[key] = Replacements.TryGetValue(key, out var count) ? count + 1 : 1;
        }
    }
}
