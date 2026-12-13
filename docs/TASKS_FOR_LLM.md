# Doing a task with Soro

How to go about each kind of task, step by step. The grammar is in the other part (`write`); this
part says which tools, in which order, and what goes wrong. Every snippet here was run.

## Always

- Look at a data file with `soro_inspectFile`, not by reading it. It gives each column's kind, empty
  cells and odd cells, and a start for the table. Its `key` line is a guess from distinct values:
  drop it for logs and for any file where a value may repeat.
- Write and change a book only with `soro_proposeBook` (it writes nothing that cannot be read). Change
  rows of a CSV file only with `soro_editRows` (by key, or `#3` in a table without one; all or nothing). Never write either as text.
- Ask with `soro_query` and `soro_explain` instead of `soro_readBook` with many rows: they answer the
  question, not the whole book. `rows` keeps `soro_readBook` short.
- The tools read the files on the disk. What the user typed in VS Code and did not save is not
  there: if numbers differ from what the user says, ask them to save.
- Leave what you found in the book (a `check`, a `mark`, a pivot, a `note`): the user sees it in the
  preview, and the next session reads it. Say rows by file and line (`db.csv:2`).

## Logs: what happened, across applications, by time

**In short** (each step is told at length below, with what went wrong for others at it):

1. `soro_inspectFile` on each kind of file, or on a pattern of them: it gives the `format` to copy.
2. One table for each kind of log, then one table of them all by time (`table 全体 from a, b, c`, `sort 時刻`).
3. Do not start from the levels: `全体 show count() by 元, 型 = shape(firstLine(内容))`, the commonest first.
4. Each writer and version over time: `全体 show 最初 = min(時刻), 最後 = max(時刻), 件数 = count() by 元, 発信, 版`.
5. When it ran and when it stopped: a pivot of `rows 発信, 区間 = runs(時刻 gap 10min)`. What was begun and
   not ended (a job, a request): a `pair` (`soro_inspectFile` writes it for a log whose columns say so: "Its rows begin and end something").
6. Read about what you found: `全体 around TIME within 30s`, `全体 at FILE:LINE` for a row whole.
7. Mark the rows that carry the finding (`mark NAME = first(全体 where …)`), and write a `page` whose
   numbers and places are all quoted (`{{ NAME.時刻 }}`, `{{ NAME.at }}`), none written by hand.
8. Read the findings of the book after each change: SR259 (lines not read), SR261 (files not in the order of
   time: `sort 時刻`, and `prev`/`next` columns in a table made from it), SR257 (quotes not answered).

**Three traps** (each was fallen into by one who had read of it further down):
- A number looked for with `has "429"` is found inside `14290ms` and ids too: `has word "429"`, of several
  `has word ("429", "503")`.
- "The first error after" takes one of an hour later as readily: `first(… after 時刻 within 2min)`.
- A `.db` beside the logs is a database (SQLite): `soro_inspectFile` on it says how to export its tables.

The MCP server keeps the last two books calculated for ten minutes: the first question about a large
book reads it all (minutes), the next ones are answered from it at once, as long as the book and its
files are as they were. Ask several questions in a row rather than rewriting the book between them.

**Start small.** Many files or a large one: look at one small file first, write the book for one
folder (`from Orch4/*.log`), check the pattern and the columns, then widen it (`from **/*.log`). A
book need not stand beside its data: name the files by a path in quotes (`from "C:/Data/Logs/**/*.log"`),
so nothing is written where the data is. Write the book in a folder the client works in (its working
folder, or one open in it): `soro_proposeBook` refuses to write outside them, and says so. `soro_proposeBook` checks a table of many files on its first
few and writes the book (it says so); the whole is read when the book is asked, with progress.

