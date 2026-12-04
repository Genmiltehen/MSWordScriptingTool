using System.Text;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Строит OMML по рекурсивному объекту statement:
/// {"type":"equality","lhs":{"type":"var","name":"y"},"rhs":{"type":"pow","base":"x","pow":"!alpha"}}.
/// </summary>
public static class FormulaObjectBuilder
{
    public static string? Build(DataValue statement, BuilderContext context)
    {
        var body = BuildNode(statement, context);
        return body is null ? null : LatexOmml.Wrap(body);
    }

    private static string? BuildNode(DataValue value, BuilderContext context) => value switch
    {
        StringValue text => BuildString(text.Value, context),
        ObjectValue obj => BuildObject(obj, context),
        _ => WarnAndNull(context, "FORMULA: элемент statement должен быть строкой или объектом.")
    };

    private static string BuildString(string value, BuilderContext context)
    {
        value = value.Trim();
        if (value.Length == 0) return string.Empty;

        if (value.StartsWith('!') && value.Length > 1)
        {
            var name = value[1..];
            if (LatexOmml.TryResolveSymbol(name, out var symbol))
            {
                return Run(symbol, "p");
            }
            Warn(context, $"FORMULA: неизвестный символ «{value}».");
            return Run(name, "p");
        }

        if (IsSimpleWord(value))
        {
            return Run(value, IsLatin(value) ? "i" : "p");
        }

        var body = LatexOmml.ConvertBody(value, context);
        return body ?? Run(value, "p");
    }

    private static string? BuildObject(ObjectValue obj, BuilderContext context)
    {
        var type = ReadString(obj, "type").Trim().ToLowerInvariant();
        switch (type)
        {
            case "var":
            case "variable":
                return Node(obj, "name", "value", context);

            case "text":
                return Run(ReadString(obj, "value", ReadString(obj, "text")), "p", normal: true);

            case "num":
            case "number":
                return Run(ReadString(obj, "value", ReadString(obj, "text")), "p");

            case "symbol":
            {
                var name = ReadString(obj, "name");
                return LatexOmml.TryResolveSymbol(name.TrimStart('!'), out var symbol)
                    ? Run(symbol, "p")
                    : Run(name, "p");
            }

            case "equality":
            case "eq":
                return Binary(obj, "lhs", "=", "rhs", context);

            case "add":
            case "plus":
                return Sequence(obj, "+", context);

            case "subtract":
            case "minus":
                return Binary(obj, "lhs", "−", "rhs", context);

            case "multiply":
            case "mul":
                return Binary(obj, "lhs", "·", "rhs", context);

            case "divide":
            case "div":
                return Fraction(
                    Node(obj, "lhs", context),
                    Node(obj, "rhs", context));

            case "pow":
            case "power":
                return Sup(
                    Node(obj, "base", context),
                    Node(obj, "pow", "exponent", context));

            case "subscript":
            case "sub":
                return Sub(
                    Node(obj, "base", context),
                    Node(obj, "sub", "index", context));

            case "frac":
            case "fraction":
                return Fraction(
                    Node(obj, "num", "numerator", context),
                    Node(obj, "den", "denominator", context));

            case "sqrt":
            case "root":
            {
                var radicand = Node(obj, "base", "value", "body", context);
                var degree = Value(obj, "degree") is { } degreeValue
                    ? BuildNode(degreeValue, context) ?? string.Empty
                    : string.Empty;
                return Radical(radicand, degree);
            }

            case "sum":
                return Nary(
                    "∑", obj, context,
                    integral: false);

            case "integral":
            case "int":
                return Nary(
                    "∫", obj, context,
                    integral: true);

            case "delim":
            case "delimiter":
            {
                var body = Node(obj, "body", "value", context);
                var left = ReadString(obj, "left", "(");
                var right = ReadString(obj, "right", ")");
                return Delimiter(left, right, body);
            }

            case "matrix":
                return Matrix(obj, context);

            case "func":
            case "function":
            {
                var name = ReadString(obj, "name").TrimStart('!');
                if (LatexOmml.TryResolveSymbol(name, out var symbol)
                    && symbol.All(c => char.IsLetter(c)))
                {
                    name = symbol;
                }
                var argument = Node(obj, "arg", "body", "value", context);
                return Run(name, "p") + Run("\u2009", "p") + argument;
            }

            case "group":
                return Node(obj, "body", "value", context);

            default:
                Warn(context, $"FORMULA: неизвестный тип statement «{type}».");
                return Node(obj, "body", "value", context);
        }
    }

    private static string Binary(
        ObjectValue obj,
        string leftKey,
        string op,
        string rightKey,
        BuilderContext context) =>
        Node(obj, leftKey, context) + Run(op, "p") + Node(obj, rightKey, context);

    private static string Sequence(ObjectValue obj, string op, BuilderContext context)
    {
        if (Value(obj, "items") is ArrayValue items)
        {
            return string.Join(
                Run(op, "p"),
                items.Items.Select(item => BuildNode(item, context) ?? string.Empty));
        }

        return Binary(obj, "lhs", op, "rhs", context);
    }

