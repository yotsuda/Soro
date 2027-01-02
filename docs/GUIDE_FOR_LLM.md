# Writing a Soro book

A book (`.soro`) sits beside CSV files. The CSV files stay plain data that any tool reads; the book
gives them types, adds calculated columns, pivots and checks. Soro calculates and tells you what
does not add up, naming the row and the reason.

## 1. How to work

1. **Look at the data first**: `soro_inspectFile` on each file (CSV, rows of JSON, a log, a text of columns at fixed places). It says what each column holds, what
   is empty and which cells do not fit. Do not read a CSV file yourself: it may be large.
2. **Write the book** with `soro_proposeBook`. It is refused, with what to fix, when it cannot be
   read (a line that does not parse, a name that is not there). Otherwise it is written and you get
   every table's first rows, the totals, the checks and the findings. A finding Soro knows the
   change for has `fix:` lines under it (`fix: Change 'prise' to 'price'`): one way each to right it.
   A book it makes is **sent to VS Code** to open (do not open it again unless the answer says it failed), so
   the user sees the book and its preview as you work on it; VS Code shows what later edits change.
   After a small edit of a book you have read, `show: "findings"` gives the lines of the pages that
   are new and the findings alone.
3. **Read the numbers.** A book that is written is not yet a book that is right: look at the values,
   and at each finding. `soro_explain` shows how one cell got its value.
4. **Write checks as you go.** Work one row out by hand and state it:
   `check items["design"].amount = 96万円`. State what must hold: a total against a budget, parts
   against their sum. A check that fails shows both sides and every name in it.
5. **Change data** with `soro_editRows`, by key. Change the book with `soro_proposeBook` and
   `edits`: a list of `{ "old": "…", "new": "…" }`, each `old` copied from the book as it stands
   and standing there once (`"all": true` for every place); `{ "block": "page findings", "new": "…" }`
   puts `new` in the place of a whole block, named by its first line (`check NAME` too);
   `{ "rename": "window", "new": "startWindow" }` renames a value, mark, check or table wherever the book
   says it (`{{ }}` too; not in `windowOfReturn`); `new` alone adds it at the
   end (a page, before the tables). `show: "findings"` answers a small edit with the findings and
   the lines of the pages that are new. Ask a question without changing anything with `soro_query`.
6. **Hand it on** with `soro_export`: an Excel workbook in which every calculated column, pivot
   and check is a formula over the columns by name, so whoever gets it can change a number and see
   it calculate. It names any column it had to write as values (`cumsum`, `prev`, an aggregate of a
   formula: give that formula a column of its own first). With `tab`, one tab alone for someone
   without Soro: a page as Markdown, what it quotes put in, or as a PDF or a Word document to hand in (`output` ending in `.pdf`, `.docx`) or HTML (`.html`);
   a table or a view as CSV.

## 2. A book

```
// items.csv: item, role, effort, specialPrice
book "Maintenance estimate"
  note "Maintenance contract, fiscal 2027"

unit 円
unit 人日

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
  col effort = sum(effort)
  col amount = sum(amount)
  col share = amount / sum(items.amount) : %

check items["design"].amount = 96万円
check sum(items.amount) * (1 + taxRate) <= budget
```

A keyword starts every line. Lines under `book`, `table` and `pivot` are indented by two spaces.
The order of lines does not matter: a formula may use a table written further down. `//` starts a
comment. A line that ends with a bracket open (`if(`, `in (`) goes on over the lines under it that
are indented further, to the one that closes it; nothing else goes on to the next line.

## 3. Lines

Every line a book has, a line each. What a line says at length is in the part named after it
(3.1 to 3.11, below the two tables).

At the left edge:

| line | meaning |
|---|---|
| `book "TITLE"` | the title, if any |
| `value NAME = EXPRESSION` | a rate, a budget (`: TYPE` checks it); or a row, `first(TABLE where …)`: 3.6 |
| `unit NAME`, `unit NAME = 20人日` | a unit of the book's own, said before it is written: section 4 |
| `table NAME from "FILE.csv"` | reads a file: 3.1 |
| `table NAME from "FILE.log"` with `format "…"` | reads a log written as text: 3.2 |
| `table NAME` | a small table in the book, rows `- a, b` under it |
| `table NAME from TABLE` | the same rows as another table, with more columns; with `where`, `sort`, `top`, `join`: 3.4 |
| `table NAME from A, B` | sources of different shapes, one under another: 3.3 |
| `pivot NAME from TABLE` | a summary: section 5 |
| `pair NAME from TABLE` | what the rows of a log begin and end, a row for each beginning: 3.9 |
| `compare NAME from TABLE with TABLE on COLUMN` | two tables that should agree, and a check that they do: 3.10 |
| `fit NAME from TABLE` | the straight line nearest the rows, `y` and `x` under it; `NAME.slope`, `NAME.r`, `NAME.at(x)`: section 6.1, the part `write:measure` |
| `view NAME from TABLE` | a table laid out across one of its key columns: section 6 |
| `chart NAME from TABLE`, `chart NAME "TITLE" from TABLE` | columns of a table drawn, `kind bar` (or `barh`, `stack`, `hist`, `line`, `area`, `scatter`, `pie`) and `y COLUMN, …` under it: section 6 |
| `page NAME`, `page NAME "TITLE"` | a tab of text alone, a report of the book: 3.5 |
| `about`, `page NAME` | a text in Markdown on the lines under it, with `{{ … }}` that quotes the book: 3.5 |
| `check EXPRESSION`, `warn EXPRESSION` | must be true (`warn`: a warning, not an error). `check NAME EXPRESSION`: by a name, which it is shown by and a page says, `{{ check NAME }}`. `"LABEL"` after the name (or alone) is shown in its place, for words a name cannot be (no day, count or length read off the data: SR290) |
| `mark at "FILE:LINE"`, `mark NAME = ROW` | rows bookmarked: 3.6 |
| `folder "C:/Data/Logs"`, `folder NAME "C:/…"` | the folder every `from` is found in; one of several, by a name (`from NAME "FILES"`): 3.1 |
| `use "common/acme.soro"` | another book's tables, values, checks and marks, as if written where the line stands (not its pages, scenarios, tests or solves): 3.1 |
| `places NAME N`, `sig NAME N` | a value shown with N places after the point, or N significant figures (`sig g 4`: 9.794 m/s²). Under a table or a pivot, of its columns (`places T 3`: 0.900 s; `sig conc 3`: 52.1, 5.21, 0.0350). Shown so, calculated as it is; to Excel as its number format |
| `solve NAME` | values to be found, by soro_solve (not by trying one after another): section 7, the part `write:whatif` |
| `scenario NAME`, `test NAME` | the book with other values; what it must come to (`"WORDS"` after the name: shown in its place): section 8, the part `write:whatif` |

Under `book`:

