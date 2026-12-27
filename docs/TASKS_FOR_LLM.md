# Doing a task with Soro

How to go about each kind of task, step by step. The grammar is in the other part (`write`, and `write:logs` for a log written as text, several sources, `zone`, marks, `mask`, `pair`, rows in time and runs); this
part says which tools, in which order, and what goes wrong. Every snippet here was run.

## Always

- Look at a data file with `soro_inspectFile`, not by reading it. It gives each column's kind, empty
  cells and odd cells, and a start for the table. Its `key` line is a guess from distinct values:
  drop it for logs and for any file where a value may repeat.
- Write and change a book only with `soro_proposeBook` (it writes nothing that cannot be read; and no
  whole `text` over a book you have not read, unless the user says so, whom Soro asks itself: a book
  of an earlier session you were told to leave alone stays, and yours goes to another path). Change
  rows of a CSV file only with `soro_editRows` (by key, or `#3` in a table without one; all or nothing). Never write either as text.
- Ask with `soro_query` and `soro_explain` instead of `soro_readBook` with many rows: they answer the
  question, not the whole book. `rows` keeps `soro_readBook` short.
- The tools read the files on the disk. What the user typed in VS Code and did not save is not
  there: if numbers differ from what the user says, ask them to save.
- Leave what you found in the book (a `check`, a `mark`, a pivot, a `note`): the user sees it in the
  preview, and the next session reads it. Say rows by file and line (`db.csv:2`).

## Logs: what happened, across applications, by time

**This part is enough to begin: do not read the others first.** `soro_inspectFile` writes the first
book, `soro_proposeBook` says what is wrong with it, and the overview says what there is to look at.
Then read what the work in hand needs, when it needs it:

| when | read |
|---|---|
| a `format` is to be widened or written, several sources put together, more questions to ask | `tasks:logs2` (a table for each kind of file, one table of them all, the questions by what they tell) |
| marks, when something ran, how often it happened, what did not end; a long page, its checks and charts; what went wrong for others | `tasks:logs3` |
| how a line of the book is written, in full | `write:logs` (`format`, sources, marks, `pair`, the words of time), `write` 4 (conditions) |

**In short**:

1. **`soro_inspectFile` on the folder**: it sorts the files into their kinds and gives a book to start
   from, a table for each kind (with its `format`), one table of them all by time, and a `pair` where
   rows begin and end something; read on a few files, with what is wrong with it. `soro_proposeBook`
   with that text. (On a file or a pattern of files: that kind alone, with its first lines.)
