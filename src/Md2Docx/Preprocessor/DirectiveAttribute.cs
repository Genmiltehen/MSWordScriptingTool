namespace Md2Docx.Preprocessor;

/// <summary>Регистрирует класс-обработчик под именем директивы.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DirectiveAttribute : Attribute
{
    public string Name { get; }

    public DirectiveAttribute(string name)
    {
        Name = name;
    }
}
