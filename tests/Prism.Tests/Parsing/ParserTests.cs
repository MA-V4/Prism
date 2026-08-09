using Xunit;
using FluentAssertions;
using Prism.Core.Parsing;

namespace Prism.Tests.Parsing;

public sealed class JsonLinesParserTests
{
    private readonly JsonLinesParser _parser = new();

    [Fact]
    public void Sniff_RecognisesJsonObject()
    {
        _parser.Sniff("""{"level":"error"}""").Should().BeTrue();
        _parser.Sniff("level=error").Should().BeFalse();
        _parser.Sniff("").Should().BeFalse();
    }

    [Fact]
    public void Parse_FlatObject_AllFieldsPresent()
    {
        const string line = """{"level":"error","message":"boom","ts":"2026-01-01T00:00:00Z"}""";
        var entry = _parser.Parse(line, 1)!;

        entry.Should().NotBeNull();
        entry["level"].Should().Be("error");
        entry["message"].Should().Be("boom");
        entry["ts"].Should().Be("2026-01-01T00:00:00Z");
        entry.LineNumber.Should().Be(1);
        entry.RawLine.Should().Be(line);
    }

    [Fact]
    public void Parse_NestedObject_FlattenedWithDotNotation()
    {
        var entry = _parser.Parse("""{"http":{"status":200,"method":"GET"}}""", 1)!;

        entry["http.status"].Should().Be("200");
        entry["http.method"].Should().Be("GET");
    }

    [Fact]
    public void Parse_ArrayValue_JoinedAsString()
    {
        var entry = _parser.Parse("""{"tags":["web","prod","v2"]}""", 1)!;
        entry["tags"].Should().Be("web,prod,v2");
    }

    [Fact]
    public void Parse_NullValue_EmptyString()
    {
        var entry = _parser.Parse("""{"service":null}""", 1)!;
        entry["service"].Should().Be(string.Empty);
    }

    [Fact]
    public void Parse_InvalidJson_ReturnsNull()
    {
        _parser.Parse("not json at all", 1).Should().BeNull();
        _parser.Parse("{broken", 1).Should().BeNull();
    }

    [Fact]
    public void Parse_EmptyLine_ReturnsNull()
        => _parser.Parse("", 1).Should().BeNull();

    [Fact]
    public void WellKnownProperties_MappedCorrectly()
    {
        var entry = _parser.Parse(
            """{"level":"warn","message":"slow query","service":"db","timestamp":"2026-06-01T12:00:00Z"}""",
            5)!;

        entry.Level.Should().Be("warn");
        entry.Message.Should().Be("slow query");
        entry.Service.Should().Be("db");
        entry.Timestamp.Should().NotBeNull();
        entry.Timestamp!.Value.Year.Should().Be(2026);
    }
}

public sealed class LogfmtParserTests
{
    private readonly LogfmtParser _parser = new();

    [Fact]
    public void Sniff_RecognisesLogfmt()
    {
        _parser.Sniff("level=error msg=boom").Should().BeTrue();
        _parser.Sniff("""{"level":"error"}""").Should().BeFalse();
    }

    [Fact]
    public void Parse_SimpleKeyValue()
    {
        var entry = _parser.Parse("level=error msg=boom service=api", 1)!;

        entry["level"].Should().Be("error");
        entry["msg"].Should().Be("boom");
        entry["service"].Should().Be("api");
    }

    [Fact]
    public void Parse_QuotedValue_WithSpaces()
    {
        var entry = _parser.Parse("""level=error msg="connection timed out" service=api""", 1)!;
        entry["msg"].Should().Be("connection timed out");
    }

    [Fact]
    public void Parse_QuotedValue_WithEscapedQuote()
    {
        var entry = _parser.Parse("msg=\"she said \\\"hello\\\"\" level=info", 1)!;
        entry["msg"].Should().Be("she said \"hello\"");
    }

    [Fact]
    public void Parse_BareKey_StoredAsTrue()
    {
        var entry = _parser.Parse("verbose level=debug", 1)!;
        entry["verbose"].Should().Be("true");
        entry["level"].Should().Be("debug");
    }

