namespace Prism.Core.Parsing;

public enum LogFormat
{
    JsonLines,   // {"level":"error","message":"boom"}
    Logfmt,      // level=error message=boom ts=2026-01-01T00:00:00Z
    ApacheCommon,// 127.0.0.1 - frank [10/Oct/2000:13:55:36 -0700] "GET /index.html HTTP/1.1" 200 2326
    ApacheCombined,
    Auto,        // auto-detect per line
}

public interface ILogParser
{
    LogFormat Format { get; }

    /// <summary>
    /// Parse a single raw line into a LogEntry.
    /// Returns null if the line should be skipped (blank, comment, unparseable).
    /// </summary>
    LogEntry? Parse(string line, long lineNumber);

    /// <summary>Quick sniff: does this line look like this format?</summary>
    bool Sniff(string line);
}
