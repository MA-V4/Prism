using Prism.Core.Parsing;

namespace Prism.Core.Indexing;

/// <summary>
/// In-memory inverted index over a collection of LogEntry records.
///
/// Structure:
///   _entries   : all entries in insertion order
///   _index     : field -> value -> list of entry indices into _entries
///
/// Lookup is O(1) for exact field=value queries.
/// Full scans are O(n).
/// </summary>
public sealed class LogIndex
{
    private readonly List<LogEntry> _entries = [];

    // field name (lower) -> value (exact) -> indices into _entries
    private readonly Dictionary<string, Dictionary<string, List<int>>> _index
        = new(StringComparer.OrdinalIgnoreCase);

    // ── Ingestion ─────────────────────────────────────────────────

    public void Add(LogEntry entry)
    {
        var idx = _entries.Count;
        _entries.Add(entry);

        foreach (var (field, value) in entry.Fields)
        {
            if (!_index.TryGetValue(field, out var valueMap))
            {
                valueMap = new Dictionary<string, List<int>>(StringComparer.Ordinal);
                _index[field] = valueMap;
            }

            if (!valueMap.TryGetValue(value, out var indices))
            {
                indices = [];
                valueMap[value] = indices;
            }

            indices.Add(idx);
        }
    }

    public void AddRange(IEnumerable<LogEntry> entries)
    {
        foreach (var e in entries) Add(e);
    }

    // ── Queries ───────────────────────────────────────────────────

    /// <summary>All entries in insertion order.</summary>
    public IReadOnlyList<LogEntry> AllEntries => _entries;

    public int Count => _entries.Count;

    /// <summary>All field names seen across all entries.</summary>
    public IReadOnlyCollection<string> Fields => _index.Keys;

    /// <summary>All distinct values seen for a field.</summary>
    public IEnumerable<string> GetValues(string field)
        => _index.TryGetValue(field, out var map)
            ? map.Keys
            : Enumerable.Empty<string>();

    /// <summary>Exact match: entries where field == value.</summary>
    public IEnumerable<LogEntry> GetByExact(string field, string value)
    {
        if (!_index.TryGetValue(field, out var map)) yield break;
        if (!map.TryGetValue(value, out var indices)) yield break;
        foreach (var i in indices) yield return _entries[i];
    }

    /// <summary>
    /// Contains match: entries where field contains value (case-insensitive).
    /// Full scan — use for interactive queries only.
    /// </summary>
    public IEnumerable<LogEntry> GetByContains(string field, string substring)
        => _entries.Where(e =>
            e[field] is { } v &&
            v.Contains(substring, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Prefix match: entries where field starts with prefix.
    /// </summary>
    public IEnumerable<LogEntry> GetByPrefix(string field, string prefix)
        => _entries.Where(e =>
            e[field] is { } v &&
            v.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Numeric range: entries where field parses as a number
    /// and falls within [min, max] (either bound optional).
    /// </summary>
    public IEnumerable<LogEntry> GetByNumericRange(
        string field, double? min, double? max)
        => _entries.Where(e =>
            e[field] is { } v &&
            double.TryParse(v, out var n) &&
            (min is null || n >= min) &&
            (max is null || n <= max));

    /// <summary>
    /// Timestamp range: entries within [from, to] (either bound optional).
    /// </summary>
    public IEnumerable<LogEntry> GetByTimeRange(
        string field, DateTimeOffset? from, DateTimeOffset? to)
        => _entries.Where(e =>
            e[field] is { } v &&
            DateTimeOffset.TryParse(v, out var dt) &&
            (from is null || dt >= from) &&
            (to   is null || dt <= to));

    // ── Stats ─────────────────────────────────────────────────────

    public FieldStats GetStats(string field, int topN = 10)
    {
        if (!_index.TryGetValue(field, out var map))
            return new FieldStats { FieldName = field };

        var top = map
            .OrderByDescending(kv => kv.Value.Count)
            .Take(topN)
            .Select(kv => (kv.Key, kv.Value.Count))
            .ToList();

        return new FieldStats
        {
            FieldName    = field,
            TotalEntries = map.Values.Sum(l => l.Count),
            UniqueValues = map.Count,
            TopValues    = top,
        };
    }

    /// <summary>Stats for every field, sorted by entry count descending.</summary>
    public IEnumerable<FieldStats> AllStats(int topN = 10)
        => _index.Keys
            .Select(f => GetStats(f, topN))
            .OrderByDescending(s => s.TotalEntries);
}