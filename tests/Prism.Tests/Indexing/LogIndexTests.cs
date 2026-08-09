using Xunit;
using FluentAssertions;
using Prism.Core.Indexing;
using Prism.Core.Parsing;

namespace Prism.Tests.Indexing;

public sealed class LogIndexTests
{
    private static LogEntry Make(long line, params (string k, string v)[] fields) =>
        new()
        {
            LineNumber = line,
            RawLine    = string.Join(" ", fields.Select(f => $"{f.k}={f.v}")),
            Fields     = fields.ToDictionary(
                f => f.k, f => f.v, StringComparer.OrdinalIgnoreCase),
        };

    [Fact]
    public void Add_ThenCount_IsCorrect()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("level", "info")));
        idx.Add(Make(2, ("level", "error")));
        idx.Count.Should().Be(2);
    }

    [Fact]
    public void GetByExact_ReturnsOnlyMatchingEntries()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("level", "info"),  ("service", "api")));
        idx.Add(Make(2, ("level", "error"), ("service", "db")));
        idx.Add(Make(3, ("level", "info"),  ("service", "db")));

        var errors = idx.GetByExact("level", "error").ToList();
        errors.Should().HaveCount(1);
        errors[0].LineNumber.Should().Be(2);

        var infos = idx.GetByExact("level", "info").ToList();
        infos.Should().HaveCount(2);
    }

    [Fact]
    public void GetByExact_MissingField_ReturnsEmpty()
        => new LogIndex().GetByExact("nonexistent", "val").Should().BeEmpty();

    [Fact]
    public void GetByExact_MissingValue_ReturnsEmpty()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("level", "info")));
        idx.GetByExact("level", "warn").Should().BeEmpty();
    }

    [Fact]
    public void GetByContains_CaseInsensitive()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("msg", "Connection timeout occurred")));
        idx.Add(Make(2, ("msg", "User login success")));
        idx.Add(Make(3, ("msg", "TIMEOUT retry 3")));

        var results = idx.GetByContains("msg", "timeout").ToList();
        results.Should().HaveCount(2);
    }

    [Fact]
    public void GetByPrefix_MatchesStart()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("path", "/api/users")));
        idx.Add(Make(2, ("path", "/api/orders")));
        idx.Add(Make(3, ("path", "/health")));

        var results = idx.GetByPrefix("path", "/api").ToList();
        results.Should().HaveCount(2);
    }

    [Fact]
    public void GetByNumericRange_FiltersCorrectly()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("status", "200")));
        idx.Add(Make(2, ("status", "404")));
        idx.Add(Make(3, ("status", "500")));
        idx.Add(Make(4, ("status", "503")));

        var serverErrors = idx.GetByNumericRange("status", 500, null).ToList();
        serverErrors.Should().HaveCount(2);

        var success = idx.GetByNumericRange("status", 200, 299).ToList();
        success.Should().HaveCount(1);
    }

    [Fact]
    public void GetValues_ReturnsAllDistinctValues()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("level", "info")));
        idx.Add(Make(2, ("level", "error")));
        idx.Add(Make(3, ("level", "info")));

        idx.GetValues("level").Should().BeEquivalentTo(["info", "error"]);
    }

    [Fact]
    public void Fields_ContainsAllSeenFieldNames()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("level", "info"), ("service", "api")));
        idx.Add(Make(2, ("level", "error"), ("host", "web-01")));

        idx.Fields.Should().Contain(["level", "service", "host"]);
    }

    [Fact]
    public void GetStats_CountsCorrect()
    {
        var idx = new LogIndex();
        idx.Add(Make(1, ("level", "info")));
        idx.Add(Make(2, ("level", "info")));
        idx.Add(Make(3, ("level", "error")));

        var stats = idx.GetStats("level");
        stats.TotalEntries.Should().Be(3);
        stats.UniqueValues.Should().Be(2);
        stats.TopValues[0].Value.Should().Be("info");
        stats.TopValues[0].Count.Should().Be(2);
    }

    [Fact]
    public void GetStats_MissingField_ReturnsEmpty()
    {
        var stats = new LogIndex().GetStats("nonexistent");
        stats.TotalEntries.Should().Be(0);
        stats.UniqueValues.Should().Be(0);
    }

    [Fact]
    public void AddRange_LoadsFromReader()
    {
        var parser  = new JsonLinesParser();
        var entries = new[]
        {
            """{"level":"info","service":"api"}""",
            """{"level":"error","service":"db"}""",
            """{"level":"warn","service":"api"}""",
        }.Select((line, i) => parser.Parse(line, i + 1)!);

        var idx = new LogIndex();
        idx.AddRange(entries);

        idx.Count.Should().Be(3);
        idx.GetByExact("service", "api").Should().HaveCount(2);
    }
}