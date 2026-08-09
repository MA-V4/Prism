using Xunit;
using FluentAssertions;
using Prism.Core.Indexing;
using Prism.Core.Parsing;
using Prism.Core.Query;

namespace Prism.Tests.Integration;

public sealed class EndToEndTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    private static readonly string[] SampleLog =
    [
        """{"level":"info", "service":"api",  "status":"200","msg":"ok",              "ts":"2026-01-01T10:00:00Z"}""",
        """{"level":"warn", "service":"api",  "status":"429","msg":"rate limited",    "ts":"2026-01-01T10:00:01Z"}""",
        """{"level":"error","service":"db",   "status":"500","msg":"timeout",         "ts":"2026-01-01T10:00:02Z"}""",
        """{"level":"error","service":"db",   "status":"503","msg":"disk full",       "ts":"2026-01-01T10:00:03Z"}""",
        """{"level":"info", "service":"cache","status":"200","msg":"cache hit",       "ts":"2026-01-01T10:00:04Z"}""",
        """{"level":"debug","service":"api",  "status":"200","msg":"health check ok", "ts":"2026-01-01T10:00:05Z"}""",
    ];

    private readonly LogIndex _index;

    public EndToEndTests()
    {
        File.WriteAllLines(_path, SampleLog);
        var entries = new LogReader().ReadAll(_path);
        _index = new LogIndex();
        _index.AddRange(entries);
    }

    public void Dispose() => File.Delete(_path);

    //  File → index 

    [Fact]
    public void FileRead_AllEntriesIndexed()
        => _index.Count.Should().Be(6);

    [Fact]
    public void Fields_AllPresent()
        => _index.Fields.Should().Contain(["level", "service", "status", "msg", "ts"]);

    // ── Filter queries ────────────────────────────────────────────

    [Fact]
    public void Filter_ByLevel_ReturnsCorrectCount()
        => Evaluator.Run("level = \"error\"", _index).Entries.Should().HaveCount(2);

    [Fact]
    public void Filter_ByServiceAndLevel()
    {
        var result = Evaluator.Run("service = \"db\" AND level = \"error\"", _index);
        result.Entries.Should().HaveCount(2);
        result.Entries.All(e => e["service"] == "db").Should().BeTrue();
    }

    [Fact]
    public void Filter_NotOperator_ExcludesDebug()
    {
        var result = Evaluator.Run("NOT level = \"debug\"", _index);
        result.Entries.Should().HaveCount(5);
        result.Entries.All(e => e["level"] != "debug").Should().BeTrue();
    }

    [Fact]
    public void Filter_NumericGte_ServerErrors()
    {
        var result = Evaluator.Run("status >= 500", _index);
        result.Entries.Should().HaveCount(2);
    }

    [Fact]
    public void Filter_Contains_SubstringSearch()
    {
        var result = Evaluator.Run("msg ~ \"ok\"", _index);
        result.Entries.Should().HaveCount(2);
        result.Entries.All(e => e["msg"]!.Contains("ok", StringComparison.OrdinalIgnoreCase))
            .Should().BeTrue();
    }

    //  Select queries 

    [Fact]
    public void Select_WithLimit_ReturnsAtMostN()
    {
        var result = Evaluator.Run("SELECT * LIMIT 3", _index);
        result.Entries.Should().HaveCount(3);
    }

    [Fact]
    public void Select_SortByStatusDesc_HighestFirst()
    {
        var result = Evaluator.Run("SELECT * SORT BY status DESC LIMIT 1", _index);
        result.Entries[0]["status"].Should().Be("503");
    }

    [Fact]
    public void Select_ProjectedFields_OnlyRequestedFieldsPresent()
    {
        var result = Evaluator.Run("SELECT level, msg WHERE level = \"error\"", _index);
        result.Entries.Should().HaveCount(2);
        result.Entries[0]["level"].Should().NotBeNull();
        result.Entries[0]["service"].Should().BeNull();
    }

    //  Count queries 

    [Fact]
    public void Count_Total_MatchesIndexSize()
    {
        var result = Evaluator.Run("COUNT", _index);
        result.TotalCount.Should().Be(6);
    }

    [Fact]
    public void Count_WithFilter_CorrectSubset()
    {
        var result = Evaluator.Run("COUNT WHERE service = \"api\"", _index);
        result.TotalCount.Should().Be(3);
    }

    [Fact]
    public void Count_GroupBy_AllGroupsPresent()
    {
        var result = Evaluator.Run("COUNT GROUP BY level", _index);
        var groups = result.Groups.ToDictionary(g => g.Key, g => g.Count);
        groups["error"].Should().Be(2);
        groups["info"].Should().Be(2);
        groups["warn"].Should().Be(1);
        groups["debug"].Should().Be(1);
    }

    // Top queries 

    [Fact]
    public void Top_ByTimestampDesc_NewestFirst()
    {
        var result = Evaluator.Run("TOP 1 BY ts DESC", _index);
        result.Entries.Should().HaveCount(1);
        result.Entries[0]["ts"].Should().Be("2026-01-01T10:00:05Z");
    }

    [Fact]
    public void Top_WithFilter_OnlyMatchingEntries()
    {
        var result = Evaluator.Run("TOP 5 BY status DESC WHERE level = \"error\"", _index);
        result.Entries.Should().HaveCount(2);
        result.Entries.All(e => e["level"] == "error").Should().BeTrue();
    }

    //  Logfmt round-trip 

    [Fact]
    public void LogfmtFile_ParsedAndQueryable()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(tmp, [
                "level=info service=api msg=started",
                "level=error service=db msg=crashed",
                "level=warn service=api msg=slow",
            ]);

            var entries = new LogReader().ReadAll(tmp);
            var idx     = new LogIndex();
            idx.AddRange(entries);

            var result = Evaluator.Run("level = \"error\"", idx);
            result.Entries.Should().HaveCount(1);
            result.Entries[0]["service"].Should().Be("db");
        }
        finally { File.Delete(tmp); }
    }

    //  Apache log round-trip 

    [Fact]
    public void ApacheLog_ParsedAndQueryable()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(tmp, [
                """127.0.0.1 - - [01/Jan/2026:10:00:00 +0000] "GET /api HTTP/1.1" 200 512""",
                """127.0.0.1 - - [01/Jan/2026:10:00:01 +0000] "POST /api HTTP/1.1" 500 128""",
                """127.0.0.1 - - [01/Jan/2026:10:00:02 +0000] "GET /health HTTP/1.1" 404 64""",
            ]);

            var entries = new LogReader().ReadAll(tmp);
            var idx     = new LogIndex();
            idx.AddRange(entries);

            var errors = Evaluator.Run("level = \"error\"", idx);
            errors.Entries.Should().HaveCount(1);
            errors.Entries[0]["status"].Should().Be("500");

            var warns = Evaluator.Run("level = \"warn\"", idx);
            warns.Entries.Should().HaveCount(1);
        }
        finally { File.Delete(tmp); }
    }
}