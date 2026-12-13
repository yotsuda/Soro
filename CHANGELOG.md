# Changelog

Notable changes to Soro are recorded here, newest first. Release notes are taken from this file:
the topmost section is the version being tagged, and the release workflow attaches that section
to the GitHub Release as it is.

## 0.1.0

The first release, as a preview.

- `[grid]` **A CSV file opens as a spreadsheet**, whatever its size: the file is read where it
  lies, and its first rows are on the screen at once while the rest is gone over. Sixteen million
  rows (1.6 GB, fifteen times what a sheet of Excel holds) open in three seconds and take 145 MB.
  Type into cells, paste a block copied from Excel, cut, delete; undo, redo and save are VS Code's
  own, a save says how far it has come, and what is not saved is kept as the changes alone.
- `[grid]` **Filter** (conditions, the values of a column to tick, the number filters of a
  spreadsheet), **sort**, **find and replace** with regular expressions, **go to line**; rows and
  columns put in, taken out and renamed. A sort is shared out over the processors: sixteen
  million rows in one to four seconds.
- `[grid]` **Encodings and separators are found from the file** (UTF-8, UTF-16, Shift_JIS, EUC-JP,
  GB18030, Big5, EUC-KR, Windows-1252; comma, tab, semicolon, bar), and a save keeps them.
- `[grid]` **Logs and other rows of JSON open as a table**, to be read: lines that each hold one object
  (JSON Lines, the log of a UiPath robot) or a `.json` file of one array of objects. **Open as a Grid** shows
  such a file, filtered, sorted and searched as a CSV file is, and a book reads it (`table logs from run.log`).
- `[book]` **A text of columns at fixed places is read as a table**: `widths 8, 22, 6` under the table says how
  wide each column is (a kanji takes two places). Choosing such a file for a new book shows its first lines with
  a line where each column starts, to click in and out as a spreadsheet asks. **File › New File… › Soro Book…**
  makes a book beside the file you choose.
- `[book]` **A day and a time is a type** (`datetime`), found from the cells as a date is (`2027-01-31T10:24:19.09+09:00`,
  `2027-01-31 10:24`): its parts (`.date`, `.hour`, `.minute`, `.second`), compared with another and with a
  date. What lies between two of them, or two dates, is a length of time (`timespan`: `1:30:00`), written
  `90min`, `1.5h`, `3d` in a formula, compared, added up, and added to a day. `samples/logs` reads a robot's
  log with them.
- `[book]` **A book (`.soro`) beside the CSV files**: types and units for the columns, calculated
  columns, checks, values, and tables written in the book itself. What does not add up is said
  with the row and the reason.
- `[book]` **Tables made from tables**: `where` and `sort`, `join` (with `left join` and
  `full join`), and `pivot` with rows, a column spread across, totals, and rows that open to show
  what stands behind them. `view` lays a table out across a key; `chart` draws bars and lines.
- `[book]` **Texts in Markdown** (between ` ```md ` and ` ``` `) say what a book and each of its tables are
  about, and are shown with them in the preview: the notes of an analysis beside its numbers. A text
  quotes the book: `{{ sum(orders.amount) }}` is the value, `{{ orders where amount > 1000USD }}` those
  rows as a table, and they follow the data. `page NAME` is a tab of text alone: a report.
- `[book]` **The preview is a grid too**: a cell typed in it goes to its row of the CSV file; a
  pivot is put together from lists over it; a click leads to the line of the book that says the
  column.
- `[book]` **One touch from a CSV file to a pivot**: the button at the top right of a grid opens
  the file's book, and makes one with a pivot when there is none.
- `[book]` **The data of a book is edited in its preview**: the rows of every table that reads a CSV file are shown as
  they are, typed into, added to and taken out, and a column is added, renamed, typed or hidden from its header; `readonly`
  under a table (or the book) says it is only to be read. **A new table** is begun with a `+` after the tabs. **Ctrl+S**
  in the preview saves the files of the table in front; a tab with unsaved changes has a dot.
- `[book]` **Several files as one table**: `from A.csv, B.csv` and `from runs/*.csv` put their rows one under another;
  `from web.log as web, db.csv as db` with `col 時刻 = web.timestamp, db.日時` makes one table of logs written in
  different ways, sorted by time (`col 版?`: a column only some of them have, empty in the others). `file()`, `stem()`, `ext()`, `path()`, `folder(n)`, `folderPath(n)`, `line()` and
  `source()` say where a row is from.
- `[book]` **Logs written as text** are read with `pattern "REGEX"` (its named groups are the columns; a line it does not
  find, such as a stack trace, stays with the row above). Text functions: `match`, `text`, `number`, `span`, `date`,
  `datetime`, `left`, `right`, `mid`, `replace`, `trim`, `lower`, `upper`, `len`, `+` and `has`.
- `[book]` **Marks** (★): `mark CONDITION` under a table, `mark at web.log:12` for one row; the grid of the CSV file shows
  them too, and a ★ set in the grid is written into the book. `T marked 5` asks for each marked row with five rows
  around it.
- `[book]` **Lines that took long**: `250ms` is a length of time (a column of `1200ms` is read as such),
  `percentile(c, 95%)`, `next(c)` and `prev(c)` (`by` a thread: of that thread); `next(c) - c` is empty on the last row. A row whose cell is empty is not chosen
  by `where` or `mark`; `max`, `min`, `median` and `percentile` pick among the cells that hold a value; `only(c)` is the one value the rows of a group hold (said, with the rows, when they hold two), `first(c)` and `last(c)` one by their order; an empty cell
  `= ""`. In `match`, `^` and `$` are the start and end of each line of a cell (a log line with a stack trace under it).