2. Look at what it made: the names, a `zone` where SR228 asks for one, what it could not read. `written +00:00`
   under a table: the clock its log is written by; `zone local` under `book`, the clock told by. Files
   not read (a program's binary logs; ones left out) are said in the page, counted by a table of the files
   themselves: `table unread from "*.bin", "*.dat"` with `each file` under it, and `{{ count(unread) }}` (of those
   read, `{{ countDistinct(all.file) }}`).
3. **`soro_query` `all overview`**, before anything else is asked: who wrote and when, how often each
   writes and where it was silent for long against that (with the rows a silence stands between),
   the levels, the commonest kinds of row. Do not start from the levels. Where it says a kind of
   row was "written only while another was silent", those rows may be that other being down, not a fault of their own: read them so before counting them as errors.
4. Then what the overview points at, by questions of your own: `all show count() by source, form =
   shape(firstLine(message))`, `all show earliest = min(time), latest = max(time), n = count() by source, writer, version`; a condition is a key
   too, `by succeeded = message has "hr=0x0"`.
5. What happened, as rows: a `pair` is a row for each thing that begins and ends. **How many times
   something failed, and when each was**: `pair episodes from failed` with `run began to ended gap 10min` under it (rows
   less than 10 minutes apart are one time), then `count(episodes)`, `episodes.ended.at` (its two ends are names of their own,
   none a subset or a table has: `count(ended during this)` is refused where `ended` is both); when a writer ran, `run … gap usual`,
   `by writer`. A silence the overview listed: the `pair` of a `gap` it gives. What was begun and not
   ended (a job, a request): `start` and `end` (`soro_inspectFile` writes it for a log whose columns say so).
6. Read about what you found: `all around TIME within 30s`, `all at "FILE:LINE"` for a row whole.
7. Mark the rows that carry the finding (`mark NAME = first(all where …)`), and write a `page` whose
   numbers and places are all quoted (`{{ NAME.time }}`, `{{ NAME.at }}`), none written by hand. How
   they are said, once under `book`: `times "yyyy-MM-dd HH:mm:ss"` for a time, `spans
   "d日h時間m分s秒"` for a length of time (19秒, 6日14時間: in the language of the page, its two largest parts,
   the smaller rounded: 1:00:19 is 1時間). Where
   the finding is when, or where things gather, one chart of the pivot that shows it; where it is a
   row, none.
8. Read the findings of the book after each change: SR259 (lines not read), SR261 (rows not in the order of
   time: files named one by one; a pattern's files are put together by time), SR257 (quotes not answered).

**The Warn and Error rows, sorted into kinds, and a page of them** (what most first books come to):

````
book
  mask secrets
  times "yyyy-MM-dd HH:mm:ss"
folder "C:/…/Logs"
value window = 5min

page findings
  # Findings

  The {{ count(warnOrMore) }} rows of Warn or more all fall into the kinds below; left over: {{ check count(unsorted) = 0 show "{} rows" }}.

  1. **Connection failures**: {{ count(connectFailed) }} rows in {{ count(episodes) }} episodes. Every row is followed within {{ window }} by a success in the same file {{ check all(connectFailed, any(succeeded after this within window same file)) }}.

  {{ episodes show began, ended, n, began.at }}

  2. **Access denied**: {{ count(denied) }} rows, in every file {{ check all(logs by file, any(where denied)) }}. The first is at {{ first(denied).at }}.

table logs from "*.log"
  format "{time:datetime} [{level:level}] {message}"
  col file = file()
  subset succeeded where message has "connected"
  subset warnOrMore where level >= "Warn"
    marked subset connectFailed where message has "connect timed out"
    subset denied where message has "access denied"
    others unsorted

pair episodes from connectFailed
  run began to ended gap 10min
  col n = count()
````

- A `subset` further in is of the rows of the one above it; `others`, what the ones beside it leave;
  a row two keep counts twice: the later says `and not connectFailed`.
  While `count(unsorted)` is not 0, look at them: `unsorted show time, message, at`. `marked`: its rows have a ★ in the
  preview, the few a reader is to look at (all of them, `logs marked`).
- A condition reads `has` (in any case), `has any ("a", "b")`, `not has`, `starts`, `is empty`, `and`, `or`, `in (…)`. Within an aggregate's
  brackets a name is of the rows counted, and `this` is the row that asks; `same file`: of its file. Outside them a name is
  the row's own, under a pair too: `began.message`, `recovery.time - began`; inside, `this.began.message`.
- `after this` of a row of a pair is after it ended, `before this` before it began, `during this` from the one to the other.
- Rows whose value some row of another table has (an id that failed, and all its lines): `logs where any(connectFailed same id)`, not `in`. By an id the lines name, not by a window of time: `any(finished same id)`.
- Lines whose Warn is of no matter: a `subset harmless where …` beside, and `where level >= "Warn" and not harmless` in warnOrMore: the level stays as written.
- A row of a `run` is its rows: `count()`, `countDistinct(file)`, `count(where …)` under the pair are of them, and it has no column of one row (`began.message`). `by file`: a row for each run of each file (one outage two files write of is two rows: its line in the answer says how many by time alone), then `same file` is the run's: `first(succeeded after this same file)`; `after this` alone goes over every file.
- A part of a text: `find message "Client/{version} ("` under the table, a column (up to the `?` of an address, `"Client/{version}?"`); in a formula, `find(message, "Client/{} (")`; a number the lines say,
  in the sentence itself, `{{ only(find(logs.message, "retry in {:int} s")) }}` (the same on every one); the largest of one id's,
  `{{ max(find(logs.message, "try #{:int}") where id = first(connectFailed).id) }}`. A code in hex,
  `{hr:hex}` or not, compares as a number, unquoted: `hr != 0`, `hr = 0x80070005`.
- How many times a value changed: `count(logs where changed(version by writer))`, each writer apart (without `by`, two that each say
  their own change it to and fro). `count(byVersion)` of a pivot by version is how many versions there are, not how often it changed. The one now, `last(byVersion).version`, since `last(byVersion).earliest`
  (with `sort earliest` under the pivot): not `byVersion["26.2"]`, a key typed, which stays when the next version comes.
- Each number of a sentence is quoted, `{{ … }}` (a section of the page is `4.`: a bare `4` is a number typed); each "every" and "none" has its claim in the same
  sentence, before the full stop, `{{ check … }}`: ✓, or ✗ with where it fails (a question too:
  `check all(T, C)`, `check NAME`). `all(T, C)`: of every row;
  `none(T where C)`: no row; `all(T by file, any(where C))`: of every file. "Every line of svc is denied": `all(logs where writer = "svc", denied)`, not two
  counts held equal. `first(connectFailed)` to `last(connectFailed)` is no "time it lasted"
  where it happened twice: the rows of episodes are.

**Traps**:
- The page of what was found is the first tab of the preview wherever in the book it is written. Added to a book that has its tables:
  one edit of `soro_proposeBook` with `old: ""` and the page as `new`.
- **"It is followed by …"**: name the row that follows, `subset finished where message has "finished"`, and it is one short form
  everywhere (a `subset`, a `count`, a `check`): `any(finished after this within window same file)`, "a finished comes within window, in the
  same file"; `none(…)`, none does; `before this same file`, one came before, however long (the nearest of them, `last(finished before this same file)`: its `.time`, `.at`; the next after, `first(finished after this same file)`); `around this within 3 rows same file`, on either side. Those it is not so of:
  `subset unfinished where none(finished after this within window same file)`.
- "It was written during …" (a request, a job): not so many rows, which other threads write between, but the pair of them, `at` the row:
  `all(denied, any(requests at this same file))`, one was going on then (`requests where began.message has "BITS" at this`: such a one).
- The rows about some rows need no mark: `logs show time, message around (logs where CONDITION) within 3 rows` (what to show first).
- "The first error after" takes one of an hour later as readily: `first(… after this.time within 2min)`. "Straight after" is said in rows,
  `any(succeeded after this within 1 rows same file)`: minutes hold with other rows between.
- A `.db` beside the logs is a database (SQLite, LiteDB), not a text: a folder of its tables (`from "state.db/jobs"`); `soro_inspectFile` on it lists them.
- `lines` leaves lines out before they are read: never the lines under a row of a log that writes its
  message there.
- Summing up the errors of several sources: group by the source too (`by source, form`), or a pivot of each.
  A `top 20` of them all is the largest source's.

### Where to write, and how much to read

- **Start small.** Many files or a large one: look at one small file first, write the book for one
  folder (`from "Server4/*.log"`), check the format and the columns, then widen it (`from "**/*.log"`).
- **Logs sent packed are read as they came**: do not unpack them. A zip is a folder in a path
  (`from "case.zip/Logs/*.log"`; `soro_inspectFile` on the zip answers as on a folder and its start
  reads the zip), and a rotated `app.1.log.gz` is the log it holds (`from "app*.log*"`). Places,
  `file()` and `around` name the archive: `case.zip/Logs/Agent.log:120`. A database beside the logs
  (a browser's `History`, an app's `state.db`) is a folder of its tables the same way: do not export
  it (`from "History/urls"`; `soro_inspectFile` on it says its tables).
- A book need not stand beside its data: `folder "…"` once at the margin, or a path in quotes
  (`from "C:/Data/Logs/**/*.log"`); a book of two folders or more names each (`write` 3.1; the starts
  `soro_inspectFile` gives of two folders go into one book so). Where no place is said for the book: the
  folder of the work in hand (the case's, the project's; none: one made for it under the user's
  documents), not the one the program writes its logs in, nor a temporary one; and tell the user where.
- **A product's logs read case after case**: when a book that reads them already stands beside the
  cases (`common/acme.soro`, its logs by a named folder, `from logs "Agent*.log"`), a case's book is
  `use "../common/acme.soro"`, `folder logs "Logs"` and its page: the tables, checks and pairs are
  that book's, read from this case's logs. Put what a case teaches about reading the logs into the
  common book, in its own file; what is of this case alone (its marks, its page) into the case's.
  A kind of log a case may lack is `table tray? from logs "…"` there: of no rows where there is no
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
one kind (`C:/…/Logs/*_Jobs.log`), it says more of that kind: whether one table reads them all,
its first lines, the kinds of its lines. Copy what it gives; do not copy a format of other logs.

| The file | The table |
|---|---|
| CSV, TSV, rows of JSON (`.jsonl`, `.ndjson`, `.json`, `.log`) | `table sessions from "*_Jobs.log"`: read as it is |
| a log written as text, the message on the line of the time | `format "{time:datetime} [{level:level}] {message}"` |
| a log that writes its message on the lines under its time | a `format` that reads every [tag] of the line of the time; the lines under go into `message` |
| how grave, said inside the message (`… WebClient: !ERROR! (0x80070005) …`, `!WARNING!`) | `level "!ERROR!" Error, "!WARNING!" Warn` under the table: the column `level`, the gravest found, else Info; `overview` counts by it. The code after the mark, a column: `find message "! ({code:hex})"`, of every level (`"!ERROR! ({code:hex})"` is of Error only, SR299); compared as a number, `code = 0x80070005`, `code in (0x80070005, 0x80070002)`, `code != 0` |
| a time without its day, the day in the file's name | `day fileDate()` and `{time:time}` |
| a time written its own way (`09/11/2026 09:16:23:842`, `Dec 13 10:00:00`) | `{time:datetime MM/dd/yyyy HH:mm:ss:fff}`, `{time:datetime MMM d HH:mm:ss}`: how it is written, after `datetime` |
| a day written its own way, on a line or in a file's name (`20261205`, `05.12.2026`) | `{day:date yyyyMMdd}`, `{day:date dd.MM.yyyy}`: how it is written, after `date`; in a `filename` too |
| written KEY=value (`ts=… level=info event=job.accepted job=J1`) | `format "ts={time:datetime} level={level:level} event={event} {message}"`: the keys every line begins with (the draft writes it). A key of some lines is a column by `find message "reprint_of={original}"`: `soro_inspectFile` lists every key with how many lines hold it |
| a mark after the time, a level without brackets (`2026-09-11 09:32:15, Info   DISM …`) | `format "{time:datetime}, {level:level} {message}"` |
| written in columns, one of them blank on some lines (Windows' setup and servicing logs: `…, Info                  CBS    text`, `…, Info                         text`) | `format "{time:datetime}, {level:level 21} {writer:6} {message}"`: a column of a width, empty where it is blanks |
| parts with marks between (`[37608:26292:1213/145234.444:WARNING:file.cc(748)] …`, a browser's) | `format "[{pid}:{tid}:{time:datetime MMdd/HHmmss.fff}:{level}:{writer}] {message}"`: a column runs to what is written after it |
| brackets after brackets, as many as the line has (`[time][writer][pid:tid][function][0x0][{guid}][type:9]`, an updater's) | `format "[{time:datetime MM/dd/yy HH:mm:ss.fff}][{writer}][{thread}][{func}]{message}"` for those every line writes; the rest by their place in `message`, `col result = bracket(message, 1)`, `col kind = bracket(message, 3)` (empty where a line has fewer) |
| a file a run, its name saying what ran, when and its process (`StandaloneUpdate_2026-12-19_055028_53912-45644.log`) | `filename "{kind}_{fileTime:datetime yyyy-MM-dd_HHmmss}_{pid:int}-{tid:int}.log"` (the draft writes it): a column each on every row of the file; `overview` says the time between files apart from the silences |
| many files of a folder written alike, a few otherwise | `from "*.txt" except "cef_log*", "gameoverlay_*"` with the one `format`; `col file = stem()` |
| no time, a level first (`3 info using npm`) | `format "{num:int} {level:level} {message}"`: rows in the order written; nothing is asked of them by time |
| sections of many lines, the time inside (`>>>  [title]` … `<<<  [Exit status: …]`, Windows' setupapi) | `start ">>>  [{title}]"`, a `find "…{time:datetime yyyy/MM/dd HH:mm:ss.fff}"` for each thing a line inside holds, `end "<<<  [Exit status"`: a section a row, its lines in `message`. `message has "x"` is of any line of the section; two things on one line, `message line has all ("a", "b")`. A section that ends well may hold errors: `matchCount(message, "^!!!")`; those lines as rows, `table errorLines from section lines "^!!!"` (its `time` and every column but `message` are the section's: the line has no time of its own), and what each stands under, `col hardwareId = above("Hardware Id\s*=\s*(\S+)")`: the nearest line above it in its section that the pattern finds, what its group holds (no group: what the pattern found) |
| columns at fixed places | `widths 8, 12, 20` (`soro_inspectFile` gives them) |
| the Windows event log (`.evtx`) | `from "System.evtx"`: a table of its events (below) |
| a line no format says | `pattern "REGEX"`, its named groups the columns |

```
folder "%LOCALAPPDATA%/Acme/Logs"
table designer from "*_Designer*.log"
  day fileDate()
  format "{time:time} => [{level:level}] [{writer}] [{thread}] {message}"
table agent from "internal/Agent*.log"
  format "{time:datetime} => [{level:level}] [{writer}] [{tag2}] [{version}] [{tag4}]? [{tag5}]? [{tag6}]? {message}"
table auth from "internal/Auth.log"
  rest body
  format "{time:datetime} => [{level:level}] [{writer}] {message}"
table sessions from "*_Jobs.log"
```

How a `format` reads a line is in `write:logs` 3.2 (`{NAME:TYPE}`, a tag some lines write `[{x}]?`,
`{_}`, a column of a width, the zone after a time, the lines under a row and `rest`, `lines`, `day`).

**The lines under a row** (a stack trace, a message under its time):
- Ask `message has "Exception"`, group by `shape(firstLine(message))`, by `exception(message)`, by `version`.
- A cell shows 500 characters of them and says `… cut at 500 characters, rest 3fa9c21b77e0` there (the
  number tells what was left out: two such cells are equal, one group, only when the rows are). **A search is of the whole
  row all the same**: `message has "…"`, `ends`, `match(message, …)`, `exception(message)`, `firstLine(message)`,
  `len`, `right`, and `left` and `mid` past the 500, read such a row from its file. Search the column itself: a text made of it
  (`lower(message) has …`, a column `shape(message)`) is of the 500 characters, and says `(Not looked
  through: …)`. `has` takes large and small letters alike anyway.

**What the findings say of a format**:

| Finding | What to do |
|---|---|
| SR256: the format reads no line | hold the line it gives against the format |
| SR259: a line under a row begins with a time | most likely a row the format did not read (a tag more, no `=>`): `TABLE at "FILE:LINE"`, and widen the format. Lines another program wrote into the rows: a table of them, `from TABLE lines "PATTERN"` with their `format` |
| SR239: a column no line fills | a `[{x}]?` that is not in these lines: take it out |
| SR236: a level `level` makes nothing of | a line read a column off: look at that line against the format |
| SR223: a text log named straight in `from` | it is no rows of JSON: give it a `format` |

**Secrets**: `soro_inspectFile` says, by kind and line, what looks like a token or a password, never
the value. Write `mask secrets` under `book`, and tell the user. The rows that
hold one are found by `secret(TEXT)` (`write:logs` 3.7), not by the line a finding named, which
moves as the file is written on.

**Rows of JSON that are no log** (a history of prompts, an export of an app): a table as any other.
- A time kept as a number (13 digits, or 10): `col timestamp : datetime unixms` (`unix` for seconds, `unixus` for microseconds, 16),
  as `soro_inspectFile` says. It counts from UTC: `zone local` under `book` (or `zone +09:00`) tells
  the times by that clock. Never `1970-01-01 09:00:00 + timestamp * 1ms`: the hours of one machine.
- Columns of one name but for a number (`pastedContents__1_id` … `__20_content`, the items of a
  list): the start hides them, `hide pastedContents__*`. A formula reads them all the same.

**The Windows event log** is read as it is saved (`.evtx`: Event Viewer's *Save All Events As*, or
`wevtutil epl System System.evtx`; the files of `C:\Windows\System32\winevt\Logs` are held by Windows):
`table sys from "System.evtx"`, an event a row, named by its number (`System.evtx:26240`), on any machine;
several logs, System and Application, one table of the columns of them all, `table ev from "*.evtx"`.
`TimeCreated` is UTC, as the log keeps it: `zone +09:00` under `book` tells it by the clock of the machine
that wrote it (the nights it slept are not its afternoons).
Its columns are those Get-WinEvent names (`TimeCreated`, `Id`, `Level` as `level()` writes it,
`ProviderName`, `MachineName`, `ProcessId`, …), then what each event holds by its name: `param1`, … of
the classic ones, the names of `<Data Name="…">` (`TargetUserName`), `Data1`, `Data2`, … of those
without. The message Event Viewer shows is not there (it is put together of the programs installed where
it is read): its values are, `where Id = 1074` and `param1`, `param3`. `soro_inspectFile` on the log
lists the kinds of event (ProviderName, Id) with the columns each fills; `TABLE at "System.evtx:26240"`
is one event, every value it holds. (A CSV that Event Viewer or Export-Csv wrote is read as any CSV:
times written as `12/17/2026 9:05:00 AM` say how, `col time from "Date and Time" : datetime "M/d/yyyy
h:mm:ss tt"`; `soro_inspectFile` writes the line.)

### 2. One table of them all, by time

```
table all from designer, agent, auth, sessions
  zone +09:00
  col source = source()
  col time
    of sessions = timeStamp
  col level
    of sessions = level(level)
  col message
    of auth = body ?? message
    of sessions = message
  col writer?
  col version?
  sort time
```

- How the lines are written is in `write:logs` 3.3: `col NAME` with a line `of SOURCE = FORMULA`
  for each source it differs in, `col version?` for a column only some have, `source()` for which.
- Levels: `[{level:level}]` in the text logs, `of sessions = level(level)` for the JSON log. Then `level =
  "Error"` is of every source alike, and `level >= "Warn"` goes by their rank.
- Times: each source's time column must be read as a time (`soro_inspectFile` says `datetime`). One
  read as `text` does not sort with the others: tell the user. Times without a zone beside times
  with one are said (SR228): when they are of the same clock, `zone +09:00`.
- A column of one source, in a question or a formula: `sessions.jobId` (empty on rows of the others):
  `all show count() by sessions.jobId`.
- A row `rest` puts no line under has `body` empty, so `body ?? message` is its own line then.

### 3. Questions (`soro_query`), not rows read

| To know | Ask |
|---|---|
| all of the below at once, to begin with | `all overview` |
| what there is, the commonest first | `all show count() by source, form = shape(firstLine(message))` |
| the exceptions, and what the rows that name none say | `all show count() by source, exc = shape(exception(message) ?? firstLine(message))` (`shape` about both: an exception's line names paths and ids too); by the exception alone, whatever it says: `by form = exceptionType(message)` |
| where something is concentrated | `all where level = "Error" by file() top 5` |
| several things of each group | `all show count(), longest = max(took) by source, message sort longest desc top 10` |
| by a formula of a row | `by day = time.date`, `by week = time.week` (the Monday of its week), `by text(time, "yyyy-MM-dd HH")`, `by time.hour`, `by time.weekday` (`"Mon"` to `"Sun"`, in the week's order: `where time.weekday = "Wed"`) |
| the groups that count | `all show n = count() by writer having n > 1000` |
| the rows that say something | `all show time, source, message where message has "timeout"` |
| first, last and how many, of some rows | `all show earliest = min(time), latest = max(time), n = count() where writer = "Svc"` |
| each writer and version over time | `all show earliest = min(time), latest = max(time), n = count() by source, writer, version` |
| the longest of something worked out | `agent show time, took = timespan(match(message, "Duration:([\d:.]+)")) sort took desc top 3` |
| each writer's longest silence | `all show longest = max(next(time) - time) by writer` |
| the busiest second (minute) of some rows, how many at most in one | `all show n = count() where inventoryFailed by second = floor(time, 1s) sort n desc top 1` (`floor(time, 1min)`); as a value, `max(all where inventoryFailed by second = floor(time, 1s), count())` |
| the version a group was of | `only(version)` (two in one group: said with its rows, SR307); named as the column, `col version = only(version)` |
| what came next after a row | `first(all where message has "timed out" after spot within 2min).time - spot.time` |
| what came before | `last(all where … before spot)`; so long before it, `first(all where … before spot within 1min)`; of another table than the mark's, by the times of the two: `last(designer before resumed)` (not `where time <= resumed.time`) |
| the job before a line, and whether it had ended by then | `col jobBefore = last(jobs before this.time)` under the log, then `jobBefore.ended is empty` (it never ended), `jobBefore.ended < time` (it was over); whether any was running at the line, `count(jobs at this.time) > 0`. One way for one question: not the count in one place and `last(…)` in another |
| a value written on some lines, kept for the lines after it (the version a run was of, written once at its start) | `col runVersion = version ?? last(version before this same file)` under the log: its own, else the last one written before it in its file (`last` of a column passes over its empty cells; `before this`, the lines above of its very time too, which `before this.time` leaves out); then `by runVersion` |
| the row before or after, in the same file | `prev(message by file)`, `next(time by file) - time` (`col file = file()`): without `by`, the rows of all the files go on in time, and the row before the first of a file is another file's (a question says so). Under a `where` (a question's, a pivot's) and on the rows of a subset (`all(failed, …)`) say which rows: the line before in the file, `prev(logs.message by file)`; among those kept, `prev(message where … by file)` |
| what came next after a row, in each file (each writer) apart | a pivot of the rows, `rows file`, `col lastFailure = max(time)`, `col restored = first(all where succeeded after this.lastFailure same file)`: a row each. A mark, `first(all where succeeded after last(failedLines))`, is one row of all the files, any writer's: of the same writer as the mark, say so, `first(all where succeeded after last(failedLines) same file, wc)`. That is the recovery of the last failure alone: where several failed at once, when the latest of their recoveries was, `value restoredAt = max(failedLines by file, first(all where succeeded same file after max(time)).time)`, and that each has one, `check all(failedLines, any(all where succeeded after this same file))` (one that has none is passed over). Each recovery, as rows by a name: of the attempts alone, `table attempts from all` with `where result is not empty` under it, then `subset restored where succeeded and prev(failed by file)` (a success whose attempt before, of the same writer, failed; the first of a writer has none before it, and is not kept) |
| that every file (id) of a kind has some line | `all(all where kind = "Setup" by file, any(where denied))`: of the lines of the kind, the groups by file, some line of each is `denied`. Of a line of another kind in the file, `all(all where kind = "Setup", any(all where denied same file))`. Not so, it says of how many files, `not so of 2 file of 15`, and the first without one. (The number itself held to something: `all(T by file, count(where denied) >= 3)`.) Of the files as rows (the overview says it of names `filename` reads): `pivot sessions from all`, `rows file, kind`, `col deniedCount = count(where denied)`, `all(sessions where kind = "Setup", deniedCount > 0)` |
| a length of less than a second, in a sentence | `{{ median(delay) }}` says `120ms` (with the book's `spans`, `0.12秒`); as a number of milliseconds, `{{ round(median(delay) / 1ms) }}` |
| the row of another table that goes with this one, kept in a column | `col origRow = first(agent where headLine starts this.body around this.timestamp within 1s)`, then `col origPlace = origRow.at`, `col delay = timestamp - origRow.time`: a column holds the row (shown by its key, or its place), and its columns are read from it. Not `first(…)` written again for each column read |
| whether another source wrote something at about the same time, before or after | `col wasCanceled = any(update where message has "canceled" around this.time within 100ms)` (`this.time` is this row's; not `after … or … before …` written twice) |
| the row of this row's id, on another line (the name an id goes by, written where it was installed) | `col app = first(edge where func = "Installing" same appId).displayName` (`same`: of the rows that hold in appId what this row holds; of this table or another) |
| the row of a pivot that goes with one row (when the version a failure ran under first ran) | `byVersion[atFailure.version].earliest`, the row named once, `mark atFailure = first(jobs at failed.time)`: a pivot's row by its key, read from that row. Not `first(jobs where version = first(…).version)` within a sentence |
| one name of an id, in a sentence of a page | `{{ first(appNames where app = "3901910").exe }}`: quoted, not typed beside the id |
| a name by the words a text holds, which the log writes nowhere (a product, a topic) | a table of words and names, a row each, then `col topic = first(topics where this.input has term).topic ?? "other"` (`write` 4): the rows are tried in the order written, the first that fits says the name |
| a name for each of two or three values | `col app = if(message has "56EB18F8", "Edge", message has "F3017226", "WebView2", "?")`: a condition and its value each, the last what is left (not an `if` within an `if`) |
| the rows about a moment | `all around first(failedLines) within 30s`: a row, by a formula, its name or its place (`"Agent0.log:37245"`), or a time (`2026-11-12 14:53:22`); so many rows, `around first(failedLines) within 3 rows`, and about each row of a condition (those a claim is not so of), `all around (failed where not (…)) within 3 rows same file` |
| the rows between two rows | `agent show time, message after restart before startFailed` (marks; neither row among them, nor what was written in their very seconds), `agent after "Agent0.log:37245" before startFailed`; from the one to the other, both of it, `agent during restart to startFailed` (to a row of a pair, until it was over; until it began, `to last(active).began`); so long after one, `agent after restart within 2min` |
| the rows while something ran | `all where level >= "Warn" during outage` (a row of a pair) |
| what was running at a time (the job, the run a line was written in) | `jobs at 2026-11-12 14:53:22`, `active at outage.since`: the rows of a pair or a pivot that time is in; in a column, `col job = first(jobs at this.time).jobId` |
| the rows where a column changes (a version, a state) | `agent show time, writer, version, at where changed(version by writer)` (held to the last row that has a value: rows that leave version empty are passed over, and are no change; the first row of each writer is none); how many times it changed, `count(agent where changed(version by writer))` (not `count(byVersion) - 1`; without `by`, two writers that each say their own version, one after the other, change it at every turn) |
| how many times something happened, its rows close in time as one (8 rows of failure within a minute: once), when each was, how long, what followed | a pair of them, `pair episodes from failed` with `run began to ended gap 10min`, and `count(episodes)`, `episodes show began, ended, ended.at`, `col n = count()` (its row is the rows of the run: `count(where …)`, `countDistinct(file)`), `col recovery = first(succeeded after this)`, `col wait = recovery.time - began`. Of each file apart, `by file` under it, and then `same file` of what is asked of other rows, `first(succeeded after this same file)`: the time says when, for the rows of every file, `same` whose (SR318). The length is yours to say (`value pause = 10min`, `gap pause`, quoted in the page); `gap usual` is of what writes all the while, and of fewer than 20 rows tells nothing (SR316). In a question, `failed show earliest = min(time), latest = max(time), n = count() by runs(time gap 10min)` |
| where each group begins, in a pivot | `col place = first(at)`, `col earliest = min(time)` (`min(at)` is refused: a place is a text, `…:1000` before `…:991`) |
| the lines each came up at, and went quiet after | `all show time, source, message, at where runStart(time gap usual by source)`, `… where runEnd(time gap usual by source)` |
| what each writes as it comes up (a line of its version, of its process id: the line that says a start, 5) | `all show count() where runStart(time gap usual by source) by source, form = shape(firstLine(message))`: a kind written at many of them; then how often it is written at all, `all show count() where message starts "…" by source` (seldom elsewhere: it says a start) |
| a row whole | `all at "Agent.log:69864"` (a place is in quotes, as in a formula); of a long one, its lines written some way, `all at "Agent.log:69864" lines "^!!!"`, a part, `… lines 70000 to 70100`, or the lines of the file about one of them, `… at "Agent.log:70050" context 25` (each with its line, those of its row with a *) |
| how many | `count(all where level = "Error")`, `count(unendedJobs)` |
| on how many days, of how many devices (how many different) | `countDistinct(failed.time.date)`, `countDistinct(failed.hardwareId)`; in a question, `all show days = countDistinct(time.date) by file` |
| the one value all of them have, "all on the same day" | `only(failed.hardwareId)`, `only(failed.time.date)` (more than one: said, SR307): the quote is the claim |
| the same in each group, "4 times each" | `{{ only(failed by file, count()) }}`: over the groups, what is asked of each after the comma, no pivot for one sentence (a group of another count: said, SR307); as a claim, `{{ check all(failed by file, count() = 4) }}`; not `count(failed) / countDistinct(failed.file)`, which is an average. It is of the whole table, on whatever row it stands: no `this` in it (of each of the episodes, a pivot whose first key is the episode, `rows episode = first(episodes at this.time).began.at, file`). The most of any, `max(failed by file, count())`; how many have more than 2, `count(failed by file having count() > 2)`. |
| that it is so of every day, "it comes every day" | `{{ check all(all by day = time.date every day, any(where denied)) }}` (a day of no line is one of them) |
| the n-th, "it recovered at attempt 5" | `attempt {{ count(attempts before recovery same file) + 1 }}` (`recovery` a mark; the attempts of its file). Where the lines number themselves, that number and no count: `find message "attempt #{attempt:int}"`, `attempt {{ recovery.attempt }}` (`+ 1` where they begin at 0) |
| that each of some rows has another of the same file so soon after it (or before it) | `all(bitsChecks, any(logs where message has "BITS temporary file" after this within 1s same file))` (before it, `before this within 1s`); the very next row, `after this within 1 rows same file`, or one of the next 3, `within 3 rows` (by rows other lines between count; by time they do not); before it or after it, `around this within 3 rows same file` |
| the rows none of several kinds holds (what is left of the Warn rows, sorted into kinds) | `subset warnOrMore where level >= "Warn"`; further in under it the kinds, `subset denied where code = 0x80070005`, `subset dlFailed where …`, each of its rows alone, and after them `others unsorted`; then `{{ check none(unsorted) }}` and, while there are some, `unsorted show time, message, at`: the condition written once |
| the errors known already, each with what it means (a list that grows, of a product read case after case) | rows, not conditions: `table known from "known.csv"` (writer, code, term, meaning; a cell left empty: any), `col meaning = first(known where writer = this.writer and (code is empty or code = this.code) and (term is empty or this.message has term)).meaning` under the log, `subset unknown where level >= "Warn" and meaning is empty`; how many of each, a pivot `rows meaning`. One more is a row (`soro_editRows`); in the common book, every case has it |
| how long something went on, "it went on for about 3 minutes" | `max(dlFailed.time) - min(dlFailed.time)` (not `countDistinct(dlFailed.time.minute)`: how many minutes of the hour it was written in) |
| of every row but the first, with the row before it | `all(updates after first(updates), fromVersion = prev(toVersion))` (not `where prev(toVersion) is not empty`, which reads as rows that left toVersion empty) |

- **Several at once, with commas**: formulas, and last one question of a table, `count(failed),
  max(failed.time), all show time, version where changed(version)`. Questions of tables, a `;` between:
  `all show n = count() by level; jobs top 5`.
- The order of a question: the table, `col` (a formula several parts read, written once), `show`,
  `where`, `by`, `having`, `sort`, `top`. `after ROW`, `before ROW`, `during ROW` and `at MOMENT` are conditions
  of the rows as `where` is, written as an aggregate writes them (`count(agent where … after restart
  before startFailed)`), beside `where` in any order and before `around`, `sort` and `top`: not times
  copied from an answer into `time > … and time < …`. A place goes in quotes, here as in a formula:
  `agent after "Agent0.log:37245"`, `first(agent where … after "Agent0.log:37245")`. Without `sort`: groups by a time (a day, a month, an hour)
  in its order, any others the most rows first; the answer says which. `by`
  takes a column, a formula of a row (`by day = time.date`), or a name `show` gives one (`show day =
  time.date, n = count() by day`). The answer ends with the same as a pivot, to copy into the book;
  `as NAME` at the very end names it (`agent show earliest = min(time) by writer, runs(time gap usual) sort
  earliest as active`).
- **A condition asked again and again is a subset**, under the table: `subset failed where state = "FAILURE"`.
  Of a row, the name is the condition: `count(section where failed and code = …)`, `where not failed`, in a
  pivot of the table `col failedCount = count(where failed)`. Where rows are meant, the name is those rows:
  `count(failed)`, `first(failed).time`, `last(failed).at`, `failed show time, message`, `{{ failed }}`. So the
  first, the last and how many of them are of one condition, written once. It is not shown, and
  stars none: starred in the preview too, `marked subset failed where …`. That it does not hold is `not`: `where not failed`, `message not has "Heartbeat"`, none of
  several `message not has any ("Heartbeat", "timed out")` (not `… = false`). Of another's rows, it says so: `subset succeeded where attempts and message has "hr=0x0"`, the rest of them `attempts where not succeeded`. A condition written out twice, wherever in the
  book (a page, a mark, a check, a column of a pivot), is told (SR283), and where the table has a
  column that is that condition, by the column's name: a copy changed alone is two numbers of
  different rows. A column of true and false kept only to count or keep rows by is a subset too, not a
  `col` shown on every table: `subset afterBits where prev(message by file) has "using BITS"`, `count(chkFailed where afterBits)`.
- Between the brackets of `first(TABLE where …)`, `count(TABLE where …)` and any aggregate, a name
  alone is a column of the row looked at, and **the asking row is `this`** (`write` 4): in a column
  of active, `count(sessions where timeStamp < this.began)`, `count(agent where connectFailed during this)`; in a
  table of its own rows, `first(all where level >= "Error" after this.time within 2min)`. "The same as
  this row's" is `same` (`count(edge where func = "Installing" same appId)`).
  What is gathered comes first, and what it is of: the rows, `count(studio where unreachable)`; a value of
  each, by its column, `max(studio.time where unreachable)`, `countDistinct(studio.time.date where unreachable)`;
  the row whose column is the largest, by the table, `largest(silences where service, length)`; how far
  apart they were, `median(next(studio.time) - studio.time where unreachable)` (`next` goes along the rows counted).
  (What a `pair` or a pivot is made of is its own: the `began` and `ended` of `pair jobs from sessions` are
  columns of jobs, not of sessions, and a pivot's `rows day = time.date` is a column of the pivot.)
- By the day, the week, the month: `by day = time.date`, `by week = time.week`, `by month = time.yearMonth`
  (not `time.month`, which is 1 to 12 of any year). A question grouped by `by` has no row for a day on
  which nothing happened; a pivot has, `rows day = time.date every day` (a row of 0). An incident is read
  by the minute: `rows stretch = floor(time, 5min) every 5min` (or `1min`, `15min`, `1h`), the source
  narrowed with `where` to the hours around it first. From when to when, at the head of a page:
  `from {{ min(section.time).date }} to {{ max(section.time).date }}`.
- A long cell is cut at 120 places in an answer: `left(message, 300)` shows 300 (or the tool's `width`).
- **A part of a message**, a column of it: `find message "Initialising client {product} with senderID"` under the
  table (the words of a `format`, nothing to escape; a column each where it names one, of its kind:
  `find message "result hr={result:hex}"`, a text; as a number, `result > 0x0`; a `?` the line writes is itself, `"Client/{version}?"`, and `\?` after `]`, `)`). In a formula, the value,
  `{}` and no name: `find(message, "result hr={:hex}")`; two parts of one text are the line with a name each
  (`find message "/Win/Patch/{fromVersion}/{toVersion}/"`), not `find(…)` twice with `{_}`. Where the shape needs a pattern, `match(message, "code=(\d+)")`
  (`write` 3.8). Both are empty where they find nothing, without a word (unless on no row at all:
  SR267). Check what was left out: `all where message has "RES Status:" and state is empty`.
- A text with a `"` in it stands between backquotes, as the log writes it, and `\` is a letter like
  any other: `` message starts `Started "` ``, `` message has `path "C:\Program Files"` ``. Not `\"`, not `""`,
  and no text in `'…'`. A path in quotes is read by `find`, and its name at the end with
  `rightOfLast`: `` rightOfLast(find(message, `process "{}"`), "\") `` (`javaw.exe`).
- The order of the rows of a table is the order its `sort` says: `last(section where …)` of a table with
  `sort time` is the latest, and no `sort time` is written in it again.

**Empty cells** (`write` 3.8): an order skips a row whose cell is empty (`ms >= 1000`, lines with no `ms`),
but `!=`, `not has`, `not in` take it: `hr != 0x0` of a column `match` fills on a few lines is nearly every line
(`hr is not empty and hr != 0x0`; told, SR313, until it says which). A key of `same` empty on the row that asks matches only rows without one: told, SR314 (`wc is not empty and any(… same wc)`). Beside `or` and `and` the other side decides where it can.
`and` and `or` side by side: write the parentheses; without them, how it was read is said (SR237).

### 4. Marks, and the rows about them

- The ways to mark are in `write:logs` 3.6: `mark where CONDITION` under a table, and at the margin
  `mark at "FILE:LINE"` and `mark NAME = first(all where …)` (then `NAME.time`, `NAME.at`). A row is
  marked in every table that reads its file (starred in `agent` and in `all`). Copy a place as `at`
  gives it, with its folder (a name found in several folders is not enough: SR235).
- A mark is a star on rows a reader is to look at, the few a finding rests on. The rows a condition
  keeps, named and starred: `marked subset tooMany where message has "response 429"` under
  agent, then `count(tooMany)`, `all(tooMany, …)`, and in a page `{{ tooMany show time, message, at }}` (the columns
  to read: without `show`, every column its table shows). `count(NAME)` is of such rows; of a mark
  that is one row (`first(…)`), its columns, `NAME.time`.

The questions are in `write:logs` 3.6 (`all marked within 30s`, `all marked within 5 rows`, `all around MOMENTS
within 30s`, `… before 10s after 3min`). Beside them:

| To read | Ask |
|---|---|
| the rows of a table a condition keeps, as the moments | `all around (jobs where ended is empty).began within 30s` (what did not end; in brackets) |
| kept in the book | `table nearby from all` with `around unended.began before 10s after 3min` under it (after its `where`); a pivot of that table counts them |
| a source left out, only the errors | `all where source != "ui" marked within 30s`, `all where level >= "Error" around … within 30s` |
| how many of each source about a moment | `all show count() by source around 2026-11-13 10:55:37 before 2s after 5min` |
| a span of time with a condition | `all where message has "Connect" around 2026-11-25 19:01 after 7d` |

`where` and `around` (or `marked`) both say which rows, in either order: `all around crashes within 30s
where level >= "Error"` is the same question. `sort` and `top` are not read there. Of several moments or
marks, the rows of each come under it. By time, not by rows, where a log of many lines a second
stands beside one of a few a day.

### 5. When it ran, and what did not end

**When did it run?** A pair of `run`: a row for each run of the rows of a writer, from its first row to
its last. A run ends where so long passes without a row, `gap 5min`, or `gap usual`: where it is long
against how often its rows are written (what the overview lists as a silence, and a pair's `gap …
over usual` keeps as a row: `write:logs` 3.9). Of what writes all the while it runs, `usual`: a
length guessed cuts other runs. Of failures and other things that happen now and then, a length.

```
pair active from all
  by writer
  run began to ended gap usual
  col n = count()
  col idleBefore = began - prev(ended by writer)
```

- Its ends are rows: `began.at`, `ended.message` (the last line before it went quiet).
- Of one writer: `subset Host where writer = "Acme.Service.Host"` under the table, a pair `from Host`, no `by`.
- **The line something came up at, the last before it went quiet**, as conditions of the rows:
  `runStart(time gap usual by writer)`, `runEnd(…)`, the first and the last row of each run (`gap`, `where`
  and `by` as `runs` takes them). "Each start of the service is within a minute of a start of Designer" is
  `check all(active, any(designer where runStart(time gap usual) before this.began within 1min))`: without
  `runStart` it holds of any line of Designer, and says less than the sentence (where those lines come closer together than the minute, a finding says
  so, SR282, and the claim's sign is `✓?`, not ✓, until it is said of the start). The inner part of a
  long claim may be a column of the pair, `col justStarted = any(designer where …)`, and the claim
  `all(active, justStarted)`. **Where more than one claim is of the starts, they have a name**, and no
  claim can leave `runStart` out: `subset designerStarts where source in ("designer", "tray") and
  runStart(time gap usual by source)` under `all`, then `any(designerStarts before
  this.began within window)`, `count(designerStarts)`. `last(designer before
  cameBack)` is no start: its last line before, whatever it is. `runStart` is told over the whole
  table (its own `where` and `by` apart), whatever else the condition around it says.
- **A writer that says when it starts** (a line of its version, of its process id, each time): those
  lines are its starts, and `runStart`, which cuts where it was quiet for long, counts a pause of one
  run as a start and a quick restart as none. A row for each, lasting
  until the next: `pair startups from designer` with `start began = message starts "Designer version:"` and `end
  ended = next`. "It is written each time Designer starts" is then `col unlicensed = count(designer where message has "No
  license" during this)` under it and `check … all(startups, unlicensed > 0)`; the start a line is of,
  `first(startups at this.time)`. Where no line says the start, `runStart`.
- What `rows` names with a formula is a column its `where` reads too: `rows exitCode = match(message,
  "exit code (-?\d+)")` and `where exitCode not in ("0", "1")`, the formula written once.
- A row of it by what it is: `first(active where writer = "…" and idleBefore > 1h).began`; kept by a name,
  `mark cameBack = first(active where …)` (a row of a pair is marked as any row is, and starred there).
- A gap between runs is when nothing was written, which is not when nothing ran: of a writer that
  writes only when something is wrong, the gaps are the hours all was well.

**The silences themselves, as rows** (what `overview` lists, "from Agent0.log:37245 to
Agent.log:69883", kept in the book: `overview` writes these lines for the table it is asked of):

```
pair silences from agent
  by writer
  time time
  gap since to until over usual
  col length = until - since
mark outage = largest(silences where writer = "Acme.Service.Host", length)
```

- `outage.since` is when it fell silent, `outage.until` when it came back, and each is its row: a column of the
  last line before the silence is `outage.since.at`, `outage.since.message`; of the line that ended it, `outage.until.at`,
  `outage.until.version`. Say which end, always (`outage.at`, `outage.time` are the line before, and say neither).
- It is a row of a pair, and stands for the silence: `count(agent where connectWaiting during outage)`,
  `none(agent where message has "Heartbeat" during outage)` (the two lines at its ends are not in it:
  the silence is between them), `all around outage.until within 30s`. `before outage` is up to the line
  before it, that line too; **`after outage` is after the silence was over**, from the line that ended
  it on. What came after it fell silent, the silence itself among it, is by the time: `after outage.since`.
- **The silence a row ends** (how long its writer had been quiet before it): `first(silences where until = failed)`,
  an end held against a row as that row (empty: its writer wrote just before it); one a row begins,
  `where since = …`; whoever was silent over it, `silences at failed`. Where its writer had written other lines
  since it woke, the last silence before it: `last(silences where writer = failed.writer before failed)`.
  `largest(silences …)` is the longest of all, of any time: not the one before a row.
- **A writer in bursts** (`overview`: `bursts 12h apart`) is silent between them as a rule: `col typical =
  median(length same writer)` under the pair, and what is no rhythm is `silences where length > typical * 2`.
- **Do not name such a row by a version or a time typed** (`last(agent where version = "25.10.19.0")`):
  when the log has grown and another version came, that is another row.

**What began and did not end** (a job, a request): a `pair`, as `soro_inspectFile` writes it.

```
pair jobs from sessions
  by jobId
  time timeStamp
  start began = startedBy is not empty
  end ended = elapsedSeconds is not empty
  col took = ended - began
```

- Not ended: `jobs where ended is empty`. The name of an end is its row, as of a silence: where a job
  ended is `ended.at`, what that line said `ended.message` (no column added for them). The rest is in
  "Logs: lines that took long", 2.
- **One thing that begins several at once** (a launch writes a line for each process it starts, each
  with its id, and a line as each ends): `by` that id (`col PID = match(message, "PID (\d+)")`, `by PID`),
  a row for each process, and each end's own line is `ended.exitCode`. Without `by`, the first end closes
  the row and the others are "alone" (SR262 then names the column). Which of them is the program
  itself is a condition of its start, `subset mainProcess where began.message has ".exe" and began.message not
  has "--attach"` under the pair.
- **The lines of one of them, by its key**: `same`, in a column of the pair (or wherever a row of it
  asks): `col app = first(sessions where program is not empty same jobId).program`,
  `count(jobs where ended is empty and any(sessions where program has "hangprobe" same jobId))`.
  Those are the job's own lines, whenever written. `during this` (below) is by the time: every
  line written meanwhile, another job's too, and of one that did not end, up to the next.
- **What was written while one ran: `during ROW`**, a row of the pair (or of a table made from it).
  `last(ui where message has "GetWindows" during unfinishedB)`, `count(all where level >= "Error" during
  first(jobs where ended is empty))`; in a column of the pair, of each of its rows: `col errors =
  count(all where level >= "Error" during this)` (`this`: the row of the pair the column is of). From its start to its end; of one that did not end,
  until the next of its `by` begins (where its `by` begins nothing more, a job by its id: the next of the pair), and of the last, to the end of the log. A length of time
  (`within 4min`) is a guess, and `before` a row not found finds nothing.
  A row of a pivot too: from the first of the rows it is made of to the last, both among them.
  `during` takes one row. "Never while any of them ran" is a column of each added up, however many times
  it ran: under active (above), `col connectFailures = count(agent where connectFailed during this)`, and `check
  sum(active.connectFailures) = 0`. (A service that writes no end is a pair of `run`, not of `start`: a row that
  never ended lasts only until the next of its `by` begins.)
- **Which of them a time is in: `at MOMENT`**, the other way round: the rows of a pair or a pivot that
  were going on at a time (a row written then would be `during` them). The job each line of a log
  was written in, as a column of the log: `col job = first(jobs at this.time).jobId`, of its own writer
  `first(jobs where writer = this.writer at this.time)`; the run a silence began in, `first(active at outage.since)`; none
  was running: empty, and `none(jobs at this.time)`. Where two can be going on at once (a pair
  `by` a job's id), `first` is the one of them begun earliest and `last` the one begun latest: say
  which you mean, by `where` (its own writer, as above) or by which of the two. A time, a row (by its time), or its place, `active at "Agent.log:120"` (a place is the line written there, whatever table is asked; a row of a pivot is no one moment: a column of it, `byDay[d].latest`). Not a column
  of the row held against the time (`began <= T and ended >= T` leaves out one that did not end), and not
  the row's number.
- **The rows counted are placed by their time**: a row of a pair by when it began (its `began`). So
  `last(jobs before this.time)` is the last job begun before it, over or still running; the last one
  over by then is `last(jobs where ended < this.time)`. (After `before`, `after`, `during`, the row a
  time is said by is its whole span, as above.)
- **`during ROW to next` does not tell whether a line was written while the row ran or after it
  ended**: it is the two together, from its start until the next begins. Where that matters (a
  failure "of a job that did not end"), write the two apart: `col failureDuring = first(designer where message
  has "JobCompleted timed out" during this).time` and `col failureAfter = first(… after this to
  next).time`. **`after ROW to next`** is from when it was over until the next of its `by` begins (of
  one that did not end there is no such time: it lasts until then). The next of a `by` that begins
  once, a job by its id, is the next row of the pair: the next job. A timeout written thirty
  seconds after a job's last line is of that job, and is not one written while it ran (not `after
  this.began within 1min`).
- `after`, `before`, `during` and `at` are in `write:logs` 3.11. What goes wrong with them: `after
  this.began before this.ended` leaves out the rows written at `began` and at `ended` (`during this` has both);
  `after ROW`, of a row of a pair or a pivot, is after its *last* line (after it began: `after
  ROW.began`), so "after the service stopped" is `none(agent where … after first(active at stopped))`,
  the run the line `stopped` is in, with no counting of how many lines the stopping wrote; one that did
  not end lasts until the next of its `by` begins; with none after it (the last of `end ended = next`), it has
  no end, and `after` it is a mistake: what was written since it began is `during ROW`. An
  `or` beside them is written in brackets, `where (A or B) after spot`. `after ROW` of a line of a log is
  after that line: of its very time, the lines below it in its file (other files': SR289), so
  `before this within 1s` is just before; `after ROW.time`, after its time in every file.
- **The start of the burst a line is in** (the first of the disconnections before a failure, not the
  last): the rows of the kind by a name, and the last start of a run among them before it, `subset disconnects
  where drops or connectFailed`, `mark burstStart = last(disconnects where runStart(time gap usual) before
  firstFailure)` (no window guessed; `runStart` over the subset's own rows).
- Say what begins and ends by a column only those rows fill (`soro_inspectFile` says which), a
  state or an event's name: the words of a message are of the language of the machine.
- Then look at every source about each: `all around unended.began before 10s after 3min`. **And the
  other way**: every timeout or exception that names the event, `all where message has
  "JobCompleted timed out"`, with what each was of.

**Each version and writer over time** (step 4 of "In short"): a service stopped is where one
version's last row is and the next's first is not; an update is where a version gives way to another.
The rows where it does, not found by the words of a message ("Started"):

```
table agent from "internal/Agent*.log"
  …
mark updated = first(agent where changed(version by writer) after outage.since)
```

**A day nothing happened** is no row of a question grouped `by`. A pivot has it, with 0:

```
pivot byDay from all
  rows day
  across source
  cell count()
  col heartbeats = count(where message has "Heartbeat") of agent
```

- Spread across the sources (`across source`), each column is empty outside its own first and last day:
  a log written in turn begins where its oldest file begins, and a 0 before that is "no row left",
  not "nothing happened".
- A `col` of one log among several: `… of agent` at its end leaves it empty before that log's first
  day and after its last, as `across source` does of its columns.
- The columns of `across` are named by its values; a value of a long text (a whole message) names
  them by a formula, as `rows` does: `across kind = if(old, "old driver", "new driver")`. The legend
  of a chart of it says the same.

### 6. Leave a book that answers, not the rows

The table of every line is what the others are made from, not what the user reads. Before you
reply, write what you found into the book, in this order (tabs stand as written):

````
about
  The logs of the agent, read for the case of 2026-11-05.

page findings
  Logs to {{ text(max(all.time), "yyyy-MM-dd HH:mm") }}: PAT sent {{ count(all where connection = "PAT" and day = 2026-11-05 and method is not empty) }}
  requests on 2026-11-05; {{ count(all where connection = "PAT" and state = 401) }} came back 401.

  {{ all show time, file, message around unended.began within 30s }}

  Errors by day (nearly all on one):

  {{ errorsByDay }}

pivot topByDay from all
  where (state ?? 0) >= 400
  rows day, connection
  col n = count()
  sort n desc
  top 30

pivot errorsByConnection from all
  where state >= 400
  rows connection
  across state
  cell count()

pivot byDay from all
  rows day
  col n = count()
  col errors = count(where (state ?? 0) >= 400)

chart errorsByDay from byDay
  kind bar
  y n, errors

table errorRows from all
  where (state ?? 0) >= 400
  show moment, connection, message, file, lineNo
  sort moment

table all from "C:/Logs/**/*.log"
  …
  show moment, connection, message, state, file, lineNo
````

1. A page of the findings, its numbers, times and places all quoted from the book; and what a
   sentence claims that is no number ("no line says it shut down") with its check beside it,
   `{{ check none(agent where message has "Shutdown" after lastHeartbeat within 1min) }}`: ✓, or ✗ and a
   finding when the data come to say otherwise. "Every one" and "not one" are `all` and `none`:
   `{{ check all(active where writer = "Acme.Service.Host", any(all where source in ("designer", "tray")
   before this.began within 1min)) }}` (each start of the service has a row of Designer within the minute
   before it; where it fails, for how many rows and where the first is), `{{ check none(agent
   where message has "Shutdown" after lastHeartbeat) }}`. With `show` at its end it is the number and the
   sign, with what the number is of in quotes after it: `{{ check count(…) = 0 show "rows" }}` → `0 rows ✓`
    (`show "{} rows in all"`: the number at the `{}`; `show` alone: `0 ✓`. The sign comes after the words, so end the sentence with the number, `left over: 0 rows ✓.`. The 0 is not typed beside it).
   Where the sentence itself says "none" ("not one row"), it is `none`: `… holds not one row
   {{ check none(…) }}.` → `… holds not one row ✓.` (the full stop last), and ✗ with the number where it comes not to hold
   (`✓?`: it holds, and a finding says it may say less than the sentence, SR282; `–`: it holds
   whatever the data are, or of logs that are not there. Neither is a ✓: read the finding).
   What a check holds something to ("within 1 minute") is a value of the book, used in the check and
   quoted: `value window = 1min`, `check … <= window`, `within {{ window }} {{ check … }}` (typed, it is SR268).
   "Never again after it": `after MARK`, of a line, begins right after that line, so a mark at the
   first line of a shutdown counts the rest of the shutdown: say it of the run the line is in,
   `after first(active at stopped)` (a row of a pivot of `runs`, or of a pair: after its last line), or
   mark the line where it was over. A `none(…)` that does not hold says how many rows there are,
   where the first is and what it says (SR401: `there are 22 rows, the first at Agent.log:75117
   (Application is shutting down...)`). A heading takes quotes as a sentence does (`## Away for {{ outage.length }}`),
   and a number typed in one is said as in any line.
   **A check claims what its sentence claims**: "it stopped without a line of shutdown" is `none(agent
   where message has "shutting down" during first(active at outage.since))`, not `outage.message has
   "Heartbeat"`, which says what the last row was. The run is said by what it is (`first(active at
   outage.since)`, the one the time the silence began is in), not by its number, `active[1]`, which is counted
   by eye and is another run when the log grows. "All but those of the setup day" claims of the
   others and of the exceptions too: `all(active where ptacFailures != 1, began.date = setupDay)` (each row
   apart from the rule is one of those), not `all(active where began > …, ptacFailures = 1)`, which says
   nothing of where the exceptions are.
   **Rows asked for more than once** have a name, and the condition is written once: `subset drops
   where message has "connection was terminated"` under `agent`, then `{{ count(drops) }}`, `{{ first(drops).at }}`,
   `{{ countDistinct(drops.time.date) }}`, and in a pivot of agent `col dropCount = count(where drops)`. A
   few rows the reader is to look at are starred too, `mark where drops` (not thousands of them).
   A claim that is long, or made twice, is written once as a check
   of the book and said in the page by its name:
   ```
   check all0x0 "every install returned 0x0" none(edge where func = "InstallApp returned" and bracket(message, 1) != 0x0)
   ```
   and in the page, by what the sentence says: it says the claim, `no install failed {{ check all0x0 }}` → `no install failed ✓`;
   it does not, `{{ check all0x0 show label }}` → `every install returned 0x0 ✓`. The name is
   what the page says; the label, what a reader is shown in its place: where the name says it all,
   leave the label out, `check noneUnsorted none(unsorted)`.
   A quote is a question, with all a question takes: rows that say one thing many times over are
   quoted as their count, `{{ found show n = count() by device top 5 }}`, and a few of many as
   `{{ found show time, message top 5 }}`, not as the table whole.
2. Pivots where things concentrate (by day and source, by source and status). `soro_explain` on a
   cell of a pivot says which rows it counts.
   **A chart where the finding is a shape**: when it happened, or where it gathers (all on one day,
   more each week, a gap, every month at the same hour, nearly all of one source). One chart of the
   pivot that shows it (`chart NAME from PIVOT`, `kind bar` or `line`, `y` the counts), quoted in the
   page under the sentence it shows: `{{ errorsByDay }}` on a line of its own. The preview draws it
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
   col took = timespan(match(message, "(\d+ms)$"))      // or: number(match(…)) * 1ms
   mark where took >= 1s

   table slow from app
     where took >= 1000ms
     sort took desc
   ```
   `soro_query` `slow` (with `places: true`) lists them, slowest first, by file and line.
   Percentiles: `percentile(app.took, 95%)`; by endpoint at once: `soro_query` `app show p95 =
   percentile(took, 95%), n = count() by request top 10`, or kept in the book, a pivot with `col p95 =
   percentile(took, 95%)`, `sort p95 desc` and `top 10` under it. How they spread: `chart tookHist from app`
   with `kind hist`, `y took` and `bins 100ms` under it (how many lines took each 100 ms).
2. **Start and end are two lines**: a `pair` is a row for each row that begins, with the time of the
   row that ends it: the next that ends, of the same `by`, before another begins (`soro_inspectFile`
   writes the pair itself for a log whose rows say so by their columns: "Its rows begin and end
   something"). An id joins them (`by request`):
   ```
   table app from "app.log"
     format "{time:datetime} [{level}] {message}"
     col request = match(message, "req=(\w+)")

   pair perRequest from app
     by request
     start began = message has "start"
     end ended = message has "end"
     col took = ended - began
   ```
   - `began` and `ended` are the times of the two rows (`ended` empty where nothing ended it, and `took`
     empty with it: no `if`). The column of times is the one the `format` reads as `{…:datetime}`;
     of rows of JSON or a CSV file, say it: `time timeStamp` under the pair.
   - `perRequest where ended is empty`: what started and never ended (a hang), each with its line (`at`).
   - `perRequest sort took desc top 10`: the slowest. An id used again (a service that starts and stops
     many times) is a row each time; what begins again before it ended is a row not ended.
   - It shows `by`, the two times and its `col`s; the other columns of the row that begins are there
     (`show began, took, message`, `show *`, `where writer = "Svc"`). `where`, `sort`, `top`, `check`, `warn`,
     `mark` under it as under a table. Without `by`: one thing at a time, the next row that ends.
   - An end with nothing begun before it (the file begins in the middle) is in no row: SR262 counts them, and names the column that pairs them where one does (`by PID`).
   - what came next after each of them: `col following = first(all where level >= "Error" after this.began).at`; the
     rows about them, of any table: `all around perRequest.began within 30s`. Not their times typed. In a
     page the same, quoted: `{{ all show time, file, message around unended.began within 30s }}`.

   **No id on the lines** (a request line, then its answer line on the same thread): the same, by the
   thread; the answer is the first `RES` after the request:
   ```
   col kind = match(message, "^(REQ|RES)")
   col took = if(kind = "REQ", next(time where kind = "RES" by thread) - time, empty)
   ```
   (`time` must be a time with its day, to subtract: see above for a day in the file name. A `REQ`
   with an empty `took`: no answer came.) Then `soro_query` `app show longest = max(took) where
   kind = "REQ" by message top 10`.
3. **A silence**: the line after which nothing happened for long (of the same thread):
   `col toNext = next(time by thread) - time`, then `max(app.toNext)` or a table sorted by it.
   (`prev` the same way: the time since the line before. At the ends it is empty, not 0: `max`, `min`,
   `median` pass it over; `avg(app.toNext where toNext is not empty)`: within the brackets, a name alone is a column of the rows gone over, `countDistinct(all.time.date where statsLimited)`.)
   **How often** something comes (a heartbeat, a retry): the same column of its rows alone, then the
   median, `median(app.toNext where message has "Heartbeat")`: of the rows of that kind,
   `col toNext = next(time where message has "Heartbeat") - time`. In a sentence of a page it needs no
   column: `about every {{ app show median(next(time) - time) where message has "Heartbeat" }}` ("every", from one to the next: not "… between", which leaves the days themselves out; in a question,
   `next` is of the rows its `where` keeps; one thing shown alone is the value, in the sentence).

**In a table of several logs**, a column of one source: its name after the source's, `sessions.jobId`, is
the row's when the row is of that source, else empty, in a question and in a formula alike:
`all show count() by sessions.jobId`, `where sessions.elapsedSeconds >= 60`. To keep one as a
column: `col took = empty` with `of web = elapsed_ms * 1ms` under it; then `where took >= 1s` and
`mark where took >= 1s` take that source's rows alone, and `percentile(all.took, 95%)` is of it alone.
Per source at once: a pivot with `rows source` and `col p95 = percentile(took, 95%)` (`source` is `source()`).

## Logs: what went wrong for others

Why the rules above are there. Each of these happened to a session that used Soro on real logs.

- **The levels were trusted.** An agent's log wrote 26,880 `Connect timed out` at INFO, and 11 lines
  at Error: `level = "Error"` would have hidden that its service was down for six days.
- **The lines under a row were left out with `lines`.** Every row of a whole agent's log came out
  INFO with nothing said, and nearly a wrong conclusion with it.
- **The errors of several sources were summed up together.** 195 of Designer's hid an Auth
  `SignIn timed out` and a Tray error that a session before had found.
- **Only the timeout beside the unfinished job was looked at.** A job that ended had its end not
  come through either, on another day: asking every `JobCompleted timed out` found it.
- **Two weeks of `Connect timed out` were taken for one outage.** A day of the next version,
  running fine, stood between: seen only by version and writer over time.
- **"The first error after" was an hour later**, and the sentence beside it said "just after":
  `within 2min`.
- **A share was written by hand** beside counts that were quoted: "93%". It was 74%.
- **A row was found by eye and named by its line**, and a time typed: when the data changed, the
  page did not. `mark NAME = first(…)`, then `{{ NAME.time }}`, `{{ B.time - A.time }}`.
- **A day was written by hand for "from the day after"**: `time >= 2026-09-12 00:00:00`. By the row
  it is after, it holds when the data grows: `time.date > firstFailure.time.date`; and "the largest", by
  `largest(TABLE where …, COLUMN)`, not by the day it happened to be on.
- **A section that ended well held the errors**: `state = "FAILURE"` alone missed a device that did not
  start, four times. `level "^!!!" Error, …` for the section, and the lines themselves as a table
  (`table errorLines from section lines "^!!!"`), counted by `shape`; what each stands under, `above("…")`.
- **A space that was no space**: a no-break space (U+00A0) looks like one. A space in the book finds
  any kind, and `soro_inspectFile` says which lines hold one. Before a tool is called wrong, hold the
  line against what was written (`TABLE at "FILE:LINE"`).
- **What a line stood under was found by eye**, twelve lines up (`context 12`), and the device typed:
  `col hardwareId = above("Hardware Id\s*=\s*(\S+)")` gives it for every such line at once.
- **A count was typed for want of the function**: "on 2 days" where `countDistinct(T.time.date)`
  says it, and "5 times" beside counts that were quoted. (SR268 says one now.)
- **A length of time was taken by eye**: "21 seconds later" in a page was 46 seconds, the difference to
  another row. `{{ B.time - A.time }}` of two marks; "every 40 seconds", `{{ agent show
  median(next(time) - time) where connectFailed }}`. (SR268 says one now.)
- **A column was empty in all of one file**, and no one saw: a formula that read the other files
  did not read that one (25 failures of 55 were not counted). SR266 says such a column now; SR265
  a file whose long rows cannot be read again. Read both before a count is believed.
- **A start and an end were matched by the words of the message**: `開始されました` on one machine,
  `started` on another. The column only those rows fill is the same in any language.
- **A 0 of a day before the log's first line** was read as "nothing happened": it was "no row left".
- **A gap between a writer's runs was named "stopped for"**, of a writer that writes only when it
  cannot connect: for a day and nine hours it was connected, with nothing to say.
- **Updates were counted by the line announcing one**, and said 8: the version changed 9 times, the
  first one's line in a removed log. By the state: `count(logs where changed(version by writer))`. Where
  the two differ, look what that row is: `first(versionChanges)`.


## Measurements: a line through them, and what it gives

A lab report (a pendulum, a calibration line): numbers with units, a straight line through them, a
result with its error, and what does not fit said.

1. `soro_inspectFile` each file. A heading with a unit, `length(cm)`, is named in the book with its unit:
   `col length from "length(cm)" : cm` (the draft writes these lines). Give every column its unit, seconds
   too (`: s`): what is calculated of them then has its unit (`period ^ 2` is in s², a slope in s²/m). Into
   another unit of its kind with `in`: `col L = length in m`. A value of seconds to set beside such a
   column (a tolerance), `value tolerance = 0.5s in s`: a number of seconds, shown `0.5 s` as the column's are
   (`0.5s` alone is a length of time, shown `0:00:00.500` and `500ms`; it compares the same).
2. What is measured several times on one row: `avg(trial1, trial2, trial3)`, which leaves out what is
   empty (a measurement not made); `countNumbers(trial1, trial2, trial3)` says how many there were. Say in the
   report what was missing.
3. A measurement that is wrong (counted 9 for 10; `soro_inspectFile` says a value far from the others
   of its row, and the lines of empty cells): ask the user, then leave it out with why, under its
   table: `exclude trial2 where length = 70cm "1.61 s shorter than the other 2: miscounted"`. The cell reads as
   empty in every calculation (an average of the row or of the column leaves it out), is shown
   struck through with its value, and the reason is said (SR273). `scenario nothingExcluded` with
   `exclude none` under it lays out what the result would be with it, and the page can quote that
   (`{{ g in nothingExcluded }}`). Do not change the CSV file, and do not write a switch value for it.
4. `fit NAME from TABLE` with `y` and `x` (section 6.1, the part `write:measure`): `.slope`, `.intercept`, `.r`, their
   errors, `.at(x)`, `.xAt(y)`. Not sums written by hand. A result of the slope as a `value` with
   its error (`value g = 4 * pi() ^ 2 / trend.slope`, `value gError = g * trend.slopeError / trend.slope`),
   and a `check` of what must hold (`check trend.r > 0.999`).
5. Read off a line beyond its points, the number comes with SR309: say in the report that it is
   extrapolated, or ask for a measurement further out.
6. A `kind scatter` with `fit NAME` under it, `xlabel` and `ylabel` with the units, and a `page` that
   quotes the line (`{{ trend }}`), the result (`{{ g ± gError }}`: 9.794 ± 0.035 m/s², its digits from the
   uncertainty) and the chart. Digits of a column or a value: `places T 3` (0.900 s), `sig conc 3` (52.1, 0.0350);
   not `text(…, "0.000")`, which makes a text of it and drops its unit. A table quoted
   is headed as the report wants it, `{{ pendulum show "string length L / m" = text(L, "0.00"), "T² / s²" = T2 }}`.
   What leaving a measurement out changes: a `scenario` with the switch the other way, and in the page
   `{{ g in withOutlier }}`. A number in the page is quoted, not typed (SR268); one
   that is none of the data, `{{ "20 times" }}`.
   Each point with how far it may be off: `error periodError` under the chart, a column for each of `y` in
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
   types (`col amount : 円`, with `unit 円` at the margin: a unit makes sums safe; `soro_inspectFile` says which columns are numbers).
2. Calculated columns (`col diff = actual - budget`), `total` for the columns to add up, and a `check`
   for what must hold (`check sum(actual.amount) = totals.amount`). A check that fails names its rows.
3. A pivot to compare by month or by item (`rows`, `across`, `cell sum(amount)`).
4. Findings name a row and a reason: an empty cell is not zero (write `amount ?? 0` only when the
   user says it is zero); text in a column of numbers is said, not dropped.
5. **Numbers sent in Excel are checked where they are**: do not save the sheet as CSV. `soro_inspectFile`
   on the workbook describes each sheet and writes `from "summary.xlsx/FY2026"` with the `range` that
   leaves a title and a row of totals out. The total Excel wrote is a table of its own, checked
   against the rows: `table totalRow from "summary.xlsx/FY2026"` with `range C9:D9` and `names heading, figure`
   under it, `value sheetTotal = only(totalRow.figure)`, `check sum(items.amount) = sheetTotal`. A check that fails names the row of the sheet
   (`FY2026:14`). Many students' workbooks alike: `from "submitted/*/grades.xlsx/task1"`, `col student = folder(2)`.
   An `#DIV/0!` or a formula no program calculated is no number, and is said. Whether a number
   was calculated or typed: `col typed = formula(subtotal) is empty` and `check not typed` (a number
   typed over a column of formulas is a common slip in a workbook that was handed on).
6. **Two tables that should agree row by row** (invoices and payments, the ledger and the bank, two
   exports of one list): `compare reconciled from invoices with payments on invoiceNo` (section 3.10 of `write`), not a
   `join` and conditions written by hand. It pairs the rows, says of each `same`, `differs` (and in
   which columns) or `only in …`, and is a check that fails with the count of each. Before it:
   - give the columns that are one thing one type in both (`col amount : 円`), or it says it cannot
     compare a number in 円 with a plain number;
   - where one row stands against several (an invoice paid in parts), add them up in a pivot by
     the id (`col paidSum = sum(paid)`) and compare with the pivot: `same amount = paidSum`;
   - what is allowed to differ is said, not ignored: `within 1円` (rounding), `within 3d` (a date
     of posting), `except remarks`.
   Then the rows that do not agree for the page, `{{ reconciled where state != "same" }}`, and their sums
   (`sum(reconciled.amount where state = "only in invoices")`). The sample `samples/reconcile` is such a book.

## An estimate, what-if, and finding values

- Inputs as `value` lines, the model as formulas over them (section 2 of `write`). How `scenario`,
  `test` and `solve` are written, in full: the part `write:whatif`.
- **What-if**: a `scenario` with other values; `soro_readBook` lays the scenarios side by side in
  the table `scenarios`. Do not copy the model to change an input.
- **Guard the formulas**: a `test` with numbers worked out by hand (`given price = 5万円`, `expect grandTotal = 100万円`,
  a line each); with rows (`given items show item, qty` and `- a, 3` under it) it tests the formulas of columns. A failing test
  is reported with how its value came out; `soro_explain` with `in` (the test's name) goes deeper.
- **Find values**: a `solve` block, then `soro_solve` (`write: false` to look first). Do not try
  values by hand. `infeasible` and `unbounded` mean a condition is wrong or missing.

## Putting data right

1. Find the rows: `soro_readBook` findings, or `soro_query` `T where …`.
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
   `{{ failureBreakdown["setupapi.dev", "0x00000103"].n }}`, not counted again), and the rows that show it:
   ````
   page Findings
     ## What happened

     At 09:58:09 a payment waited **{{ max(all.took where source = "db") }}** for a lock
     (`db.csv:3`); the web server answered `504` (`web.jsonl:5`). Of all the requests,
     {{ count(all where took >= 3s) / count(all) in % }} took 3 seconds or more.

     {{ slow where took >= 3s }}

     ## What to do

     - Find what held the lock on `payments` at 09:58:03–09:58:14.
   ````
   `{{ VALUE }}` is a number, `{{ TABLE where … }}` those rows as a table. **No number by hand**, a
   share least of all: `A / B in %`, nor a time or a place of one row: `first(all where …).time`, `.at`, and two such
   times less one another for how long between (`{{ first(b).time - first(a).time }}`; in words, as a
   finding says it, `{{ text(first(b).time - first(a).time, "d日h時間") }}`: 6日20時間). A row a finding
   rests on, named once: `mark lastHeartbeat = all["internal/Agent0.log:37245"]` or `mark startFailed =
   first(all where message has "ListenerPort timed out")` at the margin, then `{{ lastHeartbeat.time }}`
   at `{{ lastHeartbeat.at }}` in the page, and the row starred in the preview: the page and the ★ are of
   one row. A row of a pivot by what it is, not by a number counted: `first(activeStretch where writer =
   "Acme.Service.Host" and idleBefore > 1h).began` (when the service came back). Beside it: the tables
   the findings rest on (`slow`, a pivot by source), `mark` on the rows that matter, a `check` for
   what must hold from now on, and an `about` text at the margin saying in a line what it is.
   **Before the reply, read the page once more**:
   - a number, a share, a time or a place written by hand: quote it (a time, a date and any other number typed are
     findings, SR260 and SR268; "on 2 days" is `{{ countDistinct(T.time.date) }}`);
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
   A page that is always to go out so says it on its line, `page findings attach sources, evidence`.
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
