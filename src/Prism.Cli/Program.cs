using Spectre.Console;
using Prism.Core.Indexing;
using Prism.Core.Parsing;
using Prism.Core.Query;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    AnsiConsole.MarkupLine("[bold green]PRISM[/] - structured log query engine");
    AnsiConsole.MarkupLine("");
    AnsiConsole.MarkupLine("  [bold]prism[/] [cyan]<file>[/]                        interactive REPL");
    AnsiConsole.MarkupLine("  [bold]prism[/] [cyan]<file>[/] [yellow]\"<query>\"[/]             one-shot query");
    AnsiConsole.MarkupLine("  [bold]prism[/] [cyan]--tail <file>[/] [yellow][filter][/]        live tail");
    AnsiConsole.MarkupLine("  [bold]prism[/] [cyan]--stats <file>[/]               field statistics");
    AnsiConsole.MarkupLine("");
    AnsiConsole.MarkupLine("[grey]Examples:[/]");
    AnsiConsole.MarkupLine("  prism app.log");
    AnsiConsole.MarkupLine("  prism app.log \"level = \\\"error\\\"\"");
    AnsiConsole.MarkupLine("  prism --tail app.log \"level = \\\"error\\\"\"");
    AnsiConsole.MarkupLine("  prism --stats app.log");
    return 0;
}

if (args[0] is "--tail" or "-t")
{
    var tailFile   = args.Length >= 2 ? args[1] : null;
    var tailFilter = args.Length >= 3 ? string.Join(" ", args[2..]) : null;
    if (tailFile is null)
    {
        AnsiConsole.MarkupLine("[red]Usage:[/] prism --tail <file> [filter]");
        return 1;
    }
    Prism.Cli.TailCommand.Run(tailFile, tailFilter);
    return 0;
}

if (args[0] is "--stats" or "-s")
{
    var statsFile = args.Length >= 2 ? args[1] : null;
    if (statsFile is null)
    {
        AnsiConsole.MarkupLine("[red]Usage:[/] prism --stats <file>");
        return 1;
    }
    Prism.Cli.StatsCommand.Run(statsFile);
    return 0;
}

var filePath = args[0];

if (!File.Exists(filePath))
{
    AnsiConsole.MarkupLine($"[red]File not found:[/] {Markup.Escape(filePath)}");
    return 1;
}

LogIndex index = default!;

AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .SpinnerStyle(Style.Parse("green"))
    .Start($"Loading {Path.GetFileName(filePath)}...", ctx =>
    {
        var reader  = new LogReader();
        var entries = reader.ReadAll(filePath);
        index       = new LogIndex();
        index.AddRange(entries);
        ctx.Status($"Loaded {index.Count} entries");
    });

if (index.Count == 0)
    AnsiConsole.MarkupLine("[yellow]Warning:[/] no entries parsed. Check the file format.");

if (args.Length >= 2)
{
    // Strip --out <path> from args if present
    string? outPath  = null;
    var     queryArgs = args[1..].ToList();
    var     outIdx   = queryArgs.IndexOf("--out");
    if (outIdx >= 0 && outIdx + 1 < queryArgs.Count)
    {
        outPath = queryArgs[outIdx + 1];
        queryArgs.RemoveRange(outIdx, 2);
    }

    var pql = string.Join(" ", queryArgs);
    try
    {
        var result = Evaluator.Run(pql, index);

        if (outPath is not null)
        {
            Prism.Cli.Exporter.Export(result, outPath);
            AnsiConsole.MarkupLine(
                $"[green]Exported {result.Entries.Count} rows to[/] {Markup.Escape(outPath)}");
        }
        else
        {
            Prism.Cli.ResultRenderer.Render(result);
        }
    }
    catch (Exception ex) when (ex is LexerException or ParseException)
    {
        AnsiConsole.MarkupLine($"[red]Query error:[/] {Markup.Escape(ex.Message)}");
        return 1;
    }
}
else
{
    new Prism.Cli.ReplSession(index, filePath).Run();
}

return 0;

