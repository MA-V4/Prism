using System.Text.Json;

namespace Prism.Core.Parsing;

/// <summary>
/// Parses JSON Lines format: one JSON object per line.
/// Nested objects are flattened with dot notation: {"http":{"status":200}} -> http.status=200
/// Arrays are serialised as comma-joined strings.
/// </summary>
public sealed class JsonLinesParser : ILogParser
{
    public LogFormat Format => LogFormat.JsonLines;

    public bool Sniff(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith('{') && trimmed.EndsWith('}');
    }

    public LogEntry? Parse(string line, long lineNumber)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        try
        {
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Flatten(doc.RootElement, prefix: string.Empty, fields);

            return new LogEntry
            {
                LineNumber = lineNumber,
                RawLine    = line,
                Fields     = fields,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void Flatten(JsonElement element, string prefix, Dictionary<string, string> fields)
    {
        foreach (var prop in element.EnumerateObject())
        {
            var key = string.IsNullOrEmpty(prefix) ? prop.Name : $"{prefix}.{prop.Name}";

            switch (prop.Value.ValueKind)
            {
                case JsonValueKind.Object:
                    Flatten(prop.Value, key, fields);
                    break;

                case JsonValueKind.Array:
                    var items = new List<string>();
                    foreach (var item in prop.Value.EnumerateArray())
                        items.Add(item.ToString());
                    fields[key] = string.Join(",", items);
                    break;

                case JsonValueKind.Null:
                case JsonValueKind.Undefined:
                    fields[key] = string.Empty;
                    break;

                default:
                    fields[key] = prop.Value.ToString();
                    break;
            }
        }
    }
}
