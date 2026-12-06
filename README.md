<p align="center"><img src="editors/vscode/icon.png" width="128" alt=""></p>

<h1 align="center">Soro</h1>

<p align="center"><b>A CSV file of any size, as a spreadsheet in VS Code — and a spreadsheet language an AI can write.</b></p>

Soro (揃, "aligned": rows and columns that line up, numbers that add up) is a VS Code extension
in two layers.

- **A grid that is the editor of a CSV file.** Open a `.csv` or `.tsv` and it opens as a
  spreadsheet: type into cells, paste a block copied from Excel, filter, sort, find. The file is
  read where it lies and only what you change is kept in memory, so a file of several hundred
  megabytes opens in about a second and edits like a small one.
- **A book beside the CSV files.** A plain text file (`.soro`) gives the data types, calculated
  columns, pivots and checks. Soro calculates, and says what does not add up — with the row and
  the reason. It is written for AI authors first.

> Soro is an early prototype (0.1). It is not on the Marketplace yet; see [Installing](#installing).

## The grid

Opening a CSV file opens the grid. (The text is still there: *Open With… → Text Editor*.)

- **Any size.** VS Code does not hand a file over 50 MB to an extension, so most CSV extensions
  cannot open one. Soro reads the file itself: it goes over it once to note where each record
  starts, and reads only the rows in view. The first rows are on the screen at once, while the
  rest of a large file is still being gone over.
- **Editing.** Type into a cell (F2, a double click, or just start typing), Enter and Tab move
  on as in a spreadsheet. Select a block; copy, cut, paste, delete. A block copied from a
  spreadsheet is pasted as it is, and numbers and dates are written the way a CSV file holds
  them (`¥1,200` becomes `1200`).
- **Undo, redo and save are VS Code's own**: Ctrl+Z, Ctrl+S, Save As, the dot on the tab.
  Nothing is written to the file until you save, and a save keeps the file's encoding, its
  separator and its line breaks.
- **Filter**, from the button beside each column's name: a condition (`error`, `>=500`,
  `=x`, `!=x`, `>=10 & <20`, `/^ERR\d+/`, `top 10`, `>avg`), the values of the column to tick,
  and the number filters of a spreadsheet (Equals, Between, Top 10, Above Average, Custom
  Filter…). Several columns at once. Ctrl+Shift+L shows a box under every name.
- **Sort** by a column. It is the view that is put in order; the file keeps its own order and
  its line numbers.
- **Find** (Ctrl+F) and **replace** (Ctrl+H) in every cell, with regular expressions if you like.
  **Go to line** (Ctrl+G).
- **Rows and columns** are put in, taken out and renamed from the menu of the right mouse
  button. Under a filter, "delete rows" takes out the rows the filter shows.
- **Encodings and separators are found from the file**: UTF-8, UTF-16, Shift_JIS, EUC-JP,
  GB18030, Big5, EUC-KR, Windows-1252; comma, tab, semicolon, bar. When the guess is wrong,
  click it in the status line and say what the file is.
- Column widths by dragging the line between two names (they are kept for the next time); the sum, average and count of a
  selection in the status line.

How fast, on a file of 619 MB (200,000 rows × 40 columns; one desktop machine, not a careful
benchmark):

| | |
|---|---|
| The first rows on the screen | under 10 ms |
| Open (all of it gone over) | about 1 s |
| Read the rows in view, anywhere in the file | 4–7 ms |
| Type into a cell | 0.3 ms |
| Paste 1,000 rows × 3 columns | 0.12 s |
| Filter a column | 0.2–0.35 s |
| Sort by a column | 0.35–0.4 s |
| Find a text that is only in the last row | about 1 s |
| Save | about 2 s |
| Memory held for the file | a few MB |

It is fast because it does only the work that is in view: the file is not loaded, not parsed
ahead, and a change is a note beside the file, not a rewrite of it. A filter or a sort does look
at every row, so it reads the one column it needs, on all the processors, without building
anything.

## The book

