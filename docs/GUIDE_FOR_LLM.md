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
   A book it makes is **opened in VS Code** by itself (the answer says so: do not open it again), so
   the user sees the book and its preview as you work on it; VS Code shows what later edits change.
   After a small edit of a book you have read, `show: "findings"` gives the lines of the pages that
   are new and the findings alone.
3. **Read the numbers.** A book that is written is not yet a book that is right: look at the values,
   and at each finding. `soro_explain` shows how one cell got its value.
4. **Write checks as you go.** Work one row out by hand and state it:
   `check 明細["設計"].金額 = 96万円`. State what must hold: a total against a budget, parts
   against their sum. A check that fails shows both sides and every name in it.
5. **Change data** with `soro_editRows`, by key. Change the book with `soro_proposeBook` and
   `edits`. Ask a question without changing anything with `soro_query`.
6. **Hand it on** with `soro_export`: an Excel workbook in which every calculated column, pivot
   and check is a formula over the columns by name, so whoever gets it can change a number and see
   it calculate. It names any column it had to write as values (`cumsum`, `prev`, an aggregate of a
   formula: give that formula a column of its own first).

## 2. A book

```
// items.csv: 品目, 役割, 工数, 特価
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

At the left edge:

| line | meaning |
|---|---|
| `book TITLE` | the book's title, shown at the head of the preview and the report; may be left out (nothing else depends on it). `note TEXT` under it says what it is for |
| `value NAME = EXPRESSION` | one value: a rate, a budget, a version to compare |
| `table NAME from FILE.csv` | reads a CSV file (`.tsv` and `.tab` too; the encoding and the sign between fields are found from the file); `runs/*.csv` reads several with the same header, and so does a list with commas between (`from A.csv, B.csv`: in that order) |
| `table NAME from FILE.txt` with `widths 8, 22, 6` under it | reads a text whose columns stand at fixed places: each column that wide in places of the line (a kana, a kanji or a full-width letter takes two), the last taking what is left. The first line names the columns, or `names A, B, C` does (`names` under a table from a CSV file too: one without a line of names, whose first line is then a row). Empty lines and lines that only rule the table off (`----`) are no rows. Read only |
| `table NAME from FILE.log` | reads rows of JSON (`.jsonl`, `.ndjson`, `.log`: one object on each line, what stands before its `{` left out; `.json`: one array of objects). Each object is a row, its keys the columns; a key inside an object is `outer_inner`. Read only: `soro_editRows` does not write to it |
| `table NAME` | a small table written in the book, with rows `- a, b` under it |
| `table NAME from TABLE` | the same rows as another table, with more columns |
| `show A, B*, *` (under a table or a pivot) | the columns it shows, in this order; without it, all. `*` stands for any letters (`B*`: names that start with B; `*` alone: all the others). The columns not shown are still calculated with |
| `where CONDITION` (under `table B from A`, under a table that reads a file, or a pivot) | only the rows of A the condition holds for (a `where` on each of several lines: each keeps fewer, as `and` between them, the rows to take on one and those to leave out on the next; under a table that reads a file: of the file. Its columns are calculated over every row of the file, in its order, before; `where` and `sort` may use any of them, `next` and `cumsum` too); it is said of A's columns and of the columns B itself calculates for each row (`col 金額 = 数量 * 単価`, `where 金額 > 1万円`), a row at a time, and must come to true or false (`(amount ?? 0円) > 100円 and kind = "tool"`). Not of a column calculated over the rows (`cumsum`, `sum`…): which rows those are is what `where` says (SR234); make a table from B for that. A total over another table, named, is a value of each row as any: `where message has "開始" and count(exec.jobId where message has "終了" by jobId) = 0` |
| `sort A, B desc` (under `table B from A`, or under a table that reads a file) | the order of the rows, by A's columns or by the columns B itself calculates for each row (not one calculated over the rows, as `where`). Under a pivot: the order its rows are listed in (`sort n desc`), shown flat |
| `top N` (under `table B from A`, under a table that reads a file, or a pivot) | only the first N rows, after `sort` (`top 20`). Of a pivot, what is listed and totaled; a formula over the pivot still has all its rows |
| `mask secrets` (at the margin, for the whole book; or under a table), `mask COLUMN` (under a table) | kept out of whatever is shown (report, answers of the tools, `explain`, findings, quoted values and tables, charts, preview): what looks like a secret (a JWT, `Bearer …`, `password=…`, an AWS key) becomes `‹secret›`; a column named becomes `‹masked›`. A table made from it masks the same, and a `value` or an answer that reads what is masked. For logs write it at the margin: a table added later needs no line. What is calculated, filtered, copied and exported reads the data as it is; `‹secret›` written back into a cell is refused |
| `join T on A`, `join T on A = B, …` (under `table NAME from TABLE`) | SQL's join: each row beside every row of T whose B equals its A (`on A`: the column has the same name in both, and is there once; no `on`: every row with every row). A row with no row of T is left out. `left join` keeps it, T's columns empty; `full join` also adds T's rows that no row took. T's columns stand after the table's own under their own names, or as `T.COLUMN` when the name is taken; a formula reads them by that name or as `T.COLUMN` (`col 金額 = 数量 * 商品.単価`). `join T as NAME on …` joins T under another name (needed to join it twice): `NAME.COLUMN`. Several `join` lines are done in order; `where`, `sort`, `col` and pivots made from the table see the joined rows. An empty cell equals nothing. For one value looked up per row, a column typed as a table (`col 役割 : 単価表`, then `役割.単価`) is simpler and keeps the rows |
| `stripes blue` (under a table or a view) | the shade of every other row in its preview: gray, blue, green, orange, violet or off. Not under a pivot |
| ```` ```md ```` … ```` ``` ```` | a text in Markdown: every line from the one that is ```` ```md ```` to the one that is ```` ``` ````. At the margin it is the book's (shown over every table; not indented under `book`); indented under a table, a pivot, a view or a chart, that one's (shown over it). Nothing in it is read as the book (`//` is two slashes). The lines of an indented fence are indented as far as the fence. Several may be written; no other word stands after `md`. For a fence inside the text (a block of code, a score of Lily#: ``` ```lily# ```), open and close the text with four backticks (```` ````md ````), or write the inner fence with `~~~`. Use it to say what the numbers mean: the notes of an analysis, beside the tables they are about |
| `{{ … }}` in a text | quotes the book: `{{ sum(明細.金額) }}` is the value, as the book shows it; `{{ 明細 }}` or `{{ 明細 where 金額 > 100万円 }}` is those rows as a table (the columns the table shows, or those named after `show`, in that order, as `show` chooses them under a table: `{{ 明細 show 品目, 金額 where 金額 > 100万円 }}`; a formula too, named or not: `show 時刻, left(内容, 200), n = len(内容)` (a long text is cut at 120 places, unless its formula says how long it is, as `left` does here); what adds the rows up, alone, is one row, of the rows `where` keeps: `{{ 明細 show 件数 = count(), 合計 = sum(金額) where 金額 > 100万円 }}`; the rows about a moment, or about the marked rows, as `soro_query` gives them: `{{ 全体 show 時刻, 元, 内容 around 終わらないジョブ.開始 within 30s }}` (of a few moments, the rows of each under its time), `{{ robot show 時刻, 内容 marked 2 }}` (a ★ before the marked ones); `sort 金額 desc` and `top 5` after it, as under a table; at most 20 rows, with how many more there are). A value of part of the files (a book checked on some of them) is marked `≈`. The same questions as `soro query`. A column is written with its table (`明細.金額`). What cannot be answered is said in its place (a `⚠`), and is a finding of the book with its line (SR257: read the findings after writing a page); so is a quote, or a line of the book, that searches a text made of a cell that was cut (SR258: `lower(内容) has …`; the column itself, `内容 has …`, is read whole and is none). `at` among the columns of `show` is where each row is written (`{{ 待ち切れ show 時刻, 内容, at }}`: `Robot.log:75177`), in a question as in a quote. A length of time quoted, alone or in a table, is said by its two largest parts, the smaller rounded (`41ms`, `31s`, `5min 24s`, `6d 14h`; `text(x, "…")` says it exactly); a time, as `times "MM-dd HH:mm:ss"` at the margin says times are written (without it: `2026-12-04 00:17:30.627`), in a sentence and in a quoted table alike. So a quote reads well in a sentence as it is: never type a time or a length by hand (a time typed to its second in a page is a finding, SR260). A question that groups is quoted as its table (`around` and `marked` are questions for `soro_query` alone, not quoted): `{{ 全体 show 件数 = count() by 発信 having 件数 > 1000 }}`. Between backticks, the value as code (`` `{{ first(全体).at }}` ``: a value, not rows); in a `~~~` block, the braces as written; `\{{` writes them as written anywhere. A cell of many lines in a quoted table is its first line, with how many more (as the grid shows it). The numbers of a text then follow the data: write `{{ … }}`, never a number copied from a table |
| `page NAME` | a tab of the preview that is text alone: under it only ```` ```md ```` fences (and `note`). With `{{ … }}` it is a report of the book. The tabs stand in the order they are written in the book, and the first written is the first shown |
| `solve NAME` | values to be found (`vary`), so that conditions hold (`subject to`) and something is as large or small as it can be (`maximize`, `minimize`); solved by soro_solve, not by calculating: section 7 |
| `table NAME from A, B`, `table NAME from FILE as A, FILE as B` | sources of different shapes put one under another (a table of the book by its own name, a file with `as` and a name); under it `col NAME`, and under that a line for each source, `A = x` and `B = if(y > 0, y, 0)` (`A, B = x ?? y`: one formula for those): what the column is in that source, a formula of its columns by their names (a source with no line: its column of that name). `col 版?`: the sources' own column, empty in those that have none (a source added later needs no line). A type on the line (`col 額? : 円`) is that of each source's column. One formula for most of them on the `col` line, and lines only for those it differs in: `col 重さ = upper(重さ)`, under it `B = upper(level)` (a formula that reads the column's own name reads each source's; without lines under it too). A column all have by one name is there without a word (`hide` it when a column made from it says it better). `file()` and `line()` in it are of the row each came from: no `col ファイル = file()` in each source. Times each source writes in a zone of its own (`+09:00`, `Z`, none) are told (SR228): a time is read without its zone. `zone +09:00` (under the table, under a source, or at the margin for the book; `zone local`: this machine's): the times written without one are of that zone, and are not told. For logs of several applications looked at by time: `sort` under it |
| `format "{時刻:datetime} [{重さ}] {内容}"`, `pattern "REGEX"` (under a table from a text file) | a log written as text read line by line. `format`: the line as it is written, each column in braces, `{NAME}` to the next blank (the last to the end of the line), `{NAME:TYPE}` of a type (`datetime`, `date`, `time`, `int`, `number`, `word`, `text`: to what follows it; `level`: a log's level as `level()` writes it, `[{重さ:level}]`, so INFO, Information and I are Info, and logs of several writers compare alike); a column before a mark runs to it (`[{重さ}]`: to the `]`; `[]` is an empty one); a tag some lines write and others do not, `[{操作}]?` (empty where a line does not: `[{重さ}] [{発信}] [{版}] [{操作}]? {内容}`; soro_inspectFile says how many [tags] the lines write; one `[{…}]?` for each tag: there is no `[{タグ}]*` for a run of them); a datetime takes the offset written straight after it (`+09:00`), and one written after a blank is its zone, under its name: `{時刻:datetime} {時刻:zone}` (one column, the time with its zone); any other name is written once, and `{_}` is what is read and not kept (no column, as often as wanted: `[{_}] [{_}] {内容}`); every line is read alike; a blank is any blanks, the rest as written; soro_inspectFile gives one. A format that reads none of the lines is refused (SR256, with the first line to hold against it); one that leaves lines unread that begin with a day and a time (with `day`, a time), as rows do, is warned of (SR259, counted over every line of the files: they stand under the row above, and are no rows). `day fileDate()` beside it (or `day 2026-12-01`): the times read as `{NAME:time}` are of that day, the next after one an hour or more earlier than the line before (a log over midnight). `pattern`, for a line no format says: the named groups of the regular expression are the columns (`pattern "^(?<時刻>\S+ \S+) \[(?<重さ>\w+)\] (?<内容>.*)$"`). A line either does not read goes on the row above, in its last column (the message a log writes on the line under its time goes into 内容 so, when the format reads every [tag] of that line). `rest 本文` beside it: those lines go into a column of that name instead (when the line leaves tags in its last column: soro_inspectFile says which). The files of a pattern (`Robot*.log`) are read in the order of the first time each writes, when each writes its day (files written over the same hours, `…Studio.log` and `…Studio.Project.log` of a day, are then not in the order of time, and `first`, `last`, `after`, `prev` go by the order of the rows: SR261 says so, and `sort 時刻` under the table puts them in order); files named one by one, in the order written. `lines "REGEX"` beside it: only the lines this finds are read, the others are left out first (`lines "^\d{2}:\d{2}:\d{2}"`: the lines of a log that start with a time, not the bodies of answers between them; never where the lines under a row are what it says) |
| `from Logs/**/*.log`, `from "C:/Data/Logs/*.log"`, `folder "C:/Data/Logs"` | `*` and `?` within a name, `**` for any folders below; a path in quotes is as written (spaces, a drive: the book need not stand beside the data); `folder` at the margin, once: the folder every `from` that is not a whole path is found in (the long part written once; pointed at another machine's logs by that line alone; a place every PC has in its user's own folder is written so, `folder "%LOCALAPPDATA%/UiPath/Logs"` or `~/…`, and the book reads the same files on another's PC: any variable of the environment, in a `from` too); `folder()`, `folderPath()`, `stem()` say which file; `fileDate()` the day its name says (`2025-11-30_Orch1.log`, `20251130.log`, or a folder's name), and `datetime(fileDate(), 時刻)` a time of day on that day (`day fileDate()` beside a `format`: its `{時刻:time}` so, over midnight too); `asof()` when the files the book reads were last written (`{{ asof() }}` on a page: what the numbers are as of, of a log written on) |
| `text(v)`, `text(v, "FORMAT")`, `number(t)`, `date(t, "FORMAT")`, `datetime(t, "FORMAT")`, `len`, `trim`, `lower`, `upper`, `left(t, n)`, `right(t, n)`, `mid(t, from, n)`, `replace(t, old, new)`, `match(t, "REGEX")`, `shape(t)`, `level(t)`, `exception(t)`, `firstLine(t)`, `body(t)` | text taken apart and read (`level`: a log's level however it is written, one of Trace, Debug, Info, Warn, Error, Fatal: `INF`, `Information` and `I` are Info, another text stays; `exception`: the first exception a text names, with what it says on its line, `System.TimeoutException: Connect timed out`; `firstLine` and `body`: the first line that is not empty, and the lines after it; `shape`: each run of digits made 9 (but a short one straight after a letter, part of a name: `Win32`, `x64`, `v1`; and a code, capitals then at most five digits, which stays to be read and searched for: `NU1801`, `CS0246`), each GUID `<guid>`, a number in hex (`0x80004005`, a trace's id) `<hex>`, what a URL asks after `?` `?…`, so messages that differ only by an id, a time or a count are one: `by shape(内容)`; `shape(内容, "Status:\d+")` keeps what the pattern finds as it is): a time written in a way of its own (`datetime(when, "dd/MM/yyyy HH:mm:ss")`), a part of a message (`match(内容, "code=(\d+)")`: with a group, what it holds; nothing found: empty; `^` and `$` are the start and end of each line of a cell, so `(\d+)ms$` finds the end of a log line with a stack trace under it). An empty cell gives an empty one. A time in a formula: `2027-01-05 10:00:00` or `2027-01-05T10:00:00` |
| `percentile(c, 95%)`, `next(c)`, `timespan(t)`, `250ms` | the value 95% of a column are at or under (as Excel's PERCENTILE.INC; which one right after the column, clauses after it: `percentile(c, 95% where …)`); the row after this one (as `prev` is the row before; `next(時刻 by スレッド)`: of the same thread; empty at the end); a length of time from a text (`"4100ms"`, `"2.5s"`); milliseconds as a length of time. A row whose cell is empty is not chosen by `where` or `mark` (no error); `max`, `min`, `median` and `percentile` pick among the cells that hold a value; `sum`, `avg` and a `check` still say an empty cell. An empty cell `= ""` |
| `file()`, `stem()`, `ext()`, `path()`, `folder()`, `folderPath()`, `line()`, `lineCount()`, `source()` | in a `col` of a table that reads files: what the row is read from (the file's name, that without its ending, the ending, its path, the name and the path of its folder (`folder(2)`: one up), its line, how many lines of the file it is with those under it: `sum(lineCount())` of a group is how much of a log it takes) and, in a table of several sources, the source's name. Text is put together with `+` (`level + ": " + message`) |
| `mark at FILE:LINE` (at the margin), `mark NAME = ROW` (at the margin), `mark CONDITION` (under a table) | rows that are bookmarked. A row by a name, the row a finding rests on: `mark 最後の心拍 = 全体["internal/Robot0.log:37245"]`, `mark 起動失敗 = first(全体 where 内容 has "RegisterListenerPort timed out")`: a value that is that row (`{{ 最後の心拍.時刻 }}` at `{{ 最後の心拍.at }}` in a page), and the row marked, so the page and the ★ are of one row; one that finds no row, or is no row, is said (SR254). A row of a file by the file and the line it is on, at the margin of the book (`mark at web.log:120, db.csv:3`): it is that row in every table that reads the file; a file of a name the book reads in more than one folder by as much of its path as tells it (`mark at internal/Robot.log:120`: a name that is more than one file is told, SR235). By a condition, under the table (`mark 内容 has "timeout"`; `A has "text"`: the text holds it somewhere, large and small letters alike: a part of a word too, unlike KQL's `has`; `has word "429"` only as a word of its own); a row of no file by its key, under its table (`mark at "設計"`). Ask `TABLE marked` for them, `TABLE marked 5` for each with 5 rows before and after, `TABLE marked within 30s` with the rows 30 seconds before and after (by the table's time: of every source of a table of several; `marked before 10s after 3min`: so long before and so long after; `TABLE where CONDITION marked …` looks only at the rows it keeps, and so does `TABLE where CONDITION around MOMENTS within 30s`; `TABLE show A, B where … around …`: those columns, as in any question of rows; `TABLE show count() by 元 around MOMENTS before 2s after 5min` counts the rows about them (`around` before `by` or after it); of a few marks or moments, the rows of each under it): write a mark, then read what happened about it. A place with a blank in its path is in quotes, as `from` writes it: `mark at "OneDrive - UiPath/Robot.log:120"`. A place that marks no row (no file of that name, or no row begins at that line) is told (SR254): every other marks one. A row a `mark at` names has ★ before it, one only a condition marks *; a row may be both, and `mark at` can name a row a condition marks |
| `scenario NAME` | the book with other values (`VALUE = NUMBER` under it), laid out beside it in the table `scenarios`: section 8 |
| `test WORDS` | what the book must come to with given values (`given`, `expect`): section 8 |
| `readonly` (under a table; at the margin for the whole book) | the reader does not change its cells from the preview (a person types into the cells of the data there; write it for data that must stay as it is) |
| `hide A, B*` (under a table or a pivot) | columns it does not show (the shorter way when few are to be hidden); with `show`, taken from what `show` gives. They are still calculated with |
| `spans "d日h時間m分s秒"` (at the margin) | the words a length of time is said with where a text quotes one (days, hours, minutes, seconds, each after its letter): `{{ 所要 }}` is then 5分24秒, its two largest parts, the smaller rounded. Without it: `5min 24s` |
| `pivot NAME from TABLE` | a summary: section 5 |
| `pair NAME from TABLE` | what the rows of a log begin and end, a row for each beginning. Under it: `start 開始 = CONDITION` (the rows that begin; the column holds their time), `end 終了 = CONDITION` (the rows that end; the column holds the time of the next that ends the row, of the same `by`, before another begins: empty where none does), `by COLUMN, …` (what the two have alike, a job's id; left out: the next row that ends), `time COLUMN` (the column of times, where the source's `format` names none as `{…:datetime}`: rows of JSON, a CSV file). `col 所要 = 終了 - 開始` is empty where it did not end. The other columns are those of the row that begins (shown: `by`, the two times, its `col`s; `show *` for all). `where`, `sort`, `top`, `show`, `hide`, `total`, `check`, `warn`, `mark`, `note` as under a table. Ends with nothing begun before them are counted (SR262) |
| `view NAME from TABLE` | a table laid out across one of its key columns: section 6 |
| `chart NAME from TABLE` | columns of a table drawn, with `kind bar` (or `barh`, `stack`, `line`, `area`, `pie`) and `y COLUMN, …` under it (left out: every column of numbers): section 6 |
| `check EXPRESSION` | must be true; `warn EXPRESSION` for a warning instead of an error (`warn 実績 <= 予算 * 110%`). `check "LABEL" EXPRESSION`: what it is called where it is shown (`check "parts add up to the total" sum(明細.金額) = 合計`; `warn "LABEL" …` too) |

Under `table`:

| line | meaning |
|---|---|
| `key COLUMN, …` | the column(s) that name a row; a repeated key is an error |
| `col NAME : TYPE` | the type of a column of the data |
| `col NAME = EXPRESSION` | a calculated column, for every row; `: TYPE` after it checks the result. A condition as a column: `col RobotJS接続失敗 = (元 = "robot" and 例外 has "Connect timed out")`; without the parentheses it is read the same (the first `=` names the column), they are for the reader |
| `total COLUMN, …` | columns shown in the total row |
| `check EXPRESSION`, `warn EXPRESSION` | checked for every row (`check "LABEL" EXPRESSION` as above) |
| `- a, b` | a row of an inline table: the key columns first, then the `col` lines without a formula, in order |
| `note TEXT` | what the table is; indented under a `col`, what the column is |

## 4. Types and expressions

Types: `int`, `number`, `text`, `date`, `datetime` (`2027-01-31 10:24:19`, as a log writes it: `2027-01-31T10:24:19.09+09:00`), `timespan` (a length of time: `1:30:00`), `yearMonth` (a month of a year: `2027-01`; what `日付.yearMonth` makes, while `日付.month` is 1 to 12), `bool`, `%`, a unit (`円`, `人日`, `円/人日`, `件`:
any name), or the name of a table with one key column (the cell then names a row of it). A column
without a type takes the narrowest one all its cells fit.

- Numbers: `80000`, `4_000_000`, `1.5`, `400万`, `2億`, with the unit right after: `400万円`,
  `80000円/人日`, `10%`. **No commas in numbers.**
- `2027-01-31` is a date and `2027-01` a month, so **put spaces around `-`** when you subtract.
- Text is `"…"`; a quote inside it is written twice, `"Started ""C:\x.dll"""` (as CSV, Excel and SQL). Also `true`, `false`, `empty`.
- Operators, loosest first: `??`, `or`, `and`, `not`, `= != < <= > >=`, `+ -`, `* /`.
- Names: a column of the row, a `value`, `TABLE["key"].COLUMN` (one cell; the brackets take
  expressions, so `予算表[月, 科目].予算` works too; a pivot's row alike, of its `rows`, a calculated one too:
  `サービス稼働["UiPath.Service.UserHost", "25.10.19.0"].最初`; `稼働[1].終了`, the first run), `COLUMN.COLUMN`
  (from a column typed as a table to a column of the row it names). In a text, a time short: `{{ text(稼働[1].終了,
  "MM-dd HH:mm") }}`; a length of time in words: `{{ text(稼働[2].開始 - 稼働[1].終了, "d日h時間") }}` (6日14時間 for 6 days 13:56: to the nearest of the smallest part written, as a quote says a length; `"d日h時間m分"` for 6日13時間56分). The words every quoted length is said with, once for the book: `spans "d日h時間m分s秒"` at the margin (then `{{ 所要 }}` is 5分24秒, its two largest parts).
- Functions: `if(c, a, b)`, and with more ways a condition and its value each, the last what is left: `if(level has "err", "Error", level has "warn", "Warn", level)`; `round(n, digits)`, `abs(n)`.
- Texts within a text, large and small letters alike: `内容 has "timeout"`, `内容 starts "Started "`, `内容 ends ".dll"`, each with `not` (`内容 not has "Heartbeat"`), and any of several in parentheses, `内容 has ("timed out", "refused")`, `内容 not has ("Heartbeat", "Connect timed out")` (none of them). The 内容 of a log holds the lines under its row too (a stack trace, the body of an answer): `内容 has "429"` finds those whose trace says it as well; `firstLine(内容) has "429"` the row's own line alone. A number or a short word as a word of its own, not inside another: `内容 has word "429"` (`HTTP response 429`, not `Duration 14290ms`).
- One of several: `重さ in ("Error", "Warn")`, `重さ not in ("Info")` (as SQL). Levels are texts:
  Warn and above is `重さ >= "Warn"`: two levels are compared by how grave they are (Trace, Debug, Info, Warn, Error, Fatal), not by their letters, and are listed so (`across 重さ`, `sort 重さ desc`, `max(重さ)`: the gravest). The level as `level()` writes it, in quotes: `"Warn"`, not `"WARNING"` (said) nor a bare `Warn`.
- One row of a table, in its order: `first(全体 where 内容 has "UserHost.dll")`, `last(…)`; of the rows after or before a row or a time, by the table's time: `first(全体 where 重さ >= "Error" after 印)`, `last(実行 before 開始)` (what came next, what came last before: `first(… after 印).時刻 - 印.時刻` is how long after); `after 開始 within 2min`: no later than that, so what is far and has nothing to do with it is not taken (none found: empty, and so is how long until it). A column holds such a row, found once: `col 次 = first(全体 where 重さ >= "Error" after 時刻 within 2min)`, then `次.時刻 - 時刻`, `次.内容`, `次.at` (the grid shows where it is written); a column of it after a point, and `.at` where it is written: `{{ text(first(全体 where 重さ = "Error").時刻, "HH:mm:ss") }}` at `{{ first(全体 where 重さ = "Error").at }}`; two of them less one another, how long between. A `value` holds such a row, and its columns are taken from it: `value 停止 = last(robot where 発信 = "UiPath.Service.UserHost" and 時刻 < 2026-12-05 00:00:00)`, then `{{ 停止.時刻 }}` at `{{ 停止.at }}`. A finding quotes a row so, not by hand. Empty when no row holds it. (With a column in place of the table, `first(版)`, it is an aggregate: the first value of the rows, below.)
- A condition said once, used again: a column of true and false, `col Robotタイムアウト = 元 = "robot" and 例外 = "System.TimeoutException"`, then `count(全体.行 where Robotタイムアウト)`, `pivot … where Robotタイムアウト`, `{{ 全体 where Robotタイムアウト }}`.
- Values put as others (`Information` as `INFO`): `if(重さ = "Information", "INFO", 重さ = "Warning", "WARN", 重さ)`; many, or kept: a table of the pairs and `join` on it.
- Parts of a date, after a point: `日付.year` (2027), `日付.month` (1 to 12), `日付.day`; of a month, `月.year` and `月.month`. `日付.yearMonth` is the date cut at its month (`2027-01`): group rows by it, not by `.month`, which puts January of two years together. There is no `month(…)` or `year(…)`.
- Parts of a date and time (`datetime`): `時刻.date` (its day: group rows by it), `時刻.hour` (0 to 23), `時刻.minute`, `時刻.second`, and the parts of its date (`.year`, `.month`, `.day`, `.yearMonth`). It is compared with another and with a date (`時刻 >= 2027-01-31`, `時刻 < 2027-01-31T10:30`), and one less another is a length of time (below). One day: `時刻.date = 2026-12-04`; several: `時刻.date in (2026-12-04, 2026-12-05)`; a span: `時刻 >= 2026-12-04 and 時刻 < 2026-12-11`. Where it was written (`Z`, `+09:00`) is left out: the time is as it stands in the file.
- A length of time (`timespan`): what a date or a time less another is (`終了 - 開始` → `1:30:00`; from a day on `3d 04:00:00`). It is not a number: write one as `250ms`, `90s`, `10min`, `1.5h`, `3d` (these five words are not units: `col x : ms` is refused; a column of lengths is `: timespan`), and take its number with `.milliseconds`, `.seconds`, `.minutes`, `.hours`, `.days` (all of it: 90s is 1.5 minutes). `所要 > 10min`, `受付日 + 3d` (a date), `開始 - 90min`, `所要 * 2`, `所要 / 2`, `a / b` of two lengths (a number), `sum`/`avg`/`min`/`max` of them. A part follows a bracket or a call as it follows a name: `(終了 - 開始).minutes`, `max(時刻).date`, `fileDate().year`. A CSV column is read as lengths only when typed `: timespan`.
- Aggregates: `sum`, `count`, `avg`, `min`, `max`, `median`, `product`, `countn` (how many are numbers), `countDistinct` (how many different values: on how many days, `countDistinct(日)`; in how many jobs), `stdev` and `var` (of a sample), `stdevp` and `varp` (of all there is), and for one of the values: `only` (the one value the rows hold, the version of a run, `only(版)`; rows that hold two are said, SR307), `first` and `last` (by the order of the rows; `last(版 sort 時刻)` by a column's; of texts `max` goes by the letters, `"25.9.0"` above `"25.10.0"`), written `sum(EXPRESSION where CONDITION by COLUMN, …)` (`count(TABLE where …)`, a table named alone: its rows; `count()`, of this table or a pivot's group; in a formula of a row a name is the row's column first, so a pivot may be named as the column it groups by):
  - `sum(取引.金額)`: a column with its table's name runs over every row of that table, wherever it is written;
  - `sum(金額)`: in a pivot, the rows behind this row (within another aggregate there too:
    `count(where 金額 > avg(金額))` compares with the average of the row's group; `avg(取引.金額)`, with
    that of all); in what a question shows, the rows its `where` keeps (`取引 show count(), max(金額)
    where 科目 = "売上"`: one row, of those rows together); elsewhere, every row of this table;
  - `by 月, 科目` keeps the rows whose 月 and 科目 equal this row's;
  - `count(where 版 = 対象)` counts rows.
- Order: `cumsum(x by 科目 sort 月)` is the running total up to this row, `prev(x)` the value on the
  row before (empty on the first), `next(x)` the row after (empty on the last). What lies between the two rows, `next(時刻) - 時刻`,
  `売上 / prev(売上) - 1`, is empty where there is no such row: no mistake, and not 0 (do not write `?? 時刻`:
  it adds a silence of 0 s). A sum says where it begins: `col 残高 = (prev(残高) ?? 0円) + 金額`.
  With `where`, the rows that count, the row asking need not be one: `next(時刻 where 種別 = "RES" by
  スレッド)` is the time of the first answer after this line on its thread (a request and its answer
  on two lines with no id to join them); `prev(x where …)` the last before; `cumsum(1 where …)` how
  many up to here. The clauses go `where`, `by`, `sort`.
  Within an aggregate of a pivot, or of a question grouped by `by`, a window is of the rows of the
  group, as in a table of those rows alone: `col 最長 = max(next(時刻) - 時刻)` under `rows 発信` is
  each writer's longest silence (the lines of the other writers between its own are not there). In
  what a question shows, it is of the rows its `where` keeps.
- Runs: `runs(時刻 gap 5min)` is which run of rows this row is in, 1, 2, …: a run ends where 5 minutes
  pass without a row (`where …`: of those rows alone; `by 発信`: the rows of each writer apart; beside
  other keys, `by 発信, 区間 = runs(…)` in a question or `rows 発信, 区間 = runs(…)` of a pivot, of each
  of their groups: each writer's runs. The runs of every row, split by writer, are a column of the
  table, `col 区間 = runs(時刻 gap 10min)`, which is of all its rows, then `rows 区間, 発信`). The
  times a service ran, as values: a pivot `where 発信 = "Svc"` of `rows 区間 = runs(時刻 gap 5min)` with
  `col 開始 = min(時刻)`, `col 終了 = max(時刻)` (a pivot's `where` is of the windows of its `rows` too:
  the runs of Svc's rows, not of every row; so is the `where` of a question, `全体 show min(時刻) where … by
  区間 = runs(時刻 gap 10min)`). The times it was down, between them, in the same pivot: `col 止まった =
  prev(終了)` (the run before's end: `prev` in a pivot is of its rows; of several writers, `prev(終了 by
  発信)`), `col 止まっていた = 開始 - prev(終了)` (empty for the first); `{{ 稼働 }}` in a page says when it ran and when it was down. Whether a row falls in one of
  them: `count(稼働 where 開始 <= 時刻 and 時刻 <= 終了) > 0` (`時刻` is the row's, 開始 and 終了 the run's:
  `check count(タイムアウト where count(稼働 where 開始 <= 時刻 and 時刻 <= 終了) > 0) = 0`). One thing a
  log writes on two lines (a WARN and an ERROR of the same moment) is one run: `col 事象 = runs(時刻 gap
  1s)` in a table of those rows, and `max(T.事象)` is how many times it happened.
- A time is written as a log writes it, anywhere in a formula: `if(時刻 < 2026-12-02 15:08:38, "前", "後")`.

Units are calculated: `人日 × 円/人日` is `円`, and `円 + 人日` is an error. Numbers are decimal:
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

- `rows COLUMN, …`: a row for each value (of a column naming a table, each of its rows; of a `yearMonth`, each
  month in between too). With two or more columns, the combinations the data has rows for are listed (in
  reports, answers and the preview); to see one with no rows as 0, spread a column with `across`. It is the key.
  `rows 日 = 時刻.date` (and `across 時 = text(時刻, "HH")`), as a question's `by` says it: a column of the source,
  calculated there, that the pivot groups by (the source's grid shows it too). `rows 日 = 時刻.date every day`
  (or `every month`): every day from the first to the last, a day no row has a row of 0; with `across`,
  each column so from its own first day to its last, and empty outside them (a log that keeps fewer days
  than the others is not at 0 where nothing is left of it). (Of a `col`, a 0 says
  that no row was found, not that the log was being written: of a table of several sources, where one
  of them keeps fewer days than the others, say what is not known as empty,
  `value 記録の初日 = min(robot.時刻).date` at the margin and `col 心拍 = if(日 < 記録の初日, empty, count(where 内容 has "HeartbeatV2"))`.)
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
  one on another: parts of each whole), `line`, `area` (a line with what is under it filled) and `pie`
  (the parts of one whole: one `y` column, a slice for each row, no `by`; what is zero or less is left
  out). The other lines under it are the same for every kind: `y COLUMN, …` the numbers drawn (one mark for each
  row of the table, in the order it lists them: a pivot's `sort` and `top` too; left out, every column of numbers but the keys), `x COLUMN` what they are drawn along (left out: the key), `by COLUMN` one
  series for each value of that column, of one column drawn. Chart a pivot, not raw rows: at most
  500 places along the bottom are drawn.
- `colors NAME` and `style NAME`, at the margin for every chart of the book or under one chart for
  that chart: what the charts are drawn in, and with what shapes. Colors: `standard` (Soro's own,
  on the ground of the editor) or a set of Kakiwari's by its name (`paper`, `field`, `classic`,
  `calm`, `vivid`, `ocean`, `slate`, `dusk`, `sakura`, `ember`, `night`, `ink`: drawn on that
  set's ground, five series at most). Styles: `standard`, `soft`, `sharp`, `fine`. Leave both out
  unless the user asks for a look.
- In what you read back (`soro_readBook`, `soro check`), a chart is its numbers as a small table:
  check them as you check any other.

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
  subject to
    総費用 <= 450万円
    設計工数 >= 10人日
    実装工数 >= 0人日
```

