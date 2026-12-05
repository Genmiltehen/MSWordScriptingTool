using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    // Устаревший маркер склейки. Оставлен как no-op с предупреждением,
    // чтобы старые файлы не падали с «неизвестной директивой».
    [Directive("JOIN", "\"any\"")]
    public static void Join(BuilderContext context, DataValue argument) => WarnInlineDeprecated(context, "JOIN");

    [Directive("CAT", "\"any\"")]
    public static void Cat(BuilderContext context, DataValue argument) => WarnInlineDeprecated(context, "CAT");

    // Устаревшая директива. То же самое собирается пользовательским макросом
    // (#CODE_FILE"string" + @TEXT/@CODE) и @FOREACH — см. tests/lib.docsrc.
    // Оставлена только для обратной совместимости существующих конфигов.
    [Directive("PARSE_CODE", "\"any\"")]
    public static void ParseCode(BuilderContext context, DataValue argument)
    {
        if (argument is StringValue headingOnly)
        {
            context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(context, headingOnly.Value),
                "body"));
            return;
        }

        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("PARSE_CODE ожидает объект { base?, files, heading }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var baseOverride = obj.Properties.TryGetValue("base", out var b)
            ? TextInterpolator.Expand(BuiltinActions.AsString(b), context)
            : null;
        var heading = obj.Properties.TryGetValue("heading", out var h)
            ? TextInterpolator.Expand(BuiltinActions.AsString(h), context)
            : string.Empty;

        if (!obj.Properties.TryGetValue("files", out var filesValue) || filesValue is not ArrayValue files)
        {
            context.Diagnostics.Warning("PARSE_CODE: поле files должно быть массивом строк.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        using (baseOverride is not null ? context.UseBaseDirectory(baseOverride) : null)
        {
            foreach (var file in files.Items)
            {
                var name = TextInterpolator.Expand(
                    BuiltinActions.AsString(file),
                    context);
                context.Document.Add(new ParagraphBlock(
                    BuiltinActions.CreateRuns(context, heading.Replace("{0}", name)),
                    "body"));

                var full = context.ResolvePath(name);
                if (!context.FileExists(full))
                {
                    context.Diagnostics.Warning($"Файл кода не найден: {full}", context.CurrentPosition, null, context.CurrentLength);
                    continue;
                }
                context.Document.Add(new CodeBlock(context.ReadFileText(full)));
            }
        }
    }
}
