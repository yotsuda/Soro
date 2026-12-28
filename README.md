<p align="center"><img src="editors/vscode/icon.png" width="128" alt=""></p>

<h1 align="center">Soro</h1>

<p align="center"><b>A CSV file of any size, as a spreadsheet in VS Code. Logs and JSON too, read as tables.<br>
And a spreadsheet as code beside them, for you and your AI.</b></p>

> Soro is an early preview. Install it from the
> [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=yotsuda.soro).

[![Watch on YouTube: from a CSV file to a pivot and a chart, in 104 seconds](editors/vscode/media/screenshots/story.png)](https://youtu.be/fT_V1hADeQA)

*Watch: [from a CSV file to a pivot and a chart](https://youtu.be/fT_V1hADeQA) (104 seconds, with sound).*

![A CSV file of a million rows, open as a spreadsheet](editors/vscode/media/screenshots/grid.png)

## What it does

- **A CSV file opens as a spreadsheet.** Type into cells, paste a block copied from Excel, filter,
  sort, find and replace. A file of a million rows works as a small one does: Soro reads the file
  where it lies and keeps only your changes in memory.
- **Logs are read as tables.** Text logs, JSON Lines and CSV files can be joined into one table, by
  time. You find the slow lines, the errors, and what happened around them.
- **A text file beside the data says what it means.** This file is a *book* (`.soro`). It gives the
  columns types and units, adds calculated columns, makes pivots and charts, and says what must
  hold. Soro calculates it again as you type, and tells you what does not add up: the row and the
  reason.
- **An AI can write the book**, because it is text, and you can review it as a diff. Soro's MCP
  server comes with the extension: see [With an AI](#with-an-ai).

## A tour in pictures

**A book and its preview.** The text of the book is on the left. Its tables, pivots and charts are
on the right, calculated as you type.

![A book beside its preview: a pivot by month and region, and a line chart of it](editors/vscode/media/screenshots/book.png)

**Charts.** A chart is a few lines in the book. One word changes its kind.

![A stacked bar chart and a pie of a pivot, beside the lines of the book that make them](editors/vscode/media/screenshots/chart.png)

**Logs.** Three logs (an application, a web server, a database) in one table, by time. The slow
lines are marked with ★, and each row says which file and line it came from.

![Three logs side by side by time, the slow lines marked, and a pivot of them by source](editors/vscode/media/screenshots/logs.png)

**JSON Lines.** Each JSON object is a row, and its keys are the columns. The rows are numbered by
the lines of the file.

![A JSON Lines file as text beside the same file as a table](editors/vscode/media/screenshots/json.png)

The books of the pictures are in [`samples/tour`](samples/tour).

## A first book

`orders.csv`:

```
id,date,region,product,qty,price
1,2027-01-08,East,Notebook,120,4.50
2,2027-01-15,West,Desk,3,310
…
```

Press **Σ** at the top right of the file's grid, and Soro writes a first book for you, with a pivot
chosen from the columns. Or write one yourself. This is `sales.soro`, beside the CSV file:

```
table orders from "orders.csv"
  key id
  col qty : int
  col price : USD
  col amount = qty * price
  col month = date.yearMonth
  total qty, amount

pivot byRegion from orders
  rows region
  across month
  cell sum(amount)
  col total = sum(amount)
  total cell, total

check sum(byRegion.total) = sum(orders.amount)
```

Soro calculates it. Here is the pivot as `soro check` prints it (the preview shows the same as a
grid):

```
pivot byRegion: 3 rows from orders, key region
  region    2027-01    2027-02      total
  East    1,020 USD    620 USD  1,640 USD
  West      930 USD    144 USD  1,074 USD
  North       0 USD  2,600 USD  2,600 USD
  total   1,950 USD  3,364 USD  5,314 USD

checks: 1 of 1 hold
```

If one row of the CSV file has no price, Soro does not count it as zero. It tells you:

```
error SR301 line 5 (orders.amount): 'price' is empty, and an empty cell is not zero: write 'price ?? <value>' to say what it counts as [row '5']
```

To see how a number was calculated, use `soro explain`, or hover over the line:

```
byRegion["East"].total = sum(amount)   (line 13)
  sum(amount) = 1,640 USD
  => 1,640 USD
```

This book is in [`samples/sales`](samples/sales).

## Reading logs

A book reads each log as a table, and can put several of them into one table, by time:

```
table app from "app.log"
  format "{time:datetime} [{level}] [{thread}] {message}"
  col took = timespan(match(message, "(\d+ms)"))

table all from app as app, "web.jsonl" as web, "db.csv" as db
  col time
    of app = time
    of web = ts
    of db = at
  col source = source()
  col message
    of app = message
    of web = path + " " + text(status)
    of db = query + " " + error
  col took
    of app = took
    of web = ms * 1ms
    of db = took
  col file = file()
  col line = line()
  sort time
  mark where took >= 2s
```

- `format` writes a line as it looks, with each column in braces. For lines a format cannot read,
  use a regular expression (`pattern`). A line that is not read, such as a stack trace, stays with
  the row above it.
- `mark` puts a ★ on rows, in the preview and in the grid of the file itself.
- `250ms` is a length of time. `percentile(took, 95%)` is its 95th percentile.
  `next(time by thread)` is the time of the next line of the same thread.
- `file()`, `line()` and `source()` tell where each row came from.

A JSON Lines file can also be opened by itself as a table: right-click it and choose
**Open as a Grid**. So can a `.json` file that holds one array of objects.

One case gone through from the zip a customer sent to the answer sent back, for someone in technical
support: [docs/SUPPORT_LOGS.md](docs/SUPPORT_LOGS.md).

## Why a spreadsheet as code

- **Names, not cell addresses.** A formula is written once for a whole column, with column names:
  `amount = qty * price`.
- **Units are part of the numbers.** A unit is said once (`unit 円`, `unit 人月 = 20人日`), and `人日 × 円/人日` is `円`. `USD + JPY` is an error, not a sum.
- **Nothing is guessed.** An empty cell is not zero. A lookup that finds nothing is an error, with
  its row.
- **Checks stay in the file.** `check` lines say what must hold, and are checked again whenever the
  data changes.
- **The data stays plain.** The CSV files stay as any tool reads and writes them. The book is a
  second, small file.
- **It is text.** It goes into git and is reviewed as a diff. An AI can read and write all of it,
  while a workbook's formulas are spread over cells you never see at once.

A book can also filter and sort (`where`, `sort`), join tables (`join`, `left join`, `full join`),
hold two tables that should agree against each other row by row (`compare`: what differs, and what
only one of them has), lay tables out side by side (`view`), hold tables written in the book itself, and show Markdown
texts that quote its numbers (`{{ sum(orders.amount) }}`). A cell typed in the preview is written
to its row in the CSV file. A book can be exported to **an Excel workbook of formulas** (tables,
structured references, named cells) that calculates the same by itself.

**Charts** are a few lines: `chart NAME from TABLE`, then `kind bar` and `y COLUMN, …`. The kinds
are `bar`, `barh`, `stack`, `line`, `area`, `scatter` and `pie`; the other lines are the same for every kind.
You can change the kind with one word, a button in the preview, or Ctrl+Shift+Up and Down. A chart
can be exported as a PNG or SVG picture.

**Numbers you can check.** The foot of the preview always says how the book stands: how many of
its checks hold, what was found, and how old the data is; pressed, it lists the checks, the
findings and the files read. A number in a page opens the rows it was counted from when pressed, a
place (`app.log:120`) opens the file at that line, and a number that changed since the last
calculation is marked.

**The book as code.** In the editor, F2 renames a column, a value, a mark, a table or a chart
wherever the book says it; Shift+F12 finds where a name is used; the light bulb turns a condition
written out into a `subset` with a name, and offers the fix a finding suggests. A book made from a
file or a folder is opened unsaved: nothing is written until you save it.

Everything, in detail: [docs/FEATURES.md](docs/FEATURES.md). The language:
[docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md).

## Finding values: solve

A book can ask for numbers instead of being given them: the price that breaks even, the best way
to share out a budget.

```
value design = 10days
value build = 20days
value cost = design * 900USD/days + build * 700USD/days
value profit = (design + build) * 1100USD/days - cost

solve plan
  vary design, build
  maximize profit
  subject to cost <= 30000USD
  subject to design >= 10days
  subject to build >= 0days
```

After solving, the book says `value build = 30days`, and Soro reports:

```
solve plan: optimal: `profit` is as large as it can be under the conditions
  design = 10days
  build = 30days   (was 20days)
  maximize profit = 14,000 USD   (was 10,000 USD)
  ✓ cost <= 30000USD   (30,000 USD <= 30,000 USD)
  ✓ design >= 10days   (10 days >= 10 days)
  ✓ build >= 0days   (30 days >= 0 days)
```

Solving is a command: **Solve** in the editor or the preview, `soro solve`, or the tool an AI
calls. It writes the numbers it found into the `value` lines, and says whether they are the best
there are. Calculating the book never solves anything by itself, so the book always comes to the
same result.

**Scenarios and tests** try the book with other values, without changing it. A `scenario` shows
the results side by side with the book as written. A `test` says what the book must come to with
given values: a `check` is about the data, a `test` is about the formulas.

## The grid

Opening a CSV file opens the grid. (To see the text, use *Open With… → Text Editor*.)

- **Any size.** VS Code does not give an extension a file over 50 MB, so many CSV extensions cannot
  open one. Soro reads the file from the disk: it notes where each row starts and reads only the
  rows in view. The first rows appear at once, while the rest of the file is still being read.
- **Edit as in a spreadsheet**: type, paste a block, cut, delete, add and remove rows and columns.
  Undo, redo and save are VS Code's own. Saving keeps the file's encoding, separator and line
  breaks.
- **Filter, sort, find and replace** work on every row without loading the file. The bar under the
  grid shows the sum, average and count of the numbers you select.
- **Encodings and separators are detected**: UTF-8, UTF-16, Shift_JIS, EUC-JP, GB18030, Big5,
  EUC-KR, Windows-1252; comma, tab, semicolon, bar.

How fast? Two files: a wide one (624 MB, 200,000 rows × 40 columns) and a long one (1.6 GB,
16 million rows × 11 columns, fifteen times what one Excel sheet holds). Measured on one desktop
machine (24 logical processors) with the files on an SSD and already cached; a rough measure,
not a careful benchmark. On a hard disk, or the first time a file is read, opening and saving take
longer.

| | 624 MB, 200 thousand rows | 1.6 GB, 16 million rows |
|---|---|---|
| The first rows on the screen | about 15 ms | about 20 ms |
| Open (the whole file read) | about 0.9 s | 3 s |
| Read the rows in view, anywhere in the file | under 1 ms | under 1 ms |
| Type into a cell | 0.1 ms | 0.1 ms |
| Paste 1,000 rows × 3 columns | 0.1 s | 0.08 s |
| Filter a column | 0.1 s | 0.3 s |
| Sort by a column | 0.1 s | 0.8–4.3 s |
| Save | 0.6 s | 1.5 s |
| Memory held for the file | about 2 MB | about 145 MB |

Reading, typing and pasting cost the same in both files: the cost depends on the rows touched, not
on the size of the file. The memory is 9 bytes per row, for where each row starts. A sort or filter
uses more while it runs (up to a gigabyte for the long file) and gives it back after.

When you change something, Soro recalculates only what the change affects. On the same machine, a
cell typed in a million-row file that a book reads, sums, groups and checks is recalculated in
about a twentieth of a second.

## With an AI

**Analyze a folder of logs with Claude Code, in three steps:**

1. Install the extension (see [Installing](#installing)). Where Claude Code is installed, Soro asks whether to add its MCP server
   to Claude Code.
2. Answer **Add**.
3. Start Claude Code in the folder of your logs (one already open does not see the server until it
   is started again), and ask: *"Analyze the logs in this folder."*

That is all. Claude Code looks at the logs with Soro's tools, writes a book that reads them, and
tells you what it found. Open the book in VS Code to see its tables and charts, and to check
the numbers yourself.

An AI that writes a spreadsheet cannot see what its formulas come to. A book is text it can read
and write whole. Soro tells it what is wrong and where, and the checks stay in the file to catch
the next mistake.

Soro's **MCP server** comes with the extension. With it, an AI can look at a CSV file or a log
without reading all of it, write a book and have it checked, ask how a cell got its value, run
queries, edit rows, solve a `solve` block, and export.

- **VS Code's chat** (1.101 and later) gets the server as soon as the extension is installed.
- **Claude Code**: Soro asks once whether to add the server to it, and adds nothing without your
  yes. You can also use **Soro: Add the MCP Server to Claude Code** and **Soro: Remove the MCP
  Server from Claude Code** from the Command Palette. Uninstalling the extension removes the
  server's copy, and its registration in Claude Code if it points to that copy.

## Your data stays on your machine

Soro sends nothing anywhere: no telemetry, no account, no network. The MCP server talks only to
the AI client on your machine that starts it. Used with an AI, what Soro's tools answer (a few rows,
totals, findings) is part of the conversation, and reaches the AI's provider as the rest of it does:
`mask` keeps a column or what looks like a secret out of every answer, and `SORO_MCP_RECORD` keeps a
record of every answer, word for word, for an audit. For a security review, what
Soro reads, writes and runs, and how the network was checked:
[docs/SECURITY-REVIEW.md](docs/SECURITY-REVIEW.md).

## Not there yet

- Adding or removing a column is refused for a file over 256 MB (rows, cells, filters and sorts
  have no such limit).
- For a large CSV file (over 16 MB), a book reads only the columns it names; the others are shown
  but not checked. A large file edited in the grid reaches the book when it is saved. Several files
  read together (`from "runs/*.csv"`) are read whole, and what a book reads is kept in memory: data
  larger than the machine's memory is not for Soro yet.
- Units of one kind are converted only when asked (`長さ in m`), and there are no exchange rates:
  `USD` and `JPY` do not add up.
- `solve` finds the best answer only when the problem is linear in the values it varies.
- Soro was made and tried on Windows. macOS and Linux are built and tested only by CI.

## Installing

Install [Soro CSV and Log Spreadsheet](https://marketplace.visualstudio.com/items?itemName=yotsuda.soro)
from the Marketplace, or run `code --install-extension yotsuda.soro`. It needs nothing else: it
carries its language server, MCP server and command line, with .NET inside them, for Windows (x64,
Arm64), macOS (Intel, Apple silicon) and Linux (x64, Arm64, Arm32, Alpine). The `soro` command is on
the PATH of VS Code's terminals; to have it in any terminal, take the archive of your platform from
the [Releases](https://github.com/yotsuda/soro/releases) and put its folder on your PATH.

To build it from the source and install it into VS Code instead, you need the
[.NET 10 SDK](https://dotnet.microsoft.com/download), Node.js and PowerShell 7:

```
pwsh tools/Package-And-Install.ps1
```

Then run *Developer: Reload Window*. With `-NoInstall`, it only builds `editors/vscode/soro.vsix`.

Soro uses the language VS Code uses (Japanese with the Japanese language pack). The setting
`soro.language` (`auto`, `en`, `ja`) changes it.

## What is here

- **The core** (C#, .NET 10): the CSV reader that edits a file where it lies
  (`Soro.Core/Tools/CsvStore.cs`), an incremental tree for CSV text being typed, and the book's
  parser and calculator. Both the CSV text and the book are kept as trees whose unchanged parts are
  shared from one version to the next, and every result is remembered with what it read: a change
  recalculates only what depends on it (see [docs/DESIGN.md](docs/DESIGN.md) §11).
- **The language server** (`soro-lsp`): gives the grid its rows and makes its changes, and gives
  books their findings, completion, hovers and outline.
- **The VS Code extension** (`editors/vscode`): the grid as a custom editor for CSV files, the
  preview of a book beside its text, and export.
- **The MCP server** (`soro-mcp`), for Claude Code or any MCP client. Its guide for the AI is
  [docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md).
- **The command line** (`soro`):
  - `soro check BOOK.soro [--json]`: calculate the book (tables, checks, findings). Several books, or a pattern
    (`soro check "reports/**/*.soro" --brief`), are calculated in turn, with a line of those that did not end well at
    the end. It ends with 1 when a book has an error (a check that does not hold, a test that fails), and with 0 when
    none has (`--strict`: a warning too), for CI and cron
  - `soro explain BOOK.soro CELL`: how one cell got its value
  - `soro query BOOK.soro QUERY`: rows, or an expression (both end with 1, the reason on standard error, when
    what was asked could not be answered: a column or a table not there, a condition that cannot be read)
  - `soro inspect FILE.csv`: what each column of a CSV file holds (of a folder: its files by their kinds, and a book to start from)
  - `soro new FOLDER`: that book written beside the folder, calculated, and its overview shown: a folder of logs to who
    wrote when and how grave in one command, with no AI (in VS Code: right-click the folder or the zip, New Soro Book of What Is in Here)
  - `soro export BOOK.soro [OUT.xlsx]`: an Excel workbook that calculates the same
  - `soro export BOOK.soro [OUT] --tab NAME`: one tab alone, a page as Markdown (or, by `OUT`, `.html`, `.pdf` or `.docx`) or a table as CSV (`--sources`: each number a page quotes with a footnote of what it was worked out from; `--evidence`: after the page, the rows it rests on as their files have them)
  - `soro solve BOOK.soro [NAME]`: solve a `solve` block and write the values into the book

The language server, the MCP server and the command line use the server garbage collector: a large
book (a folder of logs with a million rows) is calculated in about two thirds of the time, using
more memory. To use less memory (many runs side by side, a small machine), start them with
`DOTNET_gcServer=0`; in VS Code, set `soro.server.gc` to `workstation`.

More samples are in [`samples/`](samples); most of them are written in Japanese, which a book may
be (names can be in any letters).

## Building

```
dotnet build Soro.slnx
dotnet test Soro.slnx
pwsh tools/Test-Extension.ps1     # the extension in a real VS Code, on a profile of its own
```

`tools/Check-Xlsx.ps1` opens exported workbooks in Excel and compares what Excel calculates with
what Soro calculated (it needs Excel).

## Documents

- [docs/FEATURES.md](docs/FEATURES.md): everything the grid and the book do
- [docs/SUPPORT_LOGS.md](docs/SUPPORT_LOGS.md): a customer's logs, from the zip to the answer (for technical support; in Japanese, [docs/SUPPORT_LOGS.ja.md](docs/SUPPORT_LOGS.ja.md))
- [docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md): how to write a book (the guide the MCP server gives an AI)
- [CHANGELOG.md](CHANGELOG.md): what each version brought
- [docs/DESIGN.md](docs/DESIGN.md): the design and why it is so (in Japanese)
- [docs/RELEASE.md](docs/RELEASE.md): how a version is released (in Japanese)
- [docs/HANDOFF.md](docs/HANDOFF.md): where the work stands (in Japanese)

## The name

Soro (揃) means "aligned": rows and columns that line up, numbers that add up. It is also the first
half of *soroban* (算盤), the abacus, and of *solver*.

## License

Apache-2.0. See [LICENSE](LICENSE), [NOTICE](NOTICE) and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