- `[book]` **What-if and tests**: a `scenario` gives other values (or other rows) and the preview lays the scenarios
  side by side; a `test` says what the book must come to with given values or rows, and fails at the line expected.
  `solve` finds the values that meet conditions, and says whether what it found is the best.
- `[grid]` **A line over every grid says what it is**: the file itself (and which books read it, a link to open
  one), or a table of a book (where its rows come from, which columns the book calculates). The two look alike.
- `[book]` **A pivot by two or more columns lists the combinations the data has** (a report, an answer, a quoted
  table, the preview); the others stay rows of zeros for a formula. `ms`, `s`, `min`, `h`, `d` are lengths of time, not
  units: a column of them is `timespan`, a column of plain milliseconds becomes one with `* 1ms`.
- `[ai]` **A question that counts**: `soro_query` `errors where status = 401 by file: count() top 5` groups without
  changing the book (`name = formula` for more than a count; the largest first). `TABLE col NAME = FORMULA show …` gives
  a question a column of its own, for a formula several of the things asked read.
- `[book]` **`sort` and `top` under a pivot** list its rows in that order, so many, with their total; `top` keeps the
  first rows of a table made from another.
- `[book]` **Logs in folders, and only the lines wanted**: `from Logs/**/*.log`; `lines "REGEX"` keeps the lines a log
  is read from (those with a time, not the bodies of answers between them).
- `[ai]` **`soro_inspectFile` on a text of columns at fixed places** cuts it, describes its columns and gives the
  `widths`.
- `[ai]` **`soro_inspectFile` on a log** counts its kinds of lines, offers a `lines` and a pattern (a time without a day
  too; of a pattern of files, `Logs/*_Execution.log`, whether one table reads them all), and says what looks like a secret (a JWT, a Bearer token, a password written out) by kind and line, never the
  value. `mask secrets` (at the margin for the whole book, or under a table) and `mask COLUMN` keep them out of
  whatever shows the book: tables, values, answers, findings, the preview.
- `[book]` **A request and its answer on two lines**: in `next`, `prev` and `cumsum`, `where` says which rows count, and
  the row asking need not be one: `next(時刻 where 種別 = "RES" by スレッド)` is the first answer after a request. They are
  worked out once for a table, not once a row: a log of hundreds of thousands of lines takes seconds.
- `[book]` **609 logs at once**: what a row's file and line are is found at once (it was searched for, for every row:
  a book with `stem()` or `line()` of hundreds of files stood still); a pattern's files are read side by side; what goes
  on a row from the lines under it is cut at 500 characters, and a question that searches past
  the cut says so. A path in quotes may name files anywhere (`from "C:/Logs/**/*.log"`), and `fileDate()` is the day a file's name says.
- `[ai]` `soro_proposeBook` checks a table of many files on its first five and writes the book; reading many files is
  sent as progress. A log whose request lines hold JSON is seen as a text, not as rows of JSON. A question that
  cannot be read counts nothing (and `<>` is told to be `!=`).
- `[ai]` **A question that groups is answered from the book as calculated** (it made the book again: twice the time),
  and groups by formulas too (`by 日 = 日時.date`). How a question is written, and names the book alone says, are
  checked before any file is read. A table with `mask secrets` says how many of its rows hold one.
- `[grid]` **A book of many files shows a bar while it opens** (which file, which column), and is not given up while
  it goes forward.
- `[ai]` **The MCP server keeps the last two books calculated** for ten minutes: a second question about a book whose
  text and files are as they were is answered at once (it read 10 GB again for each). A file written, added or taken
  away, or the book changed, calculates it again.
- `[ai]` What a book took to calculate, and how many rows it read, is said with what the tools answer.
- `[book]` **Stripes** of a color for each table (`stripes green`, or the roller at the top right of the preview).
- `[editor]` **Over the lines of a book**: how many rows a table has, what a value and a total came to, whether a
  check holds.
- `[editor]` **Completion** says what can be written at the cursor (the words of a block, the
  columns with what they hold, the values of a column, what a function is given), with findings,
  hovers, an outline and Go to Definition.
- `[excel]` **Export… on the preview of a book too**, and to CSV: one table of a book as a CSV file of its values
  (a log, rows of JSON or a text of columns at fixed places become plain CSV), beside the Excel workbook of the
  whole book. The grid of rows of JSON exports to Excel or to CSV.
- `[excel]` **Export to an Excel workbook of formulas** — tables, structured references, named
  cells — that calculates the same by itself; a CSV file exports as one sheet.
- `[ai]` **An MCP server** comes inside the extension: an AI inspects a CSV file without reading
  it, writes and checks a book, asks how a cell got its value, queries, edits rows and exports.
  VS Code's chat is offered it at once. Where Claude Code is installed, Soro asks once whether to
  add the server to it (nothing is added without your saying so); **Soro: Add the MCP Server to
  Claude Code** and **Soro: Remove the MCP Server from Claude Code** do it at any time. Taken off Claude Code's list
  by hand, it is forgotten, and asked about once more. Uninstalling the extension deletes the server's copy
  (`%LOCALAPPDATA%\Soro\mcp`) and takes its registration off Claude Code's list if it points at that copy (a
  registration of anything else is left alone).
- `[ai]` **A guide for an AI** (`soro_readGuide`, part `write` for the language, part `tasks` for doing a task: logs
  across applications, lines that took long, budget against actuals, an estimate, putting data right).
- `[cli]` **`soro`** on the command line: `check`, `explain`, `query`, `inspect`, `export`.
