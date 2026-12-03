namespace Md2Docx.Configuration;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = false)]
public sealed class DocsrcConfigAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class DirectiveAttribute(string name, string? signature = null) : Attribute
{
    public string Name { get; } = name;

    public string? Signature { get; } = signature;
}

/// <summary>
/// Метод-значение директивы: возвращает DataValue без добавления блоков в документ.
/// Используется интерполяцией %{@ИМЯ}.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class DirectiveValueAttribute(string name, string? signature = null) : Attribute
{
    public string Name { get; } = name;

    public string? Signature { get; } = signature;
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = true)]
public sealed class StyleMappingAttribute(string key, string style) : Attribute
{
    public string Key { get; } = key;

    public string Style { get; } = style;
}

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class TextHandlerAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class InitialDirectiveAttribute(string definition) : Attribute
{
    public string Definition { get; } = definition;
}

/// <summary>Метод конфига, возвращающий определения стилей Open XML.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class StyleProviderAttribute : Attribute;