| line | meaning |
|---|---|
| `note "TEXT"` | what the book is for |
| `zone +09:00` | the clock every time is told by: 3.3 |
| `times "MM-dd HH:mm:ss"`, `spans "d日h時間m分s秒"` | how a quote says a time, and a length of time: 3.5 |
| `holidays TABLE`, `weekend Sat, Sun` | the days off that working days are counted by: section 4 |
| `colors NAME`, `style NAME` | the look of the charts: section 6 |
| `readonly` | no cell is changed from the preview (under a table: that table's) |
| `mask secrets` | what looks like a secret is not shown: 3.7 |

Under `table`:

| line | meaning |
|---|---|
| `key COLUMN, …` | the column(s) that name a row; a repeated key is an error |
| `col NAME : TYPE` | the type of a column of the data |
| `col NAME = EXPRESSION` | a calculated column; `: TYPE` after it checks the result |
| `hidden col NAME …` | as `col`, not shown (not of a condition: `subset`) |
| `subset NAME where CONDITION` | the rows it keeps, by a name: `where NAME` of a row; the rows, `count(NAME)`, `first(NAME).at`, `{{ NAME }}`. A `subset` further in, under it: of its rows (a `note "…"` there: what the subset is; no `col`: a column is the table's, read of these rows as `NAME.COLUMN`). `marked subset NAME …`: starred too |
| `others NAME` | after the subsets beside it, as far in: the rows none of them keeps (of the subset they are under, or the table) |
| `total COLUMN, …` | columns shown in the total row |
| `check EXPRESSION`, `warn EXPRESSION` | checked for every row (`check "LABEL" EXPRESSION` as above) |
| `mark where CONDITION` | the rows it holds for are bookmarked: 3.6 |
| `exclude COLUMN, … where CONDITION "WHY"` | those cells of the file left out of every calculation (read as empty; an aggregate leaves them out, not SR306), shown struck through, said with why (SR273). The condition reads its own row. `exclude none` under a `scenario`: all used again |
| `show A, B*, *` | the columns shown, in this order (`*`: any letters; alone, all the others). Under a pivot too |
| `hide A, B*` | columns with no `col` line, not shown (with `show`: taken from what it gives). Under a pivot too. A table or a subset of its rows, with no `show` or `hide` of its own, shows the same |
| `where`, `sort`, `top`, `join` | which rows, in what order, beside which: 3.4 |
| `names`, `widths`, `range`, `each` | how a file is read: 3.1 |
| `format`, `pattern`, `lines`, `rest`, `day`, `level`, `start`, `find`, `end` | how a log written as text is read: 3.2 |
| `written +00:00`, `time COLUMN` | the clock its files' times are written by (3.3); the column it goes by time with, where not the first of times (3.6) |
| `mask COLUMN`, `mask secrets` | kept out of whatever is shown: 3.7 |
| `stripes blue` | the shade of every other row in the preview (gray, blue, green, orange, violet, off). Under a view too, not a pivot |
| `- a, b` | a row of an inline table: the key columns first, then the `col` lines without a formula, in order |
| `note "TEXT"` | what the table is; indented under a `col`, what the column is |

- A column shown or hidden is still calculated with.

### 3.1 Files

| the file | the table |
|---|---|
| CSV (`.csv`, `.tsv`, `.tab`) | `table NAME from "FILE.csv"`: its encoding and separator are found |
| a CSV file without a line of names | `names A, B, C` under it: the first line is then a row |
| a CSV file whose names a formula cannot write (`length(cm)`, `unit price`) | `col length from "length(cm)" : cm` under it, a line for each such column (not `names`: the first line stays the names) |
| several with the same header | `from "runs/*.csv"`, or a list (`from "A.csv", "B.csv"`: in that order) |
| several whose headers differ (a column more in a later version, another order) | the same, with `col NAME?` under it for each column not all of them have: read by the columns' names, empty where a file has none (a cell of a file whose header is not the table's is not written from the book) |
| the files themselves, read or not (a program's binary logs) | `each file` under `table unread from "*.bin"`: a row for each, `file`, `size` (bytes), `modified` (its last write: no end of a program that still holds it); nothing in them is read |
| files in a zip, or packed with gzip | a zip is a folder: `from "case.zip/logs/*.log"`, `from "*.zip/**/*.log"`; a `.gz` is the file it holds: `from "app*.log*"` reads `app.log` and `app.1.log.gz` as one. Read only. Rows are named in it (`case.zip/logs/Agent.log:120`) |
| a sheet of a workbook of Excel (`.xlsx`, `.xlsm`) | a workbook is a folder of its sheets: `from "grades.xlsx/task1"`, `from "*/grades.xlsx/task1"`; of one sheet, `from "grades.xlsx"`. `range B3:F40` under the table says which cells (`range B3`: to the last held), past a title over the table (refused without it) and a row of totals. A cell is what Excel shows (a formula's value, a date by its format). Rows are named by their row of the sheet (`task1:7`). Read only; `soro_inspectFile` writes the `range` |
| a database (SQLite; LiteDB 5); a Windows event log (`.evtx`) | a folder of its tables (`from "History/urls"`, rows by rowid); the table of its events (`tasks:logs2`). Read only |
| all the files a pattern finds but for some | `from "*.txt" except cef, overlay, "runprocess_log.txt"` (`col file = stem()` says which); a name alone is a table, whose files are left out. A kind of file with columns of its own is a table of its own, left out so |
| rows of JSON (`.jsonl`, `.ndjson`, `.log`: an object on each line; `.json`: an array of objects) | `table NAME from "FILE.log"`: each object a row, its keys the columns (`outer_inner`); an array, or an object whose keys are data (ids, paths), is one column of its JSON text (`has`/`match`); text before a line's `{` is left out. `each message_content` under the table: a row for each item of that array (one called file, `each "file"`), the rest of its row with it, the item's keys its columns `message_content_type`, … (no items: one row). `lines "PATTERN"`: those lines alone (`"^(?!.*Heartbeat)"`: without the word). Rows are named by file line (`log.jsonl:53`). Read only |
| one object of JSON over several lines (`.json`: settings) | a row for each value in it, at its line: `path` (`Sinks[0].Name`), `key` (`Name`), `value`. `{{ first(settings where path = "Helper.Elevated").value }}` |
| columns at fixed places | `table NAME from "FILE.txt"` with `widths 8, 22, 6` under it. Read only |
| a log written as text | `format` or `pattern` under it: 3.2. Read only |

- **`widths`**: each column that wide in places of the line (a full-width letter takes two), the
  last taking what is left. The first line names the columns, or `names A, B, C` does. Empty lines
  and lines that only rule the table off (`----`) are no rows.
- **Where the files are**: a file is always in quotes; a name alone is a table
  (`from "items.csv"`, `from items`). `*` and `?` within a name, `**` for any folders below
  (`from "Logs/**/*.log"`); a path is as written (spaces, a drive): `from "C:/Data/Logs/*.log"`.
  The book need not stand beside the data. A name is a file whatever its ending, or with none
  (`from "messages"`, `from "app.log.1"`), read by the `format` under it.
- **`folder "C:/Data/Logs"`** at the margin, once: the folder every `from` that is not a whole path
  is found in. A place every PC has in its user's own folder is written so:
  `folder "%LOCALAPPDATA%/Acme/Logs"` or `~/…` (any variable of the environment, in a `from` too),
  and the book reads the same files on another's PC.
- **Two folders or more, each by a name**: `folder inf "C:/Windows/INF"` and
  `folder steinberg "%APPDATA%/Steinberg"` at the margin, and a table says which its files are in,
  `table am from steinberg "Activation Manager/Logs/*.txt"` (the name, then the path in quotes).
  The `folder` without a name stays the one for paths that say none (and a named folder that is no
  whole path is found in it).
- **`use "../common/acme.soro"`** (from this book's folder): that book's tables, values, checks and
  marks are this one's too, read where the line stands (not its pages, scenarios, tests, solves). Its
  files are found from where it is; but a folder it names (`from logs "Agent*.log"`), and its `zone`,
  `times`, `spans`, are this book's when this book says them: a case is `use "…"`, `folder logs
  "Logs"` and a page. A name both write is SR202; its findings are said at the `use` line
  (`acme.soro:12: …`). Change it in its own file (the preview and `soro_solve` do not).
- **`table tray? from logs "Tray/*.log"`**: files that may not be there (a kind of log a case has not).
  The table is of no rows then, its columns those its lines name (a `format`'s, each `col NAME : TYPE`).
  Without the `?`, no file found is an error (SR222). **`col discount? : int`** under a table that
  reads files: a column the file may not have (one version writes it, another not), empty then.
- **A space written in the book finds any kind of space** the data writes (a no-break space,
  U+00A0, the full-width one of Japanese text): in `has`, `starts`, `ends`, `leftOf`, `rightOf`,
  `replace`, `find`, a `format`, and a pattern (`match`, `pattern`, `lines`, `above`). `=` and `in`
  compare a text as it is written: a cell that is the text but for the kind of a space is an error
  that says so, and `replace(COLUMN, " ", " ")` makes its spaces plain. `soro_inspectFile` says which
  lines or cells of a file hold such a space.
- **Which file a row is of**, in a `col`: `file()` (two of one name: with their folders,
  `Server1/Robot.log`, as `at` has it), `stem()` (no ending), `series()` (the
  log it is one of, less the day or number of a log written in turn: `Agent` of `Agent0.log`,
  `console_log` of `console_log.previous.txt`), `ext()`, `path()`, `folder()`, `folderPath()`
  (`folder(2)`: one up), `line()`, `lineCount()` (its line and those under it: `sum(lineCount())`
  is how much of a log a group takes), `source()` (of several sources). In an aggregate:
  `countDistinct(logs.file() where failed)`.
- **What a file's name says**: `filename "{kind}_{day:date}_{pid:int}.log"` under the table: a column
  each, as a format reads a line (a number is shown as the name writes it: `12524`, not `12,524`).
- **How a cell of a sheet of Excel was made**: `formula(COLUMN)` is the formula of the row's cell in
  that column (`=B4*2+$B$2`; a formula filled down is as it stands in that cell), empty where the
  cell was typed. `col typed = formula(doubled) is empty` and `check not typed` under the table name
  the rows where a number was typed over a column of formulas.
- **The day a file is of**: `fileDate()` is the day its name says (`2025-11-30_Server1.log`,
  or a folder's name); `datetime(fileDate(), time)` a time of day on that day.
  `asof()`: when the files the book reads were last written (`{{ asof() }}` on a page).

### 3.2 A log written as text

`soro_inspectFile` gives the `format`. Under `table NAME from "FILE.log"`:

| line | meaning |
|---|---|
| `format "{time:datetime} [{level:level}] {message}"` | the line as it is written, each column in braces |
| `pattern "REGEX"` | for a line no format says: the named groups are the columns (`pattern "^(?<time>\S+ \S+) \[(?<level>\w+)\] (?<message>.*)$"`). A group says its level or its time as a format does, after its name: `(?<level:level>\w+)`, `(?<time:datetime MM/dd/yyyy HH:mm:ss>\S+ \S+)` |
| `day fileDate()`, `day 2026-12-01` | the day of the times read as `{NAME:time}`; a time an hour or more earlier than the line before is of the next day |
| `rest body` | the lines under a row go into a column of that name, not the last column |
| `lines "REGEX"` | only the lines this finds are read; the others are left out first |
| `start ">>>  [{title}]"`, `find "…{time:datetime …}"`, `end "<<<  [Exit"` | a log written in sections of many lines, a section a row (below) |

**A log written in sections** (each begins with a line of one mark and ends with a line of another,
its time on a line inside it: Windows' device install log). `soro_inspectFile` gives it:

```
table section from "setupapi*.log"
  start ">>>  [{title}]"
  find ">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}"
  find "<<<  [Exit status: {state:word}"
  find "<<<  [Exit status: {_}({exitCode})"
  end "<<<  [Exit status"
  col file = series()
  col errorCount = matchCount(message, "^!!!")
  sort time
```

- `start`: the line a section starts with, written as a `format`. The lines before the first are no rows.
  Say in it no more than every such line writes: a section it does not read is no row (SR259 says
  how many). The title whole, `[{title}]`, and its parts in columns of their own (`leftOf(title, " - ")`).
- `find`: a column of what the first line of the section written so holds; the line may begin with
  blanks and go on after what is written. A type as in a format (`datetime FORMAT`, `int`, `level`).
  What some lines write in brackets after it, and others do not: `({code})?`, as `[{x}]?`
  (`find "<<<  [Exit status: {state:word}({code})?"`: FAILURE and 0x00000103, SUCCESS and empty).
- **A pattern is written as it is**: `\w`, `\d`, `\(` with one `\`. Nothing is doubled in a text of
  Soro (in JSON the `\` itself is, once: `"\\w"` there is `\w` here). A `\` the text holds is `\\` in a
  pattern, as in any: a path is plainer found than matched, `find(message, "steamapps\common\{}\")`.
- `end`: how the line a section ends with begins. What follows, to the next `start`, is of no section.
- The lines of a section are in `message`, as what a row of any log says is (a table of several logs
  needs no line for it; `rest NAME` names another column): `message has "…"`, `message line has all (…)`,
  `matchAll(message, "^!!!.*")`. They are read whole from the file where they are searched, however many.
- How a section ended is one thing, what went wrong inside it another: one that ends `SUCCESS` may
  hold lines of `!!!`. Count them (`matchCount`), and ask of both.
- **How grave a row is, by its lines**: `level "^!!!" Error, "^!\s" Warn` under the table makes
  the column `level`: the first written that finds a line, else Info. `level = "Error"` then finds the
  section that ends well with errors in it, as it finds the rows of any log. So too of a log of lines
  that says it inside the message: `level "!ERROR!" Error, "!WARNING!" Warn` under its `format`.
  (`find message "!{level:level}! ({code:hex})"` reads both at once, level empty on the other rows.)
- **Lines written KEY=value** (`ts=… level=info event=job.accepted job=J1`): the keys every line begins with
  are the `format` (`format "ts={time:datetime} level={level:level} event={event} {message}"`), and a key of
  some lines is a column by `find message "reprint_of={original}"`. `soro_inspectFile` lists every key with how
  many lines hold it, and drafts the `format`.
- **The lines inside the sections, each a row**: `from` the table of sections, `lines` for which of
  its lines. It has every column of the section each line is in (its title, its time, who wrote
  it, how it ended), and its own by a `format` or `pattern` under it (without one, the line is `message`).
  **Its `time` is the section's**, when the section began: not when the line was written (a line
  has a time of its own only where its `format` reads one):

  ```
  table errorLines from section lines "^!!!"
    format "!!!  {writer}: {message}"
    col device = above("\{Update Device: ([^}]+)\}")
    sort time
  ```

  The same of any table that reads a log by a `format` or a `pattern`, for the lines under its
  rows: `table consumed from clients lines "\| consumed:"` with
  `format "For item {item} | license {_} | consumed: {consumed}"` under it. (`lines "PATTERN"` is always
  the lines the pattern finds: of the files, under a table that reads files; of each row, here.)

  `errorLines show count() by form = shape(message)` is then every such line by its kind (a count of them a
  section, `matchCount`, does not say what they are; `match` gives the first of a section alone).
  `at` of such a row is the line itself; the lines of the file about it, `errorLines at "FILE:LINE" context 25` (those of its row with a *).
- `above("PATTERN")`: what the nearest line above the row's line that the pattern finds holds, no
  further up than the section: the heading a line stands under (a device, a step). With a group,
  what the group holds (`above("Hardware Id\s*=\s*(\S+)")`: the id); without one, what the pattern
  found (`Hardware Id =`). Empty where no line above is found.
- `rowOf(section)` is the section a line is in, for a table of lines written by hand from the files
  (`from "FILES"` with `lines`): `rowOf(section).title`.
- How a file is written (UTF-8, Shift_JIS) is told from the file; nothing is written for it.

**In a `format`**:
- `{NAME}` runs to the next blank, or to what is written straight after it (`{pid}:{tid}:` to each
  colon, `[{writer}]` to the bracket); the last to the end of the line. A blank is any blanks; the
  rest is as written. So a line of parts with marks between needs no `pattern`:
  `[{pid}:{tid}:{time:datetime MMdd/HHmmss.fff}:{level}:{writer}] {message}`.
  Before a mark that stands free between blanks, to that mark, blanks and all: `[{kind} - {target}]`
  reads `Delete Device` and what follows the ` - `.
- A time written without its year (`MMdd/HHmmss.fff`, `MMM d HH:mm:ss`) is of the year its file
  was written in.
- A time written another way than `2026-12-13 10:00:00` or `…T10:00:00+09:00`: how it is written,
  after `datetime`, as `text()` takes it: `{time:datetime MM/dd/yyyy HH:mm:ss:fff}`,
  `{time:datetime MMM d HH:mm:ss}` (a syslog's: of the year its file was written in),
  `[{time:datetime dd/MMM/yyyy:HH:mm:ss zzz}]`. `soro_inspectFile` gives it for the ways it knows.
  A number counted from 1970, as a column's type says it: `{time:datetime unixms}`, `{time:datetime unix}`.
  A day written its own way, after `date`: `{day:date yyyyMMdd}`, `{day:date dd.MM.yyyy}`.
- `{NAME:TYPE}`: `datetime`, `date`, `time`, `int`, `number`, `word`, `hex` (a code, kept as written), `text` (to what follows it),
  `level` (a log's level as `level()` writes it: INFO, Information and I are Info, VERBOSE1 is Trace, so logs of
  several writers compare alike).
- A column before a mark runs to it: `[{level}]` to the `]`; `[]` is an empty one.
- `[{action}]?`: a tag some lines write and others do not, empty where a line does not. One `[{…}]?`
  for each tag: there is no `[{tag}]*` for a run of them. `soro_inspectFile` says how many [tags]
  the lines write, and what those it names by their place hold. A tag by how it begins:
  `[request-id={requestId}]?` reads a tag that begins so, and leaves another at its place to
  what comes after (a `[{action}]?` written before it takes whatever tag stands there, this one too:
  the tag by how it begins goes first). Round brackets too, `({code})?`
  (`{state:word}({code})?` reads `FAILURE(0x00000103)` and `SUCCESS`): the brackets are what the
  line writes, the `?` says some lines do not write them. A `?` the line itself writes after `]` or
  `)` is `\?`; anywhere else it is itself, after a column too: `"Client/{version}?"` reads version up to the
  `?` of an address. So in `format`, `start`, `end`, `find` and `filename` alike.
- A `datetime` takes the zone written after it, a blank between or none (`+09:00`, `Z`, `UTC`).
- A name is written once. `{_}` is read and not kept (`[{_}] [{_}] {message}`), as often as wanted.
- **A column of a width**, for a log written in columns: `{writer:6}` is six characters of the line,
  whatever they are, without the blanks around what they hold, and empty where they are all blanks;
  `{level:level 21}` the first level in twenty-one (the rest of that room is read past: to keep it,
  `{levelText:21}` with `col level = level(levelText)`, which reads the first word). The blanks written
  beside such a column are as many as are written. A line that ends in such a column is read as far
  as it goes.

**The lines a format does not read** go on the row above, in its last column: a stack trace, or
the message a log writes on the line under its time (then the format reads every [tag] of the
line with the time). With `rest body`, into that column instead (when the line leaves tags in its
last column: `soro_inspectFile` says which).

**`lines`** is for lines that are no part of any row (`lines "^\d{2}:\d{2}:\d{2}"`: the lines that
start with a time, not the bodies of answers between them). Never where the lines under a row are
what it says. Lines under the rows that are rows of another kind, each with a time of its own, are read by
a table of theirs: `table traces from robot lines "^\["` with its `format` (as the lines inside sections are, above).

**The order of the rows** of a pattern's files (`Agent*.log`): by time. Files written over the same
hours (`…Designer.log` and `…Designer.Project.log` of a day) are put together by their times, each file's
own order kept, and `first`, `last`, `after`, `prev`, `next` go by that order: nothing to write.
Files named one by one (`from "a.log", "b.log"`) are read in the order written, as the book says; where
that is not the order of time, SR261 says so, and what to write.

What `shape(message)` takes out (3.8): a path in quotes is `'<path>'` (not an address, `'https://…'`); each run of
digits is made `<n>` (but a short one straight after a letter, part of a name: `Win32`, `x64`, `v1`; and a code,
capitals then at most five digits: `NU1801`, `CS0246`; and the three digits of an answer of HTTP, after `status`, `response`, `HTTP` or `code`: `response 429`), each GUID `<guid>`, a number in hex (`0x80004005`,
`8007007e`, a trace's id) `<hex>`, what a URL asks after `?` `?…`. `shape(message, "Status:\d+")` keeps what the pattern finds as it is.

| finding | what it says |
|---|---|
| SR256 | the format reads none of the lines: refused, with the first line to hold against it |
| SR259 | lines left unread that begin with a day and a time, as rows do: they stand under the row above, and are no rows (nor of a table `from` this one `lines "…"`, which reads them). Of sections: lines that begin as a section does and its `start` does not read |
| SR261 | the rows are not in the order of their times: files named one by one that were written over the same hours (rows out of order within one file, as its writer wrote them, are not told) |
| SR265 | rows longer than a row keeps, of a file that cannot be read again where they are searched (UTF-16): `has`, `match`, `len` see what is kept |
| SR266 | a calculated column empty on every row of one file and filled in the others: that file is written otherwise than the formula reads |
| SR267 | a column of `match`, `matchAll`, `matchCount` that finds nothing on any row: the pattern is wrong more often than the data has nothing (a `\\w` in it is named: a text of Soro is as written, one `\`) |

**A cell of a log** shows 500 characters of the lines under its row, and says where it is cut; what searches the column itself or reads it to its end (`message has …`, `ends`, `match`, `exception`, `firstLine`, `len`, `right`) reads the row whole, from its file. Only a text made of such a cell (`lower(message)`, `shape(message)`, `body(message)`) is of what is kept, and a search of that one says `(Not looked through: …)`.

### 3.3 A table of several sources

```
table all from app, "db.csv" as db
  zone +09:00
  col source = source()
  col time
    of db = moment
  col level = upper(level)
    of db = if(code = 0, "INFO", "ERROR")
  col version?
  sort time
```

- A table of the book by its own name; a file with `as` and a name.
- `col NAME`, and under it a line for each source it differs in (`of db = moment`: a formula of that
  source's columns). A source with no line: its column of that name. `of A, B = x ?? y`: one formula
  for those sources.
- One formula for most of them on the `col` line, lines only for the others: `col level =
  upper(level)` (a formula that reads the column's own name reads each source's).
- `col version?`: the sources' own column, empty in those that have none (one of them at least has it). A source added later needs no
  line. A type on the line (`col amount? : 円`) is that of each source's column.
- A column all have by one name is there without a word (`hide` it when a column made from it says
  it better).
- `file()` and `line()` are of the row each came from: no `col file = file()` in each source.
- **Zones**: a time is told by one clock, and holds no zone. `zone +09:00` under `book` (`zone
  local`: this machine's) says which: a time written without a zone is of it, and a time written
  with another (`…Z`, `…+01:00`) is moved to it as it is read. A file written by another clock
  says so under its table, `written +00:00`: a log of UTC read where the clock is +09:00, `written
  +00:00` under it and `zone local` under `book`, and its times are moved, those a `filename` reads
  and those `datetime()` makes of a text too (`written` and no `zone`: told as written; beside times that write a zone or count from 1970
  it is refused, SR228). **Say `zone` whenever the files of a book write more than one zone**
  (a log in `+09:00`, another in `Z`): without it each time is read as its own clock shows it, and
  a row of one table held against the rows of another (`after`, `before`, `around`, a comparison,
  a difference) is hours from the moment it is. That is told (SR228), not put right; so is a table
  that writes a zone beside one that writes none (whether they are of one clock is not known). In a table of
  several sources, when the zone of each is known (written with the time, or `written` said), their times are moved to stand in one zone even so:
  the book's, else the table's (`zone +09:00` under it), else its first source's. A source whose
  zone is not known is not moved, and is told: say `written` under its table.
- For logs of several applications looked at by time: `sort` under it.

### 3.4 Which rows: `where`, `sort`, `top`, `join`

| line | under | meaning |
|---|---|---|
| `where CONDITION` | `table B from A`, a table that reads a file, a pivot | only the rows the condition holds for. A time is a condition: `kind = "failed" and after crashes`, `not after crashes`, `after A or before B` |
| `sort A, B desc` | `table B from A`, a table that reads a file, a pivot | the order of the rows, an empty one last (of a pivot too: `cumsum`, `prev`, a table made from it go along it); a column or a formula (`sort count() desc`) |
| `top N` | the same | only the first N rows, after `sort` |
| `where … around MOMENTS within 30s` | the same, a pivot | those of the rows that are about the moments (alone too, `where around …`). The moments: a row, a time, a column of times (`unended.began`), the rows of a mark by its name (`around crashes within 2s`), several with commas; `before 10s after 3min`, or one of the two |
| `join T on A` | `table NAME from TABLE` | each row beside the rows of T that go with it |

**`where`**:
- Of A's columns and those B calculates for each row (`col amount = qty * price`,
  `where amount > 1万円`): true or false of a row.
- A row whose condition an empty cell leaves untold (`prev(failed by file)` on the first) is not kept, nor in a `subset` (`not NAME`: all others); `all(…)` does not hold of it.
- Several `where` lines: `and` between them.
- Not of a column calculated over the rows (`cumsum`, `sum`…): which rows those are is what `where`
  says (SR234). Make a table from B for that.
- A total over another table, named, is a value of each row, in the `where` or in a `col` it names:
  `where message has "started" and none(exec where message has "finished" same jobId)`.
- Under a table that reads a file, its columns are calculated over every row of the file before:
  `where` and `sort` may use any of them, `next` and `cumsum` too.

**`sort`**: as `where`, by A's columns and B's, or a formula of them (not one over the rows).

**`top`** of a pivot: the rows it has, to whatever reads it (`count(P)`, `sum(P.n)`, a table from it); its own columns are of all its groups.

**`join`** (SQL's join):
- `join T on A = B, …`: each row beside every row of T whose B equals its A. `on A`: the column has
  the same name in both, and is there once. No `on`: every row with every row.
- A row with no row of T is left out. `left join` keeps it, T's columns empty. `full join` also
  adds T's rows that no row took.
- T's columns stand after the table's own under their own names, or as `T.COLUMN` when the name is
  taken; a formula reads them by that name or as `T.COLUMN` (`col amount = qty * products.price`).
- `join T as NAME on …`: T under another name (needed to join it twice): `NAME.COLUMN`.
- Several `join` lines are done in order; `where`, `sort`, `col` and pivots made from the table see
  the joined rows. An empty cell equals nothing.
- For one value looked up per row, a column typed as a table (`col role : rates`, then `role.price`)
  is simpler and keeps the rows.

### 3.5 Texts, pages, and what they quote

**A text** is a line `about` and the Markdown under it, two spaces further in; the first line
indented no further ends it, as any block ends.
- At the margin it is the book's (shown over every table; not under `book`). Indented under a
  table, a pivot, a view or a chart, that one's (shown over it).
- Nothing in it is read as the book (`//` is two slashes). Several may be written. A block of code
  in it is Markdown's own ```` ``` ````.

**`page NAME`**: a tab of the preview that is text alone, written as a text is: the Markdown under
it, two spaces in. The tabs stand in the order they are written, the first written first shown.
`page findings "What we found"`: the tab and what is written out of it are called so. `attach
sources, evidence` after them (one, or both): written out, each number has a footnote of what it
was worked out from, and the rows the page rests on stand after it, whoever writes it out.

**`{{ … }}` in a text quotes the book.** The numbers of a text then follow the data: never a
number, a time or a length copied from a table.

| to quote | write |
|---|---|
| a value | `{{ sum(items.amount) }}` (a column is written with its table) |
| the rows of a table | `{{ items }}`, `{{ items where amount > 100万円 }}` |
| some of its columns, in this order (`show *`: all) | `{{ items show item, amount where amount > 100万円 }}` |
| a formula as a column, named or not | `{{ items show time, left(message, 200), n = len(message) }}` |
| a number with its uncertainty | `{{ g ± gError }}`: `9.794 ± 0.035 m/s²`, the uncertainty to two significant figures, the number to its place, the unit once |
| a heading of any words, of rows listed | `{{ pendulum show "string length L / m" = text(L, "0.00"), "T² / s²" = T2 }}` |
| what adds the rows up, alone: one row | `{{ items show n = count(), sumAmount = sum(amount) where amount > 100万円 }}` |
| the largest, the first few | `sort amount desc` and `top 5` after it, as under a table |
| groups | `{{ all show n = count() by writer having n > 1000 }}` |
| the rows about a moment | `{{ all show time, source, message around unended.began within 30s }}` (of a few moments, the rows of each under its time) |
| the marked rows, with those about them | `{{ agent show time, message marked within 2 rows }}` (★ before the marked) |
| where a row is written | `at` among the columns: `{{ timedOut show time, message, at }}` (`Agent.log:75177`); in a condition too, `where at = "Agent.log:75177"` |
| a claim that is the sentence | at the margin `check followed "every scan is followed by a transfer" all(scans, any(transfers after this within window))`, on the page `{{ check followed show label }}`: `every scan is followed by a transfer ✓` |
| what a sentence claims, held against the data | `{{ check none(agent where message has "Shutdown") }}`: ✓ where it holds, ✗ where it does not (a finding, SR264; soro_export leaves out the ✓); `✓?` where it holds and may say less than the sentence (SR282), `–` where it holds whatever the data are (nothing counted after the last row of its own kind, `only(X) = min(X)`: SR275), or is of logs not there (SR284): right them before sending. With `show`, what it came to and the sign: `{{ check count(…) = 0 show }}` is `0 ✓`; with words in quotes, `… show "rows" }}`, `0 rows ✓` (`show "{} rows left"`: the number at `{}`). A check of the book by its name, `{{ check allEnded }}`, is the sign alone |
| how a solve stands with the values written | `{{ solve allocation }}`: what it makes large or small and ✓ (`2,166,667 円 ✓`) where its conditions all hold, ✗ and the first that does not where one does not (`✗ (470万円 > 450万円)`, a finding, SR264). Not that nothing better is to be found: that is `soro_solve`. Its conditions need no `check` written again |
| a value as code | between backticks: `` `{{ first(all).at }}` `` (a value, not rows) |
| the braces themselves | `\{{`; in a `~~~` block they are as written |

- The same questions as `soro_query`. At most 20 rows, with how many more there are. Rows and charts
  go on a line of their own (SR311); in a sentence, a value, `{{ last(byVersion).version }}`.
- A long text is cut at 120 places, unless its formula says how long it is (`left(message, 200)`). A
  cell of many lines is its first line, with how many more. What only cuts a column
  (`left(firstLine(message), 150)`) is headed by the column's name.
- **A length of time** is said by its two largest parts, the smaller rounded: `41ms`, `31s`,
  `5min 24s`, `6d 14h`. `spans "d日h時間m分s秒"` under `book` gives the words (`5分24秒`; `"d 日 h 時間 m 分 s 秒"`: `5 分 24 秒`).
  `text(x, "…")` says one another way, to the nearest of the smallest part written.
- **A time** is said as `times "MM-dd HH:mm:ss"` under `book` says (without it:
  `2026-12-04 00:17:30.627`), in a sentence and in a quoted table alike. A time or a date typed
  in a page is a finding (SR260), and so is any number typed (SR268; not 0 and 1, a section's `2.`, the length of the list
  under the line, one a formula of its sentence is written with): quote it, `{{ count(…) }}`, `{{ g }}`,
  `{{ B.time - A.time }}` of two marks, `{{ countDistinct(T.time.date) }}` days. One that is none of the
  data: a code in backticks, `` `200` ``, or a text, `{{ "20 times" }}`; `{{ 21 }}` is typed.
- A value of part of the files (a book checked on some of them) is marked `≈`.
- What cannot be answered is said in its place (a `⚠`), and is a finding with its line (SR257):
  read the findings after writing a page.
- To search a text made of a cell that was cut is a finding too (SR258: `lower(message) has …`); the
  column itself, `message has …`, is read whole.

### 3.6 Marks

| line | where | marks |
|---|---|---|
| `mark where CONDITION` | under a table | the rows it holds for (`mark where message has "timeout"`) |
| `mark at "FILE:LINE", …` | at the margin | the row of a file at that line, in every table that reads the file |
| `mark NAME = ROW` | at the margin | a row by a name, the row a finding rests on: a row of a file, of a pair, of a pivot (`mark cameBack = first(active where …)`, then `cameBack.began`), starred where it stands. A row named only to find another by is `value NAME = ROW`: the same name, no star |
| `mark at "design"` | under a table | a row of no file, by its key |

The rows a condition keeps, by a name, are a `subset` under the table; starred too, a `marked subset`.

A condition is said with `where`, as every condition of a table is: `mark where level = "Error"`.
`mark level = "Error"` names a row `level` at the margin, and under a table is refused.

- **By a name**: `mark lastHeartbeat = all["internal/Agent0.log:37245"]`, `mark startFailed =
  first(all where message has "ListenerPort timed out")`. The name is a value that is that row
  (`{{ lastHeartbeat.time }}` at `{{ lastHeartbeat.at }}` in a page), and the row is marked: the page and
  the ★ are of one row. A row of a pivot by its keys too, read for several of its columns: `mark storm =
  byDay[dropped.time.date, "inventory"]`, then `storm.n`, `storm.earliest` (one written out again is told, SR287). One that finds no row is said (SR254).
- **By a place**, in quotes: a file of a name the book reads in more than one folder by as much of
  its path as tells it (`mark at "internal/Agent.log:120"`; a name that is more than one file is
  told, SR235). A place that marks no row is told (SR254).
- **A place moves when its log turns over**: `connection_log.txt:6150` is `connection_log.previous.txt:6150`
  the next day, and line 6150 of the new file another row, with nothing said. In a folder whose logs
  are written in turn (`.previous`, `.old`, `app.log.1` beside them) a place is told (SR286) with the
  line that names its row by what it says and when it was written:
  `mark dropped = first(all where message has "Disconnected" at 2026-11-18 08:02:40)`.
  The oldest file such a log keeps begins where its earlier lines were lost: a `first(…)` that finds
  its first row is the first left, not when it began (SR288). Say so: "the log kept begins at `{{ spot.at }}`".
- A row a `mark at` names has ★ before it, one only a condition marks `*`. A row may be both.
- `A has "text"`, `has any (…)`, `has all (…)`, `has word "x"`, `starts`, `ends`: section 4 (a
  number is found as a number of its own: `has "429"` is not in `14290ms`).
- **On one line**: `message line has all ("DEV_7D67", "CM_PROB_FAILED_START")` holds where one line of
  the text holds them all. Of a text of many lines (a section of a log, a stack trace) `has all`
  holds where each is on a line of its own, which is another thing: a device named on one line and
  the failure of another device on the next.
- `ROW.time`: the time of a row (a mark, `first(…)`), by the column its table goes by time with,
  whatever it is named there. `time COLUMN` under a table says which. A column named `time` is itself.

**Read what happened about them** (`soro_query`, or `{{ }}` in a page):

| ask | gives |
|---|---|
| `TABLE around first(OTHER where CONDITION) within 30s` | the rows about one row: any row, `last(…)`, a name, a time, `"FILE:LINE"` |
| `TABLE around "FILE:LINE" within 3 rows`, `TABLE around (TABLE where CONDITION) within 3 rows same file` | the 3 rows before and after a row, or each a condition keeps, `*` before itself (3.11) |
| `TABLE marked` | the marked rows |
| `TABLE marked within 5 rows` | each with 5 rows before and after |
| `TABLE marked within 30s` | each with the rows 30 seconds before and after, by the table's time (of every source of a table of several) |
| `TABLE marked before 10s after 3min` | so long before and so long after |
| `TABLE where CONDITION marked …`, `TABLE where CONDITION around MOMENTS within 30s` | only of the rows the condition keeps |
| `TABLE show A, B where … around …` | those columns |
| `TABLE show count() by file around MOMENTS before 2s after 5min` | the rows about them, counted (`around` before `by` or after it) |
| `TABLE around (OTHER where CONDITION).COLUMN within 30s` | the moments: the rows of OTHER the condition keeps (in brackets) |

Of a few marks or moments, the rows of each come under it.

### 3.7 `mask`

- `mask secrets` (under `book`, for the whole book; or under a table): what looks like a secret (a
  JWT, `Bearer …`, `password=…`, an AWS key) becomes `‹secret›`. Which rows hold one: `secret(TEXT)`,
  the kind of secret a text seems to hold (`a JWT`), empty where none: `TABLE where secret(message) is
  not empty`, `count(…)`, `first(…)` for a mark of the row. Never the secret itself. A cell under a
  column named as one (`password`, `api_key`, `token`, `sessionId`) is `‹secret›` whole.
- `mask COLUMN` (under a table): the column becomes `‹masked›`.
- Kept out of whatever is shown: the report, the answers of the tools, `explain`, findings, quoted
  values and tables, charts, the preview. A table made from it masks the same, and a `value` or an
  answer that reads what is masked.
- What is calculated, filtered and copied reads the data as it is. What is written out is masked: a
  table as CSV, and a workbook, which then holds values and no formulas. `‹secret›` written back
  into a cell is refused.
- For logs write it under `book`: a table added later needs no line.

### 3.8 Functions of texts, rows and times

| function | gives |
|---|---|
| `text(v)`, `text(v, "FORMAT")` | a value as a text; a whole number in hex, `text(n, "X8")` (`C0000005`; `x` small): one below nothing as the 32 bits it is kept in, an exit code `-1073741819` is `C0000005` (a code read with `match` is a text: `number(…)` first) |
| `number(t)`, `int(t)`, `date(t, "FORMAT")`, `datetime(t, "FORMAT")` | a text read: a time written in a way of its own, `datetime(left(message, 19), "dd/MM/yyyy HH:mm:ss")` (a whole column of a file written so is typed instead, `col when : datetime "dd/MM/yyyy HH:mm:ss"`: section 4) |
| `len`, `trim`, `lower`, `upper`, `left(t, n)`, `right(t, n)`, `mid(t, from, n)`, `replace(t, old, new)` | a text taken apart. Texts are put together with `+` (`level + ": " + message`) |
| `match(t, "REGEX")` | what the pattern finds (with a group: what it holds; nothing found: empty). `^` and `$` are the start and end of each line of the text: no `(?m)` |
| `matchAll(t, "REGEX")`, `matchCount(t, "REGEX")` | every place the pattern finds, a line each; how many places (`matchCount(message, "^!!!")`) |
| `find(t, "FORMAT")` | a part of a text as it is written, no pattern: `find(message, "client {} with")` is what stands between. The words of a `format`, `{}` taken (`{:int}`, `{:hex}`; `{:text}` last: to the line's end), `{_}` passed. Empty where not so. Columns: `find message "/{fromVersion}/{toVersion}/"` under the table |
| `leftOf(t, " - ")`, `rightOf(t, " - ")` | what stands before, and after, the first ` - ` in the text (not there: all of it, and empty; on no row at all: SR267) |
| `leftOfLast(t, "\")`, `rightOfLast(t, "\")` | the same by the last of them: the folder of a path, and the name at its end |
| `bracket(t, 2)` | what the second `[ ]` of the text holds, from 1: of `[0x0][type:9] done`, `type:9`. Empty where it has fewer. For a log of `[a][b][c]…`: the format reads those every line writes, this the rest |
| `hex(t)` | the number a text writes in hex (`0x103`, `103h`: 259), to sort by or calculate with. A code stays a text, and is compared as a number with one written in hex: `code = 0x103`, `code in (0x0, 0x103)`, `code >= 0xe0000000`, or with `0`, `code != 0` (another number, `103`, and quotes, `"0x103"`, are refused) |
| `shape(t)` | a message without what differs from one to the next (digits, ids; a run of blanks is one): `by shape(message)` |
| `level(t)` | a log's level however it is written: Trace, Debug, Info, Warn, Error, Fatal (`INF`, `Information` and `I` are Info; another text stays) |
| `exception(t)`, `exceptionType(t)` | the first exception a text names, with what it says on its line, `System.TimeoutException: Connect timed out` (an assembly by its name, no `Version=…`); and alone, `System.TimeoutException` |
| `firstLine(t)`, `body(t)` | the first line that is not empty, and the lines after it |
| `percentile(c, 95%)` | the value 95% of a column are at or under (as Excel's PERCENTILE.INC); what is said of its rows before the comma: `percentile(c where … same …, 95%)` |
| `first(TABLE)`, `first(TABLE where …)`, `last(…)` | a row: the first, or the last, of a table or of those a condition keeps, in the table's own order (`first(agent where version = "25.10.20.0").time`, `.at`); by a column it is `smallest`, `largest`, and no `sort` here |
| `any(TABLE where …)`, `none(TABLE where …)`, `all(TABLE where …, CONDITION)` | true or false: whether there is such a row; whether there is none; whether the condition holds for every one of those rows (`all(TABLE, CONDITION)`: of all its rows). "Every one" and "not one" of a finding, as a `check`: `check NAME all(active where writer = "x", any(all where source = "designer" before this.began within 1min))` (`this` is the row of `active` gone over; the inner `all` is the table of that name). A `none` or `all` that does not hold says of how many rows, where the first is, and the question that lists them all. Not `message has any (…)`, which is of texts |
| `largest(TABLE where …, took)`, `smallest(TABLE, took)` | the row whose column is the largest (the smallest): "the one that took longest", named by what it is, not by a day written by hand |
| `changed(version by writer)` | whether the value is another than on the row before that has one (of the same writer): the rows a version, a state changes at. The first row with a value is no change; an empty cell is never a change, nor what the next is held to |
| `mark began = first(…)` beside a pivot's `col began = min(time)` | allowed: in the table's own lines `began` alone is its column. `began.time` there could be either, and is refused (SR203): rename one then |
| `min(TABLE.COLUMN where …)` | an aggregate of the rows a condition keeps: the condition after the column (`min((TABLE where …).COLUMN)` is refused) |
| `first(COLUMN)`, `last(COLUMN)` | a value: that of the first, or the last, row of a group (a pivot's `col version = first(version)`; `last(version sort time)`) |
| `next(c)`, `prev(c)` | the row after this one, and before (`next(time by thread)`: of the same thread; empty at the end) |
| `timespan(t)`, `250ms` | a length of time from a text (`"4100ms"`, `"2.5s"`); milliseconds as a length of time |

- An empty cell gives an empty one; the text `""` is one too (`is empty`, never `= ""`).
- A time in a formula: `2027-01-05 10:00:00` or `2027-01-05T10:00:00`.
- **Empty cells**: `where` and `mark` skip a row an order (`ms >= 1000`) says nothing of; `!=`, `not has`,
  `not in` take it (SR313: `A is not empty and A != "x"`, or `(A is empty or A != "x")`), and a key of `same` empty on the row that asks matches only rows without one (SR314). Beside `or`, `and` the other side decides where it can. `max`, `min`, `median` and `percentile` pick among the cells that
  hold a value; `sum`, `avg` and a `check` still say an empty cell.

### 3.9 `pair`

A row for each thing that begins and ends: by the lines that say so (`start`, `end`), by rows close in
time (`run`), or the silences between (`gap`). One of the three.

```
pair jobs from sessions
  by jobId
  time timeStamp
  start began = startedBy is not empty
  end ended = elapsedSeconds is not empty
  col took = ended - began
```

| line | meaning |
|---|---|
| `start began = CONDITION` | the rows that begin; the column holds their time |
| `end ended = CONDITION` | the rows that end; the column holds the time of the one that ends the row, empty where none does |
| `end ended = next` | no row ends one: each lasts until the next of its `by` begins (that row not in it), and `ended` is the row that begins the next (its time, `ended.at`), empty of the last. The runs of a writer that says when it starts (a line of its version), a row each: `start began = message starts "Designer version:"`, `end ended = next` |
| `by COLUMN, …` | what the two have alike (a job's id). Left out: the next row that ends |
| `time COLUMN` | the column of times, where nothing names one: no `format` of the source (or of its sources) reads one as `{…:datetime}`, no column is typed `: datetime` (rows of JSON, a CSV file) |
| `run began to ended gap 10min` | in place of `start` and `end`: rows close in time as one, a row for each run of them (of each `by`), from its first row to its last, both of it (a row alone is both); it ends where 10 minutes pass without a row. **How many times something happened, and when each was**: `pair episodes from failed`, then `count(episodes)`, `episodes.ended.at`, `col recovery = first(succeeded after this)`. **Its row is the rows of the run**, as a pivot's row the rows behind it: `col n = count()`, `col files = countDistinct(file)`, `col worst = max(level)`, `count(where …)`; and it has what it is `by` and its `col`s, no column of one of its rows (the first is `began.message`, the last `ended.at`). When a writer ran: `gap usual`, where long against how often it writes (as `over usual`; of fewer than 20 rows that tells nothing and they are one run, SR316: of failures and updates say a length) |
| `gap since to until over usual` | in place of `start` and `end`: the silences of each `by`, a row each. A row for each row after which its `by` wrote nothing for long: `since` holds its time, `until` the time of the next row of that `by`. `over usual`: twenty times the usual time between its rows (the median) and a minute at least, of a `by` of 20 rows or more (what `TABLE overview` lists as silences); `over 10min`: a length |

- The row that ends one is the next that ends, of the same `by`, before another begins.
- `col took = ended - began` is empty where it did not end.
- Of a `start` and an `end`, the other columns are those of the row that begins (`began.COLUMN` too; so is the K of `same K` asked by its row: where the row that ends it is of another K, SR326 says so); a `col` of the pair by a name that row has is the pair's (`col exitCode = ended.exitCode`), and the row's stays `began.exitCode`. Shown: `by`, the two times, its `col`s
  (`show *` for all). A table made from the pair shows the same, and what it calculates itself.
- `where`, `sort`, `top`, `show`, `hide`, `total`, `check`, `warn`, `mark`, `note "…"` as under a table. Its `where` is
  asked of its rows, as its `col`s are: `where took > 5min`, `where ended is empty`, `where none(succeeded after this
  same file)` (after it ended), of a run `where count() > 3`. Which rows it is made from is said before it: a pair
  from a `subset` of them.
- The name of an end is its row: its time as a value, and after a point a column of that row,
  anywhere in the book. `ended.message`, `ended.at` are of the row that ends it (empty where none
  does): `col secs = ended.elapsedSeconds`, `{{ first(jobs where jobId = "a1").ended.at }}`,
  `first(jobs at this.time).ended.message`. `began.COLUMN` is of the row that begins it, the pair's
  own row. (A part of the time goes first: `ended.date`.)
- Ends with nothing begun before them are in no row, and are counted (SR262).
- Of one writer of a table of several: a pair from a subset of its rows, `subset game where file = "game_log"` under all,
  `pair active from game` (no `file = …` in each condition). What was written in the very second a row ended (an
  exit code a line before its end): `col crashed = any(game where message has "exit code -1" at this.ended)`, not
  `around … within 1s`.
- Of a `gap`: `since.COLUMN` is of the last row before the silence, `until.COLUMN` of the row after it
  (`outage.since.at`, `outage.until.at`, `outage.until.version`). The
  longest of a writer, named: `mark outage = largest(silences where writer = "…", length)` with `col length =
  until - since` under the pair; then `count(all where … during outage)` (its two lines are not in it),
  `after outage` (from the line that ended it on; since it fell silent: `after outage.since`).
- **Empty for a row that is not there is no gap in the data, and stays empty through `-`, `/` and what is made
  of them**: the end of a pair's row that has not ended, `next(…)` and `prev(…)` at the edge, `first(…).col` of
  no row. `col took = ended - began` is empty on such a row, and so is `took / 1min` read from that column, as
  `(ended - began) / 1min` is: write no `?? 0s` there (a false 0 goes into `avg` and `min`). Compared, it is
  still an error (`took > 1min`; in a `where`, that row is not chosen), and `sum`/`avg` over it SR306; `max`,
  `min` and `median` pass it by.

### 3.10 `compare`

Two tables that should agree (invoices and payments, the ledger and the bank, yesterday's export
and today's), row against row:

```
compare reconciled from invoices with payments on invoiceNo = num
  except remarks
  same amount = paid within 1円
  col diff = paid - amount
```

- **Rows**: each row of the first beside the one row of the other that holds the same in the `on`
  columns (`on A`: one name in both; `on A = B, C`: several), and the rows of either that have
  none, alone. Rows that hold the same are paired in their order, one with one: two payments of one
  sum on one day go with two entries, and a third is alone. Many rows for one (payments in parts)
  are added up first: a pivot by the id, and the compare with that.
- **Columns**: `state` (`same`, `differs`, `only in invoices`, `only in payments`), `differs` (which columns:
  `amount, customer`), then the columns of both, the other's beside the one it is held against (`payments.customer`
  where the name is taken; `with payments as bank`: `bank.customer`).
- **Held against each other**: every column the two have by one name, but the `on` columns and
  those `except` names; `same A = B`: two of different names; `within 1円`, `within 3d`: how far
  apart the two may be. Two empty cells are the same. The report says what was held against what,
  and what only one of the two has.
- **It is a check of the book**: it holds when every row is `same`, and says how many are not, by
  kind and by column. `where` under it says which rows it lists (`where state != "same"`), not
  which are compared.
- `col diff = paid - amount` is empty in a row of one table alone. `sort`, `top`, `show`, `hide`,
  `total`, `check`, `warn`, `mark`, `note` as under a table; tables and pivots are made from it
  (`pivot breakdown from reconciled`, `rows state`; `count(reconciled where differs has "amount")`).


### 3.11 Rows in time: `after`, `before`, `during`, `at`, runs

Conditions of the rows by the table's time, in the brackets of an aggregate and at the end of a `where`.

| written | the rows |
|---|---|
| `first(TABLE where … after ROW within 2min)` | the conditions (`where`, `after`, `before`, more with `and`) in any order, then `sort`. `after ROW same file`: of that row's file (`after spot.time same file`, `after this.ended same file` too: of the row that time is of). Of any aggregate: `sum(T.ms after ROW within 5s)`. `after` a row of a pair or a pivot is after its end (after it began: `after ROW.began`); of a line of a log, after that line: of its very time, the lines below it in its file (other files' are `at ROW`, SR289) |
| `any(TABLE where … around ROW within 100ms)`, `count(TABLE around this.time within 1s)` | (and a `subset`'s condition) of the rows no further than that from a row or a time, before it or after it, those of its very time among them (so in a column of TABLE itself, this row too). From so long before to so long after, `around this.time before 2s after 5min` (either alone: the other is none), as a question's `around`. The moments as a table's `where` takes them (3.4): several, `around A, B within 1s`, the rows of a table, `around crashes within 1s`, `around (jobs where ended is empty).began within 1s` |
| `any(TABLE where … after ROW within 1 rows same file)`, `around ROW within 3 rows`, `around ROW before 1 rows after 5 rows` | how far **in rows**: the very next row, of its file. Counted along TABLE (a subset: the table it is of), `same K` among those alike ROW; the rest of the condition is asked of the rows found. From a row, not a time; of several, `around failed within 3 rows` |
| `count(TABLE where … during ROW)`, `last(TABLE during ROW)` | of the rows written in the time a row of a `pair` or a pivot stands for, first line to last, both of it (not ended: until the pair's next begins, else without end, nothing `after` it; a silence, `gap`: between its two lines, neither of it). `before`, `during`, `after` a row share out the times. Of the row a column is on: `during this` |
| `count(all where failed during prevLogon to cameBack)` | from one row or time to another, both of it: from when the first began (a row of a pair or a pivot) or was written to when the second was over, a line written in the very second of either among them (`after A before B` is between the two, neither of it). Rows, times (`during 2026-11-18 to 2026-11-19`: two whole days), or places (`during "app.log:120" to "app.log:480"`). A name for such rows: `subset whileDown where during firstDrop to cameBack` under all, then `count(whileDown where failed)` |
| `first(TABLE where … after ROW to next)` | from when the row was over until the next of its `by` begins (a `by` that begins once, a job id: the next row of the pair): what came after a job ended, before the next (`during ROW to next`: from its start, ended or not). **Of a row of any other table** (a line that says a restart, a deploy: `subset stopped where …`): until that table's next row, with no end after its last: `col startCount = count(all where kind = "start" during this to next)` under stopped, `after this to next` without the row itself. The next of each writer's: a pair, `by file` with `end ended = next` |
| `first(active at outage.since)`, `count(jobs at this.time)` | the rows a time is in: of a `pair` or a pivot, those going on then (a row written then would be `during` them); of another table, those of that time. A time, or a row by its time; no `within` |
| `where level >= "Warn" during outage`, `where after restart before startFailed` | `after`, `before`, `during` and `at` at the end of any condition (or alone): a `where` under a table or a pivot, and of a question, `agent show time, message after restart before startFailed` (there beside `where`, in any order). A row by its place, in quotes as a text is, in a formula and a question alike: `after "Agent0.log:37245"`, `all around "Agent0.log:37245" within 30s`, `all at "Agent0.log:37245"` (the row whole; of a pivot or a pair, the row it is in). So too in the line of the book that bookmarks it, `mark at "Agent0.log:37245"` |

- **A time that is empty** (`before this.following` on the last row, `following = next(time)`): a count or a sum is SR306, not 0, for which
  rows those are is not known: `after this to next`, or `this.following ?? TIME`. `first`, `max` are empty.
- **Runs**: `runs(time gap 5min)` is which run of rows this row is in, 1, 2, …: a run ends where 5 minutes
  pass without a row; `gap usual`: where long against how often they are written (as a pair's `gap … over
  usual`). `runStart(time gap usual)`, `runEnd(…)`: whether the row is the first, the last of its run.
  - Between the brackets, after the `gap`: `where …`, of those rows alone (the others are in no run: empty); `by writer`, the rows of each
    writer apart (`runs(time gap 5min where writer = "A")`, `runs(time gap usual by writer)`).
  - Each writer's runs, beside other keys: `by writer, stretch = runs(…)` in a question, `rows writer, stretch = runs(…)`
    of a pivot (of each of their groups). The runs of every row, split by writer afterwards: a column of
    the table, `col stretch = runs(time gap 10min)`, which is of all its rows, then `rows stretch, writer`.
  - A `where` of a question or a pivot chooses rows and changes nothing a window reads: under one, a window
    says which rows or is refused, `runs(time gap 10min where writer = "Svc")` (those kept) or
    `runs(all.time gap 10min)` (every row). So do `prev`, `next`, `changed`, and an aggregate naming no
    table in what a question shows (`last(all.version before this)`).
  - **The runs themselves, a row each, are a `pair` of `run`** (3.9): the times a service ran, how many times
    something failed. `runs(…)` is for a key beside others (`by version, runs(…)`), `runStart` for a condition.
  - The times it was down, between them, in that pair: `col idleBefore = began - prev(ended by writer)` (from the
    end of the run before; empty for the first). `{{ active }}` in a page says when it wrote and how long it
    had not (which is "down" only of what writes all the while it runs). Whether a row falls in one of
    them: `any(active at this.time)`.

## 4. Types and expressions

Types: `int`, `number`, `text`, `date`, `datetime` (`2027-01-31 10:24:19`, or as a log writes it, `2027-01-31T10:24:19.09+09:00`), `timespan` (a length of time: `1:30:00`), `yearMonth` (a month of a year: `2027-01`; what `day.yearMonth` makes, while `day.month` is 1 to 12), `bool`, `level` (a log's, as `level()`), `%`, a unit (`cm`, `円/人日`: below), or the name of a table with one key column (the cell then names a row of it). A column
without a type takes the narrowest one all its cells fit (a number, a date, a time, a month, else
text: cells written `10%` or `0:01:30` are a share and a length of time only when the column is typed, `: %`, `: timespan`).

- **A column of a file that writes its times another way** says how after the type, in quotes, as a `format` says it after `datetime` and `datetime(t, "…")` takes it: `col moment : datetime "M/d/yyyy h:mm:ss tt"` (`12/17/2026 9:05:00 AM`; days, `col day : date "dd.MM.yyyy"`): the column itself is then a time, no second column made of it (moved to the book's `zone` as any time is). Numbers counted from 1970-01-01 00:00 UTC (Unix time): `col timestamp : datetime unixms` (milliseconds; `datetime unix`: seconds), told by the clock of the book's `zone`, UTC's when none is said. `soro_inspectFile` writes these lines.

- Numbers: `80000`, `4_000_000`, `1.5`, `400万`, `2億`, with the unit right after: `400万円`,
  `80000円/人日`, `10%`. **No commas in numbers.**
- `2027-01-31` is a date and `2027-01` a month: numbers are subtracted with spaces, `2027 - 1`.
- Text is `"…"`; a text with a quote in it stands between backquotes instead, as written, `` `Started "C:\x.dll"` `` (a backquote in it twice). Also `true`, `false`, `empty` (the value of no cell: `if(A > 0, A, empty)`). Whether a cell holds nothing is asked with `is`: `ended is empty`, `ended is not empty` (never `= empty` or `= ""`).
- Operators, loosest first: `??`, `or`, `and`, `not`, `= != < <= > >=` with `is empty`, `has`, `in (…)`, then `in UNIT`, `+ -`, `* /`, `^`.
- Names: a column of the row, a `value`, `TABLE["key"].COLUMN` (one cell; the brackets take
  expressions, so `budgets[month, account].budget` works too; a pivot's row alike, of its `rows`, a calculated one too:
  `serviceActive["Acme.Service.Host", "25.10.19.0"].earliest`; with no key, `first(active).ended`), `COLUMN.COLUMN`
  (from a column typed as a table to a column of the row it names). How a time and a length of time are said in a text: 3.5.
- Functions: `if(c, a, b)`, and with more ways a condition and its value each, the last what is left: `if(level has "err", "Error", level has "warn", "Warn", level)`; `round(n, digits)`, `floor(n, step)` (the multiple of the step at or below it: `floor(length, 10cm)`, `floor(took, 100ms)`; of a time, the start of its slot from midnight: `floor(time, 5min)`, a step a day is a whole number of; a day or more: `.date`, `.week`, `.yearMonth`), `ceil(n, step)` up (`ceil(qty, 12個)`), `round(n, step)` the nearest (`round(amount, 100円)`: a step has a unit or is a length; a plain number is digits, and `round(amount, 10)`, ten digits that change no row, is said: SR328), `abs(n)`, `mod(n, by)` (what is left of n divided: `mod(17, 5)` is 2; of the sign of `by`, as Excel's MOD). A calculator's: `sqrt(x)` (the root of m2 is m), `x ^ 2`, `x ^ 0.5` (before `*` and `/`; `-x ^ 2` is -(x ^ 2)), `pi()`, `exp(x)`, `ln(x)`, `log10(x)`: `value g = 4 * pi() ^ 2 / slope`, `value correlation = covariance / sqrt(var(t.x) * var(t.y))`. (A number is shown rounded: in a book four digits after the point, more of a small one; asked alone, ten significant digits. `text(x, "0.000")` says how many.) A number counted from 1970 made a time in a formula: `datetime(n, "unixms")`, `datetime(n, "unix")` (a column of a file is typed instead, `: datetime unixms`).
- Texts within a text, large and small letters alike: `message has "timeout"`, `message starts "Started "`, `message ends ".dll"`, each with `not` (`message not has "Heartbeat"`). `has` finds a part of a word too (unlike KQL's `has`), but a number as one of its own, no digit or letter a–z beside it: `has "429"` is not in `14290ms` nor in an id `c429c9`, `has "exit code 1"` not in `exit code 1073807364`. `starts`, `ends` go letter for letter (`exitCode starts "-1073"`, `state starts "5"`). A short word as a word of its own, no letter beside it: `message has word "id"`. Of several, in parentheses, saying which: `message has any ("timed out", "refused")`, `has all ("a", "b")`, `message not has any ("Heartbeat", "Connect timed out")` (none of them); a list alone, `has ("a", "b")`, is refused. The message of a log holds the lines under its row too (a stack trace): `firstLine(message) has "429"` asks the row's own line alone.
- One of several: `level in ("Error", "Warn")`, `level not in ("Info")`. Levels are texts:
  Warn and above is `level >= "Warn"`: two levels are compared by how grave they are (Trace, Debug, Info, Warn, Error, Fatal), not by their letters, and are listed so (`across level`, `sort level desc`, `max(level)`: the gravest). The level as `level()` writes it: `"Warn"`, not `"WARNING"` nor a bare `Warn`.
- One row of a table: `first(TABLE where …)`, `last(…)` in its order, `largest(TABLE where …, COLUMN)`, `smallest(…)` by a column (3.8); by the table's time, the rows after or before a row or a time, `first(all where level >= "Error" after spot within 2min)` (3.11). A column holds such a row, found once: `col following = first(all where level >= "Error" after this.time within 2min)`, then `following.time - time`, `following.message`, `following.at` (where it is written); a `mark` gives one a name (3.6). A finding quotes a row so, not by hand. Empty when no row holds it. The row that holds what this row holds, `same`: `col app = first(edge where func = "Installing" same appId).displayName` (the name an id goes by, from the line that says it; of this table or another). Within the `where`, a name alone is a column of the row looked at, and the row asking is `this.` (below) (`appId = appId` is refused).
- A condition said once, used again: a subset, `subset agentTimeouts where source = "agent" and exc = "System.TimeoutException"` under all, then `count(agentTimeouts)`, `pivot … where agentTimeouts`, `{{ agentTimeouts }}`.
- Values put as others (`OK` as `succeeded`): `if(state = "OK", "succeeded", state = "NG", "failed", state)` (the levels of a log, however written: `level(levelText)`); many, or kept: a table of the pairs and `join` on it. A name by the words a text holds (a topic, a product): a table of words and names, and the first of its rows whose word the text holds, `first(topics where this.input has term).topic ?? "other"`. The first row that fits, as they are written, says the name; a name of several words has a row for each:
  ```
  table topics
    col term : text
    col topic : text
    - .lys, Lily#
    - LilySharp, Lily#
    - .shosa, Shosa
  ```
- Parts of a date, after a point: `day.year`, `day.month` (1 to 12), `day.day`; of a month, `month.year`, `month.month`. `day.yearMonth` is the date cut at its month (`2027-01`): group rows by it, not by `.month`, which puts January of two years together. `day.week` is the date cut at its week, the Monday it begins with (`2027-01-04`, a date): `rows week = time.week every week`. `day.weekday` is the day of the week by its name, `"Mon"` to `"Sun"` in every language, ordered Mon to Sun (`time.weekday >= "Sat"`, `by time.weekday`; a pivot's `rows dayOfWeek = time.weekday every day` has all seven, a day of no row 0); a text that is no day is refused.
- Working days: `workday(day, 3)` (as WORKDAY), `workdays(began, ended)` (both counted), `isWorkday(time)`; off are `weekend Sat, Sun` (so when not said) and the dates of `holidays daysOff` (both under `book`), none guessed.
- Parts of a date and time (`datetime`): `time.date` (its day: group rows by it), `time.hour` (0 to 23), `time.minute`, `time.second`, and the parts of its date (`.year`, `.month`, `.day`, `.yearMonth`, `.week`, `.weekday`). It is compared with another and with a date (`time < 2027-01-31T10:30`), and one less another is a length of time (below). One day: `time.date = 2026-12-04`; several: `time.date in (2026-12-04, 2026-12-05)`; a span: `time >= 2026-12-04 and time < 2026-12-11`. Its zone (`Z`, `+09:00`) is left out; where a `zone` is said, the time is moved to it (3.3).
- A length of time (`timespan`): what a date or a time less another is (`ended - began` → `1:30:00`, `3d 04:00:00`). It is not a number: write one as `250ms`, `90s`, `10min`, `1.5h`, `3d` (a column of lengths written so, or as `0:01:30`, is `: timespan`), and take its number with `.milliseconds`, `.seconds`, `.minutes`, `.hours`, `.days` (all of it: 90s is 1.5 minutes). `took > 10min`, `received + 3d` (a date), `began - 90min`, `took * 2`, `took / 2`, `a / b` of two lengths (a number), a number over a length is so many a second (`count(burst) / (last(burst).time - first(burst).time)` → `142 1/s`; `in 1/min`), `sum`/`avg`/`min`/`max` of them. A part follows a bracket or a call as it follows a name: `(ended - began).minutes`, `max(time).date`. A CSV column is read as lengths only when typed `: timespan`.
- Aggregates: `sum`, `count`, `avg`, `min`, `max`, `median`, `product`, `countNumbers`, `countDistinct` (different values: on how many days, `countDistinct(day)`), `list` and `listDistinct` (the values themselves in one cell, a comma between: every one, or each once, `listDistinct(version)` → `2.1, 2.2`; in the order of the rows, or `list(id sort took desc)`), `stdev` and `var` (of a sample), `stdevp` and `varp` (of all there is), and for one of the values: `only` (the one value the rows hold, the version of a run, `only(version)`; rows that hold two are said, SR307), `first` and `last` (by the order of the rows, past empty cells, `first(logs.version)`; `last(version sort time)` by a column's; of texts `max` goes by the letters, `"25.9.0"` above `"25.10.0"`), written `sum(EXPRESSION where CONDITION same COLUMN, …)` (`count(TABLE where …)`, a table named alone: its rows; `count()`, of this table or a pivot's group; in a formula of a row a name is the row's column first, and a table of that name cannot be said there: SR209). **Between the brackets of an aggregate, a name alone is a column of the rows it goes over or a name of the book (a value, a mark); the row the formula stands on is `this`, and its column `this.COLUMN`**: `sum(amount where month <= this.month)` (a running total), `count(sessions where time < this.began)`, `largest(priceList where minQty <= this.qty, minQty).price`; in the time too (`after this.began`), and the row itself, `during this`. Only `same` names a column of both (`same month`). Outside an aggregate there is no `this`; the row asking that one is `this.this`, never `TABLE.COLUMN`:
  - `avg(trial1, trial2, trial3)`: given two values or more, an aggregate (`sum`, `avg`, `min`, `max`, `median`,
    `stdev`, `stdevp`, `var`, `varp`, `product`, `countNumbers`) is of those values of the row, as a calculator takes them:
    what is empty is left out (a measurement not made), and `countNumbers(…)` says how many were there; none at all is
    empty. A measurement to leave out is made empty first: `if(miscounted, empty, trial2)`;
  - `avg(price weight qty)`: each row counts for as much as its weight (the sum of price × qty over the sum of qty), `weight`
    straight after what is averaged, then `where`, `same` as ever. Of the unit of the values; weighed by a length of time,
    the average over the time (`avg(load weight took)`). A value or a weight that is empty is said (`?? 0`: that row
    counts for nothing), a weight under 0 refused. Not `sum(price * qty) / sum(qty)`, which says neither;
  - `sum(entries.amount)`: a column with its table's name runs over every row of that table, wherever it is written;
  - `sum(amount)`: in a pivot, the rows behind this row (within another aggregate there too:
    `count(where amount > avg(amount))` compares with the average of the row's group; `avg(entries.amount)`, with
    that of all); in what a question shows, the rows its `where` keeps (`entries show count(), max(amount)
    where account = "sales"`: one row, of those rows together); elsewhere, every row of this table;
  - **`same K` keeps, `by K` divides.** `same month, account`: the rows whose month and account equal this row's; straight after a row, that row's: `after spot same file, wc`, `before last(failed) within 1min same file`. `by`: groups (a question, a pair, `all`), and the rows a window runs over (`prev`, `cumsum`, `rank`);
  - **Over the groups of a table**: the table, what keeps its rows, `by KEYS`, then a comma and what is asked of each
    group, written as a pivot's column is: `max(failed by file, count())`, the most of any file; `only(logs by kind,
    countDistinct(file))`, the one number they all have; `all(T where … by file, any(where denied))`, `all(T by file,
    count() > 3)`, of every group; `largest(failed by file, count()).file`, the group itself. How many groups,
    `count(failed by file)`; those a condition keeps, `having`, the groups' `where`: `count(failed by file having
    count() > 2)`, `any(…)`, `none(…)` (which ask by `having` always). The groups are those of the whole table,
    the same whatever row asks: the rows of this row's own file are `same`, `any(failed same file)`. Of every day, one of no rows too: `all(failed by day = time.date every day,
    count() > 0)`;
  - `count(where version = target)` counts rows, not `count(version = target)`.
- Order: `cumsum(x by account sort month)` is the running total up to this row, `prev(x)` the value on the
  row before (empty on the first), `next(x)` the row after (empty on the last). `next(time) - time`,
  `sales / prev(sales) - 1`, is empty where there is no such row: no mistake, and not 0 (do not write `?? time`:
  it adds a silence of 0 s). A sum says where it begins: `col balance = (prev(balance) ?? 0円) + amount`.
  `sort` and `by` take a column or a formula of the row (`sort time.date desc`, one alone, an empty one last), not `this`.
  With `where`, the rows that count, the row asking need not be one: `next(time where kind = "RES" by
  thread)` is the time of the first answer after this line on its thread; `prev(x where …)` the last before; `cumsum(1 where …)` how
  many up to here. The clauses go `where` and `same` (either first), `by`, `sort`, `last`; what else an aggregate takes comes last, after a
  comma (`percentile(x where … same …, 95%)`, `all(T where … same …, CONDITION)`, `largest(T where …, until - since)`). `rank(by dept sort amount desc)`: where the
  row stands, 1 the largest (no `desc`: the smallest), the same place for the same value (1, 1, 3), none for empty. `avg(sales by account sort month last 3)`: of this row and the two before it (a moving average), empty on the first two.
  Within an aggregate of a pivot, or of a question grouped by `by`, a window is of the rows of the
  group, as in a table of those rows alone: `col longest = max(next(time) - time)` under `rows writer` is
  each writer's longest silence (the lines of the other writers between its own are not there): in any
  aggregate, of the rows it counts. Of a row, of the rows of its table (above, Runs).

Units are calculated: `人日 × 円/人日` is `円`, and `円 + 人日` is an error. A power of a unit is written
`m2` or `m²`, `m/s2` or `m/s²`: so no unit's name ends in a
digit. `x ^ 2` of a number in m is in m², `sqrt` of it in m again. **Seconds are a unit**: `col duration : s`
(`ms`, `min`, `h`, `d` too) is a column of numbers, shown as `16.74 s`. Such
a number is the length of time it is wherever it meets one or a day (`duration > 12s`, `began + duration`,
`timespan(duration)`), and a length of time is its seconds among numbers of units: `distance / (ended - began)` is
in m/s, `(ended - began) ^ 2` in s². As a number of seconds: `col T = ended -
began : s`. Lengths of time and numbers in these units are compared and ordered by their seconds (`ms < min`, `max`, `rank`, `sort`), a sum of no rows being no time (`sum(took where …) < 5min`); two units are not added, `s + ms`: `timespan(a) + b`. A unit is changed into another of its kind with `in`: `length in m` (cm to m), `duration in s`, `(ended - began) in min`, a share as a percentage `count(A where …) / count(A) in %`; it binds looser than `+` and tighter than a comparison (`length in m > 0.5m`). **A unit is said before it is written**: Soro knows the SI's units with their prefixes, the litre and the words of time; any other is a line at the margin, `unit 円` (unsaid, it is refused: `: 園`), with how many of another it is where `in` is to turn it, `unit 人月 = 20人日` (`unit 万円 = 10000円`, for a sum `in 万円`). A type checks a unit and does not change it: `col L = length : m` of a column in cm is SR302. Numbers are decimal:
0.1 + 0.2 is 0.3.

## 5. Pivot

```
pivot profitLoss from entries
  rows month
  across account
  cell sum(amount)
  col margin = sales - cost
  total cell, margin
```

- `rows COLUMN, …`: a row for each value (of a column naming a table, each of its rows). With two or more columns, the combinations the data has rows for are listed (in
  reports, answers and the preview), and they are its rows wherever it is read by them (`count(PIVOT)`,
  `all(PIVOT, …)`, `min(PIVOT.n)`, a table or a pivot made from it); to see one with no rows as 0, spread a
  column with `across` (by its key it is still asked: `PIVOT["a", "x"].n` is 0). It is the key.
  `rows day = time.date` (and `across hour = text(time, "HH")`), as a question's `by`: calculated
  in the source (its grid shows it too); without a name it goes by what it is of (`rows time.date`: `date`). `rows day = time.date every day`
  (or `rows week = time.week every week`, `rows month = time.yearMonth every month`, and slots of a length: `rows stretch = floor(time, 5min) every 5min`, `rows bucket = floor(took, 100ms) every 100ms`): every day from the first to the last, a day no row has a row of 0; with `across`,
  each column so from its own first day to its last, and empty outside them (a log that keeps fewer days
  than the others is not at 0 where nothing is left of it). (Of a `col`, a 0 says
  that no row was found, not that the log was being written: of a table of several sources, where one
  of them keeps fewer days than the others, say which source the column is of, at its end:
  `col heartbeats = count(where message has "Heartbeat") of agent` is empty before the first day `agent` has
  a row at and after its last. It does not choose the rows counted: `where` does.)
- `across COLUMN` with `cell EXPRESSION` (the word a view spreads by, too): each value of the column becomes a column holding the cell
  expression over the rows behind it. Leave both out for a plain summary.
- `col NAME = EXPRESSION`: one value for the row. An aggregate runs over all the rows behind the
  row, so `col rowTotal = sum(amount)` is the row's total. The spread columns are names: `sales - cost`.
  A spread column whose name is not a name (`2027-01`) is shown and totalled but cannot be used in a
  formula.
- `where CONDITION` is of the source's rows, before they are grouped. To keep groups by what they come
  to, a table of the pivot: `table busy from byFile`, and `where n > 10` under it.
- `total cell, …`: `cell` stands for all the spread columns.
- Type a column as a table (`col account : accounts`) and the pivot has a row or a column for every row of
  that table, in its order, even when no data uses it yet. Do this for `across`, so a formula like
  `sales - cost` does not lose a name when a month has no cost.

## 6. Views and charts

They show tables that are already calculated; they calculate nothing themselves.

```
view byMonth from monthly    chart cumulativeTrend from monthly    chart amountByRole from byRole
  across month                 kind line                             kind bar
  show actual, budget          y cumulative                          y amount
                               by account
```

- `view NAME from TABLE`: `across COLUMN` is one of the table's key columns (the table needs two
  or more); each of its values becomes a group of columns, one for each column under `show`. The
  rows are what is left of the key. A pivot spreads one value; a view shows several side by side.
- `chart NAME from TABLE`, and under it `kind KIND` and `y COLUMN, …`, both said. `kind` is one of `bar` (bars side by side), `barh` (bars lying, the names down the left: for long names, or many), `stack` (bars
  one on another: parts of each whole), `hist` (how many rows have a value of `y` in each bin, `bins 0.05s`
  wide; left out, a width is found), `line`, `area` (a line with what is under it filled) and `pie`
  (the parts of one whole: one `y` column, a slice for each row, no `by`; what is below 0 has no
  slice, and is said). The other lines under it are the same for every kind: `y COLUMN, …` the numbers drawn (`y *`: every column of
  numbers, those a pivot spreads `across` too; one mark for each
  row of the table, in the order it lists them: a pivot's `sort` and `top` too), `x COLUMN` what they are drawn along (left out: the key), `by COLUMN` one
  series for each value of that column, of one column drawn. Chart a pivot, not raw rows: at most
  500 places along the bottom are drawn.
- Over a column of numbers (`x conc`), a `line`, an `area` and a `scatter` are drawn with each place
  where its number is (0, 0.5, 1, 2 are not one beside the next), and over days, times or months
  where each is in time (a day with no row is a gap); bars, and names, stand one beside the next. `kind scatter` draws points; `line COLUMN, …` under it draws
  those columns as a line through them; `fit NAME` under it draws the line of a fit (6.1). What the
  chart says of itself: its title after its name, as a page's, `chart curveChart "Calibration curve" from curve` (shown in place of the name), `xlabel "concentration / mg/L"`,
  `ylabel "absorbance"`; `xmin 0` and `ymin 0`, where an axis begins at most (a fit's line goes on to the
  ends, dashed); `legend "measured", "least squares line"`, what each thing drawn is called, in the order of `y`,
  then `line`, then `fit`; `error err` (± bars, one for each of `y`); `xlog`, `ylog`.

  ```
  chart curveChart from curve
    kind scatter
    x conc
    y absorbance
    fit curve
    xlabel "concentration / mg/L"
    ylabel "absorbance"
  ```
- `colors NAME` and `style NAME`, under `book` for every chart or under one: the colors (`standard`,
  or a set of Kakiwari's, `paper`, `ocean`, …) and the shapes (`standard`, `soft`, `sharp`, `fine`).
  Leave both out unless the user asks for a look.
- In what you read back (`soro_readBook`, `soro check`), a chart is its numbers as a small table:
  check them as you check any other. Of a chart of more places than are shown, those of the
  largest numbers, in the chart's order, with what the rest are ("the other 480 are 0").
- A text quotes a chart by its name, `{{ cumulativeTrend }}` on a line of its own (a page under the sentence
  the chart shows): the preview draws it there. Read back, and written out as Markdown, it is a
  line `**chart: NAME** (line, 円)` and the numbers under it.

### 6.1 `fit`: a straight line through the rows

A calibration, a pendulum, anything measured against something else: the line nearest the points
(least squares), with its slope, intercept, correlation and their errors. Do not write the sums of
x·y and x² by hand, nor `var`/`stdev` to make a slope: write a `fit`.

```
fit trend from pendulum
  y periodSq            // a column, or a formula of the row: y period ^ 2
  x L

value g = 4 * pi() ^ 2 / trend.slope
value gError = g * trend.slopeError / trend.slope
check trend.r > 0.999
```

- What it gives, after a point: `.slope` (in the unit of y over that of x: s²/m), `.intercept` (in y's
  unit), `.r` (the correlation of the points), `.r2`, `.n` (the rows it is made of), `.skipped`,
  `.slopeError`, `.interceptError` (standard errors; empty of two points, where nothing is left over
  to tell them), `.xMin`, `.xMax`. `NAME.at(X)`: the line's y at an x; `NAME.xAt(Y)`: the x where the
  line is at a y (a sample's concentration read off a calibration line); `NAME.xAtError(Y, M)`: the
  standard error of that x, Y the mean of M measurements (1 if left out), the line's own uncertainty
  in it; `NAME.inRange(X)`: whether an x is among the points (as SR309 tells). What is given is checked
  for its unit: `trend.at(2)` of a line in m is SR302 (`trend.at(2m)`).
- `NAME` alone is the line in words, `periodSq = 4.031 s²/m × L + 0.00014 s² (r = 0.99996, n = 9)`:
  `{{ trend }}` in a page; `{{ trend.slope }}` for one number.
- Under it, when wanted: `where CONDITION` (only those rows), `through origin` (no intercept is found:
  when theory says the line goes through 0, 0), `weight EXPRESSION` (how much each row counts:
  `weight 1 / (err * err)`), `by COLUMN` (a line for each value: `byDevice["A"].slope`, and on a row
  `byDevice[device].xAt(absorbance)` reads the line of that row's own value).
- A row whose x or y is empty is left out, and counted: `.skipped`, and `(…, 1 skipped)` in the line
  in words; `check trend.skipped = 0` says none may be. (A `y` that is a formula of an empty cell,
  `y T ^ 2`, is SR301 as anywhere, not empty: `if(T is empty, empty, T ^ 2)`.) A measurement that is wrong is left out of what
  makes y (`col trial2Used = if(miscounted, empty, trial2)`), or its row with `where`: say why in a
  text.
- One row, every x the same, no row at all: there is no line, SR308 at the fit, and what reads it is
  that error. Of a fit `by` a column, the values that have no line are said in one SR308.
- Asked beyond its points, `.at(X)` and `.xAt(Y)` give the number all the same, and SR309 says which
  column or value asked, how many rows, and the range the line is made of (a sample of 5.2 mg/L off a
  calibration of 0 to 4 mg/L). Say in the report that the number is extrapolated.
- Residuals: `col residual = periodSq - trend.at(L)` under the table.
- Drawn: a `kind scatter` with `x` and `y` of the fit's columns and `fit NAME` under it (6); along a column of numbers the marks are numbers and the unit is in the axis's words (`L / m`, or `xlabel`). Of a fit
  `by` a column, the chart is split `by` the same column.
- To Excel: SLOPE, INTERCEPT, CORREL, RSQ and its errors as formulas, when the fit is of two columns of
  its table (the rows of a `where` and the line of one value of a `by` too); weighted, its numbers.
## 7. Solve

When values are to be found rather than given (what price breaks even, how to share out a budget),
write a `solve` block and call `soro_solve`. Do not try values one after another yourself.

```
value designDays = 10人日
value buildDays = 20人日
value totalCost = designDays * 10万円/人日 + buildDays * 8万円/人日
value profit = (designDays + buildDays) * 12万円/人日 - totalCost

solve allocation
  vary designDays, buildDays
  maximize profit
  subject to totalCost <= 450万円
  subject to designDays >= 10人日
  subject to buildDays >= 0人日
```

- `vary`: values that are numbers written in the book (`value NAME = 10人日`), not calculated ones.
  `vary people : int, price`: a value that must be a whole number (people, machines) says `: int`.
- `maximize FORMULA` or `minimize FORMULA`: one of them, or neither (then values that meet the
  conditions are found: `subject to profit = 0円` is "what makes the profit nothing").
- `subject to CONDITION`: a condition, `A <= B`, `A >= B` or `A = B`, with units as anywhere; a line for each
  (no `subject to` alone with its conditions under it). `<` and `>` are refused: a bound is met at
  the bound itself (of whole numbers, `x <= 4` for less than 5).
- `note "…"` under it: what is asked and why (shown with the solve). Why one condition is there: `// …` after it.
- **A value may become anything, less than nothing too.** Say `>= 0` where that is meant; when you
  forget, the answer is `unbounded` and says so.
- Calculating the book solves nothing: `soro_solve` does, and writes the numbers found into the
  `value` lines. `soro_readBook` shows how every solve stands with the values written (each condition
  with both its sides), so you see when data changed and a condition no longer holds.
- Read the standing it answers with: `optimal` (the best there is: what is asked is linear in the
  values), `as it was` (the values of the book are the answer already), `found` (the conditions are met; or one value that makes one equation hold, where it is not
  linear; `not found` where none was met in the steps taken from the book's value: write a value nearer
  to it and ask again), `infeasible` (the conditions cannot all hold: loosen one), `unbounded` (add the missing
  bound), `not linear` (values multiplied with one another, or in an `if`: Soro does not solve that;
  restate it, or fix one of the values), `wrong` (what to fix in the block).


## 8. Scenarios and tests

```
scenario optimistic              test plan "profit as planned"
  given sales = 1200万円           given sales = 1000万円
  given costRate = 55%             given costRate = 60%
                                   expect profit = 200万円
```

A line each, a word first, as every line of a book: no `given` or `expect` alone with lines under it.

- `scenario NAME` (`"LABEL"` after it: what its column is headed): "what if these values were other ones". Under it `given VALUE = NUMBER` (or a
  formula), a line for each, for values of the book. The book is not changed: every scenario is
  calculated beside it, and `soro_readBook` shows the table `scenarios`: a row for each value that
  comes out otherwise in one of them, a column for the book as written and one for each scenario.
  Write scenarios instead of copying a model or changing the book to see.
- **Rows of a table can be given too**, in a scenario or a test: a line `given TABLE show COLUMN, COLUMN`
  and under it one row a line, `- a, b` (as a table written in the book has its rows). The table then
  has these rows and no others; a column not named is empty. So the formulas of columns are
  tested. It works for a table that reads one CSV
  file (the file is not touched) or is written in the book; give rows to the table another is made from.

  ```
  test twoRows "2 rows come to 100万円"
    given price = 5万円/人日
    given work show task, days
      - design, 10
      - build, 10
    expect grandTotal = 100万円
  ```
- `note "…"` under a scenario (what it is for: said with the table `scenarios`) or a test (why it is tested: said where it fails).
- **Ask inside a scenario or a test**: `soro_explain` and `soro_query` take `in` (the scenario's name
  or the test's) and answer for the book as it is there; a page quotes a scenario's so,
  `{{ g in withOutlier }}`. A check of the book that does not hold in a scenario is said as that
  (SR252, information): do not weaken a check to quiet it. A failing test is reported with how
  the left side of what it expected came out, so read that first.
- `test NAME`, `test NAME "WORDS"`: "with these values the book must come to this". `given …` lines as a scenario's, and
  `expect CONDITION`, a line for each thing that must hold: any condition, as a `check` says one
  (`expect profit = 200万円`, `expect all(items, amount > 0円)`; two numbers are held equal to seven digits). A
  test that fails is an error (SR420). A `check` is about the data; a test is about the formulas,
  whatever the book's own values are. **When you write a model of several formulas, write a test or
  two with numbers you worked out by hand**: they say later whether it still calculates the same.


## 9. What Soro refuses to guess

- **An empty cell is not zero.** Arithmetic on it is an error (SR301), and so is an aggregate over
  cells some of which are empty (SR306). Say what you mean: `specialPrice ?? 0円`, `sum(amount ?? 0円)`, or
  `sum(amount where amount is not empty)`. A sum over no rows at all is 0; of
  the rows `before` a time that is empty it is SR306 (3.11).
  (Not what is empty for a row that is not there, `next` at the edge, a pair's end not ended: empty through `-` and `/`, 3.9.)
- **A lookup that finds nothing is an error** (SR310), naming the row. There is no blank and no #N/A.
- **There is no formula for one cell.** An exception is data: a column that is usually empty, and a
  formula that prefers it: `col price = specialPrice ?? role.price`.
- **One name, one meaning.** A column and a `value` of one name, where a formula of the table says the name, are refused (SR203). A column and a table of one name (a pivot jobs grouped by a column jobs): on a row of a table that has the column, the name is the column, and the table cannot be said there (SR209); elsewhere it is the table. Give one of them another name when both are needed.
- **A whole column is not a value.** `items.amount` needs an aggregate around it, or a row: `items["design"].amount`.
  Of a file's table without a key, a row by its place, as `at` gives it: `all["Agent.log:75177"].message`.

**Written as other languages write it**: `==`, `&&`, `||`, `!`, `<>`, `is null`, `like`, `between`, `'text'`, `count(*)`, `order by`, `limit` are not Soro; each is refused with how Soro writes it (`=`, `and`, `or`, `not`, `!=`, `is empty`, `has`, `>= and <=`, `"text"`, `count()`, `sort`, `top`).

**The order of a question** (`soro_query`, and a quote in a text):
- `by` groups (`errors show count() by file top 5`); it does not sort as KQL's `top 5 by ms` does: `errors sort ms desc top 5`. A key runs by steps as `rows` does (`by day = time.date every day`: a day of no row is 0). `sort NAME desc` after it, by what is shown or a formula, orders the groups; without a `sort`, the groups of the most rows first, but groups by a day, a time, a month or `runs(…)` in that order, unless `top` asks for the largest.
- `show` and `where` are either way round (`errors where status = 401 show count() by file`); a `where` after `by` is of the rows too (`where count() > 1`: said, with the `having` to write).
- A condition of the groups is `having`, after the keys and before `sort`, said of each group: of what is shown, by its name, or of the group's rows, as within an aggregate (`errors show n = count(), longest = max(ms) by file having n > 10 sort longest desc`, `… having count() > 10 and max(level) >= "Error"`).
- A list of rows is sorted by a column, a name `show` gives, or a formula (`sort len(msg) desc`); `show *` is every column.
- Several in one call, a `;` between (`logs show n = count() by level; jobs where took > 10min top 5`). `check EXPRESSION` (or `check NAME`) asks a claim as `{{ check … }}` holds it: ✓ or ✗, and the rows it is not so of.

The same mistake on every row is reported once for the column, with the first row and a count.
A cell that only read a failed cell shows `#SR…` and is not reported again: fix the first.
