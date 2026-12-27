# What Soro does, in detail

The whole of what the grid and the book do. [README](../README.md) has the short of it;
[GUIDE_FOR_LLM.md](GUIDE_FOR_LLM.md) is the language itself, as an AI is given it.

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
- **Rows of JSON are read as a table**: a file whose lines each hold one object (`.jsonl`, `.ndjson`, `.log`;
  what stands before the first `{` of a line is left out, as the time and the level some logs write before each object),
  or a `.json` file of one array of objects. (One object over several lines, as settings are, is a row for each value in
  it: where it stands, its key and the value.) Each object is a row; its keys are the columns, in the order they
  first come (`activityInfo_name` for a key inside an object; an array as its JSON; a line with no object in a
  column `_line`). **Open as a Grid** (the file's right-click menu, or the button at the top right of a `.log`
  or `.jsonl` open as text) shows it; it is filtered, sorted, searched, copied and exported, and nothing is
  typed into it: Soro does not write to such a file. A book reads it as it reads a CSV file
  (`table logs from "run.log"`). The file is set out as CSV in the temp folder first, which takes a moment for a
  large one (about three seconds for 280 MB).
- Column widths by dragging the line between two names (they are kept for the next time); the sum, average and count of a
  selection in the status line.

How fast, on a file of 624 MB (200,000 rows × 40 columns; one desktop machine with 24 logical
processors, the file on an SSD and already in the system's cache; not a careful benchmark):

| | |
|---|---|
| The first rows on the screen | about 15 ms |
| Open (all of it gone over) | about 0.9 s |
| Read the rows in view, anywhere in the file | under 1 ms |
| Type into a cell | 0.1 ms |
| Paste 1,000 rows × 3 columns | 0.1 s |
| Filter a column | 0.1 s |
| Sort by a column | 0.1 s |
| Find a text that is only in the last row | 0.9 s |
| Save | 0.6 s |
| Memory held for the file | about 2 MB (9 bytes a row: 145 MB for 16 million rows) |

It is fast because it does only the work that is in view: the file is not loaded, not parsed
ahead, and a change is a note beside the file, not a rewrite of it. A filter or a sort does look
at every row, so it reads the one column it needs, on all the processors, without building
anything.

## The book

A book sits beside CSV files. The CSV files stay plain data that any tool reads; the book says
what the data means and what must hold.

```
book "Maintenance estimate"
  note "Maintenance contract, fiscal 2027"

value taxRate = 10%
value budget = 450万円

table rates
  key role
  col price : 円/人日
  - design, 80000
  - build, 70000
  - testing, 60000

table items from "items.csv"
  key item
  col role : rates
  col effort : 人日
  col specialPrice : 円/人日
  col price = specialPrice ?? role.price
  col amount = effort * price
  total effort, amount

pivot byRole from items
  rows role
  col amount = sum(amount)
  col share = amount / sum(items.amount) : %

check items["design"].amount = 96万円
check sum(items.amount) * (1 + taxRate) <= budget
```

- Formulas are written with the names of columns, not with cell addresses, and once for the
  whole column.
- **Units are calculated**: 人日 × 円/人日 is 円, and 円 + 人日 is an error. A unit of the book's own is said at the
  margin before it is written, `unit 円` (one nobody said is refused: `: 園`, `: integer`); with how many of
  another one of it is, `unit 人月 = 20人日`, `in` turns it. The SI's units, the litre and s, ms, min, h, d need no line.
- **Dates and times have parts**: a date has `.year`, `.month`, `.day`, `.yearMonth` (to group rows by month) and `.week` (the
  Monday of its week, to group them by week); a day
  and a time (`datetime`: `2027-01-31 10:24:19`, read as logs write it, `2027-01-31T10:24:19.09+09:00`) has those
  and `.date`, `.hour`, `.minute`, `.second`. A column of numbers counted from 1970 (Unix time) is read as the times
  it is, `col timestamp : datetime unixms`, by the clock of the book's `zone`. A column of a file whose times are
  written another way says how after its type, as a log's `format` does: `col moment : datetime "M/d/yyyy h:mm:ss tt"`
  (`12/17/2026 9:05:00 AM`), `col day : date "dd.MM.yyyy"`; looking at the file (`soro inspect`) writes the line.
- **What lies between two days or two times is a length of time** (`timespan`): `ended - started` is `1:30:00`. It is
  written `90min`, `1.5h`, `3d`, `45s` in a formula, compared (`took > 10min`), added to a day or a time
  (`received + 3d`), added up and averaged, and its number is `.seconds`, `.minutes`, `.hours` or `.days`.
- **A formula of a row asks of other rows, and says which row a name is of**: in `count(sessions where timeStamp <
  this.began)` and `sum(amount where month <= this.month)` (a running total), a name alone is a column of the rows gone over,
  and `this` is the row the formula stands on, wherever between the brackets it is written: in the time too
  (`after this.began within 2min`), and the row itself (`count(log where … during this)`). A name those rows do not have
  is refused, not read of the other row.
- **Soro does not guess.** An empty cell is not zero; a lookup that finds nothing is an error,
  with the row; a name means one thing. A check that fails shows both sides and every value in it.
- **A large file costs what the book uses of it.** A book that adds up one column of a 590 MB
  file of forty calculates in about a second and 270 MB: the file is read in outline, and a
  column whole only when a formula, a key or a pivot names it, or a question asked of the book does.
- **Over the lines of a book it is said what they come to** (CodeLens): over a table and a pivot how many rows and
  columns (a press shows it in the preview), over a value and a total the result, over a check whether it holds
  and for how many rows, over `widths` a way to say the columns again.
- **File › New File… › Soro Book…** makes a book for a file you choose (a CSV or TSV file, a log or other rows of
  JSON, a text of columns at fixed places): beside the file, with a pivot chosen from its columns where one can be,
  and its preview open.
- **A text whose columns stand at fixed places** (a report of an older system; no commas, no tabs) is read as a
  table: when such a file is chosen for a new book, Soro shows its first lines with a line down them where each
  column starts (its own guess to begin with), and a click puts a line in or takes one away, as a spreadsheet
  asks. The book says the widths (`widths 8, 22, 6`), a kanji taking two places, and reads the file by them.
  Read only.
- **A file whose first line is not the names of its columns** (a CSV file without one, a text of columns): the book
  names them, `names id, item, amount`, and the first line is a row.
- **Open the Book**, the button in the title of a CSV file's grid, opens the book beside the file
  that reads it, with its preview. With none, it makes one, with one pivot chosen from what the
  file's columns hold (a column of few names down, the months of a date across, the amounts
  summed): a start to change, not a file to write from nothing.
