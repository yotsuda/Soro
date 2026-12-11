# Soro CSV and Log Spreadsheet

**A CSV file of any size, as a spreadsheet in VS Code — and spreadsheets as code, for you and your AI.**

Soro (揃, "aligned": rows and columns that line up, numbers that add up; the first half of
soroban, 算盤, the abacus; and a solver, for what it can be asked to find) is a VS Code extension.

**Open a CSV file and it is a spreadsheet.** Type into cells, paste a block copied from Excel,
filter, sort, find and replace — on a file of several hundred megabytes as on a small one: a
file of 624 MB is filtered, sorted and saved in under a second each. The file is read where it
lies, and only what you change is kept in memory.

**Then say what the data means, in a text file beside it.** A *book* (`.soro`) gives the columns
their types and units, adds calculated columns, joins tables, makes pivots and charts, states what
must hold, and asks for what is to be found. Soro calculates, and says what does not add up — with
the row and the reason. Because the book is text, an AI can write it, and you can read the diff.

> Soro is an early preview.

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

(The whole of it is in [`samples/sales`](https://github.com/yotsuda/soro/tree/main/samples/sales); the other samples are written in
Japanese, which a book may be: names are any letters.)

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
The data of a table is edited there too (`readonly` says it is not to be), and a new table is begun
with a `+` after the tabs. A book exports to **an Excel workbook of formulas** — tables, structured references, named
cells — that calculates the same by itself.

**Charts** are a few lines: `chart NAME from TABLE`, `kind bar` and `y COLUMN, …`. The kind is a line
of its own — `bar`, `barh`, `stack`, `line`, `area`, `pie` (bars when none is said) — and the other lines
are the same for every kind, so a chart is turned to another by one word (or by a button in the preview, or
Ctrl+Shift+Up and Down). `colors` and `style` say what the charts are drawn in and with what shapes;
the colors are the presets of Kakiwari (a slide language) by their names, so a chart
and a slide can be of the same colors. A chart is exported as a picture, PNG or SVG.

Everything, in detail: [docs/FEATURES.md](https://github.com/yotsuda/soro/blob/main/docs/FEATURES.md). The language:
[docs/GUIDE_FOR_LLM.md](https://github.com/yotsuda/soro/blob/main/docs/GUIDE_FOR_LLM.md).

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

## Logs

A book reads logs as tables — rows of JSON, CSV, or text lines read with a regular expression — and
puts several of them into one table, by time:

```
table app from app.log
  pattern "^(?<time>\S+ \S+) \[(?<level>\w+)\] \[(?<thread>\w+)\] (?<message>.*)$"
  col took = timespan(match(message, "(\d+ms)"))
  mark took >= 1s

table all from app as app, db.csv as db
  col time
    app = time
    db = at
  col source = source()
  col message
    app = message
    db = error
  col line = line()
  sort time
```

A line the pattern does not find (a stack trace) stays with the row above. `mark` puts a ★ on rows,
in the book's preview and in the grid of the file itself; `mark at db.csv:2` marks one row, and
`app marked 5` asks for each marked row with five rows around it. `250ms` is a length of time,
`percentile(took, 95%)` its p95, and `next(time by thread)` the next line of the same thread: the
line before a long silence. `file()`, `line()` and `source()` say where every row came from.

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

## Requirements

Nothing else to install: the extension carries its own language server and MCP server.

Soro speaks the language VS Code speaks (Japanese with the Japanese language pack); the setting
`soro.language` says otherwise.

## Not there yet

This is a preview.

- Putting a column in or taking one out is refused for a file over 256 MB (rows, cells, filters
  and sorts have no such limit).
- Of a large CSV file (over 16 MB) a book reads only the columns it speaks of; the others are
  shown but not checked.
- A unit is not converted into another: `USD` and `JPY` do not add up, and there are no rates.
- `solve` finds the best there is only for what is linear in the values it varies; where they are
  multiplied with one another it says so, and solves nothing (but one value that makes one equation
  hold). Charts are bars, lines, areas and pies: no scatter plot, no histogram yet.
- It was made and tried on Windows; macOS and Linux are built and tested by machines only, and
  the grid has been used by hand on Windows alone.

## More

- [Everything the grid and the book do](https://github.com/yotsuda/soro/blob/main/docs/FEATURES.md)
- [How to write a book](https://github.com/yotsuda/soro/blob/main/docs/GUIDE_FOR_LLM.md) — the whole language (the guide an AI is given)
- [Samples](https://github.com/yotsuda/soro/tree/main/samples)
- [Issues](https://github.com/yotsuda/soro/issues)

Apache License 2.0.
