using Xunit;
using FluentAssertions;
using Prism.Core.Streaming;
using Prism.Core.Parsing;

namespace Prism.Tests.Streaming;

public sealed class TailFilterTests
{
    private static LogEntry Make(params (string k, string v)[] fields) =>
        new()
        {
            LineNumber = 1,
            RawLine    = string.Empty,
            Fields     = fields.ToDictionary(f => f.k, f => f.v,
                             StringComparer.OrdinalIgnoreCase),
        };

    [Fact]
    public void NullFilter_MatchesEverything()
    {
        var f = new TailFilter(null);
        f.Matches(Make(("level", "error"))).Should().BeTrue();
        f.Matches(Make(("level", "info"))).Should().BeTrue();
    }

    [Fact]
    public void EmptyFilter_MatchesEverything()
    {
        var f = new TailFilter("   ");
        f.Matches(Make(("level", "info"))).Should().BeTrue();
    }

    [Fact]
    public void ExactMatch_FiltersCorrectly()
    {
        var f = new TailFilter("level = \"error\"");
        f.Matches(Make(("level", "error"))).Should().BeTrue();
        f.Matches(Make(("level", "info"))).Should().BeFalse();
    }

    [Fact]
    public void ContainsMatch_FiltersCorrectly()
    {
        var f = new TailFilter("msg ~ \"timeout\"");
        f.Matches(Make(("msg", "connection timeout"))).Should().BeTrue();
        f.Matches(Make(("msg", "all good"))).Should().BeFalse();
    }

    [Fact]
    public void AndCombinator_BothMustMatch()
    {
        var f = new TailFilter("level = \"error\" AND service = \"db\"");
        f.Matches(Make(("level", "error"), ("service", "db"))).Should().BeTrue();
        f.Matches(Make(("level", "error"), ("service", "api"))).Should().BeFalse();
    }

    [Fact]
    public void NumericComparison_FiltersCorrectly()
    {
        var f = new TailFilter("status >= 500");
        f.Matches(Make(("status", "503"))).Should().BeTrue();
        f.Matches(Make(("status", "200"))).Should().BeFalse();
    }
}