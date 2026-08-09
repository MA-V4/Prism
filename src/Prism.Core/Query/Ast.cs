namespace Prism.Core.Query;

// ── Values ────────────────────────────────────────────────────────

public abstract record QueryValue;
public sealed record StringValue(string Value)   : QueryValue;
public sealed record NumberValue(double Value)   : QueryValue;
public sealed record RegexValue(string Pattern)  : QueryValue;

// ── Expressions ───────────────────────────────────────────────────

public abstract record Expression;

public sealed record CompareExpr(
    string     Field,
    TokenType  Operator,
    QueryValue Value
) : Expression;

public sealed record BinaryExpr(
    Expression Left,
    TokenType  Operator,   // And | Or
    Expression Right
) : Expression;

public sealed record UnaryExpr(
    TokenType  Operator,   // Not
    Expression Operand
) : Expression;

// ── Query root types ──────────────────────────────────────────────

public abstract record Query;

/// <summary>Bare filter: level = "error" AND service ~ "api"</summary>
public sealed record FilterQuery(Expression Filter) : Query;

/// <summary>SELECT level, message WHERE ... SORT BY timestamp DESC LIMIT 50</summary>
public sealed record SelectQuery(
    IReadOnlyList<string> Fields,   // empty list means *
    Expression?           Filter,
    string?               SortField,
    bool                  SortDesc,
    int?                  Limit
) : Query;

/// <summary>COUNT WHERE ... / COUNT GROUP BY field</summary>
public sealed record CountQuery(
    Expression? Filter,
    string?     GroupByField
) : Query;

/// <summary>TOP 10 BY timestamp WHERE ...</summary>
public sealed record TopQuery(
    int         N,
    string      ByField,
    bool        Desc,
    Expression? Filter
) : Query;