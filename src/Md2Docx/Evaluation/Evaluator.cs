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
        if (!File.Exists(full))
        {
            _context.Diagnostics.Error($"Включённый файл не найден: {full}", SourcePosition.Start, _sourceName);
            return;
        }
        if (_includeStack.Contains(full))
        {
            _context.Diagnostics.Error($"Циклический INCLUDE: {full}", SourcePosition.Start, _sourceName);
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
                var text = File.ReadAllText(full);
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

        var root = substitutionRoot ?? expression.Argument;
        var argument = Interpolator.Apply(
            expression.Argument,
            root,
            _context.Diagnostics,
            expression.Position,
            _sourceName);

        var resolution = _registry.Resolve(expression.Name, argument);
        _context.Trace.Add($"{_sourceName}({expression.Position}) {expression.Name} -> {resolution.Status}");
        switch (resolution.Status)
        {
            case ResolveStatus.Unknown:
                _context.Diagnostics.Error(
                    $"Неизвестная директива «{expression.Name}».",
                    expression.Position,
                    _sourceName);
                return;
            case ResolveStatus.NoMatch:
                _context.Diagnostics.Warning(
                    $"Аргументы директивы «{expression.Name}» не соответствуют ни одной сигнатуре; вызов пропущен.",
                    expression.Position,
                    _sourceName);
                return;
            case ResolveStatus.Resolved when resolution.Builtin is not null:
                try
                {
                    resolution.Builtin.Handler(_context, argument);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    _context.Diagnostics.Error(
                        $"Директива «{expression.Name}»: {ex.Message}",
                        expression.Position,
                        _sourceName);
                }
                return;
            case ResolveStatus.Resolved when resolution.User is not null:
                foreach (var bodyInvocation in resolution.User.Body)
                {
                    EvaluateInvocation(bodyInvocation, argument, depth + 1);
                }
                return;
        }
    }
}
