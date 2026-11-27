using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using StringValue = Md2Docx.Language.StringValue;

namespace Md2Docx.Configuration;

/// <summary>Встроенный конфиг: директивы, стили и обработчик TEXT по умолчанию.</summary>
[DocsrcConfig]
[StyleMapping("heading1", "Heading1")]
[StyleMapping("heading2", "Heading2")]
[StyleMapping("heading3", "Heading3")]
[StyleMapping("body", "Body")]
[StyleMapping("codeBlock", "CodeBlock")]
[StyleMapping("imageCaption", "ImageCaption")]
[StyleMapping("center", "Title")]
[StyleMapping("title", "Title")]
[StyleMapping("titleBold", "TitleBold")]
[StyleMapping("titleRight", "TitleRight")]
[StyleMapping("table", "DocsrcTable")]
[StyleMapping("tableCell", "DocsrcTableCell")]
[StyleMapping("tableHeader", "DocsrcTableHeader")]
public static class DefaultConfig
{
    // Стили задаются явно через Open XML: шаблонный DOCX больше не используется.
    [StyleProvider]
    public static IEnumerable<Style> CreateStyles()
    {
        yield return new Style
        {
            Type = StyleValues.Paragraph,
            StyleId = "Normal",
            Default = true,
            CustomStyle = false
        }
        .With(
            new StyleName { Val = "Normal" },
            new StyleParagraphProperties(
                new SpacingBetweenLines
                {
                    After = "0",
                    Before = "0",
                    Line = "240",
                    LineRule = LineSpacingRuleValues.Auto
                },
                new Indentation { FirstLine = "709" },
                new Justification { Val = JustificationValues.Both }),
            new StyleRunProperties(
                new RunFonts
                {
                    Ascii = "Times New Roman",
                    HighAnsi = "Times New Roman",
                    EastAsia = "Times New Roman",
                    ComplexScript = "Times New Roman"
                },
                new FontSize { Val = "28" },
                new FontSizeComplexScript { Val = "28" }));

        yield return ParagraphStyle("Body", "Обычный Текст", "Normal");

        // Общий стиль заголовков: KeepNext/KeepLines дают квадратик в маржине,
        // Bold и остальные параметры текста наследуются от Normal.
        yield return ParagraphStyle("Heading", "О. Заголовок", "Normal")
            .With(
                new UIPriority { Val = 1 },
                new PrimaryStyle(),
                new StyleParagraphProperties(new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(new Bold()));

        // OutlineLevel включает стрелочку интерактивной структуры и оглавление.
        yield return ParagraphStyle("Heading1", "О. Глава", "Heading")
            .With(new StyleRunProperties(new Caps()));

        yield return ParagraphStyle("Heading2", "О. Подглава", "Heading");

        yield return ParagraphStyle("Heading3", "О. Пункт", "Heading");

        yield return ParagraphStyle("CodeBlock", "Код", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Left }),
                new StyleRunProperties(
                    new RunFonts
                    {
                        Ascii = "Courier New",
                        HighAnsi = "Courier New",
                        EastAsia = "Times New Roman",
                        ComplexScript = "Courier New"
                    },
                    new FontSize { Val = "20" },
                    new FontSizeComplexScript { Val = "20" }));

