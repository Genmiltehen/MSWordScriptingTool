# AGENTS.md — Md2Docx.LSP

Краткий ориентир для агентов, которые будут менять LSP-сервер `.docsrc`.
Проект **не переписывает** язык заново: весь разбор/вычисление берётся из
`Md2Docx` через `DocsrcCompiler`. LSP — это только адаптер между ядром и
Language Server Protocol.

---

## 1. Что где лежит

| Файл | Ответственность |
| --- | --- |
| `Program.cs` | Точка входа. stdio JSON-RPC (`StreamJsonRpc` + `HeaderDelimitedMessageHandler`). Без BOM, camelCase, логи **только в stderr**. |
| `DocsrcLanguageServer.cs` | Все LSP-методы, состояние документа, диагностики, фичи. Один большой класс — начинать чтение здесь. |
| `DocumentStore.cs` | `TextDocumentState`, инкрементальные `didChange`, `DocsrcAnalyzer`, `UriHelpers` (нормализация file-URI). |
| `SymbolIndex.cs` | Индекс встроенных и пользовательских директив: имена, сигнатуры, определения, вызовы. Пересобирается на каждое изменение. |
| `SourceMap.cs` | `PositionMapper` (offset ↔ LSP `Position`), `JsonStringMap`, `JsonStringSourceMap`, `PlainTextSourceMap`. Критично для точных позиций внутри JSON и маркеров стиля. |
| `SignatureFormatter.cs` | Форматирование сигнатур для hover/completion + `DirectiveDescriptions` (описания директив и маркеров). |
| `ForeachSupport.cs` | Разметка аргумента `@FOREACH`: поля `list`/`dir`/`map`, вложенные строковые литералы, корни `#`/`$`, поля элементов и макроса. Не вычисляет язык — только помогает попасть в позицию. |
| `Md2Docx.Lsp.csproj` | `net10.0`, ссылка на `..\Md2Docx\Md2Docx.csproj`, пакеты `Microsoft.VisualStudio.LanguageServer.Protocol` 17.2.8, `StreamJsonRpc` 2.26.150, `Newtonsoft.Json` 13.0.4. |

VS Code-клиент: `vscode-docsrc/` (отдельный npm-проект, `vscode-languageclient`).
Упаковка/установка: `npm run update:lsp` в `vscode-docsrc`.

---

## 2. Жизненный цикл и поток данных

```
клиент → initialize(JObject) → ScanWorkspace(root) → Reindex()
       → didOpen / didChange / didClose / didChangeWatchedFiles
              → DocumentStore (актуальный текст)
              → _analysisGate (сериализация)
              → DocsrcAnalyzer.Analyze(uri, text)
                    → DocsrcCompiler.Parse()      // всегда
                    → DocsrcCompiler.Evaluate()   // только если нет ошибок парсинга
              → publishDiagnostics (+ пустой набор для открытого документа)
       → completion / hover / definition / references / symbols /
         signatureHelp / semanticTokens / codeAction / formatting
              → FindAnalysis(uri) → analysis.Parsed / analysis.Diagnostics
```

`FindAnalysis` сначала смотрит в `_analyses`, потом лениво анализирует по тексту
из `DocumentStore`. Ни один обработчик фич не должен читать файл с диска как
источник истины — источник истины это `DocumentStore`.

---

## 3. Инварианты, которые легко сломать

### URI
- VS Code шлёт `file:///d%3A/...`. `System.Uri.LocalPath` для такого URI равен
  `/d:/...`, а `Path.GetFullPath` даёт `D:\d:\...` — отсюда «удвоение тома».
- **Все** входящие URI проходят через `UriHelpers.Text()` → `Normalize()`.
  Ключи `_documents`, `_analyses` и published-URI должны быть одним и тем же
  нормализованным URI. Нарушение = старые диагностики не очищаются.
- `UriHelpers.ToPath` превращает URI в путь, `FromPath` — путь в нормализованный
  URI, `ToUri` — в `System.Uri` для DTO.

### Свежесть данных
- `_analysisGate` (`SemaphoreSlim(1,1)`) сериализует analysis+publish. Не убирать:
  параллельные `didChange` иначе публикуют старый результат последним.