- **`show day, am*, *`** under a table says which of its columns are shown, and in what order
  (`*` stands for any letters), and **`hide cost, *Code`** which of the file's are not; a column the book
  makes is not shown written **`hidden col took = ended - began`**, on its own line;
  the others are still there to calculate with (and are hidden columns in the Excel workbook). A table
  made of that table's rows shows the same, unless it says a `show` or a `hide` of its own.
- **`subset failed where state = "FAILURE"`** under a table names the rows a condition keeps: `where failed`
  of a row, `count(failed)`, `first(failed).time` and `{{ failed }}` of the rows, in a pivot `count(where failed)`.
  Written once, it is not shown, has no tab of its own and stars none (`marked subset failed where …` stars them). A subset further in is of the rows of the one above it, and `others NAME` is what those beside it leave.
- **`where`** and **`sort`** under a table made from another, or under one that reads a file, take some of its rows, in an order
  (`table thisYear from sales` / `where day.year = 2027` / `sort amount desc`), by the source's columns or by
  those the table itself calculates for each row; a cell typed in such a
  table still goes to its row of the file.
- **`join`** under a table made from another puts each of its rows beside the rows of a third that
  go with it, as SQL does (`table orderLines from orders` / `join customers on customerId` /
  `join products on productCode = code`; `left join` and `full join` keep the rows that have none).
  The joined columns are columns of the table like any other, read in a formula by their name or
  as `products.price`; a cell typed in it goes to the file of the table it came from.
