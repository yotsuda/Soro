# Changelog

Notable changes to Soro are recorded here, newest first. Release notes are taken from this file:
the topmost section is the version being tagged, and the release workflow attaches that section
to the GitHub Release as it is.

## 0.4.1

### Written another way (the earlier way is refused, and told the new one)

- `[pages]` **`show` after a claim with nothing to show, and words after it that begin with a number.** A claim that
  compares nothing at its top (`{{ check count(a) = 2 and count(b) = 0 show "rows" }}`, `not any(…)`) had its `show`
  and the words left out, a ✓ alone: it is refused, and told that what is said of it goes in the sentence. Words that
  begin with a number typed and have no `{}` (`show "15 each"`) stood after the number shown, `3 15 each ✓`: refused,
  and told `show "{} …"`.

### Answers that change, where nothing is said

- `[pages]` **A length of no time at all is said on a page as the other lengths are.** `{{ b.time - a.time }}` of two
  rows of one second stood as `0:00:00` in a sentence, and in a table a page quotes, beside `32秒` and `3日4時間` of
  the same page: it is `0秒` in a book that says `spans "d日h時間m分s秒"`, and `0s` in one that does not. An answer
  to a question is `0:00:00` as before, with `(on a page: 0秒)` after it where the book has such words.
- `[books]` **A time `datetime()` makes of a text is told by the clocks the book says.** Under a table that says
  `written +00:00`, in a book of `zone +09:00`, `datetime("2026-10-14 03:55:00")` was 03:55 and is 12:55, as a cell
  of a column typed `datetime` is (on the rows of a table made from that one too). A text that writes its zone
  (`…Z`, `…+01:00`) was told as written and is moved to the `zone` of the book. `datetime(TEXT, "… zzz")` was told by
  the clock of the machine that calculated the book, and is told by the book's `zone` (none said: as written). With
  `written` and no `zone`, a text that writes another zone is refused (SR228), as a column of such cells is.
- `[pages]` **`show` after `all(…)` is how many rows it holds of.** `{{ check all(quiet, length < 13h) show "{} times" }}`
  gave `0 times ✓` and is `62 times ✓`; where the claim does not hold, the rows it holds of still (`60 times ✗`), and
  how many it does not is in the finding, as it was.
- `[books]` **A pair made of a table that chooses its rows is of the rows it keeps, in the order of time.** Under a
  table that reads a file, with a `where`, a `sort` or a `top`, a pair (and what a pivot runs along its rows) was
  worked out of every row of the file in the file's order: a row the `where` leaves out began or ended a row of the
  pair, where the pair of a subset of the same rows had no such row; and a table whose file is in no order of time,
  sorted by its time, had its pair cut in the order of the file still. Now a row left out begins and ends nothing
  (a row it ended is open, or ended by the next that ends), and the pair goes along the rows by their times, rows of
  one time as the file wrote them, however the table is shown (`sort at desc`, `sort took desc`).

### Pages, claims and findings

- `[pages]` **A sentence that says every one with a name between blanks is told (SR322).** "どのサーバーへの ping も
  失敗した", "どの Error 行も", "どの行の前後 30 分にも" beside a quote were not the word: `どの … も` was one word of
  letters, eight at most. It is sixteen letters, figures and blanks; and the words are not read across what the
  sentence quotes.
- `[pages]` **What a sentence says of the rest, after its claim, is told (SR322).** "Only these
  `{{ count(long) }}` are longer than a day `{{ check count(long) = 2 }}`, the rest are a day apart" had its ✓, which is
  of the two; of the rest nothing was held to the data. `the rest`, `the others`, `everything else`, `ほかは`, `残りは`,
  `以外は` after the last claim of a sentence, with nothing quoted after them, are told, with the claim to write
  (`{{ check all(TABLE where not …, CONDITION) }}`); in a sentence with no claim they are told as "every" is.
- `[books]` `[mcp]` **A number looked for that finds no row, and stands within longer ones, is told (SR331).**
  `message has "exit code -1073"`, meant for the codes that begin so, found no row and said nothing: `has` finds a
  number at an end of what it looks for as a number of its own (`429` is not in `14290ms`), and `-1073` is not
  `-1073741819`. Where such a text finds no row of its table and rows write it within a longer number or name, a book
  says so at the line, and an answer before itself: how many rows, the first of them and what it writes, and what to
  write: `match(message, "exit code -1073") is not empty` for the digits wherever they stand,
  `find(message, "exit code {:int}")` for the number read whole. Nothing is said where the number is found on its own,
  nor where no row writes it.
- `[books]` **`TABLE.at` is told whose `at` is.** `{{ bootDone.at }}` of a subset of one row was "'bootDone' has no
  column 'at'" and the columns there are. Where a row is written is a row's, and the name of a table or a subset is
  all its rows: the words go on with `first(bootDone).at`, `last(bootDone).at`, and `bootDone show at` for each.
- `[books]` **What is refused says what to write, in two more places.** `same file` asked by a row of a pair that has
  no `by` ("unknown name 'file'") says that `file` is a column of the rows the pair is made of, and the line that makes
  it the pair's, `by file`. `days(b - a)`, `hours(…)`, `datediff(…)` say how many days a length of time is:
  `(b - a) / 1d`.

- `[books]` `[mcp]` `[cli]` **`mask secrets` hides a cell its column names a secret.** A table of rows of JSON or of a
  CSV file with a column `password`, `api_key`, `token` or `sessionId` showed its cells as they are, though the book
  said `mask secrets`: the same name and value written in a line of text (`"password": "…"`, `password=…`) were
  hidden, and so were those of a file of one object. A cell under such a name is `‹secret›` whole, wherever it is
  shown: the tables, an answer (`first(users).password`), a column a question or the book makes of it
  (`show p = password`, `col p = password`), the keys of groups (`by sessionId`), what is written out. By the last
  words of the name (`userPassword`, `DB_PASSWORD`, `session_id`; not `passwordChanges`), and by the value as a line
  would have it: of a token or an id, long and with a figure in it. The finding counts them by their column (SR227),
  `secret(password)` says their kind, and `soro_inspectFile` and `soro inspect` say how many such a column holds and
  show none of its values. **An answer that changes**: such cells were shown, and are not; SR227 counts their rows; a
  book that lists its rows by a session's id shows `‹secret›` for each (what is calculated reads the id as it is:
  `count()` by it, `heavy.sessionId != other.sessionId`). To see them, the table is read by a book that masks none.

### Tools and the MCP server

- `[mcp]` `[cli]` **Who holds a file open now is said (Windows).** `soro_inspectFile` and `soro inspect` say, of a folder,
  which programs hold files of it open (`FileSyncHelper (pid 27512, a service)`) and which of the files last written
  they hold; of one file, who holds it. A log its program still holds is not finished: its time (`modified` of
  `each file`) and its last line are the latest so far, not when the program ended. Nothing is opened to find out, and
  nothing is said where none is held.
- `[mcp]` `[cli]` **A list of several rows gives the cells of several lines whole.** `sections show time, hits =
  matchAll(message, "^!!!.*")` showed the first line of each cell and "(+8 lines)"; the lines were given whole of one
  row alone. Where the cells cut so hold forty lines or fewer in all, each is given under the list, by where its row
  is written (`hits, whole, at setupapi.offline.log:45:`); of more, the answer says once how they are had (`top 3`,
  `top 1`).

### Fixed

- `[mcp]` `[cli]` **A question "did not get through: Access to the path is denied"** where another Soro (a second
  server, the editor) had made the same file of a log meanwhile and was reading it: what is kept beside a made file
  was written over while held open there, which Windows refuses. The file the other made is read.
- `[books]` **A `col` written under a subset is told how it is read of those rows.** `col back = …` further in than
  `subset dropped where …` was refused with where the line goes ("`col` is of the table, as far in as 'dropped'"),
  and a reader who meant it of those rows alone wrote a pair in its place. The words go on: a column of every row,
  read of these rows alone by the subset's name (`dropped.back`, `count(dropped where back …)`). The guide says so
  where it says what stands under a subset, and, of a pivot, that its `where` is of the rows before they are grouped
  (to keep groups by what they come to: a table of the pivot, with the `where` under it).
- `[books]` **A time `datetime()` made of a text was not moved by `written`.** `col began = datetime(day + " " + hm,
  "yyyy-MM-dd HHmm")` of the parts of a file's name, under `written +00:00` with `zone local` under `book`, stood
  nine hours before the `modified` beside it, and nothing said so; the time a `filename` reads of the same name was
  moved. A time `datetime()` makes of a text is read as a cell of a column typed `datetime` is: one that writes no
  zone is of the clock the table says its files are `written` by, and each is told by the `zone` of the book.
- `[books]` **`datetime(NUMBER, "unixms")` in a formula kept the clock of before** when `zone` was added under `book`
  or changed, in a book open in the editor (a column typed `datetime unixms` was moved).
- `[pages]` **`show` beside `all(…)` said a nought nobody wrote.** `{{ check all(sessions by kind, count() = 15) show
  "15 本ずつ" }}` came out `0 15 本ずつ ✓`, with no finding: the number shown was the left of the comparison `all(…)` is
  read as, the rows it does not hold of. It is the rows (or groups) it holds of, all of them where the claim holds:
  `show "{} kinds alike"` → `3 kinds alike ✓`. `any(…)` and `none(…)` show how many rows there are, as they did.
- `[mcp]` `[cli]` **A time with a day of one figure after one blank is a time to a draft.** `Sat Jan 2 05:26:24 2027` and
  a syslog's `Jan 2 05:26:24` were read as a time only with a day of two figures or with two blanks before it
  (`Jan  2`): on the first nine days of a month, `soro_inspectFile` and `soro new` left such a log out of the book as
  "a text whose lines begin with no time Soro knows".
- `[books]` **Rows not in the order of a column typed a time are told (SR261).** A table of a database, its rows by
  their id, with `col timeStamp : datetime unixms` and no `time` line, gave `first(…)` and `last(…)` of its rows as the
  earliest and the latest on a page, both of one day where the rows were of two, and a pair of runs of five where they
  were two, one ending before it began; nothing was said. SR261 was told of the column a `time` line names, which
  nobody writes since a pair takes a column typed a time. It is told of that column too, with `sort COLUMN` to write.
