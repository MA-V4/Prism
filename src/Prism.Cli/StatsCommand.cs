using Spectre.Console;
using Prism.Core.Indexing;
using Prism.Core.Parsing;

namespace Prism.Cli
{
    public static class StatsCommand
    {
        private static readonly Dictionary<string, string> LevelColors =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["error"]   = "red",
                ["fatal"]   = "bold red",
                ["warn"]    = "yellow",
                ["warning"] = "yellow",
                ["info"]    = "green",
                ["debug"]   = "grey",
                ["trace"]   = "grey dim",
            };

        public static void Run(string filePath)
        {
            if (!File.Exists(filePath))
            {
                AnsiConsole.MarkupLine($"[red]File not found:[/] {Markup.Escape(filePath)}");
                return;
            }

            LogIndex index = default!;

            AnsiConsole.Status()
                .Spinner(Spinner.Known.Dots)
                .SpinnerStyle(Style.Parse("green"))
                .Start("Analysing...", _ =>
                {
                    var entries = new LogReader().ReadAll(filePath);
                    index = new LogIndex();
                    index.AddRange(entries);
                });

            if (index.Count == 0)
            {
                AnsiConsole.MarkupLine("[yellow]No entries parsed.[/]");
                return;
            }

            AnsiConsole.WriteLine();
            RenderHeader(filePath, index);
            AnsiConsole.WriteLine();
            RenderLevelDistribution(index);
            AnsiConsole.WriteLine();
            RenderFieldBreakdown(index, "service", "SERVICE BREAKDOWN", "cyan");
            AnsiConsole.WriteLine();
            RenderFieldCoverage(index);
            AnsiConsole.WriteLine();
            RenderErrorRate(index);
            AnsiConsole.WriteLine();
            RenderTimeRange(index);
            AnsiConsole.WriteLine();
        }

        //  Header 

        private static void RenderHeader(string filePath, LogIndex index)
        {
            var rule = new Rule(
                $"[bold green]PRISM[/] [grey]Stats[/]  [white]{Markup.Escape(Path.GetFileName(filePath))}[/]  [grey]{index.Count:N0} entries[/]");
            rule.RuleStyle("grey23");
            AnsiConsole.Write(rule);
        }

        //  Level distribution 

        private static void RenderLevelDistribution(LogIndex index)
        {
            AnsiConsole.MarkupLine("[bold]  LEVEL DISTRIBUTION[/]");
            AnsiConsole.WriteLine();

            var stats  = index.GetStats("level", 10);
            if (stats.TotalEntries == 0)
            {
                AnsiConsole.MarkupLine("  [grey]No level field found.[/]");
                return;
            }

            var total   = (double)stats.TotalEntries;
            var maxBar  = 36;

            foreach (var (value, count) in stats.TopValues)
            {
                var pct      = count / total;
                var barLen   = Math.Max(1, (int)(pct * maxBar));
                var bar      = new string('█', barLen).PadRight(maxBar, '░');
                var color    = LevelColors.TryGetValue(value, out var c) ? c : "white";
                var label    = value.ToUpper().PadRight(8);
                var countStr = count.ToString().PadLeft(4);
                var pctStr   = $"{pct:P0}".PadLeft(5);

                AnsiConsole.MarkupLine(
                    $"  [{color}]{Markup.Escape(label)}[/]  [{color}]{bar}[/]  {countStr}  [grey]{pctStr}[/]");
            }
        }

        //  Generic field breakdown 

        private static void RenderFieldBreakdown(
            LogIndex index, string field, string title, string color)
        {
            var stats = index.GetStats(field, 10);
            if (stats.TotalEntries == 0) return;

            AnsiConsole.MarkupLine($"[bold]  {title}[/]");
            AnsiConsole.WriteLine();

            var total  = (double)stats.TotalEntries;
            var maxBar = 36;

            foreach (var (value, count) in stats.TopValues)
            {
                var pct      = count / total;
                var barLen   = Math.Max(1, (int)(pct * maxBar));
                var bar      = new string('█', barLen).PadRight(maxBar, '░');
                var label    = Markup.Escape(value.PadRight(12));
                var countStr = count.ToString().PadLeft(4);
                var pctStr   = $"{pct:P0}".PadLeft(5);

                AnsiConsole.MarkupLine(
                    $"  [{color}]{label}[/]  [{color}]{bar}[/]  {countStr}  [grey]{pctStr}[/]");
            }
        }

