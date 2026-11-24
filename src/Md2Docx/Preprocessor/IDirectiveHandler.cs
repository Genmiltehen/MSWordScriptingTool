namespace Md2Docx.Preprocessor;

public interface IDirectiveHandler
{
    /// <summary>Возвращает фрагмент Markdown, которым заменяется директива.</summary>
    string Expand(DirectiveInvocation invocation, PreprocessorContext context);
}