1. **Look at each file.** `soro_inspectFile` on each: CSV, TSV, and rows of JSON (`.jsonl`, `.ndjson`,
   `.json`, `.log`) are read as tables. Find in each the time column and the message column.
   Files of one kind, a day each or written in turn: ask of them together by their pattern
   (`C:/…/Logs/*_Execution.log`, `…/internal/Robot*.log`). It says whether one table reads them
   all, with the start of that table, or which are read otherwise.
   Text in columns at fixed places: a `table … from x.txt` with `widths` (section 3 of `write`);
   `soro_inspectFile` gives the widths it would cut by.
   **The Windows event log** is no file of text: write it out as CSV first (PowerShell), `Get-WinEvent
   -LogName Application -MaxEvents 5000 | Select-Object TimeCreated, LevelDisplayName, ProviderName,
   Id, Message | Export-Csv app.csv -Encoding utf8BOM`, and it is a table as any CSV is:
   `TimeCreated` is read as a time, `level(LevelDisplayName)` is its level, and `Message` holds
   several lines (`shape(firstLine(Message))`).
   **A log written as text** (`2027-01-05 10:00:01 [ERROR] …`): `soro_inspectFile` says so, shows
   its first lines and gives a `format` to start from: the line as it is written, its columns in
   braces. Check it against those lines:
   ```
   table app from app.log
     format "{時刻:datetime} [{重さ:level}] {内容}"
   ```
   `{NAME:TYPE}` is a column (types: `datetime`, `date`, `time`, `int`, `number`, `word`, `text`,
   `level`: a log's level as `level()` writes it, INFO and Information both Info);
   `{NAME}` runs to the next blank, the last to the end of the line; a blank is any blanks, and the
   rest is as written (`[`, `]`, `=>`, `-`). A line the format does not read goes on the row above,
   in its last column (a stack trace stays with its error); `line()` is the row's first line. A line
   no format says: `pattern "REGEX"` instead, its named groups the columns.
   **A log that writes its message on the line under its time** (a robot's:
   `2026-12-03T11:35:48+09:00 => [ERROR] [UiPath.Service.UserHost] [25.10.19.0]`, then
   `System.TimeoutException: Connect timed out`): the line with the time holds only tags, and what
   happened is on the lines under it. `soro_inspectFile` says so, and gives a format that reads every
   [tag] of the line with the time (counted over the whole file: some lines write three, some six):
   ```
   table robot from "internal/Robot*.log"
     format "{時刻:datetime} => [{重さ:level}] [{発信}] [{タグ2}] [{版}] [{タグ4}]? [{タグ5}]? [{タグ6}]? {内容}"
   ```
   The lines under each row then go into `内容`, which the line left empty: ask `内容 has "Exception"`,
   group by `shape(firstLine(内容))` (the first line of a message with its stack trace under it), by
   `exception(内容)`, or by `版` itself (no `match` to dig it out of the text). A format that leaves
   tags in `内容` (it reads only the first) takes `rest 本文` beside it, the lines under a row then in
   `本文` (soro_inspectFile says which). The files of a log written in turn (`Robot.log`, `Robot0.log`,
   `Robot1.log`) are read in the order of the times they begin, not of their names: `first()` and
   `last()` of it are its first and last in time. **Do not trust the levels**: a robot's log wrote 26,880 `Connect timed out` at
   INFO, and 11 lines at Error; `重さ = "Error"` would have hidden that its service was down for six
   days. Look at the whole first, `全体 show count() by 元, 例外 = exception(内容)`, then narrow down. **Never leave them out with `lines` there**: the rows would all be INFO with nothing
   said (a whole robot's log came to that once, and nearly to a wrong conclusion).
   `soro_inspectFile` also counts the **kinds of lines** (by how they start) and says which start with
   a time. The others go on the row above (a stack trace, a message under its time): keep them.
   Only when they are no part of any row (the bodies of answers between requests, HTML), leave them
   out before the pattern with `lines "^\d{2}:\d{2}:\d{2}"` (it gives the line). What goes on a row is shown
   as far as 500 characters (memory: a log's bodies would be held whole): the cell ends `… cut at 500 characters`.
   **A search is of the whole row all the same**: `内容 has "…"`, `ends`, `match(内容, …)`, `exception(内容)`,
   `firstLine(内容)`, `len`, `right` read a row that was cut from its file, all its lines. Search the
   column itself, not a text made of it: `lower(内容) has …` or a column `shape(内容)` is of the 500
   characters, and says `(Not looked through: …)` (`has` takes large and small letters alike anyway). A row whole, as
   the file has it (a stack trace deeper than that): `soro_query` `全体 at Robot.log:69864` (the line
   the column `at` gives). A day that is only in the name of the file or its folder
   (`2025-11-30_Orch1.log`): `day fileDate()` under the table, beside a `format` that reads the time
   as `{時刻:time}`: `時刻` is then a time with its day, and a time an hour or more earlier than the
   one before is of the next day (a log over midnight). Many logs in folders:
   `from Logs/**/*.log`, and `folder()` says which.
   It says, by kind and line, what **looks like a secret** (a token, a password written out), never
   the value: write `mask secrets` at the margin, once for the book, and tell the user (it is a finding of its own). To put such
   a log with others, name the table as a source: `from app, db` (a table is named by its own name; a
   file named among them takes `as`: `from app, db.csv as db`). Several logs written as text: a table
   each, with its own `format` (each is its own grid in the preview, and says its own rows), then
   one table of them all:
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
   table 全体 from studio, robot, oidc, 実行
     zone +09:00
     col 時刻
       実行 = timeStamp
     col 重さ
       実行 = level(level)
     col 内容
       oidc = 本文 ?? 内容
       実行 = message
   ```
   A column says on its own line what it is in most sources (`col 時刻`: each source's own `時刻`),
   and on the lines under it only the sources it differs in: a source
   added later needs no line. A column only some have: `col 版?`, empty in the others. `robot, oidc = …`: one formula for several sources. A row `rest` puts no line under has `本文`
   empty (not ""), so `本文 ?? 内容` is its own line then.
   A text log named straight in `from` is said (SR223): it is no rows of JSON. The levels of the text
   logs are read as `[{重さ:level}]` (INF, Information and INFO one Info), and those of the JSON log
   made so, `実行 = level(level)`: then `重さ = "Error"` is of every source alike (a level written two
   ways, INFO against "Info", is said: SR303). `exception(本文)` is the first exception a row names.
   Times without a zone beside times with one (+09:00) are said (SR228): when they are of the same
   clock, say it with `zone +09:00` (at the margin, for the book).
   A level `level` makes nothing of (`UiPath.Studio.Helm`: a line read a column off) is said (SR236),
   with the first row: look at that line against the `format`. A column in brackets, `[{発信}]`, runs
   to its bracket; a time takes the offset written straight after it (`+09:00`), and one after a blank
   is its zone, under its name (`{時刻:datetime} {時刻:zone} [{重さ:level}]`): one column, the time with its
   zone, so logs of other zones are not read wrong without a word. Any other name is written once: what a
   line writes that is not wanted is `{_}`, read and no column (`[{_}] [{_}] {内容}`), as often as
   there is such a place. A condition a page asks again and again
   (`内容 has "Connect timed out"` in five places) is a table: `table タイムアウト from 全体` with
   `where 内容 has "Connect timed out"` under it, then `count(タイムアウト)`. Many kinds of lines to leave out
   at once: `内容 not has ("Connect timed out", "HeartbeatV2")`; a line that starts so,
   `内容 starts "Started "` (no counting of letters with `left`); a number as a word of its own,
   `内容 has word "429"` (`has "429"` also finds `Duration 14290ms`: 25 rows where 5 were meant).
   Lines that write more [tags] than others (`[INFO] [UserHost] [UserHost] [25.10.20.0]` beside the
   same with `[RobotService.ConnectOrchestrator] [] [00-80e1…]` after it): `[{操作}]?` reads one that
   some lines write, empty in the others. Do not copy a format of other logs: soro_inspectFile gives
   the format of these lines, its `[{タグN}]?` counted over them, and a column no line fills is said
   (SR239: a `[{x}]?` copied from an example was empty on every row). A format that reads no line at
   all is refused, with the first line to hold against it (SR256); there is no `[{タグ}]*`. **Read
   SR259**: rows with a line under them that begins with a day and a time (a time, in a log read with `day`). Such a line is most likely
   a row the format did not read (written with a tag more, or without the `=>`), and it is counted
   nowhere: look at the row it names (`TABLE at FILE:LINE`) and widen the format.
   **How much of a log a kind of row takes**: `col 行数 = lineCount()` (the row's own line and those
   under it), then `sum(行数)` of the rows against `sum(robot.行数)`: "97% of the log is one exception".
   **Summing up the errors of several sources**: group by the source too, `by 元, 型`, or a pivot of
   each: a `top 20` of them all is the largest source's (195 of Studio's once hid an Oidc
   `AuthorizeSignIn timed out` and a Helm error that a session before had found). **An event without
   its end** (a job started and never finished): look at every source about its time,
   `全体 around 終わらないジョブ.最初 within 30s` (a column of times of a table, each row a moment;
   or the times written out, `全体 around 2026-11-12 14:53:22, 2026-11-13 10:19:01 within 30s`;
   more after it than before, `before 10s after 3min`, not `時刻 >= … and 時刻 <= …` for each):
   another source often says why (Studio's `Waiting for ExecutionCompleted timed out`). **And the
   other way**: each timeout or exception that names an event (`ExecutionCompleted`, a job), every
   one of them, `全体 where 内容 has "ExecutionCompleted timed out"`, with what it was of: a job that
   ended may still have had its end not come through (a session saw only the one beside an
   unfinished job, and lost the one of 11-13 a session before had found).
2. **One table for all of them**, the rows of each source one under another, by time:
   ```
   table 全体 from app/web.log as web, db.csv as db
     col 時刻
       web = timestamp
       db = 日時
     col 元 = source()
     col 重さ
       web = level
       db = if(code = 0, "Info", "Error")
     col 内容
       web = message
       db = エラー内容
     sort 時刻
   ```
   `col NAME` with a line for each source under it (`web = timestamp`): what the column is in that
   source (any formula of its columns, by their names). A source with no line: its column of that
   name. `col NAME = FORMULA` on one line: the same formula for every row. `source()`, `file()`, `line()`:
   where the row is from, to group by (`by file()`). A row is named later by its place, which needs
   no column: each list of rows of files gives it as `at` (`Robot.log:69864`), and a page writes
   `first(全体 where …).at`.
3. **Check each time column is a time**: `soro_inspectFile` says `datetime` for it. Two sources may
   write times in two ways, as long as each is read as a time. One read as `text` (a way of writing
   Soro does not know) does not sort with the others: tell the user.
4. **Narrow down** with questions, not by reading rows:
   - where something is concentrated, without a pivot in the book: `全体 where 重さ = "Error" by
     file() top 5` (`count()`, the number of rows, when nothing is shown); more than one thing: `全体 show count(), 最長 = max(所要) by 元, 内容 top 10`
     (what to show first, then `where`, then `by`, then `sort` and `top`, as SQL writes it: `… by 元, 内容 sort 最長 desc top 10`; without `sort`, the groups of the most rows first when `count()` is shown, else the largest of the first thing shown);
     the same message but for its ids, times and counts: `by 型 = shape(内容)` (digits made 9, GUIDs `<guid>`; a code such as `NU1801` or `CS0246` stays as it is);
     by a formula of a row: `by 日 = 日時.date`, `by text(日時, "yyyy-MM-dd HH")` (no column needed)
   - `match` gives an empty cell where it finds nothing, without a word: check what it left out,
     `全体 where 内容 has "RES Status:" and 状態 = empty` (a status of `ERROR` that `(\d+)` did not take)
   - `全体 show 時刻, 元, 内容 where 内容 has "timeout"` (`has`: the text anywhere, case ignored; a long
     cell is cut at 120 places: `left(内容, 300)` shows 300)
   - the first, the last and how many of the rows a condition keeps, said once: `全体 show 最初 =
     min(時刻), 最後 = max(時刻), 数 = count() where 発信 = "Svc"` (one row, of those rows together;
     beside a column of the row, `show 時刻, …`, the rows are listed)
   - the groups that count: `全体 show 件数 = count() by 発信 having 件数 > 1000` (`having`: of the
     groups, by the names of what is shown; `where`, before `by`, is of the rows)
   - the rows with the longest of something worked out: `robot show 時刻, 所要 = timespan(match(内容,
     "Duration:([\d:.]+)")) sort 所要 desc top 3`
   - what came next after a row, and how long after: `first(全体 where 内容 has "timed out" after 印).時刻 -
     印.時刻` (`印` a mark; `after`, `before`: a row or a time, by the table's time); in a pivot, of each
     of its rows, `col 次まで = first(全体 where 内容 has "timed out" after 開始).時刻 - 開始` (`開始` a column
     of the pivot). `last(… before 印)` is what came before. So "19 seconds after" in a page is a quote
     (`{{ … }}` writes it `19s`), not a number typed, and not a row found by eye and named by its line.
   - each writer's longest silence: `全体 show 最長 = max(next(時刻) - 時刻) by 発信` (in what `by`
     adds up, `next` is the next row of the same group, as in a table of that writer alone; the same
     in a pivot's `col`)
   - the one value the rows of a group share (the version a run was of): `only(版)`, in a pivot's
     `col` or a question's `show`. A group that holds two is said with its rows (SR307), which is
     what to know of it; `first(版)` and `last(版)` take one by the order of the rows (`last(版 sort
     時刻)` by a column's). Not `max(版)`: of texts `max` goes by the letters, and `"25.9.0"` is
     larger than `"25.10.0"`.
   - a formula several things of one question read, written once: `col` after the table,
     `全体 col 所要 = timespan(match(内容, "Duration:([\d:.]+)")) show 最大 = max(所要), 中央 =
     median(所要), n = count() where 発信 = "Svc"` (several with commas; `where` and `by` read them
     too). It is the column the book would have, and the answer ends with its line to copy under the
     table.
   - `全体 where 重さ = "Error" and 時刻 >= 2027-01-05 10:00:00` (a time in a formula, as logs write it)
   - `count(全体 where 重さ = "Error")`: the rows (a table named alone; `count(終わらないジョブ)`)
   - a start with no end (a job that never finished): count the two by the id, those with no end first
     (by a field the log writes for it, a state, an event's name, or one only those rows fill, as
     soro_inspectFile says, when there is one: the words of a message are of the language of the
     machine, `開始されました` on one and `started` on another),
     `全体 show 終わり = count(where 内容 has "ended"), 始め = count(where 内容 has "started") by jobId sort 終わり top 20`
   - a question grouped by `by` ends with the pivot that keeps it, as the book writes it: copy it into
     the book when what it found is to stay.
   - counts by source and weight: a pivot, then `soro_explain` on a cell says which rows it counts:
     ```
     pivot 件数 from 全体
       rows 元
       across 重さ
       cell count()
     ```
   - Parts of a time: `時刻.hour`, `時刻.date`; by the hour: `text(時刻, "yyyy-MM-dd HH")`.
   - A row whose cell is empty is not chosen by `where` or `mark` (`ms >= 1000` skips lines with no
     `ms`). `max`, `min`, `median` and `percentile` pick among the cells that hold a value; `sum`,
     `avg` and `check` still say an empty cell. `error = ""` holds for an empty cell.
     **With `or`, the whole condition fails on that row**, the other side too:
     `状態 >= 400 or 内容 has "ERROR/CANCELLED"` leaves out the `ERROR/CANCELLED` lines themselves,
     whose `状態` is empty. Write `(状態 ?? 0) >= 400 or …`. `and` and `or` side by side: write the
     parentheses (`重さ = "Error" or (重さ = "Warn" and 元 = "robot")`); without them, how it was read
     is said (SR237).
   - text inside a message: `match(内容, "code=(\d+)")` (a group: what it holds); a time written in a
     way of its own: `datetime(when, "dd/MM/yyyy HH:mm:ss")`; also `number`, `text`, `left`, `right`,
     `mid`, `replace`, `trim`, `lower`, `upper`, `len` (a level in lower case in one log and upper case
     in another: `upper(level)`).
5. **Mark what matters**, so you and the user can come back to it:
   - by a condition, under the table: `mark 重さ = "Error"`, `mark 内容 has "timeout"`;
   - one row, at the margin of the book (not under a table): `mark at db.csv:2, web.log:2`. It marks
     that row in every table that reads the file. Where a row is: `soro_query` lists the rows of a
     file's table with a column `at` (`db.csv:2`). A file name found in several folders
     (`Robot.log` of each day) is not enough (SR235): copy `at` as given, with its folder.
6. **Read around the marks**: `soro_query` `全体 marked within 30s`: each marked row with the rows of
   every source 30 seconds before and after it (by the table's time), `*` on the marked ones; `全体
   marked 5`: with 5 rows before and after it (a log of many lines a second beside one of a few a day:
   by time, not by rows). Then tell the user what happened, by file and line. Leave a source out, or
   keep only the errors, with `where` before it: `全体 where 元 != "uia" marked within 30s`, `全体 where
   重さ in ("Error", "Fatal") around 終わらないジョブ.最初 within 30s` (`where` narrows the table looked in;
   written after the window, it is not read; the columns to see first, `全体 show 時刻, 元, 内容 where …
   around …`). Of several moments or marks, the rows of each come under it. How many of each
   source there are about a moment: `全体 show count() by 元 around 2026-11-13 10:55:37 before 2s
   after 5min`. A span of time
   with a condition: `全体 where 内容 has "Connect" around 2026-11-25 19:01 after 7d`. A row a finding
   quotes, in a formula: `全体["Robot.log:75177"].内容`, by its place as `at` gives it; kept as a
   value, it is a row with its columns: `value 停止 = 全体["internal/Robot0.log:37245"]`, then
   `起動.時刻 - 停止.時刻`. **When did it run?** A pivot of `rows 区間 = runs(時刻 gap 5min)` (a
   run ends where 5 minutes pass without a row) with `col 開始 = min(時刻)`, `col 終了 = max(時刻)`,
   under `where 発信 = "UiPath.Service.UserHost"`: the times it ran and stopped, not copied off a table.
   Of every writer at once, `rows 発信, 区間 = runs(…)`: each writer's runs (the runs of a key beside
   others are of each of their groups), and `prev(終了 by 発信)` the end of a writer's run before.
   An Execution.log writes the start and end of a job in the language of the machine (`実行開始`,
   `Execution started`); its end alone writes `totalExecutionTimeInSeconds`, and its start alone
   `initiatedBy`: `soro_inspectFile` says which column only one kind of row fills, and `where
   totalExecutionTimeInSeconds != empty` is the ends in any language.
   **Look at each version and writer over time**: `全体 show 最初 = min(時刻), 最後 = max(時刻), 件数 =
   count() by 元, 版` (or `発信`): a service stopped is where one version's last row is and the
   next's first is not, and an update is where a version gives way to another (a session took two
   weeks of `Connect timed out` for one outage; a day of the next version, running fine, stood between).
   **A day nothing happened** is no row of a question grouped `by`: a pivot of `rows 日 = 時刻.date
   every day` has it, with 0. The first line of a log written in turn (`Robot1.log` beside
   `Robot.log`) is where the file begins, not where what it says began. So a 0 of a day before it is
   "no row left", not "nothing happened": spread across the sources (`across 元`, `cell count()`), each
   column is empty outside its own first and last day; in a `col` over several logs, leave such days empty (the
   value at the margin, not `min(robot.時刻)` in the pivot, which there is of each day's own rows),
   `value 記録の初日 = min(robot.時刻).date` at the margin and `col 心拍 = if(日 < 記録の初日, empty, count(where 内容 has "HeartbeatV2"))`.
7. **Large files** (millions of rows): a query with `where` and a mark by a condition go over every
   row once (seconds); `mark at` is instant. Query first, then mark the few rows found by `at`.
8. **Leave a book that answers, not the rows.** The table of every line is what the others are
   made from, not what the user reads: a preview grid of a million rows says nothing, and may not
   draw. Before you reply, write what you found into the book, in this order (tabs stand as written):
   ````
   page 所見
     ```md
     Logs to {{ text(max(全体.時刻), "yyyy-MM-dd HH:mm") }}: PAT sent {{ count(全体 where 接続 = "PAT" and 日 = 2026-11-05 and 方式 != empty) }}
     requests on 2026-11-05; {{ count(全体 where 接続 = "PAT" and 状態 = 401) }} came back 401.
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

   table エラー行 from 全体
     where (状態 ?? 0) >= 400
     show 日時, 接続, 内容, ファイル, 行
     sort 日時

   table 全体 from "C:/Logs/**/*.log"
     …
     show 日時, 接続, 内容, 状態, ファイル, 行
   ````
   A page of the findings first, its numbers quoted from the book; then pivots where things
   concentrate (by day and source, by source and status) and a line chart of a pivot by day; then
   the rows that matter, narrowed by `where`, with the file and line to go back by; the table of
   every line last. What you asked with `soro_query` on the way is what these are made of: the
   user should not have to ask it again. See "Presenting what you found".

## Logs: lines that took long

Three shapes; each was run. A length of time is written `250ms`, `2.5s`, `10min`; `timespan(text)`
reads one from a text, and a CSV column of `1200ms` is read as lengths of time by itself.

1. **The line says how long it took** (`end 4100ms`, `"elapsed": 2.3`):
   ```
   col 所要 = timespan(match(内容, "(\d+ms)$"))      // or: number(match(…)) * 1ms
   mark 所要 >= 1s

   table 遅い from app
     where 所要 >= 1000ms
     sort 所要 desc
   ```
   `soro_query` `遅い` (with `places: true`) lists them, slowest first, by file and line.
   Percentiles: `percentile(app.所要, 95%)`; by endpoint at once: `soro_query` `app show p95 =
   percentile(所要, 95%), 件数 = count() by 要求 top 10`, or kept in the book, a pivot with `col p95 =
   percentile(所要, 95%)`, `sort p95 desc` and `top 10` under it.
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
   - `要求ごと where 終了 = empty`: what started and never ended (a hang), each with its line (`at`).
   - `要求ごと sort 所要 desc top 10`: the slowest. An id used again (a service that starts and stops
     many times) is a row each time; what begins again before it ended is a row not ended.
   - It shows `by`, the two times and its `col`s; the other columns of the row that begins are there
     (`show 開始, 所要, 内容`, `show *`, `where 発信 = "Svc"`). `where`, `sort`, `top`, `check`, `warn`,
     `mark` under it as under a table. Without `by`: one thing at a time, the next row that ends.
   - An end with nothing begun before it (the file begins in the middle) is in no row: SR262 counts them.
   - what came next after each of them: `col 次 = first(全体 where 重さ >= "Error" after 開始).at`; the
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
   `median` pass it over; `avg(app.次まで where app.次まで != empty)`.)
   **How often** something comes (a heartbeat, a retry): the same column of its rows alone, then the
   median, `median(app.次まで where 内容 has "Heartbeat")`: of the rows of that kind,
   `col 次まで = next(時刻 where 内容 has "Heartbeat") - 時刻`.

**In a table of several logs**, a column of one source: its name after the source's, `実行.jobId`, is
the row's when the row is of that source, else empty, in a question and in a formula alike:
`全体 show count() by 実行.jobId`, `where 実行.totalExecutionTimeInSeconds >= 60`. To keep one as a
column: `col 所要 = empty` with `web = elapsed_ms * 1ms` under it; then `where 所要 >= 1s` and
`mark 所要 >= 1s` take that source's rows alone, and `percentile(全体.所要, 95%)` is of it alone.
Per source at once: a pivot with `rows 元` and `col p95 = percentile(所要, 95%)` (`元` is `source()`).

## Budget against actuals, or any data with totals to check

1. `soro_inspectFile` each file. A table for each, with its key (an id that never repeats) and its
   types (`col 金額 : 円`: a unit makes sums safe; `soro_inspectFile` says which columns are numbers).
2. Calculated columns (`col 差 = 実績 - 予算`), `total` for the columns to add up, and a `check`
   for what must hold (`check sum(実績.金額) = 合計.金額`). A check that fails names its rows.
3. A pivot to compare by month or by item (`rows`, `across`, `cell sum(金額)`).
4. Findings name a row and a reason: an empty cell is not zero (write `金額 ?? 0` only when the
   user says it is zero); text in a column of numbers is said, not dropped.

## An estimate, what-if, and finding values

- Inputs as `value` lines, the model as formulas over them (section 2 of `write`).
- **What-if**: a `scenario` with other values; `soro_readBook` lays the scenarios side by side in
  the table `scenarios`. Do not copy the model to change an input.
- **Guard the formulas**: a `test` with numbers worked out by hand (`given`, `expect`); with rows
  under `given` (`明細 show 品目, 数量` and `- a, 3`) it tests the formulas of columns. A failing test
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
   they follow the data, and the rows that show it:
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
   "UiPath.Service.UserHost" and 止まっていた > 1h).開始` (when the service came back). Beside it: the tables
   the findings rest on (`slow`, a pivot by source), `mark` on the rows that matter, a `check` for
   what must hold from now on, and a ```` ```md ```` under the book saying in a line what it is.
3. **Point to it**: "open `incident.soro` and its preview (Ctrl+K V), tab *Findings*". Each table,
   pivot and chart is a tab; ★ rows are marked in the grids of the files themselves.
4. **To hand on** to someone without VS Code: `soro_export` (an Excel workbook that calculates the
   same, or one table as CSV); a chart as PNG or SVG from the preview's export.

## Handing a book on

- `soro_export`: an Excel workbook that calculates the same (formulas, not results).
- The book itself (`.soro`) is the plain-text record: what was asked, how it is calculated, what
  was found (`check`, `mark`, `note`). Point the user to its preview in VS Code.