- В `AnalyzeAndPublishAsync` есть проверка версии до/после `Analyze()`: если
  версия изменилась — результат выбрасывается.
- `INCLUDE`/`CODE`/`IMAGE` должны читать **in-memory** текст открытых документов.
  Это сделано через `BuilderContext.FileTextReader`, который `CreateAnalyzer()`
  подключает к `DocumentStore`. При добавлении новой директивы, читающей файлы,
  использовать `context.FileExists()` / `context.ReadFileText()`, а не `File.*`.
- После публикации диагностик обязательно публикуется пустой набор для
  открытого документа, если у него самого диагностик нет (иначе старые ошибки
  «залипают»).
- `didChangeWatchedFiles` обновляет файлы, изменённые вне редактора. Открытые
  документы пропускаются: их текст из редактора важнее диска.

### Позиции
- Все смещения — **UTF-16 code units** (как в .NET string и LSP).
- `Token.Position.Offset` + `Token.Length`; `Diagnostic.Length` — длина в тех же
  единицах. `SourcePosition.Line`/`Column` — 1-based, в LSP → 0-based.
- Для текста внутри JSON-строки использовать `JsonStringSourceMap.Build`, для
  обычного TEXT-токена — `PlainTextSourceMap.Build`. Учитывать `&&` (экранирование)
  и `@@`/`##`: они не должны сдвигать позиции маркеров.
- `Token.CharacterMap` в лексере хранит соответствие символов `Value` исходным
  смещениям — не терять его при правках лексера.

### JSON-RPC
- У всех `[JsonRpcMethod]` с параметром-объектом обязательно
  `UseSingleObjectParameterDeserialization = true`. Исключения: `Shutdown`,
  `Exit` (без параметров).
- `Initialize` принимает `JObject`, а не `InitializeParams`: клиент может прислать
  неизвестный `CodeActionKind` (например `refactor.move`), и строгая
  десериализация уронит сервер. Читать только нужные поля вручную.
- `stdout` — только кадры LSP. Любой `Console.WriteLine` ломает протокол.
  Логи через `Log()` (stderr).
- Первый байт stdout не должен быть BOM (`new UTF8Encoding(false)`).

### Quirks протокола 17.2.8
- `PublishDiagnosticParams` (единственное число), а не `PublishDiagnosticsParams`.
- Поля `Uri` в DTO — `System.Uri`, а не строка.
- `Hover`/`Definition` принимают `TextDocumentPositionParams`.
- `Version` не nullable.
- `FileEvent.FileChangeType`, а не `.Type`.

---

## 4. Язык: что важно знать

Источник истины по синтаксису — `req.md` в корне и `src/Md2Docx`. Кратко:

- Три выражения: текст → `INVOKE(TEXT, ...)`, `@ИМЯ<json>` → `INVOKE`,
  `#ИМЯ<сигнатура> ...` → `DEFINE`. `//` — комментарий. `@@`/`##` — экранирование.
- `@TEXT` и обычный текст: каждая строка = отдельный вызов/абзац. Отдельных
  whitespace-токенов и inline-склейки больше нет; значения директив вставляются
  через интерполяцию `%{@ИМЯ ...}`.
- **Интерполяция** (в `TEXT`, `STYLE.text`, ячейках `TABLE`, пунктах `UL`, `H3`):
  `%{@ИМЯ аргумент|путь}` или короткая форма `%ИМЯ аргумент%`. Внутри JSON-строк
  допускаются неэкранированные кавычки: `JsonParser` маскирует `%{...}`/`%ИМЯ...%`
  перед `System.Text.Json` и восстанавливает после. `%%{` и `%%ИМЯ...%` — литералы.
  Ядро: `Language/InterpolationScanner.cs`, `Language/InterpolationParser.cs`,
  `Evaluation/TextInterpolator.cs`. Диагностики: `docsrc.interpolation-syntax`,
  `docsrc.interpolation-unclosed`, `docsrc.interpolation-path`, `docsrc.value-unavailable`,
  `docsrc.return-outside-macro`, `docsrc.macro-no-return`.
