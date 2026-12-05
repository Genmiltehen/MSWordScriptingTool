using System.Reflection;
using Md2Docx.Configuration;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>Вычисляет список выражений, наполняя документ и регистр директив.</summary>
public sealed class Evaluator : IIncludeEvaluator, IValueEvaluator, IAssemblyLoader
{
    private readonly DirectiveRegistry _registry;
    private readonly BuilderContext _context;
    private readonly HashSet<string> _includeStack = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _includedFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadedAssemblies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stack<MacroFrame> _macroFrames = new();
    private bool _hasContent;
    private bool _depthExceeded;
    private string _sourceName;

    public Evaluator(DirectiveRegistry registry, BuilderContext context, string? sourceName = null)
    {
        _registry = registry;
        _context = context;
        _sourceName = sourceName ?? "<memory>";
        context.IncludeEvaluator = this;
        context.AssemblyLoader = this;
        context.ValueEvaluator = this;
        context.AppendixBodyEvaluator = EvaluateAppendixBody;

        AddPreloadedAssembly(context.Config.SourceAssembly);
        AddPreloadedAssembly(typeof(Evaluator).Assembly);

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
                    _hasContent = true;
                    _registry.Define(definition);
                    break;
                case InvokeExpression invocation:
                    // @LOAD разрешён только до первого содержательного выражения.
                    // Комментарии и пустые строки не создают выражений, поэтому не мешают.
                    if (invocation.Name != "LOAD")
                    {
                        _hasContent = true;
                    }

                    var returned = EvaluateInvocation(invocation, null, 0);
                    if (returned is not null)
                    {
                        RenderReturnValue(returned, invocation);
                    }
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

    /// <summary>Загружает сборку из @LOAD и добавляет её директивы/стили в текущее вычисление.</summary>
    public void LoadAssembly(string path)
    {
        if (_hasContent)
        {
            _context.Diagnostics.Warning(
                "@LOAD допустим только в начале файла; вызов пропущен.",
                _context.CurrentPosition,
                _sourceName,
                _context.CurrentLength,
                "docsrc.load-not-at-start");
            return;
        }

        var full = _context.ResolvePath(path);
        if (!File.Exists(full))
        {
            _context.Diagnostics.Error(
                $"Сборка для @LOAD не найдена: {full}",
                _context.CurrentPosition,
                _sourceName,
                _context.CurrentLength,
                "docsrc.load-not-found");
            return;
        }

        if (!_loadedAssemblies.Add(full))
        {
            _context.Trace.Add($"{_sourceName}: @LOAD пропущен (сборка уже загружена): {full}");
            return;
        }

        try
        {
            var assembly = Assembly.LoadFrom(full);
            var delta = ConfigLoader.LoadAssembly(assembly, _context.Diagnostics);

            _context.Config.MergeFrom(delta);
            _registry.RegisterConfig(delta);

            // Рендерер читает стили/нумерацию/хуки из Options; конфиг,
            // загруженный после создания компилятора, дублируем сюда.
            delta.ApplyTo(_context.Options);

            _context.Trace.Add(
                $"{_sourceName}: @LOAD {full} -> {delta.Directives.Count} directive(s), "
                + $"{delta.Styles.Count} style(s)");
        }
        catch (Exception ex)
        {
            _loadedAssemblies.Remove(full);
            _context.Diagnostics.Error(
                $"@LOAD: не удалось загрузить сборку «{full}»: {ex.Message}",
                _context.CurrentPosition,
                _sourceName,
                _context.CurrentLength,
                "docsrc.load-error");
        }
    }

    private void AddPreloadedAssembly(Assembly? assembly)
    {
        if (string.IsNullOrWhiteSpace(assembly?.Location))
        {
            return;
        }

        _loadedAssemblies.Add(Path.GetFullPath(assembly.Location));
    }

    private DataValue? EvaluateInvocation(InvokeExpression expression, DataValue? substitutionRoot, int depth)
    {
        if (depth > _context.Options.MaxEvaluationDepth)
        {
            _depthExceeded = true;
            _context.Diagnostics.Error(
                $"Превышена глубина вычисления директив ({_context.Options.MaxEvaluationDepth}).",
                expression.Position,
                _sourceName);
            return null;
        }

        if (TryCaptureAppendixInvocation(expression))
        {
            return null;
        }

        _context.CurrentExpression = expression;

        if (expression.Name == "RETURN")
        {
            return HandleReturn(expression, substitutionRoot ?? expression.Argument);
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
            return null;
        }

        var resolution = _registry.Resolve(expression.Name, argument);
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
                return null;
            case ResolveStatus.NoMatch:
                _context.Diagnostics.Warning(
                    $"Аргументы директивы «{expression.Name}» не соответствуют ни одной сигнатуре; вызов пропущен.",
                    expression.Position,
                    _sourceName,
                    expression.Length,
                    "docsrc.signature-mismatch");
                return null;
            case ResolveStatus.Resolved when resolution.Builtin is not null:
                try
                {
                    resolution.Builtin.Handler(_context, argument, false, null);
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
                return null;
            case ResolveStatus.Resolved when resolution.User is not null:
                return EvaluateUserMacro(resolution.User, argument, expression, depth);
        }

        return null;
    }

    /// <summary>
    /// Перехватывает выражения между @REGISTER_APPENDIX и @END_APPENDIX:
    /// они не выполняются сразу, а сохраняются для @CONSTRUCT_APPENDIX.
    /// </summary>
    private bool TryCaptureAppendixInvocation(InvokeExpression expression)
    {
        if (_context.CapturingAppendix is null)
        {
            return false;
        }

        if (IsAppendixDirective(expression.Name, "END_APPENDIX"))
        {
            return false;
        }

        if (string.Equals(expression.Name, "APPENDIX", StringComparison.Ordinal))
        {
            _context.Diagnostics.Warning(
                "@APPENDIX внутри @REGISTER_APPENDIX не поддерживается; "
                + "оформите приложение отдельным @REGISTER_APPENDIX.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.appendix-nested");
            return true;
        }

        if (IsAppendixDirective(expression.Name, "REGISTER_APPENDIX"))
        {
            _context.Diagnostics.Warning(
                "@REGISTER_APPENDIX внутри другого приложения не поддерживается; вызов пропущен.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.appendix-nested");
            return true;
        }

        if (IsAppendixDirective(expression.Name, "CONSTRUCT_APPENDIX"))
        {
            // Не захватываем: обработчик закроет незавершённое тело с warning.
            return false;
        }

        _context.CaptureAppendixInvocation(new CapturedAppendixInvocation(
            expression,
            _sourceName,
            _context.CurrentSourceDirectory));
        return true;
    }

    private static bool IsAppendixDirective(string name, string canonical) =>
        string.Equals(name, canonical, StringComparison.Ordinal)
        || string.Equals(
            name,
            canonical.Replace("APPENDIX", "APENDIX", StringComparison.Ordinal),
            StringComparison.Ordinal);

    /// <summary>
    /// Вычисляет тело зарегистрированного приложения в исходном файле и каталоге.
    /// Вызывается из @CONSTRUCT_APPENDIX через BuilderContext.AppendixBodyEvaluator.
    /// </summary>
    private void EvaluateAppendixBody(AppendixRegistration registration)
    {
        var previousSource = _sourceName;
        var previousExpression = _context.CurrentExpression;
        try
        {
            foreach (var captured in registration.Body)
            {
                _sourceName = captured.SourceName;
                using (_context.UseSourceDirectory(captured.SourceDirectory))
                {
                    var returned = EvaluateInvocation(captured.Expression, null, 0);
                    if (returned is not null)
                    {
                        RenderReturnValue(returned, captured.Expression);
                    }
                }
            }
        }
        finally
        {
            _sourceName = previousSource;
            _context.CurrentExpression = previousExpression;
        }
    }

    /// <summary>
    /// Вычисляет директиву в режиме значения: без рендера, только результат.
    /// Используется интерполяцией %{@ИМЯ}.
    /// </summary>
    public DataValue? EvaluateValue(InvokeExpression expression, int depth)
    {
        depth = Math.Max(depth, _context.ValueDepth);
        if (depth > _context.Options.MaxEvaluationDepth)
        {
            _depthExceeded = true;
            _context.Diagnostics.Error(
                $"Превышена глубина вычисления директив ({_context.Options.MaxEvaluationDepth}).",
                expression.Position,
                _sourceName);
            return null;
        }

        var previous = _context.CurrentExpression;
        var previousDepth = _context.ValueDepth;
        _context.CurrentExpression = expression;
        _context.ValueDepth = depth + 1;
        try
        {
            if (expression.Name == "RETURN")
            {
                var returnRoot = _macroFrames.Count > 0
                    ? _macroFrames.Peek().Root ?? expression.Argument
                    : expression.Argument;
                return HandleReturn(expression, returnRoot);
            }

            var argument = expression.ArgumentResolved
                ? expression.Argument
                : Interpolator.Apply(
                    expression.Argument,
                    expression.Argument,
                    _context.Diagnostics,
                    expression.Position,
                    _sourceName,
                    expression.Length);

            var resolution = _registry.Resolve(expression.Name, argument);
            var valueRegistration = _registry.FindValue(expression.Name, argument);
            _context.Trace.Add($"{_sourceName}({expression.Position}) {expression.Name} -> value:{resolution.Status}");

            // Value-only директива может не иметь render-сигнатуры вообще:
            // например, внешняя [DirectiveValue]-директива.
            if (resolution.Status is ResolveStatus.Unknown or ResolveStatus.NoMatch
                && valueRegistration is not null)
            {
                return InvokeValue(expression, argument, valueRegistration);
            }

            switch (resolution.Status)
            {
                case ResolveStatus.Unknown:
                    _context.Diagnostics.Error(
                        $"Неизвестная директива «{expression.Name}».",
                        expression.Position,
                        _sourceName,
                        expression.Length,
                        "docsrc.unknown-directive");
                    return null;
                case ResolveStatus.NoMatch:
                    _context.Diagnostics.Warning(
                        $"Аргументы директивы «{expression.Name}» не соответствуют ни одной сигнатуре; интерполяция оставлена как текст.",
                        expression.Position,
                        _sourceName,
                        expression.Length,
                        "docsrc.signature-mismatch");
                    return null;
                case ResolveStatus.Resolved when resolution.User is not null:
                    {
                        var userValue = EvaluateUserMacro(
                            resolution.User,
                            argument,
                            expression,
                            depth);
                        if (userValue is null && !_depthExceeded)
                        {
                            _context.Diagnostics.Warning(
                                $"Макрос «{expression.Name}» не вернул значение через @RETURN.",
                                expression.Position,
                                _sourceName,
                                expression.Length,
                                "docsrc.macro-no-return");
                        }
                        return userValue;
                    }
                case ResolveStatus.Resolved when resolution.Builtin is not null:
                    {
                        if (valueRegistration is null)
                        {
                            _context.Diagnostics.Warning(
                                $"Директива «{expression.Name}» не возвращает значение и не может использоваться в интерполяции.",
                                expression.Position,
                                _sourceName,
                                expression.Length,
                                "docsrc.value-unavailable");
                            return null;
                        }

                        return InvokeValue(expression, argument, valueRegistration);
                    }
            }

            return null;
        }
        finally
        {
            _context.CurrentExpression = previous;
            _context.ValueDepth = previousDepth;
        }
    }

    private DataValue? InvokeValue(
        InvokeExpression expression,
        DataValue argument,
        DirectiveValueRegistration registration)
    {
        try
        {
            return registration.Handler(_context, argument);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _context.Diagnostics.Error(
                $"Директива «{expression.Name}»: {ex.Message}",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.directive-error");
            return null;
        }
    }

    private DataValue? HandleReturn(InvokeExpression expression, DataValue root)
    {
        if (_macroFrames.Count == 0)
        {
            _context.Diagnostics.Warning(
                "@RETURN допустим только внутри тела #-макроса.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.return-outside-macro");
            return null;
        }

        var value = ResolveReturnValue(expression, root);
        var frame = _macroFrames.Peek();
        frame.Value = value;
        frame.HasValue = true;
        return value;
    }

    /// <summary>
    /// @RETURN"$.field" сохраняет тип значения; смешанные строки проходят обычную
    /// текстовую подстановку.
    /// </summary>
    private DataValue ResolveReturnValue(InvokeExpression expression, DataValue root)
    {
        if (expression.Argument is StringValue { Value: var path }
            && path.StartsWith('$')
            && Interpolator.TryResolvePath(root, path, out var resolved))
        {
            return resolved is StringValue pathText
                ? new StringValue(TextInterpolator.Expand(pathText.Value, _context))
                : resolved;
        }

        var value = expression.ArgumentResolved
            ? expression.Argument
            : Interpolator.Apply(
                expression.Argument,
                root,
                _context.Diagnostics,
                expression.Position,
                _sourceName,
                expression.Length);

        return value is StringValue text
            ? new StringValue(TextInterpolator.Expand(text.Value, _context))
            : value;
    }

    private DataValue? EvaluateUserMacro(
        DefineExpression definition,
        DataValue argument,
        InvokeExpression expression,
        int depth)
    {
        var frame = new MacroFrame { Root = argument };
        _macroFrames.Push(frame);
        try
        {
            foreach (var bodyInvocation in definition.Body)
            {
                if (frame.HasValue)
                {
                    break;
                }

                EvaluateInvocation(bodyInvocation, argument, depth + 1);
            }
        }
        finally
        {
            _macroFrames.Pop();
        }

        return frame.HasValue ? frame.Value : null;
    }

    private void RenderReturnValue(DataValue value, InvokeExpression expression)
    {
        _context.CurrentExpression = expression;
        var text = BuiltinActions.AsString(value).Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.Length == 0)
        {
            return;
        }

        foreach (var line in text.Split('\n'))
        {
            _context.Document.Add(new ParagraphBlock(
                BuiltinActions.CreateRuns(_context, line, interpolate: false),
                "body"));
        }
    }

    private sealed class MacroFrame
    {
        public DataValue? Root { get; set; }

        public DataValue? Value { get; set; }

        public bool HasValue { get; set; }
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

        if (!obj.Properties.TryGetValue("list", out var listValue) || listValue is null)
        {
            _context.Diagnostics.Warning(
                "FOREACH: поле list должно быть массивом, путём к массиву или GLOB-объектом.",
                expression.Position,
                _sourceName,
                expression.Length,
                "docsrc.foreach-list");
            return;
        }

        var list = listValue is ArrayValue array
            ? array
            : GlobResolver.Resolve(_context, listValue);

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
            // map — шаблон любого типа: строка/массив/объект. Структура зависит
            // от целевой директивы, поэтому здесь нет проверки на объект.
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
                expression.Length,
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
        if (map is ObjectValue template)
        {
            var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
            foreach (var pair in template.Properties)
            {
                properties[pair.Key] = ApplyMapValue(
                    pair.Value, element, root, expression, expand: false);
            }
            return new ObjectValue(properties);
        }

        return ApplyMapValue(map, element, root, expression, expand: true);
    }

    private DataValue ApplyMapValue(
        DataValue value,
        DataValue element,
        DataValue root,
        InvokeExpression expression,
        bool expand)
    {
        switch (value)
        {
            case StringValue { Value: var escapedHash } when escapedHash.StartsWith("##", StringComparison.Ordinal):
                return new StringValue(escapedHash[1..]);

            case StringValue { Value: var elementPath } when elementPath.StartsWith('#'):
                // Точный путь (#, #.field, #[0]) возвращает исходный DataValue,
                // а не его текстовое представление.
                if (Interpolator.TryResolvePath(element, elementPath, '#', out var fromElement))
                {
                    return fromElement;
                }
                return new StringValue(ApplyMapString(elementPath, element, root, expression));

            case StringValue stringValue:
                // В одной строке могут участвовать оба корня: "$" (ввод макроса)
                // и "#" (текущий элемент), например "$.base/#".
                // Для необъектного map строка становится всем аргументом,
                // поэтому после подстановки раскрываем %{...}.
                {
                    var mapped = ApplyMapString(
                        stringValue.Value, element, root, expression);
                    return new StringValue(expand
                        ? TextInterpolator.Expand(mapped, _context)
                        : mapped);
                }

            case ArrayValue array:
                return new ArrayValue([
                    .. array.Items.Select(i => ApplyMapValue(
                        i, element, root, expression, expand))
                ]);

            case ObjectValue obj:
                {
                    var properties = new Dictionary<string, DataValue>(StringComparer.Ordinal);
                    foreach (var pair in obj.Properties)
                    {
                        properties[pair.Key] = ApplyMapValue(
                            pair.Value, element, root, expression, expand);
                    }
                    return new ObjectValue(properties);
                }

            default:
                return value;
        }
    }

    /// <summary>
    /// Интерполирует строку map с двумя корнями: "$" — ввод макроса, "#" — текущий элемент.
    /// "$$" и "##" дают литеральные маркеры. Неразрешённый путь оставляется в тексте и
    /// сопровождается диагностикой.
    /// </summary>
    private string ApplyMapString(
        string text,
        DataValue element,
        DataValue root,
        InvokeExpression expression)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < text.Length;)
        {
            var marker = text[i];
            if (marker != '$' && marker != '#')
            {
                sb.Append(text[i++]);
                continue;
            }

            if (i + 1 < text.Length && text[i + 1] == marker)
            {
                sb.Append(marker);
                i += 2;
                continue;
            }

            var valueRoot = marker == '$' ? root : element;
            var code = marker == '$'
                ? "docsrc.unresolved-substitution"
                : "docsrc.foreach-map-unresolved";
            var path = Interpolator.ReadPath(text, i, marker, out var nextIndex);

            if (path is not null && Interpolator.TryResolvePath(valueRoot, path, marker, out var resolved))
            {
                sb.Append(resolved is StringValue s
                    ? s.Value
                    : DataValueJson.ToCompactJson(resolved));
                i = nextIndex;
                continue;
            }

            var unresolved = path ?? marker.ToString();
            sb.Append(unresolved);
            _context.Diagnostics.Warning(
                $"FOREACH map: не удалось разрешить подстановку «{unresolved}».",
                expression.Position,
                _sourceName,
                expression.Length,
                code);
            i = path is null ? i + 1 : nextIndex;
        }

        return sb.ToString();
    }
}
