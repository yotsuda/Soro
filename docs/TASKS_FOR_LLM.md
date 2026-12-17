# Doing a task with Soro

How to go about each kind of task, step by step. The grammar is in the other part (`write`, and `write:logs` for a log written as text, several sources, `zone`, marks, `mask`, `pair`, rows in time and runs); this
part says which tools, in which order, and what goes wrong. Every snippet here was run.

## Always

- Look at a data file with `soro_inspectFile`, not by reading it. It gives each column's kind, empty
  cells and odd cells, and a start for the table. Its `key` line is a guess from distinct values:
  drop it for logs and for any file where a value may repeat.
- Write and change a book only with `soro_proposeBook` (it writes nothing that cannot be read; and no
  whole `text` over a book you have not read, unless you say `replace: true`: a book of an earlier
  session you were told to leave alone stays, and yours goes to another path). Change
  rows of a CSV file only with `soro_editRows` (by key, or `#3` in a table without one; all or nothing). Never write either as text.
- Ask with `soro_query` and `soro_explain` instead of `soro_readBook` with many rows: they answer the
  question, not the whole book. `rows` keeps `soro_readBook` short.
- The tools read the files on the disk. What the user typed in VS Code and did not save is not
  there: if numbers differ from what the user says, ask them to save.
- Leave what you found in the book (a `check`, a `mark`, a pivot, a `note`): the user sees it in the
  preview, and the next session reads it. Say rows by file and line (`db.csv:2`).

## Logs: what happened, across applications, by time

Rules and examples first. Why each rule is there (what went wrong without it) is in "Logs: what
went wrong for others", after the two sections on logs.

**In short**:

1. **`soro_inspectFile` on the folder**: it sorts the files into their kinds and gives a book to start
   from, a table for each kind (with its `format`), one table of them all by time, and a `pair` where
   rows begin and end something; read on a few files, with what is wrong with it. `soro_proposeBook`
   with that text. (On a file or a pattern of files: that kind alone, with its first lines.)
2. Look at what it made: the names, a `zone` where SR228 asks for one, what it could not read.
3. **`soro_query` `全体 overview`**, before anything else is asked: who wrote and when, how often each
   writes and where it was silent for long against that (with the rows a silence stands between),
   the levels, the commonest kinds of row. Do not start from the levels. Where it says a kind of
   row was "written only while another was silent", those rows may be that other being down (a
   client that cannot connect), not a fault of their own: read them so before counting them as errors.
4. Then what the overview points at, by questions of your own: `全体 show count() by 元, 型 =
   shape(firstLine(内容))`, `全体 show 最初 = min(時刻), 最後 = max(時刻), 件数 = count() by 元, 発信, 版`.
5. When it ran and when it stopped: a pivot of `rows 発信, runs(時刻 gap usual)` (with a name,
   `rows 発信, 区間 = runs(…)`, the number of the run is a column as well, which on a page says nothing;
   the runs are counted
   from 1 for each of the keys written before it, 発信 A its 1, 2, 3 and 発信 B its own). A silence the overview
   listed, to name the row before it and the row after: the `pair` of a `gap` it gives. What was begun and
   not ended (a job, a request): a `pair` (`soro_inspectFile` writes it for a log whose columns say so: "Its rows begin and end something").
6. Read about what you found: `全体 around TIME within 30s`, `全体 at FILE:LINE` for a row whole.
7. Mark the rows that carry the finding (`mark NAME = first(全体 where …)`), and write a `page` whose
   numbers and places are all quoted (`{{ NAME.時刻 }}`, `{{ NAME.at }}`), none written by hand. How
   they are said, once at the margin of the book: `times "yyyy-MM-dd HH:mm:ss"` for a time, `spans
   "d日h時間m分s秒"` for a length of time (19秒, 6日14時間: in the language of the page; with blanks,
   `spans "d 日 h 時間 m 分 s 秒"`, 6 日 14 時間). Where
   the finding is when, or where things gather, one chart of the pivot that shows it; where it is a
   row, none.
