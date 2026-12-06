using Md2Docx.Evaluation;
using Md2Docx.Language;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    // Устаревшая форма без caption сохранена для совместимости.
    [Directive("UL", /*lang=json*/ """["string|array", "..."]""")]
    public static void Ul(BuilderContext context, DataValue argument) => context.Document.Add(ListModelBuilder.Build(null, argument, context));

    [Directive("UL", /*lang=json*/ """{"caption": "string", "data": ["string|array", "..."]}""")]
    public static void UlCaptioned(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "UL ожидает объект {\"caption\": \"string\", \"data\": [...]}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.ul-argument");
            return;
        }

        var caption = obj.Properties.TryGetValue("caption", out var c) ? c : null;
        var data = obj.Properties.TryGetValue("data", out var d) ? d : new ArrayValue([]);
        context.Document.Add(ListModelBuilder.Build(caption, data, context));
    }

    [Directive("OL", /*lang=json*/ """["string|array", "..."]""")]
    public static void Ol(BuilderContext context, DataValue argument) =>
        context.Document.Add(ListModelBuilder.BuildOrdered(null, argument, context));

    [Directive("OL", /*lang=json*/ """{"caption": "string", "data": ["string|array", "..."]}""")]
    public static void OlCaptioned(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "OL ожидает объект {\"caption\": \"string\", \"data\": [...]}.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.ol-argument");
            return;
        }

        var caption = obj.Properties.TryGetValue("caption", out var c) ? c : null;
        var data = obj.Properties.TryGetValue("data", out var d) ? d : new ArrayValue([]);
        context.Document.Add(ListModelBuilder.BuildOrdered(caption, data, context));
    }

    [Directive("FIGURE", "\"path\"")]
    [Directive("FIGURE", /*lang=json*/ """
        {
          "path": "path",
          "caption?": "string",
          "id?": "string",
          "name?": "string",
          "width?": "string",
          "rotate?": "int",
          "rotation?": "int",
          "legend?": "string",
          "number?": "string",
          "keepNext?": "bool",
          "newPage?": "bool",
          "pageBreak?": "bool",
          "blank?": "bool"
        }
        """)]
    public static void Figure(BuilderContext context, DataValue argument)
    {
        var obj = argument as ObjectValue;
        var path = argument is StringValue pathValue
            ? TextInterpolator.Expand(pathValue.Value, context)
            : obj is not null
                ? TextInterpolator.Expand(
                    ReadStringOption(obj, "path", string.Empty, context),
                    context)
                : null;

        if (string.IsNullOrWhiteSpace(path))
        {
            context.Diagnostics.Warning(
                "FIGURE ожидает непустой путь к изображению.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.figure-path");
            return;
        }

        var full = context.ResolvePath(path);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning(
                $"Изображение не найдено: {full}",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.figure-not-found");
            return;
        }

        var caption = ReadStringOption(obj, "caption", string.Empty, context);
        caption = string.IsNullOrWhiteSpace(caption)
            ? null
            : TextInterpolator.Expand(caption, context);

        var name = ReadStringOption(obj, "id", string.Empty, context);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = ReadStringOption(obj, "name", string.Empty, context);
        }

        var numberEnabled = true;
        if (obj?.Properties.TryGetValue("number", out var numberValue) == true)
        {
            var raw = BuiltinActions.AsString(numberValue).Trim().ToLowerInvariant();
            numberEnabled = raw is not ("none" or "false" or "0" or "off" or "no");
        }

        string? number = null;
        if (numberEnabled && caption is not null)
        {
            number = context.NewReferenceId("image", string.IsNullOrWhiteSpace(name) ? null : name);
        }

        double? width = null;
        if (obj?.Properties.TryGetValue("width", out var widthValue) == true)
        {
            var raw = BuiltinActions.AsString(widthValue).Replace(',', '.');
            if (double.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var cm)
                && cm > 0)
            {
                width = cm;
            }
            else
            {
                context.Diagnostics.Warning(
                    $"FIGURE: неверная ширина «{raw}» (ожидается сантиметры).",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.figure-width");
            }
        }

        var rotation = 0;
        if (obj?.Properties.TryGetValue("rotate", out var rotateValue) == true
            || obj?.Properties.TryGetValue("rotation", out rotateValue) == true)
        {
            var raw = BuiltinActions.AsString(rotateValue);
            if (int.TryParse(raw, out var degrees))
            {
                rotation = degrees;
            }
            else
            {
                context.Diagnostics.Warning(
                    $"FIGURE: неверный угол поворота «{raw}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.figure-rotation");
            }
        }

        var legend = ReadStringOption(obj, "legend", string.Empty, context);
        legend = string.IsNullOrWhiteSpace(legend)
            ? null
            : TextInterpolator.Expand(legend, context);

        var keepNext = ReadBoolOption(obj, "keepNext", true, context);
        var newPage = ReadBoolOption(obj, "newPage", false, context);
        var blank = ReadBoolOption(obj, "blank", true, context);
        if (obj?.Properties.TryGetValue("pageBreak", out var pageBreakValue) == true)
        {
            newPage = ReadBoolOption(
                new ObjectValue(new Dictionary<string, DataValue> { ["pageBreak"] = pageBreakValue }),
                "pageBreak",
                newPage,
                context);
        }

        if (obj is not null)
        {
            foreach (var key in obj.Properties.Keys)
            {
                if (key is not ("path" or "caption" or "id" or "name" or "number"
                    or "width" or "rotate" or "rotation" or "legend" or "keepNext"
                    or "newPage" or "pageBreak" or "blank"))
                {
                    context.Diagnostics.Warning(
                        $"FIGURE: неизвестное поле «{key}».",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.figure-field");
                }
            }
        }

        var figureOptions = new FigureOptions(
            width, rotation, legend, keepNext, newPage, numberEnabled, blank);
        var imageOptions = figureOptions with { Blank = false, Legend = null };

        if (blank)
        {
            if (!newPage
                && context.Document.Blocks.Count > 0
                && context.Document.Blocks[^1] is not (PageBreakBlock or SectionBreakBlock or BlankBlock))
            {
                AddBlank(context);
            }

            context.Document.Add(new FigureBlock(full, null, null, imageOptions));
            AddBlank(context);
        }
        else
        {
            context.Document.Add(new FigureBlock(full, null, null, imageOptions));
        }

        if (caption is not null)
        {
            var captionText = number is null
                ? caption
                : $"Рисунок {number} – {caption}";
            context.Document.Add(new ParagraphBlock(
                [new TextRun(captionText)],
                "imageCaption"));
        }

        if (legend is not null)
        {
            context.Document.Add(new ParagraphBlock(
                [new TextRun(legend)],
                "figureLegend"));
        }

        if (blank)
        {
            AddBlank(context);
        }
    }

    [Directive("IMAGE", "\"path\"")]
    [Directive("IMAGE", /*lang=json*/ """{"path": "path"}""")]
    public static void Image(BuilderContext context, DataValue argument)
    {
        var path = PathFrom(argument, context);
        if (string.IsNullOrEmpty(path)) return;

        var full = context.ResolvePath(path);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning($"Изображение не найдено: {full}", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.Document.Add(new ImageBlock(full));
    }

    [Directive("LISTING", "\"path\"")]
    [Directive("LISTING", /*lang=json*/ """
        {
          "path": "path",
          "caption?": "string",
          "font?": "string",
          "numbers?": "bool",
          "lines?": "string",
          "encoding?": "string",
          "stripEmpty?": "bool",
          "columns?": "int",
          "replace_tab?": "int"
        }
        """)]
    public static void Listing(BuilderContext context, DataValue argument)
    {
        var path = PathFrom(argument, context);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var full = context.ResolvePath(path);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning(
                $"Файл листинга не найден: {full}",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.listing-not-found");
            return;
        }

        var obj = argument as ObjectValue;
        var encodingName = ReadStringOption(obj, "encoding", string.Empty, context);
        string text;
        if (string.IsNullOrWhiteSpace(encodingName))
        {
            text = context.ReadFileText(full);
        }
        else
        {
            try
            {
                var encoding = System.Text.Encoding.GetEncoding(encodingName);
                text = File.ReadAllText(full, encoding);
            }
            catch (ArgumentException)
            {
                context.Diagnostics.Warning(
                    $"LISTING: неизвестная кодировка «{encodingName}», используется UTF-8.",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.listing-encoding");
                text = context.ReadFileText(full);
            }
        }

        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n').ToList();

        // Последняя пустая строка после финального перевода строки не является строкой кода.
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        var stripEmpty = ReadBoolOption(obj, "stripEmpty", false, context);
        if (stripEmpty)
        {
            lines = [.. lines.Where(line => line.Trim().Length > 0)];
        }

        var replaceTab = ReadIntOption(obj, "replace_tab", 0, context);
        if (replaceTab > 0)
        {
            var spaces = new string(' ', replaceTab);
            lines = [.. lines.Select(line => line.Replace("\t", spaces))];
        }

        if (obj?.Properties.TryGetValue("lines", out var rangeValue) == true)
        {
            lines = ApplyLineRange(lines, BuiltinActions.AsString(rangeValue), context);
        }

        var numbers = ReadBoolOption(obj, "numbers", false, context);
        var columns = ReadIntOption(obj, "columns", 1, context);
        if (columns is not (1 or 2))
        {
            context.Diagnostics.Warning(
                $"LISTING: columns={columns} не поддерживается, используется 1.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.listing-columns");
            columns = 1;
        }

        var font = ReadStringOption(obj, "font", "8", context).Trim();
        string? fontFamily = null;
        string styleKey;
        switch (font)
        {
            case "10" or "11":
                // 11 — устаревший псевдоним 10.
                styleKey = "codeBlock11";
                break;
            case "12":
                styleKey = "codeBlock12";
                break;
            case "8" or "":
                styleKey = "codeBlock";
                break;
            default:
                if (int.TryParse(font, out _))
                {
                    context.Diagnostics.Warning(
                        $"LISTING: неизвестный размер шрифта «{font}»; используется 8.",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.listing-font");
                    styleKey = "codeBlock";
                }
                else
                {
                    // Не число — это имя семейства шрифта; размер остаётся 8.
                    styleKey = "codeBlock";
                    fontFamily = font;
                }
                break;
        }

        if (obj?.Properties.TryGetValue("caption", out var captionValue) == true)
        {
            var caption = TextInterpolator.Expand(BuiltinActions.AsString(captionValue), context);
            if (!string.IsNullOrWhiteSpace(caption))
            {
                context.Document.Add(new ParagraphBlock(
                    BuiltinActions.CreateRuns(context, caption),
                    "listingCaption"));
            }
        }

        context.Document.Add(new CodeBlock(
            string.Join("\n", lines),
            styleKey,
            new CodeOptions(numbers, columns, fontFamily)));
    }

    [Directive("CODE", "\"path\"")]
    public static void Code(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("CODE ожидает путь (строку).", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        var full = context.ResolvePath(TextInterpolator.Expand(path.Value, context));
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning($"Файл кода не найден: {full}", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.Document.Add(new CodeBlock(context.ReadFileText(full)));
    }

    /// <summary>
    /// @TABLE{"header": [...], "rows": [[...], ...], "meta": {"style": "table"}}
    /// header: строка или объект {"text": "...", "width": "вес"}.
    /// Ячейка — строка или объект {"text": "...", "meta": {"colSpan": "2", ...}}.
    /// </summary>
    // header/rows item — string|object: объединение строки и вложенного
    // объекта нельзя выразить одним значением сигнатуры.
    [Directive("TABLE", /*lang=json*/ """
        {
          "header": ["string|object", "..."],
          "rows": [["string|object", "..."], "..."],
          "meta?": {
            "style?": "string",
            "align?": "string",
            "vAlign?": "string",
            "width?": "string",
            "borders?": "string",
            "rowHeight?": "string",
            "columnNumbers?": "string",
            "cantSplit?": "string",
            "splitAfter?": "int",
            "breakAfterRows?": ["int", "..."],
            "caption?": "string",
            "name?": "string"
          },
          "caption?": "string",
          "name?": "string"
        }
        """)]
    public static void Table(BuilderContext context, DataValue argument) =>
        AddTableBlock(context, TableModelBuilder.Build(argument, context));

    /// <summary>
    /// Сложная шапка: item-caption (первая колонка, rowSpan=2),
    /// parameter-caption (общая шапка параметров, colSpan=N)
    /// и parameters (N подколонок второй строки шапки).
    /// </summary>
    [Directive("COMPLEX_TABLE", /*lang=json*/ """
        {
          "header": {
            "item-caption": {
              "text": "string",
              "width?": "string",
              "align?": "string",
              "vAlign?": "string",
              "meta?": "object"
            },
            "parameter-caption": "string",
            "parameters": [
              {
                "text": "string",
                "width?": "string",
                "align?": "string",
                "vAlign?": "string",
                "meta?": "object"
              },
              "..."
            ]
          },
          "rows": [["string|object", "..."], "..."],
          "meta?": {
            "style?": "string",
            "align?": "string",
            "vAlign?": "string",
            "width?": "string",
            "borders?": "string",
            "rowHeight?": "string",
            "columnNumbers?": "string",
            "cantSplit?": "string",
            "splitAfter?": "int",
            "breakAfterRows?": ["int", "..."],
            "caption?": "string",
            "name?": "string"
          },
          "caption?": "string",
          "name?": "string"
        }
        """)]
    public static void ComplexTable(BuilderContext context, DataValue argument) =>
        AddTableBlock(context, TableModelBuilder.Build(argument, context));

    private static void AddTableBlock(BuilderContext context, TableBlock? block)
    {
        if (block is null)
        {
            return;
        }

        // Пустая строка до подписи таблицы. После таблицы рендерер сам
        // добавляет пустой абзац, поэтому второй @BLANK не нужен.
        if (context.Document.Blocks.Count > 0
            && context.Document.Blocks[^1] is not (
                PageBreakBlock or SectionBreakBlock or BlankBlock or TableBlock))
        {
            AddBlank(context);
        }

        context.Document.Add(block);
    }
}
