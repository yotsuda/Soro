<p align="center"><img src="editors/vscode/icon.png" width="128" alt=""></p>

<h1 align="center">Soro</h1>

<p align="center"><b>A CSV file of any size, as a spreadsheet in VS Code — and spreadsheets as code, for you and your AI.</b></p>

Soro (揃, "aligned": rows and columns that line up, numbers that add up; the first half of
soroban, 算盤, the abacus; and a solver, for what it can be asked to find) is a VS Code extension.

**Open a CSV file and it is a spreadsheet.** Type into cells, paste a block copied from Excel,
filter, sort, find and replace — on a file of several hundred megabytes as on a small one: five
million rows are sorted, filtered and saved in under a second each. The file is read where it
lies, and only what you change is kept in memory.

**Then say what the data means, in a text file beside it.** A *book* (`.soro`) gives the columns
their types and units, adds calculated columns, joins tables, makes pivots and charts, states what
must hold, and asks for what is to be found. Soro calculates, and says what does not add up — with
the row and the reason. Because the
book is text, an AI can write it, and you can read the diff.

> Soro is an early preview (0.1). It is not on the Marketplace yet; see [Installing](#installing).

## From a CSV file to a checked pivot

`orders.csv`:

```
id,date,region,product,qty,price
1,2027-01-08,East,Notebook,120,4.50
2,2027-01-15,West,Desk,3,310
…
```

Press **Σ** at the top right of its grid and Soro writes a first book for you, with a pivot
chosen from what the columns hold. Or write one — this is `sales.soro`, beside the file:

```
table orders from orders.csv
  key id
  col qty : int
  col price : USD
  col amount = qty * price
  col month = date.yearMonth
  total qty, amount

pivot byRegion from orders
  rows region
  cols month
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

(The whole of it is in [`samples/sales`](samples/sales), a robot's log read as a table in
[`samples/logs`](samples/logs), and a report of columns at fixed places in
[`samples/fixed`](samples/fixed), a plan solved in [`samples/solve`](samples/solve), scenarios and tests in [`samples/scenarios`](samples/scenarios), two logs of different shapes read as one by time in [`samples/logs`](samples/logs); the other samples are written in Japanese, which a book may be:
names are any letters.)

## Why spreadsheets as code

- **Names, not cell addresses.** A formula is written once for a column, with the names of
  columns: `amount = qty * price`.
- **Units are part of the numbers.** `人日 × 円/人日` is `円`; `USD + JPY` is an error, not a sum.
- **Nothing is guessed.** An empty cell is not zero; a lookup that finds nothing is an error with
  its row; a name means one thing.
- **Checks stay in the file.** `check` lines say what must hold, and are held to every time the
  data changes.
- **The data stays plain.** The CSV files are as any tool reads and writes them; the book is a
  second, small file that says what they mean.
- **It is text.** It goes into git, it is reviewed as a diff, and an AI reads and writes all of
  it — where a workbook's formulas are scattered over cells nobody sees at once.

What a book can say: types and units, calculated columns, `where` and `sort`, `join`
(`left join`, `full join`), `pivot` with rows that open to show what stands behind them, `view`,
checks, tables written in the book itself, and texts in Markdown that quote its numbers
(`{{ sum(orders.amount) }}`), on a page of their own or over a table. Its preview is a grid too: a
cell typed there goes to its row of the CSV file, and a pivot is put together from lists over it.
A book exports to **an Excel workbook of formulas** — tables, structured references, named
cells — that calculates the same by itself.

**Charts** are two lines: `chart/bar NAME from TABLE` and `y COLUMN, …`. The kind is part of the
first word — `bar`, `barh`, `stack`, `line`, `area`, `pie` — and the lines under it are the same
for every kind, so a chart is turned to another by one word (or by a button in the preview, or
Ctrl+Shift+Up and Down). `colors` and `style` say what the charts are drawn in and with what shapes;
the colors are the presets of Kakiwari (a slide language) by their names, so a chart
and a slide can be of the same colors. A chart is exported as a picture, PNG or SVG.

Everything, in detail: [docs/FEATURES.md](docs/FEATURES.md). The language:
[docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md).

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
  subject to
    cost <= 30000USD
    design >= 10days
    build >= 0days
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
every time. Solving is a command — **Solve** over the block in the editor or in the preview,
`soro solve`, or the tool an AI calls — and it writes the numbers found into the `value` lines,
with what they are: the best there is, values that meet the conditions, none that do, no end to it
(a condition is missing), or not solvable by Soro. What is linear in the values is solved to the
best, with whole numbers where a value says `: int`; one value that makes an equation hold is found
when it is not. The book shows how every solve stands with the values written, so a condition that
data has broken since is seen.

**Scenarios and tests** are the book with other values, without changing it. A `scenario` gives
some values other numbers (`sales = 1200`), and the scenarios are laid out side by side with the
book as written: one row for every value that comes out otherwise. A `test` says what the book must
come to with given values (`given`, `expect`): where a `check` is about the data, a test is about
the formulas, and tells when one was changed into one that calculates something else.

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
  the one column it needs.
- **Encodings and separators are found from the file**: UTF-8, UTF-16, Shift_JIS, EUC-JP, GB18030,
  Big5, EUC-KR, Windows-1252; comma, tab, semicolon, bar.
- **Logs and other rows of JSON open as a table too**, to be read: a file of lines that each hold one
  object (JSON Lines; the log of a UiPath robot, where a time stands before each object), or a
  `.json` file of one array of objects. Each object is a row and its keys are the columns. Right-click
  the file and choose **Open as a Grid**; filter, sort and search it, or read it from a book.

How fast, on two files: one wide (624 MB, 200,000 rows × 40 columns) and one long (1.6 GB,
16 million rows × 11 columns — fifteen times the rows a sheet of Excel holds). One desktop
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
the size of the file. A sort of the long file takes under a second by a column of numbers and up
to four by one of texts.

The memory held is for where the rows are: 9 bytes a row, whatever the rows hold. A sort or a
filter takes more while it runs (up to a gigabyte for the long file) and gives it back after.

## With an AI

An AI that writes a spreadsheet cannot see what its formulas come to. A book is text it can read
and write whole; the engine tells it what is wrong and where; and the checks stay in the file to
catch the next mistake.

Soro's **MCP server** comes inside the extension. With it an AI inspects a CSV file without
reading it whole (what each column holds), writes a book and has it checked, asks how a cell got
its value, queries, edits rows, has a `solve` solved (and is told whether the answer is the best
there is), and exports.

- **VS Code's chat** (1.101 and later) is offered it as soon as the extension is installed.
- **Claude Code**: where it is installed, Soro asks once whether to add the server to it; nothing is added
  without your saying so. **Soro: Add the MCP Server to Claude Code** in the Command Palette adds it
  at any time, **Soro: Remove the MCP Server from Claude Code** takes it off again. Uninstalling
  the extension takes the server's copy away, and its registration with Claude Code if it points there.

## Not there yet

- Putting a column in or taking one out writes every row anew in memory, so it is refused for a
  file over 256 MB (rows, cells, filters and sorts have no such limit).
- Of a large CSV file (over 16 MB) a book reads only the columns it speaks of; the others are
  text to it, shown but not checked. A large file edited in the grid reaches a book when it is
  saved, not before; and several files read together (`from runs/*.csv`) are read whole.
- A unit is not converted into another: `USD` and `JPY` do not add up, and there are no rates.
- `solve` finds the best there is only for what is linear in the values it varies; where they are
  multiplied with one another it says so, and solves nothing (but one value that makes one equation
  hold). Charts are bars, lines, areas and pies: no scatter plot, no histogram yet.
- It was made and tried on Windows. macOS and Linux are built and tested by machines only.

## Installing

Soro is not on the Marketplace yet. To build the extension and install it into VS Code you need
the [.NET 10 SDK](https://dotnet.microsoft.com/download), Node.js and PowerShell 7:

```
pwsh tools/Package-And-Install.ps1
```

then run *Developer: Reload Window*. With `-NoInstall` it only builds
`editors/vscode/soro.vsix`.

Soro speaks the language VS Code speaks (Japanese with the Japanese language pack); the setting
`soro.language` (`auto`, `en`, `ja`) says otherwise.

## What is here

- **The core** (C#, .NET 10): the CSV reader that edits a file where it lies
  (`Soro.Core/Tools/CsvStore.cs`), an incremental CSV tree for text that is being typed, and
  the book's parser and calculator. A book is read whole each time it changes (it is small);
  what is kept from one calculation to the next is the work done on the pieces of the CSV files
  that did not change.
- **The language server** (`soro-lsp`): serves the grid its rows and makes its changes, and
  gives books their findings, completion, hovers and outline.
- **The VS Code extension** (`editors/vscode`): the grid as a custom editor for CSV files, the
  tables of a book beside its text, and export to Excel.
- **The MCP server** (`soro-mcp`), for Claude Code or any MCP client. Its guide for the AI is
  [docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md).
- **The command line** (`soro`):
  - `soro check BOOK.soro [--json]` — calculate the book: tables, checks, findings
  - `soro explain BOOK.soro CELL` — how one cell got its value
  - `soro query BOOK.soro QUERY` — rows, or an expression
  - `soro inspect FILE.csv` — what each column of a CSV file holds
  - `soro export BOOK.soro [OUT.xlsx]` — an Excel workbook that calculates the same

The language server, the MCP server and the command line collect their memory with the
server GC: a large book (a folder of logs of a million rows) is calculated in about two thirds
of the time, with more memory while it is. To use less memory (many runs side by side, a
small machine), start one with `DOTNET_gcServer=0`; in VS Code, set `soro.server.gc` to
`workstation`.

Samples are in [`samples/`](samples).

## Building

```
dotnet build Soro.slnx
dotnet test Soro.slnx
pwsh tools/Test-Extension.ps1     # the extension in a real VS Code, on a profile of its own
```

`tools/Check-Xlsx.ps1` opens exported workbooks in Excel and compares what Excel calculates
with what Soro calculated (it needs Excel).

## Documents

- [docs/FEATURES.md](docs/FEATURES.md) — everything the grid and the book do
- [docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md) — how to write a book (the guide the MCP server gives an AI)
- [CHANGELOG.md](CHANGELOG.md) — what each version brought
- [docs/DESIGN.md](docs/DESIGN.md) — the design and why it is so (in Japanese)
- [docs/RELEASE.md](docs/RELEASE.md) — how a version is released (in Japanese)
- [docs/HANDOFF.md](docs/HANDOFF.md) — where the work stands (in Japanese)

## License

Apache-2.0. See [LICENSE](LICENSE), [NOTICE](NOTICE) and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
