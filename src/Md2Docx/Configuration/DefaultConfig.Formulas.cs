using Md2Docx.Evaluation;
using Md2Docx.Language;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    [Directive("FORMULA", "\"string\"")]
    public static void FormulaLatex(BuilderContext context, DataValue argument) =>
        AddFormula(context, BuiltinActions.AsString(argument), null, true, null);

    [Directive("FORMULA", /*lang=json*/ """
        {
          "latex?": "string",
          "formula?": "string",
          "text?": "string",
          "statement?": "any",
          "id?": "string",
          "name?": "string",
          "number?": "string",
          "where?": "string|array"
        }
        """)]
    public static void Formula(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "FORMULA ожидает объект { latex, id, number, where }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.formula-argument");
            return;
        }

        foreach (var key in obj.Properties.Keys)
        {
            if (key is not ("latex" or "formula" or "text" or "statement" or "id" or "name"
                or "number" or "where"))
            {
                context.Diagnostics.Warning(
                    $"FORMULA: неизвестное поле «{key}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.formula-field");
            }
        }

        var id = ReadStringOption(obj, "id", string.Empty, context).Trim();
        if (id.Length == 0)
        {
            id = ReadStringOption(obj, "name", string.Empty, context).Trim();
        }

        var number = true;
        if (obj.Properties.TryGetValue("number", out var numberValue))
        {
            var raw = BuiltinActions.AsString(numberValue).Trim().ToLowerInvariant();
            number = raw is not ("none" or "false" or "0" or "off" or "no");
        }

        var where = obj.Properties.TryGetValue("where", out var whereValue)
            ? FormatWhere(whereValue, context)
            : null;

        string? omml;
        if (obj.Properties.TryGetValue("statement", out var statement))
        {
            omml = BuildStatementOmml(context, statement);
        }
        else
        {
            var latex = ReadStringOption(obj, "latex", string.Empty, context);
            if (latex.Length == 0)
            {
                latex = ReadStringOption(obj, "formula", string.Empty, context);
            }
            if (latex.Length == 0)
            {
                latex = ReadStringOption(obj, "text", string.Empty, context);
            }
            if (string.IsNullOrWhiteSpace(latex))
            {
                context.Diagnostics.Warning(
                    "FORMULA: поле latex или statement обязательно.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.formula-latex");
                return;
            }

            omml = LatexOmml.Convert(latex, context);
        }

        if (omml is not null)
        {
            AddFormulaOmml(context, omml, id, number, where);
        }
    }

    [DirectiveValue("FORMULA_REF", "\"string\"")]
    [DirectiveValue("FORMULA_REF", /*lang=json*/ """{"name?": "string", "id?": "string"}""")]
    public static DataValue? FormulaRefValue(BuilderContext context, DataValue argument) =>
        ResolveFormulaRef(context, argument) is { } id
            ? new StringValue($"({id})")
            : null;

    [Directive("FORMULA_REF", "\"string\"")]
    [Directive("FORMULA_REF", /*lang=json*/ """{"name?": "string", "id?": "string"}""")]
    public static void FormulaRef(BuilderContext context, DataValue argument)
    {
        if (ResolveFormulaRef(context, argument) is { } id)
        {
            Text(context, new StringValue($"({id})"));
        }
    }
}
