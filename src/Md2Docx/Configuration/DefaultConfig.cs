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

        context.Diagnostics.Warning("Ожидался путь (строка или объект с полем path).", SourcePosition.Start);
        return string.Empty;
    }

    private static string NextHeadingNumber(BuilderContext context, int level)
    {
        string number;
        switch (level)
        {
            case 1:
                context.ChapterNumber++;
                context.SectionNumber = 0;
                context.SubsectionNumber = 0;
                number = $"{context.ChapterNumber}.";
                break;
            case 2:
                context.SectionNumber++;
                context.SubsectionNumber = 0;
                if (context.ChapterNumber == 0)
                {
                    context.Diagnostics.Warning(
                        "H2 выведен до H1: невозможное нумерование 0.X.",
                        SourcePosition.Start);
                }
                number = $"{context.ChapterNumber}.{context.SectionNumber}";
                break;
            default:
                context.SubsectionNumber++;
                if (context.ChapterNumber == 0 || context.SectionNumber == 0)
                {
                    context.Diagnostics.Warning(
                        "H3 выведен до H1/H2: невозможное нумерование 0.0.X.",
                        SourcePosition.Start);
                }
                number = $"{context.ChapterNumber}.{context.SectionNumber}.{context.SubsectionNumber}";
                break;
        }
        return number;
    }

    [Directive("INCLUDE", "\"string\"")]
    public static void Include(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("INCLUDE ожидает путь (строку).", SourcePosition.Start);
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
            context.Diagnostics.Warning("BLANK ожидает неотрицательное целое число повторов.", SourcePosition.Start);
            return;
        }

        for (var i = 0; i < count; i++)
        {
            context.Document.Add(new ParagraphBlock([]));
        }
    }

    [Directive("B", "\"string\"")]
    public static void Bold(BuilderContext context, DataValue argument) => context.Document.AppendInline(
            BuiltinActions.CreateRuns(context, BuiltinActions.AsString(argument), bold: true));

    [Directive("I", "\"string\"")]
    public static void Italic(BuilderContext context, DataValue argument) => context.Document.AppendInline(
            BuiltinActions.CreateRuns(context, BuiltinActions.AsString(argument), italic: true));

    [Directive("BI", "\"string\"")]
    public static void BoldItalic(BuilderContext context, DataValue argument) => context.Document.AppendInline(
            BuiltinActions.CreateRuns(context, BuiltinActions.AsString(argument), bold: true, italic: true));

    [Directive("UL", "[\"string|^\",\"...\"]")]
    public static void Ul(BuilderContext context, DataValue argument)
    {
        if (argument is not ArrayValue array)
        {
            context.Diagnostics.Warning("UL ожидает массив строк.", SourcePosition.Start);
            return;
        }
        context.Document.Add(new ListBlock(
            array.Items.Select(BuiltinActions.AsString).ToList(),
            context.Options.BulletPrefix));
    }

    [Directive("IMAGE", "\"string|object\"")]
    public static void Image(BuilderContext context, DataValue argument)
    {
        var path = PathFrom(argument, context);
        if (string.IsNullOrEmpty(path)) return;

        var full = context.ResolvePath(path);
        if (!File.Exists(full))
        {
            context.Diagnostics.Warning($"Изображение не найдено: {full}", SourcePosition.Start);
            return;
        }
        context.Document.Add(new ImageBlock(full));
    }

    [Directive("CODE", "\"string\"")]
    public static void Code(BuilderContext context, DataValue argument)
    {
        if (argument is not StringValue path)
        {
            context.Diagnostics.Warning("CODE ожидает путь (строку).", SourcePosition.Start);
            return;
        }
        var full = context.ResolvePath(path.Value);
        if (!File.Exists(full))
        {
            context.Diagnostics.Warning($"Файл кода не найден: {full}", SourcePosition.Start);
            return;
        }
        context.Document.Add(new CodeBlock(File.ReadAllText(full)));
    }

    [Directive("NEWPAGE", "[]")]
    public static void NewPage(BuilderContext context, DataValue argument) => context.Document.Add(new PageBreakBlock());

    [Directive("PAGE_BREAK", "[]")]
    public static void PageBreak(BuilderContext context, DataValue argument) => context.Document.Add(new PageBreakBlock());

    [Directive("H1", "\"string\"")]
    public static void H1(BuilderContext context, DataValue argument)
    {
        NewPage(context, argument);

        var title = BuiltinActions.AsString(argument);
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue("heading1"),
            ["text"] = $"{NextHeadingNumber(context, 1)} {title}"
        }));

        Blank(context, argument);
    }

    [Directive("H2", "\"string\"")]
    public static void H2(BuilderContext context, DataValue argument)
    {
        Blank(context, argument);

        var title = BuiltinActions.AsString(argument);
        Style(context, new ObjectValue(new Dictionary<string, DataValue>
        {
            ["type"] = new StringValue("heading2"),
            ["text"] = $"{NextHeadingNumber(context, 2)} {title}"
        }));

        Blank(context, argument);
    }

    [Directive("H3", "\"string\"")]
    public static void H3(BuilderContext context, DataValue argument)
    {
        var title = BuiltinActions.AsString(argument);

        // *1.2.3* подподглава: номер курсивом, остальное — обычный абзац, одна строка.
        var number = NextHeadingNumber(context, 3);
        var runs = BuiltinActions.CreateRuns(context, number, italic: true);
        runs.AddRange(BuiltinActions.CreateRuns(context, " " + title));
        context.Document.Add(new ParagraphBlock(runs, "body"));
    }

    [Directive("STYLE", "{\"type\": \"string\", \"text\": \"string\"}")]
    public static void Style(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning("STYLE ожидает объект { type, text }.", SourcePosition.Start);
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
                SourcePosition.Start);
            return;
        }

        var text = obj.Properties.TryGetValue("text", out var x) ? BuiltinActions.AsString(x) : string.Empty;
        var styleKey = BuiltinActions.AsString(types.Items[0]);
        var bold = false;
        var italic = false;

        for (var i = 1; i < types.Items.Count; i++)
        {
            var modifier = BuiltinActions.AsString(types.Items[i]);
            switch (modifier)
            {
                case "bold":
                case "b":
                    bold = true;
                    break;
                case "italic":
                case "i":
                    italic = true;
                    break;
                case "bi":
                    bold = true;
                    italic = true;
                    break;
                default:
                    if (context.Options.Styles.TryGetValue(modifier, out var modifierStyleId)
                        && context.Options.StyleDefinitions.TryGetValue(modifierStyleId, out var modifierStyle))
                    {
                        var runProperties = modifierStyle.GetFirstChild<StyleRunProperties>();
                        if (runProperties?.GetFirstChild<Bold>() is not null) bold = true;
                        if (runProperties?.GetFirstChild<Italic>() is not null) italic = true;
                    }
                    else
                    {
                        context.Diagnostics.Warning($"Неизвестный модификатор стиля «{modifier}».", SourcePosition.Start);
                    }
                    break;
            }
        }

        AddStyledText(context, styleKey, text, bold, italic);
    }

    private static void AddStyledText(BuilderContext context, string styleKey, string text, bool bold, bool italic)
    {
        if (!context.Options.Styles.ContainsKey(styleKey))
        {
            context.Diagnostics.Warning($"Неизвестный тип стиля «{styleKey}».", SourcePosition.Start);
        }

        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(context, line, bold, italic),
                styleKey));
        }
    }

    [Directive("TEXT", "\"string\"")]
    public static void Text(BuilderContext context, DataValue argument) => context.Document.Add(new ParagraphBlock(
            BuiltinActions.CreateRuns(context, BuiltinActions.AsString(argument)),
            "body"));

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
            context.Diagnostics.Warning("PARSE_CODE ожидает объект { base?, files, heading }.", SourcePosition.Start);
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
            context.Diagnostics.Warning("PARSE_CODE: поле files должно быть массивом строк.", SourcePosition.Start);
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
                if (!File.Exists(full))
                {
                    context.Diagnostics.Warning($"Файл кода не найден: {full}", SourcePosition.Start);
                    continue;
                }
                context.Document.Add(new CodeBlock(File.ReadAllText(full)));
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
