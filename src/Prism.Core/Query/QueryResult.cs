namespace Prism.Core.Query;

using Prism.Core.Parsing;

public sealed class QueryResult
{
    public IReadOnlyList<LogEntry> Entries  { get; init; } = [];
    public IReadOnlyList<(string Key, int Count)> Groups { get; init; } = [];
    public int?   TotalCount { get; init; }
    public string QueryType  { get; init; } = string.Empty;

    public bool IsGrouped  => Groups.Count > 0;
    public bool IsCount    => TotalCount.HasValue && !IsGrouped;
}