- **`compare`** holds two tables that should agree against each other, row by row (invoices and
  payments, the ledger and the bank, two exports of one list): `compare reconciled from invoices with payments on
  invoiceNo` puts each row of the first beside the one row of the other that holds the same in the
  `on` columns (rows that hold the same are paired one with one, in their order), and the rows of
  either that have none, alone. Its column `state` says `same`, `differs`, `only in invoices` or `only in
  payments`, and `differs` in which columns; every column the two have by one name is held against the
  other's (`except remarks` leaves one out; `same amount = paid within 1円` names two of different names,
  and how far apart they may be). It is a check of the book that every row agrees, which says how
  many are of each kind. What one row is less the other is empty where there is one row.
- **The data of a book is typed in its preview**: a cell of a table's data is opened by a letter, F2
  or a double click, as in the grid of a file, and what is typed is written into the CSV file the cell
  is kept in (for a row written in the book: into that line of the book), as the column reads it
  (`1,200 円` as `1200`); the calculated columns beside it follow. Filtered or sorted, the cell is
  found by its row. A calculated cell is not typed: the same keys lead to its formula. `readonly`
  under a table (under `book`: for the whole book) keeps its cells from being typed, pasted or
  emptied there.
- **A table is begun in the preview, as a sheet is in a spreadsheet**: the + after the tabs asks
  for a name, makes an empty CSV file of that name beside the book and writes the line that reads it;
  the + beside the columns asks for a column's name (written into the first line of the file), or
  `NAME = FORMULA` for a calculated column (a `col` line of the book); and the row under the last is
  typed into to add a row. A table written in the book takes its column and its row as lines of the book.