- `[books]` **A pair of a sorted table goes by time.** A table of a database sorted by its time, as SR261 says to,
  had the pair made of it cut in the order of the file still, a run that began on the 20th and ended on the 14th,
  and SR261 listed columns nobody wrote, 'times_began_first', to be written in another table. What a pair has its
  table calculate along the rows is calculated of the rows the table keeps, in the order of time (see "Answers that
  change").
- `[books]` `subset late where time >= last(pkgs).earliest` under a table, with `pivot pkgs` made from another subset
  of that table, was refused: "'pkgs' is read while the tables are made, before it is made" (SR215), of a ring there
  was none of. So was a column of the table that reads such a pivot. A table made from another now waits for what the
  columns it names read, when waiting for what all the columns read lets none be made.
- `[mcp]` The first part of the guide to logs (`tasks:logs`) says that a `\` in a text is written once.
- `[books]` The subsets of a table may stand before its columns. `of execution = timeStamp` under `col time`, some
  lines below the last `subset`, was refused as "further in than the subset" (SR110), and the table lost the column
  (SR205): a line was read as under the last subset however many lines of the table stood between them. A line is
  under a subset only where no other line of the table, as far in as the subset or less, stands between them. And a
  `col` beside a subset of a subset, which was taken as a column of the table without a word, is refused as one
  straight under a subset is.
- `[books]` `[mcp]` **A file that may not be opened** (one only an administrator reads, one a program holds for itself).
  A table of the files themselves, `each file` under it, has a row for such a file as for any: it opens none. It was
  refused with the words of an exception ("Access to the path '…' is denied.") and no line, where a file was named
  whole. A table that reads such a file says so at its line (SR223: which files, why, and what to write to go on
  without them), reads the rest, and is tried again whenever the book is asked for; it ended the book the same way.
  **An answer that changes**: a pattern that found such a file read none of the files its folder lists after it, with
  nothing said; they are read now, and the one that is not is said. And `soro_inspectFile`, where it names the files
  of a folder that could not be opened, says the table that counts them.
- `[mcp]` `[cli]` **The answer about a folder under C:\Windows came after minutes.** Who holds its files open (above)
  was asked of every file, and Windows takes a tenth of a second for each file under its own folder, held or not:
  `C:\Windows\INF`, 1,595 files, took 159 seconds, 155 of them that question. It is asked for three seconds, of the
  files last written first and by several at once, and where that does not reach them all the answer says of how many
  it was asked ("asked of the 151 files last written, and none of them is held … the other 1,444 were not asked of").
  The same folder is answered in 16 seconds.
- `[mcp]` `[cli]` **The table a folder's answer gives to count the files it did not read counts those files.** "Not read
  (521): .pnf ×513, .dat ×8" was followed by `table unread from "*.pnf", "**/*.dat"`, which counts 525: four texts of
  the folder end in `.dat` too. The patterns find the files not read and no other: by an ending where every file of
  it is one of them, else by their names, else each by its path; and where no pattern finds some of them alone, the
  answer says how many of them the table finds.
- `[mcp]` `[cli]` **Logs of sections that begin and end alike are one kind to a pattern, as to their folder.**
  `setupapi.*.log`, nine logs one table reads, were "3 kinds, each a table of its own", told apart by whether the
  first lines of each held a line that begins with `!!!` or with `!`; and the book of their folder had the column
  that counts the `!!!` and not the one that counts the `!` (`col weakMarks`, `level … Warn`). The start of the file
  that says the most is said of all.
- `[mcp]` Where VS Code did not open a book that was written, what `code` said of why is said ("`code` ended with 3:
  no window here") also where a program `code` started still holds what it writes its errors to: it was left out
  then ("`code` ended with 3"), the errors being read to an end that had not come a second after `code` ended.
- `[pages]` The number of a section written in bold or in italics, a heading of its own line without a `#`
  (`**4.1. What changed**`, `**4.1.** What changed`), is the number of a section, as `### 4.1.` is: it was a number
  typed (SR268). With its full stop, as a line that begins `4.1. ` has it: `**2.5 s**` is a number.
- `[pages]` And without its full stop, `4.1 What changed` at the start of a line (in bold too), where the page has the
  section it is within (`## 4. …`) above it and the one before it (`4.1`, of `4.2`): `2.5 s was the longest` at the
  start of a line, of a page with no `2.4`, is a number typed as before.
- `[books]` A pair of a table whose times are a column typed with how they are written (`col timestamp : datetime
  unixms`, `col when : datetime "M/d/yyyy h:mm:ss tt"`) goes by that column, as by one typed `: datetime`. It was
  refused ("a pair holds the times of its rows … no column is typed `: datetime`") until `time timestamp` was written
  under it.
- `[mcp]` An `old` of `soro_proposeBook` that is in the book but for how a letter is written, a figure or a blank of
  full width for one of half (`４` for `4`), is told so: the line, and the two letters by their numbers ("`old` has
  `４` (U+FF14) where the book has `4` (U+0034)"). It was "not in the book" and no more.
- `[books]` `[mcp]` What looks like a secret is found after a name it ends too, `DB_PASSWORD=…`, `user_password: …`
  (a word begins after a `_`); and of a value in quotes, the quote that opens it is kept as the one that closes it
  (`"sessionId":"‹secret›"`; it was `"sessionId": ‹secret›"`).
- `[mcp]` `[cli]` Who holds the files of a folder open is asked by the thread that answers, and by threads of its own
  beside it: on a machine at work, where none given to the pool began within the three seconds, nothing was asked,
  and a folder of two files, one of them held, was said to have none held.
- `[books]` A chart of `y *` whose table has no column of numbers because its columns are in error says nothing of
  its own. `col amount = qty * price + qty` was SR302 at its line and, at the chart of a pivot of its sums, "SR233
  'monthly' has no column of numbers for `y *` to draw" as well: what the first leaves, and gone with it.

## 0.4.0

For technical support: a customer's logs, from the zip to the answer
([docs/SUPPORT_LOGS.md](https://github.com/yotsuda/soro/blob/main/docs/SUPPORT_LOGS.md), in Japanese too). The
extension carries the `soro` command, and a zip or a folder right-clicked is a book that reads it. Soro reads Windows
event logs, SQLite and LiteDB databases and logs a program still writes; rows are asked by when they were (`at`,
`during`, `before`, `after`, `around`, runs and silences); the claims of a page carry a sign that says how far each
goes (`✓`, `✓?`, `–`); and the preview shows what every number stands on. This is what some ninety readings of real
logs with Soro, six reviews of its code, two of its grammar and an audit of the guide found.

**A book written for 0.3.0 needs changes.** Many things are written one way now, and the earlier way is refused with
the line to write in its place (the first list below). Some answers change without a word (the second list).

### Written another way (the earlier way is refused, and told the new one)

- `[books]` **The row that asks is `this`.** Between the brackets of an aggregate a name alone is a column of the rows
  it goes over (or a value or a mark of the book); the row the formula stands on is `this`: `count(runs where
  timeStamp < this.began)`, `sum(amount where month <= this.month)`, `count(logs where failed during this)`, `after
  this`. The row that asks that one is `this.this`. A table's name with a column is the table's column, never the row
  that asks. After `after`, `before`, `during`, `around`, `at` and `within`, as the P of `percentile` and the N of
  `last N`, a name is written alone.
- `[books]` **`same K` keeps the rows alike, `by` makes groups.** `count(T same file)` is of the rows with the file of
  the row that asks, and straight after a row, of that row (`first(T where ok after failure same file)`). `by` stays
  with what divides: a question, a pivot, a pair, and what goes along the rows (`prev(x by file)`, `cumsum`, `rank`).
- `[books]` **An aggregate over groups: the table, `by KEYS`, then what is asked of each group.** `max(failed by file,
  count())`, `only(logs by kind, countDistinct(file))`, `all(T by K, CONDITION)`, `count(failed by file having count()
  > 2)`. `having` is to groups what `where` is to rows, in a question too (`T show n = count() by file having n > 10`).
- `[books]` **What an aggregate takes last comes after all that is said of its rows, then a comma**:
  `percentile(took where kind = "x" same writer, 95%)`, `largest(T where …, COLUMN)`, `smallest(…)`. The row of the
  largest is `largest`: `first(T … sort COLUMN)` and `last(…)` are refused. The condition follows the column
  (`min(T.COLUMN where C)`, not `min((T where C).COLUMN)`), and `sort A asc` is `sort A`.
- `[books]` **Whether a cell holds nothing is asked with `is`**: `ended is empty`, `ended is not empty`. `= empty`,
  `!= empty` and `= ""` are refused. `empty` is still the value of no cell (`if(A > 0, A, empty)`, `A ?? 0`).
- `[books]` **A mark by a condition is `mark where CONDITION`** under a table. At the margin, `mark NAME = ROW` names
  a row and stars it, and `mark at "Agent.log:120"` bookmarks a line.
- `[books]` **A list after `has` says which of it**: `message has any ("429", "503")`, `has all (…)`, `not has any
  (…)`; so after `starts`, `ends`, `has word` and `line has`.
- `[books]` **A file is always in quotes, and a name alone is a table of the book**: `table items from "items.csv"`,
  `from "runs/*.csv"`, `from "a.log", "b.log"` (each in quotes of its own), `folder "logs"`. A place is a text too, in
  a question as in a formula: `all at "Agent.log:120"`.
- `[books]` **A text with a quote in it stands between backquotes**, as the log writes it: `` find(message, `process
  "{path}"`) ``. A quote written twice inside quotes is refused.
- `[books]` **A code in hex is compared as a number, never in quotes**: `hr = 0x80070005`, `hr in (0x0, 0x103)`, `hr
  != 0`, however the log writes its zeros. A key stays the text its cell holds.
- `[books]` **A time is read with the zone written after it**: `{time:datetime}` reads `2026-12-02 15:08:30.860
  +09:00`; `{time:zone}` is refused. How a time is written is said after its type wherever one is read: `col when :
  datetime "M/d/yyyy h:mm:ss tt"`, `: date "dd.MM.yyyy"`, `{night:date yyyyMMdd}`, `{time:datetime unixms}`.
- `[books]` **How the whole book is stands under `book`**: `zone`, `times`, `spans`, `weekend`, `holidays`, `colors`,
  `style`, `readonly`, `mask secrets`, beside its `note`. The clock a file is written by is `written +00:00` under its
  table; the clock every time is told by is the book's `zone` alone. A day of the week is written as `.weekday` gives
  it: `weekend Sat, Sun`.
- `[books]` **A unit is said before it is written**: `unit 円` at the margin, and with how many of another it is, `unit
  人月 = 20人日`, `unit knot = 1852m/h`, which `in` turns (`effort in 人日`). The SI's units, the litre and the words of
  time need no line. `col fee : 園` beside `: 円`, and `: integer` or `: string`, were units of those names.
- `[books]` **A word that says something in words takes it in quotes**: `book "Estimate"`, `note "…"` (one under each
  thing), `xlabel "…"`. A value says its type after its formula, as a column does: `value g = 4 * pi() ^ 2 / slope :
  m/s²`. `countn` is `countNumbers`.
- `[books]` **A test, a scenario and a page are asked for by a name and shown by words**: `test plan "the profit as
  planned"`, `scenario good "sales up 20%"`, `page findings "What we found"`. Under a scenario, a test and a solve
  every line begins with its word: `given sales = 1200万円`, `expect profit = 200万円`, `subject to cost <= 450万円`
  (`<` there is refused). A test expects any condition, as a check says one.
- `[books]` **A check has a name**: `check NAME EXPRESSION`, said in a page by it, `{{ check NAME }}`, and with the
  check's label as the sentence, `{{ check NAME show label }}`.
- `[books]` **A chart says its title after its name, its kind and its columns**: `chart curve "Calibration curve"
  from points`, `kind scatter`, `y COLUMN, …` (`y *` for every column of numbers). A histogram's bins are `bins
  0.05s`.
- `[books]` **A text is `about` and the Markdown indented under it; a page, the Markdown under `page NAME`.** No
  fence: ```` ```md ```` is refused. A page says on its line what is written out with it, `page findings attach
  sources, evidence`; the settings `soro.export.pageSources` and `soro.export.pageEvidence` are gone.
- `[books]` **What a column is in one source of a table of several begins with `of`**: `of db = when` under its `col`.
  Every line of a book but a row begins with its word. The line a section of a log starts with is `start "…"` (was
  `begin`).
- `[books]` **A column not shown says so on its own line**: `hidden col NAME = …`. `hide` names the columns with no
  line of their own.
- `[books]` **The names Soro makes are English**: the column a `level` line makes is `level`, the one column of a log
  with no `format` is `message`, the lines `rest` keeps go to `body`. Drafts write `time`, `writer`, `message`; a pair
  `began`, `ended`, `took`. Names a writer gives are theirs, in any language.
- `[books]` **A day, a week, a month is cut by its word**: `time.date`, `.week`, `.yearMonth`, and a pivot runs them
  `every day`, `every week`, `every month`. `floor`, `ceil` and `round` cut a time by a step shorter than a day.
- `[books]` **`around` ends a `where`**, as `after`, `before`, `during` and `at` do; the line `around …` under a table
  is gone. A part of a row's lines in a question is `lines 120 to 160`.
- `[books]` **What a pair or a pivot is made of is no column of its source**: the `began` and `ended` of a pair and
  the keys of a pivot's `rows` are columns of the pair and of the pivot alone. The name of an end of a pair is its row
  (`ended.message`, `jobs["a1"].ended.at`); `end.COLUMN` is no name.
- `[books]` **Refused, where it was read and meant something else**: `count(level = "Error")` (it counted every row:
  `count(where level = "Error")`), `max(count())`, `min(at)` and `max(at)` (a place is a text: `first(at)`,
  `last(at)`), the place `at` of a row of a pivot, `has ""`, and a name that is both a column of the row and a table
  of the book where either could be meant (SR203).

### Answers that change, where nothing is said

- `[books]` **A row of a pair or of a pivot is a time, and `before` it, `during` it and `after` it share out the
  times.** The time is half-open: from the moment it began up to the moment it was over. `after ROW` is from when it
  was over (it was after it began: now `after ROW.began`); a silence has neither of its two lines in it; one that did
  not end lasts until the next of its `by` begins. A row of a pivot is told by when the first of its rows was, and a
  table made from a pivot or a pair has their rows.
- `[books]` **`after ROW` and `before ROW` of a line of a log** take the lines of its second written after it (before
  it) in its own file; those of other files are neither, and SR289 says how many. In a table of several files put in
  the order of time, `after this` reads the row that asks (it read another).
- `[books]` **What one side of `and` or `or` cannot say is decided by the other**, an empty cell and a cell that
  failed alike, whichever side is written first: `status >= 400 or message has "ERROR"` takes a row with no status
  that says ERROR. A condition that is empty on a row does not keep it, and `all(T, C)` does not hold where C cannot
  be told of a row.
- `[books]` **A name nothing is called by is said of the formula, whatever its rows hold.** `check count(errors where
  levle = "Fatal") = 0` held on a day `errors` had no rows. So of a time that is none, of an `exclude` whose condition
  reads an unknown name, and of a count `before` a time that is empty or `after` a row that has not ended (they were 0).
- `[books]` **A number looked for with `has` is a number of its own**: `has "429"` finds `HTTP 429` and no longer
  `Duration 14290ms`. `starts` and `ends` look letter for letter.
- `[books]` **What is the same is the same wherever values are told apart.** A text of no letters is an empty cell; a
  length of time and its seconds, a number in ms and one in s, a day and its midnight, 50% and 0.5 are one value to
  `same`, a pivot, `countDistinct` and `=` alike, and the text "1" and the number 1 are two. Lengths of time and
  numbers in s, ms, min, h and d are in one order (`sort`, `min`, `max`, `rank`, `largest`).
- `[books]` **A pivot with `top` has the rows `top` leaves** for whatever reads it from outside: `count(P)`,
  `sum(P.n)`, a table or a join made from it. Its own columns are calculated of all its groups. A pivot's `sort` is
  the order its rows stand in for `cumsum`, `prev` and `last N`.
- `[books]` **Under a pivot, an aggregate that names the pivot's table in its condition is of the group's rows**
  (`count(where logs.ms > 3)` was the same number for every group), and so is one within another (`count(where amount
  > avg(orders.amount))`). A window within an aggregate goes along the rows the aggregate counts.
- `[books]` **A pair's `where` is asked of its rows**, as its columns are (`where took > 5min`, `after this` is after
  it ended). A row of two tables (a `compare`, a `join` by columns of two names) is told by where the first has it.
- `[books]` **`file()` says two files of one name with their folders** (`Server1/Robot.log`), as the place of a row
  does: they were one file to `by file` and `countDistinct(file())`. A condition that compares with the name alone is
  told (SR330).
- `[books]` **A column of a format runs to the whole of the text written after it** (it ran to its first letter), and
  **a row of a text of columns at fixed places is named by its line of the file** (it was lines above, after a rule or
  an empty line).
- `[books]` **A log its writer holds open is read to the length it has**: Windows lists such a file with the size it
  had when it was last closed, and its last lines were not read.
- `[books]` **Times read off a file's name and times a column's type says how to read are moved to the book's clock**
  with the others of their table.
- `[books]` **A `find` reads a level and a time as a `format` does** (`{lv:level}` kept `ERROR` as written, and `>=
  "Warn"` was of no row). A run of digits in `shape(…)` is `<n>`; `exception()` and `shape()` name an assembly by its
  name alone.
- `[books]` **Cells of a log cut at 500 characters**: `left` and `mid` past the cut read the cell whole, as `right`
  and `len` do; and two rows that differ only past the cut are no longer one value (the mark of the cut ends with a
  number of what it leaves out). What is made of logs is made again, once.
- `[books]` **A number turned into another unit comes out even where it is even** (`36km/h in m/s` is `10m/s`);
  `cumsum` no longer adds 1円 and 1ドル; `list(id sort took)` lists the rows whose `took` is empty too, last; `avg(x
  weight w)` leaves out a cell an `exclude` leaves out.
- `[pages]` **The blank between what a page quotes and the letters beside it is not written where both are written
  without blanks**: `{{ window }} 以内` is "2分以内".

### Reading what a customer sends

- `[editor]` `[cli]` **The extension carries the command line**: `soro new`, `soro check`, `soro export` work in VS
  Code's terminals with nothing more installed. A zip right-clicked in the explorer is a book beside it, as a folder
  is; `soro new case.zip` the same.
- `[books]` **A log of Windows events (`.evtx`)** is the table of its events, on any machine: `from
  "logs/*.evtx"`, `from "case.zip/logs/System.evtx"`. The columns Get-WinEvent names, then what each event holds by
  its name; records that could not be read are said (SR291).
- `[books]` **A database is a folder of its tables**: SQLite (`from "History/urls"`) and LiteDB 5 (`from
  "queue.v5.db/LogMessage"`), known by their bytes. A copy is read, with its log, so a program may hold it meanwhile.
- `[books]` **More that is read**: a `.json` file of one object over several lines (a row for each value), logs in
  UTF-16 with no mark before them, an event log exported as CSV with the levels Windows writes in Japanese, lines
  written KEY=value, `VERBOSE1` and `DEBUG3` as levels.
- `[books]` **Files that may not be there**: `table helm? from "Helm/*.log"` is a table of no rows where there is no
  such file, so one book reads what a product may write and a customer sends some of. A claim that leans on such a log
  is `–`, not ✓ (SR284).
- `[books]` **Files whose headers differ are one table**, with `col NAME?` for each column not all of them have; the
  same line under a table of one file is a column some versions write.
- `[books]` **What a file's name says, a column each: `filename "{kind}_{day:date}_{pid:int}.log"`**. `series()` is one
  writer of a log written in turn (`app.log`, `app.log.1`, `.previous.txt`). `from "*.txt" except cef, overlay` leaves
  out the files other tables read. `each file` is a row for each of the files themselves, read or not.
- `[books]` **How grave a line says it is, inside it**: `level "!ERROR!" Error, "!WARNING!" Warn`; and `col severity
  : level` reads a file's column as a level.
- `[books]` **In a format**: a `find` that ends in `{:text}` takes the rest of the line; a `?` after `]` or `)` says a
  tag may be missing, and is `\?` as a letter.
- `[books]` **`mask secrets` hides tokens in addresses and settings too** (`?token=…`, `sig=…`, connection strings,
  `Authorization: Basic …`, GitHub's and Slack's tokens), a draft writes it when the files hold one, and what a book
  masks is masked in what is written out.

### Rows in time

- `[books]` **`at MOMENT`: the rows a time is in.** Of a pair or a pivot, the rows that were going on then; of any
  other table, the rows of that very time: `col job = first(jobs at this.time).jobId`. A place is a moment too,
  `first(runs at "Agent.log:120")`.
- `[books]` **`during A to B`**: from one row or time to another, both of it. **`during ROW to next`** of a row of any
  table, and `after ROW to next`, the rest of it.
- `[books]` **How far, in rows**: `after ROW within 3 rows`, `around ROW within 3 rows`, the very next line of a log.
  `around` says from so long before to so long after (`around this.time before 2s after 5min`), takes several moments
  (the rows of a table or a subset, `around (jobs where ended is empty) within 30s`), and moments whose windows meet
  are one.
- `[books]` **The words of time are conditions as any**: `not after outage`, `after A or before B`, `if(around outage
  within 3s, …)`, and the conditions go on with `and` after them.
- `[books]` **A pair whose rows last until the next begins**: `end ended = next`. **Each time something happened, a
  row**: `run began to ended gap 10min` under a pair is a row for each run of rows close in time, and an aggregate
  under it that names no table goes over the rows of the run.
- `[books]` **`gap usual`** cuts runs where the rows are long apart against how often they are written, as a pair's
  `gap … over usual` keeps a silence; a pair of it that keeps no row says what `usual` came to. **`runStart(…)` and
  `runEnd(…)`** are the first and the last row of a run, as conditions. **`changed(version by writer)`**: the rows a
  value changes at.
- `[books]` **`during` a row of a pivot** is from the first of its rows to the last. A pair of a table of several
  sources goes by that table's time, and a table of no rows has the column of times the book says.

### Conditions, groups and values

- `[books]` **`subset NAME where CONDITION` under a table**: one line names the rows a condition keeps, read as a
  condition (`where failed`, `not failed`, `count(where failed)` in a pivot) and as those rows (`count(failed)`,
  `first(failed).time`, `{{ failed }}`). A subset further in is of the rows of the one above it, `others rest` after
  them is the rows none keeps, `marked subset` stars them, and a `note` under one says what it is.
- `[books]` **`value NAME = ROW`** names a row and stars nothing. A `mark` names a row of whatever table, a pivot's too.
- `[books]` **`none(TABLE where …)`**, beside `any` and `all`. **`list(version)`, `listDistinct(file)`**: the values of
  a group in one cell. **`avg(price weight qty)`**: a weighted average. **`exceptionType(TEXT)`**.
- `[books]` **`sort` takes a formula, as `by` does**: `sort len(message) desc`, under a pivot `sort count() desc`, in
  an aggregate `cumsum(amount sort time.date)`, `largest(silences, until - since)`.
- `[books]` **A pivot's `rows`**: a formula without a name parts the rows and is no column (`rows version, runs(time
  gap usual)`); `every` stands after `across` too and steps numbers (`across hour = time.hour every 1`); the days of
  the week are in the week's order. An empty key is listed `(empty)`.
- `[books]` **`time.weekday`**, `"Mon"` to `"Sun"`. **A share as a percentage**: `count(A where …) / count(A) in %`.
  `text(n, "X8")` writes a whole number in hex.
- `[books]` **`show *`** under a table with a `join`, in a question and in a page; such a table shows what the tables
  it is made of show.
- `[books]` **A line that ends with a bracket open goes on over the lines under it**, to the one that closes it; what
  is wrong within is said on the line its letters are on.
- `[books]` **`note "…"` under a solve, a scenario and a test**, and a page says how a solve stands: `{{ solve
  allocation }}`.
- `[books]` A pair may have a column of its own by a name its source has; a column a file names in two parts
  (`http.status`) is read by that name; a row of a subset is the row of its table.

### Pages, claims and findings

- `[pages]` **A claim that holds has one of three signs**: ✓; `✓?` where a finding says it may say less than its
  sentence (SR282); `–` where it holds whatever the data are (SR275) or of logs that are not there (SR284). One that
  does not hold says how many beside the sentence, `✗ (5 rows)`.
- `[pages]` **A claim that fails says why**: where the first of the rows is and what it says, the question that lists
  them, how far the farthest is of a claim of so long or so many rows (`within 2min`, `within 3 rows`), what is just
  outside each row of a claim `during this`, and which rows are of one count and not of the other.
- `[pages]` **A page is told of the numbers typed in it by the figures alone, alike in every language** (SR268, which
  takes the place of SR270 and SR272); a date typed is told as a time of day is (SR260). `{{ check … show "（残り {}
  件）" }}` puts the number at the `{}`.
- `[pages]` **A page is the first tab wherever in the book it is written**, and the first sheet of the workbook.
- `[books]` **A name nothing is called by is told the name that was meant**: `unknown name 'levle': did you mean
  'level'?`. What follows from a line that cannot be read is not said again.
- `[books]` **What is written where it does not stand is told where it does**: a line of a table written at the margin,
  `where` on the line of a table, a type before the formula, `a ? b : c`, a comparison after a comparison, `order by`
  and `limit`, functions of other languages (`hour(time)`, `between(…)`, `nearest(…)`).
- `[books]` **New findings.** Of a claim: one that could not but hold (SR275), two counts of as many things that are
  not the same ones (SR282), a count over the count of a pair's rows read as "each time" (SR292), "every" beside a
  quote that holds nothing to the data (SR322), a table under a sentence that counts fewer rows than the table is of
  (SR327), a table quoted within a sentence (SR311), a check's label that types a fact of the data (SR290). Of a
  condition: written out again where a subset or a column says it (SR283, with a fix in the editor), asked of each row
  twice (SR294), a `!=` or `not has` that takes mostly empty cells (SR313), a key of `same` empty on the rows that ask
  (SR314) or of another K at the two ends of a pair (SR326), a number held as a text not every row writes it as
  (SR324), kinds that hold the same rows (SR329), a column that finds no row on any row (SR321), an aggregate over a
  subset of a column empty on all of it (SR323), a `round` that changes no row (SR328). Of logs: a `first` that is the
  first row left of a log written in turn (SR288), a mark by a place in such a log (SR286), a `find` that begins with
  the mark of one level (SR299), a file's name not written as `filename` says (SR296), runs of rows too few to have a
  usual time (SR316), a pair `by K` that counts by the time alone (SR318).

### Looking at files, questions, and the MCP server

- `[mcp]` `[cli]` **`TABLE overview` says more of a log**: when nobody wrote and the silences of one writer while
  others wrote, what was written only while another was silent (with the claim to paste), the kinds of row at Warn and
  above and which are written together, what went up over time (versions), the rows that name no id among the rows of
  one with the column that gives each its id, the clock a log is written by told by when its files were written, and
  where only the latest files are kept.
- `[mcp]` `[cli]` **`soro_inspectFile` and `soro inspect`**: the keys of lines written KEY=value, the kinds of event of
  an `.evtx`, the tables of a database, how the times of a CSV column are written, a code after a mark of a level, the
  `filename` the names of the files say, binary files a page should say were not read, a cell said by the line the
  book names its row by; a path not found is answered with what the nearest folder holds. A draft is in the order of
  its paths, and of a folder in the user's own writes `%LOCALAPPDATA%/…`.
- `[mcp]` `[cli]` **Questions**: several in one asking, a `;` between them; formulas and a question of a table
  together; a claim asked as a page says it (`check NAME`, `check EXPRESSION`), with the rows where it is not so; of
  several things asked, one that goes unanswered leaves the others answers; `TABLE at "FILE:LINE" context N`; `width`;
  a question names the pivot its answer ends with (`… as runs`); a row of few columns shows its cells up to 320
  places. A `find` that found nothing says which of its words the rows do not hold.
- `[mcp]` **What the server may write turns on whose a file is, and the user is asked for what is theirs**
  ([docs/SECURITY-REVIEW.md](https://github.com/yotsuda/soro/blob/main/docs/SECURITY-REVIEW.md)): a new file is made
  anywhere, a file Soro wrote is written over, a file in the book's folder as before; any other file only when the
  user says so, asked by the server through the client (MCP elicitation), not through the AI. A client's roots only
  spare the question; a path through a link that leads out of them is refused.
- `[mcp]` **`soro_proposeBook` has no `replace`**: a whole text at the path of a book the session has not read, an edit
  by `block` or `rename` of one, and what `soro_solve` writes into one, take its place only when the user says so; what
  stood there is kept for 30 days. A text refused is kept for ten minutes, and `edits` with `draft: true` change it; a
  section of a page is written anew by its heading (`block: "page findings ## 2."`).
- `[mcp]` **The guide**: reading logs is in three parts (`tasks:logs` is enough for a first book and its page);
  `solve`, `scenario` and `test` are `write:whatif`; `write:all` is gone. Its examples, the findings and the tools'
  descriptions are in English names and name no product.
- `[cli]` `soro check` goes on past a book that throws, and `--json` of several has one that cannot be read with
  `error`; `soro query --rows N`; an option given twice is refused. `soro explain` takes a row by what it is
  (`first(runs).took`).

### In VS Code

- `[preview]` **What the numbers stand on is said at the foot**: how many of the checks hold, the errors and warnings,
  and as of when the files were read. Pressed, every check, finding and file; a check opens the rows it does not hold
  for.
- `[preview]` **A number of a page opens the rows it is of**, under its paragraph, each in its colour; a place opens
  its file at that line, wherever it is shown.
- `[preview]` **What the data changed since you last looked is marked, with what it was**: a number a page quotes, a
  value, a check, the cells of a table with keys, the rows that are new; `Seen` takes the marks away.
- `[preview]` **What is selected in a text of a book is marked in its preview, letter for letter, and the other way.**
  The line the cursor is on marks the columns, the value, the check or the tab it says; on a `subset` or a `mark
  where`, the rows it keeps are tinted.
- `[preview]` A table of files says the folder they are in, to be pressed; the tab of a pair has a mark of its own;
  the ★ of a bookmarked row goes to its line of the book; a column not shown is shown by a `show` line.
- `[editor]` **Over a page's line: what it quotes, whether its claims hold, and `Export…`.**
- `[editor]` **F2 renames the names a book gives** (a value, a mark, a check, a table, a pivot, a view, a chart, a
  fit) and a column wherever the book means it; Shift+F12 lists where a name is said; Ctrl+click goes from every name
  to where it is written. The light bulb makes a condition a subset.
- `[editor]` **Completion offers what the grammar takes next, everywhere**: in a formula, in an aggregate, after a
  row and a point, in the quotes of a page, the files after `from "`.
- `[editor]` **A book that is made is not written until it is saved**: it opens unsaved with its preview, named as it
  will be saved beside the file it reads.
- `[editor]` **In a folder that is not trusted (Restricted Mode) the extension is there**: a book has its colors,
  nothing is calculated, and the preview says why.
- `[editor]` An export to Excel says how many notes it has, a note to a reason, with `Details`; an edit while the book
  is calculated is refused with why, and an export waits.
- `[grid]` The books named over a file's grid follow the books beside it. **Ctrl+↓ goes to the end of a large CSV
  file at once** (sixteen million rows took eight seconds). Fixed: a table of more than some 330,000 rows was scrolled
  past its end; the grid flickered as it was dragged by its scroll bar; the box a cell is typed in closed at the first
  scroll; the keys did nothing after Ctrl+PageUp and Ctrl+PageDown until the grid was pressed; Ctrl+Home and Ctrl+End
  with no cell selected; the row selected stays in sight when ★ or a filter is changed.

### Handing on

- `[export]` **An export is written over no file of the book's**: not a file the book reads, a book it uses, nor the
  book itself, whoever says `overwrite`; nor are the pictures of a page. A book that cannot be read is not written
  out, and a new book is never written over a file that came to be there meanwhile.
- `[export]` **A page as HTML, PDF or Word breaks no date in two**: a cell that holds one thing stays on one line, a
  table too wide for the page of a Word document has its widths set and smaller letters, and a line of code too long
  for the paper goes on below. `evidence` says as of when the files were read.
- `[excel]` **The workbook calculates what the book does**, held against Excel itself. An empty cell is no longer 0
  to its formulas, `a` and `A` are two texts, a row keyed by a number or a date is found; how far two times are apart
  is rounded to what the times are written to (five minutes were 5.00000000582), and seconds held against a length of
  time are compared as one; a row of a pair nothing ended is empty (it was minus 46,388 days); a table of no rows
  counts none. `percentile` and the parts of a `fit` of some of the rows are formulas; what Excel cannot say as the
  book does (the least of texts, a search in a cell that was cut) is written as values, with a note. Books exported
  before are worth exporting again.
- `[charts]` A chart read as numbers says where it leaves a stretch out; a pie says what is below 0 and has no slice;
  a line taken out from under a chart in the editor is taken out of the chart.

### Faster

- `[books]` **Ways of writing that took the rows times the rows grow as the rows do**, found by timing every way of
  writing over 64,000 and 256,000 rows: `count(where tag = this.tag and …)` where most rows have no tag (over a
  minute, now two seconds), a condition one of whose cells failed (fifty seconds for 5,000 rows, now one), `first(p at
  this.time)` of a pivot's rows (37 seconds, now two and a half), `same K` with a time (15 seconds, now 0.13), a row
  found by a condition that is the same whatever row asks (32 seconds, now 1.2), a subset in a condition on its own
  rows (six minutes, now under a second).
- `[books]` A pivot of many empty cells is made at once (4,604 rows across 530 columns did not end). `TABLE overview`
  of a table of many columns, and its export to Excel, read the file once (72 and 105 seconds, now 3 and 5).

### Fixed

- `[books]` A CSV file of semicolons, tabs or bars, open in a text editor, was read with commas for as long as it was
  open.
- `[books]` What fails in a table that reads a file and has `where`, `sort` or `top` under it was in no list of
  errors, and `soro check` ended with 0.
- `[books]` A book edited in an editor, or kept by the MCP server, said in several places what the same book opened
  anew does not (found by random edits): an `exclude`, `places` or `sig` line written under a table, a pair whose line
  was taken away and put back, a table sorted by a column it calculates, a count of rows `around` the times of a
  column that changed.
- `[books]` Books that fell over as they were read: a column of a pair named as the key of its source, and a column
  of a source of a table with a `full join`.
- `[books]` `percentile(t.ms, P)` with a P of the asking row gave every row what the first to ask came to. A solve
  that is straight only about the book's values was called `optimal`; it is `not linear`.
- `[books]` `stdev` and `var` of large numbers that change a little are of the changes; the weights of a `fit` are
  put to a mean of 1; `mod` refuses a divisor of another unit; a calculated column's type checks results of every
  kind.
- `[preview]` A pivot's rows chosen in the preview were not written into the book where the pivot has nothing across
  or counts its rows; the rows of a preview could fail to be shown just after a cell was typed.
- `[mcp]` `soro_inspectFile` of a folder outside the folders the client works in answered as an error, the draft of a
  book with it. A client that says it has roots and does not name them gets no file written.
- `[files]` A CSV file that is saved keeps who may read it. On Linux `Data.csv` and `data.csv` are two files to the
  editor and to `soro_editRows`.
- `[lsp]` The language server says it counts places in UTF-16, and ends with 1 when told to end without `shutdown`.

### Releases

- `[release]` A release stops before anything is made when the tag is not the version of the topmost section of
  CHANGELOG.md, and waits for the extension's own tests (its types, its unit tests and the run in a real VS Code).
  Every NuGet package is the one `packages.lock.json` names. A release carries `SHA256SUMS`, a provenance attestation
  of each file (`gh attestation verify FILE --repo yotsuda/soro`) and an SBOM (SPDX).

## 0.3.0

More to read (Excel workbooks, zip and `.gz`, another book with `use`), more to say (`compare`, `fit`, `rank`,
working days, histograms), a page handed on as PDF, HTML or a Word document with its sources and evidence, and
what two reviews of the code of 0.2.0 and the trials on logs and on measurements found.

- `[books]` **`compare`: two tables that should agree, row against row.** `compare 照合 from 請求 with 入金 on
  請求番号` puts each row of the first beside the one row of the other that holds the same in the `on` columns, and
  the rows of either that have none, alone (rows that hold the same are paired one with one, in their order). Its
  column `state` says `same`, `differs`, `only in 請求` or `only in 入金`, and `differs` in which columns. Every column
  the two have by one name is held against the other's; `except 備考` leaves one out, `same 金額 = 入金額 within 1円`
  names two of different names and how far apart they may be. It is a check of the book, which says how many rows
  are of each kind; `where` under it only says which rows it lists. What one row is less the other (`col 差 = 入金額 -
  金額`) is empty where there is one row. A sample of invoices and payments, `samples/reconcile`.
- `[books]` **A page as a Word document.** `soro export BOOK.soro 報告.docx --tab 報告`, an `output` ending in `.docx`
  for `soro_export`, and "Word document of the page" in the preview's Export: the headings are Word's headings, the
  tables Word's tables (the heading row repeated on each page), lists Word's lists, each chart a picture in the
  document, footnotes of sources and the rows of evidence as in the PDF. Made by Soro itself: no Word, no browser,
  nothing more installed.
- `[books]` **`rank`**: `rank(by 部門 sort 金額 desc)` is where a row stands among the rows of its group, 1 the
  largest (without `desc`, the smallest); the same value at the same place (1, 1, 3), an empty value at none. In a
  pivot, of its rows. To Excel as a formula (RANK.EQ with conditions) of numbers, dates, times and lengths.
- `[books]` **The last rows**: `avg(売上 by 科目 sort 月 last 3)` is of this row and the two before it, a moving
  average; empty where there are fewer. Of any aggregate over rows; to Excel as values, as `cumsum` is.
- `[books]` **Working days**: `workday(開始, 3)` is the third working day after a date (as WORKDAY), `workdays(開始,
  終了)` how many there are, both counted (as NETWORKDAYS), `isWorkday(時刻)` whether it is one. The book's calendar
  is at its margin: `holidays 休み` names the table of the days off, `weekend sat, sun` (so when it is not said; `fri,
  sat`, `none`). No holiday is guessed. To Excel as formulas. A sample of a schedule, `samples/schedule`.
- `[books]` **To a step**: `ceil(数量, 12個)` goes up to a multiple of a step, as `floor` goes down (`ceil(時刻, 5min)`
  the end of a slot), and `round(金額, 100円)` to the nearest (halves away from zero). A step has a unit or is a length
  of time; a plain number after `round` is still its digits. `round(金額, -2)` is refused with the step to write.
  To Excel as formulas.
- `[books]` An aggregate of a whole column (and `first(TABLE …)`, and the row of a group) that fails is said on
  every row that asks, `[N rows, first …]`: it named one row, whichever the calculation came to first, so a book
  edited and the same book opened anew named different rows.
- `[books]` `after`, `before` and `around` a place (`first(t where … after "Robot0.log:37245")`, or `after at` in a
  table with no column `at`: the place of the row that asks) written in a column went over the rows of the table for
  every row: 6,000 rows took three minutes, and a book whose column of times `at` was renamed did not end. The rows
  are found by their times in order, as after a time: half a second.
- `[books]` **On a machine with .NET 11, a book gave other answers.** Soro runs on the newest .NET a machine has,
  and .NET 11 turns a number worked out in binary into every digit of it, where .NET 10 rounds to 15: `sqrt(0.04)`
  was 0.2000000000000000111…, so `check s = stdev(t.L)` did not hold there. A root, a power that is no whole number,
  `exp`, `ln`, `log10`, `stdev` and `var`, a number of a cell of Excel and what `solve` writes are rounded to 15
  digits by Soro itself, the same on every runtime.
- `[mcp]` On Linux and macOS, the record of what reached an AI (`SORO_MCP_RECORD`) lost lines when several servers
  wrote to the file of one day at once: one wrote over the other's. Each has the file alone while it writes.
- `[books]` A page as PDF: a browser that is installed and cannot print (an Edge on Linux that ends at once) is
  passed over for the next one found, and when none prints, what each said is told.
- `[charts]` A line, an area or a scatter over days, times or months is drawn where each is in time: a day with no
  row is a gap as wide as it is (it was drawn as the next day), and the bottom is marked in steps of time (hours,
  days, weeks, months, years) when there are more than 12. Bars stay one beside the next.
- `[charts]` **A histogram**: `kind hist` counts the rows whose value of `y` falls in each bin, `bins 0.05 s` wide
  (a width in another unit of time is turned to the values'; left out, a width is found). Numbers and lengths of time;
  several columns or `by` a set of bars each; `xmin` begins the bins there. The bars touch, the edges of the bins
  are named between them, and the counts up the side are whole.
- `[charts]` **Error bars and axes in powers of ten**: `error COLUMN, …` under a bar, line or scatter draws a bar
  through each value as far as it may be off, a column for each of `y`, in the unit of its values. `xlog` and
  `ylog` put an axis in powers of ten (lines and scatters); what is 0 or less is not drawn there, and the book says
  how many. The line of a fit is drawn as the curve it is on such an axis.
- `[mcp]` **A record of what reached the AI**: with `SORO_MCP_RECORD` set to a folder, the MCP server writes
  each call of a tool there, a line of JSON in a file of its day: what was asked, the answer word for word as the AI
  got it, and the tables of the books it calculated, with their rows and files. An answer that cannot be recorded is
  not given (what the call writes is written all the same, and the error says so). Nothing is recorded without the
  variable. See docs/SECURITY-REVIEW.md.
- `[mcp]` `[cli]` A question of a table the book does not have (`全体 overview`) says `unknown table '全体' (tables: …)`,
  as the book does, and `soro_query` marks it an error; it said "unexpected 'overview'" as an answer.
- `[mcp]` `soro_query` marks every question it could not answer an error (`isError`): a column or table that is not
  there, a condition it cannot read, a way of writing it refuses, an expression that comes to an error of the book
  (SR1xx, SR2xx); the reason is the answer as before. A row condition that comes to an error of the data is an answer.
  `soro_explain` likewise, of a cell it could not explain (a table, row, column or value not there), and a table not
  there is said as `unknown table` there too.
- `[cli]` `soro query` and `soro explain` end with 1 when what was asked could not be answered, the reason on standard
  error (they ended with 0, the reason on standard output, as if it were the answer).
- `[cli]` `[vscode]` **A book of a folder, with no AI**: `soro new FOLDER` writes the book to start from beside the
  folder (never in it, never over a book), its paths named from there, calculates it and shows its overview; of one
  file, a book of the table that reads it. In VS Code, right-click a folder: New Soro Book of This Folder. `soro inspect`
  speaks of `soro` commands, not of the AI's tools. A folder's workbooks and zips are said as they are read, not as "no
  text"; its gzipped logs are read with their kind (`app.log.1.gz` with `app.log`).
- `[book]` **A book uses another**: `use "../common/uipath.soro"` at the margin reads the other book's tables,
  values, checks and marks as if written where the line stands (not its pages, scenarios, tests or solves). Its files
  are found from where it is; a folder by a name (`folder logs "Logs"`), `zone`, `times`, `spans`, `colors` and `style`
  are this book's when it says them, else the used book's (two used books that say two, and this one none: an error).
  A name both write is SR202, saying where the other is; a finding of the used book is said at the `use` line
  (`uipath.soro:12: …`). In VS Code a used book open in an editor is read as it stands there, and a change to it
  calculates the books that use it again; Ctrl+click leads into it. The preview does not change its tables (every
  book that uses it would change), nor `solve` its values; a `scenario` gives them. One way of reading a product's
  logs, kept in one book for every case.
- `[export]` **A page with its evidence**: `soro_export` with `evidence: true` (`soro export --tab NAME --evidence`, the
  setting `soro.export.pageEvidence`) puts after the page what it rests on, for one who reads lines and not the book:
  the files read, how the checks stand, and each row the book marks and each a check does not hold for (one at the
  margin, `count(T where …) = 0` or `all(…)`, by the rows it counted), as its file has it, under its place
  (`app.log:10`) and why it is there, with 2 lines before and after; a stack trace under a row is the row's; a row of a
  pair from where it began to where it ended. A row of a sheet, of a table that masks a column, or of no file, by its
  cells. 40 rows at most.
- `[export]` **A page with its sources**: `soro_export` with `sources: true` (`soro export --tab NAME --sources`, the
  setting `soro.export.pageSources` in VS Code) gives each number, table and claim a page quotes a footnote of what it
  was worked out from: the formula as the book writes it, the values, columns, fits and checks it names, and the tables
  down to the files they read, with their rows; what an earlier footnote said is pointed to (`see note 1`). Markdown,
  HTML and PDF. For a reader who has not the book to put the cursor on a number in.
- `[book]` **Workbooks of Excel are read**: a workbook is a folder of its sheets, `from "成績.xlsx/課題1"`, or
  `from "提出/*/成績.xlsx/課題1"` for one sheet of many workbooks (a workbook of one sheet: `from 成績.xlsx`). A sheet
  is read from its first row that holds anything; `range B3:F40` under the table says which cells, and a sheet whose
  first row looks like a title over the table is refused with the `range` to write. A cell is what Excel shows: a
  formula its value as Excel last calculated it (one no program calculated is read as its formula, so that it is no
  number), dates, times, lengths of time and percentages by the cell's format, numbers to Excel's 15 digits, errors as
  Excel writes them. Rows are named by their row of the sheet (`課題1:7`, `line()`). Read only. `soro_inspectFile` on
  a workbook describes each sheet and writes the `range` that leaves a title and a row of totals out.
- `[book]` **`formula(COLUMN)`**: of a row read from a sheet, the formula of its cell in that column as the cell holds
  it (a formula filled down, which Excel keeps once, is moved to each cell: `=B4*2+$B$2`), empty where the cell was
  typed: `check not 手書き` names the rows where a number was typed over a column of formulas.
- `[inspect]` A column of days where some have a time is offered as `: datetime`, and a column of lengths of time
  (`1:30:00`) as `: timespan`, in the start of a table (the column itself is read as before).
- `[export]` **A page printed to PDF fetches nothing**: a picture written in a page's text as `![](https://…)` was
  fetched by the browser that printed the PDF. The HTML of a page now carries a Content-Security-Policy that lets it
  load nothing from outside it (its charts are drawn in it), for the browser that prints it and for whoever opens it,
  and the browser is run with its own background traffic turned off.
- `[docs]` **For a security review**: `docs/SECURITY-REVIEW.md` says what Soro sends (nothing: each program was
  recorded with `dotnet-trace` and made no connection and no name lookup), what it reads, writes and runs, and what
  reaches an AI when Soro is used with one.
- `[cli]` **`soro check` for CI and cron**: it takes several books, or a pattern that names them (`soro check
  "reports/**/*.soro"`: PowerShell leaves the pattern to Soro), each calculated in turn, with a line at the end of
  those that did not end well and why. `--brief` gives each book's checks and findings alone (no tables), `--strict`
  ends with 1 on a warning too. A book that cannot be read is said and the others are read still. With `--json`, more
  than one book is an array of `{ "path", "book" }`. It ends with 1 when a book has an error, 0 when none has, 2 when
  what was asked cannot be read, as before.
- `[book]` **Time in slots of any length**: `floor(時刻, 5min)` is the start of the time's slot (counted from its
  midnight: a step a day is a whole number of, 1min to 1d), and a pivot runs its rows by it with none left out:
  `rows 区間 = floor(時刻, 5min) every 5min`, a slot nothing was written in a row of 0. `floor` cuts a length
  (`floor(所要, 100ms)`, and `every 100ms` for a spread of how long things took) and a number (`floor(長さ, 10cm)`,
  `floor(x)`) to their steps too. Written to Excel as formulas.
- `[book]` `[mcp]` **Logs read as they were sent, packed**: a zip is a folder in a path (`from "case.zip/logs/*.log"`,
  `from "*.zip/**/*.log"`), and a `.gz` is the file it holds (`from "app*.log*"` reads `app.log` and `app.1.log.gz`
  as one table). What is read is unpacked once, beside the files Soro makes, and again only when the archive changes; a
  row is named by its place in the archive (`case.zip/logs/Robot.log:120`, `app.1.log.gz:2`), as `file()` and `path()`
  say. `soro_inspectFile` takes a zip as a folder and a `.gz` as its file. What is read out of an archive is not
  written into: `soro_editRows` and the preview refuse.

- `[book]` `[mcp]` `[vscode]` **What cannot be read is said by what it is**: SR110 is of the words of a line, as before;
  a formula that cannot be read is **SR111**, and a text (```` ```md ````) **SR112**. A formula is said at the place its
  reading stopped: the editor underlines that place, a finding reads `error SR111 line 3 col 13: …`, and the JSON of
  `soro check --json` gives `col` and `endCol`. Who sorted findings by SR110 takes formulas by SR111 and texts by SR112.
- `[book]` A line that cannot be read is no part of the book: a `sort`, `mask`, `hide`, `show`, a pivot's `rows`, a
  `vary`, `places` or `sig` wrong in its second name kept the first.

- `[book]` **A page as a PDF, or as one HTML file**: an output that ends in `.pdf` or `.html` (`soro_export` with `tab`,
  `soro export --tab`, and PDF and HTML in the preview's Export). The HTML holds the page's charts drawn in it and a
  style to print it by; the PDF is that HTML printed by Edge, Chrome or Chromium of the machine (`SORO_BROWSER` names
  another), in a profile of its own. HTML written in a page's text is written as text. Uses Markdig (BSD-2-Clause).
- `[mcp]` **A page for a chat, its charts attached**: `soro_export` with `tab` and `attachCharts: true` (`soro export
  --tab NAME --attach-charts`) writes the charts' pictures as before, but the page links none: it keeps the line that
  names each chart over its numbers, and the answer gives each chart's PNG by that name, to attach to the message. The
  guide (`tasks`, "Presenting what you found") says how to post a page and its charts to Slack.
- `[mcp]` A call that did not do what it was asked (no book there, a question that cannot be read, a book not
  written, a page not exported, a change of rows refused, a path outside the client's folders, an exception) says why
  as before, and is marked `isError` too.
- `[book]` `[mcp]` A file written again just after it was read, with the same length and the same time of writing (in
  the same tick of the clock, or on a file system that keeps times to 2 seconds), was taken as it was: one written so
  close to its reading is read again. On Linux, paths are told apart by the case of their letters, as its files are; the
  MCP server's guard took `/WORK/x` to be inside `/work` there.
- `[vscode]` The style of a Lily# score in a text of a book reached the whole preview: a text could have hidden the
  checks, or laid something over them. It is kept to the score, and to how glyphs and lines are drawn. What the
  preview's page sends the extension is checked against what each kind of message holds.
- `[vscode]` A language server that did not start took the whole extension with it (the grid, the commands); it is
  said, and the rest stays. A change from the preview that the editor refused to make in the book was said to be made;
  it is said not to be, with the CSV files changed before it (Ctrl+Z there). The folders a closed book's patterns list
  were watched until the window was closed.
- `[vscode]` A large CSV file whose reading in the background stopped on anything but a file that could not be read
  stayed "reading" for good, showing its start alone: the grid now says what stopped it.
- `[book]` A cell typed in the preview into a line of a CSV file with a quote inside a field (`5",6",x`, inches), or
  into a file of semicolons or tabs, was written past the end of its line, not into the cell: the line was split by
  other rules than the file is read by, and by commas. A row written in the book with a quote inside a field
  (`- 5", 6"`) is two fields now, as in a file, not one.
- `[vscode]` A calculation of a book that did not stop when it was given up held up every other book and the previews
  for as long as it went on (a fault of Soro: one that does not look at being given up). Waited for ten seconds, it is
  left to end by itself, the other books go on, the book says so on its first line, and its next calculation begins
  from the start.
- `[book]` **A solve can be stopped**: from the notice VS Code shows while it solves, by cancelling the MCP request,
  or with Ctrl+C. Nothing is written then. Every trial of a solve calculates the book again, and one found by halving
  is some hundred trials: a book that took long to calculate could not be stopped from solving.
- `[book]` A pivot by a column that points to a table, over a source of no rows, kept its groups after a row was
  taken out of that table, and the next calculation failed.
- `[mcp]` The guide fits in one answer: `soro_readGuide` `write` leaves what only logs need (a log written as
  text, several sources and `zone`, `mask`, `pair`) to `write:logs`, its headings kept; `write:all` is the whole.
  `tasks:measure` is the guide to measurements alone.
- `[book]` In a chart, the line of a fit goes on past its points to the ends of the bottom, dashed (`xmin 0`: whether
  it passes through the origin is seen).
- `[export]` A column of lengths of time beside numbers in s (an untyped `a + (b ?? 0s)`) is written as numbers in s,
  and formulas over it read it so: the lengths were written as days, and a formula read every row as the first one was.
- `[book]` `first(t … after 時刻)` and `last(…)` over a table whose rows are not in time order no longer go over every
  row after for every row that asks. Rows taken out here and there from the preview under a filter, and Replace All
  under a filter, are made in one pass.
- `[csv]` A file another program wrote over (not only on at its end) while it was changed in the grid offered Save As,
  which could not save it either: it offers to copy the rows changed here, to paste them again after reverting.
- `[csv]` A change of cells writes anew only the rows that change: a byte of the file that is no character (a log may
  hold a few) stayed only when nothing near it was changed; it now stays when its own row is not. Its own row, changed,
  is refused, with its number.
- `[export]` A workbook is written a sheet at a time, straight into the file, not made whole in memory first: a table
  of a million rows takes some 700 MB less to export.
- `[export]` A formula the book could not calculate (an empty cell in it, SR301) is said in the notes, column by column:
  Excel calculates it anyway, an empty cell being 0 there.

- `[book]` **`fit NAME from TABLE`: the straight line nearest the rows** (least squares), `y` against `x`, each a
  column or a formula of the row. Read by its name: `NAME.slope` (in the unit of y over that of x),
  `.intercept`, `.r`, `.r2`, `.n`, `.skipped`, `.slopeError`, `.interceptError`, `.xMin`, `.xMax`;
  `NAME.at(x)` the line at an x, `NAME.xAt(y)` the x of a y; `NAME` alone, the line in words (`{{ 直線 }}`).
  Under it `where`, `through origin`, `weight` and `by COLUMN` (a line for each value, `NAME["A"].slope`). A row
  whose x or y is empty is left out and counted. No line (one row, one x) is SR308; a line asked beyond its
  points is SR309, a warning, with the range it is made of. A `kind scatter` draws it with `fit NAME`. To Excel,
  SLOPE, INTERCEPT, CORREL, RSQ and LINEST where they find the same line. The sample `samples/measure`.
- `[book]` **`長さ in m`**: a number of one unit as so many of another of its kind (the SI's units and their prefixes,
  the litre, the words of time: cm to m, ms to s, a length of time in min, mg/L to g/L). A type still checks a unit and
  does not change it; SR302 says to write `in`. **An aggregate given two values or more is of those values of the
  row**: `avg(一回目, 二回目, 三回目)`, what is empty left out, `countn(…)` how many were there.
- `[book]` Of a fit, `NAME.xAtError(Y, M)` is the standard error of an x read off its line (Y the mean of M
  measurements), and `NAME.inRange(X)` whether an x is among its points. A unit declared that is another
  (`: m` of a column in cm) says the factor to write (`長さ / 1cm * 0.01m`): units are still not changed by a type.
  Along a column of numbers a chart says the unit once, at its axis (`L / m`), not at every mark.
- `[mcp]` A finding gone after an edit is said without a line (it said `line 0`).
- `[book]` A `warn` is counted apart from the checks: `checks: 6 of 6 hold; warns: 0 of 1 hold` (it said `6 of 7`),
  and in the grid a warning raised is said beside the checks.
- `[mcp]` `soro_solve` (and `soro solve`) without a name solves every solve of the book, in turn; two that vary one
  value are refused, and one a later solve has undone is said.
- `[book]` A function of another language is said what to write in Soro (`power`: `a ^ b`; `countif`:
  `count(TABLE where …)`), a misspelt one the name near it; the functions there are are listed once in an answer.
- `[book]` A `mark` that reads a column that cannot be calculated leaves the finding to that column's line.
- `[export]` A page written out: a claim that holds, `{{ check … }}`, is its sentence without the ✓ (the preview
  keeps it); the pictures of charts the page quotes no more are taken away from `PAGE.files`.
- `[mcp]` `soro_inspectFile` says the lines of a few empty cells, a value far from the others of its row among
  columns of one name but for a number (a measurement made over again), and, of a folder, what each file's
  description warns of.
- `[book]` Numbers typed in a page: what to quote in their place fits a book of no times; what each finding is said
  of is said; a number that is none of the data is written `{{ "20 倍" }}`; a number in a unit of the book's data
  (`9.80 m/s²`) is SR272, not one that names a row by its key (`70 cm`).
- `[book]` A check of the book that does not hold in a scenario is said as that, SR252 as information (it was
  "the book does not calculate", a warning); the table `scenarios` has a row `checks hold`. A page quotes a value
  as a scenario has it: `{{ g in 外れ値も入れた場合 }}`.
- `[book]` Rows listed with `show` take a heading of any words in quotes: `{{ 振り子 show "糸の長さ L / m" = text(L, "0.00") }}`.
- `[book]` Under a chart, `xmin 0` and `ymin 0` (where an axis begins at most) and `legend "…", "…"` (what each
  thing drawn is called), in the preview and in the pictures alike.
- `[book]` **`exclude COLUMN where CONDITION "WHY"`** under a table: those cells of the file are left out of every
  calculation (an aggregate of the column leaves them out), shown struck through with their value, and said with why
  (SR273); the file is not changed. A scenario with `exclude none` uses them again. To Excel, written empty, with a note.
- `[book]` **`places NAME N`, `sig NAME N`**: a column (under its table) or a value (at the margin) shown with so many
  places or significant figures, `9.00`, `0.0350`; calculated as it is, and to Excel as its number format. In a page,
  **`{{ g ± gの誤差 }}`**: `9.794 ± 0.035 m/s²`, the uncertainty to two significant figures and the number to its place.
- `[mcp]` `soro_query` answers several expressions with commas between them (`傾き, g`). The claims of the texts
  are counted when an answer showed only the lines that changed.
- `[mcp]` **`soro_editRows` took out the next row too** when the same row was deleted twice in a call (and more
  rows when two runs of rows overlapped); in the book's preview as well. Each row is taken out once.
- `[mcp]` **`soro_editRows` wrote an older file over what another program had written**: a save refused because
  the file was changed meanwhile put back every file of the call, that one too. Only the files it saved are put back.
- `[book]` A class of a pattern that holds a space and ends with `-` (`[\w -]`, `\d{4}[ -]\d{2}`) was a range from
  the space on, and found what it should not (`app-1: user` for `[\w -]+`).
- `[book]` `first(…)`/`last(…)` with `after DATE within COLUMN` (or `before`, `around`), the length a column of the
  row asking, were found once with the first row's length and told every row the same.
- `[grid]` A file read again in another encoding still checked what can be typed against the first one: an emoji
  typed into a file read as Shift_JIS was taken, and saved as `?`.
- `[book]` A table whose `where` reads a value made of a column of another table is made after what that column
  reads too: it was made before it and told SR215, of a ring there was none of.
- `[book]` **What `mask` hides was shown in three places**: an error that quotes the value it could not read
  (`number(pin)`), a text column made of a masked one (`upper(pin)`; a number made of it, `len(pin)`, is shown),
  and a row of a table keyed by a masked column (`first(log)`).
- `[export]` **Writing a workbook could end the process** (the command line, the language server, the MCP
  server) on a long formula: a chain of 300 `+` or `or` used up the stack. Such a formula is written as values,
  and said. A run of `or` (or `and`) is one `OR(…)` in Excel, not one inside another (Excel takes 64 deep); a
  formula longer than the 8,192 characters Excel takes is written as values, and said.
- `[book]` `in (…)` takes 500 values (251 were refused as too long: its `or`s were counted as well).
- `[book]` `shape()` of a text with a long run of ideographic spaces before a number took minutes.
- `[grid]` Two that saved the same file at once (two windows; the language server and the MCP server) wrote into
  one file beside it, and what took the file's place could be half of each. A book, a workbook, a CSV file and
  what is put back are now written to the disk itself before they take the file's place.
- `[mcp]` Asked of a folder on Linux or macOS, `soro_inspectFile` waited for ever on a pipe in it.
- `[book]` **A value too large for its cell stopped the whole book (SR191)**: a sum of lengths of time past the
  longest there is, the median or a percentile between two numbers near the largest. It is that cell's error now.
  So did a cell of a date and a time written with full-width digits (`１０:００`): it is a text, as a number so
  written is. A question's `top 99999999999` is every row.
- `[book]` `2027-13` is no month, as `2027-02-30` is no day: it was 2027 − 13.
- `[grid]` A filter read `1,5` as 15; a comma only puts digits in threes, as the book reads a number.
- `[grid]` A broken backup of changes could stop the grid from opening the file.
- `[export]` With `soro.export.csvGuardFormulas`, a cell that starts with a tab or a carriage return is guarded too.
- `[export]` A cell of a table of a page written as `00123`, or with more than 15 digits, is a text in Excel (it
  came out 123, or rounded); `1,200` is a number there.
- `[export]` A workbook too large for memory is said, and the language server or the MCP server goes on.
- `[mcp]` A whole number of more than 15 digits (an id) is said by `soro_inspectFile` and by the export: Excel
  keeps 15 and rounds it; `col NAME : text` keeps it as written. The column is not changed without being said.
- `[export]` A table with two columns whose names differ only in capitals (`t2` and `T2`) made a workbook Excel
  would not open: the later one is `T2 (2)` there, and the export says so.
- `[book]` **Seconds are a unit of a number, and a power of a unit is one unit however it is written.** `col t : s`
  (and `ms`, `min`, `h`, `d`) is a column of numbers, shown as `16.74 s` and squared to s²: it was refused. Such a
  number is the length of time it is wherever it meets one or a day (`took > 2s` of a column in ms, `開始 + 時間`),
  and a length of time is its seconds among numbers of units (`距離 / (終了 - 開始)` in m/s). A power is shown
  small, m², and `m2`, `m²` and what `m * m` comes to are the same unit (`9.8m/s2` was a unit named s2, and did
  not add to m divided by s twice). **So no unit's name ends in a digit**: `CO2` is read as CO to the second. In
  Excel a length of time is days: the formulas written say what makes the two the same, and a column whose
  parts are not known as it is written is written as values.
- `[book]` **A chart of lines or points over a column of numbers is drawn with each place where its number is.**
  Numbers at 0, 0.5, 1, 2, 3, 4 were drawn one beside the next, and a straight line bent at 1, without a word.
  **`kind scatter`** draws points, and `line COLUMN` under it a column as a line through them (a fitted line);
  `title "…"`, `xlabel "…"` and `ylabel "…"` say what the chart, its bottom and its side are of. In the preview and
  in the pictures a page is written out with. **What a book shows changes** where a `line` or an `area` has a
  column of numbers along its bottom whose steps are not all the same.
- `[book]` **`col NAME from "THE NAME IN THE FILE"`** names a column of a file by a name a formula can write, where
  the file's own cannot be (`長さ(cm)`, `unit price`, `1回目`): `col 長さ from "長さ(cm)" : cm`. `soro_inspectFile`
  writes these lines in its start, with the unit a name says in brackets; the findings that met such a name say
  what to write.
- `[book]` `var` and `varp` of a column with a unit are in the unit squared (m2 of a column in m), so that
  `sqrt(var(…))` is in the unit again. **What a book shows changes** where it shows such a variance (it was a plain
  number); one that adds it to a plain number, or compares the two, is told so (SR302).
- `[book]` **A calculator's functions**: `sqrt(x)` (its unit halved: the root of m2 is m), a power `x ^ 2` (before `*`
  and `/`; `-x ^ 2` is -(x ^ 2)), `pi()`, `exp`, `ln`, `log10`. Formulas of Excel too (`SQRT`, `^`, `PI()`, …).
- `[book]` **A number is shown with more than four digits after the point where four would say another number**: a
  small one with four digits that tell (0.00014, not 0.0001), one beside a round one with the digits that part it
  (0.99996, not 1). What a formula was made of (`soro_explain`, a check that does not hold) is said with ten digits,
  so that a calculator gets the same from it. **What a book shows changes** for such numbers; what it calculates does not.
- `[mcp]` `soro_solve`: one value of one equation that is not linear is looked for from close by the book's value (a
  root beside it was stepped over, and `infeasible` was said); where none is met it says `not found`, not that there
  is none. A condition between small numbers holds to a ten-millionth of them, not of 1: a root of 0.0000877 is
  written with seven digits, not four. `soro_explain` of a cell of a table that leaves rows out (`where`) gives its
  formula.
- `[book]` **Times of two zones in one table of several sources**: a column the book says is a `datetime` is looked
  at for its zones as one without a type is. Times written with `Z` in such a column stood beside times of `+09:00` by
  their own clock, nine hours off, and nothing said so. **A book's answers change** where it put such columns
  together (and one that added `+ 9h` by hand now adds it twice: take it out).
- `[book]` `countDistinct` counts apart what `=` does not call the same: the text `1` and the number 1, 1 円 and 1 ドル.
  A sum, an average and the like no longer add up two units after a sum of nothing.
- `[book]` A table of several sources whose first line is changed (a source more, the sources in another order) while
  the book is open is what it is opened anew: it threw, or read each source by another's formula. So is a cell that
  names a row by a key that is a mistake, when the table's key column goes.
- `[book]` Findings that say more, or less: a name a table of many columns does not have is answered with the names like
  it and the tables that have it, not all 401 columns; `\"` in a text with how a quote is written (`""`, `\x22` in a
  pattern); `where SOURCE.COLUMN` that is empty in the rows of the other sources with what to write (`?? false`);
  `col` written twice in a question with the comma.
- `[mcp]` `soro_solve` and `soro_editRows` write only in the folders the client works in, as `soro_proposeBook` and
  `soro_export` do: `soro_editRows` by the file it writes, which a book's `from` may put anywhere.
- `[book]` **`zone` is the clock of the whole book.** With `zone +09:00` at the margin, a time written with another
  zone (`…Z`, `…+01:00`) is moved to it as it is read, in every table: a log in UTC and one in local time are then
  the moments they are wherever their rows are held against each other (`after`, `before`, a difference), not only in
  a table of both. A `zone` under a table says what its times written without one are of; a book that says another
  moves them too (times counted from 1970 with them). **A book's answers change** where it says a zone and reads
  times written with another. A book that says none, with tables written in two zones, is told so (SR228), and
  nothing is moved.
- `[book]` A tag of a `format` read by how it begins, `[robot-request-id={id}]?`, takes an empty bracket at its place as
  that tag with nothing in it: passed over, the message of such a line began a line down. A table whose `where` names
  a mark is made after the table the mark reads. A length of less than a second is said to the nearest thousandth
  (`120ms`, `0.12秒` with the book's `spans`), and a length as a clock writes it is rounded, not cut off.
- `[book]` Rows of another table found by a time and by something of the row that asks, `first(log where line starts
  text around time within 1s)`, are looked for among the rows of that time, not all of them.
- `[mcp]` A book just written answers the next question without being calculated again, and an edit of it is made from
  the book as it was. A question of more rows than are shown says what to ask next.
- `[mcp]` `soro_inspectFile` reads a robot's log whose lines under the time begin with `[`. It says when lines with a
  time end in `{` alone, the JSON under them: by its first line every such row is `{`.
- `[book]` **`around ROW within 100ms`** in an aggregate: the rows no further than that from a row or a time, before it
  or after it (`any(update where 内容 has "canceled" around 時刻 within 100ms)`). It was written twice, with `after` and
  with `before`.
- `[mcp]` `[cli]` **A page as Markdown**: `soro_export` with `tab` (`soro export BOOK --tab NAME`) writes one tab
  alone, a page as Markdown with what it quotes put in, a table or a view as CSV; the answer gives the page as written.
  **Each chart the page quotes is written as a picture** beside it (`BOOK-PAGE.files/CHART.png`, and `.svg`), drawn as
  the preview draws it, and the page shows it over the chart's numbers. The preview's Export of a page writes them
  too. (The programs now carry SkiaSharp for this.)
- `[cli]` An option a command does not have is refused (`check --jsoon` ended well without JSON, `export BOOK --forc`
  wrote a file named `--forc`); `export` writes an `.xlsx` and nothing else; `--help`, `--version`.
- `[lsp]` Findings are sent with the version of the text they are of; a book closed while it is calculated is given up.
- `[lsp]` While a book is written out (a workbook, a tab), the editor goes on being answered too; what asks for that
  book meanwhile is answered when the export is done. In a page written out, the picture of a chart stands in the
  place of the line that said it was a chart, its numbers under it.
- `[lsp]` While a large file is saved, a `solve` runs or a CSV file is written as a workbook, the editor goes on being
  answered: a book typed in, another file's grid, the server told to end. What is asked of the file being saved waits
  its turn. A book typed in while it is solved is not written to: solve again.
- An export beside another no longer says, now and then, that a file Soro wrote was made otherwise.
- `[book]` A cell read while a table's column of times is looked for no longer keeps what it was only meanwhile: a
  column that asks `after` of a table made from its own said "depends on itself" in some rows, by the order the tables
  were written in. A pivot of a table that was made from the pivot for a while has its rows again once that is undone.
  A pivot that names a column twice in `rows`, or in `rows` and `across`, is refused. A table whose key is of the
  table itself (`col 科目 : 科目表` under 科目表) no longer says its keys are repeated.

## 0.2.0

Logs, mostly: twenty-seven more trials of reading real ones (a robot's, Windows' own, a game client's) each left
something a book could not say, or said wrong without a word. And a book that is typed on now stays what it would be opened anew.

- `[book]` **What began and what ended**: `pair NAME from TABLE` makes a row of each beginning with its end
  (`by`, `time`, `start`, `end`; one that did not end has no end, and `end.COLUMN` reads the row that ended it).
  `gap BEFORE to AFTER over usual` under it makes a row of each silence of a writer. `during ROW` is the time such a
  row stands for (`count(log where level = "Error" during job)`), `during ROW to next` until the next begins.
- `[book]` **After, before, within**: `first(log where … after ROW within 2min)`, `count(log before 開始)`,
  `sum(ms after 開始 before 終了)`, in any aggregate and at the end of the `where` of a table, a pivot or a question.
  A row is said by a mark, a column of the row that asks, or its place (`after "Robot0.log:37245"`).
- `[book]` **More logs are read as they are written**: columns of a width in a `format` (`{発信:6}`), a time in any
  writing (`{時刻:datetime MM/dd/yyyy HH:mm:ss}`), times counted from 1970 (`: datetime unixms`), a log written in
  sections (`begin`, `find`, `end`: a section a row, and `table 行 from 節 lines "^!!!"` its lines as rows of their
  own, each with its section's columns), `from "*.txt" except "cef_log*"`, folders by name
  (`folder inf "C:/Windows/INF"`, `from inf "setupapi*.log"`). Files written over the same hours are put together
  by time; the zones of several sources are made one; a row too long to keep whole is searched whole, from its file.
- `[book]` **A page holds what it claims against the data**: `{{ check EXPRESSION }}` is ✓ or ✗ where the
  sentence stands (`{{ check count(errors) = 0 show "件" }}`: `0 件 ✓`), `{{ check NAME }}` a check of the book by
  its name. A page quotes a chart (`{{ trend }}`, drawn there), a question that groups, and the rows about a moment
  or a mark. A length of time reads as a sentence says it (`5min 24s`; `times "…"` and `spans "…"` at the margin say
  how). A number, a time or a length typed into a page by hand is pointed out: typed, it does not follow the data.
- `[book]` **More to ask of rows**: `any(TABLE where …)` and `all(TABLE where …, CONDITION)`,
  `first(TABLE where … by COLUMN)` (the row that holds what this row holds), `first(TABLE sort COLUMN desc)`,
  `has any (…)` and `has all (…)`, `内容 line has all (…)`, `bracket(text, 2)`, `find(text, "FORMAT")`,
  `leftOf`, `rightOf`, `matchAll`, `matchCount`, `above("PATTERN")`, `hex()`, `mod()`, `secret()`, `lineCount()`,
  `series()`, `.week` and `every week`. Levels of a log are compared by how grave they are (`重さ >= "Warn"`).
- `[book]` **`mask secrets` at the margin** hides what looks like a secret wherever the book is shown: its tables,
  values, texts and findings.
- `[book]` **A finding carries the change that rights it** (a quick fix in the editor), and says more of what was
  meant: the formula it took the line for, the names there are, the source that lacks a column.
- `[book]` **A book typed on is the book opened anew.** What was calculated before is used again only where nothing
  it found has changed, and several things it found were not counted: a name nothing had and then something has (a
  formula typed halfway and finished left "unknown name" on every column that read it), a column that comes to hide
  a value, a table that comes to have a key, the columns a table quoted whole shows, a check a page claims by its
  name (the page said ✓ after the check failed), `total` under a filtered preview, a file that was not there when a
  server read the book. Edits at random, each held against the book opened anew, now run with the tests.
- `[book]` **Faster where every row asked every row**: an aggregate under a condition in a column
  (`count(where price > floor)`: 14 seconds over 5,000 rows, now counted once), a condition with an average in it,
  `after`, `before` and `during` asked for each row, a column held equal to, over or under what another table's
  row holds. Seconds over 4,000 rows are tens of milliseconds, and grow with the rows, not with their square.
- `[grid]` **The preview lists its tabs** where a book has more than fit. A named bookmark shows its name by its
  row and is renamed from its menu. A double click on a column's edge fits every column selected. A file another
  program wrote meanwhile is not saved over; a character the file's encoding cannot write is refused; a file whose
  lines end with CR alone is read.
- `[ai]` **A log is looked at in two steps**: `soro_inspectFile` on a folder gives its files by their kinds and a
  book to start from that reads them all (a log's `format`, its pairs, its sections), and `TABLE overview` says who
  wrote when, how often, the silences, the levels and the commonest lines. A question groups with `having`, sorts
  by a name it shows, adds columns of its own (`TABLE col n = len(内容) show …`), and says what it did not look
  through. `soro_proposeBook` answers with what changed, not the whole book, and does not put a whole text over a
  book it has not read. The guide has a part for logs alone (`tasks:logs`).

Answers that change in a book written for 0.1.0:

- A pivot by two or more columns: a combination no row stands behind is no row wherever the pivot is read by its
  rows (`count(PIVOT)`, a table or a pivot made from it, its sheet in Excel). By its key it is still there, as zeros.
- In a pivot, a window or an aggregate inside an aggregate (`max(next(時刻) - 時刻)`, `count(where 金額 > avg(金額))`)
  is of the rows of the group, not of the table.
- A `format` that names a column twice, or reads no line of its file, is an error (it joined the two, or made rows
  of text, without a word).
- A table that reads a file and chooses rows of it (`where`, `sort`, `top`) reads the file as its `day`, `level`,
  `zone` and `rest` say.
- Levels sort by how grave they are; lengths of time by how long; a quote of one value stands in its sentence, not
  as a table of one cell.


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
