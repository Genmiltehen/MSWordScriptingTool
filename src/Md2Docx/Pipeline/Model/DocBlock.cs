namespace Md2Docx.Pipeline.Model;

/// <summary>Блок документа — среднее представление, общее для всех входных форматов.</summary>
public abstract record DocBlock;

/// <summary>Пустая строка; влияет только на сериализацию обратно в Markdown.</summary>
public sealed record BlankBlock : DocBlock;

public sealed record HeadingBlock(int Level, IReadOnlyList<InlineNode> Inlines) : DocBlock;

public sealed record ParagraphBlock(IReadOnlyList<InlineNode> Inlines, bool IsCaption = false) : DocBlock;

public sealed record CodeBlock(string Language, string Content, string? Caption = null) : DocBlock;

public sealed record ImageBlock(string Url, string Alt) : DocBlock;

public sealed record ListItem(IReadOnlyList<InlineNode> Inlines);

public sealed record ListBlock(IReadOnlyList<ListItem> Items) : DocBlock;

public sealed record TableCell(IReadOnlyList<InlineNode> Inlines);

public sealed record TableRow(IReadOnlyList<TableCell> Cells);

public sealed record TableBlock(IReadOnlyList<TableRow> Rows) : DocBlock;