- **The menu over a table in the preview** (the right button): on a column's name, the column is
  renamed (in the first line of its file, and wherever the book names it: under its table and what
  is made from it, and after a dot behind their names), given a type (its `col` line is written), or
  hidden (a `hide` line); on rows, they are deleted (their lines taken out of the file, or of the
  book). A new column takes its type with its name: `price : 円`. A column is also moved one place
  to the left or the right (the table's `show` line says the order; the file stays as it was), a
  hidden one is shown again (the menu names each), and a column is deleted: out of every line of its
  file, with its `col` line, unless the book still uses it (the lines are said).
- **A table of a book is filtered and sorted in its preview** as a CSV file's grid is (the mark
  at the right of a column's name, or Ctrl+Shift+L): a way of looking at it, which changes nothing
  of the book. What is to stay is written in the book, with `where` and `sort`.
- **A pivot is put together otherwise from its preview**: over it, lists to choose the columns
  down its rows, the column across and what is calculated (the eleven a spreadsheet's pivot
  offers: sum, count, average, max, min, product, count of numbers, and the deviations and
  variances of a sample and of all there is). What is chosen is written into the pivot's `rows`, `across` and `cell` lines, as one step
  Undo takes back: the book stays what says the pivot.
- **A pivot is an outline**: with two or more columns under `rows`, the rows of one value of
  the outer column stand under a row for that value, which is what the pivot comes to for all of
  them (a ratio is calculated again, not added up), and they fold away. **A row opens**: the mark
  before its name shows, under the row, the rows of the data it is made of; a double click on
  one of them shows it where it is written.
- **Solve**: a `solve` block names values of the book to be found (`vary`), conditions they must meet
  (`subject to CONDITION`, a line each) and, when wished, what is to be as large or as small as it can be (`maximize`,
  `minimize`). Solving is a command (`soro solve`, the tool `soro_solve`, "Solve" over the block in
  the editor): the numbers found are written into the book, with what they are (the best there is,
  found, none, no end, not solvable). What is linear in the values is solved to the best, with
  whole numbers where a value says `: int`; one value that makes an equation hold is found when it
  is not. The preview shows how each solve stands, with a button that solves it, and a page says it
  by the solve's name: `{{ solve allocation }}` is what it makes large and ✓, or ✗ with the condition
  that does not hold.
- **A weighted average, and the values of a group in one cell**: `avg(price weight qty)` counts each row
  for as much as its weight (weighed by a length of time, the average over the time), and says a value
  or a weight that is empty. `list(version)` and `listDistinct(file)` are the values themselves with
  commas between, every one or each once: which versions a run had, beside how many.
- **Sources of different shapes in one table**: `table all from "web.log" as web, "db.csv" as db` puts the
  rows of several files (or tables) one under another, though their columns differ: `col time`, and under it
  `of web = timestamp` and `of db = moment`, says what a column is in each. With `sort time`, the logs of several
  applications are read as one, by time. `file()`, `line()`, `source()` and their like say what each row
  is read from (in any table that reads files: also `from "*.csv"`), and `+` puts texts together.
- **Bookmarks**: rows are marked by where they are written, at the margin of the book (`mark at
  web.log:120`: that row in every table that reads the file), or by a condition under a table (`mark
  message has "timeout"`). The preview shows a mark by each, and a switch
  in its status line shows the marked rows alone, or each with so many rows before and after it (in
  the order the rows are looked at: by time, what the other applications did about then). A row is
  marked and unmarked there with the right button (written into the book), and Alt+Down and Alt+Up
  go from one marked row to the next. `soro query BOOK "TABLE marked within 5 rows"` says the same in words.
  The grid of a CSV file marks the rows that the books open beside it bookmark, each with whose mark
  it is (the book and the table): found in a while after a book is calculated, by the way. A row is
  marked and unmarked there too, with the right button: at the margin of the book that reads the file
  (of several, the one chosen once for the file).
- **A log written as text** is read by a pattern (`pattern "REGEX"` under its table: the named groups
  are the columns; a line not found goes on the row above, as a stack trace stays with its error).
  `soro inspect` tells such a file and gives a pattern to start from; of a pattern of files
  (`soro inspect "Logs/*_Jobs.log"`) it says whether one table reads them all. In a `format`, a
  name is one column (written twice, it is said), and `{_}` is what is read and not kept. A format that reads none of the lines is said as that, with the first line, and the book is not written so.
- **Logs read as they were sent, packed**: a zip is a folder in a path (`from "case.zip/logs/*.log"`, `from
  "*.zip/**/*.log"`), a `.gz` is the file it holds (`from "app*.log*"` reads `app.log` and `app.1.log.gz` as one).
  Nothing is unpacked by hand: what a book reads is unpacked once beside the files Soro makes, and again only when the
  archive changes. Rows are named by their place in the archive (`case.zip/logs/Agent.log:120`). `soro inspect
  case.zip` answers as of a folder. Read only.
- **Sheets of Excel workbooks** (`.xlsx`, `.xlsm`): a workbook is a folder of its sheets (`from "grades.xlsx/task1"`,
  `from "submitted/*/grades.xlsx/task1"`), each sheet a table from its first row that holds anything, or the cells
  `range B3:F40` says. A cell is what Excel shows (a formula's value, dates and times and `%` by the format, numbers to
  15 digits, `#DIV/0!` as written); a title over the table is refused with the `range` to write; rows are named by
  their row of the sheet (`task1:7`). `soro inspect grades.xlsx` describes each sheet. Read only.
- **Text in a formula**: `text`, `number`, `date`, `datetime` (with a format), `len`, `trim`, `lower`,
  `upper`, `left`, `right`, `mid`, `replace`, `match` (a regular expression). A time is written
  `2027-01-05 10:00:00` as well as with a `T`.
- **Time in slots**: `floor(time, 5min)` is the start of a time's slot, and `rows stretch = floor(time, 5min) every 5min`
  in a pivot gives every slot from the first to the last, one nothing was written in a row of 0 (`every 1h`, and of
  lengths, `floor(took, 100ms) every 100ms`). `floor(length, 10cm)` cuts a number to its step.
- **Lines that took long**: `250ms` is a length of time (a column of `1200ms` is read as such), `span`
  reads one from a text, `percentile(c, 95%)` gives p95, and `next(c)` the row after (`next(time by
  thread)`: the time until the same thread's next line). A row whose cell is empty is not chosen by
  `where` or `mark`.
- **One of the values of a group**: `only(version)` is the one value its rows hold, and says so with the
  rows when they hold two (the version of a run that changed within it); `first(version)` and `last(version)`
  take one by the order of the rows. (`max` of texts goes by their letters: `25.9.0` above `25.10.0`.)
- **The row of the largest, and where a value changes**: `largest(silences where writer = "x", length)` and
  `smallest(…, length)` are the row whose column is the largest, the smallest, of those a condition keeps (of
  several alike, the last and the first; rows with no value are left out): "the one that took longest", named by
  what it is. `changed(version by writer)` is whether a row's value is another than on the row before that has one (of
  the same writer; `where …`: among those rows alone): the rows a version or a state changes at. The first row with
  a value is no change, and a row with none neither.
- **Runs, and the lines they begin and end at**: `runs(time gap 5min)` is which run of rows a row is in, a run ending
  where so long passes without a row; `gap usual` cuts them where it is long against how often the rows are
  written, as an overview counts a silence and a pair's `gap … over usual` keeps one. `runStart(time gap usual by
  writer)` and `runEnd(…)` are whether a row is the first, the last of its run: the line something came up at, and
  the last before it went quiet, as conditions of the rows.
- **How many times something happened, and when each was**: a `pair` with `run began to ended gap 10min` under it is a
  row for each run of rows close in time (of each `by`), from the first of them to the last, both rows by name:
  `count(episodes)`, `episodes.ended.at`, `first(succeeded after this)`. Its row is the rows of the run, as a pivot's
  row is the rows behind it: `col n = count()`, `col files = countDistinct(file)` under the pair.
- **Files that may not be there**: `table tray? from logs "Tray/*.log"` is of no rows where a case has no such
  file, with the columns its lines name; without the `?`, no file found is an error, said once.
- **After a job ended, before the next began**: `after ROW to next`, of a row of a pair, is from when it was over
  until its next begins; `during ROW` while it ran, `during ROW to next` the two together. Of a row of any other table
  (each restart a log tells of) `to next` is until the next row of it.
- **A claim that says less than its sentence** is told: `any(TABLE where … before this.began within 1min)` holds of any
  line where those lines come closer together than the minute, and a start may be meant (SR282), written in the
  check or as a column the check names. So is one condition written out twice anywhere in the book, a page, a
  mark, a check, a column of a pivot (SR283: by the name of the column that is that condition, where the table
  has one). `count(A) = count(B)` that holds of as many
  rows of one table and not of the same ones is said too (SR282); not so, it says which rows are of one alone.
- **The sign of a claim that holds says how much it tells**: ✓; `✓?` where it may say less than its sentence
  (SR282), or leans in part on a log that is not there; `–` where it holds whatever the data are (SR275) or of logs
  this folder has no file of (SR284): asked of no row, or of a table kept to a source that sent nothing. In a page,
  in the line of the checks (`checks: 6 of 6 hold (1 of them ✓?)`, the claims of the texts the same) and in the editor.
- **Whether a cell holds nothing**: `x is empty`, `x is not empty`, of any value (not `= empty`).
- **A question names the pivot its answer ends with**: `… by writer sort earliest as active`.
- **A number looked for is a number of its own**: `message has "429"` finds `HTTP 429`, `code=429;` and `エラー429が`,
  not `14290ms`, an id in hex that holds the digits, or `429ms`: at an end of what is looked for that is a digit,
  no digit and no letter a–z stands beside it (`0x` before it may; digits straight after a letter, `Win32`, are a name's and go on). `has word` asks the same of a word.
- **Questions of groups and of rows**: `soro query BOOK "TABLE show n = count() by COLUMN having n > 10"`
  keeps the groups a condition holds of, said of what is shown by its name or of each group's rows (`having count() > 10`); a list of rows is put in
  order by a name `show` gives a formula (`show time, chars = len(message) sort chars desc`). `lineCount()` is how
  many lines of its file a row is, with those under it: how much of a log one exception takes.
- **What begins and ends is a row**: `pair jobs from sessions` with `start began = …`, `end ended = …` and `by jobId`
  under it is a row for each job begun, with when it ended and how long it took; what never ended has
  no end, and an end with nothing begun before it is counted. What other tables wrote while one ran:
  `count(all where level >= "Error" during ROW)` (to its end; of one that did not end, until the next of its `by`
  begins, and where its `by` begins nothing more, a job by its id, the next of the pair).
  The other way round, which of them was running at a time: `first(jobs at time)` (of a pivot's rows too,
  `first(active at outage.since)`).
  **What only begins is a row until the next**: `end ended = next` in place of a condition (`ended` is the row that begins the next), for a writer that says each
  start on a line (`start began = message starts "Designer version:"`): a row for each start, and every line after the
  first start is of one of them (with `by writer`, each writer's starts apart: a row lasts until that writer starts again).
  **A silence is a row too**: `gap since to until over usual` under a pair, in place of `start` and `end`, is a row for
  each row after which its writer (`by`) wrote nothing for long against how often it writes, with when it wrote
  next: the row before a service stopped is named by what it is, not by a version or a time typed.
  **The name of an end is its row**: its time as a value, and after a point a column of that row, anywhere in the
  book: `ended.message`, `jobs["a1"].ended.at`, `outage.since.at`, `outage.until.version`.
- **A long row of a log is searched whole**: a row shows 500 characters of the lines under it (a stack
  trace), and what searches the column or reads it to its end (`has`, `ends`, `match`, `exception`,
  `firstLine`) reads the row from its file, all of it. What a page asks in `{{ }}` and is not answered
  is a finding with its line.
- **What can be written is offered in the order of the alphabet**, wherever it is offered.
- **Scenarios and tests**: `scenario NAME` gives values of the book other numbers (`given NAME = NUMBER`, a line
  each), and the scenarios are laid out side by side with the book as written (the table `scenarios`: the values
  that come out otherwise); `test NAME "WORDS"` says with `given …` and `expect CONDITION` lines what the book must come to
  with given values (any condition, as a `check` says one), and a test that fails is an error (and `soro check` ends with 1, for CI: it takes several books or
  a pattern, `--brief` for their checks and findings alone, and `--strict` for a warning to end with 1 too). Both can give a
  table its rows (`given TABLE show COLUMN, COLUMN` and `- a, b` lines), so the formulas of columns are tested
  on a few rows; and `soro explain` and `soro query` answer `--in NAME`, in the book as a scenario or
  a test has it.
- **A straight line through measurements**: `fit trend from pendulum` with `y periodSq` and `x L` under it is the line
  nearest the rows (least squares). `trend.slope` is in the unit of y over that of x (s²/m), so `4 * pi() ^ 2 /
  trend.slope` is in m/s²; `.intercept`, `.r`, `.slopeError`, `.interceptError` and the rest, `trend.at(L)` the line at
  an x and `curve.xAt(absorbance)` the x of a y (a sample read off a calibration line). `where`, `through origin`,
  `weight` and `by device` (a line for each instrument) under it. A row with an empty x or y is left out and
  counted; a line read beyond its points is said (SR309), as extrapolated. A scatter draws it (`fit trend`), a page
  quotes it in words (`{{ trend }}`), and Excel gets SLOPE, INTERCEPT, CORREL and LINEST.
- **Views and charts** are read off the tables: a table laid out across its months; its columns
  as bars (standing, lying or stacked), a line, an area or a pie, the kind said on a line under the
  chart (`kind bar`; the columns it draws on another, `y COLUMN, …` or `y *` for every one of numbers) and turned in the preview, in the book's CodeLens, or by Ctrl+Shift+Up and Down.
  `colors NAME` and `style NAME` say what the charts are drawn in and with what shapes (for the book,
  or for one chart): the colors are Kakiwari's presets by their names, drawn on their own ground.
  A chart is exported as a picture, PNG or SVG, with the Export button (its name, its legend and what
  is drawn, standing by itself). A chart is drawn over the whole of the preview, turned to its numbers by a switch at its head, and is
  numbers in the report an AI reads.
- **Typing a book**: Enter after a `table` line starts the next line indented; the words a line
  can start with are offered (`col`, `key`, `show`…), and once `col` is in, the columns of the
  file that have no line yet; after `from`, the CSV files beside the book and its tables.
  A column in a list says what it holds (`円, e.g. 1,200 円`); after a column and `=`, the values
  it holds are offered (`where kind = ` → `"tool"`, `"server"`); where a new name is typed, a line
  to fill in (`name = sum(amount)`); inside the brackets of a function, what it is given.
- **Texts in Markdown**: a line `about` and the Markdown indented under it, at the margin for the book or indented
  under a table, a pivot, a view or a chart for that one. The preview shows the book's over every table, and a
  table's over it (headings, lists, tables, code, links; no pictures). A click on a text leads to where it is written.
- **A text quotes the book**: `{{ sum(orders.amount) }}` in a text is the value, `{{ orders where amount > 1000USD }}` (or, of its columns, `{{ orders show id, amount where amount > 1000USD }}`)
  those rows as a table (twenty at most, and how many more there are). The numbers in the words follow the data.
- **A page** (`page NAME`, the Markdown indented under it) is a tab of text alone: with what it quotes, a report of the book. The tabs of a preview
  stand in the order they are written in the book.
- **A fence in a text**: a text holds Markdown's own fences: a block of code, and, where Lily# is installed, a
  score (```` ```lily# ````), drawn by Lily# as it draws one in any Markdown.
