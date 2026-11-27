namespace Md2Docx.Language;

/// <summary>Имена директив, которые выводят текст и участвуют в inline-слипании.</summary>
public static class DirectiveNames
{
    public static readonly HashSet<string> InlineText = new(StringComparer.Ordinal)
    {
        "TEXT", "PEEK_ID", "NEW_ID", "REF_ID"
    };

    /// <summary>
    /// Директивы ссылок всегда inline: им не нужен whitespace-зазор слева,
    /// чтобы попасть в тот же абзац, что и обычный текст.
    /// </summary>
    public static readonly HashSet<string> AlwaysInline = new(StringComparer.Ordinal)
    {
        "PEEK_ID", "NEW_ID", "REF_ID"
    };
}
