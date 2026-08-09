using Xunit;
using FluentAssertions;
using Prism.Core.Streaming;
using Prism.Core.Parsing;

namespace Prism.Tests.Streaming;

public sealed class TailWatcherTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public void Dispose() => File.Delete(_path);

    [Fact]
    public async Task DrainFile_ReadsExistingLines()
    {
        await File.WriteAllLinesAsync(_path, [
            """{"level":"info","msg":"one"}""",
            """{"level":"error","msg":"two"}""",
        ]);

        var received = new List<LogEntry>();
        using var watcher = new TailWatcher(_path);
        watcher.EntryReceived += e => received.Add(e);
        watcher.ReplayThenStart();

        await Task.Delay(200);
        watcher.Stop();

        received.Should().HaveCount(2);
        received[0]["msg"].Should().Be("one");
        received[1]["msg"].Should().Be("two");
    }

    [Fact]
    public async Task Start_PicksUpAppendedLines()
    {
        await File.WriteAllTextAsync(_path, string.Empty);

        var received = new List<LogEntry>();
        using var watcher = new TailWatcher(_path);
        watcher.EntryReceived += e => received.Add(e);
        watcher.SeekToEnd();
        watcher.Start();

        await Task.Delay(100);
        await File.AppendAllLinesAsync(_path, ["""{"level":"warn","msg":"appended"}"""]);
        await Task.Delay(400);
        watcher.Stop();

        received.Should().HaveCount(1);
        received[0]["msg"].Should().Be("appended");
    }

    [Fact]
    public async Task SeekToEnd_SkipsExistingContent()
    {
        await File.WriteAllLinesAsync(_path, [
            """{"level":"info","msg":"old"}""",
        ]);

        var received = new List<LogEntry>();
        using var watcher = new TailWatcher(_path);
        watcher.EntryReceived += e => received.Add(e);
        watcher.SeekToEnd();
        watcher.Start();

        await Task.Delay(100);
        await File.AppendAllLinesAsync(_path, ["""{"level":"error","msg":"new"}"""]);
        await Task.Delay(400);
        watcher.Stop();

        received.Should().HaveCount(1);
        received[0]["msg"].Should().Be("new");
    }

    [Fact]
    public async Task MultipleAppends_AllReceived()
    {
        await File.WriteAllTextAsync(_path, string.Empty);

        var received = new List<LogEntry>();
        using var watcher = new TailWatcher(_path);
        watcher.EntryReceived += e => received.Add(e);
        watcher.SeekToEnd();
        watcher.Start();

        await Task.Delay(100);
        for (var i = 0; i < 5; i++)
        {
            await File.AppendAllLinesAsync(_path,
                [$$$"""{"level":"info","msg":"line{{{i}}}"}"""]
            );
            await Task.Delay(80);
        }

        await Task.Delay(300);
        watcher.Stop();

        received.Should().HaveCount(5);
    }
}