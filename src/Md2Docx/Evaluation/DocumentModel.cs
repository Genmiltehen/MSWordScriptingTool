using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Configuration;

namespace Md2Docx.Evaluation;

/// <summary>Элемент внутри абзаца: текст, поле, закладка или raw OOXML.</summary>
public interface IInlineContent
{
}

/// <summary>Пользовательский закладка/поле/raw OOXML.</summary>
public sealed record FieldInline(
    string Instruction,
    string? ResultText = null,
    bool Dirty = true) : IInlineContent;

public sealed record SimpleFieldInline(
    string Instruction,
    string ResultText) : IInlineContent;

/// <summary>Встроенная формула OMML внутри обычного абзаца.</summary>
public sealed record MathInline(string Omml) : IInlineContent;

public sealed record BookmarkStartInline(string Name) : IInlineContent;

public sealed record BookmarkEndInline(string Name) : IInlineContent;

public sealed record RawInline(string Xml) : IInlineContent;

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
public sealed class TextRun : IInlineContent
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

    /// <summary>Размер шрифта в пунктах; null — из стиля.</summary>
    public int? FontSizePoints { get; set; }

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

/// <summary>Ссылка на определение нумерации из ConversionOptions/ConfigRegistry.</summary>
public sealed record ParagraphNumbering(string Key, int Level = 0);

public sealed record ParagraphBlock(
    List<TextRun> Runs,
    string? StyleKey = null,
    IReadOnlyList<IInlineContent>? Inlines = null,
    ParagraphNumbering? Numbering = null) : DocumentBlock;

/// <summary>Одна или несколько пустых строк; соседние BlankBlock сливаются по максимуму.</summary>
public sealed record BlankBlock(int Count = 1) : DocumentBlock;

/// <summary>Произвольный OOXML-блок (w:p, w:tbl, m:oMathPara и т. п.).</summary>
public sealed record RawBlock(string Xml) : DocumentBlock;

/// <summary>Пункт списка с уровнем вложенности (0 — корневой).</summary>
public sealed record ListItem(string Text, int Level);

public sealed record ListBlock(
    List<ListItem> Items,
    string Prefix,
    string? Caption = null,
    string? StyleKey = null) : DocumentBlock;

public sealed record CodeFont(
    string? Family = null,
    int? SizePoints = null,
    bool Bold = false,
    bool Italic = false,
    bool Underline = false,
    bool StrikeThrough = false);

public sealed record CodeOptions(
    bool NumberLines = false,
    int Columns = 1,
    CodeFont? Font = null);

public sealed record CodeBlock(
    string Text,
    string? StyleKey = null,
    CodeOptions? Options = null) : DocumentBlock;

public sealed record ImageBlock(string Path) : DocumentBlock;

/// <summary>Параметры рисунка, добавляемые директивой @FIGURE.</summary>
public sealed record FigureOptions(
    double? WidthCm = null,
    int RotationDegrees = 0,
    string? Legend = null,
    bool KeepNext = true,
    bool NewPage = false,
    bool Number = true,
    bool Blank = true);

/// <summary>Рисунок с подписью ГОСТ: «Рисунок N – …».</summary>
public sealed record FigureBlock(
    string Path,
    string? Caption = null,
    string? Number = null,
    FigureOptions? Options = null) : DocumentBlock;

/// <summary>Формула в OMML; Number — номер без скобок, Where — пояснение «где …».</summary>
public sealed record FormulaBlock(
    string Omml,
    string? Number = null,
    string? Where = null) : DocumentBlock;

/// <summary>Замена текста внутри включаемого DOCX.</summary>
public sealed record TextReplacement(string Old, string New);

/// <summary>Готовый DOCX, содержимое которого вставляется в документ как есть.</summary>
public sealed record IncludedDocumentBlock(
    string Path,
    IReadOnlyList<TextReplacement> Replacements) : DocumentBlock;

public sealed record PageBreakBlock : DocumentBlock;