8. Read the findings of the book after each change: SR259 (lines not read), SR261 (rows not in the order of
   time: files named one by one; a pattern's files are put together by time), SR257 (quotes not answered).

**Traps**:
- A number looked for is a number of its own, with no digit or letter (a–z) beside it: `has "429"` is in
  `HTTP 429`, `code=429;`, `エラー429が`, not in `14290ms`, `0.4291`, an id `…c429c9f…`, `429ms` (that is
  `has "429ms"`); `has "exit code 1"` not in `exit code 1073807364`. No `has word` is needed for it. (Digits straight after a letter are a name's: `has "Win32"` is in `Win32Exception`.)
  (The digits wherever they stand, if ever meant: `match(内容, "429") is not empty`.)
- The page of what was found is the first tab of the preview wherever in the book it is written
  (several pages: in the order written, before every table). Added to a book that has its tables:
  one edit of `soro_proposeBook` with `old: ""` and the page as `new`.
- "The first error after" takes one of an hour later as readily: `first(… after this.時刻 within 2min)`.
- A `.db` beside the logs is a database (SQLite, LiteDB), not a text: `soro_inspectFile` on it says which, and how to export its tables.
- The levels lie: look at the whole first (step 3), then narrow down.
- `lines` leaves lines out before they are read: never the lines under a row of a log that writes its
  message there.
- Summing up the errors of several sources: group by the source too (`by 元, 型`), or a pivot of each.
  A `top 20` of them all is the largest source's.

### Where to write, and how much to read

- **Start small.** Many files or a large one: look at one small file first, write the book for one
  folder (`from Orch4/*.log`), check the format and the columns, then widen it (`from **/*.log`).
- **Logs sent packed are read as they came**: do not unpack them. A zip is a folder in a path
  (`from "case.zip/Logs/*.log"`; `soro_inspectFile` on the zip answers as on a folder and its start
  reads the zip), and a rotated `app.1.log.gz` is the log it holds (`from "app*.log*"`). Places,
  `file()` and `around` name the archive: `case.zip/Logs/Robot.log:120`.
- A book need not stand beside its data: name the files by a path in quotes
  (`from "C:/Data/Logs/**/*.log"`), or `folder "…"` once at the margin. A book of two folders or
  more names each, and a table says which: `folder inf "C:/Windows/INF"`,
  `folder steinberg "%APPDATA%/Steinberg"`, `table am from steinberg "Activation Manager/Logs/*.txt"`
  (the starts `soro_inspectFile` gives of two folders go into one book so). Write the book in a folder
  the client works in: `soro_proposeBook` refuses to write outside them, and says so.
- **A product's logs read case after case**: when a book that reads them already stands beside the
  cases (`common/uipath.soro`, its logs by a named folder, `from logs "Robot*.log"`), a case's book is
  `use "../common/uipath.soro"`, `folder logs "Logs"` and its page: the tables, checks and pairs are
  that book's, read from this case's logs. Put what a case teaches about reading the logs into the
  common book, in its own file; what is of this case alone (its marks, its page) into the case's.
  A kind of log a case may lack is `table helm? from logs "…"` there: of no rows where there is no
  such file, and no error (of rows of JSON, the columns the book reads are written, `col jobId : text`).
- `soro_proposeBook` checks a table of many files on its first few and writes the book (it says so);
  the whole is read when the book is asked, with progress.
- The MCP server keeps the last two books calculated for ten minutes: the first question about a
  large book reads it all (minutes), the next ones are answered at once, as long as the book and its
  files are as they were. Ask several questions in a row rather than rewriting the book between them.
- **Large files** (millions of rows): a query with `where` and a mark by a condition go over every
  row once (seconds); `mark at` is instant. Query first, then mark the few rows found by `at`.

### 1. A table for each kind of file

`soro_inspectFile` on the folder gives all of this as a book. On a file, or a pattern of files of
one kind (`C:/…/Logs/*_Execution.log`), it says more of that kind: whether one table reads them all,
its first lines, the kinds of its lines. Copy what it gives; do not copy a format of other logs.

| The file | The table |
|---|---|
| CSV, TSV, rows of JSON (`.jsonl`, `.ndjson`, `.json`, `.log`) | `table 実行 from "*_Execution.log"`: read as it is |
| a log written as text, the message on the line of the time | `format "{時刻:datetime} [{重さ:level}] {内容}"` |
| a log that writes its message on the lines under its time | a `format` that reads every [tag] of the line of the time; the lines under go into `内容` |
| a time without its day, the day in the file's name | `day fileDate()` and `{時刻:time}` |
| a time written its own way (`09/11/2026 09:16:23:842`, `Dec 13 10:00:00`) | `{時刻:datetime MM/dd/yyyy HH:mm:ss:fff}`, `{時刻:datetime MMM d HH:mm:ss}`: how it is written, after `datetime` |
| a mark after the time, a level without brackets (`2026-09-11 09:32:15, Info   DISM …`) | `format "{時刻:datetime}, {重さ:level} {内容}"` |
| written in columns, one of them blank on some lines (Windows' setup and servicing logs: `…, Info                  CBS    text`, `…, Info                         text`) | `format "{時刻:datetime}, {重さ:level 21} {発信:6} {内容}"`: a column of a width, empty where it is blanks |
| parts with marks between (`[37608:26292:1213/145234.444:WARNING:file.cc(748)] …`, a browser's) | `format "[{pid}:{tid}:{時刻:datetime MMdd/HHmmss.fff}:{重さ}:{発信}] {内容}"`: a column runs to what is written after it |
| brackets after brackets, as many as the line has (`[time][writer][pid:tid][function][0x0][{guid}][type:9]`, an updater's) | `format "[{時刻:datetime MM/dd/yy HH:mm:ss.fff}][{発信}][{スレッド}][{関数}]{内容}"` for those every line writes; the rest by their place in `内容`, `col 結果 = bracket(内容, 1)`, `col 種類 = bracket(内容, 3)` (empty where a line has fewer) |
| many files of a folder written alike, a few otherwise | `from "*.txt" except "cef_log*", "gameoverlay_*"` with the one `format`; `col 元 = stem()` |
| no time, a level first (`3 info using npm`) | `format "{番号:int} {重さ:level} {内容}"`: rows in the order written; nothing is asked of them by time |
| sections of many lines, the time inside (`>>>  [title]` … `<<<  [Exit status: …]`, Windows' setupapi) | `start ">>>  [{題}]"`, a `find "…{時刻:datetime yyyy/MM/dd HH:mm:ss.fff}"` for each thing a line inside holds, `end "<<<  [Exit status"`: a section a row, its lines in `内容`. `内容 has "x"` is of any line of the section; two things on one line, `内容 line has all ("a", "b")`. A section that ends well may hold errors: `matchCount(内容, "^!!!")`; those lines as rows, `table 印行 from 節 lines "^!!!"` (its `時刻` and every column but `内容` are the section's: the line has no time of its own), and what each stands under, `col 機器 = above("Hardware Id\s*=\s*(\S+)")`: the nearest line above it in its section that the pattern finds, what its group holds (no group: what the pattern found) |
| columns at fixed places | `widths 8, 12, 20` (`soro_inspectFile` gives them) |
| the Windows event log | written out as CSV first (below) |
| a line no format says | `pattern "REGEX"`, its named groups the columns |

```
folder "%LOCALAPPDATA%/UiPath/Logs"
table studio from "*_UiPath.Studio*.log"
  day fileDate()
  format "{時刻:time} => [{重さ:level}] [{発信}] [{スレッド}] {内容}"
table robot from "internal/Robot*.log"
  format "{時刻:datetime} => [{重さ:level}] [{発信}] [{タグ2}] [{版}] [{タグ4}]? [{タグ5}]? [{タグ6}]? {内容}"
table oidc from internal/Oidc.log
  rest 本文
  format "{時刻:datetime} => [{重さ:level}] [{発信}] {内容}"
table 実行 from "*_Execution.log"
```

**`format`**:
- `{NAME:TYPE}` is a column. Types: `datetime`, `date`, `time`, `int`, `number`, `word`, `text`,
  `level` (a log's level as `level()` writes it: INF, INFO and Information are all Info).
- `{NAME}` runs to the next blank, the last to the end of the line. A column in brackets, `[{発信}]`,
  runs to its bracket. A blank is any blanks; the rest is as written (`[`, `]`, `=>`, `-`).
- `[{操作}]?`: a tag some lines write, empty in the others. There is no `[{タグ}]*`: of brackets as
  many as the line has, the format reads the first, and `bracket(内容, N)` takes the N-th of the rest.
  A tag that says what it is, by how it begins: `[robot-request-id={要求ID}]?` reads a tag that
  begins so (another tag at that place is left to what comes after); `[{操作}]?` holds whatever tag
  stands at its place.
- `{_}`: read and no column (`[{_}] [{_}] {内容}`), as often as there is such a place. A name is
  written once.
- A time takes the zone written after it, a blank between or none: `{時刻:datetime} [{重さ:level}]`
  reads `2026-12-02 15:08:30.860 +09:00 [INF]`.
- A line the format does not read goes on the row above, in its last column (a stack trace stays
  with its error), or in the column `rest NAME` names. `line()` is the row's first line.
- `lines "^\d{2}:\d{2}:\d{2}"` leaves out, before the format, the lines it does not find: only for
  lines that are no part of any row (the bodies of answers between requests, HTML).
- `day fileDate()`: a time an hour or more earlier than the one before is of the next day (a log
  over midnight).
- Many logs in folders: `from Logs/**/*.log`, and `folder()` says which. Files of a log written in
  turn (`Robot.log`, `Robot0.log`, `Robot1.log`) are read in the order of the times they begin.

**The lines under a row** (a stack trace, a message under its time):
- Ask `内容 has "Exception"`, group by `shape(firstLine(内容))`, by `exception(内容)`, by `版`.
- A cell shows 500 characters of them and ends `… cut at 500 characters`. **A search is of the whole
  row all the same**: `内容 has "…"`, `ends`, `match(内容, …)`, `exception(内容)`, `firstLine(内容)`,
  `len`, `right` read such a row from its file. Search the column itself: a text made of it
  (`lower(内容) has …`, a column `shape(内容)`) is of the 500 characters, and says `(Not looked
  through: …)`. `has` takes large and small letters alike anyway.
- A row whole, as the file has it: `soro_query` `全体 at Robot.log:69864` (the place `at` gives). A
  row of thousands of lines is given as far as is read at once, and says how to ask for the rest:
  `… lines "PATTERN"` (the lines written so, with their lines of the file), `… lines FROM..TO`.
- How much of a log a kind of row takes: `col 行数 = lineCount()`, then `sum(行数)` of those rows
  against `sum(robot.行数)`.

**What the findings say of a format**:

| Finding | What to do |
|---|---|
| SR256: the format reads no line | hold the line it gives against the format |
| SR259: a line under a row begins with a time | most likely a row the format did not read (a tag more, no `=>`): `TABLE at FILE:LINE`, and widen the format |
| SR239: a column no line fills | a `[{x}]?` that is not in these lines: take it out |
| SR236: a level `level` makes nothing of | a line read a column off: look at that line against the format |
| SR223: a text log named straight in `from` | it is no rows of JSON: give it a `format` |

**Secrets**: `soro_inspectFile` says, by kind and line, what looks like a token or a password, never
the value. Write `mask secrets` at the margin, once for the book, and tell the user. The rows that
hold one, by what they are and not by the line a finding named (which moves as the file is written
on): `mark 秘密の行 = first(履歴 where secret(入力) is not empty)`, `{{ count(履歴 where secret(入力) is not empty) }}`
(`secret(TEXT)`: the kind of secret, `a JWT`; empty where none).

**Rows of JSON that are no log** (a history of prompts, an export of an app): a table as any other.
- A time kept as a number (13 digits, or 10): `col timestamp : datetime unixms` (`unix` for seconds),
  as `soro_inspectFile` says. It counts from UTC: `zone local` at the margin (or `zone +09:00`) tells
  the times by that clock. Never `1970-01-01 09:00:00 + timestamp * 1ms`: the hours of one machine.
- Columns of one name but for a number (`pastedContents__1_id` … `__20_content`, the items of a
  list): the start hides them, `hide pastedContents__*`. A formula reads them all the same.

**The Windows event log** is no file of text. Write it out as CSV first (PowerShell): `Get-WinEvent
-LogName Application -MaxEvents 5000 | Select-Object TimeCreated, LevelDisplayName, ProviderName,
Id, Message | Export-Csv app.csv -Encoding utf8BOM`. Then it is a table as any CSV is: `TimeCreated`
is a time, `level(LevelDisplayName)` its level, `Message` holds several lines. (A CSV whose times
are written another way, as Event Viewer saves one, `12/17/2026 9:05:00 AM`: the column says how
after its type, `col 時刻 from "Date and Time" : datetime "M/d/yyyy h:mm:ss tt"`; `soro_inspectFile`
writes the line.)

### 2. One table of them all, by time

```
table 全体 from studio, robot, oidc, 実行
  zone +09:00
  col 元 = source()
  col 時刻
    of 実行 = timeStamp
  col 重さ
    of 実行 = level(level)
  col 内容
    of oidc = 本文 ?? 内容
    of 実行 = message
  col 発信?
  col 版?
  sort 時刻
```

- A table is named by its own name; a file named among them takes `as`: `from app, db.csv as db`.
- `col NAME` says on its own line what the column is in most sources (each source's own column of
  that name), and on the lines under it only the sources it differs in (`実行 = timeStamp`: any
  formula of that source's columns). A source added later needs no line.
- `of robot, oidc = …`: one formula for several sources. `col 版?`: a column only some have, empty in
  the others. `col NAME = FORMULA` on one line: the same formula for every row.
- `source()`, `file()`, `line()`: where the row is from, to group by. A row is named by its place,
  which needs no column: each list of rows gives it as `at` (`Robot.log:69864`).
- Levels: `[{重さ:level}]` in the text logs, `実行 = level(level)` for the JSON log. Then `重さ =
  "Error"` is of every source alike, and `重さ >= "Warn"` goes by their rank.
- Times: each source's time column must be read as a time (`soro_inspectFile` says `datetime`). One
  read as `text` does not sort with the others: tell the user. Times without a zone beside times
  with one are said (SR228): when they are of the same clock, `zone +09:00`.
- A column of one source, in a question or a formula: `実行.jobId` (empty on rows of the others):
  `全体 show count() by 実行.jobId`.
- A row `rest` puts no line under has `本文` empty, so `本文 ?? 内容` is its own line then.

### 3. Questions (`soro_query`), not rows read

| To know | Ask |
|---|---|
| all of the below at once, to begin with | `全体 overview` |
| what there is, the commonest first | `全体 show count() by 元, 型 = shape(firstLine(内容))` |
| the exceptions, and what the rows that name none say | `全体 show count() by 元, 例外 = shape(exception(内容) ?? firstLine(内容))` (`shape` about both: an exception's line names paths and ids too); by the exception alone, whatever it says: `by 型 = exceptionType(内容)` |
| where something is concentrated | `全体 where 重さ = "Error" by file() top 5` |
| several things of each group | `全体 show count(), 最長 = max(所要) by 元, 内容 sort 最長 desc top 10` |
| by a formula of a row | `by 日 = 時刻.date`, `by 週 = 時刻.week` (the Monday of its week), `by text(時刻, "yyyy-MM-dd HH")`, `by 時刻.hour` |
| the groups that count | `全体 show 件数 = count() by 発信 having 件数 > 1000` |
| the rows that say something | `全体 show 時刻, 元, 内容 where 内容 has "timeout"` |
| first, last and how many, of some rows | `全体 show 最初 = min(時刻), 最後 = max(時刻), 数 = count() where 発信 = "Svc"` |
| each writer and version over time | `全体 show 最初 = min(時刻), 最後 = max(時刻), 件数 = count() by 元, 発信, 版` |
| the longest of something worked out | `robot show 時刻, 所要 = timespan(match(内容, "Duration:([\d:.]+)")) sort 所要 desc top 3` |
| each writer's longest silence | `全体 show 最長 = max(next(時刻) - 時刻) by 発信` |
| the version a group was of | `only(版)` (two in one group: said with its rows, SR307) |
| what came next after a row | `first(全体 where 内容 has "timed out" after 印 within 2min).時刻 - 印.時刻` |
| what came before | `last(全体 where … before 印)`; of another table than the mark's, by the times of the two: `last(studio before 再開)` (not `where 時刻 <= 再開.時刻`) |
| the job before a line, and whether it had ended by then | `col 前のジョブ = last(ジョブ before this.時刻)` under the log, then `前のジョブ.終了 is empty` (it never ended), `前のジョブ.終了 < 時刻` (it was over); whether any was running at the line, `count(ジョブ at this.時刻) > 0`. One way for one question: not the count in one place and `last(…)` in another |
| a length of less than a second, in a sentence | `{{ median(遅れ) }}` says `120ms` (with the book's `spans`, `0.12秒`); as a number of milliseconds, `{{ round(median(遅れ) / 1ms) }}` |
| the row of another table that goes with this one, kept in a column | `col 元の行 = first(robot where 一行目 starts this.本文 around this.timestamp within 1s)`, then `col 元の場所 = 元の行.at`, `col 遅れ = timestamp - 元の行.時刻`: a column holds the row (shown by its key, or its place), and its columns are read from it. Not `first(…)` written again for each column read |
| whether another source wrote something at about the same time, before or after | `col 取消あり = any(update where 内容 has "canceled" around this.時刻 within 100ms)` (`this.時刻` is this row's; not `after … or … before …` written twice) |
| the row of this row's id, on another line (the name an id goes by, written where it was installed) | `col アプリ = first(edge where 関数 = "Installing" by アプリID).表示名` (`by`: of the rows that hold in アプリID what this row holds; of this table or another) |
| a name by the words a text holds, which the log writes nowhere (a product, a topic) | a table of words and names, a row each (`table 話題表`, `col 語 : text`, `col 話題 : text`, `- .lys, Lily#`, `- LilySharp, Lily#`, `- .shosa, Shosa`), then `col 話題 = first(話題表 where this.入力 has 語).話題 ?? "other"`: the rows are tried in the order written, the first that fits says the name |
| a name for each of two or three values | `col アプリ = if(内容 has "56EB18F8", "Edge", 内容 has "F3017226", "WebView2", "?")`: a condition and its value each, the last what is left (no `if` within an `if`) |
| the rows about a moment | `全体 around 2026-11-12 14:53:22 within 30s`; about a row, by its place as `at` and an overview give it, `全体 around Robot0.log:37245 within 30s` |
| the rows between two rows | `robot show 時刻, 内容 after 再起動 before 起動失敗` (marks; neither row among them), `robot after Robot0.log:37245 before 起動失敗`; so long after one, `robot after 再起動 within 2min` |
| the rows while something ran | `全体 where 重さ >= "Warn" during 途絶` (a row of a pair) |
| what was running at a time (the job, the run a line was written in) | `ジョブ at 2026-11-12 14:53:22`, `稼働 at 途絶.前`: the rows of a pair or a pivot that time is in; in a column, `col ジョブ = first(ジョブ at this.時刻).jobId` |
| the rows where a column changes (a version, a state) | `robot show 時刻, 発信, 版, at where changed(版 by 発信)` (the first row of each 発信 is no change) |
| the lines each came up at, and went quiet after | `全体 show 時刻, 元, 内容, at where runStart(時刻 gap usual by 元)`, `… where runEnd(時刻 gap usual by 元)` |
| a row whole | `全体 at Robot.log:69864`; of a long one, its lines written some way, `全体 at Robot.log:69864 lines "^!!!"`, a part, `… lines 70000..70100`, or the lines about one of them, `… at Robot.log:70050 context 25` (each with its line of the file) |
| how many | `count(全体 where 重さ = "Error")`, `count(終わらないジョブ)` |
| on how many days, of how many devices (how many different) | `countDistinct(失敗.時刻.date)`, `countDistinct(失敗.機器)`; in a question, `全体 show 日数 = countDistinct(時刻.date) by 元` |
| the one value all of them have | `only(失敗.機器)` (more than one: said, SR307) |

- The order of a question: the table, `col` (a formula several parts read, written once), `show`,
  `where`, `by`, `having`, `sort`, `top`. `after ROW`, `before ROW`, `during ROW` and `at MOMENT` are conditions
  of the rows as `where` is, written as an aggregate writes them (`count(robot where … after 再起動
  before 起動失敗)`), beside `where` in any order and before `around`, `sort` and `top`: not times
  copied from an answer into `時刻 > … and 時刻 < …`. In a formula a place goes in quotes:
  `first(robot where … after "Robot0.log:37245")`. Without `sort`: groups by a time (a day, a month, an hour)
  in its order, any others the most rows first; the answer says which. `by`
  takes a column, a formula of a row (`by 日 = 時刻.date`), or a name `show` gives one (`show 日 =
  時刻.date, n = count() by 日`). The answer ends with the same as a pivot, to copy into the book;
  `as NAME` at the very end names it (`robot show 最初 = min(時刻) by 発信, runs(時刻 gap usual) sort
  最初 as 稼働`).
- **A condition asked again and again is a column**: `col 失敗 = 状態 = "FAILURE"` is true or false,
  and `count(節 where 失敗 and コード = …)`, `where not 失敗` read it. So the first, the last and how
  many of some rows are of one condition, written once: `col GPU = 内容 has "CM_PROB_FAILED_START"`,
  then `mark 最初 = first(行 where GPU)`, `mark 最後 = last(行 where GPU)`, `{{ count(行 where GPU) }}`.
  (A table of its rows, when the rows themselves are looked at.) In a pivot of the table the column
  is read the same, `col 失敗数 = count(where 失敗)`. A condition written out twice, wherever in the
  book (a page, a mark, a check, a column of a pivot), is told (SR283), and where the table has a
  column that is that condition, by the column's name: a copy changed alone is two numbers of
  different rows.
- Between the brackets of `first(TABLE where …)`, `count(TABLE where …)` and any aggregate, a name
  alone is a column of the row looked at (or a value, a mark of the book), and **the asking row is
  `this`**, its column `this.COLUMN`, in the condition and in the time alike. In a column of 稼働:
  `count(実行 where timeStamp < this.開始)`, `count(robot where 接続失敗 during this)`; in a table of
  its own rows: `count(where 時刻 < this.時刻 and 発信 = "x")`, `first(全体 where 重さ >= "Error" after
  this.時刻 within 2min)`. A name alone that TABLE does not have is refused, with the `this.` that
  was meant: it is never read of the asking row; and the name of the asking row's table is the table,
  all its rows, never that row, alone or with a column (`稼働.開始` is refused: `this.開始`). Of an
  aggregate within an aggregate, the row asking the outer one is `this.this`. "The same as this row's" is `by`, after the conditions
  (`count(edge where 関数 = "Installing" by アプリID)`), the one word that names a column of both.
  A name held against itself, `アプリID = アプリID`, is refused: both are the row looked at.
  (What a `pair` or a pivot is made of is its own: the `開始` and `終了` of `pair ジョブ from 実行` are
  columns of ジョブ, not of 実行, and a pivot's `rows 日 = 時刻.date` is a column of the pivot.)
- A day of a time, without `text()`: `min(節.時刻).date`, `時刻.date > 印.時刻.date`. From when to when,
  at the head of a page: `{{ min(節.時刻).date }} から {{ max(節.時刻).date }} まで`. By the month:
  `by 月 = 時刻.yearMonth` (`2026-09`). `時刻.month` is the month of any year, 1 to 12: rows of two
  years fall into one April (the answer says so). By the week: `by 週 = 時刻.week` (the Monday it
  begins with, a date); in a pivot with no week left out, `rows 週 = 時刻.week every week`. So a
  day (`rows 日 = 時刻.date every day`) and a month (`rows 月 = 時刻.yearMonth every month`): a day
  on which nothing happened is a row of 0, not a row left out. An incident is read by the minute:
  `rows 区間 = floor(時刻, 5min) every 5min` (or `1min`, `15min`, `1h`), each slot from the first row's to
  the last row's, a quiet one a row of 0; narrow the source with `where` to the hours around it first.
  In a question, `by 区間 = floor(時刻, 5min)` (only slots that have rows).
- `shape(内容)`: the same message but for its ids, times and counts (digits made 9, GUIDs `<guid>`;
  a code such as `NU1801` or `CS0246` stays).
- `has`: the text anywhere, case ignored; a number in it as a number of its own (`has "429"` not in
  `14290ms` nor in an id). `has word "x"`: a word with no letter beside it. `starts`,
  `ends`. Several at once, saying which: `内容 has any ("429", "503")`, `内容 has all
  ("ExecutionCompleted", "timed out")` (both), `内容 not has any ("Connect timed out", "HeartbeatV2")` (none; of one, `内容 not has "Connect timed out"`).
  The first or the last time of rows a condition keeps is of the column: `max(studio.時刻 where 内容 has
  "NU1801")` (`first(studio where …)` is the row, and `.時刻` of it the same time).
  A `\` in the text is that letter: `内容 has "HKR(Driver)\DeviceData"`, `題 has "C:\drv"`. (In a
  pattern, `match`, `lines`, `pattern`, it is the pattern's: `\d`, and `\\` for the letter.)
- The time of a row, whatever its column is named in its table: `印.time` (`時刻` in one log,
  `timeStamp` in another). `time COLUMN` under a table says which column, where it is not the first of times.
- A long cell is cut at 120 places in an answer: `left(内容, 300)` shows 300.
- A time in a formula as logs write it: `時刻 >= 2027-01-05 10:00:00`.
- **A part of a message, as the line writes it**: `find(内容, "Initialising client {製品} with senderID")`
  is what stands between the two, with no pattern and nothing to escape: the words of a `format`
  (`{_}` for what is read and not kept, `{n:int}` a number, a blank any blanks), anywhere in the
  text. One column a `find`; empty where the text is not written so. By a pattern, when the shape
  needs one: `match(内容, "code=(\d+)")` gives what its group holds. Both give an empty cell where
  they find nothing, without a word (unless on no row at all: SR267). Check what was left out:
  `全体 where 内容 has "RES Status:" and 状態 is empty`.
- **Several parts of such lines, each a column**: the lines as a table of their own, read by their
  own `format`, with every column of the row each is in. Of any table that reads a log, not of
  sections alone: `table 消費 from clients lines "\| consumed:"` and under it
  `format "For item {品目} | license {_} | consumed: {消費}"` (a column before ` | ` reads to it).
- `lines "PATTERN"` is always *the lines the pattern finds*: of the files, under a table that reads
  files (the others are not read); of each row, in `from TABLE lines "…"` (each a row); of one row,
  in `TABLE at FILE:LINE lines "…"`.
- A space written in a text or a pattern finds any kind of space (a no-break space, a full-width
  one): `soro_inspectFile` says where a file holds them. `=` compares as written, and says so.
- A `"` in a text is written twice, and `\` is a letter like any other: `内容 starts "Started """`
  (the text `Started "`), `内容 has "path ""C:\Program Files"""`. Not `\"`, and no text in `'…'`.
- Also `timespan`, `datetime(when, "dd/MM/yyyy HH:mm:ss")`, `number`, `hex`, `text`, `left`, `right`,
  `mid`, `leftOf(題, " - ")` and `rightOf` (before and after a mark; `leftOfLast`, `rightOfLast` by the
  last of them: the name at the end of a path. Where the mark is not, `leftOf` is the text whole
  and `rightOf` empty; a mark on no row at all is said, SR267), `bracket(内容, 2)` (what the second `[ ]` holds),
  `replace`, `trim`, `lower`, `upper`, `len`, `matchAll`, `matchCount`.
- What adds rows up: `count`, `sum`, `avg`, `min`, `max`, `median`, `percentile(x, 95%)`,
  `countDistinct` (how many different), `only` (the one value), `first`, `last`, `countn`, `stdev`.
- `first(版)`, `last(版)` take one by the order of the rows (`last(版 sort 時刻)` by a column's). Not
  `max(版)`: of texts `max` goes by the letters, and `"25.9.0"` is larger than `"25.10.0"`.
- The order of the rows of a table is the order its `sort` says: `last(節 where …)` of a table with
  `sort 時刻` is the latest, and no `sort 時刻` is written in it again.
- In what `by` adds up, `next` is the next row of the same group; the same in a pivot's `col`.
- A question grouped by `by` ends with the pivot that keeps it, and one with `col` with the line to
  copy under the table: copy them into the book when what they found is to stay.
- A condition asked again and again is a table: `table タイムアウト from 全体` with `where 内容 has
  "Connect timed out"` under it, then `count(タイムアウト)`.

**Empty cells**:
- A row whose cell is empty is not chosen by `where` or `mark` (`ms >= 1000` skips lines with no `ms`).
- What an empty cell leaves unsaid (`状態 >= 400` of a row with no 状態) is decided by the other
  side of an `or` when that is true, of an `and` when that is false: `状態 >= 400 or 内容 has
  "ERROR"` takes the rows that say ERROR and write no status. `is empty`, `is not empty`, `=`, `!=`,
  `has` and `??` take an empty cell as it is.
- `max`, `min`, `median`, `percentile` pick among the cells that hold a value; `sum`, `avg` and
  `check` say an empty cell. `error = ""` holds for an empty cell.
- `and` and `or` side by side: write the parentheses; without them, how it was read is said (SR237).

### 4. Marks, and the rows about them

- By a condition, under the table: `mark where 重さ = "Error"`, `mark where 内容 has "timeout"`.
- One row, at the margin of the book: `mark at db.csv:2, web.log:2`. It marks that row in every table
  that reads the file (a `mark NAME = first(robot where …)` too: the row is starred in `robot` and in
  `全体`). Copy the place as `at` gives it, with its folder (a name found in several
  folders is not enough: SR235).
- A row a finding rests on, by a name: `mark 起動失敗 = first(全体 where 内容 has "RegisterListenerPort
  timed out")` at the margin; then `起動失敗.時刻`, `起動失敗.at`. A row by its place, in a formula:
  `全体["Robot.log:75177"].内容`; kept, `mark 停止 = 全体["internal/Robot0.log:37245"]`.
- A mark is a star on rows a reader is to look at, the few a finding rests on. The rows a condition
  keeps, starred and named in one line: `mark 過多 = robot where 内容 has "response 429"`, then
  `count(過多)`, `all(過多, …)`, `{{ 過多 }}`. Not for a name alone: the name of a condition is a
  column of its table (`col 接続失敗 = …`, `count(robot where 接続失敗)`, no star), and a mark that
  stars most of a table is told (SR285). `count(NAME)` is of such rows; of a mark that is one row
  (`first(…)`), its columns, `NAME.時刻`.

| To read | Ask |
|---|---|
| each marked row with the rows of every source about it | `全体 marked within 30s` (`*` on the marked ones) |
| with so many rows before and after | `全体 marked 5` |
| the rows about moments | `全体 around 終わらないジョブ.開始 within 30s` (a column of times: each row a moment), `全体 around 2026-11-12 14:53:22, 2026-11-13 10:19:01 within 30s` |
| the rows of a table a condition keeps, as the moments | `全体 around (ジョブ where 終了 is empty).開始 within 30s` (what did not end; in brackets) |
| kept in the book | `table 周り from 全体` with `around 終わらない.開始 before 10s after 3min` under it (after its `where`); a pivot of that table counts them |
| more after than before | `… before 10s after 3min` |
| a source left out, only the errors | `全体 where 元 != "uia" marked within 30s`, `全体 where 重さ >= "Error" around … within 30s` |
| the columns to see | `全体 show 時刻, 元, 内容 where … around …` |
| how many of each source about a moment | `全体 show count() by 元 around 2026-11-13 10:55:37 before 2s after 5min` |
| a span of time with a condition | `全体 where 内容 has "Connect" around 2026-11-25 19:01 after 7d` |

`where` comes before `around` and `marked`: it narrows the table looked in. Of several moments or
marks, the rows of each come under it. By time, not by rows, where a log of many lines a second
stands beside one of a few a day.

### 5. When it ran, and what did not end

**When did it run?** A pivot of runs: a run ends where so long passes without a row, `gap 5min`, or
`gap usual`: where it is long against how often its rows are written (twenty times the usual time
between them, a minute at least: what the overview lists as a silence, and a pair's `gap … over usual`
keeps as a row). Write `usual` unless a length is known: a length guessed cuts other runs.

```
pivot 稼働 from 全体
  rows 発信, runs(時刻 gap usual)
  col 開始 = min(時刻)
  col 終了 = max(時刻)
  col 件数 = count()
  col 前の区間から = 開始 - prev(終了 by 発信)
```

- Of one writer: `where 発信 = "UiPath.Service.UserHost"` and `rows runs(時刻 gap usual)`.
- **The line something came up at, the last before it went quiet**, as conditions of the rows:
  `runStart(時刻 gap usual by 発信)`, `runEnd(…)`, the first and the last row of each run (`gap`, `where`
  and `by` as `runs` takes them). "Each start of the service is within a minute of a start of Studio" is
  `check all(稼働, any(studio where runStart(時刻 gap usual) before this.開始 within 1min))`: without
  `runStart` it holds of any line of Studio, an error a minute after it came up as well, and says
  less than the sentence (where those lines come closer together than the minute, a finding says
  so, SR282, and the claim's sign is `✓?`, not ✓, until it is said of the start). A long claim reads
  better with its inner part a column of the rows it is of, which shows it row by row: `col
  Studioの起動直後 = any(studio where runStart(時刻 gap usual) before this.開始 within 窓)` under the
  pivot, and `check 起動はStudioから "…" all(稼働, Studioの起動直後)` (the finding reads the column as
  it reads the claim). **Where more than one claim is of the starts, they have a name**, and no
  claim can leave `runStart` out: `mark Studio起動 = 全体 where 元 in ("studio", "helm") and
  runStart(時刻 gap usual by 元)` at the margin (those lines are starred), then `any(Studio起動 before
  this.開始 within 窓)`, `count(Studio起動)`. Do not take `last(studio before
  復帰)` for a start: that is its last line before, whatever it is. `runStart` is told over the whole
  table (its own `where` and `by` apart), whatever else the condition around it says, in any order.
- **A writer that says when it starts** (a line of its version, of its process id, each time): those
  lines are its starts, and `runStart`, which cuts where it was quiet for long, counts a pause of one
  run as a start and a quick restart as none (29 against the 14 lines of a log). A row for each, lasting
  until the next: `pair 起動 from studio` with `start 開始 = 内容 starts "Studio version:"` and `end
  next`. "It is written each time Studio starts" is then `col 無免許 = count(studio where 内容 has "No
  license" during this)` under it and `check … all(起動, 無免許 > 0)`; the start a line is of,
  `first(起動 at this.時刻)`. Where no line says the start, `runStart`.
- What `rows` names with a formula is a column its `where` reads too: `rows 終了コード = match(内容,
  "exit code (-?\d+)")` and `where 終了コード not in ("0", "1")`, the formula written once.
- A row of it by what it is: `first(稼働 where 発信 = "…" and 前の区間から > 1h).開始`; kept by a name,
  `mark 復帰 = first(稼働 where …)` (a row of a pivot is marked as any row is, and starred there).
- A gap between runs is when nothing was written, which is not when nothing ran: of a writer that
  writes only when something is wrong, the gaps are the hours all was well.

**The silences themselves, as rows** (what `overview` lists, "from Robot0.log:37245 to
Robot.log:69883", kept in the book: `overview` writes these lines for the table it is asked of):

```
pair 沈黙 from robot
  by 発信
  time 時刻
  gap 前 to 後 over usual
  col 長さ = 後 - 前
mark 途絶 = largest(沈黙 where 発信 = "UiPath.Service.UserHost", 長さ)
```

- A row for each row after which its `by` wrote nothing for long: `前` its time, `後` the time of the
  next row of that `by`. `over usual`: twenty times the usual time between its rows (the median) and
  a minute at least, of a `by` of 20 rows or more, as `overview` counts; or a length, `over 10min`.
- `途絶.前` is when it fell silent, `途絶.後` when it came back, and each is its row: a column of the
  last line before the silence is `途絶.前.at`, `途絶.前.内容`; of the line that ended it, `途絶.後.at`,
  `途絶.後.版`. Nothing is added under the pair for them. Say which end, always (`途絶.at`, `途絶.時刻`
  are the line before, by names that say neither).
- It is a row of a pair, and stands for the silence: `count(robot where 接続待ち during 途絶)`,
  `count(robot where 内容 has "Heartbeat" during 途絶) = 0` (the two lines at its ends are not in it:
  the silence is between them), `全体 around 途絶.後 within 30s`. `before 途絶` is up to the line
  before it, that line too; **`after 途絶` is after the silence was over**, from the line that ended
  it on. What came after it fell silent, the silence itself among it, is by the time: `after 途絶.前`.
- **Do not name such a row by a version or a time typed** (`last(robot where 版 = "25.10.19.0")`):
  when the log has grown and another version came, that is another row.

**What began and did not end** (a job, a request): a `pair`, as `soro_inspectFile` writes it.

```
pair ジョブ from 実行
  by jobId
  time timeStamp
  start 開始 = initiatedBy is not empty
  end 終了 = totalExecutionTimeInSeconds is not empty
  col 所要 = 終了 - 開始
```

- Not ended: `ジョブ where 終了 is empty`. The rest is in "Logs: lines that took long", 2.
- **The lines of one of them, by its key**: `by`, in a column of the pair (or wherever a row of it
  asks): `col アプリ = first(実行 where applicationExe is not empty by jobId).applicationExe`,
  `count(ジョブ where 終了 is empty and any(実行 where applicationExe has "hangprobe" by jobId))`.
  Those are the job's own lines, whenever written. `during this` (below) is by the time: every
  line written meanwhile, another job's too, and of one that did not end, up to the next.
- **What was written while one ran: `during ROW`**, a row of the pair (or of a table made from it).
  `last(uia where 内容 has "GetAttachableWindows" during 未完B)`, `count(全体 where 重さ >= "Error" during
  first(ジョブ where 終了 is empty))`; in a column of the pair, of each of its rows: `col エラー =
  count(全体 where 重さ >= "Error" during this)` (`this`: the row of the pair the column is of). From its start to its end; of one that did not end,
  until the next of its `by` begins (where its `by` begins nothing more, a job by its id: the next of the pair), and of the last, to the end of the log. A length of time
  (`within 4min`) is a guess, and `before` a row not found finds nothing.
  A row of a pivot too: from the first of the rows it is made of to the last, both among them. Each
  time a service ran is a row of `pivot 稼働 from robot`, `where 発信 = "UiPath.Service.UserHost"`, `rows
  runs(時刻 gap usual)`, and under it `col 接続失敗数 = count(robot where 接続失敗 during this)`.
  `during` takes one row. "Never while any of them ran" is that column added up, however many times
  it ran: `check sum(稼働.接続失敗数) = 0`. (A service that writes no end is such a pivot, not a pair:
  a row of a pair that never ended runs only until the next of its `by` begins.)
- **Which of them a time is in: `at MOMENT`**, the other way round: the rows of a pair or a pivot that
  were going on at a time (a row written then would be `during` them). The job each line of a log
  was written in, as a column of the log: `col ジョブ = first(ジョブ at this.時刻).jobId`, of its own writer
  `first(ジョブ where 発信 = this.発信 at this.時刻)`; the run a silence began in, `first(稼働 at 途絶.前)`; none
  was running: empty, and `count(ジョブ at this.時刻) = 0`. A time, or a row (by its time). Not a column
  of the row held against the time (`開始 <= T and 終了 >= T` leaves out one that did not end), and not
  the row's number.
- **`during ROW to next` does not tell whether a line was written while the row ran or after it
  ended**: it is the two together, from its start until the next begins. Where that matters (a
  failure "of a job that did not end"), write the two apart: `col 実行中の失敗 = first(studio where 内容
  has "ExecutionCompleted timed out" during this).時刻` and `col 完了後の失敗 = first(… after this to
  next).時刻`. **`after ROW to next`** is from when it was over until the next of its `by` begins (of
  one that did not end there is no such time: it lasts until then). A timeout written thirty
  seconds after a job's last line is of that job, and is not one written while it ran (not `after
  this.開始 within 1min`).
- `after` and `before` take a row (`after 印`, a mark; `after this`, the asking row), a time (`after
  this.開始`, a column of the asking row; `after max(終わらない.開始)`), or a time written out. Neither
  takes the time itself: `after this.開始 before this.終了` leaves out the rows written at 開始 and at
  終了 (`during this` has both).
- **A row of a pair or a pivot is a time, from its first line to its last, and `before` it, `during`
  it and `after` it share out all the times, no line twice and none left out**: `after ROW` is
  after its last line, `before ROW` before its first. "After the service stopped": `count(robot
  where … after first(稼働 at 停止)) = 0`, the run the line 停止 is in, with no counting of how many
  lines the stopping wrote. After it *began* is by the column, `after ROW.開始` (`after this.開始`). One that did not
  end lasts until the next of its `by` begins; with none after it, nothing is `after` it.
- More conditions go on with `and` after any of them: `count(robot where 発信 = "x" after 停止 within
  1h and 内容 has "Started")`. An `or` beside them is written in brackets, `where (A or B) after 印`.
- Say what begins and ends by a column only those rows fill (`soro_inspectFile` says which), a
  state or an event's name: the words of a message are of the language of the machine.
- Then look at every source about each: `全体 around 終わらない.開始 before 10s after 3min`. **And the
  other way**: every timeout or exception that names the event, `全体 where 内容 has
  "ExecutionCompleted timed out"`, with what each was of.

**Each version and writer over time** (step 4 of "In short"): a service stopped is where one
version's last row is and the next's first is not; an update is where a version gives way to another.
The rows where it does, not found by the words of a message ("Started"):

```
table robot from "internal/Robot*.log"
  …
mark 更新 = first(robot where changed(版 by 発信) after 途絶.前)
```

**A day nothing happened** is no row of a question grouped `by`. A pivot has it, with 0:

```
pivot 日別 from 全体
  rows 日
  across 元
  cell count()
  col 心拍 = count(where 内容 has "HeartbeatV2") of robot
```

- Spread across the sources (`across 元`), each column is empty outside its own first and last day:
  a log written in turn begins where its oldest file begins, and a 0 before that is "no row left",
  not "nothing happened".
- A `col` of one log among several: `… of robot` at its end leaves it empty before that log's first
  day and after its last, as `across 元` does of its columns.

### 6. Leave a book that answers, not the rows

The table of every line is what the others are made from, not what the user reads. Before you
reply, write what you found into the book, in this order (tabs stand as written):

````
page 所見
  ```md
  Logs to {{ text(max(全体.時刻), "yyyy-MM-dd HH:mm") }}: PAT sent {{ count(全体 where 接続 = "PAT" and 日 = 2026-11-05 and 方式 is not empty) }}
  requests on 2026-11-05; {{ count(全体 where 接続 = "PAT" and 状態 = 401) }} came back 401.

  {{ 全体 show 時刻, 元, 内容 around 終わらない.開始 within 30s }}

  Errors by day (nearly all on one):

  {{ 日別のエラー }}
  ```

pivot 日別の上位 from 全体
  where (状態 ?? 0) >= 400
  rows 日, 接続
  col 件数 = count()
  sort 件数 desc
  top 30

pivot 接続別エラー from 全体
  where 状態 >= 400
  rows 接続
  across 状態
  cell count()

pivot 日別 from 全体
  rows 日
  col 件数 = count()
  col エラー = count(where (状態 ?? 0) >= 400)

chart 日別のエラー from 日別
  kind bar
  y 件数, エラー

table エラー行 from 全体
  where (状態 ?? 0) >= 400
  show 日時, 接続, 内容, ファイル, 行
  sort 日時

table 全体 from "C:/Logs/**/*.log"
  …
  show 日時, 接続, 内容, 状態, ファイル, 行
````

1. A page of the findings, its numbers, times and places all quoted from the book; and what a
   sentence claims that is no number ("no line says it shut down") with its check beside it,
   `{{ check count(robot where 内容 has "Shutdown" after 最後の心拍 within 1min) = 0 }}`: ✓, or ✗ and a
   finding when the data come to say otherwise. "Every one" and "not one" are `all` and `any`:
   `{{ check all(稼働 where 発信 = "UiPath.Service.UserHost", any(全体 where 元 in ("studio", "helm")
   before this.開始 within 1min)) }}` (each start of the service has a row of Studio within the minute
   before it; where it fails, for how many rows and where the first is), `{{ check not any(robot
   where 内容 has "Shutdown" after 最後の心拍) }}`. With `show` at its end it is the number and the
   sign, with what the number is of in quotes after it: `{{ check count(…) = 0 show "件" }}` → `0 件 ✓`
   (`show` alone: `0 ✓`. A ✓ alone does not read as a sentence, and the 0 is not typed beside it).
   Where the sentence itself says "none" (「1 行もない」, "not one"), leave `show` out: `…には 1 行もない
   {{ check count(…) = 0 }}` → `…には 1 行もない ✓`, and ✗ with the number where it comes not to hold
   (`✓?`: it holds, and a finding says it may say less than the sentence, SR282; `–`: it holds
   whatever the data are, or of logs that are not there. Neither is a ✓: read the finding).
   What a check holds something to ("within 1 分") is a value of the book, used in the check and
   quoted: `value 窓 = 1min`, `check … <= 窓`, `{{ 窓 }} 以内 {{ check … }}` (typed, it is SR270).
   "Never again after it": `after MARK`, of a line, begins right after that line, so a mark at the
   first line of a shutdown counts the rest of the shutdown: say it of the run the line is in,
   `after first(稼働 at 停止)` (a row of a pivot of `runs`, or of a pair: after its last line), or
   mark the line where it was over. A `count(…) = 0` that does not hold says where the first
   of the rows is and what it says (SR401: `= 22; the first at Robot.log:75117 (Application is
   shutting down...)`). A heading takes quotes as a sentence does (`## {{ 途絶.長さ }} 戻らなかった`),
   and a number typed in one is said as in any line.
   **A check claims what its sentence claims**: "it stopped without a line of shutdown" is `count(robot
   where 内容 has "shutting down" during first(稼働 at 途絶.前)) = 0`, not `途絶.内容 has
   "Heartbeat"`, which says what the last row was. The run is said by what it is (`first(稼働 at
   途絶.前)`, the one the time the silence began is in), not by its number, `稼働[1]`, which is counted
   by eye and is another run when the log grows.
   **Rows asked for more than once** have a name, and the condition is written once. A few rows the
   reader is to look at: a mark of them, `mark 切断 = robot where 内容 has "connection was
   terminated"` at the margin, then `{{ count(切断) }}`, `{{ first(切断).at }}`,
   `{{ countDistinct(切断.時刻.date) }}` (starred in `robot`; no tab nor column for it). What many
   rows are, counted here and in a pivot: a column, `col 接続失敗 = 内容 has "Connect timed out"`
   under `robot`, then `{{ count(robot where 接続失敗) }}` and `col 接続失敗 = count(where 接続失敗)`
   in the pivot (no star: not a mark of thousands of rows for the name's sake).
   A claim that is long, or made twice, is written once as a check
   of the book and said in the page by its name:
   ```
   check 全部0x0 "インストールはすべて 0x0" count(edge where 関数 = "InstallApp returned" and bracket(内容, 1) != "0x0") = 0
   ```
   and in the page `{{ check 全部0x0 }}` (`{{ check 全部0x0 show "件" }}` → `0 件 ✓`). The name before
   the label is what the page says; the label is what a reader is shown. (A check is said by its
   name alone: one a page says is given one.)
   A quote is a question, with all a question takes: rows that say one thing many times over are
   quoted as their count, `{{ 行 show 行数 = count() by 装置 top 5 }}`, and a few of many as
   `{{ 行 show 時刻, 内容 top 5 }}`, not as the table whole.
2. Pivots where things concentrate (by day and source, by source and status). `soro_explain` on a
   cell of a pivot says which rows it counts.
   **A chart where the finding is a shape**: when it happened, or where it gathers (all on one day,
   more each week, a gap, every month at the same hour, nearly all of one source). One chart of the
   pivot that shows it (`chart NAME from PIVOT`, `kind bar` or `line`, `y` the counts), quoted in the
   page under the sentence it shows: `{{ 日別のエラー }}` on a line of its own. The preview draws it
   there (its name goes to its tab); read back, it is the numbers it draws: check them as any others.
   One in a page, two at most: each takes the room of a screen's third.
   **None where the finding is a row**: which line, what it says, of which device. A chart of that
   adds nothing, and one drawn to have a chart draws the eye from what was found.
3. The rows that matter, narrowed by `where`, with the file and line to go back by.
4. The table of every line, last.

What you asked with `soro_query` on the way is what these are made of: the user should not have to
ask it again. See "Presenting what you found".

## Logs: lines that took long

Three shapes; each was run. A length of time is written `250ms`, `2.5s`, `10min`; `timespan(text)`
reads one from a text, and a CSV column of `1200ms` is read as lengths of time by itself.

1. **The line says how long it took** (`end 4100ms`, `"elapsed": 2.3`):
   ```
   col 所要 = timespan(match(内容, "(\d+ms)$"))      // or: number(match(…)) * 1ms
   mark where 所要 >= 1s

   table 遅い from app
     where 所要 >= 1000ms
     sort 所要 desc
   ```
   `soro_query` `遅い` (with `places: true`) lists them, slowest first, by file and line.
   Percentiles: `percentile(app.所要, 95%)`; by endpoint at once: `soro_query` `app show p95 =
   percentile(所要, 95%), 件数 = count() by 要求 top 10`, or kept in the book, a pivot with `col p95 =
   percentile(所要, 95%)`, `sort p95 desc` and `top 10` under it. How they spread: `chart 所要の分布 from app`
   with `kind hist`, `y 所要` and `bins 100ms` under it (how many lines took each 100 ms).
2. **Start and end are two lines**: a `pair` is a row for each row that begins, with the time of the
   row that ends it: the next that ends, of the same `by`, before another begins (`soro_inspectFile`
   writes the pair itself for a log whose rows say so by their columns: "Its rows begin and end
   something"). An id joins them (`by 要求`):
   ```
   table app from app.log
     format "{時刻:datetime} [{重さ}] {内容}"
     col 要求 = match(内容, "req=(\w+)")

   pair 要求ごと from app
     by 要求
     start 開始 = 内容 has "start"
     end 終了 = 内容 has "end"
     col 所要 = 終了 - 開始
   ```
   - `開始` and `終了` are the times of the two rows (`終了` empty where nothing ended it, and `所要`
     empty with it: no `if`). The column of times is the one the `format` reads as `{…:datetime}`;
     of rows of JSON or a CSV file, say it: `time timeStamp` under the pair.
   - `要求ごと where 終了 is empty`: what started and never ended (a hang), each with its line (`at`).
   - `要求ごと sort 所要 desc top 10`: the slowest. An id used again (a service that starts and stops
     many times) is a row each time; what begins again before it ended is a row not ended.
   - It shows `by`, the two times and its `col`s; the other columns of the row that begins are there
     (`show 開始, 所要, 内容`, `show *`, `where 発信 = "Svc"`). `where`, `sort`, `top`, `check`, `warn`,
     `mark` under it as under a table. Without `by`: one thing at a time, the next row that ends.
   - An end with nothing begun before it (the file begins in the middle) is in no row: SR262 counts them.
   - what came next after each of them: `col 次 = first(全体 where 重さ >= "Error" after this.開始).at`; the
     rows about them, of any table: `全体 around 要求ごと.開始 within 30s`. Not their times typed. In a
     page the same, quoted: `{{ 全体 show 時刻, 元, 内容 around 終わらない.開始 within 30s }}`.

   **No id on the lines** (a request line, then its answer line on the same thread): the same, by the
   thread; the answer is the first `RES` after the request:
   ```
   col 種別 = match(内容, "^(REQ|RES)")
   col 所要 = if(種別 = "REQ", next(時刻 where 種別 = "RES" by スレッド) - 時刻, empty)
   ```
   (`時刻` must be a time with its day, to subtract: see above for a day in the file name. A `REQ`
   with an empty `所要`: no answer came.) Then `soro_query` `app show 最長 = max(所要) where
   種別 = "REQ" by 内容 top 10`.
3. **A silence**: the line after which nothing happened for long (of the same thread):
   `col 次まで = next(時刻 by スレッド) - 時刻`, then `max(app.次まで)` or a table sorted by it.
   (`prev` the same way: the time since the line before. At the ends it is empty, not 0: `max`, `min`,
   `median` pass it over; `avg(app.次まで where app.次まで is not empty)`.)
   **How often** something comes (a heartbeat, a retry): the same column of its rows alone, then the
   median, `median(app.次まで where 内容 has "Heartbeat")`: of the rows of that kind,
   `col 次まで = next(時刻 where 内容 has "Heartbeat") - 時刻`. In a sentence of a page it needs no
   column: `約 {{ app show median(next(時刻) - 時刻) where 内容 has "Heartbeat" }} おきに` (in a question,
   `next` is of the rows its `where` keeps; one thing shown alone is the value, in the sentence).

**In a table of several logs**, a column of one source: its name after the source's, `実行.jobId`, is
the row's when the row is of that source, else empty, in a question and in a formula alike:
`全体 show count() by 実行.jobId`, `where 実行.totalExecutionTimeInSeconds >= 60`. To keep one as a
column: `col 所要 = empty` with `of web = elapsed_ms * 1ms` under it; then `where 所要 >= 1s` and
`mark where 所要 >= 1s` take that source's rows alone, and `percentile(全体.所要, 95%)` is of it alone.
Per source at once: a pivot with `rows 元` and `col p95 = percentile(所要, 95%)` (`元` is `source()`).

## Logs: what went wrong for others

Why the rules above are there. Each of these happened to a session that used Soro on real logs.

- **The levels were trusted.** A robot's log wrote 26,880 `Connect timed out` at INFO, and 11 lines
  at Error: `重さ = "Error"` would have hidden that its service was down for six days.
- **The lines under a row were left out with `lines`.** Every row of a whole robot's log came out
  INFO with nothing said, and nearly a wrong conclusion with it.
- **A format was copied from an example.** Its `[{x}]?` was empty on every row (now SR239).
- **A number was looked for with `has "429"`.** It found `Duration 14290ms` too, and ids in hex: 250
  rows where 11 were meant. (Now a number looked for is found as a number of its own.)
- **The errors of several sources were summed up together.** 195 of Studio's hid an Oidc
  `AuthorizeSignIn timed out` and a Helm error that a session before had found.
- **Only the timeout beside the unfinished job was looked at.** A job that ended had its end not
  come through either, on another day: found by asking every `ExecutionCompleted timed out`, lost
  by the session that asked only about the job that did not end.
- **Two weeks of `Connect timed out` were taken for one outage.** A day of the next version,
  running fine, stood between: seen only by version and writer over time.
- **"The first error after" was an hour later**, and the sentence beside it said "just after":
  `within 2min`.
- **A share was written by hand** beside counts that were quoted: "93%". It was 74%.
- **A row was found by eye and named by its line**, and a time typed: when the data changed, the
  page did not. `mark NAME = first(…)`, then `{{ NAME.時刻 }}`. (How a quoted time is written is said
  once for the book, `times "yyyy-MM-dd HH:mm:ss"` at the margin, and a length of time with `spans
  "d日h時間m分s秒"` beside it: `{{ B.時刻 - A.時刻 }}` is then 19秒, 5分24秒, 6日14時間 (its two largest
  parts). No `text(…, "…")` around each.)
- **A day was written by hand for "from the day after"**: `時刻 >= 2026-09-12 00:00:00`. By the row
  it is after, it holds when the data grows: `時刻.date > 最初の失敗.時刻.date`; and "the largest", by
  `largest(TABLE where …, COLUMN)`, not by the day it happened to be on.
- **A section that ended well held the errors**: `状態 = "FAILURE"` alone missed a device that did not
  start, four times. `level "^!!!" Error, …` for the section, and the lines themselves as a table
  (`table 印行 from 節 lines "^!!!"`), counted by `shape`; what each stands under, `above("…")`.
- **A space that was no space**: a log wrote `Cubase16 with` with a no-break space (U+00A0) between,
  which looks like a space wherever it is shown. `leftOf` gave the text whole, a pattern found
  nothing, and the user was told Soro was wrong. A space written in the book now finds any kind of
  space (`has`, `starts`, `leftOf`, `find`, a `format`, a pattern); `soro_inspectFile` says which
  lines hold one; `=` says so where a cell differs from the text by that alone. Before a tool is
  called wrong, hold the line itself against what was written (`TABLE at FILE:LINE`).
- **What a line stood under was found by eye**, twelve lines up (`context 12`), and the device typed:
  `col 機器 = above("Hardware Id\s*=\s*(\S+)")` gives it for every such line at once.
- **A count was typed for want of the function**: "on 2 days" where `countDistinct(表.時刻.date)`
  says it, and "5 times" beside counts that were quoted. A count typed in a page is now said (SR268).
- **A length of time was taken by eye**: "21 秒後" in a page was 46 seconds, the difference to
  another row. `{{ B.時刻 - A.時刻 }}` of two marks; "every 40 seconds", `{{ robot show
  median(next(時刻) - 時刻) where 接続失敗 }}`. A length typed in a page is now said (SR270).
- **Files written over the same hours were read one after another**: `first(studio where 時刻 >= …)`
  gave a row of 14:15:20 where one of 14:13:41 was. (The files of a pattern are now put together by
  time; files named one by one are not, and SR261 says so.)
- **A column was empty in all of one file**, and no one saw: a formula that read the other files
  did not read that one (25 failures of 55 were not counted). SR266 says such a column now; SR265
  a file whose long rows cannot be read again. Read both before a count is believed.
- **A start and an end were matched by the words of the message**: `開始されました` on one machine,
  `started` on another. The column only those rows fill is the same in any language.
- **A 0 of a day before the log's first line** was read as "nothing happened": it was "no row left".
- **A gap between a writer's runs was named "stopped for"**, of a writer that writes only when it
  cannot connect: for a day and nine hours it had been connected, and had nothing to say.
- **"Both of two" was written `has ("a", "b")`**, read then as any of them: 26,887 rows where 2 held
  both. A list says which: `has all (…)`, or `has any (…)`.


## Measurements: a line through them, and what it gives

A lab report (a pendulum, a calibration line): numbers with units, a straight line through them, a
result with its error, and what does not fit said.

1. `soro_inspectFile` each file. A heading with a unit, `長さ(cm)`, is named in the book with its unit:
   `col 長さ from "長さ(cm)" : cm` (the draft writes these lines). Give every column its unit, seconds
   too (`: s`): what is calculated of them then has its unit (`周期 ^ 2` is in s², a slope in s²/m). Into
   another unit of its kind with `in`: `col L = 長さ in m`. A value of seconds to set beside such a
   column (a tolerance), `value 許容差 = 0.5s in s`: a number of seconds, shown `0.5 s` as the column's are
   (`0.5s` alone is a length of time, shown `0:00:00.500` and `500ms`; it compares the same).
2. What is measured several times on one row: `avg(一回目, 二回目, 三回目)`, which leaves out what is
   empty (a measurement not made); `countn(一回目, 二回目, 三回目)` says how many there were. Say in the
   report what was missing.
3. A measurement that is wrong (counted 9 for 10; `soro_inspectFile` says a value far from the others
   of its row, and the lines of empty cells): ask the user, then leave it out with why, under its
   table: `exclude 二回目 where 長さ = 70cm "ほかの 2 回より 1.61 s 短い。数え間違い"`. The cell reads as
   empty in every calculation (an average of the row or of the column leaves it out), is shown
   struck through with its value, and the reason is said (SR273). `scenario 除かない場合` with
   `exclude none` under it lays out what the result would be with it, and the page can quote that
   (`{{ g in 除かない場合 }}`). Do not change the CSV file, and do not write a switch value for it.
4. `fit NAME from TABLE` with `y` and `x` (section 6.1 of `write`): `.slope`, `.intercept`, `.r`, their
   errors, `.at(x)`, `.xAt(y)`. Not sums written by hand. A result of the slope as a `value` with
   its error (`value g = 4 * pi() ^ 2 / 直線.slope`, `value gの誤差 = g * 直線.slopeError / 直線.slope`),
   and a `check` of what must hold (`check 直線.r > 0.999`).
5. Read off a line beyond its points, the number comes with SR309: say in the report that it is
   extrapolated, or ask for a measurement further out.
6. A `kind scatter` with `fit NAME` under it, `xlabel` and `ylabel` with the units, and a `page` that
   quotes the line (`{{ 直線 }}`), the result (`{{ g ± gの誤差 }}`: 9.794 ± 0.035 m/s², its digits from the
   uncertainty) and the chart. Digits of a column or a value: `places T 3` (0.900 s), `sig 濃度 3` (52.1, 0.0350);
   not `text(…, "0.000")`, which makes a text of it and drops its unit. A table quoted
   is headed as the report wants it, `{{ 振り子 show "糸の長さ L / m" = text(L, "0.00"), "T² / s²" = T2 }}`.
   What leaving a measurement out changes: a `scenario` with the switch the other way, and in the page
   `{{ g in 外れ値も入れた場合 }}`. A number in the page is quoted, not typed (SR268, SR270, SR272); one
   that is none of the data, `{{ "20 倍" }}`.
   Each point with how far it may be off: `error 周期の誤差` under the chart, a column for each of `y` in
   its order, in the unit of its values (a bar through each point; a bar of a `kind bar` too). What spans
   powers of ten (a dilution series, 1 to 1000): `xlog` or `ylog`; 0 and less are not drawn there.
   How repeated measurements of one thing spread: a `kind hist` of the column, `bins 0.01s` (each bin
   that wide, in the column's unit or another of time; left out, a width is found).
7. The report to hand in: `soro_export` with `tab` (the page) and an `output` that ends in `.pdf`:
   the page printed, its charts drawn in it, by Edge or Chrome of the machine. `.html` is the same
   as one file to open in a browser, `.docx` a Word document where Word is asked for (its headings and
   tables Word's own, its charts pictures in it; no Word needed to make it). Not a PDF made by hand
   from a copy of the numbers.

The sample `samples/measure` is such a book.

## Budget against actuals, or any data with totals to check

1. `soro_inspectFile` each file. A table for each, with its key (an id that never repeats) and its
   types (`col 金額 : 円`: a unit makes sums safe; `soro_inspectFile` says which columns are numbers).
2. Calculated columns (`col 差 = 実績 - 予算`), `total` for the columns to add up, and a `check`
   for what must hold (`check sum(実績.金額) = 合計.金額`). A check that fails names its rows.
3. A pivot to compare by month or by item (`rows`, `across`, `cell sum(金額)`).
4. Findings name a row and a reason: an empty cell is not zero (write `金額 ?? 0` only when the
   user says it is zero); text in a column of numbers is said, not dropped.
5. **Numbers sent in Excel are checked where they are**: do not save the sheet as CSV. `soro_inspectFile`
   on the workbook describes each sheet and writes `from "集計.xlsx/2026年度"` with the `range` that
   leaves a title and a row of totals out. The total Excel wrote is a table of its own, checked
   against the rows: `table 合計行 from "集計.xlsx/2026年度"` with `range C9:D9` and `names 項目, 値`
   under it, `value 表の合計 = only(合計行.値)`, `check sum(明細.金額) = 表の合計`. A check that fails names the row of the sheet
   (`2026年度:14`). Many students' workbooks alike: `from "提出/*/成績.xlsx/課題1"`, `col 学生 = folder(2)`.
   An `#DIV/0!` or a formula no program calculated is no number, and is said. Whether a number
   was calculated or typed: `col 手書き = formula(小計) is empty` and `check not 手書き` (a number
   typed over a column of formulas is a common slip in a workbook that was handed on).
6. **Two tables that should agree row by row** (invoices and payments, the ledger and the bank, two
   exports of one list): `compare 照合 from 請求 with 入金 on 請求番号` (section 3.10 of `write`), not a
   `join` and conditions written by hand. It pairs the rows, says of each `same`, `differs` (and in
   which columns) or `only in …`, and is a check that fails with the count of each. Before it:
   - give the columns that are one thing one type in both (`col 金額 : 円`), or it says it cannot
     compare a number in 円 with a plain number;
   - where one row stands against several (an invoice paid in parts), add them up in a pivot by
     the id (`col 入金計 = sum(入金額)`) and compare with the pivot: `same 金額 = 入金計`;
   - what is allowed to differ is said, not ignored: `within 1円` (rounding), `within 3d` (a date
     of posting), `except 備考`.
   Then the rows that do not agree for the page, `{{ 照合 where state != "same" }}`, and their sums
   (`sum(照合.金額 where state = "only in 請求")`). The sample `samples/reconcile` is such a book.

## An estimate, what-if, and finding values

- Inputs as `value` lines, the model as formulas over them (section 2 of `write`).
- **What-if**: a `scenario` with other values; `soro_readBook` lays the scenarios side by side in
  the table `scenarios`. Do not copy the model to change an input.
- **Guard the formulas**: a `test` with numbers worked out by hand (`given 単価 = 5万円`, `expect 総額 = 100万円`,
  a line each); with rows (`given 明細 show 品目, 数量` and `- a, 3` under it) it tests the formulas of columns. A failing test
  is reported with how its value came out; `soro_explain` with `in` (the test's title) goes deeper.
- **Find values**: a `solve` block, then `soro_solve` (`write: false` to look first). Do not try
  values by hand. `infeasible` and `unbounded` mean a condition is wrong or missing.

## Putting data right

1. Find the rows: `soro_readBook` findings, or `soro_query` `表 where …`.
2. Ask the user before changing data that is theirs; say each change (row by key, column, old, new).
3. `soro_editRows` (`set` a cell, `add` a row, `delete` a row; a row by its key, or `#3`). It
   answers with the checks afterwards.
4. A file that is open and changed in VS Code: ask the user to save first, or the two will differ.

## Presenting what you found

The user reads two things: your reply, and the book's preview. Put the findings in the book, so
they stay true when the data changes and the next session finds them; say in the reply what they
are and where to look.

1. **The reply**: the conclusion first, in one or two sentences, with the numbers that carry it.
   Then each finding with its evidence by file and line (`db.csv:3`, `app.log:10`), what was
   checked and what was not (a guess is called a guess). A few rows from `soro_query` as a small
   table, never a dump. Units always (`5.03 s`, `1,640 USD`); say when empty cells were left out.
2. **The book**: a `page` with what happened and what to do, its numbers quoted from the book so
   they follow the data (a number a pivot of the book has is read from it, by its keys:
   `{{ 失敗の内訳["setupapi.dev", "0x00000103"].件数 }}`, not counted again), and the rows that show it:
   ````
   page Findings
     ```md
     ## What happened

     At 09:58:09 a payment waited **{{ max(all.took where source = "db") }}** for a lock
     (`db.csv:3`); the web server answered 504 (`web.jsonl:5`). Of all the requests,
     {{ text(count(all where took >= 3s) / count(all), "0%") }} took 3 seconds or more.

     {{ slow where took >= 3s }}

     ## What to do

     - Find what held the lock on `payments` at 09:58:03–09:58:14.
     ```
   ````
   `{{ VALUE }}` is a number, `{{ TABLE where … }}` those rows as a table. **No number by hand**, a
   share least of all: `text(A / B, "0%")` (a session wrote "93%" by hand beside counts it quoted;
   it was 74%), nor a time or a place of one row: `first(全体 where …).時刻`, `.at`, and two such
   times less one another for how long between (`{{ first(b).時刻 - first(a).時刻 }}`; in words, as a
   finding says it, `{{ text(first(b).時刻 - first(a).時刻, "d日h時間") }}`: 6日20時間). A row a finding
   rests on, named once: `mark 最後の心拍 = 全体["internal/Robot0.log:37245"]` or `mark 起動失敗 =
   first(全体 where 内容 has "RegisterListenerPort timed out")` at the margin, then `{{ 最後の心拍.時刻 }}`
   at `{{ 最後の心拍.at }}` in the page, and the row starred in the preview: the page and the ★ are of
   one row. A row of a pivot by what it is, not by a number counted: `first(稼働区間 where 発信 =
   "UiPath.Service.UserHost" and 前の区間から > 1h).開始` (when the service came back). Beside it: the tables
   the findings rest on (`slow`, a pivot by source), `mark` on the rows that matter, a `check` for
   what must hold from now on, and a ```` ```md ```` under the book saying in a line what it is.
   **Before the reply, read the page once more**:
   - a number, a share, a time or a place written by hand: quote it (a time, a count and a length of time typed are
     findings, SR260, SR268 and SR270; "on 2 days" is `{{ countDistinct(表.時刻.date) }}`);
   - a sentence that claims something of all the rows ("none after that day"): a `{{ check … }}`
     beside it, with `show` where its number is part of the sentence (`0 ✓`);
   - a sentence of when, or of where things gather ("all on one day", "every month", "nearly all
     from one source"), and no chart in the book: draw the one that shows it, and put it under the
     sentence, `{{ CHART }}`. A finding of a row or of what a line says needs none.
3. **Point to it**: "open `incident.soro` and its preview (Ctrl+K V), tab *Findings*". Each table,
   pivot and chart is a tab; ★ rows are marked in the grids of the files themselves.
4. **To hand on** to someone without VS Code: `soro_export` with `tab: "Findings"` writes the page
   as Markdown, what it quotes put in, and gives it back as written: send that on as it is (to a
   chat, a ticket), not a copy of it made by hand. Without `tab`, an Excel workbook that calculates
   the same; with the name of a table, that table as CSV. A chart the page quotes is written as a
   picture beside the page (`BOOK-PAGE.files/CHART.png`; the answer says where), and the page shows
   it over the chart's numbers. A report to hand in or print: `output` ending in `.pdf` (or `.html`,
   one file with its charts in it; or `.docx`, a Word document to go on with in Word). For a reader who will ask "where does this number come from"
   (a manager, a reviewer, a developer the case is passed to): `sources: true`, and each number,
   table and claim the page quotes gets a footnote of what it was worked out from, the formulas as
   the book writes them down to the files read, with their rows. For one the case is escalated to,
   who reads lines, not the book (a developer): `evidence: true`, and after the page come the rows
   it rests on, each as its file has it with 2 lines around it, under its place (`app.log:10`):
   every row a `mark` marks, every row a check does not hold for, a row of a pair from where it
   began to where it ended. So `mark` the rows that matter before exporting (40 at most are shown).
5. **To post it to a chat** (Slack, or any chat that takes Markdown and attached files): `soro_export`
   with `tab` and `attachCharts: true`. The page then links no picture (a chat would show the path
   of this machine); it keeps the line that names each chart, `**chart: NAME** (bar)`, over its
   numbers, and the answer lists each chart's PNG by that name. Post the Markdown as it is, then
   attach each PNG, titled with its chart's name. With Slack's tools:
   - `slack_send_message` takes the Markdown as it is (headings, `|` tables, `**bold**`, code blocks)
     up to 5,000 characters a message: a longer page goes in several, cut before a `#` heading, the
     rest as replies in the thread of the first (`thread_ts`). Never cut a table.
   - Each PNG: `slack_get_file_upload_url` (its `filename`, `content_length` in bytes, `alt_txt`: the
     chart's name), POST the file's bytes to that URL (`Invoke-WebRequest -Method Post -InFile …`, or
     `curl --data-binary @…`), then `slack_complete_file_upload` with the same channel, `thread_ts` of
     the page's message, and `title`: the chart's name.
   - The channel is the user's to name: ask before the first post, and post nothing else there.

## Handing a book on

- `soro_export`: an Excel workbook that calculates the same (formulas, not results).
- `soro_export` with `tab`: one tab alone. A page as Markdown (`BOOK-PAGE.md`), its `{{ … }}` put in
  as the preview shows them, and the Markdown in the answer; each chart it quotes as a picture beside
  it (`BOOK-PAGE.files/CHART.png`, and `.svg`), shown in the page over its numbers. With an `output`
  that ends in `.pdf`, the page printed to PDF by a browser of the machine; `.html`, one HTML file with
  its charts drawn in it; `.docx`, a Word document with its charts as pictures in it. With `attachCharts: true` (a page as Markdown), the charts to attach to a
  chat message, not linked in the page ("Presenting what you found", 5). With `sources: true`, a footnote
  to each quote of what it was worked out from; with `evidence: true`, after the page the rows it
  rests on, as their files have them (Markdown, HTML, PDF and Word). A table or a view as CSV,
  its values.
- The book itself (`.soro`) is the plain-text record: what was asked, how it is calculated, what
  was found (`check`, `mark`, `note`). Point the user to its preview in VS Code.
