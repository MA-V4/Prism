using Spectre.Console;
using Prism.Core.Indexing;
using Prism.Core.Parsing;
using Prism.Core.Query;

namespace Prism.Cli;

public sealed class ReplSession
{
    private readonly LogIndex _index;
    private readonly string   _filePath;
    private readonly List<string> _history = [];

    public ReplSession(LogIndex index, string filePath)
    {
        _index    = index;
        _filePath = filePath;
    }

    public void Run()
    {
        var fileName = Path.GetFileName(_filePath);

        AnsiConsole.MarkupLine(
            $"[bold green]PRISM[/] [grey]v0.1[/]  {Markup.Escape(fileName)}  " +
            $"[grey]{_index.Count} entries loaded[/]");
        AnsiConsole.MarkupLine(
            "[grey]Type a PQL query, :help for commands, :quit to exit.[/]");
        AnsiConsole.WriteLine();

        while (true)
        {
            AnsiConsole.Markup("[bold green]pql>[/] ");
            var input = Console.ReadLine()?.Trim();

            if (input is null || input is ":quit" or ":q" or "exit" or "quit")
                break;

            if (string.IsNullOrWhiteSpace(input))
                continue;

            _history.Add(input);

            if (input.StartsWith(':'))
            {
                HandleCommand(input);
                continue;
            }

            ExecuteQuery(input);
            AnsiConsole.WriteLine();
        }

        AnsiConsole.MarkupLine("[grey]bye.[/]");
    }

    private void ExecuteQuery(string pql)
    {
        try
        {
            var result = Evaluator.Run(pql, _index);
            ResultRenderer.Render(result);
        }
        catch (LexerException ex)
        {
            AnsiConsole.MarkupLine($"[red]Syntax error:[/] {Markup.Escape(ex.Message)}");
        }
        catch (ParseException ex)
        {
            AnsiConsole.MarkupLine($"[red]Parse error:[/] {Markup.Escape(ex.Message)}");
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
        }
    }

    private void HandleCommand(string cmd)
    {
        switch (cmd.ToLower())
        {
            case ":help" or ":h":
                PrintHelp();
                break;

            case ":fields" or ":f":
                PrintFields();
                break;

            case ":stats" or ":s":
                PrintStats();
                break;

            case ":history":
                for (var i = 0; i < _history.Count - 1; i++)
                    AnsiConsole.MarkupLine($"[grey]{i + 1}[/]  {Markup.Escape(_history[i])}");
                break;

            case ":clear":
                AnsiConsole.Clear();
                break;

            default:
                AnsiConsole.MarkupLine($"[yellow]Unknown command:[/] {Markup.Escape(cmd)}");
                AnsiConsole.MarkupLine("[grey]Type :help for available commands.[/]");
                break;
        }
    }

    private static void PrintHelp()
    {
        var table = new Table()
            .Border(TableBorder.None)
            .HideHeaders()
            .AddColumn(new TableColumn("").Width(32))
            .AddColumn(new TableColumn(""));

        var rows = new (string cmd, string desc)[]
        {
            // PQL
            ("level = \"error\"",                "filter by exact field value"),
            ("msg ~ \"timeout\"",                "filter by substring"),
            ("msg ~ /time+out/",                  "filter by regex"),
            ("status >= 500",                     "numeric comparison"),
            ("a = \"x\" AND b = \"y\"",           "AND combinator"),
            ("a = \"x\" OR b = \"y\"",            "OR combinator"),
            ("NOT level = \"debug\"",             "negation"),
            ("SELECT level, msg WHERE ...",        "project fields"),
            ("SELECT * SORT BY ts DESC LIMIT 50", "sort and limit"),
            ("COUNT WHERE level = \"error\"",     "count matching entries"),
            ("COUNT GROUP BY service",             "count by field"),
            ("TOP 10 BY latency DESC",             "top N by field"),
            // Commands
            (":fields  :f",  "list all fields seen in this file"),
            (":stats   :s",  "field statistics"),
            (":history",     "recent queries"),
            (":clear",       "clear screen"),
            (":quit   :q",   "exit PRISM"),
        };

        foreach (var (cmd, desc) in rows)
            table.AddRow(
                $"[bold cyan]{Markup.Escape(cmd)}[/]",
                $"[grey]{Markup.Escape(desc)}[/]");

        AnsiConsole.Write(table);
    }

    private void PrintFields()
    {
        var fields = _index.Fields.OrderBy(f => f).ToList();
        if (fields.Count == 0) { AnsiConsole.MarkupLine("[grey]No fields indexed.[/]"); return; }

        var cols  = 3;
        var width = fields.Max(f => f.Length) + 2;
        for (var i = 0; i < fields.Count; i++)
        {
            AnsiConsole.Markup($"[cyan]{Markup.Escape(fields[i].PadRight(width))}[/]");
            if ((i + 1) % cols == 0) AnsiConsole.WriteLine();
        }
        if (fields.Count % cols != 0) AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[grey]{fields.Count} fields[/]");
    }

    private void PrintStats()
    {
        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Grey23)
            .AddColumn(new TableColumn("[bold]Field[/]"))
            .AddColumn(new TableColumn("[bold]Entries[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Unique[/]").RightAligned())
            .AddColumn(new TableColumn("[bold]Top values[/]"));

        foreach (var stats in _index.AllStats(topN: 3))
        {
            var top = string.Join("  ",
                stats.TopValues.Select(v =>
                    $"[bold]{Markup.Escape(v.Value)}[/][grey]({v.Count})[/]"));

            table.AddRow(
                Markup.Escape(stats.FieldName),
                stats.TotalEntries.ToString(),
                stats.UniqueValues.ToString(),
                top);
        }

        AnsiConsole.Write(table);
    }
}