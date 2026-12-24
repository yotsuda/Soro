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
   `check 明細["設計"].金額 = 96万円`. State what must hold: a total against a budget, parts
   against their sum. A check that fails shows both sides and every name in it.
5. **Change data** with `soro_editRows`, by key. Change the book with `soro_proposeBook` and
   `edits`: a list of `{ "old": "…", "new": "…" }`, each `old` copied from the book as it stands
   and standing there once (`"all": true` for every place); `{ "block": "page 所見", "new": "…" }`
   puts `new` in the place of a whole block, named by its first line (`check 名前` too);
   `{ "rename": "窓", "new": "起動の窓" }` renames a value, mark, check or table wherever the book
   says it (`{{ }}` too; not in `復帰の窓`); `new` alone adds it at the
   end (a page, before the tables). `show: "findings"` answers a small edit with the findings and
   the lines of the pages that are new. Ask a question without changing anything with `soro_query`.
6. **Hand it on** with `soro_export`: an Excel workbook in which every calculated column, pivot
   and check is a formula over the columns by name, so whoever gets it can change a number and see
   it calculate. It names any column it had to write as values (`cumsum`, `prev`, an aggregate of a
   formula: give that formula a column of its own first). With `tab`, one tab alone for someone
   without Soro: a page as Markdown, what it quotes put in (the answer gives it as written, to
   send on as it is), or as a PDF or a Word document to hand in (`output` ending in `.pdf`, `.docx`) or HTML (`.html`);
   a table or a view as CSV.

## 2. A book

```
// items.csv: 品目, 役割, 工数, 特価
book "保守見積"
  note "2027 年度の保守契約"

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
  col 工数 = sum(工数)
  col 金額 = sum(金額)
  col 割合 = 金額 / sum(明細.金額) : %

check 明細["設計"].金額 = 96万円
check sum(明細.金額) * (1 + 税率) <= 予算
```

A keyword starts every line. Lines under `book`, `table` and `pivot` are indented by two spaces.
The order of lines does not matter: a formula may use a table written further down. `//` starts a
comment.

## 3. Lines

Every line a book has, a line each. What a line says at length is in the part named after it
(3.1 to 3.11, below the two tables).

At the left edge:

