using System.Text;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Подставляет %{@Директива ...} и короткую форму %Директива...% в текст
/// до разбора маркеров &amp;B[...]. Значения берутся из IValueEvaluator,
/// поэтому директивы не рендерятся повторно.
/// </summary>
public static class TextInterpolator
{
    public static string Expand(string text, BuilderContext context)
    {
        if (string.IsNullOrEmpty(text) || context.ValueEvaluator is null)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            if (InterpolationScanner.IsEscapedLiteralStart(text, i))
            {
                if (InterpolationScanner.TryFindEnd(text, i + 1, out var escapedInterpolationEnd))
                {
                    sb.Append(text[(i + 1)..escapedInterpolationEnd]);
                    i = escapedInterpolationEnd;
                    continue;
                }

                sb.Append("%{");
                i += 3;
                continue;
            }

            if (text[i] == '%'
                && i + 1 < text.Length
                && text[i + 1] == '%'
                && InterpolationScanner.IsShortcutStart(text, i + 1)
                && InterpolationScanner.TryFindShortcutEnd(text, i + 1, out var escapedShortcutEnd))
            {
                // %%ИМЯ...% — литерал %ИМЯ...%
                sb.Append(text[(i + 1)..escapedShortcutEnd]);
                i = escapedShortcutEnd;
                continue;
            }

            if (InterpolationScanner.IsStart(text, i))
            {
                if (InterpolationParser.TryParse(
                        text,
                        i,
                        context.Diagnostics,
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        out var invocation,
                        out var end))
                {
                    AppendValue(text, i, end, invocation!, context, sb);
                    i = end;
                    continue;
                }

                var stop = end > i ? end : i + 1;
                sb.Append(text[i..stop]);
                i = stop;
                continue;
            }

            if (InterpolationScanner.IsShortcutStart(text, i)
                && InterpolationScanner.TryFindShortcutEnd(text, i, out var shortcutEnd))
            {
                var contentEnd = shortcutEnd - 1;
                if (InterpolationParser.TryParseContent(
                        text,
                        i + 1,
                        contentEnd,
                        requireAt: false,
                        shortcutEnd - i,
                        context.Diagnostics,
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        out var invocation))
                {
                    AppendValue(text, i, shortcutEnd, invocation!, context, sb);
                    i = shortcutEnd;
                    continue;
                }

                // Не короткая форма, а обычный текст с процентами.
                sb.Append('%');
                i++;
                continue;
            }

            sb.Append(text[i++]);
        }

        return sb.ToString();
    }

    private static void AppendValue(
        string text,
        int start,
        int end,
        InterpolationInvocation invocation,
        BuilderContext context,
        StringBuilder sb)
    {
        var expression = new InvokeExpression(
            invocation.Name,
            invocation.Argument,
            context.CurrentPosition,
            Length: invocation.Length,
            ArgumentResolved: true);

        var value = context.ValueEvaluator!.EvaluateValue(expression, context.ValueDepth);
        if (value is null)
        {
            sb.Append(text[start..end]);
            return;
        }

        if (!string.IsNullOrEmpty(invocation.Path))
        {
            if (!Interpolator.TryResolvePath(value, "$" + invocation.Path, out var resolved))
            {
                context.Diagnostics.Warning(
                    $"Не удалось разрешить путь «{invocation.Path}» в интерполяции.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.interpolation-path");
                sb.Append(text[start..end]);
                return;
            }

            value = resolved;
        }

        sb.Append(value is StringValue stringValue
            ? stringValue.Value
            : DataValueJson.ToCompactJson(value));
    }
}
