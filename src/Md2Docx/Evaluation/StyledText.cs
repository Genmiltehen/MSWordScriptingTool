using System.Text;

namespace Md2Docx.Evaluation;

/// <summary>Текстовые модификаторы, задаваемые маркерами &amp;B[text].</summary>
[Flags]
public enum TextStyle
{
    None = 0,
    Bold = 1 << 0,
    Italic = 1 << 1,
    Underline = 1 << 2,
    StrikeThrough = 1 << 3
}

/// <summary>
/// Фрагмент текста после разбора маркеров стиля. Позиции — смещения в исходной строке,
/// SourceMap[i] даёт исходную позицию i-го символа Text (учтено экранирование &amp;&amp;).
/// </summary>
public sealed record StyledSegment(
    string Text,
    TextStyle Style,
    string Marker,
    int SourceStart,
    int SourceLength,
    int MarkerStart,
    int MarkerLength,
    IReadOnlyList<int> SourceMap)
{
    public bool HasStyleMarker => MarkerStart >= 0;
}

/// <summary>
/// Первый проход TEXT-процессора: выделяет &amp;&lt;маркер&gt;[текст] и экранирование &amp;&amp;.
/// Маркеры: B — жирный, I — курсив, U — подчёркивание, S — зачёркивание;
/// повторы маркера не меняют смысл, комбинации складываются.
/// </summary>
public static class StyledTextParser
{
    public static IReadOnlyList<StyledSegment> Parse(string text, Action<string>? warn = null)
    {
        var segments = new List<StyledSegment>();
        var buffer = new StringBuilder();
        var map = new List<int>();
        var chunkStart = 0;
        var i = 0;

        void Flush(int sourceEnd)
        {
            if (buffer.Length > 0)
            {
                segments.Add(new StyledSegment(
                    buffer.ToString(),
                    TextStyle.None,
                    string.Empty,
                    chunkStart,
                    sourceEnd - chunkStart,
                    -1,
                    0,
                    [.. map]));
                buffer.Clear();
                map.Clear();
            }
            chunkStart = sourceEnd;
        }

        while (i < text.Length)
        {
            if (text[i] != '&')
            {
                if (buffer.Length == 0) chunkStart = i;
                buffer.Append(text[i]);
                map.Add(i);
                i++;
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == '&')
            {
                // && -> литеральный &; оба исходных символа относятся к одному символу текста.
                if (buffer.Length == 0) chunkStart = i;
                buffer.Append('&');
                map.Add(i);
                i += 2;
                continue;
            }

            var markerEnd = i + 1;
            while (markerEnd < text.Length && IsMarkerChar(text[markerEnd])) markerEnd++;

            if (markerEnd > i + 1 && markerEnd < text.Length && text[markerEnd] == '[')
            {
                // Внутри маркера допускаются вложенные квадратные скобки:
                // &I[[1]] даёт курсивный текст [1], а не «[1» + «]».
                var depth = 0;
                var close = -1;
                for (var j = markerEnd + 1; j < text.Length; j++)
                {
                    if (text[j] == '[')
                    {
                        depth++;
                    }
                    else if (text[j] == ']')
                    {
                        if (depth == 0)
                        {
                            close = j;
                            break;
                        }
                        depth--;
                    }
                }

                if (close >= 0)
                {
                    Flush(i);

                    var content = new StringBuilder();
                    var contentMap = new List<int>();
                    AppendDecoded(content, contentMap, text, markerEnd + 1, close);

                    var marker = text[(i + 1)..markerEnd];
                    segments.Add(new StyledSegment(
                        content.ToString(),
                        StyleFromMarker(marker),
                        marker,
                        markerEnd + 1,
                        close - (markerEnd + 1),
                        i,
                        close + 1 - i,
                        [.. contentMap]));

                    i = close + 1;
                    chunkStart = i;
                    continue;
                }

                warn?.Invoke($"Незакрытая стилистическая скобка '&{text[(i + 1)..markerEnd]}[' в позиции {i}; маркер считается текстом.");
            }

            // '&' без корректного маркера — обычный символ.
            if (buffer.Length == 0) chunkStart = i;
            buffer.Append('&');
            map.Add(i);
            i++;
        }

        Flush(text.Length);
        return segments;
    }

    private static void AppendDecoded(StringBuilder buffer, List<int> map, string text, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (text[i] == '&' && i + 1 < end && text[i + 1] == '&')
            {
                buffer.Append('&');
                map.Add(i);
                i++;
            }
            else
            {
                buffer.Append(text[i]);
                map.Add(i);
            }
        }
    }

    private static bool IsMarkerChar(char c) => c is 'B' or 'I' or 'S' or 'U';

    private static TextStyle StyleFromMarker(string marker)
    {
        var style = TextStyle.None;
        foreach (var c in marker)
        {
            style |= c switch
            {
                'B' => TextStyle.Bold,
                'I' => TextStyle.Italic,
                'S' => TextStyle.StrikeThrough,
                'U' => TextStyle.Underline,
                _ => TextStyle.None
            };
        }
        return style;
    }
}
