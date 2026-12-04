namespace Md2Docx.Evaluation;

/// <summary>Фрагмент текста: обычный или формула !latex[...].</summary>
public sealed record FormulaSegment(string Text, bool IsFormula);

/// <summary>
/// Ищет inline-формулы !latex[...] в тексте и вырезает их содержимое.
/// Скобки внутри LaTeX (например, \sqrt[3]{x}) учитываются по вложенности.
/// </summary>
public static class FormulaMarkup
{
    private const string Marker = "!latex[";

    public static IReadOnlyList<FormulaSegment> Split(string text, BuilderContext? context = null)
    {
        var segments = new List<FormulaSegment>();
        var index = 0;

        while (index < text.Length)
        {
            var start = text.IndexOf(Marker, index, StringComparison.Ordinal);
            if (start < 0)
            {
                segments.Add(new FormulaSegment(text[index..], false));
                break;
            }

            if (start > index)
            {
                segments.Add(new FormulaSegment(text[index..start], false));
            }

            var contentStart = start + Marker.Length;
            var depth = 1;
            var position = contentStart;
            while (position < text.Length && depth > 0)
            {
                if (text[position] == '[') depth++;
                else if (text[position] == ']') depth--;
                if (depth == 0) break;
                position++;
            }

            if (depth != 0)
            {
                context?.Diagnostics.Warning(
                    "FORMULA: незакрытая inline-формула !latex[...].",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.formula-inline");
                segments.Add(new FormulaSegment(text[start..], false));
                break;
            }

            segments.Add(new FormulaSegment(text[contentStart..position], true));
            index = position + 1;
        }

        return segments;
    }

    public static string? ExtractFirstLatex(string text) =>
        Split(text)
            .FirstOrDefault(segment => segment.IsFormula)
            ?.Text;
}
