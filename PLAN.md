# План: конвертер Markdown → DOCX (C#)

## Статус
- Этап 1 — реализация (активный).
- Этап 2 — отложен.

## Финальные решения
- Язык/рантайм: **C#, `net10.0`** (установлены SDK 11.0.100 и runtime 10.0.15/11.0.0).
- Входной формат с директивами: **`.docsrc`** (прежнее имя `.src` упразднено); обычный `.md` принимается наравне с ним.
- Парсер: **Markdig 1.6.0** — только как адаптер «Markdown → IR» на этапе парсинга, не как рендерер.
- Пайплайн с чётким разделением этапов: **Lexer → Parser → Evaluator → Formatter → Renderer**, общее IR `DocBlock`.
- DOCX: **DocumentFormat.OpenXml 3.5.1** (Microsoft, MIT, strongly typed).
- Конфиг: `mapping.json` + `System.Text.Json` (source-generated context).
- CLI: **System.CommandLine 3.0.0** (вместо ручного парсера аргументов).
- Качество кода: `EnforceCodeStyleInBuild` + `AnalysisLevel=latest`, правила в `.editorconfig`; сборка проходит без IDE-варнингов, автоисправления — `dotnet format Md2Docx.slnx`. IDE0058 отключён сознательно: `_ =` в цепочках методов ухудшает читаемость.
- HTML-промежуточный слой (HtmlToOpenXml) **не используется**.
- Word/COM не используется; стиль таблицы создаётся программно в XML.
- Препроцессор работает «как clang»: входной файл с директивами → DOCX; флаг `-E` → обработанный Markdown в stdout (сериализуется из того же IR).

## Архитектура пайплайна
```
  .docsrc                         .md
     │                             │
     ▼                             │
  Lexer: символы → Token[]         │
  (AT, IDENTIFIER, ARGUMENT,       │
   TEXT, NEWLINE, EOF)             │
     ▼                             │
  Parser: Token[] → SyntaxNode[]   │
  (DirectiveSyntax / MarkdownSyntax)│
     ▼                             │
  Evaluator: вызывает обработчики  │
  директив, разворачивает их вывод │
  через Markdig-адаптер            │
     └──────────────┬──────────────┘
                    ▼
             DocBlock[] (общее IR)
                    ▼
             GostFormatter
          (курсив латиницы, NBSP,
           знаки списка, отступы)
           ┌────────┴─────────┐
           ▼                  ▼
   MarkdownSerializer    DocxRenderer
        (-E)                (DOCX)
```

- **Lexer** (`Pipeline/Lexing/DocSourceLexer.cs`) — единственный этап, который смотрит на символы `@(...)`; выдаёт токены с позицией (строка/столбец).
- **Parser** (`Pipeline/Parsing/DocSourceParser.cs`) — собирает TEXT/NEWLINE обратно в Markdown-фрагменты, а AT/IDENTIFIER/ARGUMENT — в `DirectiveSyntax(name, args, line)`.
- **Markdig-адаптер** (`Pipeline/Parsing/MarkdigSourceParser.cs`) — единственное место, где используется Markdig; превращает Markdown в те же `DocBlock`.
- **Evaluator** (`Pipeline/Evaluation/Evaluator.cs`) — по реестру вызывает `IDirectiveHandler`, результат разворачивает рекурсивно; счётчики живут в `PreprocessorContext`.
- **Formatter** (`Pipeline/Formatting/GostFormatter.cs`) — работает с IR-деревом, а не с регулярками по строкам: латиница → курсивный `StyleInline`, тире `–` → `U+00A0` вокруг, списки → `;`/`.`, расстановка `BlankBlock`.
- **Renderer** (`Renderer/DocxRenderer.cs`) — пишет OOXML по `DocBlock[]`, не зная о Markdig.
- `-E` (`Pipeline/Serialization/MarkdownSerializer.cs`) — обратная сериализация того же графа; `BlankBlock` превращается в пустую строку.

