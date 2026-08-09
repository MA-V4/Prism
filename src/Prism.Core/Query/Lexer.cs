namespace Prism.Core.Query;

/// <summary>
/// Tokenises a PQL query string into a flat list of tokens.
///
/// PQL examples:
///   level = "error"
///   level = "error" AND service ~ "api"
///   SELECT level, message WHERE status >= 500 SORT BY timestamp DESC LIMIT 20
///   COUNT GROUP BY service
///   TOP 10 BY timestamp WHERE level = "error"
/// </summary>
public sealed class Lexer
{
    private readonly string _input;
    private int    _pos;
    private readonly List<Token> _tokens = [];

    private static readonly Dictionary<string, TokenType> Keywords =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["AND"]    = TokenType.And,
            ["OR"]     = TokenType.Or,
            ["NOT"]    = TokenType.Not,
            ["SELECT"] = TokenType.Select,
            ["WHERE"]  = TokenType.Where,
            ["SORT"]   = TokenType.SortBy,   // SORT (BY consumed next)
            ["LIMIT"]  = TokenType.Limit,
            ["COUNT"]  = TokenType.Count,
            ["GROUP"]  = TokenType.GroupBy,  // GROUP (BY consumed next)
            ["TOP"]    = TokenType.Top,
            ["BY"]     = TokenType.By,
            ["ASC"]    = TokenType.Asc,
            ["DESC"]   = TokenType.Desc,
        };

    public Lexer(string input) => _input = input ?? string.Empty;

    /// <summary>Tokenise the full input and return the token list.</summary>
    public IReadOnlyList<Token> Tokenize()
    {
        _pos = 0;
        _tokens.Clear();

        while (_pos < _input.Length)
        {
            SkipWhitespace();
            if (_pos >= _input.Length) break;

            var start = _pos;
            var ch    = _input[_pos];

            // Numbers
            if (char.IsDigit(ch) || (ch == '-' && Peek(1) is char n && char.IsDigit(n)))
            {
                _tokens.Add(ReadNumber(start));
                continue;
            }

            // Identifiers and keywords
            if (char.IsLetter(ch) || ch == '_')
            {
                _tokens.Add(ReadIdentifierOrKeyword(start));
                continue;
            }

            // Quoted strings
            if (ch is '"' or '\'')
            {
                _tokens.Add(ReadString(start));
                continue;
            }

            // Regex literals /pattern/
            if (ch == '/')
            {
                _tokens.Add(ReadRegex(start));
                continue;
            }

            // Operators and punctuation
            _tokens.Add(ReadOperator(start));
        }

        _tokens.Add(new Token(TokenType.Eof, string.Empty, _pos));
        return _tokens;
    }

    // ── Readers ───────────────────────────────────────────────────

    private Token ReadNumber(int start)
    {
        if (_input[_pos] == '-') _pos++;
        while (_pos < _input.Length && char.IsDigit(_input[_pos])) _pos++;
        if (_pos < _input.Length && _input[_pos] == '.')
        {
            _pos++;
            while (_pos < _input.Length && char.IsDigit(_input[_pos])) _pos++;
        }
        return new Token(TokenType.Number, _input[start.._pos], start);
    }

    private Token ReadIdentifierOrKeyword(int start)
    {
        // Identifiers allow letters, digits, underscores, and dots (for nested fields)
        while (_pos < _input.Length &&
               (char.IsLetterOrDigit(_input[_pos]) || _input[_pos] is '_' or '.'))
            _pos++;

        var raw = _input[start.._pos];
        var type = Keywords.TryGetValue(raw, out var kw) ? kw : TokenType.Identifier;
        return new Token(type, raw, start);
    }

    private Token ReadString(int start)
    {
        var quote = _input[_pos++]; // consume opening quote
        var sb    = new System.Text.StringBuilder();
        while (_pos < _input.Length && _input[_pos] != quote)
        {
            if (_input[_pos] == '\\' && _pos + 1 < _input.Length)
            {
                _pos++;
                sb.Append(_input[_pos] switch
                {
                    'n'  => '\n',
                    't'  => '\t',
                    'r'  => '\r',
                    '\\' => '\\',
                    '"'  => '"',
                    '\'' => '\'',
                    var c => c,
                });
            }
            else
            {
                sb.Append(_input[_pos]);
            }
            _pos++;
        }
        if (_pos >= _input.Length)
            throw new LexerException("Unterminated string literal", start);
        _pos++; // consume closing quote
        return new Token(TokenType.String, sb.ToString(), start);
    }

    private Token ReadRegex(int start)
    {
        _pos++; // consume opening /
        var sb = new System.Text.StringBuilder();
        while (_pos < _input.Length && _input[_pos] != '/')
        {
            if (_input[_pos] == '\\' && _pos + 1 < _input.Length)
            {
                sb.Append('\\');
                _pos++;
                sb.Append(_input[_pos]);
            }
            else
            {
                sb.Append(_input[_pos]);
            }
            _pos++;
        }
        if (_pos >= _input.Length)
            throw new LexerException("Unterminated regex literal", start);
        _pos++; // consume closing /
        return new Token(TokenType.Regex, sb.ToString(), start);
    }

    private Token ReadOperator(int start)
    {
        var ch   = _input[_pos++];
        var next = _pos < _input.Length ? _input[_pos] : '\0';

        return (ch, next) switch
        {
            ('!', '=') => Consume(TokenType.NotEq,       "!=", start),
            ('!', '~') => Consume(TokenType.NotContains, "!~", start),
            ('!', _)   => new Token(TokenType.Not, "!", start),
            ('>', '=') => Consume(TokenType.Gte, ">=", start),
            ('>', _)   => new Token(TokenType.Gt,  ">", start),
            ('<', '=') => Consume(TokenType.Lte, "<=", start),
            ('<', _)   => new Token(TokenType.Lt,  "<", start),
            ('=', _)   => new Token(TokenType.Eq,  "=", start),
            ('~', _)   => new Token(TokenType.Contains, "~", start),
            ('^', '=') => Consume(TokenType.StartsWith, "^=", start),
            ('&', '&') => Consume(TokenType.And, "&&", start),
            ('|', '|') => Consume(TokenType.Or,  "||", start),
            (',', _)   => new Token(TokenType.Comma,  ",", start),
            ('*', _)   => new Token(TokenType.Star,   "*", start),
            ('(', _)   => new Token(TokenType.LParen, "(", start),
            (')', _)   => new Token(TokenType.RParen, ")", start),
            _          => throw new LexerException($"Unexpected character '{ch}'", start),
        };
    }

    // ── Helpers ───────────────────────────────────────────────────

    private Token Consume(TokenType type, string raw, int start)
    {
        _pos++; // consume the second character
        return new Token(type, raw, start);
    }

    private void SkipWhitespace()
    {
        while (_pos < _input.Length && char.IsWhiteSpace(_input[_pos])) _pos++;
    }

    private char? Peek(int offset = 1)
    {
        var i = _pos + offset;
        return i < _input.Length ? _input[i] : null;
    }
}