    [Fact]
    public void Parse_EmptyValue_StoredAsEmpty()
    {
        var entry = _parser.Parse("level=error msg=", 1)!;
        entry["msg"].Should().Be(string.Empty);
    }

    [Fact]
    public void Parse_EmptyLine_ReturnsNull()
        => _parser.Parse("", 1).Should().BeNull();

    [Fact]
    public void Parse_LineWithNoFields_ReturnsNull()
        => _parser.Parse("   ", 1).Should().BeNull();
}

public sealed class ApacheLogParserTests
{
    private readonly ApacheLogParser _parser = new();

    private const string CommonLine =
        """127.0.0.1 - frank [10/Oct/2000:13:55:36 -0700] "GET /index.html HTTP/1.1" 200 2326""";

    private const string CombinedLine =
    "127.0.0.1 - - [10/Oct/2000:13:55:36 -0700] \"GET /index.html HTTP/1.1\" 404 512 \"http://example.com\" \"Mozilla/5.0\"";

    [Fact]
    public void Sniff_RecognisesCommonFormat()
    {
        _parser.Sniff(CommonLine).Should().BeTrue();
        _parser.Sniff("""{"level":"error"}""").Should().BeFalse();
    }

    [Fact]
    public void Parse_CommonLine_FieldsCorrect()
    {
        var entry = _parser.Parse(CommonLine, 1)!;

        entry["remote_host"].Should().Be("127.0.0.1");
        entry["user"].Should().Be("frank");
        entry["method"].Should().Be("GET");
        entry["path"].Should().Be("/index.html");
        entry["status"].Should().Be("200");
        entry["bytes"].Should().Be("2326");
        entry["level"].Should().Be("info");
    }

    [Fact]
    public void Parse_404_LevelIsWarn()
    {
        var entry = _parser.Parse(CombinedLine, 1)!;
        entry["level"].Should().Be("warn");
        entry["status"].Should().Be("404");
    }

    [Fact]
    public void Parse_CombinedLine_RefererAndUserAgent()
    {
        var entry = _parser.Parse(CombinedLine, 1)!;
        entry["referer"].Should().Be("http://example.com");
        entry["user_agent"].Should().StartWith("Mozilla");
    }

    [Fact]
    public void Parse_InvalidLine_ReturnsNull()
        => _parser.Parse("not an apache log line", 1).Should().BeNull();
}

public sealed class LogReaderTests
{
    [Fact]
    public async Task ReadAllAsync_JsonFile_AllEntriesParsed()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            await File.WriteAllLinesAsync(tmp, [
                """{"level":"info","msg":"started","service":"api"}""",
                """{"level":"error","msg":"crashed","service":"db"}""",
                "",   // blank line - should be skipped
                """{"level":"warn","msg":"slow","service":"api"}""",
            ]);

            var reader  = new LogReader();
            var entries = new List<LogEntry>();
            await foreach (var e in reader.ReadAllAsync(tmp))
                entries.Add(e);

            entries.Should().HaveCount(3);
            entries[0]["level"].Should().Be("info");
            entries[1]["level"].Should().Be("error");
            entries[2]["msg"].Should().Be("slow");
        }
        finally { File.Delete(tmp); }
    }

    [Fact]
    public void DetectFormat_JsonFile_ReturnsJsonLines()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, """{"level":"info"}""" + "\n");
            new LogReader().DetectFormat(tmp).Should().Be(LogFormat.JsonLines);
        }
        finally { File.Delete(tmp); }
    }

    [Fact]
    public void ReadAll_LogfmtFile_Parsed()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(tmp, ["level=info service=web", "level=error service=db"]);
            var entries = new LogReader().ReadAll(tmp).ToList();
            entries.Should().HaveCount(2);
            entries[1]["service"].Should().Be("db");
        }
        finally { File.Delete(tmp); }
    }

    [Fact]
    public void LineNumbers_AreCorrect()
    {
        var tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(tmp, [
                "level=info msg=one",
                "",
                "level=warn msg=two",
            ]);
            var entries = new LogReader().ReadAll(tmp).ToList();
            entries[0].LineNumber.Should().Be(1);
            entries[1].LineNumber.Should().Be(3);
        }
        finally { File.Delete(tmp); }
    }
}
