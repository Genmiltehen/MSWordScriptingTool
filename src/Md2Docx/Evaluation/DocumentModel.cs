namespace Md2Docx.Evaluation;

/// <summary>Диапазон исходного маркера, поглощённого при слипании run'ов.</summary>
public sealed record StyleMarkerSpan(
    string Marker,
    int MarkerStart,
    int MarkerLength,
    int SourceOffset,
    int SourceLength);

/// <summary>
/// Run с текстом и набором модификаторов. Поля source/marker нужны внешним API (например LSP),
/// чтобы видеть, какой именно маркер и в каком месте исходного @TEXT задал стиль.
/// </summary>
public sealed class TextRun
{
    public TextRun(string text, bool bold = false, bool italic = false)
    {
        Text = text;
        Style = (bold ? TextStyle.Bold : TextStyle.None)
            | (italic ? TextStyle.Italic : TextStyle.None);
    }

    public string Text { get; set; }

    public TextStyle Style { get; set; }

    public bool Bold
    {
        get => Style.HasFlag(TextStyle.Bold);
        set => SetFlag(TextStyle.Bold, value);
    }

    public bool Italic
    {
        get => Style.HasFlag(TextStyle.Italic);
        set => SetFlag(TextStyle.Italic, value);
    }

    public bool Underline
    {
        get => Style.HasFlag(TextStyle.Underline);
        set => SetFlag(TextStyle.Underline, value);
    }

    public bool StrikeThrough
    {
        get => Style.HasFlag(TextStyle.StrikeThrough);
        set => SetFlag(TextStyle.StrikeThrough, value);
    }

    public bool IsForeign { get; set; }

    /// <summary>Исходный маркер без '&amp;': например "B" или "BI".</summary>
    public string StyleMarker { get; set; } = string.Empty;

    /// <summary>Смещение текста run'а в исходной строке; -1, если неизвестно.</summary>
    public int SourceOffset { get; set; } = -1;

    /// <summary>Длина текста run'а в исходной строке (с учётом экранирования).</summary>
    public int SourceLength { get; set; }

    /// <summary>Смещение '&amp;' маркера; -1 для обычного текста.</summary>
    public int MarkerStart { get; set; } = -1;

    /// <summary>Длина полной конструкции &amp;B[...] включая скобки; 0 для обычного текста.</summary>
    public int MarkerLength { get; set; }

    /// <summary>Маркеры других run'ов, поглощённых при слипании.</summary>
    public List<StyleMarkerSpan> AdditionalMarkers { get; } = [];

    public bool HasStyleMarker => MarkerStart >= 0 || AdditionalMarkers.Count > 0;

    private void SetFlag(TextStyle flag, bool value) => Style = value ? Style | flag : Style & ~flag;
}

public abstract record DocumentBlock;

public sealed record ParagraphBlock(List<TextRun> Runs, string? StyleKey = null) : DocumentBlock;

public sealed record ListBlock(List<string> Items, string Prefix, string? StyleKey = null) : DocumentBlock;

public sealed record CodeBlock(string Text, string? StyleKey = null) : DocumentBlock;

public sealed record ImageBlock(string Path) : DocumentBlock;

public sealed record PageBreakBlock : DocumentBlock;

/// <summary>Горизонтальное выравнивание текста в ячейке таблицы.</summary>
public enum TableCellAlignment
{
    Left,
    Center,
    Right,
    Both
}

/// <summary>Строка таблицы в промежуточной модели. Для continuation-ячеек текст пустой.</summary>
public sealed record TableRowBlock(IReadOnlyList<TableCellBlock> Cells);

/// <summary>
/// Ячейка таблицы. GridSpan/RowSpan уже нормализованы построителем модели:
/// для RowSpan &gt; 1 первая ячейка получает Restart, последующие строки — пустые
/// continuation-ячейки с тем же GridSpan.
/// </summary>
public sealed class TableCellBlock
{
    public TableCellBlock(
        List<TextRun> runs,
        int columnSpan = 1,
        int rowSpan = 1,
        TableCellAlignment? alignment = null,
        bool isHeader = false,
        bool isVerticalContinuation = false)
    {
        Runs = runs;
        ColumnSpan = Math.Max(1, columnSpan);
        RowSpan = Math.Max(1, rowSpan);
        Alignment = alignment;
        IsHeader = isHeader;
        IsVerticalContinuation = isVerticalContinuation;
    }

    public List<TextRun> Runs { get; }

    public int ColumnSpan { get; }

    public int RowSpan { get; }

    public TableCellAlignment? Alignment { get; }

    public bool IsHeader { get; }

    public bool IsVerticalContinuation { get; }
}

/// <summary>
/// Таблица. ColumnWidthPercent — ширины колонок в процентах от ширины текста страницы;
/// стиль задаётся логическим ключом из конфига (meta.style).
/// </summary>
public sealed record TableBlock(
    string? StyleKey,
    IReadOnlyList<int> ColumnWidthPercent,
    IReadOnlyList<TableRowBlock> Rows) : DocumentBlock;

public sealed class DocumentModel
{
    public List<DocumentBlock> Blocks { get; } = [];

    public void Add(DocumentBlock block) => Blocks.Add(block);

    /// <summary>Добавляет runs в конец текущего абзаца без явного стиля.</summary>
    public void AppendInline(IEnumerable<TextRun> runs) => AppendInline(runs, null);

    /// <summary>
    /// Добавляет runs в конец текущего непустого абзаца с тем же стилем, слипая одинаковые run'ы.
    /// Если последний блок другого стиля, создаётся новый абзац.
    /// </summary>
    public void AppendInline(IEnumerable<TextRun> runs, string? styleKey)
    {
        var items = runs.ToList();
        if (items.Count == 0) return;

        if (Blocks.Count > 0
            && Blocks[^1] is ParagraphBlock { Runs.Count: > 0 } paragraph
            && string.Equals(paragraph.StyleKey, styleKey, StringComparison.OrdinalIgnoreCase))
        {
            var merged = BuiltinActions.CoalesceRuns([.. paragraph.Runs, .. items]);
            paragraph.Runs.Clear();
            paragraph.Runs.AddRange(merged);
            return;
        }

        Blocks.Add(new ParagraphBlock(BuiltinActions.CoalesceRuns(items), styleKey));
    }
}