- `vary`: values that are numbers written in the book (`value NAME = 10人日`), not calculated ones.
  `vary 人数 : int, 単価`: a value that must be a whole number (people, machines) says `: int`.
- `maximize FORMULA` or `minimize FORMULA`: one of them, or neither (then values that meet the
  conditions are found: `subject to` with `利益 = 0円` is "what makes the profit nothing").
- `subject to`: one condition a line under it, `A <= B`, `A >= B` or `A = B`, with units as anywhere.
- **A value may become anything, less than nothing too.** Say `>= 0` where that is meant; when you
  forget, the answer is `unbounded` and says so.
- Calculating the book solves nothing: `soro_solve` does, and writes the numbers found into the
  `value` lines. `soro_readBook` shows how every solve stands with the values written (each condition
  with both its sides), so you see when data changed and a condition no longer holds.
- Read the standing it answers with: `optimal` (the best there is: what is asked is linear in the
  values), `found` (the conditions are met; or one value that makes one equation hold, where it is not
  linear), `infeasible` (the conditions cannot all hold: loosen one), `unbounded` (add the missing
  bound), `not linear` (values multiplied with one another, or in an `if`: Soro does not solve that;
  restate it, or fix one of the values), `wrong` (what to fix in the block).


## 8. Scenarios and tests

