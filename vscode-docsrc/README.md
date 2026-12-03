# docsrc Language Support

Расширение VS Code для `.docsrc`: подсветка, диагностики, автодополнение, hover, сигнатуры,
навигация по пользовательским директивам, символы, semantic tokens, быстрые исправления и форматирование.

Маркеры стиля `TEXT` (`&B[...]`, `&I[...]`, `&U[...]`, `&S[...]`, комбинации вроде `&BI[...]` и экранирование `&&`)
подсвечиваются semantic tokens, показываются в hover и предлагаются в автодополнении. Незакрытые маркеры
получают предупреждение `docsrc.unclosed-style-marker` с быстрым исправлением.

Поддерживается интерполяция `%{@ИМЯ ...}`, короткая форма `%ИМЯ ...%` и returning-макросы
через `@RETURN`: значения директив можно вставлять в `@TEXT`, `@STYLE`, ячейки `@TABLE`,
пункты `@UL` и заголовки. Внутри `%{...}` и `%ИМЯ...%` кавычки не нужно экранировать,
даже если выражение находится в JSON-строке. `%H3%` возвращает только номер подподглавы.
`@INCLUDE_DOC` вставляет готовый `.docx` с сохранением тела, стилей, таблиц и секции,
а также поддерживает замены текста через `replace`. Для отчётов доступны `@TOC`
(поле оглавления Word), `@HS` (особый заголовок без сдвига главы), `@PAGE_NUMBER`
(нумерация страниц с `first_page`/`skip_first`) и `@SECTION_BREAK` (разрыв раздела).

## Установка в обычный VS Code

Из папки `vscode-docsrc`:

```powershell
npm install
npm run install:local
```

`install:local` собирает клиент и сервер, упаковывает расширение в
`docsrc-language-support.vsix` и выполняет `code --install-extension ... --force`.
После установки перезапустите VS Code (или выполните **Developer: Reload Window**).
Расширение появится в списке обычных расширений и будет работать без Extension
Development Host.

Ручная установка:

```powershell
npm run package
code --install-extension docsrc-language-support.vsix --force
```

### Обновление после изменений в ядре/LSP

Если вы правили `src/Md2Docx` (новые директивы, сигнатуры) или `src/Md2Docx.Lsp`,
одного `dotnet build` / `npm run package` мало — установленное расширение останется
со старым `Md2Docx.Lib.dll` и начнёт ругаться «Неизвестная директива». Используйте
один скрипт, который собирает всё, останавливает запущенный сервер и устанавливает
свежую сборку (включая fallback на прямое копирование, если VS Code держит расширение):

```powershell
npm run update:lsp
```

Либо из любого каталога:

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File vscode-docsrc/update-lsp.ps1
```

После этого выполните **Developer: Reload Window**.

В packaged-расширении сервер лежит в `server/`. Клиент сначала ищет его там,
потом — в `../src/Md2Docx.Lsp/bin/Debug/net10.0/Md2Docx.Lsp.dll` (режим разработки).
Явный путь можно задать через `docsrc.languageServer.path`.

## Разработка

1. Соберите сервер из корня репозитория:

   ```powershell
   dotnet build src/Md2Docx.Lsp/Md2Docx.Lsp.csproj
   ```

2. Установите зависимости и соберите клиент:

   ```powershell
   cd vscode-docsrc
   npm install
   npm run compile
   ```

3. Откройте именно папку `vscode-docsrc` в VS Code и запустите `F5` — конфигурация
   `.vscode/launch.json` запустит Extension Development Host, а не обычный Node.

## Настройки

- `docsrc.languageServer.dotnetPath` — путь к `dotnet` (по умолчанию `dotnet`).
- `docsrc.languageServer.path` — явный путь к `Md2Docx.Lsp.dll`.
- `docsrc.languageServer.configAssembly` — DLL конфигурации с пользовательскими директивами.
- `docsrc.languageServer.enableLogging` — писать логи сервера в Output-канал.

Сервер никогда не пишет в stdout ничего, кроме LSP-кадров; логи идут в stderr/Output.