- **A click in the preview leads to the book**: on a cell or a column's name, the text goes to the
  line that says the column; on the total row, to its `total` line. A double click goes to where
  the cell itself is written (its field of the CSV file, or its formula).
- **What is selected in the text of a book is shown in its preview, and the other way**: letters selected in a
  text of the book (under `page` or `about`) are colored in the preview, and the caret within `{{ … }}` colors
  what that quote came to; letters selected in the preview are selected in the book, and a number a quote came to,
  pressed, selects its `{{ … }}`. The line the caret is on marks what it says wherever the preview shows it: the
  column (the line that declares it, and a line that names it: `key id`, `sort seconds desc`, `check seconds <= 60`),
  the value, the check, the finding, the tab of the table, chart or page it is under; on a `subset` or a `mark where`
  line, the rows it keeps are tinted, and the first of them is brought into view.
- **From a number of a page to its rows**: a number a text quotes that is of rows (`{{ count(lost) }}`,
  `{{ sum(orders.amount where paid = 0) }}`, a value that is such an aggregate, a claim `{{ check … }}`) is
  underlined with dots; pressed, the rows it was worked out from open under its paragraph: how many they are, the
  columns of their table, where each is in its file, the first 200 of them. Of a `max` or a `min` the rows that
  hold that value come first; of `all(…)` the rows that fail it. A double click on a row goes to where it is
  written. Pressed again, or ×, they are closed; they stay open, asked again, when the book is calculated again.
