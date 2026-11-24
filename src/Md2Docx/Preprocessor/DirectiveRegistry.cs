using System.Reflection;

namespace Md2Docx.Preprocessor;

/// <summary>Реестр директив: встроенные обработчики и модули из конфига.</summary>
public sealed class DirectiveRegistry
{
    private readonly Dictionary<string, IDirectiveHandler> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public void Register(string name, IDirectiveHandler handler)
    {
        _handlers[name] = handler;
    }

    public void RegisterBuiltins()
    {
        Register("H1", new H1Directive());
        Register("H2", new H2Directive());
        Register("H3", new H3Directive());
        Register("Parse_code", new ParseCodeDirective());
        Register("image", new ImageDirective());
    }

    /// <summary>Загружает сборки с директивами; ищет типы с [Directive("NAME")].</summary>
    public void LoadModules(IEnumerable<string> modulePaths, string baseDirectory)
    {
        foreach (var module in modulePaths)
        {
            var full = Path.IsPathRooted(module)
                ? module
                : Path.GetFullPath(Path.Combine(baseDirectory, module));

            if (!File.Exists(full))
            {
                throw new FileNotFoundException($"Модуль директив не найден: {full}", full);
            }

            var assembly = Assembly.LoadFrom(full);
            foreach (var type in assembly.GetTypes())
            {
                if (type.IsAbstract || !typeof(IDirectiveHandler).IsAssignableFrom(type))
                {
                    continue;
                }

                var attribute = type.GetCustomAttribute<DirectiveAttribute>();
                var name = attribute?.Name ?? type.Name.Replace("Directive", string.Empty, StringComparison.OrdinalIgnoreCase);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                Register(name, (IDirectiveHandler)Activator.CreateInstance(type)!);
            }
        }
    }

    public bool TryGet(string name, out IDirectiveHandler handler) =>
        _handlers.TryGetValue(name, out handler!);
}
