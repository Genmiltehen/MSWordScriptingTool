namespace Md2Docx.Language;

public abstract record Expression(SourcePosition Position);

public sealed record InvokeExpression(
    string Name,
    DataValue Argument,
    SourcePosition Position) : Expression(Position);

public sealed record DefineExpression(
    string Name,
    SignatureNode Signature,
    IReadOnlyList<InvokeExpression> Body,
    SourcePosition Position) : Expression(Position);
