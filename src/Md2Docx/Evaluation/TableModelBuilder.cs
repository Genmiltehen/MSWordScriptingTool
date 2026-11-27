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

        var styleKey = DefaultStyleKey;
        if (obj.Properties.TryGetValue("meta", out var metaValue))
        {
            if (metaValue is not ObjectValue meta)
            {
                Warn(context, "TABLE: meta должен быть объектом.");
            }
            else
            {
                foreach (var pair in meta.Properties)
                {
                    if (pair.Key != "style")
                    {
                        Warn(context, $"TABLE: неизвестное поле meta «{pair.Key}».");
                    }
                }

                if (meta.Properties.TryGetValue("style", out var styleValue))
                {
                    styleKey = BuiltinActions.AsString(styleValue);
                }
            }
        }

        var (headerTexts, weights) = ParseHeader(header, context);
        var normalizedWidths = NormalizeWidths(weights);
        var columns = headerTexts.Count;
        var rowCount = rows.Items.Count + 1;

        var grid = new TableCellBlock?[rowCount, columns];
        var taken = new bool[rowCount, columns];

        for (var c = 0; c < columns; c++)
        {
            grid[0, c] = new TableCellBlock(
                BuiltinActions.CreateRuns(context, headerTexts[c]),
                alignment: TableCellAlignment.Center,
                isHeader: true);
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
                    cell.Alignment);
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
                        isVerticalContinuation: true);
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
            tableRows.Add(new TableRowBlock(rowCells));
        }

        return new TableBlock(styleKey, normalizedWidths, tableRows);
    }

    private static (List<string> Texts, int?[] Weights) ParseHeader(ArrayValue header, BuilderContext context)
    {
        var texts = new List<string>(header.Items.Count);
        var weights = new int?[header.Items.Count];

        for (var i = 0; i < header.Items.Count; i++)
        {
            switch (header.Items[i])
            {
                case StringValue text:
                    texts.Add(text.Value);
                    break;
                case ObjectValue obj:
                    foreach (var pair in obj.Properties)
                    {
                        if (pair.Key is not ("text" or "width"))
                        {
                            Warn(context, $"TABLE: неизвестное поле header[{i}] «{pair.Key}».");
                        }
                    }

                    if (!obj.Properties.TryGetValue("text", out var textValue)
                        || textValue is not StringValue headerText)
                    {
                        Warn(context, $"TABLE: header[{i}] должен содержать строковое поле text.");
                        texts.Add(string.Empty);
                        break;
                    }

                    texts.Add(headerText.Value);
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
                    texts.Add(string.Empty);
                    break;
            }
        }

        return (texts, weights);
    }

    private static (List<TextRun> Runs, int ColumnSpan, int RowSpan, TableCellAlignment? Alignment) ParseCell(
        DataValue value,
        BuilderContext context)
    {
        if (value is StringValue text)
        {
            return (BuiltinActions.CreateRuns(context, text.Value), 1, 1, null);
        }

        if (value is not ObjectValue obj)
        {
            Warn(context, "TABLE: ячейка должна быть строкой или объектом.");
            return ([], 1, 1, null);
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

        TableCellAlignment? alignment = null;
        if (meta?.Properties.TryGetValue("align", out var alignValue) == true)
        {
            alignment = BuiltinActions.AsString(alignValue).ToLowerInvariant() switch
            {
                "left" => TableCellAlignment.Left,
                "center" => TableCellAlignment.Center,
                "right" => TableCellAlignment.Right,
                "both" => TableCellAlignment.Both,
                var other => WarnAlignment(context, other)
            };
        }

        if (meta is not null)
        {
            foreach (var pair in meta.Properties)
            {
                if (pair.Key is not ("colSpan" or "rowSpan" or "align"))
                {
                    Warn(context, $"TABLE: неизвестное поле meta ячейки «{pair.Key}».");
                }
            }
        }

        return (BuiltinActions.CreateRuns(context, cellText), columnSpan, rowSpan, alignment);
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

    private static TableCellAlignment? WarnAlignment(BuilderContext context, string value)
    {
        Warn(context, $"TABLE: неизвестное выравнивание «{value}» (ожидается left/center/right/both).");
        return null;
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
