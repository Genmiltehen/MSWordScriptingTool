---
name: Docsrc Report Generator
description: Creates and edits .docsrc reports for the Md2Docx converter — ГОСТ coursework (курсовые), ПЗ and legacy lab reports — including document structure, figures, tables, formulas, cross-references, bibliography, appendices and validation. Use when working with .docsrc files or generating a report for Md2Docx.
---

# Генерация отчётов в `.docsrc`

## Когда использовать

Загружай этот skill, когда нужно создать, дописать или проверить `.docsrc`
для конвертера Md2Docx: курсовую, пояснительную записку, диплом или
лабораторную.

Не использовать:

- документы не в `.docsrc` (Markdown, обычный Word, PDF);
- разработку самого конвертера или `docsrc_libs/lib.docsrc`;
- конвертацию `.docx` → PDF и другие задачи вне Md2Docx.

## Текст примеров

Все текстовые фрагменты в этом skill, `references/` и `templates/` —
**только иллюстрация синтаксиса директив**. Это не образец стиля речи,
формулировок или оформления абзацев.

- Не копируй примерные фразы в реальный документ.
- Содержательный текст (речевое оформление) передаёт пользователь:
  файлы разделов, черновик, методичка, требования кафедры.
- Если файлов с текстом нет — запроси их. До получения используй явные
  плейсхолдеры `<...>`, а не придумывай «похожий» текст.
- Примеры показывают, *как вызвать директиву*, а не *что писать*.

## Профили документа

| Профиль | Признаки | Каркас |
|---|---|---|
| `coursework` — основной | «курсовая», «ПЗ», «диплом»; главы, TOC, источники, приложения | `references/coursework-structure.md` |
| `lab` — legacy | «лабораторная», «отчёт по работе»; цель → задание → ход → вывод | `references/lab-report.md` |
| `mixed` | лабораторная, но с TOC/литературой/приложением | lab-контент + курсовая обвязка |

Если профиль неясен, задай один короткий вопрос. Не применяй
лабораторный каркас к курсовой.

## Источники истины

1. `src/Md2Docx/Configuration/DefaultConfig.cs` — что реально
   зарегистрировано и как работает.
2. `req.md` — синтаксис и поведение директив.
3. `docsrc_libs/lib.docsrc` — макросы `#...`; читать перед вызовом.
4. `tests/visual/*.docsrc` и `tests/visual/README.md` — визуальные
   сценарии и чек-лист.
5. `docs/gost-section-3.md` — требования ГОСТ.

При расхождении побеждает код; `req.md` нужно обновить.

## Workflow

1. Собери входные данные: дисциплина, тема, номер, вариант, студент,
   преподаватель, цель, задание, структура, файлы кода, рисунки,
   таблицы, источники, приложения, **файлы с текстом разделов**
   (речевое оформление). Проверь папку проекта: есть ли готовый
   титульный `.docx` и как разложены картинки.
2. Определи профиль по таблице выше и открой соответствующий reference.
3. Перед вызовом `#`-макросов прочитай `docsrc_libs/lib.docsrc`.
4. Сгенерируй `.docsrc` по каркасу профиля.
5. Сконвертируй:
   `md2docx <input>.docsrc -o <output>.docx`.
6. Разбери вывод: `ERROR` исправляй всегда; каждый `warning` либо
   исправь, либо осознанно заглуши и объясни.

Не перезаписывай готовый `.docx` пользователя без разрешения.

## Файловая структура курсовой

Курсовую собирай из отдельных файлов:

```text
<root>/
├── report.docsrc                 # сборка
├── ТИТУЛЬНЫЙ_ЛИСТ.docx           # если есть — приоритетный титул
├── 00-introduction.docsrc
├── 01-chapter-1.docsrc
├── 02-chapter-2.docsrc
├── 03-conclusion.docsrc
├── 99-appendix.docsrc
├── sources.docsrc
├── pictures/Chapter1/UIDetailed1.png
└── src/Program.cs
```

- **Титул:** если в папке есть `ТИТУЛЬНЫЙ_ЛИСТ.docx` (или `Титульный
  лист.docx`, `title.docx`, `ТИТУЛ.docx`) — он приоритетнее любого
  сгенерированного титула и вставляется через `@INCLUDE_DOC`.
