using Prism.Core.Parsing;

namespace Prism.Core.Streaming;

/// <summary>
/// Watches a log file for new lines appended after the initial load.
/// Uses FileSystemWatcher for change notifications and tracks the
/// read position so only new bytes are parsed on each event.
/// </summary>
public sealed class TailWatcher : IDisposable
{
    private readonly string          _filePath;
    private readonly ILogParser?     _parser;
    private readonly LogReader       _reader;
    private long                     _position;
    private long                     _lineNumber;
    private FileSystemWatcher?       _watcher;
    private bool                     _disposed;

    public event Action<LogEntry>? EntryReceived;
    public event Action<string>?  ParseError;

    public TailWatcher(string filePath, ILogParser? parser = null)
    {
        _filePath = filePath;
        _parser   = parser;
        _reader   = parser is not null ? new LogReader(parser) : new LogReader();
    }

    /// <summary>
    /// Seek to the end of the file so only new lines are tailed.
    /// Call before Start() if you don't want to replay existing content.
    /// </summary>
    public void SeekToEnd()
    {
        using var f  = File.OpenRead(_filePath);
        _position    = f.Length;
        // Approximate line count so new entries get sensible line numbers
        _lineNumber  = CountLines(_filePath);
    }

    /// <summary>
    /// Replay all existing lines through EntryReceived, then start watching.
    /// </summary>
    public void ReplayThenStart(CancellationToken ct = default)
    {
        _position   = 0;
        _lineNumber = 0;
        DrainFile(ct);
        Start();
    }

    /// <summary>Start watching for new content (tail only).</summary>
    public void Start()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(TailWatcher));

        var dir  = Path.GetDirectoryName(Path.GetFullPath(_filePath))!;
        var file = Path.GetFileName(_filePath);

        _watcher = new FileSystemWatcher(dir, file)
        {
            NotifyFilter         = NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents  = true,
        };

        _watcher.Changed += OnChanged;
        _watcher.Error   += OnError;
    }

    public void Stop() => _watcher?.Dispose();

    // ── Internal ──────────────────────────────────────────────────

    private void OnChanged(object sender, FileSystemEventArgs e)
    {
        try { DrainFile(); }
        catch (Exception ex) { ParseError?.Invoke(ex.Message); }
    }

    private void OnError(object sender, ErrorEventArgs e)
        => ParseError?.Invoke(e.GetException().Message);

    private void DrainFile(CancellationToken ct = default)
    {
        using var stream = new FileStream(
            _filePath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);

        if (stream.Length <= _position) return; // no new bytes

        stream.Seek(_position, SeekOrigin.Begin);

        using var reader = new StreamReader(stream, leaveOpen: true);
        string? line;
        while (!ct.IsCancellationRequested && (line = reader.ReadLine()) is not null)
        {
            _lineNumber++;
            if (string.IsNullOrWhiteSpace(line)) continue;

            var entry = _parser is not null
                ? _parser.Parse(line, _lineNumber)
                : PickAndParse(line, _lineNumber);

            if (entry is not null) EntryReceived?.Invoke(entry);
        }

        _position = stream.Position;
    }

    private static readonly ILogParser[] Parsers =
    [
        new JsonLinesParser(),
        new ApacheLogParser(),
        new LogfmtParser(),
    ];

    private static LogEntry? PickAndParse(string line, long lineNumber)
    {
        foreach (var p in Parsers)
            if (p.Sniff(line)) return p.Parse(line, lineNumber);
        return null;
    }

    private static long CountLines(string path)
    {
        long count = 0;
        using var s = new StreamReader(
            new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite));
        while (s.ReadLine() is not null) count++;
        return count;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _watcher?.Dispose();
    }
}