using Spectre.Console;
using Prism.Core.Parsing;
using Prism.Core.Streaming;
using Prism.Core.Query;

namespace Prism.Cli
{
    public static class TailCommand
    {
        public static void Run(string filePath, string? filterPql)
        {
            if (!File.Exists(filePath))
            {
                AnsiConsole.MarkupLine($"[red]File not found:[/] {Markup.Escape(filePath)}");
                return;
            }

            TailFilter filter;
            try
            {
                filter = new TailFilter(filterPql);
            }
            catch (Exception ex) when (ex is LexerException or ParseException)
            {
                AnsiConsole.MarkupLine($"[red]Filter error:[/] {Markup.Escape(ex.Message)}");
                return;
            }

            var fileName = Path.GetFileName(filePath);
            var header   = filterPql is not null
                ? $"[bold green]PRISM tail[/]  {Markup.Escape(fileName)}  [yellow]{Markup.Escape(filterPql)}[/]  [grey]Ctrl+C to stop[/]"
                : $"[bold green]PRISM tail[/]  {Markup.Escape(fileName)}  [grey]Ctrl+C to stop[/]";

            AnsiConsole.MarkupLine(header);
            AnsiConsole.WriteLine();

            using var watcher = new TailWatcher(filePath);
            using var cts     = new CancellationTokenSource();

            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };

            watcher.EntryReceived += entry =>
            {
                if (!filter.Matches(entry)) return;
                RenderTailLine(entry);
            };

            watcher.ParseError += msg =>
                AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(msg)}");

            watcher.SeekToEnd();
            watcher.Start();

            AnsiConsole.MarkupLine("[grey]Watching for new lines...[/]");

            try { Task.Delay(Timeout.Infinite, cts.Token).Wait(); }
            catch (AggregateException) { }

            AnsiConsole.MarkupLine("[grey]Stopped.[/]");
        }

        private static readonly Dictionary<string, string> LevelColors =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["error"] = "red",   ["fatal"] = "bold red",
                ["warn"]  = "yellow",["warning"] = "yellow",
                ["info"]  = "green", ["debug"] = "grey",
                ["trace"] = "grey dim",
            };

        private static void RenderTailLine(LogEntry entry)
        {
            var ts = entry.Timestamp?.ToString("HH:mm:ss") ??
                     entry["ts"] ?? entry["time"] ?? string.Empty;

            var level   = entry.Level ?? string.Empty;
            var lvColor = LevelColors.TryGetValue(level, out var c) ? c : "white";
            var lvPad   = level.ToUpper().PadRight(5);

            var svc = entry.Service is { } s ? $"[cyan]{Markup.Escape(s)}[/] " : string.Empty;

            var msg = entry.Message ?? entry.RawLine;
            if (msg.Length > 120) msg = msg[..117] + "...";

            AnsiConsole.MarkupLine(
                $"[grey]{Markup.Escape(ts)}[/]  [{lvColor}]{Markup.Escape(lvPad)}[/]  {svc}[white]{Markup.Escape(msg)}[/]");
        }
    }
}