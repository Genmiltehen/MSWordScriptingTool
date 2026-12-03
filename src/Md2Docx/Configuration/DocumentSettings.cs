using Md2Docx.Language;

namespace Md2Docx.Configuration;

/// <summary>
/// Документные настройки, которые попадают в settings.xml и в docDefaults.
/// Значения задаются директивой @SETTINGS и переопределяют дефолты ConversionOptions.
/// </summary>
public sealed class DocumentSettings
{
    public string? Language { get; set; }

    /// <summary>Word compatibility mode: 15 = Word 2013+, 14 = 2010, 12 = 2007.</summary>
    public string? CompatibilityMode { get; set; } = "15";

    public bool? AutoHyphenation { get; set; }

    public int? HyphenationZone { get; set; }

    public int? ConsecutiveHyphenLimit { get; set; }

    public bool? DoNotHyphenateCaps { get; set; }

    public bool? UpdateFieldsOnOpen { get; set; }

    public int? DefaultTabStop { get; set; }

    public bool? EvenAndOddHeaders { get; set; }

    public bool? MirrorMargins { get; set; }

    public Dictionary<string, bool> Compatibility { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool HasAny =>
        Language is not null
        || CompatibilityMode is not null
        || AutoHyphenation is not null
        || HyphenationZone is not null
        || ConsecutiveHyphenLimit is not null
        || DoNotHyphenateCaps is not null
        || UpdateFieldsOnOpen is not null
        || DefaultTabStop is not null
        || EvenAndOddHeaders is not null
        || MirrorMargins is not null
        || Compatibility.Count > 0;

    public DocumentSettings Clone()
    {
        var clone = new DocumentSettings
        {
            Language = Language,
            CompatibilityMode = CompatibilityMode,
            AutoHyphenation = AutoHyphenation,
            HyphenationZone = HyphenationZone,
            ConsecutiveHyphenLimit = ConsecutiveHyphenLimit,
            DoNotHyphenateCaps = DoNotHyphenateCaps,
            UpdateFieldsOnOpen = UpdateFieldsOnOpen,
            DefaultTabStop = DefaultTabStop,
            EvenAndOddHeaders = EvenAndOddHeaders,
            MirrorMargins = MirrorMargins
        };

        foreach (var pair in Compatibility)
        {
            clone.Compatibility[pair.Key] = pair.Value;
        }

        return clone;
    }

    /// <summary>Применяет объект @SETTINGS. Неизвестные ключи дают предупреждение.</summary>
    public void Apply(ObjectValue value, DiagnosticBag diagnostics, SourcePosition position, int length)
    {
        foreach (var pair in value.Properties)
        {
            switch (pair.Key)
            {
                case "language":
                    Language = ReadString(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "compatibilityMode":
                    CompatibilityMode = ReadString(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "autoHyphenation":
                    AutoHyphenation = ReadBool(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "hyphenationZone":
                    HyphenationZone = ReadNonNegativeInt(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "consecutiveHyphenLimit":
                    ConsecutiveHyphenLimit = ReadNonNegativeInt(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "doNotHyphenateCaps":
                    DoNotHyphenateCaps = ReadBool(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "updateFieldsOnOpen":
                    UpdateFieldsOnOpen = ReadBool(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "defaultTabStop":
                    DefaultTabStop = ReadPositiveInt(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "evenAndOddHeaders":
                    EvenAndOddHeaders = ReadBool(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "mirrorMargins":
                    MirrorMargins = ReadBool(pair.Value, pair.Key, diagnostics, position, length);
                    break;

                case "compatibility":
                    ApplyCompatibility(pair.Value, diagnostics, position, length);
                    break;

                default:
                    diagnostics.Warning(
                        $"SETTINGS: неизвестный ключ «{pair.Key}».",
                        position,
                        null,
                        length,
                        "docsrc.settings-unknown");
                    break;
            }
        }
    }

    private void ApplyCompatibility(DataValue value, DiagnosticBag diagnostics, SourcePosition position, int length)
    {
        if (value is not ObjectValue obj)
        {
            diagnostics.Warning(
                "SETTINGS: compatibility должен быть объектом { \"флаг\": \"true|false\" }.",
                position,
                null,
                length,
                "docsrc.settings-value");
            return;
        }

        foreach (var pair in obj.Properties)
        {
            if (ReadBool(pair.Value, $"compatibility.{pair.Key}", diagnostics, position, length) is { } enabled)
            {
                Compatibility[pair.Key] = enabled;
            }
        }
    }

    private static string? ReadString(
        DataValue value,
        string key,
        DiagnosticBag diagnostics,
        SourcePosition position,
        int length)
    {
        var text = AsString(value).Trim();
        if (text.Length > 0)
        {
            return text;
        }

        diagnostics.Warning(
            $"SETTINGS: «{key}» не может быть пустой строкой.",
            position,
            null,
            length,
            "docsrc.settings-value");
        return null;
    }

    private static bool? ReadBool(
        DataValue value,
        string key,
        DiagnosticBag diagnostics,
        SourcePosition position,
        int length)
    {
        var raw = AsString(value).Trim();
        if (bool.TryParse(raw, out var parsed))
        {
            return parsed;
        }

        return raw.ToLowerInvariant() switch
        {
            "1" or "on" or "yes" => true,
            "0" or "off" or "no" => false,
            _ => WarnBool(key, raw, diagnostics, position, length)
        };
    }

    private static bool? WarnBool(
        string key,
        string raw,
        DiagnosticBag diagnostics,
        SourcePosition position,
        int length)
    {
        diagnostics.Warning(
            $"SETTINGS: «{key}» ожидает true/false, получено «{raw}».",
            position,
            null,
            length,
            "docsrc.settings-value");
        return null;
    }

    private static int? ReadNonNegativeInt(
        DataValue value,
        string key,
        DiagnosticBag diagnostics,
        SourcePosition position,
        int length)
    {
        var raw = AsString(value).Trim();
        if (int.TryParse(raw, out var parsed) && parsed >= 0)
        {
            return parsed;
        }

        diagnostics.Warning(
            $"SETTINGS: «{key}» ожидает неотрицательное целое, получено «{raw}».",
            position,
            null,
            length,
            "docsrc.settings-value");
        return null;
    }

    private static int? ReadPositiveInt(
        DataValue value,
        string key,
        DiagnosticBag diagnostics,
        SourcePosition position,
        int length)
    {
        var raw = AsString(value).Trim();
        if (int.TryParse(raw, out var parsed) && parsed > 0)
        {
            return parsed;
        }

        diagnostics.Warning(
            $"SETTINGS: «{key}» ожидает положительное целое, получено «{raw}».",
            position,
            null,
            length,
            "docsrc.settings-value");
        return null;
    }

    private static string AsString(DataValue value) =>
        value is StringValue text ? text.Value : DataValueJson.ToCompactJson(value);
}
