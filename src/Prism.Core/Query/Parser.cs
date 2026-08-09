namespace Prism.Core.Query;

/// <summary>
/// Recursive-descent parser for PQL.
///
/// Grammar (simplified):
///   query        = select-query | count-query | top-query | filter-query
///   select-query = SELECT field-list [WHERE expr] [SORT BY field [ASC|DESC]] [LIMIT number]
///   count-query  = COUNT [GROUP BY field] [WHERE expr]
///   top-query    = TOP number BY field [ASC|DESC] [WHERE expr]
///   filter-query = expr
///   expr         = or-expr
///   or-expr      = and-expr { OR and-expr }
///   and-expr     = not-expr { AND not-expr }
///   not-expr     = NOT not-expr | primary
///   primary      = LPAREN expr RPAREN | compare
///   compare      = identifier op value
/// </summary>
public sealed class Parser
{
    private readonly IReadOnlyList<Token> _tokens;
    private int _pos;

    public Parser(IReadOnlyList<Token> tokens) => _tokens = tokens;

    public static Query Parse(string input)
    {
        var tokens = new Lexer(input).Tokenize();
        return new Parser(tokens).ParseQuery();
    }

    // Query dispatch

    public Query ParseQuery()
    {
        Query query;

        if (Peek().Type == TokenType.Select)
            query = ParseSelect();
        else if (Peek().Type == TokenType.Count)
            query = ParseCount();
        else if (Peek().Type == TokenType.Top)
            query = ParseTop();
        else
            query = ParseFilter();

        Expect(TokenType.Eof);
        return query;
    }
    // SELECT field-list [WHERE expr] [SORT BY field [ASC|DESC]] [LIMIT number]
    private SelectQuery ParseSelect()
    {
        Consume(TokenType.Select);
        var fields = ParseFieldList();

        Expression? filter = null;
        if (Match(TokenType.Where)) filter = ParseExpr();

        string? sortField = null;
        var     sortDesc  = false;
        if (Match(TokenType.SortBy))
        {
            Expect(TokenType.By);
            sortField = ExpectIdentifier();
            sortDesc  = Match(TokenType.Desc);
            if (!sortDesc) Match(TokenType.Asc); // optional ASC
        }

        int? limit = null;
        if (Match(TokenType.Limit))
            limit = (int)ExpectNumber();

        return new SelectQuery(fields, filter, sortField, sortDesc, limit);
    }

    // COUNT [GROUP BY field] [WHERE expr]
    private CountQuery ParseCount()
    {
        Consume(TokenType.Count);

        string? groupBy = null;
        if (Match(TokenType.GroupBy))
        {
            Expect(TokenType.By);
            groupBy = ExpectIdentifier();
        }

        Expression? filter = null;
        if (Match(TokenType.Where)) filter = ParseExpr();

        return new CountQuery(filter, groupBy);
    }

    // TOP number BY field [ASC|DESC] [WHERE expr]
    private TopQuery ParseTop()
    {
        Consume(TokenType.Top);
        var n       = (int)ExpectNumber();
        Expect(TokenType.By);
        var byField = ExpectIdentifier();
        var desc    = Match(TokenType.Desc);
        if (!desc) Match(TokenType.Asc);

        Expression? filter = null;
        if (Match(TokenType.Where)) filter = ParseExpr();

        return new TopQuery(n, byField, desc, filter);
    }

    private FilterQuery ParseFilter() => new(ParseExpr());

    // ── Expression parsing (precedence climbing) ──────────────────

    private Expression ParseExpr() => ParseOr();

    private Expression ParseOr()
    {
        var left = ParseAnd();
        while (Peek().Is(TokenType.Or))
        {
            Advance();
            var right = ParseAnd();
            left = new BinaryExpr(left, TokenType.Or, right);
        }
        return left;
    }

    private Expression ParseAnd()
    {
        var left = ParseNot();
        while (Peek().Is(TokenType.And))
        {
            Advance();
            var right = ParseNot();
            left = new BinaryExpr(left, TokenType.And, right);
        }
        return left;
    }

    private Expression ParseNot()
    {
        if (Peek().Is(TokenType.Not))
        {
            Advance();
            return new UnaryExpr(TokenType.Not, ParseNot());
        }
        return ParsePrimary();
    }

    private Expression ParsePrimary()
    {
        if (Match(TokenType.LParen))
        {
            var expr = ParseExpr();
            Expect(TokenType.RParen);
            return expr;
        }
        return ParseCompare();
    }

    private CompareExpr ParseCompare()
    {
        var field = ExpectIdentifier();
        var op    = ExpectOperator();
        var value = ParseValue();
        return new CompareExpr(field, op, value);
    }

    // ── Value ─────────────────────────────────────────────────────

    private QueryValue ParseValue()
    {
        var tok = Peek();
        return tok.Type switch
        {
            TokenType.String     => new StringValue(Advance().Raw),
            TokenType.Number     => new NumberValue(double.Parse(Advance().Raw)),
            TokenType.Regex      => new RegexValue(Advance().Raw),
            TokenType.Identifier => new StringValue(Advance().Raw), // bare word
            _ => throw new ParseException(
                $"Expected a value (string, number, or regex) but got '{tok.Raw}'",
                tok.Position),
        };
    }

    // ── Field list ────────────────────────────────────────────────

    private IReadOnlyList<string> ParseFieldList()
    {
        var fields = new List<string>();

        if (Peek().Is(TokenType.Star)) { Advance(); return fields; } // * = empty = all

        fields.Add(ExpectIdentifier());
        while (Match(TokenType.Comma))
            fields.Add(ExpectIdentifier());

        return fields;
    }

    // ── Token helpers ─────────────────────────────────────────────

    private Token Peek() => _tokens[_pos];

    private Token Advance()
    {
        var t = _tokens[_pos];
        if (t.Type != TokenType.Eof) _pos++;
        return t;
    }

    private bool Match(TokenType type)
    {
        if (!Peek().Is(type)) return false;
        Advance();
        return true;
    }

    private void Consume(TokenType type) => Expect(type);

    private Token Expect(TokenType type)
    {
        var tok = Peek();
        if (tok.Type != type)
            throw new ParseException(
                $"Expected {type} but got {tok.Type} ('{tok.Raw}')", tok.Position);
        return Advance();
    }

    private string ExpectIdentifier()
    {
        var tok = Peek();
        // Allow keywords to double as field names when in field position
        if (tok.Type == TokenType.Identifier ||
            tok.Type == TokenType.By         ||
            tok.Type == TokenType.Asc        ||
            tok.Type == TokenType.Desc)
            return Advance().Raw;
        throw new ParseException(
            $"Expected field name but got '{tok.Raw}'", tok.Position);
    }

    private double ExpectNumber()
    {
        var tok = Expect(TokenType.Number);
        return double.Parse(tok.Raw);
    }

    private TokenType ExpectOperator()
    {
        var tok = Peek();
        if (tok.Type is TokenType.Eq or TokenType.NotEq or
                        TokenType.Gt or TokenType.Gte or
                        TokenType.Lt or TokenType.Lte or
                        TokenType.Contains or TokenType.NotContains or
                        TokenType.StartsWith)
            return Advance().Type;
        throw new ParseException(
            $"Expected comparison operator but got '{tok.Raw}'", tok.Position);
    }
}