## Структура проекта
```
D:\!!GSTU\!tools\word_converter_tool\
  PLAN.md                       # этот файл
  mapping.json
  src/Md2Docx/
    Md2Docx.csproj
    Program.cs                    # CLI на System.CommandLine, вызов пайплайна
    Config/MappingConfig.cs       # record-классы + JsonSerializerContext
    Pipeline/
      Tokens/Token.cs             # TokenKind, Token
      Lexing/DocSourceLexer.cs
      Parsing/SyntaxNode.cs
      Parsing/DocSourceParser.cs
      Parsing/MarkdigSourceParser.cs
      Model/DocBlock.cs           # Heading/Paragraph/Code/Image/List/Table/Blank
      Model/InlineNode.cs         # Text/Style/Code/Link/Image/LineBreak
      Evaluation/Evaluator.cs
      Formatting/GostFormatter.cs
      Serialization/MarkdownSerializer.cs
      PipelineRunner.cs           # последовательный вызов всех этапов
    Preprocessor/                 # контракт директив (без старого сканера)
      IDirectiveHandler.cs
      DirectiveAttribute.cs       # [Directive("H1")]
      DirectiveInvocation.cs
      DirectiveRegistry.cs        # builtins + DLL из mapping.json через Reflection
      BuiltinDirectives.cs        # @H1/@H2/@H3, @Parse_code, @image
      PreprocessorContext.cs      # счётчики глав/разделов/рисунков
    Renderer/
      DocxRenderer.cs             # DocBlock[] → OOXML
      TemplateLoader.cs           # копирование шаблона, очистка body (оставить sectPr)
      StyleResolver.cs            # имя стиля → StyleId из styles.xml
      Renderers/ImageWriter.cs    # Drawing + ImagePart
      Renderers/ImageSize.cs      # размеры PNG/JPEG/GIF
  tests/
    sample.docsrc                 # примеры всех директив
    sample.code
    logo.png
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
   - `md2docx <input.docsrc|input.md> [<output.docx>]`
   - `md2docx -E <input.docsrc> [-o out.md]`
   - флаги `-c/--config`, `-t/--template`
2. `mapping.json` со всеми именами стилей, путями к шаблону, списком модулей директив, правилами `###` и префиксом списка `–\u00A0`.
3. Preprocessor / пайплайн:
   - реестр с атрибутом `[Directive("NAME")]` и интерфейсом `IDirectiveHandler`;
   - загрузка внешних сборок из `preprocessor.modules` (пути относительно конфига) через `Assembly.LoadFrom` + Reflection;
   - `@H1(text)` → `# {X} {TEXT}` (uppercase), `@H2(text)` → `## {X}.{Y} Text`, `@H3(text)` → `### {X}.{Y}.{Z} Text`;
   - счётчики сбрасываются по иерархии;
   - `@Parse_code("f.code")` и `@Parse_code(["a.code","b.code"])` → fenced code blocks, язык по расширению, пути относительно входного файла;
   - `@Parse_code(f, "Содержание файла f.code")` — необязательная подпись над кодом;
   - `@image(src, "Название")` → `![Название](src)` + подпись `Рисунок X.Y – Название`; счётчик рисунков в пределах раздела.
   - GOST-правки применяются в `GostFormatter` к `DocBlock`: H1 — пустая строка после, H2 — до и после, H3 — без пустых строк, рисунок и подпись — со всех сторон; латиница → курсив (кроме кода), `–` → NBSP, списки → `;`/`.`.
4. Renderer:
   - открыть копию шаблона, удалить содержимое `Body`, сохранить `sectPr`, styles/numbering/theme/headers/footers;
   - `StyleResolver`: явная ошибка при отсутствии стиля;
   - `DocBlock` → OOXML: headings, paragraph, code, image (`ImagePart` + `Drawing`), таблицы, списки с префиксом `–\u00A0`, ссылки как `Hyperlink`;
   - `###`: префикс-номер отдельным `Run` (bold+italic), остаток обычным текстом;
   - ячейки таблицы обнуляют `Indentation`, сама таблица — `tblInd w=0 type=dxa` (иначе наследуется отступ 1,25 см).
5. Тесты/проверка:
   - `tests/sample.docsrc` с примерами всех директив;
   - обычный `.md` проверяется через тот же пайплайн без директив;
   - `dotnet build` без ошибок;
   - `dotnet run -- -E tests/sample.docsrc` даёт корректный Markdown;
   - сгенерированный `.docx` проверять через `OpenXmlValidator` и распаковкой (`pStyle`, `rPr`, `tblStyle`, `tblInd`);
   - исходный `word_styles.docx` не изменяется.

## Этап 2 — отложен
- Новый стиль `ГОСТ Таблица` в XML: границы слева/справа/снизу, линия под шапкой, жирная центрированная шапка, высота строки ≥ 8 мм, `TableHeader` для повтора при переносе; caption `Таблица X.Y – ...`.
- Нормализация `О. Глава`: убрать автонумерацию `numId=27`, отступ 1,25 см, разрыв страницы перед каждым разделом кроме первого.
- Дополнительные директивы через модули и точные размеры изображений.

## Команды
```powershell
dotnet build Md2Docx.slnx
dotnet format Md2Docx.slnx
dotnet run --project src/Md2Docx -- -E tests/sample.docsrc
dotnet run --project src/Md2Docx -- tests/sample.docsrc out.docx
```

## Подводные камни
- В шаблоне стиль `О. Глава` имеет автонумерацию `numId=27`; номера приходят из препроцессора, поэтому на этапе 2 её нужно убрать, иначе номера дублируются.
- `word_styles.docx` — не пустой шаблон, а заполненный документ (157 элементов body); тело обязательно чистить.
- Текст в `w:t` с ведущими/ведомыми пробелами требует `Space = SpaceProcessingModeValues.Preserve`.
- При поиске стиля использовать `Style.Name.Val` (отображаемое имя), а не только `StyleId`.
- `TableIndentation.Width` — `Int32Value`, а не строка; тип единиц — `TableWidthUnitValues.Dxa`.
- `SpaceProcessingModeValues` находится в пространстве `DocumentFormat.OpenXml`, не в `DocumentFormat.OpenXml.Wordprocessing`.
