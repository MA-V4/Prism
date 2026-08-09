using Xunit;
using FluentAssertions;
using Prism.Core.Query;

namespace Prism.Tests.Query;

public sealed class LexerTests
{
    private static IReadOnlyList<Token> Lex(string input) =>
        new Lexer(input).Tokenize();

    private static TokenType[] Types(string input) =>
        Lex(input).Select(t => t.Type).ToArray();

    //  Simple filters 

    [Fact]
    public void SingleEqFilter_ProducesThreeTokens()
    {
        var tokens = Lex("level = \"error\"");
        tokens.Should().HaveCount(4); // identifier, =, string, eof
        tokens[0].Type.Should().Be(TokenType.Identifier);
        tokens[0].Raw.Should().Be("level");
        tokens[1].Type.Should().Be(TokenType.Eq);
        tokens[2].Type.Should().Be(TokenType.String);
        tokens[2].Raw.Should().Be("error");
        tokens[3].Type.Should().Be(TokenType.Eof);
    }

    [Fact]
    public void AndCombinator_Keyword()
    {
        Types("a = \"x\" AND b = \"y\"")
            .Should().ContainInOrder(
                TokenType.Identifier, TokenType.Eq, TokenType.String,
                TokenType.And,
                TokenType.Identifier, TokenType.Eq, TokenType.String,
                TokenType.Eof);
    }

    [Fact]
    public void SymbolicAndOr_Recognised()
    {
        Types("a = \"x\" && b = \"y\"").Should().Contain(TokenType.And);
        Types("a = \"x\" || b = \"y\"").Should().Contain(TokenType.Or);
    }

    [Fact]
    public void NotOperator_BangOnly()
    {
        var tokens = Lex("!level = \"debug\"");
        tokens[0].Type.Should().Be(TokenType.Not);
    }

    //  Operators 

    [Fact]
    public void AllComparisonOperators_Recognised()
    {
        Types("a = b").Should().Contain(TokenType.Eq);
        Types("a != b").Should().Contain(TokenType.NotEq);
        Types("a > b").Should().Contain(TokenType.Gt);
        Types("a >= b").Should().Contain(TokenType.Gte);
        Types("a < b").Should().Contain(TokenType.Lt);
        Types("a <= b").Should().Contain(TokenType.Lte);
        Types("a ~ b").Should().Contain(TokenType.Contains);
        Types("a !~ b").Should().Contain(TokenType.NotContains);
        Types("a ^= b").Should().Contain(TokenType.StartsWith);
    }

    //  Literals 

    [Fact]
    public void Number_Integer()
    {
        var tokens = Lex("status = 200");
        tokens[2].Type.Should().Be(TokenType.Number);
        tokens[2].Raw.Should().Be("200");
    }

    [Fact]
    public void Number_Float()
    {
        var tokens = Lex("latency > 3.14");
        tokens[2].Type.Should().Be(TokenType.Number);
        tokens[2].Raw.Should().Be("3.14");
    }

    [Fact]
    public void String_SingleQuotes()
    {
        var tokens = Lex("level = 'error'");
        tokens[2].Type.Should().Be(TokenType.String);
        tokens[2].Raw.Should().Be("error");
    }

    [Fact]
    public void String_EscapeSequences()
    {
        var tokens = Lex("msg = \"line\\none\"");
        tokens[2].Raw.Should().Be("line\none");
    }

    [Fact]
    public void Regex_ExtractsPattern()
    {
        var tokens = Lex("msg ~ /time+out/");
        tokens[2].Type.Should().Be(TokenType.Regex);
        tokens[2].Raw.Should().Be("time+out");
    }

    //  Keywords 

    [Fact]
    public void Keywords_CaseInsensitive()
    {
        Types("select level where level = \"error\"")
            .Should().StartWith([TokenType.Select, TokenType.Identifier,
                                 TokenType.Where]);
    }

    [Fact]
    public void AllKeywords_Recognised()
    {
        Types("SELECT WHERE SORT BY LIMIT COUNT GROUP BY TOP ASC DESC AND OR NOT")
            .Should().StartWith([
                TokenType.Select, TokenType.Where, TokenType.SortBy, TokenType.By,
                TokenType.Limit, TokenType.Count, TokenType.GroupBy, TokenType.By,
                TokenType.Top, TokenType.Asc, TokenType.Desc,
                TokenType.And, TokenType.Or, TokenType.Not,
            ]);
    }

    //  Identifiers 

    [Fact]
    public void NestedField_DotNotation()
    {
        var tokens = Lex("http.status = 200");
        tokens[0].Type.Should().Be(TokenType.Identifier);
        tokens[0].Raw.Should().Be("http.status");
    }

    //  Positions 

    [Fact]
    public void Token_PositionIsCorrect()
    {
        var tokens = Lex("level = \"error\"");
        tokens[0].Position.Should().Be(0);  // level
        tokens[1].Position.Should().Be(6);  // =
        tokens[2].Position.Should().Be(8);  // "error"
    }

    // Punctuation

    [Fact]
    public void Comma_Star_Parens_Recognised()
    {
        Types("SELECT a, b, * FROM (x)")
            .Should().Contain(TokenType.Comma)
            .And.Contain(TokenType.Star)
            .And.Contain(TokenType.LParen)
            .And.Contain(TokenType.RParen);
    }

    // Edge cases 

    [Fact]
    public void EmptyInput_OnlyEof()
    {
        Lex("").Should().HaveCount(1);
        Lex("   ").Should().HaveCount(1);
        Lex("")[0].Type.Should().Be(TokenType.Eof);
    }

    [Fact]
    public void UnterminatedString_ThrowsLexerException()
    {
        var act = () => Lex("level = \"error");
        act.Should().Throw<LexerException>();
    }

    [Fact]
    public void UnterminatedRegex_ThrowsLexerException()
    {
        var act = () => Lex("msg ~ /pattern");
        act.Should().Throw<LexerException>();
    }

    [Fact]
    public void ComplexQuery_FullSelectStatement()
    {
        var types = Types(
            "SELECT level, message WHERE level = \"error\" SORT BY timestamp DESC LIMIT 50");
        types.Should().StartWith([
            TokenType.Select,
            TokenType.Identifier, TokenType.Comma,
            TokenType.Identifier,
            TokenType.Where,
            TokenType.Identifier, TokenType.Eq, TokenType.String,
            TokenType.SortBy, TokenType.By, TokenType.Identifier, TokenType.Desc,
            TokenType.Limit, TokenType.Number,
            TokenType.Eof,
        ]);
    }
}