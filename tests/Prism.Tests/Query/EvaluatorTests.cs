using Xunit;
using FluentAssertions;
using Prism.Core.Indexing;
using Prism.Core.Parsing;
using Prism.Core.Query;

namespace Prism.Tests.Query;

public sealed class EvaluatorTests
{
    private static LogIndex BuildIndex(params string[] jsonLines)
    {
        var parser = new JsonLinesParser();
        var idx    = new LogIndex();
        for (var i = 0; i < jsonLines.Length; i++)
        {
            var entry = parser.Parse(jsonLines[i], i + 1);
            if (entry is not null) idx.Add(entry);
        }
        return idx;
    }

    private static LogIndex SampleIndex() => BuildIndex(
        "{\"level\":\"info\", \"service\":\"api\",  \"status\":\"200\", \"msg\":\"ok\"}",
        "{\"level\":\"warn\", \"service\":\"api\",  \"status\":\"429\", \"msg\":\"rate limit\"}",
        "{\"level\":\"error\",\"service\":\"db\",   \"status\":\"500\", \"msg\":\"timeout\"}",
        "{\"level\":\"error\",\"service\":\"db\",   \"status\":\"503\", \"msg\":\"connection refused\"}",
        "{\"level\":\"info\", \"service\":\"cache\",\"status\":\"200\", \"msg\":\"hit\"}"
    );

    //  Filter 

    [Fact]
    public void Filter_ExactMatch_ReturnsCorrectEntries()
    {
        var result = Evaluator.Run("level = \"error\"", SampleIndex());
        result.Entries.Should().HaveCount(2);
        result.Entries.All(e => e["level"] == "error").Should().BeTrue();
    }

    [Fact]
    public void Filter_NotEq_ExcludesValue()
    {
        var result = Evaluator.Run("level != \"info\"", SampleIndex());
        result.Entries.Should().HaveCount(3);
        result.Entries.All(e => e["level"] != "info").Should().BeTrue();
    }

    [Fact]
    public void Filter_Contains_SubstringMatch()
    {
        var result = Evaluator.Run("msg ~ \"time\"", SampleIndex());
        result.Entries.Should().HaveCount(1);
        result.Entries[0]["msg"].Should().Be("timeout");
    }

    [Fact]
    public void Filter_NotContains()
    {
        var result = Evaluator.Run("msg !~ \"limit\"", SampleIndex());
        result.Entries.Should().HaveCount(4);
    }

    [Fact]
    public void Filter_Regex_MatchesPattern()
    {
        var result = Evaluator.Run("msg ~ /time+out/", SampleIndex());
        result.Entries.Should().HaveCount(1);
    }

    [Fact]
    public void Filter_NumericGte_FiltersCorrectly()
    {
        var result = Evaluator.Run("status >= 500", SampleIndex());
        result.Entries.Should().HaveCount(2);
    }

    [Fact]
    public void Filter_AndCombinator()
    {
        var result = Evaluator.Run(
            "level = \"error\" AND service = \"db\"", SampleIndex());
        result.Entries.Should().HaveCount(2);
    }

    [Fact]
    public void Filter_OrCombinator()
    {
        var result = Evaluator.Run(
            "level = \"info\" OR level = \"warn\"", SampleIndex());
        result.Entries.Should().HaveCount(3);
    }

    [Fact]
    public void Filter_NotOperator()
    {
        var result = Evaluator.Run("NOT level = \"error\"", SampleIndex());
        result.Entries.Should().HaveCount(3);
    }

    [Fact]
    public void Filter_MissingField_OnlyNotEqMatches()
    {
        var result = Evaluator.Run("nonexistent = \"x\"", SampleIndex());
        result.Entries.Should().BeEmpty();

        var result2 = Evaluator.Run("nonexistent != \"x\"", SampleIndex());
        result2.Entries.Should().HaveCount(5);
    }

    [Fact]
    public void Filter_CaseInsensitive()
    {
        var result = Evaluator.Run("level = \"ERROR\"", SampleIndex());
        result.Entries.Should().HaveCount(2);
    }

    //  Select 

    [Fact]
    public void Select_StarReturnsAllFields()
    {
        var result = Evaluator.Run(
            "SELECT * WHERE level = \"error\"", SampleIndex());
        result.Entries.Should().HaveCount(2);
        result.Entries[0]["status"].Should().NotBeNull();
    }

    [Fact]
    public void Select_ProjectedFields_OtherFieldsAbsent()
    {
        var result = Evaluator.Run(
            "SELECT level, msg WHERE level = \"error\"", SampleIndex());
        result.Entries.Should().HaveCount(2);
        result.Entries[0]["level"].Should().NotBeNull();
        result.Entries[0]["service"].Should().BeNull();
    }

    [Fact]
    public void Select_SortByDesc()
    {
        var result = Evaluator.Run("SELECT * SORT BY status DESC", SampleIndex());
        var statuses = result.Entries.Select(e => e["status"]).ToList();
        statuses.Should().BeInDescendingOrder();
    }

    [Fact]
    public void Select_Limit()
    {
        var result = Evaluator.Run("SELECT * LIMIT 2", SampleIndex());
        result.Entries.Should().HaveCount(2);
    }

    [Fact]
    public void Select_SortAndLimit_Combined()
    {
        var result = Evaluator.Run(
            "SELECT * SORT BY status DESC LIMIT 1", SampleIndex());
        result.Entries.Should().HaveCount(1);
        result.Entries[0]["status"].Should().Be("503");
    }

    //  Count 

    [Fact]
    public void Count_Total()
    {
        var result = Evaluator.Run("COUNT", SampleIndex());
        result.TotalCount.Should().Be(5);
        result.IsCount.Should().BeTrue();
    }

    [Fact]
    public void Count_WithFilter()
    {
        var result = Evaluator.Run("COUNT WHERE level = \"error\"", SampleIndex());
        result.TotalCount.Should().Be(2);
    }

    [Fact]
    public void Count_GroupBy()
    {
        var result = Evaluator.Run("COUNT GROUP BY level", SampleIndex());
        result.IsGrouped.Should().BeTrue();
        result.Groups.Should().HaveCount(3);

        var byKey = result.Groups.ToDictionary(g => g.Key, g => g.Count);
        byKey["error"].Should().Be(2);
        byKey["info"].Should().Be(2);
        byKey["warn"].Should().Be(1);
    }

    [Fact]
    public void Count_GroupBy_WithFilter()
    {
        var result = Evaluator.Run(
            "COUNT GROUP BY service WHERE level = \"error\"", SampleIndex());
        result.Groups.Should().HaveCount(1);
        result.Groups[0].Key.Should().Be("db");
        result.Groups[0].Count.Should().Be(2);
    }

    //  Top 

    [Fact]
    public void Top_ReturnsNEntries()
    {
        var result = Evaluator.Run("TOP 3 BY status DESC", SampleIndex());
        result.Entries.Should().HaveCount(3);
    }

    [Fact]
    public void Top_WithFilter()
    {
        var result = Evaluator.Run(
            "TOP 1 BY status DESC WHERE level = \"error\"", SampleIndex());
        result.Entries.Should().HaveCount(1);
        result.Entries[0]["status"].Should().Be("503");
    }
}