```
scenario 楽観                    test 通常の利益計算
  売上 = 1200万円                  given
  原価率 = 55%                       売上 = 1000万円
                                     原価率 = 60%
                                   expect
                                     利益 = 200万円
```

- `scenario NAME`: "what if these values were other ones". Under it `VALUE = NUMBER` (or a formula),
  one a line, for values of the book. The book is not changed: every scenario is calculated beside
  it, and `soro_readBook` shows the table `scenarios`: a row for each value that comes out otherwise
  in one of them, a column for the book as written and one for each scenario. Write scenarios
  instead of copying a model to change its inputs, and instead of changing the book to see.
- **Rows of a table can be given too**, in a scenario or under `given`: a line `TABLE show COLUMN, COLUMN`
  and under it one row a line, `- a, b` (as a table written in the book has its rows). The table then
  has these rows and no others; a column not named is empty. This is how the formulas of columns are
  tested: give three rows, and say what the total must be. It works for a table that reads one CSV
  file (the file is not touched) or is written in the book; give rows to the table another is made from.

  ```
  test 2 rows come to 100万円
    given
      単価 = 5万円/人日
      work show task, days
        - design, 10
        - build, 10
    expect
      総額 = 100万円
  ```
- **Ask inside a scenario or a test**: `soro_explain` and `soro_query` take `in` (the scenario's name
  or the test's title) and answer for the book as it is there. A failing test is reported with how
  the left side of what it expected came out, so read that first.
- `test WORDS`: "with these values the book must come to this". `given` with values under it,
  `expect` with what must hold under it (`A = B`, `A <= B`, `A >= B`). A test that fails is an error
  (SR420) at the line of what was expected. A `check` is about the data; a test is about the
  formulas: it holds whatever the book's own values are. **When you write a model of several
  formulas, write a test or two with numbers you worked out by hand**, and when you change a
  formula later, the tests say whether it still calculates the same.


## 9. What Soro refuses to guess

- **An empty cell is not zero.** Arithmetic on it is an error (SR301), and so is an aggregate over
  cells some of which are empty (SR306). Say what you mean: `特価 ?? 0円`, `sum(金額 ?? 0円)`, or
  `sum(金額 where 金額 != empty)`. A sum over no rows at all is 0.
- **A lookup that finds nothing is an error** (SR310), naming the row. There is no blank and no #N/A.
- **There is no formula for one cell.** An exception is data: a column that is usually empty, and a
  formula that prefers it: `col 単価 = 特価 ?? 役割.単価`.
- **One name, one meaning.** A column and a `value` of one name, where a formula of the table says the name, are refused (SR203). A column may have the name of a table (a pivot ジョブ grouped by a column ジョブ): on a row the name is the row's column, and `ジョブ.秒` is the table's column where the column's value has no such part.
- **A whole column is not a value.** `明細.金額` needs an aggregate around it, or a row: `明細["設計"].金額`.
  Of a file's table without a key, a row by its place, as `at` gives it: `全体["Robot.log:75177"].内容`.

**Written as other languages write it**: `==`, `&&`, `||`, `!`, `<>`, `is null`, `like`, `between`, `'text'`, `count(*)`, `order by`, `limit` are not Soro; each is refused with how Soro writes it (`=`, `and`, `or`, `not`, `!=`, `= empty`, `has`, `>= and <=`, `"text"`, `count()`, `sort`, `top`). In `soro_query`, `by` groups (`errors show count() by file top 5`; `sort NAME desc` after it, by the names of what is shown, orders the groups; without a `sort`, the groups of the most rows first, but groups by a day, a time, a month or `runs(…)` in that order, unless `top` asks for the largest); it does not sort as KQL's `top 5 by ms` does: `errors sort ms desc top 5`. Before `by`, `show` and `where` are either way round (`errors where status = 401 show count() by file`); a `where` after `by` is of the rows too (the answer says it was read so), unless it adds up rows or names what is shown (`where count() > 1`: said, with the `having` to write); of the groups it is `having`, after the keys and before `sort`, said by the names of what is shown (`errors show n = count(), 最長 = max(ms) by file having n > 10 sort 最長 desc`; in the book, the same is a pivot and a table from it with a `where`, as the answer writes them out). A list of rows is put in order by a column or by a name `show` gives a formula (`errors show file, 長 = len(msg) sort 長 desc top 5`). A cell of a log shows 500 characters of the lines under its row, and says where it is cut; what searches the column itself or reads it to its end (`内容 has …`, `ends`, `match`, `exception`, `firstLine`, `len`, `right`) reads the row whole, from its file. Only a text made of such a cell (`lower(内容)`, `shape(内容)`, `body(内容)`) is of what is kept, and a search of that one says `(Not looked through: …)`.

The same mistake on every row is reported once for the column, with the first row and a count.
A cell that only read a failed cell shows `#SR…` and is not reported again: fix the first.