- **Картинки:** `pictures/Chapter<N>/` по номеру `@H1`, не плоским
  списком в `pictures/` или `picture/`. Имена короткие и смысловые:
  `UIDetailed1.png`, `LoginFlow.png`; не `1_1.png` и не
  `Figure_that_shows_User_Interface_In_Details.png`.
- **Разделы:** каждый смысловой раздел — отдельный `.docsrc`,
  собирается в `report.docsrc` через `@INCLUDE`. Однострочные блоки
  (`@BIBLIO`, `@CONSTRUCT_APPENDIX`) не выделяй.
- `lib.docsrc` подключается один раз в `report.docsrc`.
- Пути внутри раздела считаются от файла раздела; при папке `sections/`
  используй `../pictures/...`.

Подробно — `references/coursework-structure.md`.

## Быстрый старт: курсовая

```docsrc
@INCLUDE"docsrc_libs/lib.docsrc"
@SETTINGS{"language": "ru-RU", "autoHyphenation": "true"}

// Корень путей. Лучше абсолютный, чтобы не писать ../.
@SET{"name": "repo_base", "value": "."}

// Титул: готовый файл из папки проекта имеет приоритет.
// #TITLE — только лабораторный бланк, для курсовой не подходит.
@INCLUDE_DOC"ТИТУЛЬНЫЙ_ЛИСТ.docx"

@TOC"СОДЕРЖАНИЕ"
@PAGE_NUMBER{"first_page": "1", "skip_first": "2"}

@HS"ВВЕДЕНИЕ"
@TEXT"Актуальность..."
@OL{"caption": "Задачи", "data": ["...", "..."]}

@H1"НАЗВАНИЕ ГЛАВЫ"
@H2"Название подраздела"
@TEXT"На рисунке %{@PEEK_ID"image"} показана схема."
@FIGURE{"path": "%GET"repo_base"%/img/scheme.png", "caption": "Схема алгоритма", "id": "scheme"}
@TEXT"Результат приведён в таблице %{@PEEK_ID"table"}."
@TABLE{
  "caption": "Сравнение методов",
  "name": "methods",
  "header": ["Метод", "Точность"],
  "rows": [["Первый", "0,95"]],
  "meta": {"style": "table"}
}
@FORMULA{"latex": "a^2 + b^2 = c^2", "id": "pyth", "where": [["a", "катет"], ["b", "катет"]]}
@TEXT"Расчёт по формуле %{@FORMULA_REF"pyth"}."

@HS"ЗАКЛЮЧЕНИЕ"
@TEXT"..."
@TEXT"Листинги приведены в %{@REF{"type": "appendix", "name": "listings"}}."

@BIBLIO"sources.docsrc"

// Конструктор приложений: порядок — по первому @REF.
@REGISTER_APPENDIX{"id": "listings", "title": "Листинги программы", "type": "обязательное"}
@LISTING{"path": "%GET"repo_base"%/src/Program.cs", "caption": "Точка входа", "numbers": "true"}
@END_APPENDIX

@CONSTRUCT_APPENDIX
```

Полный каркас и правила — `references/coursework-structure.md`.

## Быстрый старт: лабораторная

```docsrc
@INCLUDE"docsrc_libs/lib.docsrc"

@TITLE{
  "task": {"number": "2", "class": "РПБДИС", "theme": "EF и LINQ", "variant": "13"},
  "teacher": {"status": "доцент", "nаme": "Асенчик О. Д."}
}
@NEWPAGE

@GOAL"изучить Entity Framework и LINQ"
@TASKHEAD
@TASKS[
  {"n": "1.", "text": "изучить модель данных"},
  {"n": "2.", "text": "разработать запросы"}
]

@WORKHEAD
@SUBHEAD"1. Состав решения"
@TEXT"Текст раздела."
@SUBHEAD"2. Результаты"
@TEXT"Результат показан в таблице %{@PEEK_ID"table"}."
@TABLE{
  "caption": "Сравнение методов",
  "name": "methods",
  "header": ["Метод", "Точность"],
  "rows": [["Первый", "0,95"]],
  "meta": {"style": "table"}
}

@CONCLUSION"задача решена"
```

Детали и ограничения `#TITLE` — `references/lab-report.md`.

## Жёсткие правила

