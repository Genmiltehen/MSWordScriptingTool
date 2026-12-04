using System.Text;
using System.Text.RegularExpressions;

namespace Md2Docx.Evaluation;

/// <summary>
/// Пост-проверка документа. Нормализует нестандартные символы тире/дефиса
/// и предупреждает о неверном употреблении, не переписывая авторский текст.
/// </summary>
public static class DocumentValidator
{
    /// <summary>Вариации длинного тире и минуса: заменяются на «–».</summary>
    private static readonly HashSet<char> DashVariants =
    [
        '—', '‒', '―', '⸺', '⸻', '﹘', '−'
    ];

    /// <summary>Вариации дефиса: заменяются на «-» или «–» по контексту.</summary>
    private static readonly HashSet<char> HyphenVariants =
    [
        '‐', '‑', '﹣', '－', '⁃'
    ];

    private static readonly Regex HyphenWithSpaces =
        new(@"(?<=\s)-(?=\s)", RegexOptions.CultureInvariant);

    private static readonly Regex DashForCompound =
        new(@"(?<=[A-Za-zА-Яа-яЁё])–(?=[A-Za-zА-Яа-яЁё])", RegexOptions.CultureInvariant);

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

        var summary = new DashSummary();

        for (var i = 0; i < document.Blocks.Count; i++)
        {
            switch (document.Blocks[i])
            {
                case ParagraphBlock paragraph:
                    NormalizeRuns(paragraph.Runs, diagnostics, sourceName, summary);
                    if (paragraph.Inlines is not null)
                    {
                        NormalizeRuns(
                            paragraph.Inlines.OfType<TextRun>().ToList(),
                            diagnostics,
                            sourceName,
                            summary);
                    }
                    break;

                case ListBlock list:
                    {
                        var items = new List<ListItem>(list.Items.Count);
                        var changed = false;
                        foreach (var item in list.Items)
                        {
                            var normalized = NormalizeText(item.Text, out var report);
                            EmitUsage(report, diagnostics, sourceName, SourcePosition.Start);
                            summary.Merge(report);
                            if (normalized != item.Text)
                            {
                                changed = true;
                            }

                            items.Add(item with { Text = normalized });
                        }

                        string? caption = list.Caption;
                        if (caption is not null)
                        {
                            var normalizedCaption = NormalizeText(caption, out var captionReport);
                            EmitUsage(captionReport, diagnostics, sourceName, SourcePosition.Start);
                            summary.Merge(captionReport);
                            if (normalizedCaption != caption)
                            {
                                changed = true;
                                caption = normalizedCaption;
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
                            NormalizeRuns(cell.Runs, diagnostics, sourceName, summary);
                        }
                    }

                    break;

                case FormulaBlock formula when formula.Where is not null:
                {
                    var normalized = NormalizeText(formula.Where, out var report);
                    EmitUsage(report, diagnostics, sourceName, SourcePosition.Start);
                    summary.Merge(report);
                    if (normalized != formula.Where)
                    {
                        document.Blocks[i] = formula with { Where = normalized };
                    }
                    break;
                }
            }
        }

        summary.Emit(diagnostics, sourceName);
    }

    private static void NormalizeRuns(
        List<TextRun> runs,
        DiagnosticBag diagnostics,
        string? sourceName,
        DashSummary summary)
    {
        foreach (var run in runs)
        {
            var normalized = NormalizeText(run.Text, out var report);
            var position = run.SourceOffset >= 0
                ? new SourcePosition(1, 1, run.SourceOffset)
                : SourcePosition.Start;

            EmitUsage(report, diagnostics, sourceName, position);
            summary.Merge(report);

            if (normalized != run.Text)
            {
                run.Text = normalized;
            }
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

        // Сначала фиксируем неверное употребление по исходному тексту.
        foreach (Match match in HyphenWithSpaces.Matches(text))
        {
            report.Usage.Add(new DashUsageIssue(
                DashUsageKind.HyphenWithSpaces,
                Snippet(text, match.Index, match.Length)));
        }

        foreach (Match match in DashForCompound.Matches(text))
        {
            report.Usage.Add(new DashUsageIssue(
                DashUsageKind.DashForCompound,
                Snippet(text, match.Index, match.Length)));
        }

        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var current = text[i];
            if (current is '-' or '–')
            {
                builder.Append(current);
                continue;
            }

            if (!DashVariants.Contains(current) && !HyphenVariants.Contains(current))
            {
                builder.Append(current);
                continue;
            }

            var previous = i > 0 ? text[i - 1] : '\0';
            var next = i + 1 < text.Length ? text[i + 1] : '\0';

            var replacement = current is '-' or '–'
                ? current
                : DashVariants.Contains(current)
                    ? '–'
                    : HyphenVariants.Contains(current) && IsWord(previous) && IsWord(next)
                        ? '-'
                        : '–';

            builder.Append(replacement);
            report.Add(current, replacement);
        }

        var result = builder.ToString();

        // NBSP ставим только там, где пробел уже был; новые пробелы не добавляем.
        var nbspChanges = 0;
        result = Regex.Replace(result, @"[ \t\u00A0]+–", _ =>
        {
            nbspChanges++;
            return "\u00A0–";
        });
        result = Regex.Replace(result, @"–[ \t\u00A0]+", _ =>
        {
            nbspChanges++;
            return "–\u00A0";
        });
        report.NbspChanges = nbspChanges;

        return result;
    }