        //  Field coverage table 

        private static void RenderFieldCoverage(LogIndex index)
        {
            AnsiConsole.MarkupLine("[bold]  FIELD COVERAGE[/]");
            AnsiConsole.WriteLine();

            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderColor(Color.Grey23)
                .AddColumn(new TableColumn("[bold]Field[/]"))
                .AddColumn(new TableColumn("[bold]Unique[/]").RightAligned())
                .AddColumn(new TableColumn("[bold]Coverage[/]").RightAligned())
                .AddColumn(new TableColumn("[bold]Top value[/]"));

            var total = (double)index.Count;

            foreach (var stats in index.AllStats(topN: 1)
                                       .OrderByDescending(s => s.TotalEntries)
                                       .Take(12))
            {
                var coverage = stats.TotalEntries / total;
                var top      = stats.TopValues.FirstOrDefault();
                var topStr   = top.Value is not null
                    ? $"{Markup.Escape(top.Value)} [grey]({top.Count})[/]"
                    : string.Empty;

                var coverageColor = coverage >= 0.9 ? "green"
                                  : coverage >= 0.5 ? "yellow"
                                  : "red";

                table.AddRow(
                    Markup.Escape(stats.FieldName),
                    stats.UniqueValues.ToString(),
                    $"[{coverageColor}]{coverage:P0}[/]",
                    topStr);
            }

            AnsiConsole.Write(table);
        }

        //  Error rate 

        private static void RenderErrorRate(LogIndex index)
        {
            var levelStats = index.GetStats("level", 20);
            if (levelStats.TotalEntries == 0) return;

            var errors = levelStats.TopValues
                .Where(v => v.Value.Equals("error", StringComparison.OrdinalIgnoreCase)
                         || v.Value.Equals("fatal", StringComparison.OrdinalIgnoreCase)
                         || v.Value.Equals("err",   StringComparison.OrdinalIgnoreCase))
                .Sum(v => v.Count);

            var total   = (double)levelStats.TotalEntries;
            var rate    = errors / total;
            var barLen  = Math.Max(0, (int)(rate * 40));
            var bar     = new string('█', barLen).PadRight(40, '░');
            var color   = rate >= 0.5 ? "bold red" : rate >= 0.2 ? "yellow" : "green";

            AnsiConsole.MarkupLine("[bold]  ERROR RATE[/]");
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine(
                $"  [{color}]{bar}[/]  [{color}]{rate:P1}[/]  [grey]({errors} of {(int)total})[/]");
        }

        //  Time range 

        private static void RenderTimeRange(LogIndex index)
        {
            var tsField = new[] { "timestamp", "ts", "time", "@timestamp" }
                .FirstOrDefault(f => index.GetStats(f).TotalEntries > 0);

            if (tsField is null) return;

            var times = index.AllEntries
                .Select(e => e[tsField])
                .Where(v => v is not null)
                .Select(v => DateTimeOffset.TryParse(v, out var dt) ? dt : (DateTimeOffset?)null)
                .Where(dt => dt.HasValue)
                .Select(dt => dt!.Value)
                .ToList();

            if (times.Count == 0) return;

            var min = times.Min().ToString("yyyy-MM-dd HH:mm:ss zzz");
            var max = times.Max().ToString("yyyy-MM-dd HH:mm:ss zzz");

            AnsiConsole.MarkupLine("[bold]  TIME RANGE[/]");
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine(
                $"  [green]{Markup.Escape(min)}[/]  [grey]→[/]  [green]{Markup.Escape(max)}[/]");
        }
    }
}