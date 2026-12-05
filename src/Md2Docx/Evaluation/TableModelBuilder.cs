using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Преобразует аргумент @TABLE в TableBlock с уже разметенной сеткой (gridSpan/vMerge).
/// Числовые значения в .docsrc передаются строками ("2"), поэтому все int читаются
/// через int.TryParse и при ошибке дают предупреждение, а не исключение.
/// </summary>
public static class TableModelBuilder
{
    private const string DefaultStyleKey = "table";

    public static TableBlock? Build(DataValue argument, BuilderContext context)
    {
        if (argument is not ObjectValue obj)
        {
            Warn(context, "TABLE ожидает объект { header, rows, meta }.");
            return null;
        }

        if (!TryGetArray(obj, "header", context, out var header)
            || !TryGetArray(obj, "rows", context, out var rows))
        {
            return null;
        }

        if (header.Items.Count == 0)
        {
            Warn(context, "TABLE: header должен содержать хотя бы одну колонку.");
            return null;
        }

        var meta = ReadMeta(obj, context);
        var styleKey = ReadString(meta, "style", DefaultStyleKey, context);
        var options = BuildOptions(meta, context);

        var (headerCells, weights, columnStyles) = ParseHeader(header, context);
        var normalizedWidths = NormalizeWidths(weights);
        var columns = headerCells.Count;
        var rowCount = rows.Items.Count + 1;

        var grid = new TableCellBlock?[rowCount, columns];
        var taken = new bool[rowCount, columns];

        for (var c = 0; c < columns; c++)
        {
            grid[0, c] = headerCells[c];
            taken[0, c] = true;
        }

        for (var r = 1; r < rowCount; r++)
        {
            if (rows.Items[r - 1] is not ArrayValue cells)
            {
                Warn(context, $"TABLE: строка {r} должна быть массивом ячеек.");
                continue;
            }

            var col = 0;
            foreach (var cellValue in cells.Items)
            {
                while (col < columns && taken[r, col]) col++;
                if (col >= columns)
                {
                    Warn(context, $"TABLE: в строке {r} больше ячеек, чем колонок ({columns}).");
                    continue;
                }

                var cell = ParseCell(cellValue, context);
                var columnSpan = Math.Min(cell.ColumnSpan, columns - col);
                var rowSpan = Math.Min(cell.RowSpan, rowCount - r);

                if (columnSpan != cell.ColumnSpan)
                {
                    Warn(context, $"TABLE: colSpan ячейки в строке {r} обрезан до {columnSpan}.");
                }
                if (rowSpan != cell.RowSpan)
                {
                    Warn(context, $"TABLE: rowSpan ячейки в строке {r} обрезан до {rowSpan}.");
                }

                var block = new TableCellBlock(
                    cell.Runs,
                    columnSpan,
                    rowSpan,
                    cell.Alignment,
                    verticalAlignment: cell.VerticalAlignment);
                grid[r, col] = block;

                for (var rr = r; rr < r + rowSpan; rr++)
                {
                    for (var cc = col; cc < col + columnSpan; cc++)
                    {
                        taken[rr, cc] = true;
                    }
                }

                // Продолжения вертикально объединённой ячейки: пустые ячейки с vMerge без Restart.
                for (var rr = r + 1; rr < r + rowSpan; rr++)
                {
                    grid[rr, col] = new TableCellBlock(
                        [],
                        columnSpan,
                        1,
                        cell.Alignment,
                        isVerticalContinuation: true,
                        verticalAlignment: cell.VerticalAlignment);
                }

                col += columnSpan;
            }
        }

        var tableRows = new List<TableRowBlock>(rowCount);
        for (var r = 0; r < rowCount; r++)
        {
            var rowCells = new List<TableCellBlock>(columns);
            var skip = 0;
            for (var c = 0; c < columns; c++)
            {
                // Колонки, покрытые GridSpan предыдущей ячейки, отдельного w:tc не получают.
                if (skip > 0)
                {
                    skip--;
                    continue;
                }

                var cell = grid[r, c] ?? new TableCellBlock([], isHeader: r == 0);
                rowCells.Add(cell);
                skip = cell.ColumnSpan - 1;
            }
            tableRows.Add(new TableRowBlock(rowCells, Repeat: r == 0));
        }

        var dataRowCount = Math.Max(0, tableRows.Count - 1);
        var breakAfterRows = BuildBreakPositions(
            options.SplitAfter,
            options.BreakAfterRows ?? [],
            dataRowCount,
            context);
        var willSplit = breakAfterRows.Count > 0;

        var bodyStartIndex = 1;
        if (willSplit)
        {
            // Разрыв и нумерация граф — одно свойство: номера добавляются
            // только у разорванной таблицы и повторяются на новых страницах.
            tableRows[0] = tableRows[0] with { Repeat = false };

            var numbers = Enumerable.Range(1, columns)
                .Select(number => new TableCellBlock(
                    [new TextRun(number.ToString(System.Globalization.CultureInfo.InvariantCulture))],
                    alignment: TableCellAlignment.Center,
                    isHeader: false,
                    verticalAlignment: TableCellVAlign.Center))
                .ToList();
            tableRows.Insert(1, new TableRowBlock(numbers, Repeat: true));
            bodyStartIndex = 2;
        }

        options = options with { BreakAfterRows = breakAfterRows };

        var captionValue = ReadString(meta, "caption", string.Empty, context);
        if (string.IsNullOrWhiteSpace(captionValue)
            && obj.Properties.TryGetValue("caption", out var rootCaption))
        {
            captionValue = BuiltinActions.AsString(rootCaption).Trim();
        }

        var name = ReadString(meta, "name", string.Empty, context);
        if (string.IsNullOrWhiteSpace(name)
            && obj.Properties.TryGetValue("name", out var rootName))
        {
            name = BuiltinActions.AsString(rootName).Trim();
        }

        string? number = null;
        string? caption = null;
        if (!string.IsNullOrWhiteSpace(captionValue))
        {
            // Счётчик таблиц общий с NEW_ID/REF_ID типа "table".
            number = context.NewReferenceId("table", string.IsNullOrWhiteSpace(name) ? null : name);
            caption = TextInterpolator.Expand(captionValue, context);
        }

        foreach (var key in obj.Properties.Keys)
        {
            if (key is not ("header" or "rows" or "meta" or "caption" or "name"))
            {
                Warn(context, $"TABLE: неизвестное поле «{key}».");
            }
        }

        return new TableBlock(
            styleKey,
            normalizedWidths,
            tableRows,
            caption,
            number,
            options,
            columnStyles,
            bodyStartIndex);
    }