    private static string Nary(
        string symbol,
        ObjectValue obj,
        BuilderContext context,
        bool integral)
    {
        var body = Node(obj, "body", "operand", "value", context);
        var sub = Value(obj, "from", "lower") is { } subValue
            ? BuildNode(subValue, context) ?? string.Empty
            : string.Empty;
        var sup = Value(obj, "to", "upper") is { } supValue
            ? BuildNode(supValue, context) ?? string.Empty
            : string.Empty;

        var subXml = sub.Length > 0 ? $"<m:sub>{sub}</m:sub>" : string.Empty;
        var supXml = sup.Length > 0 ? $"<m:sup>{sup}</m:sup>" : string.Empty;
        var limit = integral ? "subSup" : "undOvr";
        return $"<m:nary><m:naryPr><m:chr m:val=\"{symbol}\"/>"
            + $"<m:limLoc m:val=\"{limit}\"/></m:naryPr>"
            + subXml + supXml + $"<m:e>{body}</m:e></m:nary>";
    }

    private static string Matrix(ObjectValue obj, BuilderContext context)
    {
        if (Value(obj, "rows") is not ArrayValue rows)
        {
            Warn(context, "FORMULA: matrix требует rows.");
            return string.Empty;
        }

        var matrix = new StringBuilder("<m:m><m:mPr/>");
        foreach (var rowValue in rows.Items)
        {
            IReadOnlyList<DataValue> cells = rowValue is ArrayValue row ? row.Items : [rowValue];
            matrix.Append("<m:mr>");
            foreach (var cell in cells)
            {
                matrix.Append("<m:e>")
                    .Append(BuildNode(cell, context) ?? string.Empty)
                    .Append("</m:e>");
            }
            matrix.Append("</m:mr>");
        }
        matrix.Append("</m:m>");

        var delimiter = ReadString(obj, "delimiter", "matrix").Trim().ToLowerInvariant();
        return delimiter switch
        {
            "pmatrix" => Delimiter("(", ")", matrix.ToString()),
            "bmatrix" => Delimiter("[", "]", matrix.ToString()),
            "vmatrix" => Delimiter("|", "|", matrix.ToString()),
            _ => matrix.ToString()
        };
    }

    private static string Node(
        ObjectValue obj,
        string key,
        BuilderContext context) =>
        Value(obj, key) is { } value ? BuildNode(value, context) ?? string.Empty : string.Empty;

    private static string Node(
        ObjectValue obj,
        string key1,
        string key2,
        BuilderContext context) =>
        Value(obj, key1, key2) is { } value ? BuildNode(value, context) ?? string.Empty : string.Empty;

    private static string Node(
        ObjectValue obj,
        string key1,
        string key2,
        string key3,
        BuilderContext context) =>
        Value(obj, key1, key2, key3) is { } value ? BuildNode(value, context) ?? string.Empty : string.Empty;

    private static DataValue? Value(ObjectValue obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (obj.Properties.TryGetValue(key, out var value))
            {
                return value;
            }
        }
        return null;
    }

    private static string ReadString(ObjectValue obj, string key, string fallback = "") =>
        obj.Properties.TryGetValue(key, out var value)
            ? BuiltinActions.AsString(value).Trim()
            : fallback;

    private static string Run(string text, string style, bool normal = false)
    {
        if (text.Length == 0) return string.Empty;
        var properties = style == "i" && !normal
            ? string.Empty
            : "<m:rPr><m:nor/></m:rPr>";
        return $"<m:r>{properties}<m:t xml:space=\"preserve\">{Escape(text)}</m:t></m:r>";
    }

    private static string Fraction(string numerator, string denominator) =>
        $"<m:f><m:num>{numerator}</m:num><m:den>{denominator}</m:den></m:f>";

    private static string Sup(string baseXml, string sup) =>
        $"<m:sSup><m:e>{baseXml}</m:e><m:sup>{sup}</m:sup></m:sSup>";

    private static string Sub(string baseXml, string sub) =>
        $"<m:sSub><m:e>{baseXml}</m:e><m:sub>{sub}</m:sub></m:sSub>";

    private static string Radical(string baseXml, string degree)
    {
        var properties = degree.Length == 0
            ? "<m:radPr><m:degHide m:val=\"1\"/></m:radPr>"
            : "<m:radPr/>";
        return $"<m:rad>{properties}<m:deg>{degree}</m:deg><m:e>{baseXml}</m:e></m:rad>";
    }

    private static string Delimiter(string left, string right, string body) =>
        $"<m:d><m:dPr><m:begChr m:val=\"{Escape(left)}\"/>"
        + $"<m:endChr m:val=\"{Escape(right)}\"/></m:dPr><m:e>{body}</m:e></m:d>";

    private static bool IsSimpleWord(string text) =>
        text.All(c => char.IsLetterOrDigit(c) || c == '_');

    private static bool IsLatin(string text) =>
        text.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z');

    private static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal);

    private static string? WarnAndNull(BuilderContext context, string message)
    {
        Warn(context, message);
        return null;
    }

    private static void Warn(BuilderContext context, string message) =>
        context.Diagnostics.Warning(
            message,
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.formula-statement");
}
