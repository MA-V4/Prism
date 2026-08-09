namespace Prism.Core.Parsing;

/// <summary>
/// Reads a log file, auto-detects (or uses a fixed) format,
/// and yields parsed <see cref="LogEntry"/> records.
/// </summary>
public sealed class LogReader
{
    private readonly IReadOnlyList<ILogParser> _parsers;

    public LogReader()
    {
        _parsers =
        [
            new JsonLinesParser(),
            new ApacheLogParser(),
            new LogfmtParser(),   // last: most permissive, catches anything with '='
        ];
    }

    public LogReader(ILogParser parser) => _parsers = [parser];

    /// <summary>Auto-detect format from the first non-blank line of the file.</summary>
    public LogFormat DetectFormat(string filePath)
    {
        using var reader = File.OpenText(filePath);
        string?   line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            foreach (var p in _parsers)
                if (p.Sniff(line)) return p.Format;
            break;
        }
        return LogFormat.Logfmt; // fallback
    }

    /// <summary>Read and parse every line in the file. Skips unparseable lines.</summary>
    public IEnumerable<LogEntry> ReadAll(string filePath, LogFormat format = LogFormat.Auto)
    {
        var parser = format == LogFormat.Auto ? null : ResolveParser(format);

        using var reader = new StreamReader(filePath, detectEncodingFromByteOrderMarks: true);
        long lineNumber  = 0;
        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line)) continue;

            var p = parser ?? PickParser(line);
            var entry = p?.Parse(line, lineNumber);
            if (entry is not null) yield return entry;
        }
    }

    /// <summary>
    /// Async streaming read — useful for large files / tail mode.
    /// </summary>
    public async IAsyncEnumerable<LogEntry> ReadAllAsync(
        string filePath,
        LogFormat format = LogFormat.Auto,
        [System.Runtime.CompilerServices.EnumeratorCancellation]
        CancellationToken ct = default)
    {
        var parser = format == LogFormat.Auto ? null : ResolveParser(format);

        using var reader = new StreamReader(filePath, detectEncodingFromByteOrderMarks: true);
        long lineNumber  = 0;
        string? line;

        while (!ct.IsCancellationRequested &&
               (line = await reader.ReadLineAsync(ct)) is not null)
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            var p     = parser ?? PickParser(line);
            var entry = p?.Parse(line, lineNumber);
            if (entry is not null) yield return entry;
        }
    }

    private ILogParser? PickParser(string line)
    {
        foreach (var p in _parsers)
            if (p.Sniff(line)) return p;
        return null;
    }

    private ILogParser? ResolveParser(LogFormat format) =>
        _parsers.FirstOrDefault(p => p.Format == format);
}
