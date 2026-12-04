using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>API построения run'ов: преобразование значений, разбор маркеров и разбиение по языкам.</summary>
public static class BuiltinActions
{
    public static string AsString(DataValue value) => value switch
    {
        StringValue s => s.Value,
        _ => DataValueJson.ToCompactJson(value)
    };

    /// <summary>
    /// Создаёт run'ы: сначала выделяются стилистические скобки, затем каждый фрагмент
    /// делится на русский и нерусский блоки. Маркер стиля складывается с языковым курсивом.
    /// </summary>
    public static List<TextRun> CreateRuns(
        BuilderContext context,
        string text,
        bool bold = false,
        bool italic = false,
        bool interpolate = true)
    {
        // Интерполяция всегда раньше &маркеров: &B[до %{@DIR} после] должен
        // разбираться уже с подставленным значением.
        if (interpolate)
        {
            text = TextInterpolator.Expand(text, context);
        }

        var baseStyle = TextStyle.None;
        if (bold) baseStyle |= TextStyle.Bold;
        if (italic) baseStyle |= TextStyle.Italic;

        var runs = new List<TextRun>();
        var segments = StyledTextParser.Parse(
            text,
            message => context.Diagnostics.Warning(
                message,
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.unclosed-style-marker"));

        foreach (var segment in segments)
        {
            foreach (var (piece, foreign, start, length) in SplitByLanguage(segment.Text))
            {
                var isForeign = foreign && context.Options.ItalicizeForeignText;
                var style = segment.Style | baseStyle;
                if (isForeign) style |= TextStyle.Italic;

                var (sourceOffset, sourceLength) = MapSource(segment, start, length);
                var run = new TextRun(piece)
                {
                    Style = style,
                    IsForeign = isForeign,
                    StyleMarker = segment.Marker,
                    SourceOffset = sourceOffset,
                    SourceLength = sourceLength,
                    MarkerStart = segment.MarkerStart,
                    MarkerLength = segment.MarkerLength
                };

                foreach (var handler in context.Config.TextHandlers)
                {
                    run = handler(run, context) ?? run;
                }
                runs.Add(run);
            }
        }
        return CoalesceRuns(runs);
    }

    /// <summary>
    /// Слипает run'ы: соседние с одинаковой сигнатурой, а также одинаковые run'ы,
    /// между которыми стоят только whitespace-run'ы (их стиль на вид не влияет).
    /// </summary>
    internal static List<TextRun> CoalesceRuns(List<TextRun> runs)
    {
        var result = new List<TextRun>(runs.Count);
        foreach (var run in runs)
        {
            AppendMerged(result, run);
        }
        return result;
    }

    private static void AppendMerged(List<TextRun> result, TextRun run)
    {
        if (result.Count == 0)
        {
            result.Add(run);
            return;
        }

        if (SameSignature(result[^1], run))
        {
            MergeInto(result[^1], run);
            return;
        }

        if (!IsWhiteSpace(run.Text))
        {
            // Ищем последний не-whitespace run перед цепочкой пробельных.
            var anchor = result.Count - 1;
            while (anchor >= 0 && IsWhiteSpace(result[anchor].Text)) anchor--;

            if (anchor >= 0 && SameSignature(result[anchor], run))
            {
                var target = result[anchor];
                for (var i = anchor + 1; i < result.Count; i++)
                {
                    MergeInto(target, result[i]);
                }
                result.RemoveRange(anchor + 1, result.Count - anchor - 1);
                AppendMerged(result, run);
                return;
            }
        }

        result.Add(run);
    }

    private static bool SameSignature(TextRun a, TextRun b) =>
        a.Style == b.Style && a.IsForeign == b.IsForeign;

    private static bool IsWhiteSpace(string text) => text.Length > 0 && text.All(char.IsWhiteSpace);

    private static void MergeInto(TextRun target, TextRun source)
    {
        if (target.SourceOffset < 0)
        {
            target.SourceOffset = source.SourceOffset;
            target.SourceLength = source.SourceLength;
        }
        else if (source.SourceOffset >= 0)
        {
            var sourceEnd = source.SourceOffset + source.SourceLength;
            if (sourceEnd > target.SourceOffset + target.SourceLength)
            {
                target.SourceLength = sourceEnd - target.SourceOffset;
            }
        }

        if (source.MarkerStart >= 0)
        {
            var span = new StyleMarkerSpan(
                source.StyleMarker,
                source.MarkerStart,
                source.MarkerLength,
                source.SourceOffset,
                source.SourceLength);
            if (target.MarkerStart < 0)
            {
                target.StyleMarker = span.Marker;
                target.MarkerStart = span.MarkerStart;
                target.MarkerLength = span.MarkerLength;
            }
            else if (!(span.MarkerStart == target.MarkerStart
                       && span.MarkerLength == target.MarkerLength
                       && span.Marker == target.StyleMarker)
                     && !target.AdditionalMarkers.Any(m =>
                         m.MarkerStart == span.MarkerStart && m.MarkerLength == span.MarkerLength))
            {
                target.AdditionalMarkers.Add(span);
            }
        }

        target.Text += source.Text;
    }

    private static (int Offset, int Length) MapSource(StyledSegment segment, int start, int length)
    {
        if (length <= 0 || start < 0 || start >= segment.SourceMap.Count)
        {
            return (-1, 0);
        }

        var offset = segment.SourceMap[start];
        var lastIndex = Math.Min(start + length - 1, segment.SourceMap.Count - 1);
        return (offset, segment.SourceMap[lastIndex] - offset + 1);
    }

    /// <summary>Разбивает строку на блоки: русский текст и всё остальное, с позициями в исходнике.</summary>
    /// <summary>
    /// Создаёт inline-содержимое абзаца: обычные run'ы и формулы !latex[...].
    /// Формулы вырезаются до разбора &amp;B[...] и вставляются как m:oMath.
    /// </summary>
    public static List<IInlineContent> CreateInlineContent(
        BuilderContext context,
        string text,
        bool bold = false,
        bool italic = false)
    {
        text = TextInterpolator.Expand(text, context);
        var segments = FormulaMarkup.Split(text, context);
        var result = new List<IInlineContent>();

        foreach (var segment in segments)
        {
            if (segment.IsFormula)
            {
                var omml = LatexOmml.Convert(segment.Text, context);
                if (omml is not null)
                {
                    result.Add(new MathInline(omml));
                }
                else
                {
                    result.AddRange(CreateRuns(
                        context, "!latex[" + segment.Text + "]", bold, italic, interpolate: false));
                }
            }
            else if (segment.Text.Length > 0)
            {
                result.AddRange(CreateRuns(
                    context, segment.Text, bold, italic, interpolate: false));
            }
        }

        return result;
    }

    private static List<(string Text, bool Foreign, int Start, int Length)> SplitByLanguage(string text)
    {
        var segments = new List<(string Text, bool Foreign, int Start, int Length)>();
        var i = 0;
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                var start = i;
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                segments.Add((text[start..i], false, start, i - start));
                continue;
            }

            var segmentStart = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && !char.IsLetter(text[i])) i++;
            if (i >= text.Length || char.IsWhiteSpace(text[i]))
            {
                segments.Add((text[segmentStart..i], false, segmentStart, i - segmentStart));
                continue;
            }

            var foreign = !IsRussianLetter(text[i]);
            while (i < text.Length && !char.IsWhiteSpace(text[i]))
            {
                if (char.IsLetter(text[i]) && !IsRussianLetter(text[i]) != foreign) break;
                i++;
            }
            segments.Add((text[segmentStart..i], foreign, segmentStart, i - segmentStart));
        }

        var merged = new List<(string Text, bool Foreign, int Start, int Length)>();
        foreach (var segment in segments)
        {
            if (merged.Count > 0 && merged[^1].Foreign == segment.Foreign)
            {
                var (Text, _, Start, _) = merged[^1];
                merged[^1] = (Text + segment.Text, segment.Foreign, Start, segment.Start + segment.Length - Start);
            }
            else merged.Add(segment);
        }
        return merged;
    }

    private static bool IsRussianLetter(char c) => c is >= '\u0400' and <= '\u052F';
}
