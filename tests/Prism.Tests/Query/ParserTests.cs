using Xunit;
using FluentAssertions;
using Prism.Core.Query;

namespace Prism.Tests.Query;

public sealed class ParserTests
{
    // Filter queries

    [Fact]
    public void SimpleEq_ProducesCompareExpr()
    {
        var q = (FilterQuery)Parser.Parse("level = \"error\"");
        var c = (CompareExpr)q.Filter;
        c.Field.Should().Be("level");
        c.Operator.Should().Be(TokenType.Eq);
        c.Value.Should().Be(new StringValue("error"));
    }

    [Fact]
    public void NumericComparison_NumberValue()
    {
        var q = (FilterQuery)Parser.Parse("status >= 500");
        var c = (CompareExpr)q.Filter;
        c.Field.Should().Be("status");
        c.Operator.Should().Be(TokenType.Gte);
        c.Value.Should().Be(new NumberValue(500));
    }

    [Fact]
    public void ContainsOperator_Recognised()
    {
        var q = (FilterQuery)Parser.Parse("message ~ \"timeout\"");
        var c = (CompareExpr)q.Filter;
        c.Operator.Should().Be(TokenType.Contains);
    }

    [Fact]
    public void RegexValue_Recognised()
    {
        var q = (FilterQuery)Parser.Parse("message ~ /time+out/");
        var c = (CompareExpr)q.Filter;
        c.Value.Should().Be(new RegexValue("time+out"));
    }

    [Fact]
    public void AndExpression_ProducesBinaryExpr()
    {
        var q = (FilterQuery)Parser.Parse("level = \"error\" AND service = \"api\"");
        var b = (BinaryExpr)q.Filter;
        b.Operator.Should().Be(TokenType.And);
        b.Left.Should().BeOfType<CompareExpr>();
        b.Right.Should().BeOfType<CompareExpr>();
    }

    [Fact]
    public void OrExpression_LowerPrecedenceThanAnd()
    {
        // a AND b OR c should parse as (a AND b) OR c
        var q = (FilterQuery)Parser.Parse(
            "a = \"x\" AND b = \"y\" OR c = \"z\"");
        var top = (BinaryExpr)q.Filter;
        top.Operator.Should().Be(TokenType.Or);
        top.Left.Should().BeOfType<BinaryExpr>()
            .Which.Operator.Should().Be(TokenType.And);
    }

    [Fact]
    public void NotExpression_WrapsOperand()
    {
        var q = (FilterQuery)Parser.Parse("NOT level = \"debug\"");
        var u = (UnaryExpr)q.Filter;
        u.Operator.Should().Be(TokenType.Not);
        u.Operand.Should().BeOfType<CompareExpr>();
    }

    [Fact]
    public void Parentheses_OverridePrecedence()
    {
        // (a OR b) AND c - AND should be at the top
        var q = (FilterQuery)Parser.Parse(
            "(level = \"error\" OR level = \"warn\") AND service = \"api\"");
        var top = (BinaryExpr)q.Filter;
        top.Operator.Should().Be(TokenType.And);
        top.Left.Should().BeOfType<BinaryExpr>()
            .Which.Operator.Should().Be(TokenType.Or);
    }

    [Fact]
    public void NestedField_DotNotation()
    {
        var q = (FilterQuery)Parser.Parse("http.status = 200");
        var c = (CompareExpr)q.Filter;
        c.Field.Should().Be("http.status");
    }

    //  SELECT queries 

    [Fact]
    public void Select_StarFields_EmptyList()
    {
        var q = (SelectQuery)Parser.Parse("SELECT * WHERE level = \"error\"");
        q.Fields.Should().BeEmpty();
        q.Filter.Should().NotBeNull();
    }

    [Fact]
    public void Select_NamedFields()
    {
        var q = (SelectQuery)Parser.Parse("SELECT level, message, service");
        q.Fields.Should().BeEquivalentTo(["level", "message", "service"]);
        q.Filter.Should().BeNull();
    }

    [Fact]
    public void Select_WithSortAndLimit()
    {
        var q = (SelectQuery)Parser.Parse(
            "SELECT level, message WHERE level = \"error\" SORT BY timestamp DESC LIMIT 20");
        q.Fields.Should().HaveCount(2);
        q.SortField.Should().Be("timestamp");
        q.SortDesc.Should().BeTrue();
        q.Limit.Should().Be(20);
    }

    [Fact]
    public void Select_SortAsc_SortDescFalse()
    {
        var q = (SelectQuery)Parser.Parse("SELECT * SORT BY ts ASC");
        q.SortDesc.Should().BeFalse();
        q.SortField.Should().Be("ts");
    }

    //  COUNT queries 

    [Fact]
    public void Count_WithFilter()
    {
        var q = (CountQuery)Parser.Parse("COUNT WHERE level = \"error\"");
        q.Filter.Should().NotBeNull();
        q.GroupByField.Should().BeNull();
    }

    [Fact]
    public void Count_GroupBy()
    {
        var q = (CountQuery)Parser.Parse("COUNT GROUP BY service");
        q.GroupByField.Should().Be("service");
        q.Filter.Should().BeNull();
    }

    [Fact]
    public void Count_GroupBy_WithFilter()
    {
        var q = (CountQuery)Parser.Parse(
            "COUNT GROUP BY level WHERE service = \"api\"");
        q.GroupByField.Should().Be("level");
        q.Filter.Should().NotBeNull();
    }

    [Fact]
    public void Count_Bare_NoFilterNoGroup()
    {
        var q = (CountQuery)Parser.Parse("COUNT");
        q.Filter.Should().BeNull();
        q.GroupByField.Should().BeNull();
    }

    //  TOP queries 

    [Fact]
    public void Top_Basic()
    {
        var q = (TopQuery)Parser.Parse("TOP 10 BY timestamp");
        q.N.Should().Be(10);
        q.ByField.Should().Be("timestamp");
        q.Filter.Should().BeNull();
    }

    [Fact]
    public void Top_WithDescAndFilter()
    {
        var q = (TopQuery)Parser.Parse(
            "TOP 5 BY latency DESC WHERE service = \"api\"");
        q.N.Should().Be(5);
        q.ByField.Should().Be("latency");
        q.Desc.Should().BeTrue();
        q.Filter.Should().NotBeNull();
    }

    //  Error cases 

    [Fact]
    public void MissingValue_ThrowsParseException()
    {
        var act = () => Parser.Parse("level =");
        act.Should().Throw<ParseException>();
    }

    [Fact]
    public void UnclosedParen_ThrowsParseException()
    {
        var act = () => Parser.Parse("(level = \"error\"");
        act.Should().Throw<ParseException>();
    }

    [Fact]
    public void UnexpectedToken_ThrowsParseException()
    {
        var act = () => Parser.Parse("= error");
        act.Should().Throw<ParseException>();
    }
}