A book sits beside CSV files. The CSV files stay plain data that any tool reads; the book says
what the data means and what must hold.

```
book 保守見積
  note 2027 年度の保守契約

value 税率 = 10%
value 予算 = 450万円

table 単価表
  key 役割
  col 単価 : 円/人日
  - 設計, 80000
  - 実装, 70000
  - 試験, 60000

table 明細 from items.csv
  key 品目
  col 役割 : 単価表
  col 工数 : 人日
  col 特価 : 円/人日
  col 単価 = 特価 ?? 役割.単価
  col 金額 = 工数 * 単価
  total 工数, 金額

pivot 役割別 from 明細
  rows 役割
  col 金額 = sum(金額)
  col 割合 = 金額 / sum(明細.金額) : %

check 明細["設計"].金額 = 96万円
check sum(明細.金額) * (1 + 税率) <= 予算
```

- Formulas are written with the names of columns, not with cell addresses, and once for the
  whole column.
- **Units are calculated**: 人日 × 円/人日 is 円, and 円 + 人日 is an error.
- **Soro does not guess.** An empty cell is not zero; a lookup that finds nothing is an error,
  with the row; a name means one thing. A check that fails shows both sides and every value in it.
- **A large file costs what the book uses of it.** A book that adds up one column of a 590 MB
  file of forty calculates in about a second and 270 MB: the file is read in outline, and a
  column whole only when a formula, a key or a pivot names it.
- **Open the Book**, the button in the title of a CSV file's grid, opens the book beside the file
  that reads it, with its preview. With none, it makes one, with one pivot chosen from what the
  file's columns hold (a column of few names down, the months of a date across, the amounts
  summed): a start to change, not a file to write from nothing.
- **`show 日付, 金*, *`** under a table says which of its columns are shown, and in what order
  (`*` stands for any letters), and **`hide 原価, *コード`** which are not;
  the others are still there to calculate with (and are hidden columns in the Excel workbook).
- **`where`** and **`sort`** under a table made from another take some of its rows, in an order
  (`table 今年 from 売上` / `where 日付.year = 2027` / `sort 金額 desc`); a cell typed in such a
  table still goes to its row of the file.
- **`join`** under a table made from another puts each of its rows beside the rows of a third that
  go with it, as SQL does (`table 注文明細 from 注文` / `join 顧客 on 顧客ID` /
  `join 商品 on 商品コード = コード`; `left join` and `full join` keep the rows that have none).
  The joined columns are columns of the table like any other, read in a formula by their name or
  as `商品.単価`; a cell typed in it goes to the file of the table it came from.
- **A table of a book is filtered and sorted in its preview** as a CSV file's grid is (the mark
  at the right of a column's name, or Ctrl+Shift+L): a way of looking at it, which changes nothing
  of the book. What is to stay is written in the book, with `where` and `sort`.
- **A pivot is put together otherwise from its preview**: over it, lists to choose the columns
  down its rows, the column across and what is calculated (the eleven a spreadsheet's pivot
  offers: sum, count, average, max, min, product, count of numbers, and the deviations and
  variances of a sample and of all there is). What is chosen is written into the pivot's `rows`, `cols` and `cell` lines, as one step
  Undo takes back: the book stays what says the pivot.
- **A pivot is an outline**: with two or more columns under `rows`, the rows of one value of
  the outer column stand under a row for that value, which is what the pivot comes to for all of
  them (a ratio is calculated again, not added up), and they fold away. **A row opens**: the mark
  before its name shows, under the row, the rows of the data it is made of; a double click on
  one of them shows it where it is written.
- **Views and charts** are read off the tables: a table laid out across its months, bars and
  lines of its columns. A chart is drawn in the preview with its numbers under it, and is
  numbers in the report an AI reads.
- **Typing a book**: Enter after a `table` line starts the next line indented; the words a line
  can start with are offered (`col`, `key`, `show`…), and once `col` is in, the columns of the
  file that have no line yet; after `from`, the CSV files beside the book and its tables.