    private static bool IsWord(char value) => char.IsLetterOrDigit(value);

    private static string Snippet(string text, int index, int length)
    {
        var start = Math.Max(0, index - 20);
        var end = Math.Min(text.Length, index + Math.Max(length, 1) + 20);
        return text[start..end]
            .Replace('\u00A0', ' ')
            .Trim();
    }

    private static void EmitUsage(
        DashReport report,
        DiagnosticBag diagnostics,
        string? sourceName,
        SourcePosition position)
    {
        foreach (var group in report.Usage.GroupBy(issue => issue.Kind))
        {
            var examples = group
                .Select(issue => $"«{issue.Snippet}»")
                .Distinct(StringComparer.Ordinal)
                .Take(3)
                .ToList();

            var count = group.Count() > 1 ? $" (всего {group.Count()})" : string.Empty;
            var message = group.Key switch
            {
                DashUsageKind.HyphenWithSpaces =>
                    $"Дефис с пробелами вокруг используется как тире: {string.Join(", ", examples)}{count}. "
                    + "Замените на тире «–».",
                DashUsageKind.DashForCompound =>
                    $"Тире без пробелов связывает слова: {string.Join(", ", examples)}{count}. "
                    + "Замените на дефис «-».",
                _ => string.Empty
            };

            if (message.Length > 0)
            {
                diagnostics.Warning(
                    message,
                    position,
                    sourceName,
                    0,
                    "docsrc.dash-usage");
            }
        }
    }

    private enum DashUsageKind
    {
        HyphenWithSpaces,
        DashForCompound
    }

    private sealed record DashUsageIssue(DashUsageKind Kind, string Snippet);

    private sealed class DashReport
    {
        public Dictionary<(char From, char To), int> Replacements { get; } = [];

        public List<DashUsageIssue> Usage { get; } = [];

        public int NbspChanges { get; set; }

        public void Add(char from, char to)
        {
            var key = (from, to);
            Replacements[key] = Replacements.TryGetValue(key, out var count) ? count + 1 : 1;
        }
    }

    private sealed class DashSummary
    {
        private readonly Dictionary<(char From, char To), int> _replacements = [];
        private int _nbspChanges;

        public void Merge(DashReport report)
        {
            foreach (var pair in report.Replacements)
            {
                _replacements[pair.Key] = _replacements.TryGetValue(pair.Key, out var count)
                    ? count + pair.Value
                    : pair.Value;
            }

            _nbspChanges += report.NbspChanges;
        }

        public void Emit(DiagnosticBag diagnostics, string? sourceName)
        {
            if (_replacements.Count == 0 && _nbspChanges == 0)
            {
                return;
            }

            var parts = new List<string>();
            foreach (var pair in _replacements.OrderBy(item => item.Key.From))
            {
                parts.Add($"«{pair.Key.From}» → «{pair.Key.To}» ({pair.Value})");
            }

            if (_nbspChanges > 0)
            {
                parts.Add($"пробелы вокруг тире заменены на NBSP ({_nbspChanges})");
            }

            diagnostics.Warning(
                $"Сводка замен тире/дефисов: {string.Join("; ", parts)}.",
                SourcePosition.Start,
                sourceName,
                0,
                "docsrc.dash-normalized");
        }
    }
}
