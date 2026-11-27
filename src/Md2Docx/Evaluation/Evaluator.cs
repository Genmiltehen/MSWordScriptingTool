using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>Вычисляет список выражений, наполняя документ и регистр директив.</summary>
public sealed class Evaluator : IIncludeEvaluator
{
    private readonly DirectiveRegistry _registry;
    private readonly BuilderContext _context;
    private readonly HashSet<string> _includeStack = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _includedFiles = new(StringComparer.OrdinalIgnoreCase);
    private string _sourceName;

    public Evaluator(DirectiveRegistry registry, BuilderContext context, string? sourceName = null)
    {
        _registry = registry;
        _context = context;
        _sourceName = sourceName ?? "<memory>";
        context.IncludeEvaluator = this;

        // Корневой файл тоже считается уже включённым: это сохраняет ошибку на циклическом
        // INCLUDE и не даёт вставить корневой документ вторично через другую ветку.
        if (File.Exists(_sourceName))
        {
            var root = Path.GetFullPath(_sourceName);
            _includeStack.Add(root);
            _includedFiles.Add(root);
        }
    }

    public void Evaluate(IReadOnlyList<Expression> expressions)
    {
        foreach (var expression in expressions)
        {
            switch (expression)
            {
                case DefineExpression definition:
                    _registry.Define(definition);
                    break;
                case InvokeExpression invocation:
                    EvaluateInvocation(invocation, null, 0);
                    break;
            }
        }
    }

    public void EvaluateFile(string path)
    {
        var full = _context.ResolvePath(path);
        if (!_context.FileExists(full))
        {
            _context.Diagnostics.Error(
                $"Включённый файл не найден: {full}",
                _context.CurrentPosition,
                _sourceName,
                _context.CurrentLength,
                "docsrc.include-not-found");
            return;
        }
        if (_includeStack.Contains(full))
        {
            _context.Diagnostics.Error(
                $"Циклический INCLUDE: {full}",
                _context.CurrentPosition,
                _sourceName,
                _context.CurrentLength,
                "docsrc.include-cycle");
            return;
        }
        if (!_includedFiles.Add(full))
        {
            // Алмазная зависимость: файл уже был включён по другой ветке.
            _context.Trace.Add($"{_sourceName}: INCLUDE пропущен (уже включён): {full}");
            return;
        }

        var previousSourceName = _sourceName;
        _includeStack.Add(full);
        _sourceName = full;
        try
        {
            using (_context.UseSourceDirectory(Path.GetDirectoryName(full) ?? _context.BaseDirectory))
            {
                var text = _context.ReadFileText(full);
                var tokens = new Lexer(text, _context.Diagnostics, full).Tokenize();
                var expressions = new Parser(tokens, _context.Diagnostics, full).Parse();
                if (!_context.Diagnostics.HasErrors)
                {
                    Evaluate(expressions);
                }
            }
        }
        finally
        {
            _includeStack.Remove(full);
            _sourceName = previousSourceName;
        }
    }

