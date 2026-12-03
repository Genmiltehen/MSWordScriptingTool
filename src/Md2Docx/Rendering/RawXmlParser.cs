using System.Xml.Linq;
using DocumentFormat.OpenXml;

namespace Md2Docx.Rendering;

/// <summary>
/// Разбирает произвольный OOXML-фрагмент в unknown-элементы. Это escape hatch
/// для кастомных директив: поля, OMML, нестандартные таблицы и т. п.
/// </summary>
internal static class RawXmlParser
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    private const string WP = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PIC = "http://schemas.openxmlformats.org/drawingml/2006/picture";
    private const string MC = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string W14 = "http://schemas.microsoft.com/office/word/2010/wordml";
    private const string W15 = "http://schemas.microsoft.com/office/word/2012/wordml";
    private const string V = "urn:schemas-microsoft-com:vml";
    private const string O = "urn:schemas-microsoft-com:office:office";

    public static IReadOnlyList<OpenXmlElement> Parse(string xml, DiagnosticBag diagnostics)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return [];
        }

        try
        {
            var clean = xml.Trim();
            if (clean.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
            {
                var end = clean.IndexOf("?>", StringComparison.Ordinal);
                if (end >= 0)
                {
                    clean = clean[(end + 2)..].TrimStart();
                }
            }

            var wrapper = XElement.Parse(
                $"<root xmlns:w=\"{W}\" xmlns:m=\"{M}\" xmlns:wp=\"{WP}\" "
                + $"xmlns:a=\"{A}\" xmlns:r=\"{R}\" xmlns:pic=\"{PIC}\" "
                + $"xmlns:mc=\"{MC}\" xmlns:w14=\"{W14}\" xmlns:w15=\"{W15}\" "
                + $"xmlns:v=\"{V}\" xmlns:o=\"{O}\">{clean}</root>",
                LoadOptions.PreserveWhitespace);

            var result = new List<OpenXmlElement>();
            foreach (var element in wrapper.Elements())
            {
                result.Add(Convert(element));
            }

            if (wrapper.Nodes().OfType<XText>().Any(text => !string.IsNullOrWhiteSpace(text.Value)))
            {
                diagnostics.Warning(
                    "RAW: текстовые узлы вне элемента не поддерживаются.",
                    SourcePosition.Start,
                    null,
                    0,
                    "docsrc.raw-xml");
            }

            return result;
        }
        catch (Exception ex)
        {
            diagnostics.Warning(
                $"RAW: не удалось разобрать OOXML: {ex.Message}",
                SourcePosition.Start,
                null,
                0,
                "docsrc.raw-xml");
            return [];
        }
    }

    private static OpenXmlElement Convert(XElement element)
    {
        var elementPrefix = element.Name.NamespaceName.Length == 0
            ? string.Empty
            : element.GetPrefixOfNamespace(element.Name.Namespace) ?? string.Empty;
        var unknown = new OpenXmlUnknownElement(
            elementPrefix,
            element.Name.LocalName,
            element.Name.NamespaceName);

        foreach (var declaration in element.DescendantsAndSelf()
                     .Attributes()
                     .Where(attribute => attribute.IsNamespaceDeclaration)
                     .DistinctBy(attribute => (attribute.Name.LocalName, attribute.Value)))
        {
            var prefix = declaration.Name.LocalName == "xmlns" ? string.Empty : declaration.Name.LocalName;
            unknown.AddNamespaceDeclaration(prefix, declaration.Value);
        }

        foreach (var attribute in element.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
        {
            var prefix = attribute.Name.NamespaceName.Length == 0
                ? string.Empty
                : element.GetPrefixOfNamespace(attribute.Name.Namespace) ?? string.Empty;
            unknown.SetAttribute(new OpenXmlAttribute(
                prefix,
                attribute.Name.LocalName,
                attribute.Name.NamespaceName,
                attribute.Value));
        }

        var inner = string.Concat(element.Nodes().Select(node => node.ToString(SaveOptions.DisableFormatting)));
        if (inner.Length > 0)
        {
            unknown.InnerXml = inner;
        }

        return unknown;
    }
}