    private static ObjectValue? ReadMeta(ObjectValue obj, BuilderContext context)
    {
        if (!obj.Properties.TryGetValue("meta", out var metaValue))
        {
            return null;
        }

        if (metaValue is ObjectValue meta)
        {
            return meta;
        }

        Warn(context, "TABLE: meta должен быть объектом.");
        return null;
    }

    private static TableOptions BuildOptions(ObjectValue? meta, BuilderContext context)
    {
        if (meta is null)
        {
            return new TableOptions();
        }

        var known = new HashSet<string>(StringComparer.Ordinal)
        {
            "style", "caption", "name", "align", "vAlign", "width", "borders",
            "rowHeight", "splitAfter", "breakAfterRows", "columnNumbers", "cantSplit"
        };

        foreach (var pair in meta.Properties)
        {
            if (!known.Contains(pair.Key))
            {
                Warn(context, $"TABLE: неизвестное поле meta «{pair.Key}».");
            }
        }

        if (meta.Properties.ContainsKey("columnNumbers"))
        {
            context.Diagnostics.Warning(
                "TABLE: columnNumbers устарел; нумерация граф включается разрывами "
                + "(splitAfter/breakAfterRows).",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.table-column-numbers");
        }

        double? width = ReadDouble(meta, "width", context, 1, 100);
        var cellStyle = ReadCellStyle(meta, context, "таблицы");
        TableBordersMode? borders = ReadBorders(meta, context);
        double? rowHeight = ReadDouble(meta, "rowHeight", context, 0.1, 100);
        var splitAfter = ReadInt(meta, "splitAfter", 0, 0, context);
        var breakAfterRows = ReadIntArray(meta, "breakAfterRows", context);
        var cantSplit = ReadBool(meta, "cantSplit", false, context);

        return new TableOptions(
            width,
            cellStyle,
            borders,
            rowHeight,
            splitAfter,
            cantSplit,
            breakAfterRows);
    }

    private static (List<TableCellBlock> Cells, int?[] Weights, TableCellStyle?[] Styles) ParseHeader(
        ArrayValue header,
        BuilderContext context)
    {
        var cells = new List<TableCellBlock>(header.Items.Count);
        var weights = new int?[header.Items.Count];
        var styles = new TableCellStyle?[header.Items.Count];

        for (var i = 0; i < header.Items.Count; i++)
        {
            switch (header.Items[i])
            {
                case StringValue text:
                    cells.Add(HeaderCell(text.Value));
                    break;
                case ObjectValue obj:
                    foreach (var pair in obj.Properties)
                    {
                        if (pair.Key is not ("text" or "width" or "align" or "vAlign" or "meta"))
                        {
                            Warn(context, $"TABLE: неизвестное поле header[{i}] «{pair.Key}».");
                        }
                    }

                    if (!obj.Properties.TryGetValue("text", out var textValue)
                        || textValue is not StringValue headerText)
                    {
                        Warn(context, $"TABLE: header[{i}] должен содержать строковое поле text.");
                        cells.Add(HeaderCell(string.Empty));
                        break;
                    }

                    var style = ReadCellStyle(obj, context, $"header[{i}]");
                    styles[i] = style;
                    cells.Add(HeaderCell(
                        headerText.Value,
                        style?.Alignment,
                        style?.VerticalAlignment));

                    if (obj.Properties.TryGetValue("width", out var widthValue))
                    {
                        var raw = BuiltinActions.AsString(widthValue);
                        if (TryParseInt(raw, out var weight) && weight > 0)
                        {
                            weights[i] = weight;
                        }
                        else
                        {
                            Warn(context, $"TABLE: неверный вес header[{i}]: «{raw}» (ожидается положительное целое).");
                        }
                    }
                    break;
                default:
                    Warn(context, $"TABLE: header[{i}] должен быть строкой или объектом.");
                    cells.Add(HeaderCell(string.Empty));
                    break;
            }
        }

        return (cells, weights, styles);
    }

    /// <summary>
    /// Стиль ячейки из meta или из старых прямых полей align/vAlign.
    /// Для колонки — meta объекта header[i].
    /// </summary>
    private static TableCellStyle? ReadCellStyle(
        ObjectValue source,
        BuilderContext context,
        string where)
    {
        var styleSource = source;
        if (source.Properties.TryGetValue("meta", out var metaValue))
        {
            if (metaValue is ObjectValue meta)
            {
                foreach (var key in meta.Properties.Keys)
                {
                    if (key is not ("align" or "vAlign"))
                    {
                        Warn(context, $"TABLE: неизвестное поле meta {where} «{key}».");
                    }
                }
                styleSource = meta;
            }
            else
            {
                Warn(context, $"TABLE: meta {where} должен быть объектом.");
            }
        }

        var alignment = ReadAlignment(styleSource, context, where);
        var vertical = ReadVerticalAlignment(styleSource, context, where);
        return alignment is null && vertical is null
            ? null
            : new TableCellStyle(alignment, vertical);
    }

    private static TableCellBlock HeaderCell(
        string text,
        TableCellAlignment? alignment = null,
        TableCellVAlign? vertical = null) =>
        new(
            [new TextRun(text)],
            alignment: alignment,
            isHeader: true,
            verticalAlignment: vertical);

    private static (List<TextRun> Runs, int ColumnSpan, int RowSpan,
        TableCellAlignment? Alignment, TableCellVAlign? VerticalAlignment) ParseCell(
        DataValue value,
        BuilderContext context)
    {
        if (value is StringValue text)
        {
            return (BuiltinActions.CreateRuns(context, text.Value), 1, 1, null, null);
        }

        if (value is not ObjectValue obj)
        {
            Warn(context, "TABLE: ячейка должна быть строкой или объектом.");
            return ([], 1, 1, null, null);
        }

        var cellText = string.Empty;
        if (obj.Properties.TryGetValue("text", out var textValue))
        {
            cellText = BuiltinActions.AsString(textValue);
        }
        else
        {
            Warn(context, "TABLE: объект ячейки должен содержать поле text.");
        }

        foreach (var pair in obj.Properties)
        {
            if (pair.Key is not ("text" or "meta"))
            {
                Warn(context, $"TABLE: неизвестное поле ячейки «{pair.Key}».");
            }
        }

        ObjectValue? meta = null;
        if (obj.Properties.TryGetValue("meta", out var metaValue))
        {
            if (metaValue is ObjectValue metaObject)
            {
                meta = metaObject;
            }
            else
            {
                Warn(context, "TABLE: meta ячейки должен быть объектом.");
            }
        }

        var columnSpan = ReadSpan(meta, "colSpan", context);
        var rowSpan = ReadSpan(meta, "rowSpan", context);
        var alignment = meta is null ? null : ReadAlignment(meta, context, "ячейки");
        var vertical = meta is null ? null : ReadVerticalAlignment(meta, context, "ячейки");

        if (meta is not null)
        {
            foreach (var pair in meta.Properties)
            {
                if (pair.Key is not ("colSpan" or "rowSpan" or "align" or "vAlign"))
                {
                    Warn(context, $"TABLE: неизвестное поле meta ячейки «{pair.Key}».");
                }
            }
        }

        return (BuiltinActions.CreateRuns(context, cellText), columnSpan, rowSpan, alignment, vertical);
    }

    private static TableCellAlignment? ReadAlignment(
        ObjectValue obj,
        BuilderContext context,
        string where)
    {
        if (!obj.Properties.TryGetValue("align", out var value))
        {
            return null;
        }

        return BuiltinActions.AsString(value).ToLowerInvariant() switch
        {
            "left" => TableCellAlignment.Left,
            "center" => TableCellAlignment.Center,
            "right" => TableCellAlignment.Right,
            "both" => TableCellAlignment.Both,
            var other => WarnAlignment(context, other, where)
        };
    }

    private static TableCellVAlign? ReadVerticalAlignment(
        ObjectValue obj,
        BuilderContext context,
        string where)
    {
        if (!obj.Properties.TryGetValue("vAlign", out var value))
        {
            return null;
        }

        return BuiltinActions.AsString(value).ToLowerInvariant() switch
        {
            "top" => TableCellVAlign.Top,
            "center" or "middle" => TableCellVAlign.Center,
            "bottom" => TableCellVAlign.Bottom,
            var other => WarnVertical(context, other, where)
        };
    }

    private static TableBordersMode? ReadBorders(ObjectValue meta, BuilderContext context)
    {
        if (!meta.Properties.TryGetValue("borders", out var value))
        {
            return null;
        }

        return BuiltinActions.AsString(value).ToLowerInvariant() switch
        {
            "all" => TableBordersMode.All,
            "none" => TableBordersMode.None,
            "outer" => TableBordersMode.Outer,
            "grid" => TableBordersMode.Grid,
            var other => WarnBorders(context, other)
        };
    }

    private static int ReadSpan(ObjectValue? meta, string key, BuilderContext context)
    {
        if (meta is null || !meta.Properties.TryGetValue(key, out var value) || value is null)
        {
            return 1;
        }

        var raw = BuiltinActions.AsString(value);
        if (!TryParseInt(raw, out var span) || span < 1)
        {
            Warn(context, $"TABLE: неверное значение {key}: «{raw}».");
            return 1;
        }
        return span;
    }

    private static TableCellAlignment? WarnAlignment(
        BuilderContext context,
        string value,
        string where)
    {
        Warn(context,
            $"TABLE: неизвестное выравнивание {where} «{value}» (ожидается left/center/right/both).");
        return null;
    }

    private static TableCellVAlign? WarnVertical(
        BuilderContext context,
        string value,
        string where)
    {
        Warn(context,
            $"TABLE: неизвестное вертикальное выравнивание {where} «{value}» (ожидается top/center/bottom).");
        return null;
    }

    private static TableBordersMode? WarnBorders(BuilderContext context, string value)
    {
        Warn(context, $"TABLE: неизвестный режим borders «{value}» (ожидается all/none/outer/grid).");
        return null;
    }

    private static double? ReadDouble(
        ObjectValue meta,
        string key,
        BuilderContext context,
        double minimum,
        double maximum)
    {
        if (!meta.Properties.TryGetValue(key, out var value))
        {
            return null;
        }

        var raw = BuiltinActions.AsString(value).Replace(',', '.');
        if (!double.TryParse(raw, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var result)
            || result < minimum
            || result > maximum)
        {
            Warn(context,
                $"TABLE: неверное значение {key}: «{raw}» (ожидается число от {minimum} до {maximum}).");
            return null;
        }

        return result;
    }

    private static int ReadInt(
        ObjectValue meta,
        string key,
        int fallback,
        int minimum,
        BuilderContext context)
    {
        if (!meta.Properties.TryGetValue(key, out var value))
        {
            return fallback;
        }

        var raw = BuiltinActions.AsString(value);
        if (!TryParseInt(raw, out var result) || result < minimum)
        {
            Warn(context, $"TABLE: неверное значение {key}: «{raw}» (ожидается целое ≥ {minimum}).");
            return fallback;
        }

        return result;
    }

    private static IReadOnlyList<int> ReadIntArray(
        ObjectValue meta,
        string key,
        BuilderContext context)
    {
        if (!meta.Properties.TryGetValue(key, out var value))
        {
            return [];
        }

        if (value is not ArrayValue array)
        {
            context.Diagnostics.Warning(
                $"TABLE: поле {key} должно быть массивом целых чисел.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.table-break");
            return [];
        }

        var result = new List<int>();
        foreach (var item in array.Items)
        {
            var raw = BuiltinActions.AsString(item);
            if (!TryParseInt(raw, out var number) || number <= 0)
            {
                context.Diagnostics.Warning(
                    $"TABLE: {key}: «{raw}» — ожидается положительное целое.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.table-break");
                continue;
            }

            result.Add(number);
        }

        return result;
    }

    private static IReadOnlyList<int> BuildBreakPositions(
        int splitAfter,
        IReadOnlyList<int> requested,
        int dataRowCount,
        BuilderContext context)
    {
        var result = new List<int>();
        if (requested.Count > 0)
        {
            if (splitAfter > 0)
            {
                context.Diagnostics.Warning(
                    "TABLE: splitAfter игнорируется, задан breakAfterRows.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.table-break");
            }

            foreach (var position in requested)
            {
                if (position <= 0 || position >= dataRowCount)
                {
                    context.Diagnostics.Warning(
                        $"TABLE: breakAfterRows: {position} вне диапазона "
                        + $"1..{Math.Max(0, dataRowCount - 1)}; пропущено.",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.table-break");
                    continue;
                }

                result.Add(position);
            }
        }
        else if (splitAfter > 0 && dataRowCount > splitAfter)
        {
            for (var position = splitAfter; position < dataRowCount; position += splitAfter)
            {
                result.Add(position);
            }
        }

        return result
            .Distinct()
            .OrderBy(position => position)
            .ToList();
    }

    private static bool ReadBool(
        ObjectValue meta,
        string key,
        bool fallback,
        BuilderContext context)
    {
        if (!meta.Properties.TryGetValue(key, out var value))
        {
            return fallback;
        }

        var raw = BuiltinActions.AsString(value).Trim().ToLowerInvariant();
        if (raw is "true" or "1" or "on" or "yes") return true;
        if (raw is "false" or "0" or "off" or "no") return false;

        Warn(context, $"TABLE: «{key}» ожидает true/false.");
        return fallback;
    }

    private static string ReadString(
        ObjectValue? meta,
        string key,
        string fallback,
        BuilderContext context)
    {
        if (meta is null || !meta.Properties.TryGetValue(key, out var value))
        {
            return fallback;
        }

        var raw = BuiltinActions.AsString(value);
        return string.IsNullOrWhiteSpace(raw) ? fallback : raw;
    }

    /// <summary>
    /// Преобразует веса колонок в проценты с точной суммой 100.
    /// Не заданный вес равен 1; веса [1, 3, 2] дают 17%, 50%, 33%.
    /// </summary>
    private static List<int> NormalizeWidths(int?[] weights)
    {
        if (weights.Length == 0)
        {
            return [];
        }

        var effective = weights.Select(w => w is > 0 ? w.Value : 1).ToArray();
        var total = effective.Sum();
        var exact = effective.Select(w => (double)w * 100 / total).ToArray();

        // Положительный вес не должен превратиться в колонку нулевой ширины.
        var result = exact.Select(value => Math.Max(1, (int)Math.Floor(value))).ToList();
        var remainder = 100 - result.Sum();

        var indices = Enumerable.Range(0, result.Count);
        if (remainder > 0)
        {
            // Остаток от округления отдаём колонкам с наибольшей дробной частью.
            foreach (var index in indices
                         .OrderByDescending(i => exact[i] - Math.Floor(exact[i]))
                         .ThenBy(i => i)
                         .Take(remainder))
            {
                result[index]++;
            }
        }
        else if (remainder < 0)
        {
            // Минимум 1% на колонку мог переполнить 100% — отнимаем у самых широких.
            foreach (var index in indices
                         .OrderByDescending(i => result[i])
                         .ThenBy(i => i)
                         .Take(-remainder))
            {
                result[index]--;
            }
        }

        return result;
    }

    private static bool TryParseInt(string raw, out int value) =>
        int.TryParse(raw, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out value);

    private static bool TryGetArray(
        ObjectValue obj,
        string key,
        BuilderContext context,
        out ArrayValue array)
    {
        if (obj.Properties.TryGetValue(key, out var value) && value is ArrayValue result)
        {
            array = result;
            return true;
        }

        Warn(context, $"TABLE: поле «{key}» должно быть массивом.");
        array = new ArrayValue([]);
        return false;
    }

    private static void Warn(BuilderContext context, string message) =>
        context.Diagnostics.Warning(message, context.CurrentPosition, null, context.CurrentLength, "docsrc.table");
}