    private void EvaluateInvocation(InvokeExpression expression, DataValue? substitutionRoot, int depth)
    {
        if (depth > _context.Options.MaxEvaluationDepth)
        {
            _context.Diagnostics.Error(
                $"Превышена глубина вычисления директив ({_context.Options.MaxEvaluationDepth}).",
                expression.Position,
                _sourceName);
            return;
        }

        if (expression.Name == "JOINSTART")
        {
            // Внутренний маркер парсера: следующий inline-текст начнёт новый абзац.
            _context.ForceNextInlineParagraph = true;
            return;
        }

        var root = substitutionRoot ?? expression.Argument;
        var argument = expression.Name == "FOREACH"
            ? BuildForEachArgument(expression, root)
            : expression.ArgumentResolved
                ? expression.Argument
                : Interpolator.Apply(
                    expression.Argument,
                    root,
                    _context.Diagnostics,
                    expression.Position,
                    _sourceName,
                    expression.Length);

        if (expression.Name == "FOREACH")
        {
            EvaluateForEach(expression, argument, root, depth);
            return;
        }

        var resolution = _registry.Resolve(expression.Name, argument);
        _context.CurrentExpression = expression;
        _context.Trace.Add($"{_sourceName}({expression.Position}) {expression.Name} -> {resolution.Status}");
        switch (resolution.Status)
        {
            case ResolveStatus.Unknown:
                _context.Diagnostics.Error(
                    $"Неизвестная директива «{expression.Name}».",
                    expression.Position,
                    _sourceName,
                    expression.Length,
                    "docsrc.unknown-directive");
                return;
            case ResolveStatus.NoMatch:
                _context.Diagnostics.Warning(
                    $"Аргументы директивы «{expression.Name}» не соответствуют ни одной сигнатуре; вызов пропущен.",
                    expression.Position,
                    _sourceName,
                    expression.Length,
                    "docsrc.signature-mismatch");
                return;
            case ResolveStatus.Resolved when resolution.Builtin is not null:
                try
                {
                    var inlineStyle = InlineStyleResolver.Resolve(expression.InlineStyle, _context);
                    resolution.Builtin.Handler(_context, argument, expression.Inline, inlineStyle);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    _context.Diagnostics.Error(
                        $"Директива «{expression.Name}»: {ex.Message}",
                        expression.Position,
                        _sourceName,
                        expression.Length,
                        "docsrc.directive-error");
                }
                return;
            case ResolveStatus.Resolved when resolution.User is not null:
                try
                {
                    foreach (var bodyInvocation in resolution.User.Body)
                    {
                        // Если пользовательская директива вызвана внутри @JOIN, её тело
                        // должно продолжить тот же абзац с тем же стилем.
                        var inherited = bodyInvocation with
                        {
                            Inline = expression.Inline || bodyInvocation.Inline,
                            InlineStyle = expression.InlineStyle ?? bodyInvocation.InlineStyle
                        };
                        EvaluateInvocation(inherited, argument, depth + 1);
                    }
                }
                finally
                {
                    // Флаг JOINSTART не должен утечь в следующий вызов макроса.
                    _context.ForceNextInlineParagraph = false;
                }
                return;
        }
    }

    /// <summary>
    /// Готовит аргумент FOREACH: поле list может быть путём ("$.files"), который нужно
    /// разрешить в DataValue, а не в JSON-строку. Остальные поля интерполируются обычно.
    /// </summary>
    private DataValue BuildForEachArgument(InvokeExpression expression, DataValue root)
    {
        if (expression.Argument is not ObjectValue raw)
        {
            return Interpolator.Apply(
                expression.Argument,
                root,
                _context.Diagnostics,
                expression.Position,
                _sourceName,
                expression.Length);
        }

        var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
        foreach (var pair in raw.Properties)
        {
            if (pair.Key == "map")
            {
                // Значения map не интерполируются здесь: "#" внутри них означает
                // текущий элемент списка и разрешается отдельно для каждого элемента.
                properties[pair.Key] = pair.Value;
                continue;
            }

            if (pair.Key == "list"
                && pair.Value is StringValue { Value: var path }
                && path.StartsWith('$'))
            {
                if (Interpolator.TryResolvePath(root, path, out var resolved))
                {
                    properties[pair.Key] = resolved;
                }
                else
                {
                    _context.Diagnostics.Warning(
                        $"FOREACH: не удалось разрешить список «{path}».",
                        expression.Position,
                        _sourceName,
                        expression.Length,
                        "docsrc.foreach-list-unresolved");
                    properties[pair.Key] = new ArrayValue([]);
                }
                continue;
            }

            properties[pair.Key] = Interpolator.Apply(
                pair.Value,
                root,
                _context.Diagnostics,
                expression.Position,
                _sourceName,
                expression.Length);
        }

        return new ObjectValue(properties);
    }