- **A place leads to its file**: a place in a text, written as code (`` `db.csv:3` ``) or come from a quote
  (`{{ first(lost).at }}`), in a table a text quotes, and in the rows opened under a number, is underlined; pressed
  (in the cell of a table's tab: with Ctrl), the file opens beside at that line.
- **What the numbers rest on is always in sight**: at the foot of a preview, whichever tab is shown, `✓ checks 8/8`
  (or `✗ checks 6/8`, or that the book has none), how many findings, and of when the data are: when the file read
  that was written last was written. Pressed, a list opens: every check, those that fail first, each with what its
  sign tells (✓, `✓?`, `–`), every finding, and the files read with when each was written. A check, pressed, opens
  the rows it is of, as a number of a page does.
- **What the data changed is marked**: when a file the book reads changes and the book is calculated again, what
  is not as it was is marked with one color, with what it was before: a number a text quotes, a value, a check, the
  number of rows of a table's tab, a chart, a finding that is new, and in a table with a key the cells that changed
  (a corner mark, as a note in a spreadsheet) and the rows that are new.
- **Every other row is shaded** in a table and a CSV file's grid (not in a pivot, whose bands
  are its groups). The shade is chosen with the button at the top right of a grid (**Row Stripes…**: gray, blue,
  green, orange, violet, or none) for that grid alone: each CSV file's grid keeps a shade of its own. In a book the shade is the
  table's, and the book says it (`stripes blue` under the table): the button writes that line.
  The setting `soro.stripes` is the shade of what says none. The two hues of a pivot
  are theme colors, `soro.pivotRows` and `soro.pivotColumns`.