- **`TOC` / `HS` / `PAGE_NUMBER`**: `@TOC` вставляет заголовок, пустой абзац и поле
  Word TOC с готовыми пунктами (`О. Глава`/`О. Подглава`/`О. Особое`, без H3),
  `@HS` — особый заголовок уровня главы без сдвига счётчиков, с page break до и
  blank после, `@PAGE_NUMBER{"first_page": "2", "skip_first": "2"}` — section break
  и нумерация страниц с учётом скрытых первых страниц, `@SECTION_BREAK` — разрыв раздела.
  Для TOC/страниц создаётся `settings.xml` с `updateFields=true`.
- **`INCLUDE_DOC`**: вставляет готовый `.docx` через OpenXML (тело, стили с префиксом
  `incN_` для `styleId` и `w:name`, таблицы, изображения, гиперссылки, финальная `sectPr`)
  и поддерживает `replace` с заменами через границы run'ов. Для базовых абзацных стилей без `basedOn`
  явно заполняется `w:spacing` (из `docDefaults` или `0/0/240`), иначе Word применяет
  встроенный `8pt / 1.08` и ломает пагинацию. Колонтитулы, сноски, комментарии и
  нумерация не переносятся.
- **Значения директив**: `#`-макрос возвращает `@RETURN`; встроенные `TEXT`, `STYLE`,
  `H3`, `PEEK_ID`, `NEW_ID`, `REF_ID` имеют value-обработчики (`[DirectiveValue]`).
  `%{@H3} Текст` даёт инлайн-номер подподглавы `1.1.1`, дальше идёт обычный текст.
- **Маркеры стиля** (в `TEXT`): `&B[...]`, `&I[...]`, `&U[...]`, `&S[...]`,
  комбинации (`&BI[...]`), `&&` → литеральный `&`. Незакрытая скобка →
  предупреждение `docsrc.unclosed-style-marker` + quick fix. Парсер:
  `src/Md2Docx/Evaluation/StyledText.cs` (`StyledTextParser.Parse`,
  `StyledSegment` с позициями). LSP использует его для hover/completion/
  semantic tokens через `AddStyledSemanticTokens` и `MarkerHover`.
- Новые директивы из `req.md`: `TABLE` (header/rows/meta, colSpan/rowSpan/align,
  веса `width`), `PEEK_ID`, `NEW_ID`, `REF_ID`. Их сигнатуры приходят из
  `DefaultConfig` автоматически; описания для hover/completion лежат в
  `DirectiveDescriptions`.
- **`FOREACH`** — мета-директива: для каждого элемента `list` вызывает `dir`,
  аргумент каждого вызова строится по шаблону `map`. Ядро сообщает диагностики
  `docsrc.foreach-argument`, `docsrc.foreach-list`, `docsrc.foreach-list-unresolved`,
  `docsrc.foreach-dir`, `docsrc.foreach-map`, `docsrc.foreach-map-unresolved`.
  LSP дополнительно:
  - завершает имя директивы в `"dir"` (имена берутся из `SymbolIndex`), показывает
    по нему hover и даёт definition/references;
  - в строках `"map"` различает корни `#` (текущий элемент) и `$` (ввод макроса),
    завершает поля по сигнатуре окружающего `#МАКРОС` или по объектам в `list`,
    показывает отдельный hover и semantic token `variable`;
  - для `docsrc.foreach-map-unresolved` предлагает quick fix с ближайшим полем;
  - `##` — экранированный `#` и не считается корнем.

**При добавлении новой директивы в ядро**: в LSP ничего регистрировать не нужно —
`SymbolIndex.Rebuild()` подхватит её из `ConfigRegistry`. Но если нужен понятный
hover/с completion — добавить запись в `DirectiveDescriptions.Texts`.

---

## 5. Как добавлять фичи

1. Новый LSP-метод: `[JsonRpcMethod(Methods.XxxName, UseSingleObjectParameterDeserialization = true)]`
   в `DocsrcLanguageServer`, плюс capability в `Initialize`.
