using System.Text.RegularExpressions;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Преобразует аргумент @UL/@OL в плоский список пунктов с уровнями вложенности
/// и расставляет маркеры и знаки препинания по правилам ГОСТ-подобных списков.
/// </summary>
public static class ListModelBuilder
{
    private const string RussianLetters = "абвгдежзиклмнопрстуфхцчшщэюя";

    private static readonly Regex SentenceBreak =
        new(@"(?<=[.!?])\s+(?=[А-ЯЁA-Z])", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Abbreviations =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "т. е.", "т.е.", "т. д.", "т.д.", "и т. п.", "и т.п.",
            "рис.", "табл.", "см.", "г.", "гг.", "в.", "вв.", "др.", "пр."
        };

    public static ListBlock Build(DataValue? caption, DataValue data, BuilderContext context) =>
        BuildInternal(caption, data, context, ordered: false);

    public static ListBlock BuildOrdered(DataValue? caption, DataValue data, BuilderContext context) =>
        BuildInternal(caption, data, context, ordered: true);

    private static ListBlock BuildInternal(
        DataValue? caption,
        DataValue data,
        BuilderContext context,
        bool ordered)
    {
        var normalizedCaption = NormalizeCaption(caption, context);
        var entries = new List<FlatItem>();
        var kind = ordered ? "OL" : "UL";

        if (data is ArrayValue array)
        {
            Collect(array, 0, entries, context, kind);
        }
        else
        {
            context.Diagnostics.Warning(
                $"{kind}: поле data должно быть массивом.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                ordered ? "docsrc.ol-data" : "docsrc.ul-data");
        }

        if (entries.Count > 0)
        {
            entries[^1].Punctuation = ".";
        }

        foreach (var entry in entries)
        {
            entry.Punctuation ??= entry.PrecedesNesting ? ":" : ";";
        }

        var items = new List<ListItem>(entries.Count);
        var counters = new List<int>();
        var previousLevel = -1;

        foreach (var entry in entries)
        {
            var text = NormalizeItemText(entry.Text, context, kind);

            if (ordered)
            {
                if (entry.Level > previousLevel)
                {
                    while (counters.Count <= entry.Level)
                    {
                        counters.Add(0);
                    }
                }
                else if (entry.Level < previousLevel)
                {
                    while (counters.Count > entry.Level + 1)
                    {
                        counters.RemoveAt(counters.Count - 1);
                    }
                }

                counters[entry.Level]++;
                text = FormatMarker(entry.Level, counters[entry.Level], context) + text;
            }

            items.Add(new ListItem(
                TrimPunctuation(text) + entry.Punctuation,
                entry.Level));
            previousLevel = entry.Level;
        }

        return new ListBlock(items, ordered ? string.Empty : context.Options.BulletPrefix, normalizedCaption);
    }

    private static string FormatMarker(int level, int number, BuilderContext context)
    {
        string marker;
        if (level == 0)
        {
            if (number < 1 || number > RussianLetters.Length)
            {
                context.Diagnostics.Warning(
                    $"OL: превышен алфавит списка (пункт {number}); используется номер.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.ol-alphabet");
                marker = $"{number})";
            }
            else
            {
                marker = $"{RussianLetters[number - 1]})";
            }
        }
        else
        {
            marker = $"{number})";
        }

        return marker + "\u00A0";
    }

    private static string NormalizeItemText(string text, BuilderContext context, string kind)
    {
        text = text.TrimEnd();
        if (text.Length == 0)
        {
            return text;
        }

        var firstLetterIndex = 0;
        while (firstLetterIndex < text.Length
               && !char.IsLetter(text[firstLetterIndex]))
        {
            firstLetterIndex++;
        }

        if (firstLetterIndex < text.Length && char.IsUpper(text[firstLetterIndex]))
        {
            var wordEnd = firstLetterIndex;
            while (wordEnd < text.Length
                   && !char.IsWhiteSpace(text[wordEnd])
                   && text[wordEnd] is not (',' or ';' or ':' or '.'))
            {
                wordEnd++;
            }

            var word = text[firstLetterIndex..wordEnd];
            if (word.Length > 0 && word.All(char.IsUpper))
            {
                context.Diagnostics.Warning(
                    $"{kind}: пункт начинается с аббревиатуры «{word}» — проверьте строчную букву.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.list-uppercase");
            }
            else
            {
                text = text[..firstLetterIndex]
                       + char.ToLowerInvariant(text[firstLetterIndex])
                       + text[(firstLetterIndex + 1)..];
            }
        }

        CheckSingleSentence(text, context, kind);
        return text;
    }

    private static void CheckSingleSentence(string text, BuilderContext context, string kind)
    {
        foreach (Match match in SentenceBreak.Matches(text))
        {
            var before = text[..match.Index].TrimEnd();
            var lastSpace = before.LastIndexOf(' ');
            var token = lastSpace >= 0 ? before[(lastSpace + 1)..] : before;
            if (Abbreviations.Contains(token))
            {
                continue;
            }

            context.Diagnostics.Warning(
                $"{kind}: в одном пункте несколько самостоятельных предложений.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.list-multi-sentence");
            return;
        }
    }

    private static void Collect(
        ArrayValue array,
        int level,
        List<FlatItem> entries,
        BuilderContext context,
        string kind)
    {
        FlatItem? lastString = null;
        foreach (var item in array.Items)
        {
            if (item is ArrayValue nested)
            {
                if (nested.Items.Count == 0) continue;
                if (lastString is not null) lastString.PrecedesNesting = true;
                Collect(nested, level + 1, entries, context, kind);
                lastString = null;
                continue;
            }

            if (item is not StringValue stringValue || string.IsNullOrWhiteSpace(stringValue.Value))
            {
                context.Diagnostics.Warning(
                    $"{kind}: элементами списка могут быть только строки или вложенные массивы.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    kind == "OL" ? "docsrc.ol-item" : "docsrc.ul-item");
                continue;
            }

            var text = TextInterpolator.Expand(stringValue.Value.TrimEnd(), context);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            lastString = new FlatItem(text, level);
            entries.Add(lastString);
        }
    }

    private static string? NormalizeCaption(DataValue? caption, BuilderContext context)
    {
        if (caption is null) return null;
        var text = TextInterpolator.Expand(BuiltinActions.AsString(caption).TrimEnd(), context);
        if (text.Length == 0) return null;

        if (text.EndsWith(':'))
        {
            return text;
        }

        if (text[^1] is '.' or ';' or '!' or '?')
        {
            text = text[..^1].TrimEnd();
        }

        return text + ":";
    }

    private static string TrimPunctuation(string text) =>
        text.Length > 0 && text[^1] is ';' or ':' or '.'
            ? text[..^1].TrimEnd()
            : text;

    private sealed class FlatItem(string text, int level)
    {
        public string Text { get; } = text;
        public int Level { get; } = level;
        public bool PrecedesNesting { get; set; }
        public string? Punctuation { get; set; }
    }
}
