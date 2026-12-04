# Источники и библиография

## Схема

1. `@SOURCE` — зарегистрировать источник (ничего не печатает).
2. `%{@CITE"id"}` — поставить ссылку `[1]` в тексте.
3. `@BIBLIO` — напечатать готовый список страницей.

```docsrc
@TEXT"Метод описан в %{@CITE"knuth"}."
@TEXT"Сравнение приведено в %{@CITE{"id": "gost", "page": "12"}}."

@BIBLIO"sources.docsrc"
```

## `@SOURCE`

```docsrc
@SOURCE{
  "id": "knuth",
  "type": "book",
  "authors": ["Кнут, Д. Э."],
  "title": "Искусство программирования",
  "volume": "Т. 1",
  "edition": "3-е изд.",
  "place": "М.",
  "publisher": "Вильямс",
  "year": "2002",
  "pages": "720"
}
```

Или готовой строкой:

```docsrc
@SOURCE{
  "id": "gost71",
  "text": "ГОСТ 7.1–2003. Библиографическая запись. ... – Минск : БелГИСС, 2004. – 48 с."
}
```

- `id` обязателен.
- Нужен `text` или `title`.
- `type`: `book`, `article`, `web`, `standard`, `collection`,
  `conference`, `methodical`. Для законов и сложных описаний — `text`.
- `text` нормализуется: пробелы схлопываются, точка в конце добавляется.
- Повторный `id` → `docsrc.source-duplicate`, описание перезаписывается.
- После `@BIBLIO` → `docsrc.source-after-biblio`.
- Ошибки оформления — общий код `docsrc.source-field`.

## `@CITE`

```docsrc
%{@CITE"knuth"}                                      → [1]
%{@CITE{"id": "knuth", "page": "386"}}               → [1, с. 386]
%{@CITE{"id": "knuth", "page": "386", "figure": "3.6"}}
                                                     → [1, с. 386, рисунок 3.6]
```

- Номер выдаётся при первом упоминании и не меняется.
- Повторная ссылка — тот же номер + `docsrc.source-repeated`.
- Неизвестный `id` → `[?]` + `docsrc.source-undefined`.
- После `@BIBLIO` → `source-after-biblio`; номер может быть выдан,
  но в список источник не попадёт.
- В тексте — только через `%{...}`.

## `@BIBLIO`

```docsrc
@BIBLIO
@BIBLIO"sources.docsrc"
@BIBLIO{"sources_path": "sources.docsrc"}
@BIBLIO{"header": "ЛИТЕРАТУРА"}
@BIBLIO{"sources_path": "sources.docsrc", "header": "ЛИТЕРАТУРА"}
```

- Печатает готовую страницу: разрыв, заголовок
  «Список использованных источников», затем список.
- Заголовок — `SpecialHeadingMixed`; в TOC попадает.
- В список входят **только процитированные** источники в порядке
  первого `@CITE`; формат `N. Описание`.
- `sources_path` — `.docsrc`, содержащий только `@SOURCE`.
  Если там что-то ещё — `docsrc.biblio-sources-content`.
- Повторный `@BIBLIO` → `docsrc.biblio-duplicate`.
- Без `@CITE` → `docsrc.biblio-empty`, список не выводится.
- Есть `@CITE`, но нет `@BIBLIO` → `docsrc.biblio-missing`.
- Непроцитированные источники → `docsrc.source-unused`.

## Размещение

```text
...
@HS"ЗАКЛЮЧЕНИЕ"
@TEXT"..."

@BIBLIO"sources.docsrc"

@APPENDIX{"id": "...", ...}
```

- `@BIBLIO` сам начинает страницу и печатает заголовок.
- Не добавляй `@HS`/`@H1` «Список источников» перед `@BIBLIO`.
- `@BIBLIO` должен идти после всех `@CITE`.
- Приложения — после списка источников.

## Частые ошибки

- Ручной список литературы → не попадает в TOC и не связан с `@CITE`.
- `@BIBLIO` перед заключением → список в середине.
- `@CITE` после `@BIBLIO` → `source-after-biblio`.
- `@SOURCE` без `@BIBLIO` → список не напечатан.
- `%{@CITE...}` без `%{}` → `[1]` отдельным абзацем.
- Большой каталог источников, часть не цитируется → много
  `source-unused`; либо раздели каталог, либо осознанно заглуши:
  `@SILENCE_WARNING"docsrc.source-unused"`.