| # | Правило |
|---|---|
| 1 | Inline-ссылки только через `%{...}`: `%{@PEEK_ID"image"}`, `%{@REF_ID{...}}`, `%{@FORMULA_REF"..."}`, `%{@CITE"..."}`. Без `%{...}` значение станет отдельным абзацем. |
| 2 | `@INCLUDE` для `.docsrc`, `@LOAD` — только для `.dll`-плагинов. |
| 3 | `@H1`/`@H2`/`@H3` нумеруют сами: аргумент — только текст, без «1», «1.1». |
| 4 | `@H1` и `@HS` сами ставят разрыв страницы. `@NEWPAGE` перед ними не нужен. |
| 5 | Введение и заключение — `@HS"ВВЕДЕНИЕ"`, `@HS"ЗАКЛЮЧЕНИЕ"`, не `@H1`. |
| 6 | `@TOC` не ставит разрыв страницы: после него нужен `@NEWPAGE` или `@PAGE_NUMBER`. |
| 7 | `@BIBLIO` сам печатает заголовок и начинает страницу. Не добавляй `@HS`/`@H1` «Список источников». |
| 8 | Для курсовой приложения — через `@REGISTER_APPENDIX` + `@END_APPENDIX` + `@CONSTRUCT_APPENDIX`: порядок по первому `@REF`, без ссылок приложение не вставляется. `@APPENDIX` — старый способ. `type` — только `обязательное`, `рекомендуемое` или `справочное`. |
| 9 | `@TABLE` подпись и имя задаются полями `caption`/`name`; `name` — только так, `id` у таблицы нет. Не смешивать с `#TABLE_CAPTION`. |
| 10 | `@FIGURE`/`@TABLE`/`@FORMULA` регистрируют `id`/`name` только при наличии `caption` (и при включённой нумерации). |
| 11 | Код курсовой — только в `@APPENDIX` через `@LISTING`. `@CODE`/`@LISTING` в теле дают `docsrc.code-outside-appendix`. |
| 12 | Первая ссылка на объект — в тексте до объекта, обычно в 1–2 абзацах перед ним; повторные — `@REF`/`@REF_ID`. |
| 13 | `@PEEK_ID{"skip": "N"}`: `skip` строкой, счётчик не двигает. 2–3 объекта перечисляй, 4+ — диапазон `1-4` обычным дефисом. |
| 14 | В подписях только `–` (U+2013); в диапазонах — `-` (U+002D), без пробелов. |
| 15 | Пустой абзац — только `@BLANK` (несколько — `@BLANK"N"`). Никаких `\n\n`. |
| 16 | `@SUBHEAD` уже содержит `@BLANK` до/после; вокруг не добавлять. В курсовой вместо него — `@H2`. |
| 17 | `@JOIN`, `@CAT`, `@PARSE_CODE`, `#CODEFILES`, `@UL["..."]` — legacy; в новых отчётах не использовать. |
| 18 | `@SILENCE_WARNING` скрывает только `warning` с кодом и не работает для предупреждений рендера. Ошибки не скрывает. |
| 19 | Готовый титульный `.docx` в папке проекта (`ТИТУЛЬНЫЙ_ЛИСТ.docx`, `title.docx`, …) приоритетнее любого сгенерированного титула: вставляй через `@INCLUDE_DOC`. |
| 20 | Картинки — `pictures/Chapter<N>/` по номеру главы, не плоским списком в `pictures/` или `picture/`. |
| 21 | Имена картинок — короткие и смысловые: `UIDetailed1.png`, `LoginFlow.png`; не `1_1.png` и не длинная фраза. |
| 22 | Курсовую разбивай на файлы разделов и собирай через `@INCLUDE`; однострочные блоки (`@BIBLIO`) оставляй в `report.docsrc`. |
| 23 | Пути внутри файла раздела считаются от этого файла; при `sections/` используй `../pictures/...`. |
| 24 | Текст в примерах и шаблонах — только иллюстрация директив, не образец речи. Речевое оформление берётся из файлов пользователя; без них — плейсхолдеры `<...>`, а не придуманный текст. |
| 25 | `@REF`/`@REF_ID` на приложение должны стоять до `@CONSTRUCT_APPENDIX`: порядок приложений идёт по первому упоминанию, а приложение без ссылок не вставляется. |
| 26 | Не пиши пути с `../`. Задай корень `@SET{"name": "repo_base", "value": "..."}` и используй `%GET"repo_base"%/...` либо `@PATH_MAKE`/`@PATH_ABSOLUTE`; иначе warning `docsrc.potentially-ambiguous-path`. |

