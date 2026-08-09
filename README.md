# PRISM

**A structured log query engine with a terminal UI, built from scratch in C#.**

PRISM parses structured log files (JSON Lines, Logfmt, Apache), indexes every field in memory, and gives you an interactive query shell, a live tail, and a stats dashboard - all in the terminal.

---

## Features

| Feature | Detail |
|---|---|
| **Log parsing** | JSON Lines, Logfmt, Apache Common/Combined - auto-detected per line |
| **Field index** | In-memory inverted index, O(1) exact-match lookup |
| **PQL** | Purpose-built query language: filter, select, count, group, top, sort, limit |
| **Interactive REPL** | Query shell with `:help`, `:stats`, `:fields`, `:history` commands |
| **Live tail** | `--tail` mode streams new lines as they are appended, with optional PQL filter |
| **Stats dashboard** | `--stats` mode shows level distribution, field coverage, error rate, time range |
| **Export** | `--out results.csv` / `--out results.json` from any one-shot query |
| **127 tests** | Parsing, indexing, lexer, parser, evaluator, streaming, integration |

---

## Quick start

```bash
# Build
dotnet build

# Run tests
dotnet test

# Interactive REPL
prism app.log

# One-shot query
prism app.log "level = \"error\""

# Live tail with filter
prism --tail app.log "level = \"error\""

# Stats dashboard
prism --stats app.log

# Export
prism app.log "status >= 500 SORT BY timestamp DESC" --out server-errors.csv
```

---

## PQL - PRISM Query Language

### Filter

```
level = "error"
level != "debug"
message ~ "timeout"          # contains (case-insensitive)
message !~ "health"          # not contains
path ^= "/api"               # starts with
message ~ /time+out/         # regex
status >= 500                # numeric comparison
```

### Combinators

```
level = "error" AND service = "db"
level = "error" OR level = "fatal"
NOT level = "debug"
(level = "error" OR level = "warn") AND service = "api"
```

### Select

```
SELECT *                              -- all fields
SELECT level, message, timestamp      -- project fields
SELECT * WHERE level = "error"
SELECT * SORT BY timestamp DESC LIMIT 50
SELECT level, msg WHERE status >= 500 SORT BY status DESC LIMIT 20
```

### Count

```
COUNT
COUNT WHERE level = "error"
COUNT GROUP BY level
COUNT GROUP BY service WHERE level = "error"
```

### Top

```
TOP 10 BY timestamp
TOP 5 BY latency DESC WHERE service = "api"
```

---

## Architecture

```
Prism.Core/
├── Parsing/        # ILogParser, JsonLinesParser, LogfmtParser, ApacheLogParser, LogReader
├── Indexing/       # LogIndex (inverted field index), FieldStats
├── Query/          # Lexer → Token → Parser → AST → Evaluator → QueryResult
└── Streaming/      # TailWatcher (FileSystemWatcher), TailFilter

Prism.Cli/
├── Program.cs      # Argument dispatch
├── ReplSession.cs  # Interactive query shell
├── ResultRenderer.cs # Spectre.Console table output
├── TailCommand.cs  # Live tail mode
├── StatsCommand.cs # Stats dashboard
└── Exporter.cs     # CSV / JSON / TSV export
```

### Query pipeline

```
PQL string
  → Lexer          tokenises into Token[]
  → Parser         builds AST (FilterQuery | SelectQuery | CountQuery | TopQuery)
  → Evaluator      walks AST against LogIndex
  → QueryResult    entries | groups | count
  → ResultRenderer Spectre.Console table
```

### Log formats

| Format | Example |
|--------|---------|
| JSON Lines | `{"level":"error","msg":"boom","ts":"2026-01-01T10:00:00Z"}` |
| Logfmt | `level=error msg="connection refused" service=db` |
| Apache Common | `127.0.0.1 - frank [10/Oct/2000:13:55:36 -0700] "GET / HTTP/1.1" 200 2326` |
| Apache Combined | Common + `"referer" "user-agent"` |

Nested JSON objects are flattened with dot notation: `{"http":{"status":200}}` becomes `http.status=200`.

---

## REPL commands

```
:help      show all PQL syntax and commands
:fields    list every field name seen in the file
:stats     field distribution table
:history   recent queries
:clear     clear screen
:quit      exit
```

---

## Project structure

```
prism/
├── src/
│   ├── Prism.Core/          # parsing, indexing, query engine, streaming
│   └── Prism.Cli/           # Spectre.Console TUI and CLI
└── tests/
    └── Prism.Tests/
        ├── Parsing/         # parser unit tests
        ├── Indexing/        # index unit tests
        ├── Query/           # lexer, parser, evaluator tests
        ├── Streaming/       # tail watcher and filter tests
        └── Integration/     # end-to-end file → query → result tests
```

---

## Test coverage

| Suite       | Tests | Covers                                               |
|-------------|-------|------------------------------------------------------|
| Parsing     |   21  | JSON, Logfmt, Apache parsers, auto-detect, LogReader |
| Indexing    |   13  | Exact, contains, prefix, numeric range, stats        |
| Lexer       |   21  | All token types, operators, keywords, edge cases     |
| Parser      |   24  | All query types, precedence, error recovery          |
| Evaluator   |   25  | Filter, select, count, top, projection, sorting      |
| Streaming   |   10  | Tail watcher, seek, append detection, filter         |
| Integration |   13  | File to result, all formats, all query types         |

---

## Tech stack

- **Language:** C# .NET 9
- **TUI:** Spectre.Console
- **Tests:** xUnit + FluentAssertions
- **Build:** dotnet CLI

---

*Built as part of a portfolio demonstrating language parsing, data indexing, and terminal UI in C#.*