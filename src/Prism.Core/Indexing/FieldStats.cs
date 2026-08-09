namespace Prism.Core.Indexing;

/// <summary>Statistics for a single field across all indexed entries.</summary>
public sealed class FieldStats
{
    public string FieldName    { get; init; } = string.Empty;
    public int    TotalEntries { get; init; }
    public int    UniqueValues { get; init; }

    /// <summary>Top values by frequency, descending.</summary>
    public IReadOnlyList<(string Value, int Count)> TopValues { get; init; }
        = Array.Empty<(string, int)>();
}