## Выбор директивы

| Задача | Директива | Reference |
|---|---|---|
| Подключить библиотеку | `@INCLUDE` | `syntax-core.md` |
| Вставить готовый титул `.docx` | `@INCLUDE_DOC` | `syntax-core.md` |
| Настройки языка/переносов | `@SETTINGS` | `syntax-core.md` |
| Переменная документа | `@SET` / `@GET` | `syntax-core.md` |
| Собрать/нормализовать путь | `@PATH_MAKE`, `@PATH_ABSOLUTE`, `@PATH_RELATIVE_TO` | `syntax-core.md` |
| Глава / подраздел / пункт | `@H1`/`@H2`/`@H3` | `document-structure.md` |
| Введение, заключение, реферат | `@HS` | `document-structure.md` |
| Оглавление | `@TOC` | `document-structure.md` |
| Нумерация страниц со сдвигом | `@PAGE_NUMBER` | `document-structure.md` |
| Новая секция / колонки | `@SECTION_BREAK`, `@COLUMNS` | `document-structure.md` |
| Маркированный / нумерованный список | `@UL` / `@OL` | `content-blocks.md` |
| Рисунок с подписью | `@FIGURE` | `content-blocks.md` |
| Таблица | `@TABLE` | `content-blocks.md` |
| Таблица со сложной двухуровневой шапкой | `@COMPLEX_TABLE` | `content-blocks.md` |
| Листинг из файла | `@LISTING` | `content-blocks.md` |
| Ссылка на рисунок/таблицу/формулу | `%{@PEEK_ID}`, `%{@REF}`, `%{@REF_ID}` | `cross-references.md` |
| Формула | `@FORMULA`, `!latex[...]` | `formulas.md` |
| Источники и ссылки `[1]` | `@SOURCE`, `@CITE`, `@BIBLIO` | `bibliography.md` |
| Приложение (конструктор, рекомендуется) | `@REGISTER_APPENDIX` + `@END_APPENDIX` + `@CONSTRUCT_APPENDIX` | `appendices.md` |
| Приложение (старый способ) | `@APPENDIX` | `appendices.md` |
| Скрыть штатный warning | `@SILENCE_WARNING` | `validation-and-diagnostics.md` |
| Макросы `lib.docsrc` | `#TITLE`, `#GOAL`, ... | `library-macros.md` |

## Проверка и разбор вывода

```powershell
md2docx report.docsrc -o report.docx
```

- `OK: <path>` означает, что файл создан, но **не** что warning'ов нет.
- Exit code `1` — только при `ERROR`; warning'и не валят процесс.
- `--debug` — диагностика вычисления, не для обычной проверки.
- Штатные warning'и (`code-outside-appendix`, `source-repeated`,
  `dash-normalized`) разбирай, а не глуши.
- Что проверяется только визуально — `validation-and-diagnostics.md`.

## Индекс ресурсов

| Файл | Когда открывать |
|---|---|
| `references/coursework-structure.md` | Курсовая, ПЗ, диплом |
| `references/lab-report.md` | Лабораторная, старый отчёт |
| `references/syntax-core.md` | Базовые директивы, включения, подстановки |
| `references/document-structure.md` | Заголовки, TOC, страницы, секции, колонки |
| `references/content-blocks.md` | Списки, рисунки, таблицы, код |
| `references/cross-references.md` | Нумерация и ссылки |
| `references/formulas.md` | Формулы и «где» |
| `references/bibliography.md` | Источники и `@BIBLIO` |
| `references/appendices.md` | Приложения и листинги |
| `references/validation-and-diagnostics.md` | Коды, лечение, `@SILENCE_WARNING` |
| `references/library-macros.md` | Каталог `lib.docsrc`, legacy |
| `references/troubleshooting.md` | Симптом → причина → исправление |
| `templates/coursework-split/` | Курсовая, разбитая по файлам (рекомендуется) |
| `templates/` | Остальные готовые каркасы |
| `scripts/validate.ps1` | Конвертация + группировка warning'ов |
