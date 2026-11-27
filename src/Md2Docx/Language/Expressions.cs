namespace Md2Docx.Language;

/// <summary>Выражение языка. Length — длина исходного фрагмента в UTF-16 code units.</summary>
public abstract record Expression(SourcePosition Position, int Length = 0);

public sealed record InvokeExpression(
    string Name,
    DataValue Argument,
    SourcePosition Position,
    bool Inline = false,
    int Length = 0,
    DataValue? InlineStyle = null,
    bool ArgumentResolved = false) : Expression(Position, Length);

public sealed record DefineExpression(
    string Name,
    SignatureNode Signature,
    IReadOnlyList<InvokeExpression> Body,
    SourcePosition Position,
    int Length = 0) : Expression(Position, Length);
