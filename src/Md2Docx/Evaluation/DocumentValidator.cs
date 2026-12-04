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
        var summary = new DashSummary();

        var inAppendix = false;
        var inChapter = false;
        var chapterHasSubsection = true;
        var chapterWarned = false;
        var chapterTitle = string.Empty;

        for (var i = 0; i < document.Blocks.Count; i++)
        {
            switch (document.Blocks[i])
            {
                case AppendixStartBlock:
                    inAppendix = true;
                    inChapter = false;
                    chapterTitle = string.Empty;
                    break;

                case ParagraphBlock paragraph:
                    UpdateChapterState(
                        paragraph,
                        ref inAppendix,
                        ref inChapter,
                        ref chapterHasSubsection,
                        ref chapterWarned,
                        ref chapterTitle);

                    if (normalizeDashes)
                    {
                        NormalizeRuns(paragraph.Runs, diagnostics, sourceName, summary);
                        if (paragraph.Inlines is not null)
                        {
                            NormalizeRuns(
                                paragraph.Inlines.OfType<TextRun>().ToList(),
                                diagnostics,
                                sourceName,
                                summary);
                        }
                    }

                    if (inChapter
                        && !chapterHasSubsection
                        && !chapterWarned
                        && !IsExemptChapter(chapterTitle)
                        && paragraph.StyleKey is null or "body"
                        && !IsBlank(paragraph))
                    {
                        chapterWarned = true;
                        diagnostics.Warning(
                            $"Текст расположен вне подраздела: после H1 «{chapterTitle}» нет H2.",
                            SourcePosition.Start,
                            sourceName,
                            0,
                            "docsrc.text-outside-section");
                    }
                    break;

                case ListBlock list:
                    if (!normalizeDashes)
                    {
                        break;
                    }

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
                    if (normalizeDashes)
                    {
                        foreach (var row in table.Rows)
                        {
                            foreach (var cell in row.Cells)
                            {
                                NormalizeRuns(cell.Runs, diagnostics, sourceName, summary);
                            }
                        }
                    }

                    ValidateTableHeader(table, diagnostics, sourceName);
                    break;

                case CodeBlock when !inAppendix:
                    diagnostics.Warning(
                        "Блок кода расположен вне приложения.",
                        SourcePosition.Start,
                        sourceName,
                        0,
                        "docsrc.code-outside-appendix");
                    break;

                case FormulaBlock formula when formula.Where is not null:
                    if (!normalizeDashes)
                    {
                        break;
                    }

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

        if (normalizeDashes)
        {
            summary.Emit(diagnostics, sourceName);
        }
    }

    private static void UpdateChapterState(
        ParagraphBlock paragraph,
        ref bool inAppendix,
        ref bool inChapter,
        ref bool chapterHasSubsection,
        ref bool chapterWarned,
        ref string chapterTitle)
    {
        switch (paragraph.StyleKey)
        {
            case "heading1":
                inAppendix = false;
                inChapter = true;
                chapterHasSubsection = false;
                chapterWarned = false;
                chapterTitle = StripChapterNumber(GetParagraphText(paragraph));
                break;

            case "heading2":
                chapterHasSubsection = true;
                break;

            case "specialHeading":
            case "specialHeadingMixed":
            case "appendixLabel":
            case "appendixType":
            case "appendixTitle":
            case "tocHeading":
                inChapter = false;
                chapterTitle = string.Empty;
                break;
        }
    }

    private static string StripChapterNumber(string title) =>
        Regex.Replace(title.Trim(), @"^\s*\d+(?:\.\d+)*\s*", string.Empty).Trim();

    private static bool IsExemptChapter(string title)
    {
        var normalized = title
            .Trim()
            .TrimEnd('.', ':')
            .ToLowerInvariant();

        return normalized is
            "введение" or
            "заключение" or
            "реферат" or
            "содержание" or
            "список источников" or
            "список использованных источников" or
            "перечень условных обозначений и сокращений" or
            "приложения" or
            "приложение";
    }

    private static bool IsBlank(ParagraphBlock paragraph) =>
        paragraph.Runs.Count == 0
        && (paragraph.Inlines is null || paragraph.Inlines.Count == 0);

    private static string GetParagraphText(ParagraphBlock paragraph)
    {
        var text = string.Concat(paragraph.Runs.Select(run => run.Text));
        if (paragraph.Inlines is not null)
        {
            text += string.Concat(paragraph.Inlines.OfType<TextRun>().Select(run => run.Text));
        }
        return text.Trim();
    }

    private static void ValidateTableHeader(
        TableBlock table,
        DiagnosticBag diagnostics,
        string? sourceName)
    {
        if (table.Rows.Count == 0)
        {
            return;
        }

        var header = string.Join(
            " ",
            table.Rows[0].Cells.Select(GetCellText))
            .Trim()
            .ToLowerInvariant();

        if (header.Contains("номер по порядку", StringComparison.Ordinal)
            || header.Contains("№ п/п", StringComparison.Ordinal)
            || header.Contains("номер п/п", StringComparison.Ordinal))
        {
            diagnostics.Warning(
                "В таблице есть графа «Номер по порядку»; по ГОСТ она не нужна.",
                SourcePosition.Start,
                sourceName,
                0,
                "docsrc.table-order-column");
        }
    }

    private static string GetCellText(TableCellBlock cell)
    {
        var text = string.Concat(cell.Runs.Select(run => run.Text));
        if (cell.Inlines is not null)
        {
            text += string.Concat(cell.Inlines.OfType<TextRun>().Select(run => run.Text));
        }
        return text;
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
