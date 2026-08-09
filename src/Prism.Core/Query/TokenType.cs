namespace Prism.Core.Query
{
    public enum TokenType
    {
        // Literals
        Identifier,
        String,
        Number,
        Regex,

        // Comparison operators
        Eq,
        NotEq,
        Gt,
        Gte,
        Lt,
        Lte,
        Contains,
        NotContains,
        StartsWith,

        // Logical operators
        And,
        Or,
        Not,

        // Keywords
        Select,
        Where,
        SortBy,
        Limit,
        Count,
        GroupBy,
        Top,
        By,
        Asc,
        Desc,

        // Punctuation
        Comma,
        Star,
        LParen,
        RParen,

        // Control
        Eof,
    }
}