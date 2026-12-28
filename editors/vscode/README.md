# Soro CSV and Log Spreadsheet

**A CSV file of any size, as a spreadsheet in VS Code. Logs and JSON too, read as tables. And a
spreadsheet as code beside them, for you and your AI.**

[![Watch on YouTube: from a CSV file to a pivot and a chart, in 104 seconds](https://raw.githubusercontent.com/yotsuda/Soro/main/editors/vscode/media/screenshots/story.png)](https://youtu.be/fT_V1hADeQA)

*Watch: [from a CSV file to a pivot and a chart](https://youtu.be/fT_V1hADeQA) (104 seconds, with sound).*

![A CSV file of a million rows, open as a spreadsheet](https://raw.githubusercontent.com/yotsuda/Soro/main/editors/vscode/media/screenshots/grid.png)

- **Open a CSV file and it is a spreadsheet.** Type into cells, paste a block copied from Excel,
  filter, sort, find and replace, on a file of a million rows as on a small one. The file is read
  where it lies; only what you change is kept in memory.
- **Read logs as tables.** Text logs, JSON Lines and CSV, several of them joined into one table by
  time: find the slow lines, the errors, and what happened around them.
- **Say what the data means, in a text file beside it.** A *book* (`.soro`) gives the columns their
  types and units, adds calculated columns, makes pivots and charts, and states what must hold.
  Soro calculates it again as you type, and says what does not add up, with the row and the reason.
- **Because the book is text, an AI can write it**, and you can read the diff. Soro's MCP server
  comes inside the extension: see [With an AI](#with-an-ai).

> Soro is an early preview.

## From a CSV file to a pivot and a chart

![A book beside its preview: a pivot by month and region, and a line chart of it](https://raw.githubusercontent.com/yotsuda/Soro/main/editors/vscode/media/screenshots/book.png)

Press **Σ** at the top right of a CSV file's grid and Soro writes a first book for you, with a pivot
chosen from what the columns hold. Or write one: this is a book beside `orders.csv`.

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

What it comes to (as `soro check` prints it; the preview beside the text shows the same as grids,
calculated again as you type):

```
pivot byRegion: 3 rows from orders, key region
  region    2027-01    2027-02      total
  East    1,020 USD    620 USD  1,640 USD
  West      930 USD    144 USD  1,074 USD
  North       0 USD  2,600 USD  2,600 USD
  total   1,950 USD  3,364 USD  5,314 USD

checks: 1 of 1 hold
```

Take the price out of one row of the CSV file, and Soro does not treat it as zero:

```
error SR301 line 5 (orders.amount): 'price' is empty, and an empty cell is not zero: write 'price ?? <value>' to say what it counts as [row '5']
```

Ask how a number came about (`soro explain`, or hover the line):

```
byRegion["East"].total = sum(amount)   (line 13)
  sum(amount) = 1,640 USD
  => 1,640 USD
```

The book of the pictures is
[`samples/tour/trends.soro`](https://github.com/yotsuda/Soro/blob/main/samples/tour/trends.soro);
the one above is [`samples/sales`](https://github.com/yotsuda/Soro/tree/main/samples/sales).

## Charts

![A stacked bar chart and a pie of a pivot, beside the lines of the book that make them](https://raw.githubusercontent.com/yotsuda/Soro/main/editors/vscode/media/screenshots/chart.png)

A chart is a few lines under a table or a pivot: `chart NAME from TABLE`, `kind bar` and
`y COLUMN, …`. The kind is a line of its own (`bar`, `barh`, `stack`, `line`, `area`, `pie`), and the
other lines are the same for every kind, so a chart is turned into another by one word, by a button
in the preview, or by Ctrl+Shift+Up and Down. A chart is exported as a picture, PNG or SVG.

## Logs

![Three logs side by side by time, the slow lines marked, and a pivot of them by source](https://raw.githubusercontent.com/yotsuda/Soro/main/editors/vscode/media/screenshots/logs.png)

A book reads logs as tables, and puts several of them into one table, by time:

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

- `format` says a line as it is written, each column in braces; a regular expression
  (`pattern`) reads what a format cannot. A line it does not read, as a stack trace, stays with the
  row above.
- `mark` puts a ★ on rows, in the book's preview and in the grid of the file itself.
  `app marked within 5 rows` asks for each marked row with five rows around it.
- `250ms` is a length of time, `percentile(took, 95%)` its p95, and `next(time by thread)` the next
  line of the same thread: the line before a long silence.
- `file()`, `line()` and `source()` say where every row came from.

The book of the picture is
[`samples/tour/logs/incident.soro`](https://github.com/yotsuda/Soro/blob/main/samples/tour/logs/incident.soro).

### JSON Lines in the grid

![A JSON Lines file as text beside the same file as a table](https://raw.githubusercontent.com/yotsuda/Soro/main/editors/vscode/media/screenshots/json.png)

A file of lines that each hold one JSON object (JSON Lines, or a log that writes a time before each
object) opens as a table: each object is a row and its keys are the columns, a key inside an object
a column of its own. So does a `.json` file of one array of objects. Right-click the file and
choose **Open as a Grid**; filter, sort and search it, or read it from a book. The rows are numbered
by the lines the text editor has them on.

## Why spreadsheets as code

- **Names, not cell addresses.** A formula is written once for a column, with the names of
  columns: `amount = qty * price`.
- **Units are part of the numbers.** A unit is said once (`unit 円`, `unit 人月 = 20人日`), and `人日 × 円/人日` is `円`; `USD + JPY` is an error, not a sum.
- **Nothing is guessed.** An empty cell is not zero; a lookup that finds nothing is an error with
  its row; a name means one thing.
- **Checks stay in the file.** `check` lines say what must hold, and are held to every time the
  data changes.
- **The data stays plain.** The CSV files are as any tool reads and writes them; the book is a
  second, small file that says what they mean.
- **It is text.** It goes into git, it is reviewed as a diff, and an AI reads and writes all of
  it, where a workbook's formulas are scattered over cells nobody sees at once.

What a book can say besides: `where` and `sort`, `join` (`left join`, `full join`), `compare` (two
tables that should agree, row against row: what differs, and what only one has), pivots whose
rows open to show what stands behind them, `view`, tables written in the book itself, and texts in
Markdown that quote its numbers (`{{ sum(orders.amount) }}`), on a page of their own or over a
table. Its preview is a grid too: a cell typed there goes to its row of the CSV file, and a pivot
is put together from lists over it. A book exports to **an Excel workbook of formulas** (tables,
structured references, named cells) that calculates the same by itself.

**Numbers you can check.** The foot of the preview always says how the book stands: how many of
its checks hold, what was found, and how old the data is; pressed, it lists the checks, the
findings and the files read. A number in a page opens the rows it was counted from when pressed, a
place (`app.log:120`) opens the file at that line, and a number that changed since the last
calculation is marked. What you select in the text is shown in the preview, and the other way
about.

**The book as code.** F2 renames a column, a value, a mark, a table or a chart wherever the book
says it; Shift+F12 finds where a name is used; the light bulb turns a condition written out into
a `subset` with a name, and offers the fix a finding suggests. A book made from a file or a folder
is opened unsaved: nothing is written until you save it.

Everything, in detail: [docs/FEATURES.md](https://github.com/yotsuda/Soro/blob/main/docs/FEATURES.md).
The language: [docs/GUIDE_FOR_LLM.md](https://github.com/yotsuda/Soro/blob/main/docs/GUIDE_FOR_LLM.md).

## Finding values: solve

A book can ask for numbers instead of being given them: what price breaks even, how to share out a
budget.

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

Solved, the book says `value build = 30days`, and:

```
solve plan: optimal: `profit` is as large as it can be under the conditions
  design = 10days
  build = 30days   (was 20days)
  maximize profit = 14,000 USD   (was 10,000 USD)
  ✓ cost <= 30000USD   (30,000 USD <= 30,000 USD)
  ✓ design >= 10days   (10 days >= 10 days)
  ✓ build >= 0days   (30 days >= 0 days)
```

Calculating the book solves nothing: its values are numbers written in it, so it comes to the same
every time. Solving is a command (**Solve** over the block in the editor or in the preview,
`soro solve`, or the tool an AI calls), and it writes the numbers found into the `value` lines, with
what they are: the best there is, values that meet the conditions, none that do, no end to it (a
condition is missing), or not solvable by Soro. What is linear in the values is solved to the best,
with whole numbers where a value says `: int`; one value that makes an equation hold is found when
it is not.

**Scenarios and tests** are the book with other values, without changing it. A `scenario` gives
some values other numbers (`given sales = 1200`), and the scenarios are laid out side by side with
the book as written. A `test` says what the book must come to with given values (`given sales = 1000`,
`expect profit = 200`): where a `check` is about the data, a test is about the formulas.

## The grid

Opening a CSV file opens the grid. (The text is still there: *Open With… → Text Editor*.)

- **Any size.** VS Code does not hand a file over 50 MB to an extension, so many CSV extensions
  cannot open one. Soro reads the file itself, and not into memory: it notes where each record
  starts and reads the rows in view. The first rows are on the screen at once, while the rest of
  a large file is still being gone over.
- **Editing as in a spreadsheet**: type, paste a block, cut, delete, put rows and columns in and
  take them out. Undo, redo and save are VS Code's own, and a save keeps the file's encoding, its
  separator and its line breaks.
- **Filter, sort, find and replace** look at every row without loading the file: a filter reads
  the one column it needs. The bar under the grid gives the sum, the average and the count of the
  numbers selected, as a spreadsheet does.
- **Encodings and separators are found from the file**: UTF-8, UTF-16, Shift_JIS, EUC-JP, GB18030,
  Big5, EUC-KR, Windows-1252; comma, tab, semicolon, bar.

How fast, on two files: one wide (624 MB, 200,000 rows × 40 columns) and one long (1.6 GB,
16 million rows × 11 columns, fifteen times the rows a sheet of Excel holds). One desktop
machine (24 logical processors), the files on an SSD and already in the system's cache; measured
by us in the server, not the screen, and not a careful benchmark. On a hard disk, or for a file
read for the first time, opening and saving take longer:

| | 624 MB, 200 thousand rows | 1.6 GB, 16 million rows |
|---|---|---|
| The first rows on the screen | about 15 ms | about 20 ms |
| Open (all of it gone over) | about 0.9 s | 3 s |
| Read the rows in view, anywhere in the file | under 1 ms | under 1 ms |
| Type into a cell | 0.1 ms | 0.1 ms |
| Paste 1,000 rows × 3 columns | 0.1 s | 0.08 s |
| Filter a column | 0.1 s | 0.3 s |
| Sort by a column | 0.1 s | 0.8–4.3 s |
| Save | 0.6 s | 1.5 s |
| Memory held for the file | about 2 MB | about 145 MB |

Reading rows, typing and pasting take the same in both: they cost by the rows they touch, not by
the size of the file. The memory held is for where the rows are: 9 bytes a row, whatever the rows
hold. A sort or a filter takes more while it runs (up to a gigabyte for the long file) and gives
it back after.

A book is calculated again as you type, and only what a change touches is worked out again: on
the same machine, a cell typed in a file of a million rows that a book reads, sums, groups and
checks comes back in about a twentieth of a second.

## With an AI

**Analyze a folder of logs with Claude Code, in three steps:**

1. Install the extension. Where Claude Code is installed, Soro asks whether to add its MCP server
   to Claude Code.
2. Answer **Add**.
3. Start Claude Code in the folder of your logs (one already open does not see the server until it
   is started again), and ask: *"Analyze the logs in this folder."*

That is all. Claude Code looks at the logs with Soro's tools, writes a book that reads them, and
tells you what it found. Open the book in VS Code to see its tables and charts, and to check
the numbers yourself.

An AI that writes a spreadsheet cannot see what its formulas come to. A book is text it can read
and write whole; the engine tells it what is wrong and where; and the checks stay in the file to
catch the next mistake.

Soro's **MCP server** comes inside the extension. With it an AI inspects a CSV file or a log
without reading it whole (what each column holds), writes a book and has it checked, asks how a
cell got its value, queries, edits rows, has a `solve` solved (and is told whether the answer is
the best there is), and exports.

- **VS Code's chat** (1.101 and later) is offered it as soon as the extension is installed.
- **Claude Code**: where it is installed, Soro asks once whether to add the server to it; nothing is added
  without your saying so. **Soro: Add the MCP Server to Claude Code** in the Command Palette adds it
  at any time, **Soro: Remove the MCP Server from Claude Code** takes it off again. Uninstalling
  the extension takes the server's copy away, and its registration with Claude Code if it points there.

## Requirements

Nothing else to install: the extension carries its own language server, MCP server and command
line, with .NET inside them. The `soro` command (`soro new`, `soro check`, `soro export`) is on the
PATH of VS Code's terminals. Built for Windows (x64, Arm64), macOS (Intel, Apple silicon) and Linux
(x64, Arm64, Arm32, Alpine).

Soro speaks the language VS Code speaks (Japanese with the Japanese language pack); the setting
`soro.language` says otherwise.

**Your data stays on your machine.** Soro sends nothing anywhere: no telemetry, no account, no
network. The MCP server talks only to the AI client on your machine that starts it.

## Not there yet

This is a preview.

- Putting a column in or taking one out is refused for a file over 256 MB (rows, cells, filters
  and sorts have no such limit).
- Of a large CSV file (over 16 MB) a book reads only the columns it speaks of; the others are
  shown but not checked. What a book reads is held in memory: a book over more data than the
  machine's memory is not for Soro yet.
- A unit is converted into another of its kind only when asked (`長さ in m`), and there are no
  rates: `USD` and `JPY` do not add up.
- `solve` finds the best there is only for what is linear in the values it varies; where they are
  multiplied with one another it says so, and solves nothing (but one value that makes one equation
  hold).
- It was made and tried on Windows; macOS and Linux are built and tested by machines only, and
  the grid has been used by hand on Windows alone.

## More

- [Everything the grid and the book do](https://github.com/yotsuda/Soro/blob/main/docs/FEATURES.md)
- [How to write a book](https://github.com/yotsuda/Soro/blob/main/docs/GUIDE_FOR_LLM.md): the whole language (the guide an AI is given)
- [Samples](https://github.com/yotsuda/Soro/tree/main/samples): those of the pictures in English, most of the others in Japanese, which a book may be written in (names are any letters)
- [Issues](https://github.com/yotsuda/Soro/issues)

**The name.** Soro (揃) is "aligned": rows and columns that line up, numbers that add up. It is
also the first half of soroban (算盤), the abacus, and of solver, for what it can be asked to find.

Apache License 2.0.
