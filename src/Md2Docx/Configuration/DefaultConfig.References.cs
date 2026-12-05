using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    [DirectiveValue("PEEK_ID", "\"string\"")]
    public static DataValue? PeekIdValue(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "PEEK_ID");
        return type is null ? null : new StringValue(context.PeekReferenceId(type));
    }

    [DirectiveValue("PEEK_ID", /*lang=json*/ """{"type": "string", "skip": "int"}""")]
    public static DataValue? PeekIdSkippedValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "PEEK_ID");
        if (type is null) return null;

        var skipText = BuiltinActions.AsString(obj.Properties["skip"]);
        if (!int.TryParse(skipText, out var skip) || skip < 0)
        {
            context.Diagnostics.Warning(
                $"PEEK_ID: skip должен быть неотрицательным целым, получено «{skipText}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-skip");
            return null;
        }

        return new StringValue(context.PeekReferenceId(type, skip));
    }

    [DirectiveValue("NEW_ID", "\"string\"")]
    public static DataValue? NewIdValue(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "NEW_ID");
        return type is null ? null : new StringValue(context.NewReferenceId(type, null));
    }

    [DirectiveValue("NEW_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    public static DataValue? NewIdNamedValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "NEW_ID");
        if (type is null) return null;

        var name = BuiltinActions.AsString(obj.Properties["name"]);
        return new StringValue(context.NewReferenceId(type, name));
    }

    [DirectiveValue("REF_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [DirectiveValue("REF_ID", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static DataValue? RefIdValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            return null;
        }

        var type = ReferenceType(context, obj.Properties["type"], "REF_ID");
        if (type is null) return null;

        var name = ReferenceName(context, obj, "REF_ID");
        var id = context.TryGetReferenceId(type, name, out var found)
            ? found
            : context.DeferReference(type, name);
        return new StringValue(id);
    }

    /// <summary>
    /// @REF{"type":"appendix","name":"..."} возвращает готовую подпись:
    /// «приложение А», «таблица 2.1», «рисунок 2.3».
    /// </summary>
    [DirectiveValue("REF", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [DirectiveValue("REF", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static DataValue? RefValue(BuilderContext context, DataValue argument) =>
        FormatReference(context, argument) is { } text ? new StringValue(text) : null;

    [Directive("REF", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [Directive("REF", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static void Ref(BuilderContext context, DataValue argument)
    {
        if (FormatReference(context, argument) is { } text)
        {
            Text(context, new StringValue(text));
        }
    }

    [Directive("PEEK_ID", "\"string\"")]
    public static void PeekId(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "PEEK_ID");
        if (type is null) return;
        Text(context, new StringValue(context.PeekReferenceId(type)));
    }

    [Directive("PEEK_ID", /*lang=json*/ """{"type": "string", "skip": "int"}""")]
    public static void PeekIdSkipped(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "PEEK_ID ожидает объект {\"type\": \"string\", \"skip\": \"int\"}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-type");
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "PEEK_ID");
        if (type is null) return;

        var skipText = BuiltinActions.AsString(obj.Properties["skip"]);
        if (!int.TryParse(skipText, out var skip) || skip < 0)
        {
            context.Diagnostics.Warning(
                $"PEEK_ID: skip должен быть неотрицательным целым, получено «{skipText}».",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-skip");
            return;
        }

        Text(context, new StringValue(context.PeekReferenceId(type, skip)));
    }

    [Directive("NEW_ID", "\"string\"")]
    public static void NewId(BuilderContext context, DataValue argument)
    {
        var type = ReferenceType(context, argument, "NEW_ID");
        if (type is null) return;
        Text(context, new StringValue(context.NewReferenceId(type, null)));
    }

    [Directive("NEW_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    public static void NewIdNamed(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("NEW_ID ожидает объект { type, name }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "NEW_ID");
        if (type is null) return;

        var name = BuiltinActions.AsString(obj.Properties["name"]);
        Text(context, new StringValue(context.NewReferenceId(type, name)));
    }

    [Directive("REF_ID", /*lang=json*/ """{"type": "string", "name": "string"}""")]
    [Directive("REF_ID", /*lang=json*/ """{"type": "string", "id": "string"}""")]
    public static void RefId(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("REF_ID ожидает объект { type, name }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "REF_ID");
        if (type is null) return;

        var name = ReferenceName(context, obj, "REF_ID");
        var id = context.TryGetReferenceId(type, name, out var found)
            ? found
            : context.DeferReference(type, name);
        Text(context, new StringValue(id));
    }
}
