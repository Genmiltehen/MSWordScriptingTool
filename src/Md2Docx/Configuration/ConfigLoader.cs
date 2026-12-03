using System.Reflection;
using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Evaluation;
using Md2Docx.Language;
using Md2Docx.Rendering;
using Md2Docx;

namespace Md2Docx.Configuration;

/// <summary>Загружает встроенные директивы и стили из сборки с атрибутами конфигурации.</summary>
public static class ConfigLoader
{
    public static ConfigRegistry Load(Assembly? assembly = null)
    {
        var defaultAssembly = typeof(ConfigLoader).Assembly;
        var registry = new ConfigRegistry { SourceAssembly = assembly ?? defaultAssembly };
        var diagnostics = new DiagnosticBag();

        LoadInto(registry, defaultAssembly, diagnostics);
        if (assembly is not null && assembly != defaultAssembly)
        {
            LoadInto(registry, assembly, diagnostics);
        }

        return registry;
    }

    /// <summary>Загружает конфиг только из указанной сборки (без встроенного конфига).</summary>
    public static ConfigRegistry LoadAssembly(Assembly assembly, DiagnosticBag? diagnostics = null)
    {
        var registry = new ConfigRegistry { SourceAssembly = assembly };
        LoadInto(registry, assembly, diagnostics ?? new DiagnosticBag());
        return registry;
    }

    private static void LoadInto(ConfigRegistry registry, Assembly assembly, DiagnosticBag diagnostics)
    {
        foreach (var type in GetConfigTypes(assembly))
        {
            var instance = CreateInstance(type);
            if (instance is IRenderExtension extension)
            {
                registry.RenderExtensions.Add(extension);
            }

            foreach (var attribute in type.GetCustomAttributes<StyleMappingAttribute>())
            {
                registry.Styles[attribute.Key] = attribute.Style;
            }

            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                if (member.GetCustomAttribute<StyleMappingAttribute>() is { } styleAttribute)
                {
                    registry.Styles[styleAttribute.Key] = styleAttribute.Style;
                }
            }

            foreach (var initial in type.GetCustomAttributes<InitialDirectiveAttribute>())
            {
                var parseDiagnostics = new DiagnosticBag();
                var sourceName = $"config:{type.Name}";
                var tokens = new Lexer(initial.Definition, parseDiagnostics, sourceName).Tokenize();
                var expressions = new Parser(tokens, parseDiagnostics, sourceName).Parse();
                if (parseDiagnostics.HasErrors)
                {
                    throw new InvalidOperationException(
                        string.Join(Environment.NewLine, parseDiagnostics.Items.Select(d => d.ToString())));
                }
                registry.InitialDefinitions.AddRange(expressions.OfType<DefineExpression>());
            }

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                foreach (var directive in method.GetCustomAttributes<DirectiveAttribute>())
                {
                    var signature = directive.Signature is null
                        ? new SignatureValue("any")
                        : SignatureParser.FromJsonText(
                            directive.Signature,
                            diagnostics,
                            SourcePosition.Start)
                          ?? new SignatureValue("any");

                    var target = method.IsStatic ? null : instance;
                    if (target is null && !method.IsStatic)
                    {
                        throw new InvalidOperationException(
                            $"Директива «{directive.Name}» объявлена в нестатическом классе без конструктора по умолчанию.");
                    }
                    var parameters = method.GetParameters();
                    Func<BuilderContext, DataValue, bool, InlineTextStyle?, object?> handler = parameters.Length switch
                    {
                        2 => (ctx, arg, _, _) => method.Invoke(target, [ctx, arg]),
                        3 when parameters[2].ParameterType == typeof(bool) =>
                            (ctx, arg, inline, _) => method.Invoke(target, [ctx, arg, inline]),
                        4 when parameters[2].ParameterType == typeof(bool)
                               && parameters[3].ParameterType == typeof(InlineTextStyle) =>
                            (ctx, arg, inline, style) => method.Invoke(target, [ctx, arg, inline, style]),
                        _ => throw new InvalidOperationException(
                            $"Директива «{directive.Name}» должна принимать (BuilderContext, DataValue); "
                            + "устаревшие перегрузки с bool inline и InlineTextStyle тоже поддерживаются.")
                    };
                    registry.Directives.Add(new DirectiveRegistration(
                        directive.Name,
                        signature,
                        handler));
                }

                foreach (var directiveValue in method.GetCustomAttributes<DirectiveValueAttribute>())
                {
                    var signature = directiveValue.Signature is null
                        ? new SignatureValue("any")
                        : SignatureParser.FromJsonText(
                            directiveValue.Signature,
                            diagnostics,
                            SourcePosition.Start)
                          ?? new SignatureValue("any");

                    var target = method.IsStatic ? null : instance;
                    if (target is null && !method.IsStatic)
                    {
                        throw new InvalidOperationException(
                            $"Value-директива «{directiveValue.Name}» объявлена в нестатическом классе без конструктора по умолчанию.");
                    }

                    var valueParameters = method.GetParameters();
                    if (valueParameters.Length != 2
                        || valueParameters[0].ParameterType != typeof(BuilderContext)
                        || valueParameters[1].ParameterType != typeof(DataValue))
                    {
                        throw new InvalidOperationException(
                            $"Value-директива «{directiveValue.Name}» должна принимать (BuilderContext, DataValue).");
                    }

                    registry.ValueDirectives.Add(new DirectiveValueRegistration(
                        directiveValue.Name,
                        signature,
                        (ctx, arg) => method.Invoke(target, [ctx, arg]) switch
                        {
                            null => null,
                            DataValue data => data,
                            string text => new StringValue(text),
                            var other => new StringValue(other.ToString() ?? string.Empty)
                        }));
                }

                if (method.GetCustomAttribute<StyleProviderAttribute>() is not null)
                {
                    var target = method.IsStatic ? null : instance;
                    var result = method.Invoke(target, null);
                    var styles = result switch
                    {
                        Style single => [single],
                        IEnumerable<Style> many => many,
                        null => [],
                        _ => throw new InvalidOperationException(
                            $"StyleProvider «{method.Name}» должен возвращать Style или IEnumerable<Style>.")
                    };
                    foreach (var style in styles)
                    {
                        if (string.IsNullOrWhiteSpace(style.StyleId?.Value))
                        {
                            throw new InvalidOperationException(
                                $"StyleProvider «{method.Name}» вернул стиль без StyleId.");
                        }
                        registry.StyleDefinitions[style.StyleId.Value!] = style;
                    }
                }

                if (method.GetCustomAttribute<TextHandlerAttribute>() is not null)
                {
                    var target = method.IsStatic ? null : instance;
                    if (target is null && !method.IsStatic)
                    {
                        throw new InvalidOperationException(
                            "TextHandler объявлен в нестатическом классе без конструктора по умолчанию.");
                    }
                    registry.TextHandlers.Add((run, ctx) =>
                        (TextRun)(method.Invoke(target, [run, ctx])
                                  ?? throw new InvalidOperationException("TextHandler вернул null.")));
                }
            }
        }
    }

    private static IEnumerable<Type> GetConfigTypes(Assembly assembly)
    {
        IEnumerable<Type> types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t is not null).Cast<Type>();
        }

        return types.Where(t => t.GetCustomAttribute<DocsrcConfigAttribute>() is not null);
    }

    private static object? CreateInstance(Type type)
    {
        if (type.IsAbstract && type.IsSealed)
        {
            return null; // статический класс
        }
        return Activator.CreateInstance(type)
               ?? throw new InvalidOperationException($"Не удалось создать экземпляр конфига {type.FullName}.");
    }
}
