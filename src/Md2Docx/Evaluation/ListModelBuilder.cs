using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Преобразует аргумент @UL в плоский список пунктов с уровнями вложенности
/// и расставляет знаки препинания по правилам ГОСТ-подобного маркированного списка.
/// </summary>
public static class ListModelBuilder
{
    public static ListBlock Build(DataValue? caption, DataValue data, BuilderContext context)
    {
        var normalizedCaption = NormalizeCaption(caption, context);
        var entries = new List<FlatItem>();

        if (data is ArrayValue array)
        {
            Collect(array, 0, entries, context);
        }
        else
        {
            context.Diagnostics.Warning(
                "UL: поле data должно быть массивом.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.ul-data");
        }

        if (entries.Count > 0)
        {
            // Последняя строка всего списка, включая вложения, заканчивается точкой.
            entries[^1].Punctuation = ".";
        }

        foreach (var entry in entries)
        {
            entry.Punctuation ??= entry.PrecedesNesting ? ":" : ";";
        }

        var items = entries
            .Select(e => new ListItem(TrimPunctuation(e.Text) + e.Punctuation, e.Level))
            .ToList();

        return new ListBlock(items, context.Options.BulletPrefix, normalizedCaption);
    }

    private static void Collect(ArrayValue array, int level, List<FlatItem> entries, BuilderContext context)
    {
        FlatItem? lastString = null;
        foreach (var item in array.Items)
        {
            if (item is ArrayValue nested)
            {
                if (nested.Items.Count == 0) continue;
                if (lastString is not null) lastString.PrecedesNesting = true;
                Collect(nested, level + 1, entries, context);
                lastString = null;
                continue;
            }

            if (item is not StringValue stringValue || string.IsNullOrWhiteSpace(stringValue.Value))
            {
                context.Diagnostics.Warning(
                    "UL: элементами списка могут быть только строки или вложенные массивы.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.ul-item");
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
        return text.EndsWith(':') ? text : text + ":";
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