- **Nearer and farther**: Ctrl and the wheel make the grid of a preview (and of a CSV file) larger or smaller, what
  is under the pointer staying under it; Ctrl+0 puts it back. Shift and the wheel scroll sideways; held by the
  wheel's button and moved, the grid goes with the hand.
- **Export…**, the button at the top right of a book (its text or its preview), asks what to write: the whole book as
  an Excel workbook of formulas, or one table as a CSV file of its values (the table shown in the preview). A table
  read from a log, from rows of JSON or from a text of columns at fixed places becomes a plain CSV file this way, a
  calculated column what it came to. A page shown in the preview is written as Markdown, as a PDF to hand in
  (printed by Edge or Chrome of the machine, its charts drawn in it), as one HTML file or as a Word document (.docx:
  headings, tables and lists as Word has them, charts as pictures; made without Word). A page that says `attach
  sources` on its line (`page findings attach sources, evidence`) has a footnote to each number it quotes, of what
  it was worked out from, down to the files; one that says `attach evidence`, the rows it rests on after it, marked
  or failing a check, as their files have them with the lines around them: whoever writes it out.
  The grid of a log or other rows of JSON has the same button: Excel or CSV.
- **Export to Excel** from a CSV file's grid too: the file as one sheet beside it, numbers and dates
  as such. After an export, the notice offers to open the workbook or to show it in its folder.
