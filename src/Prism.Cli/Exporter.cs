using System.Text;
using System.Text.Json;
using Prism.Core.Parsing;
using Prism.Core.Query;

namespace Prism.Cli
{
    public static class Exporter
    {
        public static void Export(QueryResult result, string outPath)
        {
            var ext = Path.GetExtension(outPath).ToLowerInvariant();
            var content = ext switch
            {
                ".csv"  => ToCsv(result),
                ".json" => ToJson(result),
                ".tsv"  => ToCsv(result, '\t'),
                _       => throw new InvalidOperationException(
                               $"Unsupported export format '{ext}'. Use .csv, .tsv, or .json"),
            };

            File.WriteAllText(outPath, content, Encoding.UTF8);
        }

        //  CSV / TSV 

        private static string ToCsv(QueryResult result, char sep = ',')
        {
            var sb = new StringBuilder();

            if (result.IsGrouped)
            {
                sb.AppendLine($"value{sep}count");
                foreach (var (key, count) in result.Groups)
                    sb.AppendLine($"{CsvEscape(key, sep)}{sep}{count}");
                return sb.ToString();
            }

            if (result.IsCount)
            {
                sb.AppendLine("count");
                sb.AppendLine(result.TotalCount.ToString());
                return sb.ToString();
            }

            if (result.Entries.Count == 0) return string.Empty;

            // Union of all field names
            var fields = result.Entries
                .SelectMany(e => e.Fields.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(f => f)
                .ToList();

            // Header row
            sb.AppendLine(string.Join(sep, fields.Select(f => CsvEscape(f, sep))));

            // Data rows
            foreach (var entry in result.Entries)
            {
                var values = fields.Select(f => CsvEscape(entry[f] ?? string.Empty, sep));
                sb.AppendLine(string.Join(sep, values));
            }

            return sb.ToString();
        }

        private static string CsvEscape(string value, char sep)
        {
            if (value.Contains(sep) || value.Contains('"') ||
                value.Contains('\n') || value.Contains('\r'))
                return $"\"{value.Replace("\"", "\"\"")}\"";
            return value;
        }

        //  JSON 

        private static string ToJson(QueryResult result)
        {
            var opts = new JsonSerializerOptions { WriteIndented = true };

            if (result.IsGrouped)
            {
                var groups = result.Groups
                    .Select(g => new { value = g.Key, count = g.Count });
                return JsonSerializer.Serialize(groups, opts);
            }

            if (result.IsCount)
            {
                return JsonSerializer.Serialize(new { count = result.TotalCount }, opts);
            }

            var rows = result.Entries
                .Select(e => e.Fields.ToDictionary(
                    kv => kv.Key,
                    kv => (object)kv.Value));

            return JsonSerializer.Serialize(rows, opts);
        }
    }
}