namespace Prism.Core.Parsing;

/// <summary>
/// Parses Logfmt format: key=value pairs separated by spaces.
/// Values may be quoted: key="hello world"
/// Boolean flags (bare keys) are stored as "true".
/// </summary>
public sealed class LogfmtParser : ILogParser
{
    public LogFormat Format => LogFormat.Logfmt;

    public bool Sniff(string line)
    {
        // Logfmt looks like: key=value key2="quoted value"
        // At least one unquoted = that is not inside a JSON object
        if (string.IsNullOrWhiteSpace(line)) return false;
        if (line.TrimStart().StartsWith('{')) return false;
        return line.Contains('=');
    }

    public LogEntry? Parse(string line, long lineNumber)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var span   = line.AsSpan();
        var pos    = 0;

        while (pos < span.Length)
        {
            // Skip whitespace
            while (pos < span.Length && span[pos] == ' ') pos++;
            if (pos >= span.Length) break;

            // Read key (up to '=')
            var keyStart = pos;
            while (pos < span.Length && span[pos] != '=' && span[pos] != ' ') pos++;

            if (pos >= span.Length || span[pos] == ' ')
            {
                // Bare key (boolean flag)
                var bareKey = span[keyStart..pos].ToString();
                if (!string.IsNullOrEmpty(bareKey)) fields[bareKey] = "true";
                continue;
            }

            var key = span[keyStart..pos].ToString();
            pos++; // skip '='

            if (pos >= span.Length)
            {
                fields[key] = string.Empty;
                break;
            }

            string value;
            if (span[pos] == '"')
            {
                // Quoted value — scan to matching close quote, honouring \" escapes
                pos++; // skip opening quote
                var valStart = pos;
                var sb = new System.Text.StringBuilder();
                while (pos < span.Length)
                {
                    if (span[pos] == '\\' && pos + 1 < span.Length && span[pos + 1] == '"')
                    {
                        sb.Append('"');
                        pos += 2;
                    }
                    else if (span[pos] == '"')
                    {
                        pos++; // skip closing quote
                        break;
                    }
                    else
                    {
                        sb.Append(span[pos++]);
                    }
                }
                value = sb.ToString();
            }
            else
            {
                // Unquoted value — up to next space
                var valStart = pos;
                while (pos < span.Length && span[pos] != ' ') pos++;
                value = span[valStart..pos].ToString();
            }

            if (!string.IsNullOrEmpty(key)) fields[key] = value;
        }

        if (fields.Count == 0) return null;

        return new LogEntry
        {
            LineNumber = lineNumber,
            RawLine    = line,
            Fields     = fields,
        };
    }
}
