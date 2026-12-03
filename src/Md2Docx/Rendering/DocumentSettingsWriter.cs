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

        if (source.Compatibility.Count > 0)
        {
            var compatibility = BuildCompatibility(source.Compatibility, diagnostics);
            if (compatibility.HasChildren)
            {
                target.Append(compatibility);
            }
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
        IReadOnlyDictionary<string, bool> values,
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

            var pair = values.FirstOrDefault(item =>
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

        foreach (var key in values.Keys.Where(key => !matched.Contains(key)))
        {
            diagnostics.Warning(
                $"SETTINGS: неизвестный compatibility-флаг «{key}».",
                SourcePosition.Start,
                null,
                0,
                "docsrc.settings-unknown");
        }

        return compatibility;
    }
}
