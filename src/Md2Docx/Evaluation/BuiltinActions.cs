using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>API построения run'ов: преобразование значений и разбиение текста по языкам.</summary>
public static class BuiltinActions
{
    public static string AsString(DataValue value) => value switch
    {
        StringValue s => s.Value,
        _ => DataValueJson.ToCompactJson(value)
    };

    /// <summary>Создаёт run'ы, разбивая текст на русский и нерусский блоки.</summary>
    public static List<TextRun> CreateRuns(BuilderContext context, string text, bool bold = false, bool italic = false)
    {
        var runs = new List<TextRun>();
        foreach (var (segment, foreign) in SplitByLanguage(text))
        {
            var run = new TextRun(segment, bold, italic)
            {
                IsForeign = foreign && context.Options.ItalicizeForeignText
            };
            foreach (var handler in context.Config.TextHandlers)
            {
                run = handler(run, context) ?? run;
            }
            runs.Add(run);
        }
        return runs;
    }

    /// <summary>Разбивает строку на блоки: русский текст и всё остальное.</summary>
    private static List<(string Text, bool Foreign)> SplitByLanguage(string text)
    {
        var segments = new List<(string Text, bool Foreign)>();
        var i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                var start = i;
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                segments.Add((text[start..i], false));
                continue;
            }

            var segmentStart = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && !char.IsLetter(text[i])) i++;
            if (i >= text.Length || char.IsWhiteSpace(text[i]))
            {
                segments.Add((text[segmentStart..i], false));
                continue;
            }

            var foreign = !IsRussianLetter(text[i]);
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                if (char.IsLetter(text[i]) && !IsRussianLetter(text[i]) != foreign) break;
                i++;
            }
            segments.Add((text[segmentStart..i], foreign));
        }

        var merged = new List<(string Text, bool Foreign)>();
        foreach (var segment in segments)
        {
            if (merged.Count > 0 && merged[^1].Foreign == segment.Foreign)
            {
                merged[^1] = (merged[^1].Text + segment.Text, segment.Foreign);
            }
            else
            {
                merged.Add(segment);
            }
        }
        return merged;
    }

    private static bool IsRussianLetter(char c) => c is >= '\u0400' and <= '\u052F';
}
