using System.Globalization;
using System.Reflection;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Configuration;

namespace Md2Docx.Rendering;

/// <summary>
/// Переносит DocumentSettings в w:settings. Порядок дочерних элементов settings
/// соответствует схеме OOXML, иначе OpenXmlValidator ругается.
/// </summary>
internal static class DocumentSettingsWriter
{
    public static bool HasContent(DocumentSettings settings, bool needsFieldUpdate) =>
        settings.HasAny || needsFieldUpdate;

    public static void Apply(
        Settings target,
        DocumentSettings source,
        bool needsFieldUpdate,
        DiagnosticBag diagnostics)
    {
        if (source.MirrorMargins is { } mirrorMargins)
        {
            target.Append(new MirrorMargins { Val = mirrorMargins });
        }

        if (source.DefaultTabStop is { } defaultTabStop)
        {
            target.Append(new DefaultTabStop { Val = (short)Math.Min(defaultTabStop, short.MaxValue) });
        }

        if (source.AutoHyphenation is { } autoHyphenation)
        {
            target.Append(new AutoHyphenation { Val = autoHyphenation });
        }

        if (source.ConsecutiveHyphenLimit is { } consecutiveLimit)
        {
            target.Append(new ConsecutiveHyphenLimit
            {
                Val = (ushort)Math.Min(consecutiveLimit, ushort.MaxValue)
            });
        }

        if (source.HyphenationZone is { } hyphenationZone)
        {
            target.Append(new HyphenationZone
            {
                Val = hyphenationZone.ToString(CultureInfo.InvariantCulture)
            });
        }

        if (source.DoNotHyphenateCaps is { } doNotHyphenateCaps)
        {
            target.Append(new DoNotHyphenateCaps { Val = doNotHyphenateCaps });
        }

        if (source.EvenAndOddHeaders is { } evenAndOddHeaders)
        {
            target.Append(new EvenAndOddHeaders { Val = evenAndOddHeaders });
        }

        if (source.UpdateFieldsOnOpen ?? needsFieldUpdate)
        {
            target.Append(new UpdateFieldsOnOpen { Val = true });
        }

        var compatibility = BuildCompatibility(source, diagnostics);
        if (compatibility.HasChildren)
        {
            target.Append(compatibility);
        }

        if (!string.IsNullOrWhiteSpace(source.Language))
        {
            target.Append(new ThemeFontLanguages
            {
                Val = source.Language,
                EastAsia = source.Language,
                Bidi = source.Language
            });
        }
    }

    private static Compatibility BuildCompatibility(
        DocumentSettings source,
        DiagnosticBag diagnostics)
    {
        var compatibility = new Compatibility();
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Порядок свойств Compatibility совпадает с порядком элементов в схеме.
        foreach (var property in typeof(Compatibility)
                     .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (!typeof(OnOffType).IsAssignableFrom(property.PropertyType))
            {
                continue;
            }

            var pair = source.Compatibility.FirstOrDefault(item =>
                string.Equals(item.Key, property.Name, StringComparison.OrdinalIgnoreCase));
            if (pair.Key is null)
            {
                continue;
            }

            matched.Add(pair.Key);
            if (Activator.CreateInstance(property.PropertyType) is OnOffType element)
            {
                element.Val = pair.Value;
                compatibility.Append(element);
            }
        }

        foreach (var key in source.Compatibility.Keys.Where(key => !matched.Contains(key)))
        {
            diagnostics.Warning(
                $"SETTINGS: неизвестный compatibility-флаг «{key}».",
                SourcePosition.Start,
                null,
                0,
                "docsrc.settings-unknown");
        }

        // Word определяет «режим ограниченной функциональности» по этой настройке.
        // Без compatibilityMode он считает файл старым и включает legacy-layout.
        var mode = string.IsNullOrWhiteSpace(source.CompatibilityMode)
            ? "15"
            : source.CompatibilityMode;
        compatibility.Append(new CompatibilitySetting
        {
            Name = CompatSettingNameValues.CompatibilityMode,
            Uri = "http://schemas.microsoft.com/office/word",
            Val = mode
        });
        compatibility.Append(new CompatibilitySetting
        {
            Name = CompatSettingNameValues.OverrideTableStyleFontSizeAndJustification,
            Uri = "http://schemas.microsoft.com/office/word",
            Val = "1"
        });
        compatibility.Append(new CompatibilitySetting
        {
            Name = CompatSettingNameValues.EnableOpenTypeFeatures,
            Uri = "http://schemas.microsoft.com/office/word",
            Val = "1"
        });
        compatibility.Append(new CompatibilitySetting
        {
            Name = CompatSettingNameValues.DoNotFlipMirrorIndents,
            Uri = "http://schemas.microsoft.com/office/word",
            Val = "1"
        });
        compatibility.Append(new CompatibilitySetting
        {
            Name = CompatSettingNameValues.DifferentiateMultirowTableHeaders,
            Uri = "http://schemas.microsoft.com/office/word",
            Val = "1"
        });
        compatibility.Append(new CompatibilitySetting
        {
            Name = CompatSettingNameValues.UseWord2013TrackBottomHyphenation,
            Uri = "http://schemas.microsoft.com/office/word",
            Val = "0"
        });

        return compatibility;
    }
}