/// <summary>Разрыв раздела; свойства можно задать вручную (A3, landscape, поля).</summary>
public sealed record SectionBreakBlock(SectionProperties? Properties = null) : DocumentBlock;

/// <summary>Финальная sectPr документа; должна идти последней.</summary>
public sealed record FinalSectionBlock(SectionProperties Properties) : DocumentBlock;

/// <summary>Маркер начала приложения для валидации блоков.</summary>
public sealed record AppendixStartBlock(string Letter) : DocumentBlock;

/// <summary>Заголовок «СОДЕРЖАНИЕ» и поле TOC для обновления в Word.</summary>
public sealed record TableOfContentsBlock(string Title) : DocumentBlock;

/// <summary>
/// Нумерация страниц в нижнем колонтитуле. BoundaryAfter означает, что сразу
/// за блоком идёт section break, закрывающий секцию без номеров (титул/содержание).
/// </summary>
public sealed record PageNumberingBlock(
    int? StartPage = null,
    int? FirstPage = null,
    bool BoundaryAfter = false) : DocumentBlock;

/// <summary>Горизонтальное выравнивание текста в ячейке таблицы.</summary>
public enum TableCellAlignment
{
    Left,
    Center,
    Right,
    Both
}

/// <summary>Вертикальное выравнивание содержимого ячейки.</summary>
public enum TableCellVAlign
{
    Top,
    Center,
    Bottom
}

/// <summary>Стиль ячейки: выравнивание по горизонтали и вертикали.</summary>
public sealed record TableCellStyle(
    TableCellAlignment? Alignment = null,
    TableCellVAlign? VerticalAlignment = null);

/// <summary>Режим границ таблицы; null — границы из стиля.</summary>
public enum TableBordersMode
{
    All,
    None,
    Outer,
    Grid
}

/// <summary>Строка таблицы. Repeat — повторять строку на новой странице.</summary>
public sealed record TableRowBlock(
    IReadOnlyList<TableCellBlock> Cells,
    bool Repeat = false);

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
        bool isVerticalContinuation = false,
        IReadOnlyList<IInlineContent>? inlines = null,
        TableCellVAlign? verticalAlignment = null)
    {
        Runs = runs;
        ColumnSpan = Math.Max(1, columnSpan);
        RowSpan = Math.Max(1, rowSpan);
        Alignment = alignment;
        IsHeader = isHeader;
        IsVerticalContinuation = isVerticalContinuation;
        Inlines = inlines;
        VerticalAlignment = verticalAlignment;
    }

    public List<TextRun> Runs { get; }

    public IReadOnlyList<IInlineContent>? Inlines { get; }

    public int ColumnSpan { get; }

    public int RowSpan { get; }

    public TableCellAlignment? Alignment { get; }

    public bool IsHeader { get; }

    public bool IsVerticalContinuation { get; }

    public TableCellVAlign? VerticalAlignment { get; }
}

/// <summary>
/// Таблица. ColumnWidthPercent — ширины колонок в процентах от ширины текста страницы;
/// стиль задаётся логическим ключом из конфига (meta.style).
/// </summary>
public sealed record TableOptions(
    double? WidthPercent = null,
    TableCellStyle? CellStyle = null,
    TableBordersMode? Borders = null,
    double? RowHeightCm = null,
    int SplitAfter = 0,
    bool CantSplit = false,
    IReadOnlyList<int>? BreakAfterRows = null);

public sealed record TableBlock(
    string? StyleKey,
    IReadOnlyList<int> ColumnWidthPercent,
    IReadOnlyList<TableRowBlock> Rows,
    string? Caption = null,
    string? Number = null,
    TableOptions? Options = null,
    IReadOnlyList<TableCellStyle?>? ColumnStyles = null,
    int BodyStartIndex = 0) : DocumentBlock;

public sealed class DocumentModel
{
    public List<DocumentBlock> Blocks { get; } = [];

    /// <summary>Настройки документа; @SETTINGS меняет их до рендера.</summary>
    public DocumentSettings Settings { get; set; } = new();

    public void Add(DocumentBlock block) => Blocks.Add(block);
}
