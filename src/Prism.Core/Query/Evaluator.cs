using System.Text.RegularExpressions;
using Prism.Core.Indexing;
using Prism.Core.Parsing;

namespace Prism.Core.Query;

/// <summary>
/// Evaluates a parsed AST against a LogIndex and returns a QueryResult.
/// </summary>
public sealed class Evaluator
{
    private readonly LogIndex _index;

    public Evaluator(LogIndex index) => _index = index;

    public static QueryResult Run(string pql, LogIndex index)
        => new Evaluator(index).Evaluate(Parser.Parse(pql));

    public QueryResult Evaluate(Query query) => query switch
    {
        FilterQuery f  => EvalFilter(f),
        SelectQuery s  => EvalSelect(s),
        CountQuery  c  => EvalCount(c),
        TopQuery    t  => EvalTop(t),
        _              => throw new InvalidOperationException($"Unknown query type: {query.GetType().Name}"),
    };

    // ── Filter ────────────────────────────────────────────────────

    private QueryResult EvalFilter(FilterQuery q)
    {
        var entries = _index.AllEntries
            .Where(e => Matches(e, q.Filter))
            .ToList();

        return new QueryResult { Entries = entries, QueryType = "filter" };
    }

    // ── Select ────────────────────────────────────────────────────

    private QueryResult EvalSelect(SelectQuery q)
    {
        IEnumerable<LogEntry> source = _index.AllEntries;

        if (q.Filter is not null)
            source = source.Where(e => Matches(e, q.Filter));

        if (q.SortField is not null)
        {
            source = q.SortDesc
                ? source.OrderByDescending(e => e[q.SortField] ?? string.Empty,
                                           StringComparer.OrdinalIgnoreCase)
                : source.OrderBy(e => e[q.SortField] ?? string.Empty,
                                 StringComparer.OrdinalIgnoreCase);
        }

        if (q.Limit.HasValue)
            source = source.Take(q.Limit.Value);

        // Project fields if a field list was given
        var entries = q.Fields.Count == 0
            ? source.ToList()
            : source.Select(e => Project(e, q.Fields)).ToList();

        return new QueryResult { Entries = entries, QueryType = "select" };
    }

    // ── Count ─────────────────────────────────────────────────────

    private QueryResult EvalCount(CountQuery q)
    {
        IEnumerable<LogEntry> source = _index.AllEntries;

        if (q.Filter is not null)
            source = source.Where(e => Matches(e, q.Filter));

        if (q.GroupByField is not null)
        {
            var groups = source
                .GroupBy(e => e[q.GroupByField] ?? "(null)",
                         StringComparer.OrdinalIgnoreCase)
                .Select(g => (g.Key, g.Count()))
                .OrderByDescending(g => g.Item2)
                .ToList();

            return new QueryResult { Groups = groups, QueryType = "count-group" };
        }

        return new QueryResult
        {
            TotalCount = source.Count(),
            QueryType  = "count",
        };
    }

    // ── Top ───────────────────────────────────────────────────────

    private QueryResult EvalTop(TopQuery q)
    {
        IEnumerable<LogEntry> source = _index.AllEntries;

        if (q.Filter is not null)
            source = source.Where(e => Matches(e, q.Filter));

        source = q.Desc
            ? source.OrderByDescending(e => e[q.ByField] ?? string.Empty,
                                       StringComparer.OrdinalIgnoreCase)
            : source.OrderBy(e => e[q.ByField] ?? string.Empty,
                             StringComparer.OrdinalIgnoreCase);

        var entries = source.Take(q.N).ToList();
        return new QueryResult { Entries = entries, QueryType = "top" };
    }

    // ── Expression matching ───────────────────────────────────────

    private static bool Matches(LogEntry entry, Expression expr) => expr switch
    {
        CompareExpr c  => EvalCompare(entry, c),
        BinaryExpr  b  => EvalBinary(entry, b),
        UnaryExpr   u  => EvalUnary(entry, u),
        _              => throw new InvalidOperationException($"Unknown expression: {expr.GetType().Name}"),
    };

    private static bool EvalCompare(LogEntry entry, CompareExpr c)
    {
        var raw = entry[c.Field];

        // Missing field: only != returns true
        if (raw is null) return c.Operator == TokenType.NotEq;

        return c.Value switch
        {
            StringValue sv => EvalStringCompare(raw, c.Operator, sv.Value),
            NumberValue nv => EvalNumericCompare(raw, c.Operator, nv.Value),
            RegexValue  rv => EvalRegexCompare(raw, c.Operator, rv.Pattern),
            _              => false,
        };
    }

    private static bool EvalStringCompare(string raw, TokenType op, string target) =>
        op switch
        {
            TokenType.Eq           => string.Equals(raw, target, StringComparison.OrdinalIgnoreCase),
            TokenType.NotEq        => !string.Equals(raw, target, StringComparison.OrdinalIgnoreCase),
            TokenType.Contains     => raw.Contains(target, StringComparison.OrdinalIgnoreCase),
            TokenType.NotContains  => !raw.Contains(target, StringComparison.OrdinalIgnoreCase),
            TokenType.StartsWith   => raw.StartsWith(target, StringComparison.OrdinalIgnoreCase),
            TokenType.Gt           => string.Compare(raw, target, StringComparison.OrdinalIgnoreCase) > 0,
            TokenType.Gte          => string.Compare(raw, target, StringComparison.OrdinalIgnoreCase) >= 0,
            TokenType.Lt           => string.Compare(raw, target, StringComparison.OrdinalIgnoreCase) < 0,
            TokenType.Lte          => string.Compare(raw, target, StringComparison.OrdinalIgnoreCase) <= 0,
            _                      => false,
        };

    private static bool EvalNumericCompare(string raw, TokenType op, double target)
    {
        if (!double.TryParse(raw, out var n)) return false;
        return op switch
        {
            TokenType.Eq    => Math.Abs(n - target) < 1e-10,
            TokenType.NotEq => Math.Abs(n - target) >= 1e-10,
            TokenType.Gt    => n > target,
            TokenType.Gte   => n >= target,
            TokenType.Lt    => n < target,
            TokenType.Lte   => n <= target,
            _               => false,
        };
    }

    private static bool EvalRegexCompare(string raw, TokenType op, string pattern)
    {
        try
        {
            var isMatch = Regex.IsMatch(raw, pattern, RegexOptions.IgnoreCase);
            return op == TokenType.NotContains ? !isMatch : isMatch;
        }
        catch (RegexParseException)
        {
            return false;
        }
    }

    private static bool EvalBinary(LogEntry entry, BinaryExpr b) =>
        b.Operator switch
        {
            TokenType.And => Matches(entry, b.Left) && Matches(entry, b.Right),
            TokenType.Or  => Matches(entry, b.Left) || Matches(entry, b.Right),
            _             => throw new InvalidOperationException($"Unknown binary op: {b.Operator}"),
        };

    private static bool EvalUnary(LogEntry entry, UnaryExpr u) =>
        u.Operator == TokenType.Not
            ? !Matches(entry, u.Operand)
            : throw new InvalidOperationException($"Unknown unary op: {u.Operator}");

    // ── Projection ────────────────────────────────────────────────

    private static LogEntry Project(LogEntry entry, IReadOnlyList<string> fields)
    {
        var projected = fields
            .Where(f => entry[f] is not null)
            .ToDictionary(f => f, f => entry[f]!,
                          StringComparer.OrdinalIgnoreCase);

        return new LogEntry
        {
            LineNumber = entry.LineNumber,
            RawLine    = entry.RawLine,
            Fields     = projected,
        };
    }
}