2. Добавить capability в `InitializeResult` — иначе VS Code не вызовет метод.
3. Для позиций всегда брать текст из `FindAnalysis(uri).Text`, не из файла.
4. Для новых типов диагностик: добавить `code` в ядре (`Diagnostic(..., code)`),
   при необходимости — quick fix в `CodeActions()` через `DiagnosticCode()`.
5. Semantic tokens: дописать тип в `TokenTypes` и константу индекса,
   обновить legend и `BuildSemanticTokens`.

---

## 6. Проверка

```powershell
# из корня репозитория
dotnet build Md2Docx.slnx --nologo

# smoke-тест raw stdio (вне репозитория, пример)
node <temp>/lsp-smoke.mjs
node <temp>/lsp-stale-test.mjs

# клиент
cd vscode-docsrc
npm run compile
npm run package
```

`pwsh` — PowerShell 7.7; обычный `powershell` всё ещё 5.1. Для `update-lsp.ps1`
используйте `pwsh` (aliases в `package.json` и README уже обновлены).

### Обновление LSP в VS Code — один скрипт

**После ЛЮБЫХ изменений в `src/Md2Docx` или `src/Md2Docx.Lsp` запускайте:**

```powershell
cd vscode-docsrc
npm run update:lsp
```

Либо напрямую из любого каталога:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File vscode-docsrc/update-lsp.ps1
```

`vscode-docsrc/update-lsp.ps1` делает весь цикл сам:

1. `dotnet build Md2Docx.slnx` (проверка, что ядро собирается);
2. `npm run package` → `compile` + `dotnet publish -c Release` в `server/` + VSIX;
3. останавливает запущенные `dotnet ... Md2Docx.Lsp.dll`;
4. `code --install-extension ... --force`;
5. если VS Code держит расширение (EPERM / «Please restart VS Code») — копирует
   `Md2Docx.Lsp.dll`, `Md2Docx.Lsp.deps.json`, `Md2Docx.Lsp.runtimeconfig.json`,
   `Md2Docx.Lib.dll` и `out/` напрямую в `%USERPROFILE%\.vscode\extensions\...`;
6. сверяет размеры установленных DLL с собранными и падает, если они отличаются.

После скрипта в VS Code всё равно нужен **Developer: Reload Window**.

`npm run package` сам по себе лишь пересобирает `vscode-docsrc/server/` и VSIX — он
**не** обновляет уже установленное расширение. Поэтому одного `dotnet build` или
`npm run package` недостаточно: установленный сервер останется со старым
`Md2Docx.Lib.dll` и будет ругаться «Неизвестная директива». Используйте
`npm run update:lsp` — он закрывает этот разрыв.

Признаки регрессии:
- «Изображение не найдено: d:\d:\...» → сломана нормализация URI.
- Старые ошибки после исправления → гонка/версия/`FileTextReader`/публикация пустого набора.
- Hover по маркеру показывает обычную директиву → сломан `StyledSourceMap`.
- В `FOREACH.map` completion/hover показывают `#МАКРОС` или `$`-подстановку →
  сломан приоритет `ForeachCompletion`/`ForeachHover` или разметка строк в `ForeachSupport`.
- Semantic tokens подсвечивают весь JSON-аргумент `FOREACH` одним `string` →
  `AddStyledSemanticTokens` не обрабатывает объектный JSON без `StyledSourceMap`.
- Сервер падает на initialize с `CodeActionKind` → кто-то вернул десериализацию в `InitializeParams`.
- «Неизвестная директива «TABLE»» в редакторе, но `dotnet build` проходит →
  установленный сервер со старым `Md2Docx.Lib.dll`; запустите `npm run update:lsp`.

---

## 7. Чего НЕ делать

- Не парсить `.docsrc` регулярками в LSP — использовать `DocsrcCompiler`.
- Не читать `File.ReadAllText` в обработчиках фич — только через `DocumentStore`.
- Не логировать в stdout.
- Не десериализовать `initialize` в `InitializeParams`.
- Не трогать пользовательские правки в рабочем дереве без явной просьбы (много
  файлов уже изменены до начала работы над LSP).