    private void EvaluateForEach(InvokeExpression expression, DataValue argument, DataValue root, int depth)
    {
        _context.CurrentExpression = expression;
        _context.Trace.Add($"{_sourceName}({expression.Position}) FOREACH -> meta");

        if (argument is not ObjectValue obj)
        {
            _context.Diagnostics.Warning(
                "FOREACH ожидает объект {\"list\": ..., \"dir\": \"имя\"}.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.foreach-argument");
            return;
        }

        if (!obj.Properties.TryGetValue("list", out var listValue) || listValue is not ArrayValue list)
        {
            _context.Diagnostics.Warning(
                "FOREACH: поле list должно быть массивом или путём к массиву.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.foreach-list");
            return;
        }

        if (!obj.Properties.TryGetValue("dir", out var dirValue)
            || dirValue is not StringValue dirString
            || string.IsNullOrWhiteSpace(dirString.Value))
        {
            _context.Diagnostics.Warning(
                "FOREACH: поле dir должно содержать имя директивы.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.foreach-dir");
            return;
        }

        DataValue? map = null;
        if (obj.Properties.TryGetValue("map", out var mapValue))
        {
            if (mapValue is not ObjectValue)
            {
                _context.Diagnostics.Warning(
                    "FOREACH: поле map должно быть объектом {\"поле\": \"$\"}.",
                    expression.Position,
                    _sourceName,
                    expression.Length,
                    "docsrc.foreach-map");
                return;
            }
            map = mapValue;
        }

        var name = dirString.Value.Trim().TrimStart('@');
        foreach (var element in list.Items)
        {
            var mappedArgument = map is null ? element : ApplyForEachMap(map, element, root, expression);
            var invocation = new InvokeExpression(
                name,
                mappedArgument,
                expression.Position,
                expression.Inline,
                expression.Length,
                expression.InlineStyle,
                ArgumentResolved: true);
            EvaluateInvocation(invocation, null, depth + 1);
        }
    }

    /// <summary>
    /// Строит аргумент вызова по шаблону map. "#" — текущий элемент списка,
    /// "#.field" / "#[0]" — значение внутри элемента. "$" сохраняет обычное
    /// значение и ссылается на корень ввода (#-макроса), как в остальных директивах.
    /// </summary>
    private DataValue ApplyForEachMap(
        DataValue map,
        DataValue element,
        DataValue root,
        InvokeExpression expression)
    {
        if (map is not ObjectValue template)
        {
            return element;
        }

        var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
        foreach (var pair in template.Properties)
        {
            properties[pair.Key] = ApplyMapValue(pair.Value, element, root, expression);
        }
        return new ObjectValue(properties);
    }

    private DataValue ApplyMapValue(
        DataValue value,
        DataValue element,
        DataValue root,
        InvokeExpression expression)
    {
        switch (value)
        {
            case StringValue { Value: var escapedHash } when escapedHash.StartsWith("##", StringComparison.Ordinal):
                return new StringValue(escapedHash[1..]);

            case StringValue { Value: var elementPath } when elementPath.StartsWith('#'):
                if (Interpolator.TryResolvePath(element, elementPath, '#', out var fromElement))
                {
                    return fromElement;
                }
                _context.Diagnostics.Warning(
                    $"FOREACH: не удалось разрешить «{elementPath}» в текущем элементе списка.",
                    expression.Position,
                    _sourceName,
                    expression.Length,
                    "docsrc.foreach-map-unresolved");
                return new StringValue(string.Empty);

            case StringValue stringValue:
                // "$" и остальные строки интерполируются относительно корня макроса.
                return Interpolator.Apply(
                    stringValue,
                    root,
                    _context.Diagnostics,
                    expression.Position,
                    _sourceName,
                    expression.Length);

            case ArrayValue array:
                return new ArrayValue([
                    .. array.Items.Select(i => ApplyMapValue(i, element, root, expression))
                ]);

            case ObjectValue obj:
                {
                    var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
                    foreach (var pair in obj.Properties)
                    {
                        properties[pair.Key] = ApplyMapValue(pair.Value, element, root, expression);
                    }
                    return new ObjectValue(properties);
                }

            default:
                return value;
        }
    }
}
