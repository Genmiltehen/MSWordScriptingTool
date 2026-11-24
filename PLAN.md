# План: конвертер Markdown → DOCX (C#)

## Статус
- Этап 1 — реализация (активный).
- Этап 2 — отложен.

## Финальные решения
- Язык/рантайм: **C#, `net10.0`** (установлены SDK 11.0.100 и runtime 10.0.15/11.0.0).
- Парсер: **Markdig 1.6.0** (`Markdown.Convert`, `RendererBase`, `MarkdownObjectRenderer<TRenderer,TObject>`).
- DOCX: **DocumentFormat.OpenXml 3.5.1** (Microsoft, MIT, strongly typed).
- Конфиг: `mapping.json` + `System.Text.Json` (source-generated context).
- CLI: **System.CommandLine 3.0.0** (вместо ручного парсера аргументов).
- Качество кода: `EnforceCodeStyleInBuild` + `AnalysisLevel=latest`, правила в `.editorconfig`; сборка проходит без IDE-варнингов, автоисправления — `dotnet format Md2Docx.slnx`. IDE0058 отключён сознательно: `_ =` в цепочках методов ухудшает читаемость.
- HTML-промежуточный слой (HtmlToOpenXml) **не используется**.
- Word/COM не используется; стиль таблицы создаётся программно в XML.
- Препроцессор работает «как clang»: входной файл с директивами → DOCX; флаг `-E` → обработанный Markdown в stdout.

## Структура проекта
```
D:\!!GSTU\!tools\word_converter_tool\
  PLAN.md                       # этот файл
  mapping.json
  src/Md2Docx/
    Md2Docx.csproj
    Program.cs                    # CLI-парсер и точки входа
    Config/MappingConfig.cs       # record-классы + JsonSerializerContext
    Preprocessor/
      IDirectiveHandler.cs
      DirectiveAttribute.cs       # [Directive("H1")]
      DirectiveInvocation.cs      # разбор @Name(...)
      DirectiveRegistry.cs        # builtins + DLL из mapping.json через Reflection
      BuiltinDirectives.cs        # @H1/@H2/@H3, @Parse_code, @image
      Preprocessor.cs             # сканер и замена директив
    Renderer/
      DocxRenderer.cs             # : RendererBase, ObjectRenderers, состояние run-форматирования
      TemplateLoader.cs           # копирование шаблона, очистка body (оставить sectPr)
      StyleResolver.cs            # имя стиля → StyleId из styles.xml
      Renderers/
        HeadingRenderer.cs
        ParagraphRenderer.cs
        CodeBlockRenderer.cs
        TableRenderer.cs
        ListRenderer.cs
        InlineRenderers.cs        # Literal/Emphasis/CodeInline/Link/Image/LineBreak
  tests/
    sample.src
```

## Источник истины по стилям (`word_styles.docx`)
- `О. Глава` (styleId `a`) — `#`
- `О. Подглава` (styleId `aa`) — `##`
- `Обычный Текст` (styleId `af0`) — `###`, абзацы, списки
- `Код` (styleId `af6`) — код
- `HTML Code` — инлайн-код (символьный стиль)
- `Hyperlink` (styleId `a8`) — ссылки
- `Рисунок` (styleId `ae`) — подпись изображения
- `О. Таблица` (styleId `af9`) — таблицы на этапе 1; на этапе 2 — новый `ГОСТ Таблица`

## Этап 1 — что реализовать
1. Проект и CLI:
   - `md2docx <input.src> [<output.docx>]`
   - `md2docx -E <input.src> [-o out.md]`
   - флаги `-c/--config`, `-t/--template`
2. `mapping.json` со всеми именами стилей, путями к шаблону, списком модулей директив, правилами `###` и префиксом списка `– `.
3. Preprocessor:
   - реестр с атрибутом `[Directive("NAME")]` и интерфейсом `IDirectiveHandler`;
   - загрузка внешних сборок из `preprocessor.modules` (пути относительно конфига) через `Assembly.LoadFrom` + Reflection;
   - `@H1(text)` → `# {X} {TEXT}` (uppercase), `@H2(text)` → `## {X}.{Y} Text`, `@H3(text)` → `### {X}.{Y}.{Z} Text`;
   - счётчики сбрасываются по иерархии;
   - `@Parse_code("f.code")` и `@Parse_code(["a.code","b.code"])` → fenced code blocks, язык по расширению, пути относительно входного файла;
   - `@Parse_code(f, "Содержание файла f.code")` — необязательная подпись над кодом;
   - `@image(src, "Название")` → `![Название](src)` + подпись `Рисунок X.Y – Название`; счётчик рисунков в пределах раздела.
   - Пост-обработка Markdown: `MarkdownSpacingProcessor` (H1/H2 — `2*\n` после, H2 и рисунок — ещё и перед; H3 — только `1*\n`), `ForeignTextProcessor` (курсив латиницы, кроме кода и ссылок; включается `preprocessor.italicizeForeignText`), `NonBreakingSpaceProcessor` (тире `–` с NBSP `U+00A0`, кроме начала строки; префикс списка тоже `–\u00A0`).
4. Renderer:
   - открыть копию шаблона, удалить содержимое `Body`, сохранить `sectPr`, styles/numbering/theme/headers/footers;
   - `StyleResolver`: явная ошибка при отсутствии стиля;
   - узлы Markdig → OOXML: headings, paragraph, fenced/inline code, pipe tables, списки с префиксом `– `, ссылки как `Hyperlink`, изображения как `ImagePart` + `Drawing`;
   - `###`: префикс-номер отдельным `Run` (bold+italic), остаток обычным текстом — уже на этапе 1, это дешёво;
   - ячейки таблицы явно обнуляют `Indentation` (стиль `Обычный Текст` даёт отступ 1,25 см, в таблице он не нужен).
5. Тесты/проверка:
   - `tests/sample.src` с примерами всех директив;
   - `dotnet build` без ошибок;
   - `dotnet run -- -E tests/sample.src` даёт корректный Markdown;
   - сгенерированный `.docx` проверять через `OpenXmlValidator` и распаковкой (`pStyle`, `rPr`, `tblStyle`);
   - исходный `word_styles.docx` не изменяется.

## Этап 2 — отложен
- Новый стиль `ГОСТ Таблица` в XML: границы слева/справа/снизу, линия под шапкой, жирная центрированная шапка, высота строки ≥ 8 мм, `TableHeader` для повтора при переносе; caption `Таблица X.Y – ...`.
- Нормализация `О. Глава`: убрать автонумерацию `numId=27`, отступ 1,25 см, разрыв страницы перед каждым разделом кроме первого.
- Улучшение размеров изображений (parsing PNG/JPEG/GIF) и дополнительные директивы через модули.

## Команды
```powershell
dotnet build Md2Docx.slnx
dotnet format Md2Docx.slnx
dotnet run --project src/Md2Docx -- -E tests/sample.src
dotnet run --project src/Md2Docx -- tests/sample.src out.docx
```

## Подводные камни
- В шаблоне стиль `О. Глава` имеет автонумерацию `numId=27`; номера приходят из препроцессора, поэтому на этапе 2 её нужно убрать, иначе номера дублируются.
- `word_styles.docx` — не пустой шаблон, а заполненный документ (157 элементов body); тело обязательно чистить.
- Текст в `w:t` с ведущими/ведомыми пробелами требует `Space = SpaceProcessingModeValues.Preserve`.
- При поиске стиля использовать `Style.Name.Val` (отображаемое имя), а не только `StyleId`.
