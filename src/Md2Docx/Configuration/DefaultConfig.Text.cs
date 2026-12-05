using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    [Directive("STYLE", /*lang=json*/ """{"type": "string", "text": "string"}""")]
    public static void Style(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("STYLE ожидает объект { type, text }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = obj.Properties.TryGetValue("type", out var t) ? BuiltinActions.AsString(t) : "body";
        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        AddStyledText(context, type, text, false, false);
    }

    // Композитор: первый элемент — стиль абзаца, остальные — модификаторы текста.
    // @STYLE{"type": ["center", "bold"], "text": "..."} == Центр + Полужирный.
    [Directive("STYLE", /*lang=json*/ """{"type": ["string", "..."], "text": "string"}""")]
    public static void StyleComposed(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("type", out var typeValue)
            || typeValue is not ArrayValue types
            || types.Items.Count == 0)
        {
            context.Diagnostics.Warning(
                "STYLE с массивом ожидает {\"type\": [\"стиль\", ...], \"text\": \"...\"}.",
                context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        var style = InlineStyleResolver.Resolve(types, context) ?? new InlineTextStyle("body");

        AddStyledText(context, style.StyleKey ?? "body", text, style.Bold, style.Italic);
    }

    [Directive("TEXT", "\"string\"")]
    public static void Text(BuilderContext context, DataValue argument)
    {
        var text = BuiltinActions.AsString(argument).Replace("\r\n", "\n").Replace('\r', '\n');

        foreach (var line in text.Split('\n'))
        {
            context.Document.Add(new ParagraphBlock(
                [],
                "body",
                BuiltinActions.CreateInlineContent(context, line)));
        }
    }

    [DirectiveValue("TEXT", "\"string\"")]
    public static DataValue TextValue(BuilderContext context, DataValue argument) =>
        new StringValue(BuiltinActions.AsString(argument));

    [DirectiveValue("STYLE", /*lang=json*/ """{"type": "string", "text": "string"}""")]
    public static DataValue StyleValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return new StringValue(string.Empty);
        }

        return new StringValue(
            obj.Properties.TryGetValue("text", out var text)
                ? BuiltinActions.AsString(text)
                : string.Empty);
    }

    [DirectiveValue("STYLE", /*lang=json*/ """{"type": ["string", "..."], "text": "string"}""")]
    public static DataValue StyleComposedValue(BuilderContext context, DataValue argument) =>
        StyleValue(context, argument);
}
