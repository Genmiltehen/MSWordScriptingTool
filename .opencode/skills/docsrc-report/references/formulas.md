# Формулы

## Выключная формула

```docsrc
@FORMULA{"latex": "x^2 + y^2 = z^2", "id": "pyth"}
```

Минимальная форма — строка:

```docsrc
@FORMULA"a^2 + b^2 = c^2"
```

Объект:

```docsrc
@FORMULA{
  "latex": "S = \\pi r^2",
  "id": "circle",
  "where": [["S", "площадь"], ["r", "радиус"]]
}
```

| Поле | Значение |
|---|---|
| `latex` | LaTeX-подмножество |
| `statement` | альтернатива: строка `!latex[...]` или рекурсивный объект |
| `id` / `name` | имя для ссылок |
| `number` | `"none"` — без номера |
| `where` | строка или массив пар `[["x", "описание"], ...]` |

- Нумерация: `(1.1)` в главе, `(А.1)` в приложении.
- `number: "none"` убирает номер и **не регистрирует** имя.
- `id`/`name` регистрируется только у нумерованной формулы.
- Вокруг формулы автоматически ставятся пустые строки; вручную
  `@BLANK` не добавляй.
- Неподдерживаемая LaTeX-команда → `docsrc.formula-latex` и текст.
- Поддерживаются однострочные формулы; системы и `\begin{aligned}` —
  не поддерживаются.

## Inline-формула

```docsrc
@TEXT"Площадь: !latex[S = \\pi r^2]."
```

- Вставляется в абзац, без номера и без влияния на счётчик.
- Внутри `@FORMULA{"statement": "!latex[...]"}` та же запись становится
  выключной и получает номер.

## `where`

```docsrc
@FORMULA{
  "latex": "x > 0",
  "where": [["x", "переменная"], ["y", "функция"], ["!alpha", "показатель"]]
}
```

Даёт:

```text
где x – переменная;
    y – функция;
    α – показатель.
```

- Ядро само ставит `где `, ` – `, `;`, `.`.
- Строки выравниваются табуляцией после «где ».
- Одна пара — одна строка.

## `statement`-объекты

```docsrc
@FORMULA{
  "statement": {
    "type": "equality",
    "lhs": {"type": "var", "name": "y"},
    "rhs": {"type": "pow", "base": "x", "pow": "!alpha"}
  },
  "id": "object"
}
```

- Строки без `!` — переменные; с `!` — символы (`!alpha` → α,
  `!le` → ≤).
- Типы: `var`, `text`, `num`, `symbol`, `equality`, `add`, `subtract`,
  `multiply`, `divide`, `pow`, `subscript`, `frac`, `sqrt`, `sum`,
  `integral`, `delim`, `matrix`, `func`, `group`.
- Вложенность произвольная.

## Ссылки

```docsrc
@TEXT"По формуле %{@FORMULA_REF"pyth"} ..."
@TEXT"См. %{@REF{"type": "formula", "name": "pyth"}}."
```

- `@FORMULA_REF` → `(1.1)`.
- `@REF{"type":"formula"}` → `формула (1.1)`.
- Ссылка может стоять до объявления формулы.
- Без `%{...}` номер станет отдельным абзацем.
- Неизвестная формула → `reference-not-found`, в тексте `(?)`.

## LaTeX-подмножество

- дроби `\frac{a}{b}`;
- степени `x^2`, индексы `x_i`, комбинация `x_i^2`;
- корни `\sqrt{x}`, `\sqrt[3]{x}`;
- суммы/произведения/интегралы `\sum_{i=1}^{n}`, `\prod`, `\int_{0}^{1}`;
- скобки `\left( ... \right)`;
- матрицы `\begin{pmatrix} a & b \\ c & d \end{pmatrix}`
  (`matrix`, `bmatrix`, `vmatrix`);
- греческие буквы `\alpha`, `\Omega`;
- операторы `\cdot`, `\times`, `\le`, `\ge`, `\ne`, `\approx`,
  `\infty`, `\to`, `\partial`, `\nabla`;
- функции `\sin`, `\cos`, `\log`, `\ln`, `\lim`, `\max`, `\min`;
- текст `\text{...}`.

В `.docsrc` обратная косая черта в JSON-строке удваивается:
`\\frac`, `\\sqrt`, `\\text`.

## Ошибки

| Код | Причина |
|---|---|
| `formula-latex` | неподдерживаемая команда / не разобралось |
| `formula-statement` | неверный `statement` |
| `formula-where` | неверная пара `where` |
| `formula-empty` | пустое выражение |
| `formula-field` | неизвестное поле |
| `formula-ref` | `FORMULA_REF` без `id`/`name` |
| `formula-inline` | незакрытая `!latex[...]` |