- **A grid and a preview are editors like any other**: Split Editor makes a second pane on the same
  file, and a preview comes back with the window. Each book has a preview of its own.
- **Go to Definition** (F12) leads from a name in a book to the line it is written on: a table, a
  value, a column.
- **Rename** (F2) changes a name wherever the book says it: a column, and every name a book gives (a value, a mark,
  a named check, a table, a pivot, a view, a chart, a fit), in formulas, in what a scenario gives, and in the
  `{{ … }}` of the texts; not within quotes, nor the plain words of a text. **Find All References** (Shift+F12) lists
  those same places, and the caret on a name marks them.
- **A condition is made a subset from the light bulb**: on the condition of an aggregate,
  `count(jobs where status = "failed")`, the light bulb writes `subset failed where status = "failed"` under the
  table and says it by that name wherever the book writes the same condition of that table (`count(failed)`,
  `sum(jobs.seconds where failed)`, in the texts too). A subset that says the condition already is used. SR283, one
  condition written out twice, has the same fix.
- **Over a page's line** (CodeLens): how many quotes it has and whether its claims hold
  (`12 quotes · ✓ all 3 claims hold`; pressed, its tab in the preview), and **Export…** for that page.
- **A book that is made is not written until it is saved**: `+ New book of this file` over a CSV file's grid, **Soro
  Book…** of File > New File…, and the menu on a folder or a zip in the Explorer open the book unsaved, with its
  preview, named and placed beside what it reads: Ctrl+S writes it there, and closed unsaved nothing is left.
- A cell can be asked how it got its value (`soro explain`), and a book exports to **an Excel
  workbook of formulas** — tables, structured references, named cells — that calculates the same
  by itself.

Why a language: an AI that writes a spreadsheet cannot see what its formulas come to. A book
is text it can read and write whole, the engine tells it what is wrong and where, and the
checks stay in the file to catch the next mistake.