        yield return ParagraphStyle("ImageCaption", "Рисунок", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { FirstLine = "0", Left = "0" },
                    new Justification { Val = JustificationValues.Center }),
                new StyleRunProperties(
                    new Italic(),
                    new FontSize { Val = "28" },
                    new FontSizeComplexScript { Val = "28" }));

        // Титульный лист: центрирование без отступа первой строки.
        yield return ParagraphStyle("Title", "Титул", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Center }));

        // Композитный вариант «Центр + Полужирный» без правок .docsrc.
        yield return ParagraphStyle("TitleBold", "Титул Полужирный", "Title")
            .With(new StyleRunProperties(new Bold()));

        // Блок подписей: сдвиг вправо на 10 см (5670 twips).
        yield return ParagraphStyle("TitleRight", "Титул Подписи", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "5670", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Left }));

        // Таблица: стиль задаётся meta.style = "table", ячейки — отдельными
        // абзацными стилями без отступа первой строки (Normal даёт 1.25 см).
        yield return new Style
        {
            Type = StyleValues.Table,
            StyleId = "DocsrcTable",
            CustomStyle = true
        }
        .With(
            new StyleName { Val = "О. Таблица" },
            new StyleTableProperties(
                new TableBorders(
                    new TopBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new LeftBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new BottomBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new RightBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" },
                    new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Space = 0, Color = "000000" })));

        yield return ParagraphStyle("DocsrcTableCell", "О. Ячейка таблицы", "Normal")
            .With(
                new StyleParagraphProperties(
                    new Indentation { Left = "0", FirstLine = "0" },
                    new Justification { Val = JustificationValues.Both }));

        yield return ParagraphStyle("DocsrcTableHeader", "О. Заголовок таблицы", "DocsrcTableCell")
            .With(
                new StyleParagraphProperties(new Justification { Val = JustificationValues.Center }),
                new StyleRunProperties(new Bold()));
    }

    private static Style ParagraphStyle(string id, string name, string basedOn) =>
        new Style
        {
            Type = StyleValues.Paragraph,
            StyleId = id,
            CustomStyle = true
        }
        .With(
            new StyleName { Val = name },
            new BasedOn { Val = basedOn },
            new NextParagraphStyle { Val = "Normal" });

    private static Style With(this Style style, params OpenXmlElement[] children)
    {
        foreach (var child in children)
        {
            style.Append(child);
        }
        return style;
    }

    private static string PathFrom(DataValue value, BuilderContext context)
    {
        if (value is StringValue s) return s.Value;
        if (value is ObjectValue obj
            && obj.Properties.TryGetValue("path", out var pathValue)
            && pathValue is StringValue path) return path.Value;

        context.Diagnostics.Warning("Ожидался путь (строка или объект с полем path).", context.CurrentPosition, null, context.CurrentLength);
        return string.Empty;
    }

    [Directive("INCLUDE", "\"string\"")]
    public static void Include(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("INCLUDE ожидает путь (строку).", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.EvaluateInclude(path.Value);
    }

    [Directive("NL", "[]")]
    public static void Nl(BuilderContext context, DataValue argument)
    {
        // Переносы уже образованы разделением текста на абзацы.
    }

    // Явный конец тела макроса. Позволяет писать определения в несколько строк.
    [Directive("END", "[]")]
    public static void End(BuilderContext context, DataValue argument)
    {
        // В документ ничего не добавляет.
    }

    // Маркер склейки в теле макроса. Парсер поглощает его и переключает Inline
    // у последующих вызовов; аргумент задаёт стиль склеиваемого абзаца:
    // [] — обычный body, "caption" — стиль абзаца,
    // ["caption", "bold"] — стиль абзаца + модификаторы текста.
    // Вне определения директива только проверяет аргумент и ничего не добавляет.
    [Directive("JOIN", "[]")]
    public static void Join(BuilderContext context, DataValue argument) =>
        InlineStyleResolver.Resolve(argument, context);

    [Directive("JOIN", "\"string\"")]
    public static void JoinStyle(BuilderContext context, DataValue argument) =>
        InlineStyleResolver.Resolve(argument, context);

    [Directive("JOIN", "[\"string\", \"...\"]")]
    public static void JoinComposed(BuilderContext context, DataValue argument) =>
        InlineStyleResolver.Resolve(argument, context);

    // Обратно совместимый псевдоним старого имени.
    [Directive("CAT", "[]")]
    public static void Cat(BuilderContext context, DataValue argument) =>
        Join(context, argument);

    // Мета-директива: Evaluator перехватывает её до обычного разрешения и
    // последовательно вызывает директиву dir с каждым элементом list.
    // Без map элемент передаётся как весь аргумент вызова.
    [Directive("FOREACH", "{\"list\": \"string|array\", \"dir\": \"string\"}")]
    public static void ForEach(BuilderContext context, DataValue argument)
    {
        // Реальная работа выполняется в Evaluator.EvaluateForEach.
    }

    // С map для каждого элемента собирается объект: "#" — сам элемент,
    // "#.field" — поле элемента; "$" по-прежнему ссылается на корень #-макроса.
    [Directive("FOREACH", "{\"list\": \"string|array\", \"dir\": \"string\", \"map\": \"object\"}")]
    public static void ForEachMapped(BuilderContext context, DataValue argument)
    {
        // Реальная работа выполняется в Evaluator.EvaluateForEach.
    }

    [Directive("BLANK", "[]")]
    public static void Blank(BuilderContext context, DataValue argument) => context.Document.Add(new ParagraphBlock([]));

    // @BLANK"3" — три пустых абзаца за один вызов.
    [Directive("BLANK", "\"int\"")]
    public static void BlankRepeat(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue countValue
            || !int.TryParse(countValue.Value, out var count)
            || count < 0)
        {
            context.Diagnostics.Warning("BLANK ожидает неотрицательное целое число повторов.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        for (var i = 0; i < count; i++)
        {
            context.Document.Add(new ParagraphBlock([]));
        }
    }

    [Directive("UL", "[\"string|^\",\"...\"]")]
    public static void Ul(BuilderContext context, DataValue argument)
    {
        if (argument is not ArrayValue array)
        {
            context.Diagnostics.Warning("UL ожидает массив строк.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.Document.Add(new ListBlock([.. array.Items.Select(BuiltinActions.AsString)], context.Options.BulletPrefix));
    }

    [Directive("IMAGE", "\"string|object\"")]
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

    [Directive("CODE", "\"string\"")]
    public static void Code(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("CODE ожидает путь (строку).", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        var full = context.ResolvePath(path.Value);
        if (!context.FileExists(full))
        {
            context.Diagnostics.Warning($"Файл кода не найден: {full}", context.CurrentPosition, null, context.CurrentLength);
            return;
        }
        context.Document.Add(new CodeBlock(context.ReadFileText(full)));
    }

    [Directive("NEWPAGE", "[]")]
    public static void NewPage(BuilderContext context, DataValue argument) => context.Document.Add(new PageBreakBlock());

    [Directive("PAGE_BREAK", "[]")]
    public static void PageBreak(BuilderContext context, DataValue argument) => context.Document.Add(new PageBreakBlock());

    [Directive("H1", "\"string\"")]
    public static void H1(BuilderContext context, DataValue argument)
    {
        NewPage(context, argument);
        context.AdvanceChapter();

        var title = BuiltinActions.AsString(argument);
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue("heading1"),
            ["text"] = $"{context.GetHeadingNumber(1)} {title}"
        }));
    }

    [Directive("H2", "\"string\"")]
    public static void H2(BuilderContext context, DataValue argument)
    {
        Blank(context, argument);

        context.AdvanceSection();
        var title = BuiltinActions.AsString(argument);
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue("heading2"),
            ["text"] = $"{context.GetHeadingNumber(2)} {title}"
        }));

        Blank(context, argument);
    }

    [Directive("H3", "\"string\"")]
    public static void H3(BuilderContext context, DataValue argument)
    {
        context.AdvanceSubsection();

        var title = BuiltinActions.AsString(argument);
        var number = context.GetHeadingNumber(3);
        Text(context, new StringValue($"&BI[{number}] {title}"));
    }

    [Directive("STYLE", "{\"type\": \"string\", \"text\": \"string\"}")]
    public static void Style(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("STYLE ожидает объект { type, text }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = obj.Properties.TryGetValue("type", out var t) ? BuiltinActions.AsString(t) : "body";
        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        AddStyledText(context, type, text, false, false);
    }

    // Композитор: первый элемент — стиль абзаца, остальные — модификаторы текста.
    // @STYLE{"type": ["center", "bold"], "text": "..."} == Центр + Полужирный.
    [Directive("STYLE", "{\"type\": [\"string\", \"...\"], \"text\": \"string\"}")]
    public static void StyleComposed(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj
            || !obj.Properties.TryGetValue("type", out var typeValue)
            || typeValue is not ArrayValue types
            || types.Items.Count == 0)
        {
            context.Diagnostics.Warning(
                "STYLE с массивом ожидает {\"type\": [\"стиль\", ...], \"text\": \"...\"}.",
                context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        var style = InlineStyleResolver.Resolve(types, context) ?? new InlineTextStyle("body");

        AddStyledText(context, style.StyleKey ?? "body", text, style.Bold, style.Italic);
    }

    private static void AddStyledText(BuilderContext context, string styleKey, string text, bool bold, bool italic)
    {
        if (!context.Options.Styles.ContainsKey(styleKey))
        {
            context.Diagnostics.Warning($"Неизвестный тип стиля «{styleKey}».", context.CurrentPosition, null, context.CurrentLength);
        }

        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(context, line, bold, italic),
                styleKey));
        }
    }

    [Directive("TEXT", "\"string\"")]
    public static void Text(
        BuilderContext context,
        DataValue argument,
        bool inline = false,
        InlineTextStyle? style = null)
    {
        var text = BuiltinActions.AsString(argument).Replace("\r\n", "\n").Replace('\r', '\n');

        if (inline)
        {
            // Пробел или перенос между директивами остаётся внутри абзаца.
            // \n внутри run'а рендерится как <w:br/>, а не как новый ParagraphBlock.
            var runs = BuiltinActions.CreateRuns(context, text, style?.Bold ?? false, style?.Italic ?? false);
            var styleKey = style?.StyleKey ?? "body";

            if (context.ForceNextInlineParagraph)
            {
                context.Document.Add(new ParagraphBlock(runs, styleKey));
                context.ForceNextInlineParagraph = false;
            }
            else
            {
                context.Document.AppendInline(runs, styleKey);
            }
            return;
        }

        foreach (var line in text.Split('\n'))
        {
            context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(context, line),
                "body"));
        }
    }

    /// <summary>
    /// @TABLE{"header": [...], "rows": [[...], ...], "meta": {"style": "table"}}
    /// header: строка или объект {"text": "...", "width": "вес"}.
    /// Ячейка — строка или объект {"text": "...", "meta": {"colSpan": "2", ...}}.
    /// </summary>
    [Directive("TABLE", "{\"header\": [\"string|object\", \"...\"], \"rows\": [[\"string|object\", \"...\"], \"...\"], \"meta\": \"object\"}")]
    public static void Table(BuilderContext context, DataValue argument)
    {
        var block = TableModelBuilder.Build(argument, context);
        if (block is not null)
        {
            context.Document.Add(block);
        }
    }

    [Directive("PEEK_ID", "\"string\"")]
    public static void PeekId(BuilderContext context, DataValue argument, bool inline, InlineTextStyle? style)
    {
        var type = ReferenceType(context, argument, "PEEK_ID");
        if (type is null) return;
        Text(context, new StringValue(context.PeekReferenceId(type)), inline, style);
    }

    [Directive("NEW_ID", "\"string\"")]
    public static void NewId(BuilderContext context, DataValue argument, bool inline, InlineTextStyle? style)
    {
        var type = ReferenceType(context, argument, "NEW_ID");
        if (type is null) return;
        Text(context, new StringValue(context.NewReferenceId(type, null)), inline, style);
    }

    [Directive("NEW_ID", "{\"type\": \"string\", \"name\": \"string\"}")]
    public static void NewIdNamed(BuilderContext context, DataValue argument, bool inline, InlineTextStyle? style)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("NEW_ID ожидает объект { type, name }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "NEW_ID");
        if (type is null) return;

        var name = BuiltinActions.AsString(obj.Properties["name"]);
        Text(context, new StringValue(context.NewReferenceId(type, name)), inline, style);
    }

    [Directive("REF_ID", "{\"type\": \"string\", \"name\": \"string\"}")]
    public static void RefId(BuilderContext context, DataValue argument, bool inline, InlineTextStyle? style)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("REF_ID ожидает объект { type, name }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var type = ReferenceType(context, obj.Properties["type"], "REF_ID");
        if (type is null) return;

        var name = BuiltinActions.AsString(obj.Properties["name"]);
        var id = context.GetReferenceId(type, name);
        if (id is not null)
        {
            Text(context, new StringValue(id), inline, style);
        }
    }

    private static string? ReferenceType(BuilderContext context, DataValue value, string directive)
    {
        if (value is not StringValue stringValue || string.IsNullOrWhiteSpace(stringValue.Value))
        {
            context.Diagnostics.Warning(
                $"{directive} ожидает непустой тип ссылки.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.reference-type");
            return null;
        }
        return stringValue.Value;
    }

    // Устаревшая директива. То же самое собирается пользовательским макросом
    // (#CODE_FILE"string" + @TEXT/@CODE) и @FOREACH — см. tests/lib.docsrc.
    // Оставлена только для обратной совместимости существующих конфигов.
    [Directive("PARSE_CODE", "\"any\"")]
    public static void ParseCode(BuilderContext context, DataValue argument)
    {
        if (argument is StringValue headingOnly)
        {
            context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(context, headingOnly.Value),
                "body"));
            return;
        }

        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("PARSE_CODE ожидает объект { base?, files, heading }.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        var baseOverride = obj.Properties.TryGetValue("base", out var b)
            ? BuiltinActions.AsString(b)
            : null;
        var heading = obj.Properties.TryGetValue("heading", out var h)
            ? BuiltinActions.AsString(h)
            : string.Empty;

        if (!obj.Properties.TryGetValue("files", out var filesValue) || filesValue is not ArrayValue files)
        {
            context.Diagnostics.Warning("PARSE_CODE: поле files должно быть массивом строк.", context.CurrentPosition, null, context.CurrentLength);
            return;
        }

        using (baseOverride is not null ? context.UseBaseDirectory(baseOverride) : null)
        {
            foreach (var file in files.Items)
            {
                var name = BuiltinActions.AsString(file);
                context.Document.Add(new ParagraphBlock(
                    BuiltinActions.CreateRuns(context, heading.Replace("{0}", name)),
                    "body"));

                var full = context.ResolvePath(name);
                if (!context.FileExists(full))
                {
                    context.Diagnostics.Warning($"Файл кода не найден: {full}", context.CurrentPosition, null, context.CurrentLength);
                    continue;
                }
                context.Document.Add(new CodeBlock(context.ReadFileText(full)));
            }
        }
    }

    [TextHandler]
    public static TextRun HandleText(TextRun run, BuilderContext context)
    {
        if (context.Options.ItalicizeForeignText && run.IsForeign)
        {
            run.Italic = true;
        }
        return run;
    }
}
