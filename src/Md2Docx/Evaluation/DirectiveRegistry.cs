using Md2Docx.Configuration;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

public enum ResolveStatus
{
    Unknown,
    NoMatch,
    Resolved
}

public sealed record ResolveResult(
    ResolveStatus Status,
    DirectiveRegistration? Builtin = null,
    DefineExpression? User = null);

public sealed class DirectiveRegistry
{
    private readonly Dictionary<string, List<DirectiveRegistration>> _builtins = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<DirectiveValueRegistration>> _values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<DefineExpression>> _userDefinitions = new(StringComparer.Ordinal);

    public void RegisterConfig(ConfigRegistry config)
    {
        foreach (var directive in config.Directives)
        {
            Register(_builtins, directive);
        }
        foreach (var directive in config.ValueDirectives)
        {
            RegisterValue(directive);
        }
        foreach (var definition in config.InitialDefinitions)
        {
            Define(definition);
        }
    }

    public void RegisterBuiltins(ConfigRegistry config) => RegisterConfig(config);

    /// <summary>Ищет value-обработчик встроенной директивы по имени и сигнатуре.</summary>
    public DirectiveValueRegistration? FindValue(string name, DataValue argument)
    {
        if (!_values.TryGetValue(name, out var values))
        {
            return null;
        }

        DirectiveValueRegistration? match = null;
        foreach (var item in values)
        {
            if (SignatureValidator.Matches(item.Signature, argument))
            {
                match = item;
            }
        }
        return match;
    }

    public void Define(DefineExpression expression)
    {
        if (!_userDefinitions.TryGetValue(expression.Name, out var list))
        {
            list = [];
            _userDefinitions[expression.Name] = list;
        }
        list.Add(expression);
    }

    public ResolveResult Resolve(string name, DataValue argument)
    {
        var known = _builtins.ContainsKey(name) || _userDefinitions.ContainsKey(name);
        if (!known)
        {
            return new ResolveResult(ResolveStatus.Unknown);
        }

        DirectiveRegistration? builtin = null;
        if (_builtins.TryGetValue(name, out var builtins))
        {
            foreach (var item in builtins)
            {
                if (SignatureValidator.Matches(item.Signature, argument))
                {
                    builtin = item;
                }
            }
        }

        DefineExpression? user = null;
        if (_userDefinitions.TryGetValue(name, out var definitions))
        {
            foreach (var item in definitions)
            {
                if (SignatureValidator.Matches(item.Signature, argument))
                {
                    user = item;
                }
            }
        }

        // Приоритет у пользовательских определений; при нескольких совместимых
        // перегрузках выбирается последняя зарегистрированная.
        return user is not null
            ? new ResolveResult(ResolveStatus.Resolved, User: user)
            : builtin is not null
            ? new ResolveResult(ResolveStatus.Resolved, Builtin: builtin)
            : new ResolveResult(ResolveStatus.NoMatch);
    }

    private static void Register(Dictionary<string, List<DirectiveRegistration>> target, DirectiveRegistration registration)
    {
        if (!target.TryGetValue(registration.Name, out var list))
        {
            list = [];
            target[registration.Name] = list;
        }
        list.Add(registration);
    }

    private void RegisterValue(DirectiveValueRegistration registration)
    {
        if (!_values.TryGetValue(registration.Name, out var list))
        {
            list = [];
            _values[registration.Name] = list;
        }
        list.Add(registration);
    }
}
