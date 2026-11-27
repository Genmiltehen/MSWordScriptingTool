using Md2Docx.Language;
using Microsoft.VisualStudio.LanguageServer.Protocol;
using Range = Microsoft.VisualStudio.LanguageServer.Protocol.Range;

namespace Md2Docx.Lsp;

/// <summary>Перевод абсолютных смещений Md2Docx в позиции LSP и обратно.</summary>
internal static class PositionMapper
{
    public static Position ToPosition(string text, int offset)
    {
        offset = Math.Clamp(offset, 0, text.Length);
        var line = 0;
        var lineStart = 0;
        for (var i = 0; i < offset; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                lineStart = i + 1;
            }
        }
        return new Position { Line = line, Character = offset - lineStart };
    }

    public static Range ToRange(string text, int offset, int length)
    {
        var start = ToPosition(text, offset);
        var end = ToPosition(text, offset + Math.Max(0, length));
        return new Range { Start = start, End = end };
    }

    public static Range TokenRange(string text, Token token) =>
        ToRange(text, token.Position.Offset, token.Length);

    public static int OffsetAt(string text, Position position)
    {
        var line = 0;
        var offset = 0;
        while (offset < text.Length && line < position.Line)
        {
            if (text[offset] == '\n') line++;
            offset++;
        }
        return Math.Min(text.Length, offset + Math.Max(0, position.Character));
    }
}

/// <summary>
/// Соответствие символов декодированной JSON-строки смещениям в исходном .docsrc.
/// Учитывает экранирование JSON и «починку» одиночных слешей из JsonParser.
/// </summary>
internal sealed record JsonStringMap(string Decoded, int[] Offsets)
{
    public bool TryGet(int decodedIndex, out int absoluteOffset)
    {
        if (decodedIndex >= 0 && decodedIndex < Offsets.Length)
        {
            absoluteOffset = Offsets[decodedIndex];
            return true;
        }
        absoluteOffset = -1;
        return false;
    }

    public int ToAbsolute(int decodedIndex)
    {
        var start = Math.Clamp(decodedIndex, 0, Math.Max(0, Offsets.Length - 1));
        return Offsets.Length == 0 ? -1 : Offsets[start];
    }
}

/// <summary>Карта для обычного текстового токена (не JSON-строки).</summary>
internal static class PlainTextSourceMap
{
    public static JsonStringMap Build(Token token)
    {
        var raw = token.Value;
        var decoded = new System.Text.StringBuilder();
        var offsets = new List<int>();
        for (var i = 0; i < raw.Length; i++)
        {
            var absolute = token.CharacterMap is { Count: > 0 } map && i < map.Count
                ? map[i]
                : token.Position.Offset + i;
            if (raw[i] == '&' && i + 1 < raw.Length && raw[i + 1] == '&')
            {
                decoded.Append('&');
                offsets.Add(absolute);
                i++;
                continue;
            }
            decoded.Append(raw[i]);
            offsets.Add(absolute);
        }
        return new JsonStringMap(decoded.ToString(), [.. offsets]);
    }
}

internal static class JsonStringSourceMap
{
    public static JsonStringMap Build(string raw, int absoluteStart)
    {
        if (string.IsNullOrEmpty(raw) || raw[0] != '"')
        {
            return new JsonStringMap(string.Empty, []);
        }

        var decoded = new System.Text.StringBuilder();
        var offsets = new List<int>();
        var end = Math.Max(0, raw.Length - 1);

        for (var i = 1; i < end;)
        {
            if (raw[i] == '\\' && i + 1 < end)
            {
                var next = raw[i + 1];
                switch (next)
                {
                    case '"':
                    case '\\':
                    case '/':
                        decoded.Append(next);
                        offsets.Add(absoluteStart + i);
                        i += 2;
                        continue;
                    case 'b':
                        decoded.Append('\b');
                        offsets.Add(absoluteStart + i);
                        i += 2;
                        continue;
                    case 'f':
                        decoded.Append('\f');
                        offsets.Add(absoluteStart + i);
                        i += 2;
                        continue;
                    case 'n':
                        decoded.Append('\n');
                        offsets.Add(absoluteStart + i);
                        i += 2;
                        continue;
                    case 'r':
                        decoded.Append('\r');
                        offsets.Add(absoluteStart + i);
                        i += 2;
                        continue;
                    case 't':
                        decoded.Append('\t');
                        offsets.Add(absoluteStart + i);
                        i += 2;
                        continue;
                    case 'u' when i + 5 < end
                                  && ushort.TryParse(
                                      raw.AsSpan(i + 2, 4),
                                      System.Globalization.NumberStyles.HexNumber,
                                      System.Globalization.CultureInfo.InvariantCulture,
                                      out var code):
                        decoded.Append((char)code);
                        offsets.Add(absoluteStart + i);
                        i += 6;
                        continue;
                }

                // JsonParser.EscapeLoneBackslashes превращает '\D' в '\\D'.
                decoded.Append('\\');
                offsets.Add(absoluteStart + i);
                i++;
                continue;
            }

            decoded.Append(raw[i]);
            offsets.Add(absoluteStart + i);
            i++;
        }

        return new JsonStringMap(decoded.ToString(), [.. offsets]);
    }
}
