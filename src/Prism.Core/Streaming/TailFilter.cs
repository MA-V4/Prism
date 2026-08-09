using Prism.Core.Parsing;
using Prism.Core.Query;

namespace Prism.Core.Streaming;

/// <summary>
/// Applies a PQL filter expression to a stream of LogEntry records.
/// Compiles the filter once on construction.
/// </summary>
public sealed class TailFilter
{
    private readonly Expression? _expr;

    public TailFilter(string? pql)
    {
        if (string.IsNullOrWhiteSpace(pql)) return;

        // Accept bare filter or full FilterQuery
        var query = Parser.Parse(pql);
        _expr = query is FilterQuery fq ? fq.Filter : null;
    }

    public bool Matches(LogEntry entry)
        => _expr is null || ExpressionEvaluator.Evaluate(entry, _expr);
}

/// <summary>Static shim so TailFilter can call the private Matches logic.</summary>
internal static class ExpressionEvaluator
{
    public static bool Evaluate(LogEntry entry, Expression expr)
    {
        // Re-use Evaluator internals via a single-entry index trick
        var idx = new Prism.Core.Indexing.LogIndex();
        idx.Add(entry);
        var result = new Evaluator(idx).Evaluate(new FilterQuery(expr));
        return result.Entries.Count > 0;
    }
}