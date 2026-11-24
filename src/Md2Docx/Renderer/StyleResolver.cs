using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace Md2Docx.Renderer;

/// <summary>Сопоставляет отображаемое имя стиля Word с его StyleId в шаблоне.</summary>
public sealed class StyleResolver
{
    private readonly Dictionary<string, string> _byName = new(StringComparer.OrdinalIgnoreCase);

    public StyleResolver(MainDocumentPart part)
    {
        var styles = part.StyleDefinitionsPart?.Styles
                     ?? throw new InvalidOperationException("В шаблоне отсутствует styles.xml.");

        foreach (var style in styles.Elements<Style>())
        {
            var id = style.StyleId?.Value;
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            var name = style.StyleName?.Val?.Value;
            if (!string.IsNullOrEmpty(name))
            {
                _byName.TryAdd(name, id);
            }

            _byName.TryAdd(id, id);
        }
    }

    public string Resolve(string displayName)
    {
        if (_byName.TryGetValue(displayName, out var id))
        {
            return id;
        }

        throw new InvalidOperationException(
            $"Стиль «{displayName}» не найден в шаблоне. Проверьте mapping.json и word_styles.docx.");
    }
}
