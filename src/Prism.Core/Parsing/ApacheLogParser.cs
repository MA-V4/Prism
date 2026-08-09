using System.Text.RegularExpressions;

namespace Prism.Core.Parsing;

/// <summary>
/// Parses Apache Common Log Format and Combined Log Format.
///
/// Common:   %h %l %u %t "%r" %>s %b
/// Combined: Common + "%{Referer}i" "%{User-agent}i"
///
/// Example:
///   127.0.0.1 - frank [10/Oct/2000:13:55:36 -0700] "GET /index.html HTTP/1.1" 200 2326
/// </summary>
public sealed class ApacheLogParser : ILogParser
{
    public LogFormat Format => LogFormat.ApacheCommon;

    // %h    %l    %u    %t                           "%r"              %>s  %b
    private static readonly Regex CommonPattern = new(
        @"^(\S+)\s+(\S+)\s+(\S+)\s+\[([^\]]+)\]\s+""([^""]*)""\s+(\d{3})\s+(\S+)",
        RegexOptions.Compiled);

    // Combined adds referer and user-agent at the end
    private static readonly Regex CombinedPattern = new(
        @"^(\S+)\s+(\S+)\s+(\S+)\s+\[([^\]]+)\]\s+""([^""]*)""\s+(\d{3})\s+(\S+)\s+""([^""]*)""\s+""([^""]*)""",
        RegexOptions.Compiled);

    public bool Sniff(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        return CommonPattern.IsMatch(line);
    }

    public LogEntry? Parse(string line, long lineNumber)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        var m = CombinedPattern.Match(line);
        var isCombined = m.Success;
        if (!isCombined) m = CommonPattern.Match(line);
        if (!m.Success) return null;

        var request = m.Groups[5].Value; // "GET /path HTTP/1.1"
        var parts   = request.Split(' ', 3);

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["remote_host"]   = m.Groups[1].Value,
            ["ident"]         = m.Groups[2].Value == "-" ? string.Empty : m.Groups[2].Value,
            ["user"]          = m.Groups[3].Value == "-" ? string.Empty : m.Groups[3].Value,
            ["timestamp"]     = ParseApacheDate(m.Groups[4].Value),
            ["request"]       = request,
            ["method"]        = parts.Length > 0 ? parts[0] : string.Empty,
            ["path"]          = parts.Length > 1 ? parts[1] : string.Empty,
            ["protocol"]      = parts.Length > 2 ? parts[2] : string.Empty,
            ["status"]        = m.Groups[6].Value,
            ["bytes"]         = m.Groups[7].Value == "-" ? "0" : m.Groups[7].Value,
        };

        // Map status to a level for consistent filtering
        if (int.TryParse(fields["status"], out var code))
            fields["level"] = code >= 500 ? "error" : code >= 400 ? "warn" : "info";

        if (isCombined)
        {
            fields["referer"]    = m.Groups[8].Value;
            fields["user_agent"] = m.Groups[9].Value;
        }

        return new LogEntry { LineNumber = lineNumber, RawLine = line, Fields = fields };
    }

    // Parse "10/Oct/2000:13:55:36 -0700" -> ISO 8601
    private static string ParseApacheDate(string raw)
    {
        if (DateTimeOffset.TryParseExact(raw,
            "dd/MMM/yyyy:HH:mm:ss zzz",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None,
            out var dt))
            return dt.ToString("o");
        return raw;
    }
}
