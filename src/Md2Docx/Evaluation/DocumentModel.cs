namespace Md2Docx.Evaluation;

public sealed class TextRun(string text, bool bold = false, bool italic = false)
{
    public string Text { get; set; } = text;

    public bool Bold { get; set; } = bold;

    public bool Italic { get; set; } = italic;

    public bool IsForeign { get; set; }
}

public abstract record DocumentBlock;

public sealed record ParagraphBlock(List<TextRun> Runs, string? StyleKey = null) : DocumentBlock;

public sealed record ListBlock(List<string> Items, string Prefix, string? StyleKey = null) : DocumentBlock;

public sealed record CodeBlock(string Text, string? StyleKey = null) : DocumentBlock;

public sealed record ImageBlock(string Path) : DocumentBlock;

public sealed record PageBreakBlock : DocumentBlock;

public sealed class DocumentModel
{
    public List<DocumentBlock> Blocks { get; } = [];

    public void Add(DocumentBlock block) => Blocks.Add(block);

    /// <summary>Добавляет runs в конец текущего непустого абзаца.</summary>
    public void AppendInline(IEnumerable<TextRun> runs)
    {
        var items = runs.ToList();
        if (items.Count == 0) return;

        if (Blocks.Count > 0 && Blocks[^1] is ParagraphBlock { Runs.Count: > 0 } paragraph)
        {
            paragraph.Runs.AddRange(items);
            return;
        }

        Blocks.Add(new ParagraphBlock(items));
    }
}