| line | meaning |
|---|---|
| `book "TITLE"` | the title, if any; `note "TEXT"` under it: what it is for |
| `value NAME = EXPRESSION` | one value: a rate, a budget; or a row, `first(TABLE where …)`: 3.6 |
| `table NAME from FILE.csv` | reads a file: 3.1 |
| `table NAME from FILE.log` with `format "…"` | reads a log written as text: 3.2 |
| `table NAME` | a small table in the book, rows `- a, b` under it |
| `table NAME from TABLE` | the same rows as another table, with more columns; with `where`, `sort`, `top`, `join`: 3.4 |
| `table NAME from A, B` | sources of different shapes, one under another: 3.3 |
| `pivot NAME from TABLE` | a summary: section 5 |
| `pair NAME from TABLE` | what the rows of a log begin and end, a row for each beginning: 3.9 |
| `compare NAME from TABLE with TABLE on COLUMN` | two tables that should agree, and a check that they do: 3.10 |
| `fit NAME from TABLE` | the straight line nearest the rows, `y` and `x` under it; `NAME.slope`, `NAME.r`, `NAME.at(x)`: section 6.1 |
| `view NAME from TABLE` | a table laid out across one of its key columns: section 6 |
| `chart NAME from TABLE` | columns of a table drawn, `kind bar` (or `barh`, `stack`, `hist`, `line`, `area`, `scatter`, `pie`) and `y COLUMN, …` under it: section 6 |
| `page NAME` | a tab of text alone, a report of the book: 3.5 |
| `about`, `page NAME` | a text in Markdown on the lines under it, with `{{ … }}` that quotes the book: 3.5 |
| `check EXPRESSION`, `warn EXPRESSION` | must be true (`warn`: a warning, not an error). `check NAME EXPRESSION`: by a name, which it is shown by and a page says, `{{ check NAME }}`. `"LABEL"` after the name (or alone) is shown in its place, for words a name cannot be (no day, count or length read off the data: SR290) |
| `mark at FILE:LINE`, `mark NAME = ROW` | rows bookmarked: 3.6 |
| `mask secrets` | what looks like a secret is not shown: 3.7 |
| `folder "C:/Data/Logs"`, `folder NAME "C:/…"` | the folder every `from` is found in; one of several, by a name (`from NAME "FILES"`): 3.1 |
| `use "common/acme.soro"` | another book's tables, values, checks and marks, as if written where the line stands (not its pages, scenarios, tests or solves): 3.1 |
| `zone +09:00` | the zone the times are told in: those written without one are of it, those written with another are moved to it: 3.3 |
| `times "MM-dd HH:mm:ss"`, `spans "d日h時間m分s秒"` | how a quote says a time, and a length of time: 3.5 |
| `readonly` | no cell is changed from the preview (under a table: that table's) |
| `places NAME N`, `sig NAME N` | a value shown with N places after the point, or N significant figures (`sig g 4`: 9.794 m/s²). Under a table or a pivot, of its columns (`places T 3`: 0.900 s; `sig 濃度 3`: 52.1, 5.21, 0.0350). Shown so, calculated as it is; to Excel as its number format |
| `solve NAME` | values to be found, by soro_solve: section 7 |
| `scenario NAME`, `test WORDS` | the book with other values; what it must come to: section 8 |
| `holidays TABLE`, `weekend Sat, Sun` | the days off that working days are counted by: section 4 |
| `colors NAME`, `style NAME` | the look of the charts: section 6 |

Under `table`:

| line | meaning |
|---|---|
| `key COLUMN, …` | the column(s) that name a row; a repeated key is an error |
| `col NAME : TYPE` | the type of a column of the data |
| `col NAME = EXPRESSION` | a calculated column; `: TYPE` after it checks the result |
| `hidden col NAME …` | as `col`, not shown (not of a condition: `subset`) |
| `subset NAME where CONDITION` | the rows it keeps, by a name: `where NAME` of a row; the rows, `count(NAME)`, `first(NAME).at`, `{{ NAME }}`. A `subset` further in, under it: of its rows. `marked subset NAME …`: starred too |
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
| `zone +09:00`, `time COLUMN` | the zone of its times (3.3); the column it goes by time with, where not the first of times (3.6) |
| `mask COLUMN`, `mask secrets` | kept out of whatever is shown: 3.7 |
| `stripes blue` | the shade of every other row in the preview (gray, blue, green, orange, violet, off). Under a view too, not a pivot |
| `- a, b` | a row of an inline table: the key columns first, then the `col` lines without a formula, in order |
| `note "TEXT"` | what the table is; indented under a `col`, what the column is |

- A column shown or hidden is still calculated with.

### 3.1 Files

| the file | the table |
|---|---|
| CSV (`.csv`, `.tsv`, `.tab`) | `table NAME from FILE.csv`: its encoding and separator are found |
| a CSV file without a line of names | `names A, B, C` under it: the first line is then a row |
| a CSV file whose names a formula cannot write (`長さ(cm)`, `unit price`) | `col 長さ from "長さ(cm)" : cm` under it, a line for each such column (not `names`: the first line stays the names) |
| several with the same header | `from runs/*.csv`, or a list (`from A.csv, "a b.csv"`: in that order, a quote holds one) |
| the files themselves, read or not (a program's binary logs) | `each file` under `table 未読 from "*.bin"`: a row for each, `file`, `size` (bytes), `modified`; nothing in them is read |
| files in a zip, or packed with gzip | a zip is a folder: `from "case.zip/logs/*.log"`, `from "*.zip/**/*.log"`; a `.gz` is the file it holds: `from "app*.log*"` reads `app.log` and `app.1.log.gz` as one. Read only. Rows are named in it (`case.zip/logs/Agent.log:120`) |
| a sheet of a workbook of Excel (`.xlsx`, `.xlsm`) | a workbook is a folder of its sheets: `from "成績.xlsx/課題1"`, `from "*/成績.xlsx/課題1"`; of one sheet, `from 成績.xlsx`. `range B3:F40` under the table says which cells (`range B3`: to the last held), past a title over the table (refused without it) and a row of totals. A cell is what Excel shows (a formula's value, a date by its format). Rows are named by their row of the sheet (`課題1:7`). Read only; `soro_inspectFile` writes the `range` |
| a database (SQLite; LiteDB 5); a Windows event log (`.evtx`) | a folder of its tables (`from "History/urls"`, rows by rowid); the table of its events (`tasks:logs2`). Read only |
| all the files a pattern finds but for some | `from "*.txt" except cef, overlay, "runprocess_log.txt"` (`col 元 = stem()` says which); a name alone is a table of the book, whose files are left out; a file or a pattern in quotes. A kind of file with columns of its own is a table of its own, left out so |
| rows of JSON (`.jsonl`, `.ndjson`, `.log`: an object on each line; `.json`: an array of objects) | `table NAME from FILE.log`: each object a row, its keys the columns (`outer_inner`); an array, or an object whose keys are data (ids, paths), is one column of its JSON text (`has`/`match`); text before a line's `{` is left out. `each message_content` under the table: a row for each item of that array (one called file, `each "file"`), the rest of its row with it, the item's keys its columns `message_content_type`, … (no items: one row). `lines "PATTERN"`: those lines alone (`"^(?!.*Heartbeat)"`: without the word). Rows are named by file line (`log.jsonl:53`). Read only |
| one object of JSON over several lines (`.json`: settings) | a row for each value in it, at its line: `path` (`Sinks[0].Name`), `key` (`Name`), `value`. `{{ first(採取 where path = "Helper.Elevated").value }}` |
| columns at fixed places | `table NAME from FILE.txt` with `widths 8, 22, 6` under it. Read only |
| a log written as text | `format` or `pattern` under it: 3.2. Read only |

- **`widths`**: each column that wide in places of the line (a full-width letter takes two), the
  last taking what is left. The first line names the columns, or `names A, B, C` does. Empty lines
  and lines that only rule the table off (`----`) are no rows.
- **Where the files are**: `*` and `?` within a name, `**` for any folders below
  (`from Logs/**/*.log`). A path in quotes is as written (spaces, a drive):
  `from "C:/Data/Logs/*.log"`. The book need not stand beside the data. In quotes a name is a file
  whatever its ending, or with none (`from "messages"`, `from "app.log.1"`), read by the `format`
  under it.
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
  Without the `?`, no file found is an error (SR222).
- **A space written in the book finds any kind of space** the data writes (a no-break space,
  U+00A0, the full-width one of Japanese text): in `has`, `starts`, `ends`, `leftOf`, `rightOf`,
  `replace`, `find`, a `format`, and a pattern (`match`, `pattern`, `lines`, `above`). `=` and `in`
  compare a text as it is written: a cell that is the text but for the kind of a space is an error
  that says so, and `replace(列, " ", " ")` makes its spaces plain. `soro_inspectFile` says which
  lines or cells of a file hold such a space.
- **Which file a row is of**, in a `col`: `file()`, `stem()` (no ending), `series()` (the
  log it is one of, less the day or number of a log written in turn: `Agent` of `Agent0.log`,
  `console_log` of `console_log.previous.txt`), `ext()`, `path()`, `folder()`, `folderPath()`
  (`folder(2)`: one up), `line()`, `lineCount()` (its line and those under it: `sum(lineCount())`
  is how much of a log a group takes), `source()` (of several sources). In an aggregate:
  `countDistinct(logs.file() where 失敗)`.
- **What a file's name says**: `filename "{種類}_{日:date}_{pid:int}.log"` under the table: a column
  each, as a format reads a line (a number is shown as the name writes it: `12524`, not `12,524`).
- **How a cell of a sheet of Excel was made**: `formula(列)` is the formula of the row's cell in
  that column (`=B4*2+$B$2`; a formula filled down is as it stands in that cell), empty where the
  cell was typed. `col 手書き = formula(二倍) is empty` and `check not 手書き` under the table name
  the rows where a number was typed over a column of formulas.
- **The day a file is of**: `fileDate()` is the day its name says (`2025-11-30_Server1.log`,
  or a folder's name); `datetime(fileDate(), 時刻)` a time of day on that day.
  `asof()`: when the files the book reads were last written (`{{ asof() }}` on a page).
- Read only: `soro_editRows` does not write to such a file.

### 3.2 A log written as text

`soro_inspectFile` gives the `format`. Under `table NAME from FILE.log`:

| line | meaning |
|---|---|
| `format "{時刻:datetime} [{重さ:level}] {内容}"` | the line as it is written, each column in braces |
| `pattern "REGEX"` | for a line no format says: the named groups are the columns (`pattern "^(?<時刻>\S+ \S+) \[(?<重さ>\w+)\] (?<内容>.*)$"`). A group says its level or its time as a format does, after its name: `(?<重さ:level>\w+)`, `(?<時刻:datetime MM/dd/yyyy HH:mm:ss>\S+ \S+)` |
| `day fileDate()`, `day 2026-12-01` | the day of the times read as `{NAME:time}`; a time an hour or more earlier than the line before is of the next day |
| `rest 本文` | the lines under a row go into a column of that name, not the last column |
| `lines "REGEX"` | only the lines this finds are read; the others are left out first |
| `start ">>>  [{題}]"`, `find "…{時刻:datetime …}"`, `end "<<<  [Exit"` | a log written in sections of many lines, a section a row (below) |

**A log written in sections** (each begins with a line of one mark and ends with a line of another,
its time on a line inside it: Windows' device install log). `soro_inspectFile` gives it:

```
table 節 from "setupapi*.log"
  start ">>>  [{題}]"
  find ">>>  Section start {時刻:datetime yyyy/MM/dd HH:mm:ss.fff}"
  find "<<<  [Exit status: {状態:word}"
  find "<<<  [Exit status: {_}({終了コード})"
  end "<<<  [Exit status"
  col 元 = series()
  col 誤り数 = matchCount(内容, "^!!!")
  sort 時刻
```

- `start`: the line a section starts with, written as a `format`. The lines before the first are no rows.
  Say in it no more than every such line writes: a section it does not read is no row (SR259 says
  how many). The title whole, `[{題}]`, and its parts in columns of their own (`leftOf(題, " - ")`).
- `find`: a column of what the first line of the section written so holds; the line may begin with
  blanks and go on after what is written. A type as in a format (`datetime FORMAT`, `int`, `level`).
  What some lines write in brackets after it, and others do not: `({コード})?`, as `[{x}]?`
  (`find "<<<  [Exit status: {状態:word}({コード})?"`: FAILURE and 0x00000103, SUCCESS and empty).
- **A pattern is written as it is**: `\w`, `\d`, `\(` with one `\`. Nothing is doubled in a text of
  Soro (in JSON the `\` itself is, once: `"\\w"` there is `\w` here). A `\` the text holds is `\\` in a
  pattern, as in any: a path is plainer found than matched, `find(内容, "steamapps\common\{}\")`.
- `end`: how the line a section ends with begins. What follows, to the next `start`, is of no section.
- The lines of a section are in `内容`, as what a row of any log says is (a table of several logs
  needs no line for it; `rest NAME` names another column): `内容 has "…"`, `内容 line has all (…)`,
  `matchAll(内容, "^!!!.*")`. They are read whole from the file where they are searched, however many.
- How a section ended is one thing, what went wrong inside it another: one that ends `SUCCESS` may
  hold lines of `!!!`. Count them (`matchCount`), and ask of both.
- **How grave a row is, by its lines**: `level "^!!!" Error, "^!\s" Warn` under the table makes
  the column `重さ`: the first written that finds a line, else Info. `重さ = "Error"` then finds the
  section that ends well with errors in it, as it finds the rows of any log. So too of a log of lines
  that says it inside the message: `level "!ERROR!" Error, "!WARNING!" Warn` under its `format`.
  (`find 内容 "!{重さ:level}! ({コード:hex})"` reads both at once, 重さ empty on the other rows.)
- **The lines inside the sections, each a row**: `from` the table of sections, `lines` for which of
  its lines. It has every column of the section each line is in (its title, its time, who wrote
  it, how it ended), and its own by a `format` or `pattern` under it (without one, the line is `内容`).
  **Its `時刻` is the section's**, when the section began: not when the line was written (a line
  has a time of its own only where its `format` reads one):

  ```
  table 印行 from 節 lines "^!!!"
    format "!!!  {発信}: {内容}"
    col 装置 = above("\{Update Device: ([^}]+)\}")
    sort 時刻
  ```

  The same of any table that reads a log by a `format` or a `pattern`, for the lines under its
  rows: `table 消費 from clients lines "\| consumed:"` with
  `format "For item {品目} | license {_} | consumed: {消費}"` under it. (`lines "PATTERN"` is always
  the lines the pattern finds: of the files, under a table that reads files; of each row, here.)

  `印行 show count() by 型 = shape(内容)` is then every such line by its kind (a count of them a
  section, `matchCount`, does not say what they are; `match` gives the first of a section alone).
  `at` of such a row is the line itself; the lines of the file about it, `印行 at "FILE:LINE" context 25` (those of its row with a *).
- `above("PATTERN")`: what the nearest line above the row's line that the pattern finds holds, no
  further up than the section: the heading a line stands under (a device, a step). With a group,
  what the group holds (`above("Hardware Id\s*=\s*(\S+)")`: the id); without one, what the pattern
  found (`Hardware Id =`). Empty where no line above is found.
- `rowOf(節)` is the section a line is in, for a table of lines written by hand from the files
  (`from "FILES"` with `lines`): `rowOf(節).題`.
- How a file is written (UTF-8, Shift_JIS) is told from the file; nothing is written for it.

**In a `format`**:
- `{NAME}` runs to the next blank, or to what is written straight after it (`{pid}:{tid}:` to each
  colon, `[{発信}]` to the bracket); the last to the end of the line. A blank is any blanks; the
  rest is as written. So a line of parts with marks between needs no `pattern`:
  `[{pid}:{tid}:{時刻:datetime MMdd/HHmmss.fff}:{重さ}:{発信}] {内容}`.
  Before a mark that stands free between blanks, to that mark, blanks and all: `[{種類} - {対象}]`
  reads `Delete Device` and what follows the ` - `.
- A time written without its year (`MMdd/HHmmss.fff`, `MMM d HH:mm:ss`) is of the year its file
  was written in.
- A time written another way than `2026-12-13 10:00:00` or `…T10:00:00+09:00`: how it is written,
  after `datetime`, as `text()` takes it: `{時刻:datetime MM/dd/yyyy HH:mm:ss:fff}`,
  `{時刻:datetime MMM d HH:mm:ss}` (a syslog's: of the year its file was written in),
  `[{時刻:datetime dd/MMM/yyyy:HH:mm:ss zzz}]`. `soro_inspectFile` gives it for the ways it knows.
  A number counted from 1970, as a column's type says it: `{時刻:datetime unixms}`, `{時刻:datetime unix}`.
- `{NAME:TYPE}`: `datetime`, `date`, `time`, `int`, `number`, `word`, `hex` (a code, kept as written), `text` (to what follows it),
  `level` (a log's level as `level()` writes it: INFO, Information and I are Info, VERBOSE1 is Trace, so logs of
  several writers compare alike).
- A column before a mark runs to it: `[{重さ}]` to the `]`; `[]` is an empty one.
- `[{操作}]?`: a tag some lines write and others do not, empty where a line does not. One `[{…}]?`
  for each tag: there is no `[{タグ}]*` for a run of them. `soro_inspectFile` says how many [tags]
  the lines write, and what those it names by their place hold. A tag by how it begins:
  `[request-id={要求ID}]?` reads a tag that begins so, and leaves another at its place to
  what comes after (a `[{操作}]?` written before it takes whatever tag stands there, this one too:
  the tag by how it begins goes first). Round brackets too, `({コード})?`
  (`{状態:word}({コード})?` reads `FAILURE(0x00000103)` and `SUCCESS`): the brackets are what the
  line writes, the `?` says some lines do not write them. A `?` the line itself writes after `]` or
  `)` is `\?`; anywhere else it is itself, after a column too: `"Client/{版}?"` reads 版 up to the
  `?` of an address. So in `format`, `start`, `end`, `find` and `filename` alike.
- A `datetime` takes the zone written after it, a blank between or none (`+09:00`, `Z`, `UTC`).
- A name is written once. `{_}` is read and not kept (`[{_}] [{_}] {内容}`), as often as wanted.
- **A column of a width**, for a log written in columns: `{発信:6}` is six characters of the line,
  whatever they are, without the blanks around what they hold, and empty where they are all blanks;
  `{重さ:level 21}` the first level in twenty-one (the rest of that room is read past: to keep it,
  `{重さ欄:21}` with `col 重さ = level(重さ欄)`, which reads the first word). The blanks written
  beside such a column are as many as are written. A line that ends in such a column is read as far
  as it goes.

**The lines a format does not read** go on the row above, in its last column: a stack trace, or
the message a log writes on the line under its time (then the format reads every [tag] of the
line with the time). With `rest 本文`, into that column instead (when the line leaves tags in its
last column: `soro_inspectFile` says which).

**`lines`** is for lines that are no part of any row (`lines "^\d{2}:\d{2}:\d{2}"`: the lines that
start with a time, not the bodies of answers between them). Never where the lines under a row are
what it says. Lines under the rows that are rows of another kind, each with a time of its own, are read by
a table of theirs: `table トレース from robot lines "^\["` with its `format` (as the lines inside sections are, above).

**The order of the rows** of a pattern's files (`Agent*.log`): by time. Files written over the same
hours (`…Designer.log` and `…Designer.Project.log` of a day) are put together by their times, each file's
own order kept, and `first`, `last`, `after`, `prev`, `next` go by that order: nothing to write.
Files named one by one (`from a.log, b.log`) are read in the order written, as the book says; where
that is not the order of time, SR261 says so, and what to write.

What `shape(内容)` takes out (3.8): a path in quotes is `'<path>'` (not an address, `'https://…'`); each run of
digits is made `<n>` (but a short one straight after a letter, part of a name: `Win32`, `x64`, `v1`; and a code,
capitals then at most five digits: `NU1801`, `CS0246`; and the three digits of an answer of HTTP, after `status`, `response`, `HTTP` or `code`: `response 429`), each GUID `<guid>`, a number in hex (`0x80004005`,
`8007007e`, a trace's id) `<hex>`, what a URL asks after `?` `?…`. `shape(内容, "Status:\d+")` keeps what the pattern finds as it is.

| finding | what it says |
|---|---|
| SR256 | the format reads none of the lines: refused, with the first line to hold against it |
| SR259 | lines left unread that begin with a day and a time, as rows do: they stand under the row above, and are no rows (nor of a table `from` this one `lines "…"`, which reads them). Of sections: lines that begin as a section does and its `start` does not read |
| SR261 | the rows are not in the order of their times: files named one by one that were written over the same hours (rows out of order within one file, as its writer wrote them, are not told) |
| SR265 | rows longer than a row keeps, of a file that cannot be read again where they are searched (UTF-16): `has`, `match`, `len` see what is kept |
| SR266 | a calculated column empty on every row of one file and filled in the others: that file is written otherwise than the formula reads |
| SR267 | a column of `match`, `matchAll`, `matchCount` that finds nothing on any row: the pattern is wrong more often than the data has nothing (a `\\w` in it is named: a text of Soro is as written, one `\`) |

### 3.3 A table of several sources

```
table 全体 from app, db.csv as db
  zone +09:00
  col 元 = source()
  col 時刻
    of db = 日時
  col 重さ = upper(重さ)
    of db = if(code = 0, "INFO", "ERROR")
  col 版?
  sort 時刻
```

- A table of the book by its own name; a file with `as` and a name.
- `col NAME`, and under it a line for each source it differs in (`of db = 日時`: a formula of that
  source's columns). A source with no line: its column of that name. `of A, B = x ?? y`: one formula
  for those sources.
- One formula for most of them on the `col` line, lines only for the others: `col 重さ =
  upper(重さ)` (a formula that reads the column's own name reads each source's).
- `col 版?`: the sources' own column, empty in those that have none (one of them at least has it). A source added later needs no
  line. A type on the line (`col 額? : 円`) is that of each source's column.
- A column all have by one name is there without a word (`hide` it when a column made from it says
  it better).
- `file()` and `line()` are of the row each came from: no `col ファイル = file()` in each source.
- **Zones**: a time is told by one clock, and holds no zone. `zone +09:00` (at the margin for the
  book, or under a table that reads files; `zone local`: this machine's) says which: a time
  written without a zone is of it, and a time written with another (`…Z`, `…+01:00`) is moved to
  it as it is read. Under a table it is the clock its files are written by, at the margin the clock the
  book tells by: a log of UTC read where the clock is +09:00, `zone +00:00` under it and `zone local` at the
  margin, and its times are moved, those a `filename` reads too. **Say it at the margin whenever the files of a book write more than one zone**
  (a log in `+09:00`, another in `Z`): without it each time is read as its own clock shows it, and
  a row of one table held against the rows of another (`after`, `before`, `around`, a comparison,
  a difference) is hours from the moment it is. That is told (SR228), not put right; so is a table
  that writes a zone beside one that writes none (whether they are of one clock is not known). In a table of
  several sources, when the zone of each is known (written with the time, or said so), their times are moved to stand in one zone even so:
  the table's (`zone +09:00` under it), else the book's, else its first source's. A source whose
  zone is not known is not moved, and is told: say its zone under its table.
- For logs of several applications looked at by time: `sort` under it.

### 3.4 Which rows: `where`, `sort`, `top`, `join`

| line | under | meaning |
|---|---|---|
| `where CONDITION` | `table B from A`, a table that reads a file, a pivot | only the rows the condition holds for. A time is a condition: `種 = "失敗" and after 落ち`, `not after 落ち`, `after A or before B` |
| `sort A, B desc` | `table B from A`, a table that reads a file, a pivot | the order of the rows, an empty one last (of a pivot too: `cumsum`, `prev`, a table made from it go along it); a column or a formula (`sort count() desc`) |
| `top N` | the same | only the first N rows, after `sort` |
| `where … around MOMENTS within 30s` | the same, a pivot | those of the rows that are about the moments (alone too, `where around …`). The moments: a row, a time, a column of times (`終わらない.開始`), the rows of a mark by its name (`around 落ち within 2s`), several with commas; `before 10s after 3min`, or one of the two |
| `join T on A` | `table NAME from TABLE` | each row beside the rows of T that go with it |

**`where`**:
- Of A's columns and those B calculates for each row (`col 金額 = 数量 * 単価`,
  `where 金額 > 1万円`): true or false of a row.
- A row whose condition an empty cell leaves untold (`prev(失敗 by 元)` on the first) is not kept, nor in a `subset` (`not NAME`: all others); `all(…)` does not hold of it.
- Several `where` lines: `and` between them.
- Not of a column calculated over the rows (`cumsum`, `sum`…): which rows those are is what `where`
  says (SR234). Make a table from B for that.
- A total over another table, named, is a value of each row:
  `where message has "開始" and none(exec where message has "終了" same jobId)`.
- Under a table that reads a file, its columns are calculated over every row of the file before:
  `where` and `sort` may use any of them, `next` and `cumsum` too.

**`sort`**: as `where`, by A's columns and B's, or a formula of them (not one over the rows).

**`top`** of a pivot: what is listed and totaled; a formula over the pivot still has all its rows.

**`join`** (SQL's join):
- `join T on A = B, …`: each row beside every row of T whose B equals its A. `on A`: the column has
  the same name in both, and is there once. No `on`: every row with every row.
- A row with no row of T is left out. `left join` keeps it, T's columns empty. `full join` also
  adds T's rows that no row took.
- T's columns stand after the table's own under their own names, or as `T.COLUMN` when the name is
  taken; a formula reads them by that name or as `T.COLUMN` (`col 金額 = 数量 * 商品.単価`).
- `join T as NAME on …`: T under another name (needed to join it twice): `NAME.COLUMN`.
- Several `join` lines are done in order; `where`, `sort`, `col` and pivots made from the table see
  the joined rows. An empty cell equals nothing.
- For one value looked up per row, a column typed as a table (`col 役割 : 単価表`, then `役割.単価`)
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

**`{{ … }}` in a text quotes the book.** The numbers of a text then follow the data: never a
number, a time or a length copied from a table.

| to quote | write |
|---|---|
| a value | `{{ sum(明細.金額) }}` (a column is written with its table) |
| the rows of a table | `{{ 明細 }}`, `{{ 明細 where 金額 > 100万円 }}` |
| some of its columns, in this order | `{{ 明細 show 品目, 金額 where 金額 > 100万円 }}` |
| a formula as a column, named or not | `{{ 明細 show 時刻, left(内容, 200), n = len(内容) }}` |
| a number with its uncertainty | `{{ g ± gの誤差 }}`: `9.794 ± 0.035 m/s²`, the uncertainty to two significant figures, the number to its place, the unit once |
| a heading of any words, of rows listed | `{{ 振り子 show "糸の長さ L / m" = text(L, "0.00"), "T² / s²" = T2 }}` |
| what adds the rows up, alone: one row | `{{ 明細 show 件数 = count(), 合計 = sum(金額) where 金額 > 100万円 }}` |
| the largest, the first few | `sort 金額 desc` and `top 5` after it, as under a table |
| groups | `{{ 全体 show 件数 = count() by 発信 having 件数 > 1000 }}` |
| the rows about a moment | `{{ 全体 show 時刻, 元, 内容 around 終わらない.開始 within 30s }}` (of a few moments, the rows of each under its time) |
| the marked rows, with those about them | `{{ agent show 時刻, 内容 marked within 2 rows }}` (★ before the marked) |
| where a row is written | `at` among the columns: `{{ 待ち切れ show 時刻, 内容, at }}` (`Agent.log:75177`); in a condition too, `where at = "Agent.log:75177"` |
| a claim that is the sentence | at the margin `check 続く "検査の後は毎回 転送" all(検査, any(転送 after this within 窓))`, on the page `{{ check 続く show label }}`: `検査の後は毎回 転送 ✓` |
| what a sentence claims, held against the data | `{{ check none(agent where 内容 has "Shutdown") }}`: ✓ where it holds, ✗ where it does not (a finding, SR264; soro_export leaves out the ✓); `✓?` where it holds and may say less than the sentence (SR282), `–` where it holds whatever the data are (nothing counted after the last row of its own kind, `only(X) = min(X)`: SR275), or is of logs not there (SR284): right them before sending. With `show`, what it came to and the sign: `{{ check count(…) = 0 show }}` is `0 ✓`; with words in quotes, `… show "件" }}`, `0 件 ✓` (`show "残り {} 件"`: the number at `{}`). A check of the book by its name, `{{ check 終わる }}`, is the sign alone |
| a value as code | between backticks: `` `{{ first(全体).at }}` `` (a value, not rows) |
| the braces themselves | `\{{`; in a `~~~` block they are as written |

- The same questions as `soro_query`. At most 20 rows, with how many more there are. Rows and charts
  go on a line of their own (SR311); in a sentence, a value, `{{ last(版別).版 }}`.
- A long text is cut at 120 places, unless its formula says how long it is (`left(内容, 200)`). A
  cell of many lines is its first line, with how many more. What only cuts a column
  (`left(firstLine(内容), 150)`) is headed by the column's name.
- **A length of time** is said by its two largest parts, the smaller rounded: `41ms`, `31s`,
  `5min 24s`, `6d 14h`. `spans "d日h時間m分s秒"` at the margin gives the words (`5分24秒`; `"d 日 h 時間 m 分 s 秒"`: `5 分 24 秒`).
  `text(x, "…")` says one another way, to the nearest of the smallest part written.
- **A time** is said as `times "MM-dd HH:mm:ss"` at the margin says (without it:
  `2026-12-04 00:17:30.627`), in a sentence and in a quoted table alike. A time or a date typed
  in a page is a finding (SR260), and so is any number typed (SR268; not 0 and 1, a section's `2.`, the length of the list
  under the line, one a formula of its sentence is written with): quote it, `{{ count(…) }}`, `{{ g }}`,
  `{{ B.時刻 - A.時刻 }}` of two marks, `{{ countDistinct(表.時刻.date) }}` days. One that is none of the
  data: a code in backticks, `` `200` ``, or a text, `{{ "20 倍" }}`; `{{ 21 }}` is typed.
- A value of part of the files (a book checked on some of them) is marked `≈`.
- What cannot be answered is said in its place (a `⚠`), and is a finding with its line (SR257):
  read the findings after writing a page.
- To search a text made of a cell that was cut is a finding too (SR258: `lower(内容) has …`); the
  column itself, `内容 has …`, is read whole.

### 3.6 Marks

| line | where | marks |
|---|---|---|
| `mark where CONDITION` | under a table | the rows it holds for (`mark where 内容 has "timeout"`) |
| `mark at FILE:LINE, …` | at the margin | the row of a file at that line, in every table that reads the file |
| `mark NAME = ROW` | at the margin | a row by a name, the row a finding rests on: a row of a file, of a pair, of a pivot (`mark 復帰 = first(稼働 where …)`, then `復帰.開始`), starred where it stands. A row named only to find another by is `value NAME = ROW`: the same name, no star |
| `mark at "設計"` | under a table | a row of no file, by its key |

The rows a condition keeps, by a name, are a `subset` under the table; starred too, a `marked subset`.

A condition is said with `where`, as every condition of a table is: `mark where 重さ = "Error"`.
`mark 重さ = "Error"` names a row `重さ` at the margin, and under a table is refused.

- **By a name**: `mark 最後の心拍 = 全体["internal/Agent0.log:37245"]`, `mark 起動失敗 =
  first(全体 where 内容 has "ListenerPort timed out")`. The name is a value that is that row
  (`{{ 最後の心拍.時刻 }}` at `{{ 最後の心拍.at }}` in a page), and the row is marked: the page and
  the ★ are of one row. A row of a pivot by its keys too, read for several of its columns: `mark 嵐 =
  日別[切断.時刻.date, "inventory"]`, then `嵐.件数`, `嵐.最初` (one written out again is told, SR287). One that finds no row is said (SR254).
- **By a place**: a file of a name the book reads in more than one folder by as much of its path
  as tells it (`mark at internal/Agent.log:120`; a name that is more than one file is told, SR235).
  A place with a blank in its path is in quotes: `mark at "OneDrive - Acme/Agent.log:120"`. A
  place that marks no row is told (SR254).
- **A place moves when its log turns over**: `connection_log.txt:6150` is `connection_log.previous.txt:6150`
  the next day, and line 6150 of the new file another row, with nothing said. In a folder whose logs
  are written in turn (`.previous`, `.old`, `app.log.1` beside them) a place is told (SR286) with the
  line that names its row by what it says and when it was written:
  `mark 切断 = first(全体 where 内容 has "Disconnected" at 2026-11-18 08:02:40)`.
  The oldest file such a log keeps begins where its earlier lines were lost: a `first(…)` that finds
  its first row is the first left, not when it began (SR288). Say so: "the log kept begins at `{{ 印.at }}`".
- A row a `mark at` names has ★ before it, one only a condition marks `*`. A row may be both.
- `A has "text"`, `has any (…)`, `has all (…)`, `has word "x"`, `starts`, `ends`: section 4 (a
  number is found as a number of its own: `has "429"` is not in `14290ms`).
- **On one line**: `内容 line has all ("DEV_7D67", "CM_PROB_FAILED_START")` holds where one line of
  the text holds them all. Of a text of many lines (a section of a log, a stack trace) `has all`
  holds where each is on a line of its own, which is another thing: a device named on one line and
  the failure of another device on the next.
- `ROW.time`: the time of a row (a mark, `first(…)`), by the column its table goes by time with,
  whatever it is named there. `time COLUMN` under a table says which. A column named `time` is itself.

**Read what happened about them** (`soro_query`, or `{{ }}` in a page):

| ask | gives |
|---|---|
| `TABLE around first(OTHER where CONDITION) within 30s` | the rows about one row: any row, `last(…)`, a name, a time, `"FILE:LINE"` |
| `TABLE around "FILE:LINE" within 3 rows`, `TABLE around (TABLE where CONDITION) within 3 rows same 元` | the 3 rows before and after a row, or each a condition keeps, `*` before itself (3.11) |
| `TABLE marked` | the marked rows |
| `TABLE marked within 5 rows` | each with 5 rows before and after |
| `TABLE marked within 30s` | each with the rows 30 seconds before and after, by the table's time (of every source of a table of several) |
| `TABLE marked before 10s after 3min` | so long before and so long after |
| `TABLE where CONDITION marked …`, `TABLE where CONDITION around MOMENTS within 30s` | only of the rows the condition keeps |
| `TABLE show A, B where … around …` | those columns |
| `TABLE show count() by 元 around MOMENTS before 2s after 5min` | the rows about them, counted (`around` before `by` or after it) |
| `TABLE around (OTHER where CONDITION).COLUMN within 30s` | the moments: the rows of OTHER the condition keeps (in brackets) |

Of a few marks or moments, the rows of each come under it.

### 3.7 `mask`

- `mask secrets` (at the margin, for the whole book; or under a table): what looks like a secret (a
  JWT, `Bearer …`, `password=…`, an AWS key) becomes `‹secret›`. Which rows hold one: `secret(TEXT)`,
  the kind of secret a text seems to hold (`a JWT`), empty where none: `TABLE where secret(内容) is
  not empty`, `count(…)`, `first(…)` for a mark of the row. Never the secret itself.
- `mask COLUMN` (under a table): the column becomes `‹masked›`.
- Kept out of whatever is shown: the report, the answers of the tools, `explain`, findings, quoted
  values and tables, charts, the preview. A table made from it masks the same, and a `value` or an
  answer that reads what is masked.
- What is calculated, filtered and copied reads the data as it is. What is written out is masked: a
  table as CSV, and a workbook, which then holds values and no formulas. `‹secret›` written back
  into a cell is refused.
- For logs write it at the margin: a table added later needs no line.

### 3.8 Functions of texts, rows and times

| function | gives |
|---|---|
| `text(v)`, `text(v, "FORMAT")` | a value as a text; a whole number in hex, `text(n, "X8")` (`C0000005`; `x` small): one below nothing as the 32 bits it is kept in, an exit code `-1073741819` is `C0000005` (a code read with `match` is a text: `number(…)` first) |
| `number(t)`, `int(t)`, `date(t, "FORMAT")`, `datetime(t, "FORMAT")` | a text read: a time written in a way of its own, `datetime(left(内容, 19), "dd/MM/yyyy HH:mm:ss")` (a whole column of a file written so is typed instead, `col when : datetime "dd/MM/yyyy HH:mm:ss"`: section 4) |
| `len`, `trim`, `lower`, `upper`, `left(t, n)`, `right(t, n)`, `mid(t, from, n)`, `replace(t, old, new)` | a text taken apart. Texts are put together with `+` (`level + ": " + message`) |
| `match(t, "REGEX")` | what the pattern finds (with a group: what it holds; nothing found: empty). `^` and `$` are the start and end of each line of the text: no `(?m)` |
| `matchAll(t, "REGEX")`, `matchCount(t, "REGEX")` | every place the pattern finds, a line each; how many places (`matchCount(内容, "^!!!")`) |
| `find(t, "FORMAT")` | a part of a text as it is written, no pattern: `find(内容, "client {} with")` is what stands between. The words of a `format`, `{}` taken (`{:int}`, `{:hex}`), `{_}` passed. Empty where not so. Columns: `find 内容 "/{元版}/{先版}/"` under the table |
| `leftOf(t, " - ")`, `rightOf(t, " - ")` | what stands before, and after, the first ` - ` in the text (not there: all of it, and empty; on no row at all: SR267) |
| `leftOfLast(t, "\")`, `rightOfLast(t, "\")` | the same by the last of them: the folder of a path, and the name at its end |
| `bracket(t, 2)` | what the second `[ ]` of the text holds, from 1: of `[0x0][type:9] done`, `type:9`. Empty where it has fewer. For a log of `[a][b][c]…`: the format reads those every line writes, this the rest |
| `hex(t)` | the number a text writes in hex (`0x103`, `103h`: 259), to sort by or calculate with. A code stays a text, and is compared as a number with one written in hex: `コード = 0x103`, `コード in (0x0, 0x103)`, `コード >= 0xe0000000`, or with `0`, `コード != 0` (another number, `103`, and quotes, `"0x103"`, are refused) |
| `shape(t)` | a message without what differs from one to the next (digits, ids; a run of blanks is one): `by shape(内容)` |
| `level(t)` | a log's level however it is written: Trace, Debug, Info, Warn, Error, Fatal (`INF`, `Information` and `I` are Info; another text stays) |
| `exception(t)`, `exceptionType(t)` | the first exception a text names, with what it says on its line, `System.TimeoutException: Connect timed out` (an assembly by its name, no `Version=…`); and alone, `System.TimeoutException` |
| `firstLine(t)`, `body(t)` | the first line that is not empty, and the lines after it |
| `percentile(c, 95%)` | the value 95% of a column are at or under (as Excel's PERCENTILE.INC); what is said of its rows before the comma: `percentile(c where … same …, 95%)` |
| `first(TABLE)`, `first(TABLE where …)`, `last(…)` | a row: the first, or the last, of a table or of those a condition keeps, in the table's own order (`first(agent where 版 = "25.10.20.0").時刻`, `.at`, `.time`); by a column it is `smallest`, `largest`, and no `sort` here |
| `any(TABLE where …)`, `none(TABLE where …)`, `all(TABLE where …, CONDITION)` | true or false: whether there is such a row; whether there is none; whether the condition holds for every one of those rows (`all(TABLE, CONDITION)`: of all its rows). "Every one" and "not one" of a finding, as a `check`: `check NAME all(稼働 where 発信 = "x", any(全体 where 元 = "designer" before this.開始 within 1min))` (`this` is the row of 稼働 gone over). A `none` or `all` that does not hold says of how many rows, where the first is, and the question that lists them all. Not `内容 has any (…)`, which is of texts |
| `largest(TABLE where …, 所要)`, `smallest(TABLE, 所要)` | the row whose column is the largest (the smallest): "the one that took longest", named by what it is, not by a day written by hand |
| `changed(版 by 発信)` | whether the value is another than on the row before that has one (of the same 発信): the rows a version, a state changes at. The first row with a value is no change; an empty cell is never a change, nor what the next is held to |
| `mark 開始 = first(…)` beside a pivot's `col 開始 = min(時刻)` | allowed: in the table's own lines `開始` alone is its column. `開始.時刻` there could be either, and is refused (SR203): rename one then |
| `min(TABLE.COLUMN where …)` | an aggregate of the rows a condition keeps: the condition after the column (`min((TABLE where …).COLUMN)` is refused) |
| `first(COLUMN)`, `last(COLUMN)` | a value: that of the first, or the last, row of a group (a pivot's `col 版 = first(版)`; `last(版 sort 時刻)`) |
| `next(c)`, `prev(c)` | the row after this one, and before (`next(時刻 by スレッド)`: of the same thread; empty at the end) |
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
pair ジョブ from 実行
  by jobId
  time timeStamp
  start 開始 = startedBy is not empty
  end 終了 = elapsedSeconds is not empty
  col 所要 = 終了 - 開始
```

| line | meaning |
|---|---|
| `start 開始 = CONDITION` | the rows that begin; the column holds their time |
| `end 終了 = CONDITION` | the rows that end; the column holds the time of the one that ends the row, empty where none does |
| `end 終了 = next` | no row ends one: each lasts until the next of its `by` begins (that row not in it), and `終了` is the row that begins the next (its time, `終了.at`), empty of the last. The runs of a writer that says when it starts (a line of its version), a row each: `start 開始 = 内容 starts "Designer version:"`, `end 終了 = next` |
| `by COLUMN, …` | what the two have alike (a job's id). Left out: the next row that ends |
| `time COLUMN` | the column of times, where nothing names one: no `format` of the source (or of its sources) reads one as `{…:datetime}`, no column is typed `: datetime` (rows of JSON, a CSV file) |
| `run 開始 to 終了 gap 10min` | in place of `start` and `end`: rows close in time as one, a row for each run of them (of each `by`), from its first row to its last, both of it (a row alone is both); it ends where 10 minutes pass without a row. **How many times something happened, and when each was**: `pair 回 from 失敗`, then `count(回)`, `回.終了.at`, `col 件数 = count(失敗 during this)` (with `by 元`: `… during this same 元`), `col 回復 = first(成功 after this)`. When a writer ran: `gap usual`, where long against how often it writes (as `over usual`; of fewer than 20 rows that tells nothing and they are one run, SR316: of failures and updates say a length) |
| `gap 前 to 後 over usual` | in place of `start` and `end`: the silences of each `by`, a row each. A row for each row after which its `by` wrote nothing for long: `前` holds its time, `後` the time of the next row of that `by`. `over usual`: twenty times the usual time between its rows (the median) and a minute at least, of a `by` of 20 rows or more (what `TABLE overview` lists as silences); `over 10min`: a length |

- The row that ends one is the next that ends, of the same `by`, before another begins.
- `col 所要 = 終了 - 開始` is empty where it did not end.
- The other columns are those of the row that begins (`開始.COLUMN` too); a `col` of the pair by a name that row has is the pair's (`col 終了コード = 終了.終了コード`), and the row's stays `開始.終了コード`. Shown: `by`, the two times, its `col`s
  (`show *` for all). A table made from the pair shows the same, and what it calculates itself.
- `where`, `sort`, `top`, `show`, `hide`, `total`, `check`, `warn`, `mark`, `note` as under a table.
- The name of an end is its row: its time as a value, and after a point a column of that row,
  anywhere in the book. `終了.message`, `終了.at` are of the row that ends it (empty where none
  does): `col 秒 = 終了.elapsedSeconds`, `{{ first(ジョブ where jobId = "a1").終了.at }}`,
  `first(ジョブ at this.時刻).終了.message`. `開始.COLUMN` is of the row that begins it, the pair's
  own row. (A part of the time goes first: `終了.date`.)
- Ends with nothing begun before them are in no row, and are counted (SR262).
- Of one writer of a table of several: a pair from a subset of its rows, `subset ゲーム where 元 = "game_log"` under 全体,
  `pair 稼働 from ゲーム` (no `元 = …` in each condition). What was written in the very second a row ended (an
  exit code a line before its end): `col 落ちた = any(ゲーム where 内容 has "exit code -1" at this.終了)`, not
  `around … within 1s`.
- Of a `gap`: `前.COLUMN` is of the last row before the silence, `後.COLUMN` of the row after it
  (`途絶.前.at`, `途絶.後.at`, `途絶.後.版`). The
  longest of a writer, named: `mark 途絶 = largest(沈黙 where 発信 = "…", 長さ)` with `col 長さ =
  後 - 前` under the pair; then `count(全体 where … during 途絶)` (its two lines are not in it),
  `after 途絶` (from the line that ended it on; since it fell silent: `after 途絶.前`).

### 3.10 `compare`

Two tables that should agree (invoices and payments, the ledger and the bank, yesterday's export
and today's), row against row:

```
compare 照合 from 請求 with 入金 on 請求番号 = 番号
  except 備考
  same 金額 = 入金額 within 1円
  col 差 = 入金額 - 金額
```

- **Rows**: each row of the first beside the one row of the other that holds the same in the `on`
  columns (`on A`: one name in both; `on A = B, C`: several), and the rows of either that have
  none, alone. Rows that hold the same are paired in their order, one with one: two payments of one
  sum on one day go with two entries, and a third is alone. Many rows for one (payments in parts)
  are added up first: a pivot by the id, and the compare with that.
- **Columns**: `state` (`same`, `differs`, `only in 請求`, `only in 入金`), `differs` (which columns:
  `金額, 顧客`), then the columns of both, the other's beside the one it is held against (`入金.顧客`
  where the name is taken; `with 入金 as 銀行`: `銀行.顧客`).
- **Held against each other**: every column the two have by one name, but the `on` columns and
  those `except` names; `same A = B`: two of different names; `within 1円`, `within 3d`: how far
  apart the two may be. Two empty cells are the same. The report says what was held against what,
  and what only one of the two has.
- **It is a check of the book**: it holds when every row is `same`, and says how many are not, by
  kind and by column. `where` under it says which rows it lists (`where state != "same"`), not
  which are compared.
- `col 差 = 入金額 - 金額` is empty in a row of one table alone. `sort`, `top`, `show`, `hide`,
  `total`, `check`, `warn`, `mark`, `note` as under a table; tables and pivots are made from it
  (`pivot 内訳 from 照合`, `rows state`; `count(照合 where differs has "金額")`).


### 3.11 Rows in time: `after`, `before`, `during`, `at`, runs

Conditions of the rows by the table's time, in the brackets of an aggregate and at the end of a `where`.

| written | the rows |
|---|---|
| `first(TABLE where … after ROW within 2min)` | the conditions (`where`, `after`, `before`, more with `and`) in any order, then `sort`. `after ROW same 元`: of that row's 元 (`after 印.時刻 same 元`, `after this.終了 same 元` too: of the row that time is of). Of any aggregate: `sum(T.ms after ROW within 5s)`. `after` a row of a pair or a pivot is after its end (after it began: `after ROW.開始`); of a line of a log, after that line: of its very time, the lines below it in its file (other files' are `at ROW`, SR289) |
| `any(TABLE where … around ROW within 100ms)`, `count(TABLE around this.時刻 within 1s)` | (and a `subset`'s condition) of the rows no further than that from a row or a time, before it or after it, those of its very time among them (so in a column of TABLE itself, this row too). From so long before to so long after, `around this.時刻 before 2s after 5min` (either alone: the other is none), as a question's `around`. The moments as a table's `where` takes them (3.4): several, `around A, B within 1s`, the rows of a table, `around 落ち within 1s`, `around (ジョブ where 終了 is empty).開始 within 1s` |
| `any(TABLE where … after ROW within 1 rows same 元)`, `around ROW within 3 rows`, `around ROW before 1 rows after 5 rows` | how far **in rows**: the very next row (直後), of its file. Counted along TABLE (a subset: the table it is of), `same K` among those alike ROW; the rest of the condition is asked of the rows found. From a row, not a time; of several, `around 失敗 within 3 rows` |
| `count(TABLE where … during ROW)`, `last(TABLE during ROW)` | of the rows written in the time a row of a `pair` or a pivot stands for, first line to last, both of it (not ended: until the pair's next begins, else without end, nothing `after` it; a silence, `gap`: between its two lines, neither of it). `before`, `during`, `after` a row share out the times. Of the row a column is on: `during this` |
| `count(全体 where 失敗 during 前のログオン to 復帰)` | from one row or time to another, both of it: from when the first began (a row of a pair or a pivot) or was written to when the second was over, a line written in the very second of either among them (`after A before B` is between the two, neither of it). Rows, times (`during 2026-11-18 to 2026-11-19`: two whole days), or places (`during "app.log:120" to "app.log:480"`). A name for such rows: `subset 切断中 where during 最初の切断 to 復帰` under 全体, then `count(切断中 where 失敗)` |
| `first(TABLE where … after ROW to next)` | from when the row was over until the next of its `by` begins (a `by` that begins once, a job id: the next row of the pair): what came after a job ended, before the next (`during ROW to next`: from its start, ended or not). **Of a row of any other table** (a line that says a restart, a deploy: `subset 停止 where …`): until that table's next row, with no end after its last: `col 起動数 = count(全体 where 種類 = "起動" during this to next)` under 停止, `after this to next` without the row itself. The next of each writer's: a pair, `by 元` with `end 終了 = next` |
| `first(稼働 at 途絶.前)`, `count(ジョブ at this.時刻)` | the rows a time is in: of a `pair` or a pivot, those going on then (a row written then would be `during` them); of another table, those of that time. A time, or a row by its time; no `within` |
| `where 重さ >= "Warn" during 途絶`, `where after 再起動 before 起動失敗` | `after`, `before`, `during` and `at` at the end of any condition (or alone): a `where` under a table or a pivot, and of a question, `agent show 時刻, 内容 after 再起動 before 起動失敗` (there beside `where`, in any order). A row by its place, in quotes as a text is, in a formula and a question alike: `after "Agent0.log:37245"`, `全体 around "Agent0.log:37245" within 30s`, `全体 at "Agent0.log:37245"` (the row whole; of a pivot or a pair, the row it is in). A line of the book that names files takes it bare, `mark at Agent0.log:37245` |

- **A time that is empty** (`before this.次` on the last row, `次 = next(時刻)`): a count or a sum is SR306, not 0, for which
  rows those are is not known: `after this to next`, or `this.次 ?? TIME`. `first`, `max` are empty.
- **Runs**: `runs(時刻 gap 5min)` is which run of rows this row is in, 1, 2, …: a run ends where 5 minutes
  pass without a row; `gap usual`: where long against how often they are written (as a pair's `gap … over
  usual`). `runStart(時刻 gap usual)`, `runEnd(…)`: whether the row is the first, the last of its run.
  - Between the brackets, after the `gap`: `where …`, of those rows alone (the others are in no run: empty); `by 発信`, the rows of each
    writer apart (`runs(時刻 gap 5min where 発信 = "A")`, `runs(時刻 gap usual by 発信)`).
  - Each writer's runs, beside other keys: `by 発信, 区間 = runs(…)` in a question, `rows 発信, 区間 = runs(…)`
    of a pivot (of each of their groups). The runs of every row, split by writer afterwards: a column of
    the table, `col 区間 = runs(時刻 gap 10min)`, which is of all its rows, then `rows 区間, 発信`.
  - A `where` of a question or a pivot chooses rows and changes nothing a window reads: under one, a window
    says which rows or is refused, `runs(時刻 gap 10min where 発信 = "Svc")` (those kept) or
    `runs(全体.時刻 gap 10min)` (every row). So do `prev`, `next`, `changed`, and an aggregate naming no
    table in what a question shows (`last(全体.版 before this)`).
  - **The runs themselves, a row each, are a `pair` of `run`** (3.9): the times a service ran, how many times
    something failed. `runs(…)` is for a key beside others (`by 版, runs(…)`), `runStart` for a condition.
  - The times it was down, between them, in that pair: `col 前の区間から = 開始 - prev(終了 by 発信)` (from the
    end of the run before; empty for the first). `{{ 稼働 }}` in a page says when it wrote and how long it
    had not (which is "down" only of what writes all the while it runs). Whether a row falls in one of
    them: `any(稼働 at this.時刻)`.

## 4. Types and expressions

Types: `int`, `number`, `text`, `date`, `datetime` (`2027-01-31 10:24:19`, or as a log writes it, `2027-01-31T10:24:19.09+09:00`), `timespan` (a length of time: `1:30:00`), `yearMonth` (a month of a year: `2027-01`; what `日付.yearMonth` makes, while `日付.month` is 1 to 12), `bool`, `%`, a unit (`円`, `人日`, `円/人日`, `件`:
any name), or the name of a table with one key column (the cell then names a row of it). A column
without a type takes the narrowest one all its cells fit (a number, a date, a time, a month, else
text: cells written `10%` or `0:01:30` are a share and a length of time only when the column is typed, `: %`, `: timespan`).

- **A column of a file that writes its times another way** says how after the type, in quotes, as a `format` says it after `datetime` and `datetime(t, "…")` takes it: `col 日時 : datetime "M/d/yyyy h:mm:ss tt"` (`12/17/2026 9:05:00 AM`; days, `col 日 : date "dd.MM.yyyy"`): the column itself is then a time, no second column made of it. Numbers counted from 1970-01-01 00:00 UTC (Unix time): `col timestamp : datetime unixms` (milliseconds; `datetime unix`: seconds), told by the clock of the book's `zone`, UTC's when none is said. `soro_inspectFile` writes these lines.

- Numbers: `80000`, `4_000_000`, `1.5`, `400万`, `2億`, with the unit right after: `400万円`,
  `80000円/人日`, `10%`. **No commas in numbers.**
- `2027-01-31` is a date and `2027-01` a month, so **put spaces around `-`** when you subtract.
- Text is `"…"`; a text with a quote in it stands between backquotes instead, as written, `` `Started "C:\x.dll"` `` (a backquote in it twice). Also `true`, `false`, `empty` (the value of no cell: `if(A > 0, A, empty)`). Whether a cell holds nothing is asked with `is`: `終了 is empty`, `終了 is not empty` (never `= empty` or `= ""`).
- Operators, loosest first: `??`, `or`, `and`, `not`, `= != < <= > >=` with `is empty`, `has`, `in (…)`, then `in UNIT`, `+ -`, `* /`, `^`.
- Names: a column of the row, a `value`, `TABLE["key"].COLUMN` (one cell; the brackets take
  expressions, so `予算表[月, 科目].予算` works too; a pivot's row alike, of its `rows`, a calculated one too:
  `サービス稼働["Acme.Service.Host", "25.10.19.0"].最初`; `稼働[1].終了`, the first run), `COLUMN.COLUMN`
  (from a column typed as a table to a column of the row it names). How a time and a length of time are said in a text: 3.5.
- Functions: `if(c, a, b)`, and with more ways a condition and its value each, the last what is left: `if(level has "err", "Error", level has "warn", "Warn", level)`; `round(n, digits)`, `floor(n, step)` (the multiple of the step at or below it: `floor(長さ, 10cm)`, `floor(所要, 100ms)`; of a time, the start of its slot from midnight: `floor(時刻, 5min)`, a step a day is a whole number of; a day or more: `.date`, `.week`, `.yearMonth`), `ceil(n, step)` up (`ceil(数量, 12個)`), `round(n, step)` the nearest (`round(金額, 100円)`: a step has a unit or is a length; a plain number is digits), `abs(n)`, `mod(n, by)` (what is left of n divided: `mod(17, 5)` is 2; of the sign of `by`, as Excel's MOD). A calculator's: `sqrt(x)` (the root of m2 is m), `x ^ 2`, `x ^ 0.5` (before `*` and `/`; `-x ^ 2` is -(x ^ 2)), `pi()`, `exp(x)`, `ln(x)`, `log10(x)`: `value g = 4 * pi() ^ 2 / 傾き`, `value 相関係数 = 共分散 / sqrt(var(t.x) * var(t.y))`. (A number is shown rounded: in a book four digits after the point, more of a small one; asked alone, ten significant digits. `text(x, "0.000")` says how many.) A number counted from 1970 made a time in a formula: `datetime(n, "unixms")`, `datetime(n, "unix")` (a column of a file is typed instead, `: datetime unixms`).
- Texts within a text, large and small letters alike: `内容 has "timeout"`, `内容 starts "Started "`, `内容 ends ".dll"`, each with `not` (`内容 not has "Heartbeat"`). `has` finds a part of a word too (unlike KQL's `has`), but a number as one of its own, no digit or letter a–z beside it: `has "429"` is not in `14290ms` nor in an id `c429c9`, `has "exit code 1"` not in `exit code 1073807364`. `starts`, `ends` go letter for letter (`終了コード starts "-1073"`, `状態 starts "5"`). A short word as a word of its own, no letter beside it: `内容 has word "id"`. Of several, in parentheses, saying which: `内容 has any ("timed out", "refused")`, `has all ("a", "b")`, `内容 not has any ("Heartbeat", "Connect timed out")` (none of them); a list alone, `has ("a", "b")`, is refused. The 内容 of a log holds the lines under its row too (a stack trace): `firstLine(内容) has "429"` asks the row's own line alone.
- One of several: `重さ in ("Error", "Warn")`, `重さ not in ("Info")` (as SQL). Levels are texts:
  Warn and above is `重さ >= "Warn"`: two levels are compared by how grave they are (Trace, Debug, Info, Warn, Error, Fatal), not by their letters, and are listed so (`across 重さ`, `sort 重さ desc`, `max(重さ)`: the gravest). The level as `level()` writes it: `"Warn"`, not `"WARNING"` nor a bare `Warn`.
- One row of a table: `first(TABLE where …)`, `last(…)` in its order, `largest(TABLE where …, COLUMN)`, `smallest(…)` by a column (3.8); by the table's time, the rows after or before a row or a time, `first(全体 where 重さ >= "Error" after 印 within 2min)` (3.11). A column holds such a row, found once: `col 次 = first(全体 where 重さ >= "Error" after this.時刻 within 2min)`, then `次.時刻 - 時刻`, `次.内容`, `次.at` (where it is written); a `mark` gives one a name (3.6). A finding quotes a row so, not by hand. Empty when no row holds it. The row that holds what this row holds, `same`: `col アプリ = first(edge where 関数 = "Installing" same アプリID).表示名` (the name an id goes by, from the line that says it; of this table or another). Within the `where`, a name alone is a column of the row looked at, and the row asking is `this.` (below) (`アプリID = アプリID` is refused).
- A condition said once, used again: a subset, `subset Agentタイムアウト where 元 = "agent" and 例外 = "System.TimeoutException"` under 全体, then `count(Agentタイムアウト)`, `pivot … where Agentタイムアウト`, `{{ Agentタイムアウト }}`.
- Values put as others (`OK` as `成功`): `if(状態 = "OK", "成功", 状態 = "NG", "失敗", 状態)` (the levels of a log, however written: `level(重さ)`); many, or kept: a table of the pairs and `join` on it. A name by the words a text holds (a topic, a product): a table of words and names, and the first of its rows whose word the text holds, `first(話題表 where this.入力 has 語).話題 ?? "other"`. The first row that fits, as they are written, says the name; a name of several words has a row for each:
  ```
  table 話題表
    col 語 : text
    col 話題 : text
    - .lys, Lily#
    - LilySharp, Lily#
    - .shosa, Shosa
  ```
- Parts of a date, after a point: `日付.year`, `日付.month` (1 to 12), `日付.day`; of a month, `月.year`, `月.month`. `日付.yearMonth` is the date cut at its month (`2027-01`): group rows by it, not by `.month`, which puts January of two years together. `日付.week` is the date cut at its week, the Monday it begins with (`2027-01-04`, a date): `rows 週 = 時刻.week every week`. `日付.weekday` is the day of the week by its name, `"Mon"` to `"Sun"` in every language, ordered Mon to Sun (`時刻.weekday >= "Sat"`, `by 時刻.weekday`; a pivot's `rows 曜日 = 時刻.weekday every day` has all seven, a day of no row 0); a text that is no day is refused. There is no `month(…)` or `year(…)`.
- Working days: `workday(日付, 3)` (as WORKDAY), `workdays(開始, 終了)` (both counted), `isWorkday(時刻)`; off are `weekend Sat, Sun` (so when not said) and the dates of `holidays 祝日` at the margin, none guessed.
- Parts of a date and time (`datetime`): `時刻.date` (its day: group rows by it), `時刻.hour` (0 to 23), `時刻.minute`, `時刻.second`, and the parts of its date (`.year`, `.month`, `.day`, `.yearMonth`, `.week`, `.weekday`). It is compared with another and with a date (`時刻 < 2027-01-31T10:30`), and one less another is a length of time (below). One day: `時刻.date = 2026-12-04`; several: `時刻.date in (2026-12-04, 2026-12-05)`; a span: `時刻 >= 2026-12-04 and 時刻 < 2026-12-11`. Where it was written (`Z`, `+09:00`) is left out: the time is as it stands in the file.
- A length of time (`timespan`): what a date or a time less another is (`終了 - 開始` → `1:30:00`, `3d 04:00:00`). It is not a number: write one as `250ms`, `90s`, `10min`, `1.5h`, `3d` (a column of lengths written so, or as `0:01:30`, is `: timespan`), and take its number with `.milliseconds`, `.seconds`, `.minutes`, `.hours`, `.days` (all of it: 90s is 1.5 minutes). `所要 > 10min`, `受付日 + 3d` (a date), `開始 - 90min`, `所要 * 2`, `所要 / 2`, `a / b` of two lengths (a number), a number over a length is so many a second (`count(連打) / (last(連打).時刻 - first(連打).時刻)` → `142 1/s`; `in 1/min`), `sum`/`avg`/`min`/`max` of them. A part follows a bracket or a call as it follows a name: `(終了 - 開始).minutes`, `max(時刻).date`. A CSV column is read as lengths only when typed `: timespan`.
- Aggregates: `sum`, `count`, `avg`, `min`, `max`, `median`, `product`, `countn` (how many are numbers), `countDistinct` (different values: on how many days, `countDistinct(日)`), `stdev` and `var` (of a sample), `stdevp` and `varp` (of all there is), and for one of the values: `only` (the one value the rows hold, the version of a run, `only(版)`; rows that hold two are said, SR307), `first` and `last` (by the order of the rows, past empty cells, `first(logs.版)`; `last(版 sort 時刻)` by a column's; of texts `max` goes by the letters, `"25.9.0"` above `"25.10.0"`), written `sum(EXPRESSION where CONDITION same COLUMN, …)` (`count(TABLE where …)`, a table named alone: its rows; `count()`, of this table or a pivot's group; in a formula of a row a name is the row's column first, and a table of that name cannot be said there: SR209). **Between the brackets of an aggregate, a name alone is a column of the rows it goes over or a name of the book (a value, a mark); the row the formula stands on is `this`, and its column `this.COLUMN`**: `sum(金額 where 月 <= this.月)` (a running total), `count(実行 where 時刻 < this.開始)`, `largest(価格表 where 下限 <= this.数量, 下限).単価`; in the time too (`after this.開始`), and the row itself, `during this`. Only `same` names a column of both (`same 月`). Outside an aggregate there is no `this`; the row asking that one is `this.this`, never `TABLE.COLUMN`:
  - `avg(一回目, 二回目, 三回目)`: given two values or more, an aggregate (`sum`, `avg`, `min`, `max`, `median`,
    `stdev`, `stdevp`, `var`, `varp`, `product`, `countn`) is of those values of the row, as a calculator takes them:
    what is empty is left out (a measurement not made), and `countn(…)` says how many were there; none at all is
    empty. A measurement to leave out is made empty first: `if(数え間違い, empty, 二回目)`;
  - `sum(取引.金額)`: a column with its table's name runs over every row of that table, wherever it is written;
  - `sum(金額)`: in a pivot, the rows behind this row (within another aggregate there too:
    `count(where 金額 > avg(金額))` compares with the average of the row's group; `avg(取引.金額)`, with
    that of all); in what a question shows, the rows its `where` keeps (`取引 show count(), max(金額)
    where 科目 = "売上"`: one row, of those rows together); elsewhere, every row of this table;
  - **`same K` keeps, `by K` divides.** `same 月, 科目`: the rows whose 月 and 科目 equal this row's; straight after a row, that row's: `after 印 same 元, wc`, `before last(失敗) within 1min same 元`. `by`: groups (a question, a pair, `all`), and the rows a window runs over (`prev`, `cumsum`, `rank`);
  - `all(T where … by 元, CONDITION)`: of each group, `all(T by 元, any(where 拒否))`, `all(T by 元, count() > 3)`;
  - `max(失敗 show count() by 元)`: over the groups of a question: `only(…)`, the count they all
    have; `count(失敗 show n = count() by 元 having n > 2)`; `largest(…, n).元`; of every day,
    `all(失敗 show n = count() by 日 = 時刻.date every day, n > 0)`;
  - `count(where 版 = 対象)` counts rows, not `count(版 = 対象)`.
- Order: `cumsum(x by 科目 sort 月)` is the running total up to this row, `prev(x)` the value on the
  row before (empty on the first), `next(x)` the row after (empty on the last). `next(時刻) - 時刻`,
  `売上 / prev(売上) - 1`, is empty where there is no such row: no mistake, and not 0 (do not write `?? 時刻`:
  it adds a silence of 0 s). A sum says where it begins: `col 残高 = (prev(残高) ?? 0円) + 金額`.
  `sort` and `by` take a column or a formula of the row (`sort 時刻.date desc`, one alone, an empty one last), not `this`.
  With `where`, the rows that count, the row asking need not be one: `next(時刻 where 種別 = "RES" by
  スレッド)` is the time of the first answer after this line on its thread; `prev(x where …)` the last before; `cumsum(1 where …)` how
  many up to here. The clauses go `where` and `same` (either first), `by`, `sort`, `last`; what else an aggregate takes comes last, after a
  comma (`percentile(x where … same …, 95%)`, `all(T where … same …, CONDITION)`, `largest(T where …, 後 - 前)`). `rank(by 部門 sort 金額 desc)`: where the
  row stands, 1 the largest (no `desc`: the smallest), the same place for the same value (1, 1, 3), none for empty. `avg(売上 by 科目 sort 月 last 3)`: of this row and the two before it (a moving average), empty on the first two.
  Within an aggregate of a pivot, or of a question grouped by `by`, a window is of the rows of the
  group, as in a table of those rows alone: `col 最長 = max(next(時刻) - 時刻)` under `rows 発信` is
  each writer's longest silence (the lines of the other writers between its own are not there): in any
  aggregate, of the rows it counts. Of a row, of the rows of its table (above, Runs).

Units are calculated: `人日 × 円/人日` is `円`, and `円 + 人日` is an error. A power of a unit is written
with a digit or small, `m2` or `m²`, `m/s2` or `m/s²` (shown as m², m/s²): so no unit's name ends in a
digit. `x ^ 2` of a number in m is in m², `sqrt` of it in m again. **Seconds are a unit**: `col 時間 : s`
(`ms`, `min`, `h`, `d` too) is a column of numbers, shown as `16.74 s`, and `時間 * 時間` is in s². Such
a number is the length of time it is wherever it meets one or a day (`時間 > 12s`, `開始 + 時間`,
`timespan(時間)`), and a length of time is its seconds among numbers of units: `距離 / (終了 - 開始)` is
in m/s, `(終了 - 開始) ^ 2` in s². A length of time as a number of seconds for a column: `col T = 終了 -
開始 : s`. (Numbers of two units of time are not added, `s + ms`: say one a length first, `timespan(a) + b`.) A unit is changed into another of its kind with `in`: `長さ in m` (cm to m), `時間 in s`, `(終了 - 開始) in min`, `濃度 in g/L`, `面積 in m²`, a share as a percentage `count(A where …) / count(A) in %`; it binds looser than `+` and tighter than a comparison (`長さ in m > 0.5m`). Soro knows the SI's units and their prefixes (k, c, m, µ, …), the litre and the words of time; of others (円, 件) only the same unit. A type does not change a unit, it checks it: `col L = 長さ : m` of a column in cm is SR302, which says to write `長さ in m`. Numbers are decimal:
0.1 + 0.2 is 0.3.

## 5. Pivot

```
pivot 損益 from 取引
  rows 月
  across 科目
  cell sum(金額)
  col 粗利 = 売上 - 原価
  total cell, 粗利
```

- `rows COLUMN, …`: a row for each value (of a column naming a table, each of its rows). With two or more columns, the combinations the data has rows for are listed (in
  reports, answers and the preview), and they are its rows wherever it is read by them (`count(PIVOT)`,
  `all(PIVOT, …)`, `min(PIVOT.n)`, a table or a pivot made from it); to see one with no rows as 0, spread a
  column with `across` (by its key it is still asked: `PIVOT["a", "x"].n` is 0). It is the key.
  `rows 日 = 時刻.date` (and `across 時 = text(時刻, "HH")`), as a question's `by`: calculated
  in the source (its grid shows it too); without a name it goes by what it is of (`rows 時刻.date`: `date`). `rows 日 = 時刻.date every day`
  (or `rows 週 = 時刻.week every week`, `rows 月 = 時刻.yearMonth every month`, and slots of a length: `rows 区間 = floor(時刻, 5min) every 5min`, `rows 幅 = floor(所要, 100ms) every 100ms`): every day from the first to the last, a day no row has a row of 0; with `across`,
  each column so from its own first day to its last, and empty outside them (a log that keeps fewer days
  than the others is not at 0 where nothing is left of it). (Of a `col`, a 0 says
  that no row was found, not that the log was being written: of a table of several sources, where one
  of them keeps fewer days than the others, say which source the column is of, at its end:
  `col 心拍 = count(where 内容 has "Heartbeat") of agent` is empty before the first day `agent` has
  a row at and after its last. It does not choose the rows counted: `where` does.)
- `across COLUMN` with `cell EXPRESSION` (the word a view spreads by, too): each value of the column becomes a column holding the cell
  expression over the rows behind it. Leave both out for a plain summary.
- `col NAME = EXPRESSION`: one value for the row. An aggregate runs over all the rows behind the
  row, so `col 計 = sum(金額)` is the row's total. The spread columns are names: `売上 - 原価`.
  A spread column whose name is not a name (`2027-01`) is shown and totalled but cannot be used in a
  formula.
- `total cell, …`: `cell` stands for all the spread columns.
- Type a column as a table (`col 科目 : 科目表`) and the pivot has a row or a column for every row of
  that table, in its order, even when no data uses it yet. Do this for `across`, so a formula like
  `売上 - 原価` does not lose a name when a month has no 原価.

## 6. Views and charts

They show tables that are already calculated; they calculate nothing themselves.

```
view 月別 from 月次          chart 累計の推移 from 月次          chart 役割別の金額 from 役割別
  across 月                    kind line                          kind bar
  show 実績, 予算              y 累計                             y 金額
                               by 科目
```

- `view NAME from TABLE`: `across COLUMN` is one of the table's key columns (the table needs two
  or more); each of its values becomes a group of columns, one for each column under `show`. The
  rows are what is left of the key. A pivot spreads one value; a view shows several side by side.
- `chart NAME from TABLE`, and under it `kind KIND`, one of `bar` (bars side by side; the kind when
  none is said), `barh` (bars lying, the names down the left: for long names, or many), `stack` (bars
  one on another: parts of each whole), `hist` (how many rows have a value of `y` in each bin, `bins 0.05s`
  wide; left out, a width is found), `line`, `area` (a line with what is under it filled) and `pie`
  (the parts of one whole: one `y` column, a slice for each row, no `by`; what is zero or less is left
  out). The other lines under it are the same for every kind: `y COLUMN, …` the numbers drawn (one mark for each
  row of the table, in the order it lists them: a pivot's `sort` and `top` too; left out, every column of numbers but the keys), `x COLUMN` what they are drawn along (left out: the key), `by COLUMN` one
  series for each value of that column, of one column drawn. Chart a pivot, not raw rows: at most
  500 places along the bottom are drawn.
- Over a column of numbers (`x 濃度`), a `line`, an `area` and a `scatter` are drawn with each place
  where its number is (0, 0.5, 1, 2 are not one beside the next), and over days, times or months
  where each is in time (a day with no row is a gap); bars, and names, stand one beside the next. `kind scatter` draws points; `line COLUMN, …` under it draws
  those columns as a line through them; `fit NAME` under it draws the line of a fit (6.1). What the
  chart says of itself: `title "検量線"` (in place of its name), `xlabel "濃度 / mg/L"`,
  `ylabel "吸光度"`; `xmin 0` and `ymin 0`, where an axis begins at most (a fit's line goes on to the
  ends, dashed); `legend "測定値", "最小二乗直線"`, what each thing drawn is called, in the order of `y`,
  then `line`, then `fit`; `error 誤差` (± bars, one for each of `y`); `xlog`, `ylog`.

  ```
  chart 検量線の図 from 検量線
    kind scatter
    x 濃度
    y 吸光度
    fit 検量線
    xlabel "濃度 / mg/L"
    ylabel "吸光度"
  ```
- `colors NAME` and `style NAME`, at the margin for every chart or under one: the colors (`standard`,
  or a set of Kakiwari's, `paper`, `ocean`, …) and the shapes (`standard`, `soft`, `sharp`, `fine`).
  A name it does not know is answered with them all. Leave both out unless the user asks for a look.
- In what you read back (`soro_readBook`, `soro check`), a chart is its numbers as a small table:
  check them as you check any other. Of a chart of more places than are shown, those of the
  largest numbers, in the chart's order, with what the rest are ("the other 480 are 0").
- A text quotes a chart by its name, `{{ 累計の推移 }}` on a line of its own (a page under the sentence
  the chart shows): the preview draws it there. Read back, and written out as Markdown, it is a
  line `**chart: NAME** (line, 円)` and the numbers under it.

### 6.1 `fit`: a straight line through the rows

A calibration, a pendulum, anything measured against something else: the line nearest the points
(least squares), with its slope, intercept, correlation and their errors. Do not write the sums of
x·y and x² by hand, nor `var`/`stdev` to make a slope: write a `fit`.

```
fit 直線 from 振り子
  y 周期二乗            // a column, or a formula of the row: y 周期 ^ 2
  x L

value g = 4 * pi() ^ 2 / 直線.slope
value gの誤差 = g * 直線.slopeError / 直線.slope
check 直線.r > 0.999
```

- What it gives, after a point: `.slope` (in the unit of y over that of x: s²/m), `.intercept` (in y's
  unit), `.r` (the correlation of the points), `.r2`, `.n` (the rows it is made of), `.skipped`,
  `.slopeError`, `.interceptError` (standard errors; empty of two points, where nothing is left over
  to tell them), `.xMin`, `.xMax`. `NAME.at(X)`: the line's y at an x; `NAME.xAt(Y)`: the x where the
  line is at a y (a sample's concentration read off a calibration line); `NAME.xAtError(Y, M)`: the
  standard error of that x, Y the mean of M measurements (1 if left out), the line's own uncertainty
  in it; `NAME.inRange(X)`: whether an x is among the points (as SR309 tells). What is given is checked
  for its unit: `直線.at(2)` of a line in m is SR302 (`直線.at(2m)`).
- `NAME` alone is the line in words, `周期二乗 = 4.031 s²/m × L + 0.00014 s² (r = 0.99996, n = 9)`:
  `{{ 直線 }}` in a page; `{{ 直線.slope }}` for one number.
- Under it, when wanted: `where CONDITION` (only those rows), `through origin` (no intercept is found:
  when theory says the line goes through 0, 0), `weight EXPRESSION` (how much each row counts:
  `weight 1 / (誤差 * 誤差)`), `by COLUMN` (a line for each value: `装置別["A"].slope`, and on a row
  `装置別[装置].xAt(吸光度)` reads the line of that row's own value).
- A row whose x or y is empty is left out, and counted: `.skipped`, and `(…, 1 skipped)` in the line
  in words; `check 直線.skipped = 0` says none may be. (A `y` that is a formula of an empty cell,
  `y T ^ 2`, is SR301 as anywhere, not empty: `if(T is empty, empty, T ^ 2)`.) A measurement that is wrong is left out of what
  makes y (`col 使う二回目 = if(数え間違い, empty, 二回目)`), or its row with `where`: say why in a
  text.
- One row, every x the same, no row at all: there is no line, SR308 at the fit, and what reads it is
  that error. Of a fit `by` a column, the values that have no line are said in one SR308.
- Asked beyond its points, `.at(X)` and `.xAt(Y)` give the number all the same, and SR309 says which
  column or value asked, how many rows, and the range the line is made of (a sample of 5.2 mg/L off a
  calibration of 0 to 4 mg/L). Say in the report that the number is extrapolated.
- Residuals: `col 残差 = 周期二乗 - 直線.at(L)` under the table.
- Drawn: a `kind scatter` with `x` and `y` of the fit's columns and `fit NAME` under it (6); along a column of numbers the marks are numbers and the unit is in the axis's words (`L / m`, or `xlabel`). Of a fit
  `by` a column, the chart is split `by` the same column.
- To Excel: SLOPE, INTERCEPT, CORREL, RSQ and LINEST over the table's columns, when the fit is of two
  columns of its table and every row (no `where`, `weight`, `by`, empty cell); else its numbers.
## 7. Solve

When values are to be found rather than given (what price breaks even, how to share out a budget),
write a `solve` block and call `soro_solve`. Do not try values one after another yourself.

```
value 設計工数 = 10人日
value 実装工数 = 20人日
value 総費用 = 設計工数 * 10万円/人日 + 実装工数 * 8万円/人日
value 利益 = (設計工数 + 実装工数) * 12万円/人日 - 総費用

solve 配分
  vary 設計工数, 実装工数
  maximize 利益
  subject to 総費用 <= 450万円
  subject to 設計工数 >= 10人日
  subject to 実装工数 >= 0人日
```

- `vary`: values that are numbers written in the book (`value NAME = 10人日`), not calculated ones.
  `vary 人数 : int, 単価`: a value that must be a whole number (people, machines) says `: int`.
- `maximize FORMULA` or `minimize FORMULA`: one of them, or neither (then values that meet the
  conditions are found: `subject to 利益 = 0円` is "what makes the profit nothing").
- `subject to CONDITION`: a condition, `A <= B`, `A >= B` or `A = B`, with units as anywhere; a line for each
  (no `subject to` alone with its conditions under it). `<` and `>` are refused: a bound is met at
  the bound itself (of whole numbers, `x <= 4` for less than 5).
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
scenario 楽観                    test 通常の利益計算
  given 売上 = 1200万円            given 売上 = 1000万円
  given 原価率 = 55%               given 原価率 = 60%
                                   expect 利益 = 200万円
```

A line each, a word first, as every line of a book: no `given` or `expect` alone with lines under it.

- `scenario NAME`: "what if these values were other ones". Under it `given VALUE = NUMBER` (or a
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
  test 2 rows come to 100万円
    given 単価 = 5万円/人日
    given work show task, days
      - design, 10
      - build, 10
    expect 総額 = 100万円
  ```
- **Ask inside a scenario or a test**: `soro_explain` and `soro_query` take `in` (the scenario's name
  or the test's title) and answer for the book as it is there; a page quotes a scenario's so,
  `{{ g in 外れ値も入れた場合 }}`. A check of the book that does not hold in a scenario is said as that
  (SR252, information): do not weaken a check to quiet it. A failing test is reported with how
  the left side of what it expected came out, so read that first.
- `test WORDS`: "with these values the book must come to this". `given …` lines as a scenario's, and
  `expect CONDITION`, a line for each thing that must hold: any condition, as a `check` says one
  (`expect 利益 = 200万円`, `expect all(明細, 金額 > 0円)`; two numbers are held equal to seven digits). A
  test that fails is an error (SR420). A `check` is about the data; a test is about the formulas,
  whatever the book's own values are. **When you write a model of several formulas, write a test or
  two with numbers you worked out by hand**: they say later whether it still calculates the same.


## 9. What Soro refuses to guess

- **An empty cell is not zero.** Arithmetic on it is an error (SR301), and so is an aggregate over
  cells some of which are empty (SR306). Say what you mean: `特価 ?? 0円`, `sum(金額 ?? 0円)`, or
  `sum(金額 where 金額 is not empty)`. A sum over no rows at all is 0; of
  the rows `before` a time that is empty it is SR306 (3.11).
- **A lookup that finds nothing is an error** (SR310), naming the row. There is no blank and no #N/A.
- **There is no formula for one cell.** An exception is data: a column that is usually empty, and a
  formula that prefers it: `col 単価 = 特価 ?? 役割.単価`.
- **One name, one meaning.** A column and a `value` of one name, where a formula of the table says the name, are refused (SR203). A column and a table of one name (a pivot ジョブ grouped by a column ジョブ): on a row of a table that has the column, the name is the column, and the table cannot be said there (SR209); elsewhere it is the table. Give one of them another name when both are needed.
- **A whole column is not a value.** `明細.金額` needs an aggregate around it, or a row: `明細["設計"].金額`.
  Of a file's table without a key, a row by its place, as `at` gives it: `全体["Agent.log:75177"].内容`.

**Written as other languages write it**: `==`, `&&`, `||`, `!`, `<>`, `is null`, `like`, `between`, `'text'`, `count(*)`, `order by`, `limit` are not Soro; each is refused with how Soro writes it (`=`, `and`, `or`, `not`, `!=`, `is empty`, `has`, `>= and <=`, `"text"`, `count()`, `sort`, `top`).

**The order of a question** (`soro_query`, and a quote in a text):
- `by` groups (`errors show count() by file top 5`); it does not sort as KQL's `top 5 by ms` does: `errors sort ms desc top 5`. A key runs by steps as `rows` does (`by 日 = 時刻.date every day`: a day of no row is 0). `sort NAME desc` after it, by what is shown or a formula, orders the groups; without a `sort`, the groups of the most rows first, but groups by a day, a time, a month or `runs(…)` in that order, unless `top` asks for the largest.
- `show` and `where` are either way round (`errors where status = 401 show count() by file`); a `where` after `by` is of the rows too (`where count() > 1`: said, with the `having` to write).
- A condition of the groups is `having`, after the keys and before `sort`, said by the names of what is shown (`errors show n = count(), 最長 = max(ms) by file having n > 10 sort 最長 desc`).
- A list of rows is sorted by a column, a name `show` gives, or a formula (`sort len(msg) desc`).

**A cell of a log** shows 500 characters of the lines under its row, and says where it is cut; what searches the column itself or reads it to its end (`内容 has …`, `ends`, `match`, `exception`, `firstLine`, `len`, `right`) reads the row whole, from its file. Only a text made of such a cell (`lower(内容)`, `shape(内容)`, `body(内容)`) is of what is kept, and a search of that one says `(Not looked through: …)`.

The same mistake on every row is reported once for the column, with the first row and a count.
A cell that only read a failed cell shows `#SR…` and is not reported again: fix the first.
