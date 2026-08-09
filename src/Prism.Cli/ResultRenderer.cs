using Spectre.Console;
using Prism.Core.Query;
using Prism.Core.Parsing;

namespace Prism.Cli;

public static class ResultRenderer
{
    private static readonly Dictionary<string, string> LevelColors =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["error"]   = "red",
            ["err"]     = "red",
            ["fatal"]   = "bold red",
            ["warn"]    = "yellow",
            ["warning"] = "yellow",
            ["info"]    = "green",
            ["debug"]   = "grey",
            ["trace"]   = "grey dim",
        };

    public static void Render(QueryResult result)
    {
        if (result.IsGrouped)   { RenderGroups(result);  return; }
        if (result.IsCount)     { RenderCount(result);   return; }
        RenderEntries(result);
    }

    private static void RenderEntries(QueryResult result)
    {
        if (result.Entries.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]No results.[/]");
            return;
        }

        // Collect columns from all entries (union of fields)
        var allFields = result.Entries
            .SelectMany(e => e.Fields.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(f => ColumnOrder(f))
            .ToList();

        // If only the raw line is useful, just print it
        if (allFields.Count == 0)
        {
            foreach (var e in result.Entries)
                AnsiConsole.WriteLine(e.RawLine);
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey23)
            .AddColumn(new TableColumn("[grey]#[/]").RightAligned());

        foreach (var f in allFields)
            table.AddColumn(new TableColumn($"[bold]{Markup.Escape(f)}[/]"));

        foreach (var (entry, i) in result.Entries.Select((e, i) => (e, i)))
        {
            var cells = new List<string> { $"[grey]{i + 1}[/]" };
            foreach (var field in allFields)
            {
                var val = entry[field] ?? string.Empty;
                cells.Add(FormatCell(field, val));
            }
            table.AddRow(cells.ToArray());
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine(
            $"[grey]{result.Entries.Count} row{(result.Entries.Count == 1 ? "" : "s")}[/]");
    }

    private static void RenderGroups(QueryResult result)
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey23)
            .AddColumn(new TableColumn("[bold]Value[/]"))
            .AddColumn(new TableColumn("[bold]Count[/]").RightAligned());

        foreach (var (key, count) in result.Groups)
        {
            var coloredKey = LevelColors.TryGetValue(key, out var color)
                ? $"[{color}]{Markup.Escape(key)}[/]"
                : Markup.Escape(key);
            table.AddRow(coloredKey, count.ToString());
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine(
            $"[grey]{result.Groups.Count} group{(result.Groups.Count == 1 ? "" : "s")}[/]");
    }

    private static void RenderCount(QueryResult result)
    {
        AnsiConsole.MarkupLine($"[bold]{result.TotalCount}[/]");
    }

    private static string FormatCell(string field, string value)
    {
        var escaped = Markup.Escape(value);
        if (field.Equals("level", StringComparison.OrdinalIgnoreCase) ||
            field.Equals("severity", StringComparison.OrdinalIgnoreCase))
        {
            if (LevelColors.TryGetValue(value, out var color))
                return $"[{color}]{escaped}[/]";
        }
        if (field.Equals("status", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(value, out var code))
        {
            var color = code >= 500 ? "red" : code >= 400 ? "yellow" : "green";
            return $"[{color}]{escaped}[/]";
        }
        // Truncate long values
        if (value.Length > 80)
            escaped = Markup.Escape(value[..77] + "...");
        return escaped;
    }

    // Preferred column order: level and timestamp first, message near start
    private static int ColumnOrder(string field) => field.ToLower() switch
    {
        "timestamp" or "ts" or "time" or "@timestamp" => 0,
        "level" or "severity"                          => 1,
        "service" or "app"                             => 2,
        "message" or "msg" or "body"                  => 3,
        _                                              => 99,
    };
}