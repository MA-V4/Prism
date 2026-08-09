namespace Prism.Core.Query;

public sealed record Token(
    TokenType Type,
    string    Raw,      // original text as written
    int       Position  // zero-based offset in the input string
)
{
    public bool Is(TokenType type) => Type == type;

    public override string ToString() => $"{Type}({Raw}) @{Position}";
}