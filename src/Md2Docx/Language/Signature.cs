namespace Md2Docx.Language;

public abstract record SignatureNode;

public sealed record SignatureValue(string Type) : SignatureNode;

public sealed record SignatureArray(IReadOnlyList<SignatureNode> Items) : SignatureNode
{
    public bool HasEllipsis => Items.Count > 0 && Items[^1] is SignatureValue { Type: "..." };
}

public sealed record SignatureObject(
    IReadOnlyDictionary<string, SignatureNode> Properties,
    bool AllowAdditionalProperties = false) : SignatureNode;

public static class SignatureParser
{
    public static SignatureNode? FromData(DataValue data, DiagnosticBag diagnostics, SourcePosition position, string? source)
    {
        switch (data)
        {
            case StringValue s:
                return new SignatureValue(s.Value);
            case ArrayValue a:
                {
                    var items = new List<SignatureNode>();
                    for (var i = 0; i < a.Items.Count; i++)
                    {
                        var item = FromData(a.Items[i], diagnostics, position, source);
                        if (item is null) return null;
                        if (item is SignatureValue { Type: "..." } && i != a.Items.Count - 1)
                        {
                            diagnostics.Warning("'...' допустим только последним элементом массива сигнатуры.", position, source);
                            items.Add(new SignatureValue("!invalid"));
                        }
                        else
                        {
                            items.Add(item);
                        }
                    }
                    return new SignatureArray(items);
                }
            case ObjectValue o:
                {
                    var properties = new Dictionary<string, SignatureNode>(StringComparer.Ordinal);
                    foreach (var pair in o.Properties)
                    {
                        var item = FromData(pair.Value, diagnostics, position, source);
                        if (item is null) return null;
                        properties[pair.Key] = item;
                    }
                    return new SignatureObject(properties);
                }
            default:
                return null;
        }
    }

    public static SignatureNode? FromJsonText(
        string json,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source = null)
    {
        var data = JsonParser.Parse(json, diagnostics, position, source, JsonParseMode.Signature);
        return data is null ? null : FromData(data, diagnostics, position, source);
    }
}

public static class SignatureValidator
{
    private static readonly HashSet<string> KnownTypes = new(StringComparer.Ordinal)
    {
        "string", "path", "int", "float", "bool", "array", "object", "any"
    };

    /// <summary>Проверка сигнатуры на этапе definitions; неизвестные типы дают warning.</summary>
    public static void CheckSignature(
        SignatureNode signature,
        DiagnosticBag diagnostics,
        SourcePosition position,
        string? source,
        int length = 0)
    {
        switch (signature)
        {
            case SignatureValue value:
                foreach (var part in value.Type.Split('|', StringSplitOptions.TrimEntries))
                {
                    if (part is "..." or "^" || KnownTypes.Contains(part) || part == "!invalid")
                    {
                        continue;
                    }
                    diagnostics.Warning(
                        $"Неизвестный тип «{part}» в сигнатуре: валидатор всегда вернёт false.",
                        position,
                        source,
                        length,
                        "docsrc.unknown-signature-type");
                }
                break;
            case SignatureArray array:
                foreach (var item in array.Items)
                {
                    CheckSignature(item, diagnostics, position, source, length);
                }
                break;
            case SignatureObject obj:
                foreach (var item in obj.Properties.Values)
                {
                    CheckSignature(item, diagnostics, position, source, length);
                }
                break;
        }
    }

    public static bool Matches(SignatureNode signature, DataValue value, SignatureNode? recursiveRoot = null)
    {
        switch (signature)
        {
            case SignatureValue valueSignature:
                return MatchesValue(valueSignature.Type, value, recursiveRoot);
            case SignatureArray array:
                return MatchesArray(array, value, recursiveRoot);
            case SignatureObject obj:
                return MatchesObject(obj, value, recursiveRoot);
            default:
                return false;
        }
    }

    private static bool MatchesValue(string expression, DataValue value, SignatureNode? recursiveRoot)
    {
        if (expression == "...")
        {
            return false;
        }

        foreach (var part in expression.Split('|', StringSplitOptions.TrimEntries))
        {
            if (MatchesSingleType(part, value, recursiveRoot))
            {
                return true;
            }
        }
        return false;
    }

    private static bool MatchesSingleType(string type, DataValue value, SignatureNode? recursiveRoot) => type switch
    {
        "string" => value is StringValue,
        "path" => value is StringValue,
        "int" => value is StringValue s && int.TryParse(s.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _),
        "float" => value is StringValue s && double.TryParse(s.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _),
        "bool" => value is StringValue s && bool.TryParse(s.Value, out _),
        "array" => value is ArrayValue,
        "object" => value is ObjectValue,
        "any" => true,
        "^" => recursiveRoot is not null && Matches(recursiveRoot, value, recursiveRoot),
        _ => false
    };

    private static bool MatchesArray(SignatureArray signature, DataValue value, SignatureNode? recursiveRoot)
    {
        // Вызов без JSON (@NOP) создаёт пустую строку, но совместим с сигнатурой [].
        if (signature.Items.Count == 0 && value is StringValue { Value: "" })
        {
            return true;
        }

        if (value is not ArrayValue array)
        {
            return false;
        }

        if (!signature.HasEllipsis)
        {
            if (array.Items.Count != signature.Items.Count) return false;
            for (var i = 0; i < signature.Items.Count; i++)
            {
                if (!Matches(signature.Items[i], array.Items[i], signature)) return false;
            }
            return true;
        }

        var fixedItems = signature.Items.Take(signature.Items.Count - 1).ToList();
        if (array.Items.Count < fixedItems.Count) return false;

        for (var i = 0; i < fixedItems.Count; i++)
        {
            if (!Matches(fixedItems[i], array.Items[i], signature)) return false;
        }

        if (fixedItems.Count == 0) return false;

        var repeating = fixedItems[^1];
        for (var i = fixedItems.Count; i < array.Items.Count; i++)
        {
            if (!Matches(repeating, array.Items[i], signature)) return false;
        }
        return true;
    }

    private static bool MatchesObject(SignatureObject signature, DataValue value, SignatureNode? recursiveRoot)
    {
        if (value is not ObjectValue obj)
        {
            return false;
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in signature.Properties.Keys)
        {
            var optional = key.EndsWith('?');
            var name = optional ? key[..^1] : key;
            allowed.Add(name);
            if (!optional)
            {
                required.Add(name);
            }
        }

        if (!signature.AllowAdditionalProperties)
        {
            foreach (var key in obj.Properties.Keys)
            {
                if (!allowed.Contains(key))
                {
                    return false;
                }
            }
        }

        foreach (var name in required)
        {
            if (!obj.Properties.ContainsKey(name))
            {
                return false;
            }
        }

        foreach (var pair in signature.Properties)
        {
            var optional = pair.Key.EndsWith('?');
            var name = optional ? pair.Key[..^1] : pair.Key;
            if (obj.Properties.TryGetValue(name, out var actual))
            {
                if (!Matches(pair.Value, actual, signature)) return false;
            }
            else if (!optional)
            {
                return false;
            }
        }

        return true;
    }
}
