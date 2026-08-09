namespace Prism.Core.Parsing;

/// <summary>
/// A single parsed log record. All field values are stored as strings.
/// Numeric and datetime comparisons are handled by the query evaluator.
/// </summary>
public sealed class LogEntry
{
    /// <summary>Line number in the source file (1-based).</summary>
    public long LineNumber { get; init; }

    /// <summary>Raw original line before parsing.</summary>
    public string RawLine { get; init; } = string.Empty;

    /// <summary>
    /// All fields parsed from this entry.
    /// Keys are lowercased for case-insensitive lookup.
    /// </summary>
    public IReadOnlyDictionary<string, string> Fields { get; init; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Convenience: get a field value or null.</summary>
    public string? this[string field]
        => Fields.TryGetValue(field, out var v) ? v : null;

    /// <summary>Well-known fields surfaced as typed properties when present.</summary>
    public DateTimeOffset? Timestamp
    {
        get
        {
            var raw = this["timestamp"] ?? this["ts"] ?? this["time"] ?? this["@timestamp"];
            return raw is not null && DateTimeOffset.TryParse(raw, out var dt) ? dt : null;
        }
    }

    public string? Level    => this["level"]   ?? this["severity"] ?? this["log.level"];
    public string? Message  => this["message"] ?? this["msg"]      ?? this["body"];
    public string? Service  => this["service"] ?? this["app"]      ?? this["source"];

    public override string ToString() =>
        $"[{LineNumber}] {RawLine.AsSpan(0, Math.Min(RawLine.Length, 120))}";
}