- **Every other row is shaded** in a table and a CSV file's grid (not in a pivot, whose bands
  are its groups). The shade is chosen with the button at the top right of a grid (**Row Stripes…**: gray, blue,
  green, orange, violet, or none) for that grid alone: each CSV file's grid keeps a shade of its own. In a book the shade is the
  table's, and the book says it (`stripes blue` under the table): the button writes that line.
  The setting `soro.stripes` is the shade of what says none. The two hues of a pivot
  are theme colors, `soro.pivotRows` and `soro.pivotColumns`.
- **Export to Excel** from a CSV file's grid too: the file as one sheet beside it, numbers and dates
  as such. After an export, the notice offers to open the workbook or to show it in its folder.
- **A grid and a preview are editors like any other**: Split Editor makes a second pane on the same
  file, and a preview comes back with the window. Each book has a preview of its own.
- **Go to Definition** (F12) leads from a name in a book to the line it is written on: a table, a
  value, a column.
- A cell can be asked how it got its value (`soro explain`), and a book exports to **an Excel
  workbook of formulas** — tables, structured references, named cells — that calculates the same
  by itself.

Why a language: an AI that writes a spreadsheet cannot see what its formulas come to. A book
is text it can read and write whole, the engine tells it what is wrong and where, and the
checks stay in the file to catch the next mistake.

## What is here

- **The core** (C#, .NET 10): the CSV reader that edits a file where it lies
  (`Soro.Core/Tools/CsvStore.cs`), an incremental CSV tree for text that is being typed, and
  the book's parser and calculator, which calculates again only what an edit changed.
- **The language server** (`soro-lsp`): serves the grid its rows and makes its changes, and
  gives books their findings, hovers and outline.
- **The VS Code extension** (`editors/vscode`): the grid as a custom editor for CSV files, the
  tables of a book beside its text, and export to Excel.
- **The MCP server** (`soro-mcp`): lets an AI inspect a CSV file without reading it, write and
  check a book, ask how a cell got its value, query, edit rows, and export — from Claude Code or
  any MCP client. Its guide for the AI is [docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md).
  It comes inside the extension: run **Soro: Add the MCP Server to Claude Code** from the Command
  Palette (or the `…` menu of a book or a grid) to register it with Claude Code. VS Code's own
  chat (1.101 and later) is offered it without a step.
- **The command line** (`soro`):
  - `soro check BOOK.soro [--json]` — calculate the book: tables, checks, findings
  - `soro explain BOOK.soro CELL` — how one cell got its value
  - `soro query BOOK.soro QUERY` — rows, or an expression
  - `soro inspect FILE.csv` — what each column of a CSV file holds
  - `soro export BOOK.soro [OUT.xlsx]` — an Excel workbook that calculates the same

Samples are in [`samples/`](samples).

## Not there yet

- Putting a column in or taking one out writes every row anew in memory, so it is refused for a
  file over 256 MB (rows, cells, filters and sorts have no such limit).
- Of a large CSV file (over 16 MB) a book reads only the columns it speaks of; the others are
  text to it, shown but not checked. A large file edited in the grid reaches a book when it is
  saved, not before; and several files read together (`from runs/*.csv`) are read whole.
- The grid has been tried on Windows only.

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

## Building

```
dotnet build Soro.slnx
dotnet test Soro.slnx
pwsh tools/Test-Extension.ps1     # the extension in a real VS Code, on a profile of its own
```

`tools/Check-Xlsx.ps1` opens exported workbooks in Excel and compares what Excel calculates
with what Soro calculated (it needs Excel).

## Documents

- [docs/GUIDE_FOR_LLM.md](docs/GUIDE_FOR_LLM.md) — how to write a book (the guide the MCP server gives an AI)
- [docs/DESIGN.md](docs/DESIGN.md) — the design and why it is so (in Japanese)
- [docs/HANDOFF.md](docs/HANDOFF.md) — where the work stands (in Japanese)

## License

Apache-2.0. See [LICENSE](LICENSE), [NOTICE](NOTICE) and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
