namespace Md2Docx.Language;

/// <summary>Простая модель JSON-значений, используемая аргументами директив.</summary>
public abstract record DataValue
{
    public static implicit operator DataValue(string value) => new StringValue(value);
}

public record StringValue(string Value) : DataValue
{
    public override string ToString() => Value;
}

/// <summary>Строка, полученная директивой работы с путями.</summary>
public sealed record PathValue : StringValue
{
    public PathValue(string value) : base(value)
    {
    }
}

public sealed record ArrayValue(IReadOnlyList<DataValue> Items) : DataValue;

public sealed record ObjectValue(IReadOnlyDictionary<string, DataValue> Properties) : DataValue;

public static class DataValueJson
{
    public static string ToCompactJson(DataValue value)
    {
        var sb = new System.Text.StringBuilder();
        Write(value, sb);
        return sb.ToString();
    }

    private static void Write(DataValue value, System.Text.StringBuilder sb)
    {
        switch (value)
        {
            case StringValue s:
                sb.Append(System.Text.Json.JsonSerializer.Serialize(s.Value));
                break;
            case ArrayValue a:
                sb.Append('[');
                for (var i = 0; i < a.Items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Write(a.Items[i], sb);
                }
                sb.Append(']');
                break;
            case ObjectValue o:
                sb.Append('{');
                var first = true;
                foreach (var pair in o.Properties)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append(System.Text.Json.JsonSerializer.Serialize(pair.Key));
                    sb.Append(':');
                    Write(pair.Value, sb);
                }
                sb.Append('}');
                break;
            default:
                sb.Append("\"\"");
                break;
        }
    }
}
