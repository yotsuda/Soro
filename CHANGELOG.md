# Changelog

Notable changes to Soro are recorded here, newest first. Release notes are taken from this file:
the topmost section is the version being tagged, and the release workflow attaches that section
to the GitHub Release as it is.

## 0.4.0

For technical support: a customer's logs, from the zip to the answer
([docs/SUPPORT_LOGS.md](https://github.com/yotsuda/soro/blob/main/docs/SUPPORT_LOGS.md), in Japanese too). The extension carries the `soro` command, and a zip
right-clicked is a book that reads it. What twenty-one readings of logs with 0.3.0 found, a code review and an audit of the
guide: the rows a time is in (`at`, `during`, `before`, `after`, one half-open interval each row), runs and silences
(`runStart`, `gap usual`), the claims of a page told when they may say less than their sentence (`✓?`), and many ways
that took rows times rows made fast.

**A book is written one way.** Many things of a book are written otherwise than in 0.3.0, and the earlier way is
refused with the one to write in its place: the row that asks an aggregate is `this`, a mark
by a condition is `mark where …`, a list after `has` says `any` or `all`, the row of the largest is `largest(…)`, a time
takes the zone written after it, a text with a quote in it stands between backquotes, a code in hex is compared without quotes, a column of one source of several
begins with `of`, whether a cell holds nothing is asked with `is empty`, `note` and `book` take their words in quotes,
a condition by a name is a `subset`, a file stands in quotes (a name alone is a table), a unit is said before it is
written (`unit 円`), how the whole book is stands under `book`, a test has a name before its words, and a chart
says its kind and its columns, and its title after its name. Some answers change without a word: see
`after` a row of a pair (now after it ended) and `or` over empty cells below.

- `[books]` **`file()` says two files of one name with their folders** (DESIGN §11.524). `file()` was the name alone,
  so the `Robot.log` of two machines' folders were one file to `by file`, `same file`, `prev(… by file)` and
  `countDistinct(file)` (73 files counted as 72), where the place of a row told them apart. It says a file as the place
  does: by its name, or, when the book reads another file of that name, with as many of its folders as tell the two
  apart (`Server1/Robot.log`); `at` is `file()`, `:`, `line()`. The name is by all the files the book reads, whichever
  table reads them, and they are found before any table is made: a table made before another no longer says a place
  without the other's files (`col place = at` read while the tables were made). A condition that compares with the
  name alone, `file = "Robot.log"`, is told that it finds none of them, with what does (SR330). **Answers that change,
  where nothing was said**: in a book that reads two files of one name, `file()` of their rows, and so the groups,
  counts and rows before and after by it; `file = "NAME"` and `file starts "…"` of such a file hold for none of its
  rows (said). A file whose name no other has is said as before. Found on the way: a table whose files may not be
  there, `table helm? from …`, with a `where`, a `sort` or a `top` under it was an error (SR222) when they were not;
  it is a table of no rows, as without those lines.
- `[books]` **A column of a format runs to the text written after it, and a find takes a line to its end** (the 137th
  reading, of Steinberg's logs; DESIGN §11.523). `find(message, "Cubase Pro Features{_}|Exp: {}")` was empty on every
  row, with nothing said: a column without a type ran to the first letter of what is written after it, `|`, and the
  text has a `|` before its `|Exp:`. It runs to the first place the whole of that text stands, as far as its first blank
  (one letter: as before). And what a line says to its end was not to be had by a find, `{}` being a word (`Tuesday`
  of `Exp: Tuesday Tue Dec 29 14:22:21 2026`): a find that ends in `{:text}` takes the rest of the line, as the last
  column of a `format` does. **Answers that change, where nothing was said**: a `format`, a `find` or a `start` with
  a text of two letters or more after a column reads the lines where the first of those letters stands in the column
  too; they were lines not read (of a find: empty). The guide's first part of logs counts the files read by
  `countDistinct(all.path())`: by `all.file` two files of one name in two folders were one (72 of 73).
- `[books]` **A row of a text of columns at fixed places is named by its line of the file** (DESIGN §11.522). A table
  with `widths` named its rows by the lines of the rows it kept: under a line that rules the names off (`------  ----`)
  and after an empty line, the row on line 3 was `stock.txt:2`, and `at`, `line()`, a finding's place, the lines an
  export gives as evidence and where a click goes were that many lines above. The line each row was read from is kept
  beside the rows, as of rows of JSON. **Answers that change, where nothing was said**: the places of the rows of such
  a file, and the row `mark at "FILE:N"` names (line N of the file).
- `[tools]` **A file looked at says a cell by the line the book names its row by** (the 136th reading, DESIGN
  §11.521). `soro_inspectFile` and `soro inspect` counted every row as of a CSV file, whose line of names is 1: of
  rows of JSON, which have none, each cell was said one line below itself ("seem to hold a JWT (the first: line 1523)"
  of the row a book names `history.jsonl:1522`), and a row after a blank line or after a cell of several lines was
  off by those. The line said is the one of the file, the place a book and `mark at` name. Of a sheet of Excel and a
  table of a database, where the lines were left out for being wrong, the row is said: `1 empty (row 7)`.
- `[books]` **A pair of `gap … over usual` that keeps no row says what `usual` came to** (the 135th reading, DESIGN
  §11.520). Of a check that runs every hour, long was twenty hours: the pair had no row, the mark of its longest was
  "finds no row" (SR254), and the measure was learnt from an overview asked beside it. With that SR254, on the pair's
  line among the tables and before the answer of a question that names it: "no time between two rows of 'scheduled'
  is `over usual`: 1h passes between them as a rule (the median), long is twenty times that, 20h, and the longest is
  2h, after …log.bak:10094", and the line that says a length, `gap since to until over 90min`. Of rows too few to
  have a usual time, that. No finding of its own: a pair with no silence is an answer.
- `[guide]` The first part of logs says a code in hex is compared as a number, unquoted, however it was read (it
  said so of `{hr:hex}`; `bracket(message, 2) = "0x0"` was written, and refused with the way to write it).
- `[books]` **A pivot with `top` has the rows `top` leaves** (the 134th reading, DESIGN §11.519). `top` under a
  pivot was how many rows it is listed with, and a formula over the pivot had every group: `count(warnTop)` of a pivot
  shown as 10 rows said 181 in the sentence over it, `sum(warnTop.n)` was of them all, `last(warnTop)` of the tenth,
  and a table made from it had the 181. One meaning, as `sort` has: whatever reads the pivot from outside (a formula
  that names it, a row by its key, a table, a pivot, a subset, a join, a compare or a fit made from it, a check under
  it, its sheet in a workbook) reads the rows `top` leaves; a row it leaves out, asked for by its key, is said so.
  The pivot's own columns are calculated before any row is cut, of all its groups (`col share = n / sum(P.n)` is the
  share of them all). **Answers that change, where nothing was said**: every formula over a pivot with `top` that
  counted or added up its rows, a table or a pivot made from one, a join to one; a check under one no longer speaks
  of rows the pivot does not list, nor, under a pivot by two columns, of a combination no row stands behind.
- `[books]` **The finding of secrets counts what `secret(…)` finds** (SR227, the same reading): it looked at each
  cell as a row keeps it, and a section of a log whose token stands past the 500 characters kept was not counted, 46
  rows in 1 file beside a `subset … where secret(message) is not empty` of 47 in 2. A cell that was cut is read whole
  from its file where what is kept of it holds none.
- `[books]` **`where` on the line of a table is told where it goes** (the same reading): `pivot updates from setupapi
  where title = …` was "write: pivot NAME from TABLE", and `table long from quiet where length > 3d` "after `from`, a
  table by its name or a file in quotes", read as "no table is made from a pair". Both, and `sort` and `top` so
  written, of a table, a pivot and a pair, are told the two lines to write. And the number of a section within a
  section of a page, `### 4.1 …`, is no number typed (SR268), nor is `4.1` said again in the words.
- `[books]` **A log its writer holds open is read to the length it has** (the 132nd reading, DESIGN §11.517). On
  Windows a folder lists a file with the size and the time it had when it was last closed: a log a running program
  writes was listed hours short, one written anew since the program started with no length. A table read such a file
  up to that length (not its last lines, or none) and did not read it again as it grew, and `soro_inspectFile` of the
  folder called it empty and left it out of the book it started: 11,000 lines of a kind were missing from a count, and
  the page's check, which added up the same rows, held. Each file a folder lists is asked itself for its size and
  time now. **A book's answers change** where it reads a file some program holds open: it has more rows.
- `[books]` **Kinds that hold the same rows are told** (SR329, the same reading): subsets beside one another with an
  `others` after them read as the kinds of some rows, and nothing kept two from holding the same row (`subset cefOther
  where source = "cef"` beside `subset pixelFormat where source = "cef" and …`): eleven counts added up to 1,389 more
  than the rows. Told with the two, how many rows they both hold and the first of them, by how much the counts go
  over, and what the later of the two writes, `and not pixelFormat`. Subsets without an `others` are conditions by a
  name and are told nothing. And some rows of a table written as a value, `value late = runs where …`, were
  "unexpected 'where'": told the subset to write under the table, and the count as a value.
  Every pair of kinds that hold the same rows is said, with its rows and the first of them, and for each later kind
  the line to write, `subset lost where … and not pixel and not js` (the 133rd reading, DESIGN §11.518: of four pairs
  one was named and the others a number, and the book was read twice to find the last); written as said, each row is
  left to the first kind that held it. The guide's first part of logs says it under its example.
- `[books]` **What a refusal says of where to go** (the 131st reading, DESIGN §11.516): a line of a table written at
  the margin (`subset started from all where …`) was "unknown keyword"; it is told what it is a line of, and a subset
  the line to write under its table. One of two values written `a ? b : c` is told `if(CONDITION, A, B)`, and the pivot
  whose `rows` could not be read is no longer said to need `rows` beside it (SR225). A name that is no column and is
  a function of a row (`all.file`, `where file = …`) is told the function and its column, `col file = file()`; the
  book `soro_inspectFile` starts a folder with has that column in its table of all the sources, as the guide's
  `countDistinct(all.file)`, `same file` and `by file` read it. The guide's first part of logs says that `has` finds a
  text in any case.
- `[books]` **Files whose headers differ are read by the names of their columns** (DESIGN §11.515): `table t from
  "exports/*.csv"` whose files do not name the same columns (a later version writes one more, another has them in
  another order) was refused (SR221). With `col NAME?` under the table for each column not all of them have, they are
  one table: its columns those of all the files, a cell empty where a file has no such column, a row named by its line
  of its own file as ever. A cell of a file whose header is not the table's is not written from the book (its rows are
  deleted all the same); without the `?`, SR221 as before, saying the line to write. And two ways of writing one level
  (`lv = "INFO"`) are told with the column's type too, `col lv : level` (§11.514).
- `[editor]` **Solve in the editor writes nothing when there is nothing to write** (DESIGN §11.515): a comparison that
  was never true (the compiler said so, CS0472) let the values tried come back as edits of the book where the solve
  had none to write.
- `[tools]` **The bench stops at a book it cannot read** (DESIGN §11.514): since units are said before they are written
  its books of names had a line out of place and calculated nothing, a line under each figure saying so; the figures
  are of whole books again, held against the version before the grammar changed (none slower), and CI runs it on a few
  rows.
- `[Excel]` **A fit of some of the rows is formulas in the workbook too** (DESIGN §11.513): the parts of a `fit` under
  a `where`, of the line of one value of a `by` column (`byDevice["A"].slope`, and `byDevice[device].at(x)` on a row)
  and of a table with an empty x or y were written as their numbers; they are `SLOPE(IF(…),IF(…))`, `INTERCEPT`,
  `CORREL`, `RSQ` now, the points picked by a condition, and the errors `STEYX` over the spread of x (`LINEST` takes no
  such thing). Held against Excel itself. A weighted fit, and one of formulas, are numbers as before.
- `[Excel]` **`percentile` is a formula in the workbook** (DESIGN §11.512): `percentile(took, 95%)` was written as its
  value ("'percentile' has no formula here"), alone among the aggregates that pick a value. It is Excel's `PERCENTILE`
  now, what it is of picked as `MEDIAN`'s rows are (`where`, `same`, a pivot's row and cell), and the part of a hundred
  may be a formula of the row (`this.share`). Found holding `rank`, `cumsum`, `percentile`, `countDistinct` under a
  condition and the parts of a `fit` against Excel itself, which agree wherever the book has an answer.
- `[Excel]` **The least and the most of texts, and of no number at all, are the book's in the workbook too** (DESIGN §11.511):
  `min(t.word)` of a column of texts was written `MIN(t[word])`, which is 0 in Excel where the book says the first in
  their order (`max` the same, in a pivot too, and `min(a, b)` across a row of texts was an empty cell there): they are
  written as values now, with a note. And of a column with no number in it, `min`, `max` and `median` are nothing in the
  book: Excel said 0, 0 and `#NUM!`, and says nothing now (`IF(COUNT(…)=0,"",MIN(…))`). Found holding the answers
  of §11.510 against Excel itself, which agree: `countNumbers` of lengths of time, down a column and across a row.
  **Fixed** beside it: a value whose type is a table's name (`value r = 0.5 : 月次`, refused) stayed as it was, in an
  editor, when the table was renamed and the name became a unit's, and the other way: the value was taken from the
  version before by its lines alone.
- `[books]` **A text of no letters is no value where an aggregate reads it off a formula either** (DESIGN §11.510):
  `count(t.tag ?? "")` counted every row and `countDistinct` the `""` for one more, where `col z = tag ?? ""` and
  `count(t.z)` counted the rows that hold something; so of `first`, `last`, `only`, `min`, `max`, `prev`, `next`, the
  aggregates of a pivot and those across a row (`min(tag ?? "", "b")` was `""`). One formula is one number now,
  wherever it stands. `countNumbers` counts what `avg` takes: a length of time is one (a column of them was 0 numbers,
  and across the row too), and across a row a text is none (it counted whatever was there). **Answers change**: an
  aggregate or a window of a formula that gives `""` (to count every row: `count(TABLE)`), `countNumbers` of
  lengths of time, and across a row of texts.
- `[AI]` **`solve`, `scenario` and `test` are a part of the guide of their own, `write:whatif`** (DESIGN §11.509):
  `write` keeps the two headings and says where they are, as it does of what logs and measurements need, and is
  some 61,000 letters where it was at its bound of 68,000; `tasks:estimate` names the part. **Fixed**: `soro_solve`
  and the editor's Solve wrote the number found on the first line alone of a value written over several
  (`value price = (` and `5万円) : 円` under it): the line under it stood on, and the book was not read any more,
  while the answer said `found`. The value is written on one line now, with its type and its note.
- `[books]` **What is wrong within a statement written over several lines is said where it stands** (DESIGN §11.508):
  on the line its letters are on and at them (`line 7 col 10`), where it was said on the statement's first line by its
  place in the statement on one line; a bracket never closed, at the end of its last line. **Refused now**: a second
  `note` under one thing (a table, a column, a subset, a chart, a fit, a view, a scenario, a test, a solve, the book):
  it took the place of the first without a word, and under a subset, of the table's own. `avg(x weight w)` says of
  what it does not take what `avg(x)` says. The label `"合計は 1000 円"` over `total = 1000円` is no longer told that
  it types 1000 of the data (SR290 took only the units of time for a number the formula writes). `5コマ > 3h` of a
  unit that is so much time (`unit コマ = 90min`) is told `(5コマ in min)`, and `12h - 9h : コマ` is told `in コマ`.
  In the editor: the light bulb that makes a condition a subset, and the hover of a formula, on the lines a statement
  goes on over too; what is offered on a line under one that opens a bracket of its own knows the whole statement.
- `[books]` **A number turned into another unit comes out even where it is even** (DESIGN §11.507): `36km/h in m/s`
  was shown as 10 m/s and was not equal to `10m/s`, and so `1200円/ダース in 円/個` and any unit under the line that is
  so many of another by a number whose inverse is no decimal (60, 3600, 12, 7): it is multiplied first and divided
  once. A unit too many of another for a number (`1Gm4 in m4`) is said (SR304), where it ended the calculation.
  Two numbers of one kind in two units, added or compared (`1人年 + 6人月`, `1m = 100cm`), are told the `in` that
  makes them one. **Answers change**: `list(id sort took)` lists the rows whose `took` is empty too, last, as a
  table's `sort` does (they were left out without a word); `avg(price weight qty)` leaves out a cell an `exclude`
  leaves out, as `avg(price)` does (it said the value is empty). **Refused now**: a line that ends within a text
  and goes on (`f("a,` over `b")` was read as `f("a, b")`). A `)` set under the line that opened its bracket is told
  where it goes; a pivot changed from the preview finds a `col` written over several lines; the type of a `col NAME?`
  is set from the preview on its own line.
- `[books]` **A `note` under a `subset` says what the subset is** (DESIGN §11.506), shown under it where the book is
  read back. A function that is none is offered those its name begins first (`countn`: `countNumbers`, not `count`);
  `list(x, ";")` and `list(x last 2)` are told what `list` does; a unit named as a number's 万, 億 or 兆 and a unit
  is as many of that unit (`unit 万円 = 10000円`, for a sum `in 万円`), and is refused otherwise.
- `[books]` **A chart's title stands after its name: `chart curveChart "Calibration curve" from curve`** (DESIGN
  §11.505), as a page's, a test's and a scenario's words do: called by its name, shown by its title. It was a line
  under the chart, `title "…"`, which is no line of a chart now.
- `[books]` **What is written where it does not stand is said with where it does** (DESIGN §11.504: books written
  from the guide alone after the review of the grammar). A type before the formula (`value budget : 円 = 450万円`,
  `col b : 円 = a * 2`) was "is not a name" and "is not a unit"; a `note` under a `subset` was told how a `col` is
  written; a formula that goes on over the next line with no bracket open, two
  units no line turns into one another (it said `unit 円 = 20人日` whatever the two were), and a long text refused
  (told both to send it whole again and to fix it by `edits`) each say the one thing to write. The guide has `y *`,
  and says `mask secrets` for logs stands under `book`; `in` of a question takes a test by its name.
- `[books]` **A unit is said before it is written: `unit 円`, `unit 人月 = 20人日`** (DESIGN §11.489, of a review
  of the grammar). A unit was any name: `col fee : 園` beside `: 円` was a second unit and said nothing until the two
  met in a sum, and what was written for a type that is none, `: integer`, `: string`, `: level`, was a unit of that
  name, its column numbers of it. A unit of the book's own is now a line at the margin, `unit 円`, and one written
  without it, after a number, after `in` or as a type, is refused with the line to write (what another language
  calls a type, with the type of Soro it is). Soro knows the SI's units with their prefixes, the litre and the
  words of time as before: they need no line. With how many of another one of it is, `unit 人月 = 20人日`,
  `unit knot = 1852m/h`, `in` turns it (`effort in 人日`, `rate in 円/人日`): there was no place to say that. A book
  used brings its units. The start `soro_inspectFile` drafts and a type given in the preview write the line.
  **Every book that writes 円, 人日, 件 or any unit of its own needs its `unit` lines.**
- `[books]` **A value says its type after its formula, as a column does** (DESIGN §11.489): `value g = 4 * pi() ^ 2 /
  slope : m/s²`, `value people = 3 : int`. What the formula comes to is held to it and not changed; a solve and a
  scenario that write another number into the line keep it. And `countn` is `countNumbers`, named as
  `countDistinct` is: **a book that writes `countn` is refused.**
- `[books]` **A weighted average: `avg(price weight qty)`** (DESIGN §11.495, of the same review). Each row counts
  for as much as its weight, `weight` straight after what is averaged, then `where`, `same` and the rest as ever
  (`avg(price weight qty same shop)`, a pivot's column, `… by item sort month last 3`). It is of the unit of its
  values; weighed by lengths of time it is the average over the time (`avg(load weight took)`). A value or a
  weight that is empty is said, and a weight under nought refused: `sum(price * qty) / sum(qty)` took the weight of
  a row with no price into what it divided by, without a word. To Excel a formula, of two columns.
- `[books]` **The values of a group in one cell: `list(version)`, `listDistinct(file)`** (DESIGN §11.499). Every
  value the rows hold, or each once, a comma between, in the order of the rows or of a column (`list(id sort took
  desc)`); empty cells are none of them. Which versions a run had, the files of a failure, beside its count in a
  pivot's row: there was `countDistinct` for how many and `first` or `only` for one.
- `[books]` **A page says how a solve stands: `{{ solve allocation }}`** (DESIGN §11.496). What it makes large or
  small and a ✓ where its conditions all hold with the values written; a ✗ and the first that does not, both its
  sides as they stand (`✗ (470万円 > 450万円)`), where one does not, with a finding (SR264). It is counted with the
  claims of the page. A solve was the one thing with a name a page could not quote, and its conditions were written
  a second time as checks. Asked as a question, `solve allocation`, each condition with its sides.
- `[books]` **`note "…"` under a solve, a scenario and a test** (DESIGN §11.497), as under a table: what is asked
  and why (said with the solve), what the scenario is for (with the table `scenarios`), why it is tested (where
  the test fails).
- `[books]` **A `round` that changes no row is said (SR328)** (DESIGN §11.498). `round(amount, 10)` keeps ten places
  after the point, and of whole 円 changes nothing: the column was a copy of the one it was to round, where
  `round(amount, 100)` was refused and told the step. Said where the places are ten or more, or every number
  whole, with the step that was meant: `round(amount, 10円)`, of a plain number `round(score / 5) * 5`.
- `[books]` **A line taken out from under a chart is taken out of the chart** (DESIGN §11.501). With `error`, `xlog`,
  `ylog` or `bins` taken out in the editor, the preview kept the bars of how far off, the axis in powers of ten and
  the bins until the book was opened again; and `kind bar` taken out was not said to be missing. Found by random
  edits.
- `[books]` **`level` is a type of a column** (DESIGN §11.489): `col severity : level` reads the cells of a file's
  column as `level()` writes one (INFO, Information and I are Info), as a format's `{level:level}` does, and they
  are compared by how grave they are. It was read as a unit called "level".
- `[books]` **How the whole book is stands under `book`, and the clock a file is written by is `written`** (DESIGN
  §11.490, of the same review). `zone`, `times`, `spans`, `weekend`, `holidays`, `colors`, `style`, `readonly` and
  `mask secrets` were lines at the margin, among the heads of blocks, and three of the words stood under a table too:
  which a line was of, the indent did not say. They stand under `book` now, beside its `note`; the margin keeps what
  has a name (`folder`, `use`, `unit`, `value`…). And `zone` under a table that reads a file was two things, the
  clock its times are written by and, in a book that said no `zone`, the clock that table told by. The first is
  `written +00:00` under the table; the clock every time is told by is the book's `zone` alone (a table of several
  sources keeps its own). **A book that says these at the margin, or `zone` under a file's table, is refused with
  the line to write. A table that says `written` and holds times that write a zone, or count from 1970, in a book
  that says no `zone`, is refused (SR228): its `zone` moved them without a word, and the book says the clock now.**
  The start `soro_inspectFile` drafts writes them so, and the preview's colors and style of charts.
- `[books]` **A test, a scenario and a page are asked for by a name and shown by words** (DESIGN §11.491, of the same
  review): `test plan "the profit as planned"`, `scenario good "sales up 20%"`, `page findings "What we found"`. A
  test was its words alone, and asked for by them (`in`): put right, they were another test. The words are what the
  report says of a test, what a scenario's column is headed, what a page's tab and its HTML or Word document are
  called. **A test of several words is refused with how it is written now** (`test NAME "the words"`); one word is
  its name as before.
- `[books]` `[editor]` **A page says on its line what is written out with it: `page findings attach sources,
  evidence`** (DESIGN §11.491). The footnotes of what each number was worked out from, and the rows the page rests
  on, were two settings of the editor and two flags: who wrote the page out changed what was in it. **The settings
  `soro.export.pageSources` and `soro.export.pageEvidence` are gone**; the flags of `soro export` and of
  `soro_export` add them for one writing.
- `[books]` **A chart says its kind and its columns** (DESIGN §11.491): `kind bar` and `y COLUMN, …` under it, each
  said. Without `kind` it was bars, and without `y` every column of numbers the table had, so a column added to
  the table was a series more without a word. `y *` says every column of numbers, for a pivot spread `across`
  whose columns are what the data has. **A chart without `kind` or without `y` is refused, with the columns there
  are to name.** A pie says what is below 0 and has no slice (SR233).
- `[books]` **`col NAME?` under a table that reads files** (DESIGN §11.492): the file's column of that name, empty
  where the file has none, as under a table of several sources. A column one version of a file writes and another
  does not was an error (SR205) for the one, and each version needed its own book.
- `[books]` **A line that ends with a bracket open goes on over the lines under it** (DESIGN §11.493): those indented
  further, to the one that closes the bracket, a comment on each if it has one. A long `if(…)`, or the list after
  `in (`, stood on one line of hundreds of letters. Nothing else goes on to the next line: an operator at the end
  of a line does not. A scenario and a test give such a value another number as any. A change from the preview
  (a column renamed, hidden, given a type, deleted; a line added under it) is made of such a statement where its
  letters stand, and the statement stays on its lines with their comments (DESIGN §11.503). F2, Ctrl+click and
  the places a name is said find a name on whichever line of such a statement it stands (a column's was not
  found on the lines a formula under a table goes on over).
- `[books]` **Three things a book edited took wrongly from itself as it was before** (DESIGN §11.494): open in an
  editor, or kept by the MCP server, a book showed what the same book opened anew does not. A pair whose `run` or
  `gap` line was taken away and put back had no rows. A table sorted or filtered by a column it calculates itself
  (`col 金額 = 数量 * 単価`, `sort 金額 desc`), the column taken away and put back, kept the order without it and
  "no column '金額' to sort by". A table joined twice by one name (already an error, SR240) had the cells of the
  one join in the columns of the other: **the second join of a name now joins nothing**, and so does one of a table
  that the table this one is made from joined by that name already (`join T as NAME` joins it).

- `[books]` **The `sort` of a table puts times in the order `largest` does** (code review of 2026-12-27, DESIGN
  §11.488): a column of numbers in ms beside numbers in min went by the numbers as written, 60,000 ms over 3 min,
  and `top 1` kept another row than `largest` names; a length of time beside a number went by their letters. By
  their seconds now. **The order of rows changes**, and with `top` the rows kept, in a table sorted by such a column.
  And lengths of time are added up, by `sum`, `avg` and `cumsum`, with the sum of no rows among them.
- `[editor]` **A book not saved yet is changed where it is open** (code review of 2026-12-27): a rename, the fix
  of a finding and a change made in the preview named the file the book is to be saved as, which is not there yet.
- `[mcp]` A call kept from files in more than sixteen folders says that calling again asks about the rest; and a
  picture of a page that is no longer quoted is not taken away where it is a file the book reads.
- `[books]` **A table under a sentence that counts fewer rows than the table is of is said** (SR327, Soro-Lab
  r130, DESIGN §11.487): "NU1801: {{ count(feed where first has "NU1801") }} lines. By day:" over a pivot of all of
  `feed` read as that count told by day, and the table's numbers added up to another, 743 for 722, with nothing
  wrong in either and nothing said. Said where the line ends in a colon, its last quote counts rows, and the pivot
  on the next line is of those rows and more.
- `[mcp]` `[cli]` **A `find` that found nothing says which of its words the rows do not hold** (Soro-Lab r130): a
  question grouped by `find(first, "source {}+")` said the key was empty on every row and no more; it says now that
  725 of the rows hold `source ` and none a `+` after it, and that what a format writes beside `{}` is read as it
  is written. And `by file` of a table with no such column is told `by file = file()`.
- `[books]` **A length of time and numbers in s, ms, min, h and d are put in one order** (DESIGN §11.486): `<`
  held one against another, and `min`, `max`, `rank`, `smallest`, `largest`, `sort` and a window's `sort` said
  "cannot compare" of a column holding both, or of numbers in two units of time (`min(ms, minutes)`). They are in
  one order now, by their seconds. And a number beside a length of time is compared as it is, not rounded to 100 ns
  first: `=` had a third of a second the same as `0.3333333s` where `same` and a pivot had two. To Excel, what picks
  the least or the most of two kinds of time is written as values.
- `[books]` **The sum of no lengths of time is no time at all** (DESIGN §11.486): `sum(took where …) < 5min` was
  "cannot compare a plain number with a length of time" on the day no row was left to add up, and `began + sum(…)`
  could not be done. A sum of no rows is held against a length of time, and added to one, as a length of nought.
- `[books]` **The least and the most of a row's values are one of them as it is** (DESIGN §11.486): `max(took, limit)`
  of a length of time and a column in s came to a number in s on the rows where the length was the larger. It is
  the length, as the `max` of a column's cells is the cell.
- `[books]` **A number in ms, min, h or d is the length of time it is wherever values are told the same** (code
  review of 2026-12-26, DESIGN §11.485): `1000 ms` of a column typed `: ms` was the same as `1s` to `=`, and another
  value to `same`, to the rows of a pivot and to `countDistinct` (a number in s alone was one with the length). And
  two numbers of time in two units are compared as what they both are (`ms = minutes`, `ms < s * 2`: it was "cannot
  compare"); they are still not added (`in` says the unit). **Answers change** of a book that groups or matches by
  a column holding both.
- `[books]` **What cannot be compared is said whichever row comes first** (code review of 2026-12-26, DESIGN
  §11.485): a nought of no unit yet (the sum of no rows) agrees with a number of any unit, and stood for its whole
  column where it came first: `count(T where run > this.limit)` then counted a plain 5 as over `1 m`, and `rank`,
  `smallest`, `min`, `max` and a window's `sort` put plain numbers and numbers in m in one order; with another row
  first, each said they cannot be compared (SR303). They say so now in any order.
- `[mcp]` **A file outside the book's folder is asked about before it is said the user did not allow it** (code
  review of 2026-12-26): a call that writes in two folders asked about the first, and of the second answered "the
  user did not" with no question put. It asks again for what it is kept from next. The question names the folders a
  yes opens, and that what is under them goes with them, and a yes opens those of the files it names and no others.
  A yes to replacing a book unread is to that book as it stood, told by its bytes (it was by its lines and the
  minute), and the question says where a link leads; it said "Nothing of it is kept" of a book a copy is kept of.
- `[export]` **The pictures of a page are written over no file the book reads** (code review of 2026-12-26), as the
  page itself is not, whoever says `overwrite`.
- `[release]` **A release waits for the extension's own tests** (code review of 2026-12-26): its types, its unit
  tests and the run in a real VS Code, which a tag did not wait for.
- `[editor]` **Over a page's line: what it quotes, whether its claims hold, and `Export…`** (DESIGN §11.481):
  `12 quotes · ✓ all 3 claims hold`, `⚠ 1 not answered`, `✗ 1 of 3 claims does not hold`, or `quotes nothing of the
  book`; pressed, the page's tab is shown. `Export…` beside it writes that page out (Markdown, PDF, Word, HTML)
  without going to the preview first.
- `[editor]` **SR283 has a fix** (DESIGN §11.484): a condition written out where a subset of the table says it
  already (`count(where status = "failed")` beside `subset failed where status = "failed"`) is said by the subset
  from the light bulb, `where failed`: on that line, or on every line that writes it out.
- `[editor]` **Where a name is said, and a condition made a subset** (DESIGN §11.484): with the cursor on a name (a
  column, a value, a table, …) the places the book says it are marked, and Shift+F12 lists them: what F2 would
  change. And the light bulb on the condition of an aggregate, `count(jobs where status = "failed")`, makes it a
  subset of its table (`subset failed where status = "failed"`) and says it by that name wherever the book writes
  the same condition: `count(failed)`, `sum(jobs.seconds where failed)`, in the quotes of a page too.
- `[editor]` **F2 renames the names a book gives** (DESIGN §11.483): a value (`value total = count(jobs)`), a mark,
  a named check, a table, a pivot, a view, a chart, a fit; on its own line or wherever it is said: the line, the
  formulas that read it, what a scenario gives it, and what the texts quote (`{{ total }}`). What stands in quotes
  and the words of a text are left. (F2 renamed columns only; the names were renamed through the MCP server alone.)
- `[editor]` **A book that is made is not written until it is saved** (DESIGN §11.482): `+ New book of this file`
  and Σ over a CSV file's grid, `Soro Book…` of File > New File…, and a folder or a zip right-clicked open the new
  book unsaved, with its preview, named as it will be saved beside the file it reads. Ctrl+S writes it there; closed
  unsaved, nothing is left in the folder. (It was written at once, and a book made to look at stayed.)
- `[grid]` **The books named over a file's grid follow the books beside it**: a book deleted is named no more, one
  renamed by its new name, one written to read the file is named, without the grid being opened again. And what
  makes a new book stands apart from them, after a rule: `Books that read this file: orders.soro │ + New book of
  this file`.
- `[editor]` **After the comma of a `from`, the next file is offered**: `table logs from "a.log", ` offered nothing
  (only the first file was). Now the other files beside the book (after a table, the other tables), without those the
  line names already. And a file chosen within a quote that nothing closes is closed by it: chosen after a folder
  (`"logs/`), the file was left `from "logs/a.log`, without its closing quote. A book after `use "` alike. And `../` chosen after a folder gone into goes back out of
  it (`"logs/` is `"` again), where it left `"logs/../`; and the folder a path has just come out of, chosen after `"../`,
  takes the `../` away, where it left `"../NAME/`.
- `[preview]` **The cursor's line marks the columns it names**: on `key id`, a `sort`, a `where`, a `subset`, a `check`
  under a table, the names of those columns are marked in the preview, as on the line that declares a column; and the
  tab the line is of has its line over it, not between it and its grid.
- `[preview]` **A place opens its file wherever it is shown** (DESIGN §11.479): a place a quote came to within a
  sentence (`{{ first(lost).at }}`), a cell of a table a text quotes that says one (`{{ lost show at, message }}`),
  both pressed as a place written as code is; and a cell of a table of the book that says one, pressed with Ctrl (⌘):
  a press alone selects the cell, as before. Each is underlined with dots.
- `[preview]` **What the data changed since you last looked is marked, with what it was** (DESIGN §11.478): a file
  the book reads grows, or a cell of one is typed, and the numbers that came to something else stand out: a number a
  page quotes on a ground of its own (pressed, the foot says `was 45 (12-26 14:02)`), a value in a frame, a check
  with the sign it had (`was ✓`), the count of rows on a table's tab, the tab of a chart that draws other numbers, a finding that is new, and in a table whose
  rows have keys (a pivot too) the cells that changed, each with a corner and what it showed, and the rows that are
  new. The foot says how many (`● changed 7`); its list names each with what it was and is (`45 → 52`), goes to it
  when pressed, and `Seen` takes the marks away: from then on what changes is held against the book as it stood
  then. What changes as the book itself is typed into is not marked. Of a table a page quotes, the cells that
  changed are marked, not the whole of it.
- `[preview]` **A number of a page is pressed with the word after it, and its rows are in its colour** (DESIGN
  §11.478): `9 jobs`, `52 seconds`, `9 件` are underlined and pressed whole, where a number alone was a letter wide;
  and each number whose rows are open has a colour of its own, the number in the text and the rows under it alike,
  the rows in the order their numbers stand in the text.
- `[preview]` **What the numbers stand on is said at the foot, whatever is in front** (DESIGN §11.476): how many of
  the checks hold (`✓ checks 8/8`, `✗ checks 6/8`, `no checks`), the errors and warnings, and as of when the files
  were read (when the last of them was written). Pressed, a list opens over it: every check (those that do not hold
  first; one that holds with its sign, `✓`, `✓?` or `–`), every finding, the files with their times. A check opens
  its rows under it when pressed, there and in the list at the head: those a check under a table does not hold
  for, those a claim at the margin counted (`check count(orders where paid = 0) = 0`: the rows that should not be
  there), each gone to by a double click. The count of checks that hold is no longer said beside the book's title.
- `[export]` **A page written as HTML or PDF breaks no date in two, and cuts no line on paper** (DESIGN §11.477): a
  cell of a table that holds one thing (a date, a time, a place, a name of a file, a number with its unit) stays on
  one line, where a narrow column showed `2026-12-` over `19`; a line of code too long for the paper goes on below,
  where the PDF cut it at the right (the lines of the files under `evidence`). And `evidence` says as of when the
  files were read: `Written last: 2026-12-26 16:20 +09:00 (jobs.csv).` In a Word document such a cell asks not to
  be broken too, which Word follows where the table has the room.
- `[export]` **A table too wide for the page of a Word document keeps its dates whole** (DESIGN §11.480): Word
  narrowed every column of such a table and broke `2026-12-` over `19`, whatever the cell asked. The widths are now
  set for it: a column is as wide as its widest cell of one thing and its longest word, and the sentences have the
  rest. A table that has no such widths in the letters of the page is set in smaller ones (9.5, 8.5 or 7.5 pt, the
  largest it fits in). A table that fits is laid out by Word, as before.
- `[preview]` **A number of a page opens the rows it is of** (DESIGN §11.475): a number a text quotes that is of the
  rows of a table (`{{ count(lost) }}`, `{{ sum(orders.amount where late) }}`, a value that is one, the row a
  `first(…)` picked, the side of a claim that counts) is underlined with dots, and pressed, its rows open under the
  paragraph: the aggregate as written, how many rows of which table, the first 200 with their places and their marks.
  A double click on one goes to where it is written; pressed again, or its ×, they close. They stay open, asked for
  again, as the book is typed on. Of a `max` or a `min` the rows that hold it come first, set apart; of a claim
  `all(T where …, CONDITION)`, the rows it is not so of. (Which rows a number counted was asked of the MCP server, or
  the condition was written again as a question.)
- `[preview]` **A place opens its file at that line** (DESIGN §11.475): a place written as code in a text
  (`` `db.csv:3` ``, `` `internal/Robot.log:120` ``) and the place of a row opened under a number are underlined
  with dots, and pressed, the file of the book is shown at that line beside the preview.
- `[preview]` **What is selected in a text of a book is marked in its preview, letter for letter, and the other way**
  (DESIGN §11.474): letters selected in the Markdown under `about` or `page` are marked on the same letters of the
  preview, which comes to them; with the cursor in a `{{ … }}`, the number or the rows it came to are marked. Letters
  selected in the preview are selected in the text, where it is in sight; a number of the page pressed selects the
  `{{ … }}` it came from. (A press went to the line of the block, and nothing said which quote a number was.)
  What the line the cursor is on says is marked too, wherever it is shown: the name of a column (`col`), a value, a
  check, a finding, a solve, and the tab of the table, chart or page the line is under; no tab is changed for it. On
  a `subset` or a `mark where`, the rows it keeps are tinted in the table in front, which goes to the first of them
  when none is in sight.
- `[AI]` `[CLI]` **Several questions in one asking, a `;` between them** (DESIGN §11.472):
  `logs show n = count() by level; jobs where took > 10min top 5`, each answered under itself; one that cannot be read
  is told so there, and the others are answered. Two questions of rows with a comma between were refused, "one is
  asked at a time" (the commas after a question are its own), and are still, with the `;` to write.
  `[books]` **A subset by the name of a column of its table is told so, once** (SR204): `subset items where …` under
  a table whose `find` made a column `items` was "a formula needs a new name", and its rows "`where items` must come
  to true or false … a plain number for 14,313 rows".
- `[AI]` `[CLI]` **The keys of lines written KEY=value are told, each with how many lines hold it** (DESIGN §11.471):
  `soro_inspectFile` and `soro inspect` list every key of such a text, the first line that holds it and what it holds
  there (`228  reprint_of  line 4535: reprint_of=J3104788`). Of 14,602 lines that began alike, 228 named at their end
  the job they reprinted; the first lines and the kinds of lines showed no such key, and a reader wrote that the log
  does not say it. The start for such a file is a `format` of the keys every line begins with
  (`format "ts={time:datetime} level={level:level} event={event} {message}"`), the keys of some lines under it; it
  was "no time Soro knows at the start of its lines", and no table of a folder's book.
  `[books]` **A day written its own way in a format**, `{night:date yyyyMMdd}`, `{day:date dd.MM.yyyy}`: on a line, in
  a file's name (`filename`), in a `find` and in a group of a `pattern`, as a column's type (`: date "dd.MM.yyyy"`) and
  `date(TEXT, "FORMAT")` read one. It was refused there alone.
  **`hour(time)` is told how it is written**, `time.hour` (0 to 23), or `floor(time, 1h)` for the hour with its day;
  `minute`, `second`, `weekday`, `week` and `yearMonth` alike. It was "unknown function", with every function listed.
- `[books]` **A table with a `join` shows what the tables it is made of show** (DESIGN §11.460): what its own table
  does not show (the columns of the row that begins, of a pair; a `hidden col`; what a `hide` names) and what each
  table joined does not, is not shown beside them either. A pair joined to a table of names laid out every column of
  its log. `show *` under it shows them all. A compare shows what it holds against each other, as before.
  **`show *` in a question and in a page's `{{ }}`**, as under a table: `jobs show *` (every column, those not shown
  too), `long show job, logs.*`; a column named by its own name keeps its place. It was refused ("cannot read '*'").
  A `*` between two names is a product still (`qty*2`).
  **What a book used gives** is said in a line of the report for each `use` (`use "base.soro": tables logs, jobs;
  value longest; 2 checks`), and where something of it is written is said by its file (`base.soro:25`): how a cell got
  its value said `(line 0)`.
- `[editor]` `[preview]` **The rows a page quotes are completed as a question reads them, and a column not shown is
  shown by a line** (DESIGN §11.461): after `{{ logs where `, `sort`, `by` and a word of time VS Code offers the columns
  and what a condition is made of, after what is whole `sort`, `show`, `top`; it offered nothing there, and after
  `{{ logs show ` the columns a pair has its table calculate (`jobs_s`). In the preview, a column that a pair, or a
  table made from another or with a `join`, does not show of itself is shown again by a `show` line written under it
  (`show s, e, took, ms`): it was refused as hidden "by a pattern", of a table with neither a `hide` nor a `show`.
- `[books]` **A file is always in quotes, and a name alone is a table of the book** (DESIGN §11.441):
  `table items from "items.csv"`, `from "runs/*.csv"`, `from "a.log", "b.log"`, `from "web.log" as web, "db.csv" as db`,
  and a row of a file bookmarked at the margin, `mark at "Agent.log:120"` (as a formula writes a place,
  `all["Agent.log:120"]`). Without quotes a file was told from a table by its ending, and its path ran on through
  blanks to the end of the line; a folder's files, `use`, `except` and a place in a formula were in quotes already.
  **A book that names a file without quotes is refused**, and told how a source is written. What Soro writes itself
  (the draft of `soro_inspectFile`, `soro new`, a new book and a bookmark made in VS Code) writes it so; after `from`
  VS Code offers a file with its quotes, and inside a quote the files of the path typed so far. A place in quotes under
  a table, where a text is a key, is told to be the margin's (SR254).
- `[preview]` **The tab of a pair has a mark of its own**: a beginning (a dot) joined to its end (a ring), where it had the
  small grid of a table.
- `[mcp]` **What the MCP server may write turns on whose a file is, and the user is asked for what is theirs** (DESIGN
  §11.421, [docs/SECURITY-REVIEW.md](https://github.com/yotsuda/soro/blob/main/docs/SECURITY-REVIEW.md)): a new file is
  made anywhere, a file Soro wrote is written over anywhere, a file in the book's folder as before; any other file that
  is there (data a book names from another folder, another's file where an export is sent) only when the user says so,
  asked by the server through the client (MCP elicitation) and not through the AI. A client that cannot ask is told
  which file, why, and what makes it writable. A client's roots (deprecated in MCP) only spare the question: a client
  without them no longer writes anywhere unasked, and one with them is no longer kept from making a book beside data
  outside them.
- `[mcp]` **`soro_proposeBook` has no `replace`** (DESIGN §11.422): a whole text at the path of a book the session has not
  read takes its place only when the user says so, asked by the server through the client; where they do not, or
  cannot be asked, it is refused as before (read it and give `edits`, or write at another path). **`replace: true`
  in a call no longer stands for their word.**
- `[editor]` **In a folder that is not trusted (Restricted Mode) the extension is there** (DESIGN §11.420): a book has its
  colors, nothing is calculated, and a preview asked for is a page that says why, with the button that opens VS Code's
  page of trust; once the folder is trusted, it starts without the window being loaded again. VS Code did not start
  the extension at all there: a book was plain text, with no preview and no word of why.
- `[preview]` `[mcp]` `[cli]` **A table of files (`each file`) says the folder they are in** (DESIGN §11.424): over its grid,
  `Files in C:\…\logs · a row each, not what they hold`, the folder to be pressed (it is opened in the system's file
  manager); of files in several folders, the one they are all under and how many. Any table that reads files says its
  folder when the mouse is over the line. `soro_readBook` and the answer to a book written say the same of such a
  table: `…, a row a file (nothing of what it holds is read), in C:\…\logs`.
- `[books]` `[mcp]` `[cli]` **The clock a log is written by, told by its files** (DESIGN §11.425, trial r123): of a log
  that writes no zone, the last line of each file is of the moment the file was last written, and the two say how far
  from UTC the lines are. Where that is not the clock the book reads them by, `TABLE overview` says so first, and the
  book a folder is started from has `zone +00:00` under the table, with how to tell every time by the clock of the
  place (`zone local` at the margin). **The times a `filename` reads off the names of the files are moved with those
  of the lines** where the table says its zone and the book another (they stayed as written, nine hours from the
  lines of their own file: books that say both zones over such a table change).
- `[mcp]` `[cli]` **An overview says which kinds of row at Warn and above are written together** (one thing each time,
  in several lines: `242 rows of 7 kinds, 45 times`) and that the times are what to count; and **the rows that name
  no id among the rows of one** (an error on a line of its own between the lines of one request), with the column
  that gives each the id it is of. An empty line asked for (`TABLE at "FILE:N"`) is said to be empty, not "within" a
  row of one line; rows quoted under an item of a list of a page leave no line of blanks before them.
- `[books]` **A question of groups within an aggregate whose key is a formula opens** (DESIGN §11.427):
  `sum(logs show count() where 分 >= 1 by 分 = 時刻.minute)`, a condition that says the name of a key that is a
  formula, could not be read, and the book did not open (`expected ')' but found 'show'`).
- `[books]` **A pair is not told again within itself** (DESIGN §11.427): where the key of the table a pair is made from
  counts the rows of that pair, and a row whose `by` failed was to be named by it, which row ends each was worked out
  again inside itself for every such row, as deep as the stack went; thousands of rows said `reads too deep a chain
  of formulas`, more or fewer by where the book was asked from. The key's cell says the pair depends on itself (SR305).
- `[editor]` **What a book made from the one before says is what the book opened anew says**, in three more places
  (DESIGN §11.427; random edits, numbers 1553 to 1590): a column of a table of no rows went on naming a column a pivot
  did not have after the pivot could be made no more; a `cumsum` kept "depends on itself" on one row after the times
  of a table made from its own were looked for; a column a table that keeps no row is put in order by said "no column
  of times" where it is "read before it is made".
- `[books]` **A condition of the rows of a pair, of a run and of a pivot means the same wherever it is written**
  (DESIGN §11.443: each of some hundred conditions written in every place that takes one, and held against one
  another). **Answers that change, where nothing was said**: `pivot Z from X` with `where X.amount > 3`, X a table made
  from another, had no rows (and `sum(X where X.amount > 3 by K, …)` came to 0); `count(PIVOT where count() > 3)` and
  `sum(PIVOT.n where max(amount) > 5)` counted the rows of the pivot in the condition, not those behind each of its
  rows, as a table made from the pivot and a question did. **Refused now, as it was elsewhere**: the table a table is
  made from by its name on a row of that one (`where T.amount > 3` under a pivot or a pair from a table made from T:
  it is `amount`), and a column of one row of a run in the `where` of a pair of runs or of a table made from it (it
  read the first row's: `began.amount`). **Read now, as it was elsewhere**: `where … around MOMENTS within 30s` under
  a pair (its rows about them); a window put in order by a formula in a column or a subset of a pair (`rank(sort ended
  - began)`); what adds up the rows of a group (`count() > 3`, `max(amount) > 5`) on the rows of a pivot or a run, in
  a pivot's `where`, in the `where` of the groups of an aggregate and within an `if` that is added up; and the name of
  a pair in its own `where`, which is every row of it (`where count(visits same shop) > 1`).
- `[books]` **What `after`, `before`, `at`, `during` and `around` take means the same wherever it is written, and whatever
  rows are asked** (DESIGN §11.445: ten ways to say a time, of a row of each kind of table, a time and a place, in
  every place that takes a condition, over the rows of a table, a pair, its runs and a pivot). **Answers that change,
  where nothing was said**: a place, `"Agent.log:120"`, is the line written there, whichever table is asked. Asked of
  the rows of a pair in a column, a subset, an `if` or a question's `where`, it was the row of the pair begun on that
  line where there was one (`after` it: after that one ended), and the line where there was none; in a table's `where`
  and an aggregate's it was the line already. A row of a pair is said by itself (`first(jobs where …)`, a mark).
  **Refused now**: a row of a pivot as one moment, `at byDay[d]`, `around byDay[d] within 1h`: it was the row's cell in
  whichever column of times the pivot happened to list first (`col latest = max(time)` above or below `col earliest =
  min(time)`: two answers). It stands for the time from the first of its rows to the last, as `after`, `before` and
  `during` it read it; one moment of it is a column, `byDay[d].latest`. And `sort amount` under a pair of runs, by a
  column of one row: it went by each run's first row (that is `sort began.amount`). **Read now, as it was elsewhere**:
  `during "Agent.log:120" to next` (a place, as the other words of time take it), and the pair's own name in the
  moments its `where` ends with (`where … around first(visits) within 3d`; `around visits within 1 rows` kept no row,
  with nothing said). Said better: `after (logs where level = "Error")` was "unknown function 'rowsKept'", and a
  column of the rows asked of written alone after a word of time (`count(logs where after began)`) "unknown name",
  with the book's values listed.
- `[books]` **The table the groups are of, named in the condition of an aggregate of a group, is the row's own column**
  (DESIGN §11.446: every condition written in the places that take one and were not yet compared: a mark, cells left
  out, a check, an aggregate of a group, a fit, and what else is asked of the rows kept). **An answer that changes,
  where nothing was said**: under `pivot byHost from logs`, `col slow = count(where logs.ms > 3)` (and `logs show n =
  count(where logs.ms > 3) by host`, `sum(ms where logs.failed)`) counted the rows of the whole of `logs`, the same
  number for every group, while the pivot's own `where logs.ms > 3`, a subset and a column read `logs.ms` as the
  row's. It is of the group's rows now, as `count(where ms > 3)`. The whole table is named with the column that is
  added up, as before (`sum(ms) / sum(logs.ms)`). **Read now**: cells left out by a time, `exclude v where after
  2027-01-02 "recalibrated"`, `… where at "run.csv:14" "…"`: it was "'T' has no column of times" of every row (the
  column was being looked for by reading the cells that are left out). The column of times itself is not left out by
  a time (said). Said better: `all(logs, ms > 3)` and `count(logs)` within a question of the groups of `logs` were told
  to write `all(where logs, ms > 3)`, which nothing reads: `all(where true, ms > 3)`, `count()`.
- `[books]` **`all(TABLE, CONDITION)` and `count(TABLE where CONDITION)` of the same words, in one book, took each
  other's rows** (DESIGN §11.447; of a table of a file): whichever was worked out first, the other read its rows. `check
  all(logs, level = "Info")` beside `value n = count(logs where level = "Info")` (or a subset, a pair's `start`, a mark
  of those words): the check failed with "an empty cell leaves it untold" of every row, or the count was 0, and a
  question said "no row has level = "Info": it has "Info"". Each has its own rows now. Found by asking the rows of a
  pair, of its runs and of a pivot what §11.446 asked those of a table. **Answers that change, where nothing was
  said**: `count(where at outage)` in a pivot of a pair, or a question of its groups, was 0 (it asked the row of the
  file the pair's row began with, not the times the row lasted). **Refused now**: another table's column in the
  condition of an aggregate of a group, `count(where other.n > 3)` under a pivot: it counted the rows of `other`, the
  same number for every group; it is a whole column there (SR207), and the rows of `other` are `count(other where n >
  3)`. And a `mark where` that cannot be told of some rows (under a pair, `mark where any(logs after this)`, the last
  of whose rows has not ended) says which, as a table's `where` does: those rows were left unmarked without a word.
- `[books]` **`changed(X)` beside `prev(… where X)`, and `all(COLUMN, CONDITION)` beside `sum(COLUMN where CONDITION)`
  under a pivot, took each other's rows too** (DESIGN §11.448; of a table of a file, with nothing said). The same
  slip as the one above, in two more places that remember by the words of a condition: the rows a window looks back
  over (`changed(flag)` looks over the rows that have a `flag`, a condition written nowhere, kept by the word `flag`:
  with `prev(ms where flag)`, `next(…  where flag)` or `runStart(time gap 1h where flag)` in the same table, one of
  the two read the other's rows; so did `changed(a where ok)` and `changed(b where ok)`), and a pivot's subtotals
  (`col every = all(ms, ok)` beside `col slow = sum(ms where ok)`, `avg`, `min`, `max`, `count`). What the parser
  reads a condition with that its words do not say is now part of what it is remembered by, in one place for all of
  them. Found by writing each of a hundred formulas alone in a book and then all of them, and two by two, in one.
- `[editor]` **A count of rows `around` the times of a column follows the column** (DESIGN §11.442; random edits, number
  1686): `count(logs around falls.when within 30min)` kept its number in an open book after the formula of `when` came
  to fail, and a pair of `end … = next` none of whose rows had begun one went on with no end and no word after the
  time it reads failed on every row. The book opened anew said both. So with the words of the row a check that does
  not hold names (`the first at app.log:3 (the card was declined)`): of a column that takes them from another table,
  they stayed when that table's changed (DESIGN §11.444; random edits, number 1702).
- `[books]` **The `where` of a compare is asked of every row of the two as they are paired** (DESIGN §11.450), as the
  `where` of a table made from the compare is. It ends with `around`, `where state != "same" around 2026-12-01T10:00
  within 15s` (refused before: "the rows of a compare are not kept by `around`"); the compare's own name in it is all
  its rows, `where count(X same 顧客) > 1`, `around X.日付 within 3d` (they were "cannot be told" of every row); and
  the row that asks is a row of it, `where any(送信 after this)` (told "no table with times" of every row, where
  `table Y from X` with the same `where` kept its rows). Found by writing 47 conditions in ten places each.
- `[books]` **A window put in order by a formula is read wherever a condition is** (DESIGN §11.451): `rank(sort 値 * -1)
  <= 3`, `cumsum(1 sort 終 - 始)`, `prev(番 sort 時刻.date)` were read in a column, a `where`, a subset and the `where`
  of an aggregate, and refused in three places: the `where` of a pivot ("each row stands for several of its rows"), a
  question of groups, `sum(T where rank(sort 値 * -1) <= 3 by 部, …)`, and within what an aggregate works on, `sum(T.桁 *
  if(rank(sort 値 * -1) <= 3, 1, 0))` (both "no column '値 * -1' to sort by"). They come to the same rows there now,
  and so do the rows alike by a formula, `cumsum(1 by 値 > 3)`, `count(T where … same 時刻.date)`.
- `[books]` **What is wrong with the `having` of groups within an aggregate is said by the words written** (DESIGN
  §11.452): `sum(logs by host having after start, sum(ms))` was "`where keptOfGroups` cannot be told for 3 of the 3
  rows of 'logs by host having after start, sum(ms) (before having)'", names the book makes and no line writes. It
  says "`having after start` cannot be told for 3 of the 3 rows of 'logs by host having after start, sum(ms)'".
- `[books]` **A row of a pivot is told in time by when it began** (DESIGN §11.453): the time of the first of the rows
  it is made of, as a row of a pair is. Asked `after`, `before`, `around … within …` or `during A to B`, a pivot's row
  was told by the first column of times the pivot happened to have: `count(byHost where after restart)` was other
  rows with `col last = max(time)` written above `col first = min(time)` than with the two the other way round,
  and "no column of times" of a pivot with neither. (`at` is, as before, of the whole time the row lasted.) **Answers
  change** of a pivot asked so whose first column of times was not when its rows began; a slot of `every` that no
  row is of is at no time now.
- `[books]` **The `having` of a question reads what the `having` within an aggregate reads** (DESIGN §11.453): when
  each group was, `logs show n = count() by host having after restart` (told by the first time the question showed,
  or "no column of times"), and what goes along the groups, `… having cumsum(n) > 100`, `having prev(n) is empty`
  (they were "here no row asks"). And `having around M within 3d` is the groups' (the `around` was taken for the
  rows', and `having` left with nothing).
- `[books]` **A `compare` of two pivots holds what they show against one another, and a pair with a `where` is
  still told what a pair is told** (DESIGN §11.454): the column a pivot keeps of when each of its rows began
  (§11.453) was compared and shown, so two pivots alike in every number differed by `time: began` and the check of
  the compare failed. And of a pair with a `where` of its own nothing was said that is said of a pair: an end with no
  start (SR262), an aggregate that counts by the time alone (SR318), how many runs `by K` are by the time alone; its
  heading read `from jobs_whole`, a name the book makes. **Answers change** of a compare of two pivots.
- `[books]` **A key named as a word of the grammar no longer keeps a book from being opened** (DESIGN §11.456): a
  pivot, or the groups of an aggregate, by a key named `empty`, `word`, `last` or `line`, with a `where` that uses
  that word (`rows word = …` and `where msg has word "x"`), could not be read at all ("did not get through").
- `[books]` **A pair that ends at the next row, made from a file's table with a `sort`, a `where` or a `top`, has
  its ends** (DESIGN §11.458): every row of such a pair was without an end (`end 終了 = next`: the column empty,
  `after this within N rows` "has not ended"), and of a pair by `start` and `end` the row that ends one was looked
  for in the sorted order, so `after ROW within 2 rows` and `ended.id` asked in a question went by a row before
  the start. **Answers change** of such pairs.
- `[books]` **A row of two tables is where the first of them has it** (DESIGN §11.457): a row of a `compare` of two
  files that both have, and of a `join` by columns of two names (`left join pay on id = invoice`), was told by where
  the second table is written (`at`, `file()`, `line()`, "[first 'pay.csv:7']" of a finding, and `c["inv.csv:8"]` was
  "no row"), while a row of the first alone, and every row of a `join` by one name, was told by the first. All are
  told by the first now; a row the second has alone (`only in pay`, `full join`) by the second. **Answers change** of a
  book that reads the place of such rows. And how a cell came to be (`soro explain`, `soro_explain`) says no name the
  book made: `jobs_s` of a pair with a `where` (it was `jobs_whole_s`, in the sheet of Excel too), the `state` of a
  compare as "how the rows of 'inv' and 'pay' agree" (it was `state = compared()`), and what is wrong within
  `max(T by K, sum(a))` at "(T by K, sum(a))" (it was "(T by K, sum(a).sum_a)"). A `join` and a compare of the
  table a pair is made from no longer have, as columns of their own, what the pair has that table calculate (`jobs_s`,
  `jobs_e_alone`: listed among their columns, shown, and written to Excel; DESIGN §11.457), and the workbook of Excel
  has no sheet `jobs_whole` of a pair with a `where`. The footnote of a page written with its sources says a pair or
  a compare with a `where` once (it was the pair's lines twice, of 2 rows and of 3, and "table `c_whole`: 10 rows"),
  and the preview does not offer those columns among the hidden ones of the pair's source.
- `[editor]` **A table of the rows `around` a moment, and a page that quotes them, follow the times** (DESIGN §11.449):
  `table near from logs` with `where around 2026-01-01T10:00:10 within 15s` (and `{{ logs around … within 15s }}`,
  `{{ logs marked within 15s }}` on a page) kept their rows in an open book when the column of times changed by
  something it reads, `col when = at + late` and `value late` written anew: `count(near)` said 3 where the book opened
  anew said 0. Found by counting, over all the tests, the cells read while something was being worked out that it
  did not note as read.
- `[books]` **A book with the line of a pair written twice opens** (DESIGN §11.444; random edits, number 1698): the
  first with nothing under it and the second ended by `next`, it fell over as it was read.
- `[books]` **A book that asks by the place of a row under a table with a `where` opens** (DESIGN §11.425): `after this.at`
  where `at` was no column took the number of the row read for a row of the table kept, and could throw as the book
  was opened (random edits, number 1580).
- `[mcp]` **A book replaced unread is kept** (DESIGN §11.426, trial r124): when the user says a whole text may take the
  place of a book the session has not read, what stood there is copied first to `%LOCALAPPDATA%\Soro\replaced`, for
  30 days, and the answer says that the user allowed it and where the copy is. A yes is given in a moment, and the
  book of another session was gone with it.
- `[books]` `[mcp]` `[cli]` **A sentence of a page that says "every" beside a quote and holds nothing to the data is
  told** (SR322, info, DESIGN §11.426): "the {{ count(失敗) }} rows are all of one writer", すべて, どの行も, with no
  `{{ check … }}`, `all(…)`, `none(…)` or `only(…)` in the sentence or after its full stop. Not of a sentence that
  quotes nothing, nor of "nearly all".
- `[books]` `[mcp]` `[cli]` **A column written before a word of time is told what the word is of** (DESIGN §11.426):
  `count(logs where 時刻 during A to B)` said "'and' needs true/false", of a formula with no `and`; it says that
  `during` is of the rows, by their table's time, how it is written (`logs during …`, `logs where CONDITION during …`)
  and how the rows outside it are (`where not (during …)`). A question's note that `時刻 >= A and 時刻 <= B` is
  `during A to B` shows those forms, and is said of the table's own time alone. `last(where C).COLUMN` under a pivot
  is told `last(COLUMN where C)`.
- `[mcp]` `[cli]` **An overview gives the id of the one before to the rows of the writers that write among them, and to
  no other** (DESIGN §11.426): `col 所属 = id ?? if(発信 = "Chk", last(…).id, empty)`. Every row without an id took it,
  2,090 rows of other writers in the logs it was found with. It asks by `same 所属`, and says the columns of the
  pivot by id (`count(where …)`, `last(COLUMN where …)`) and how a row reads them (`PIVOT[元, id].結果`).
- `[books]` **SR294 names a condition asked twice as a `subset`** (`subset NAME where any(…)`; a number, as a column), and
  is said of formulas that read the row that asks by `after this` or `same K` in a page too (it looked for `this.`).
- `[books]` **A column that asks for a row and is given none on any row is told** (SR321, info, DESIGN §11.423):
  `col 回復 = first(成功 after this within 10min same 元).時刻`, empty on every row of its table, with how many rows the
  table looked among has. Either there is none to find, which is what the page is to say, or the rows are written
  otherwise than the name reads. An empty column said nothing.
- `[books]` `[mcp]` `[cli]` **An aggregate over the rows of a subset, of a column empty on every one of them, is told**
  (SR323, warning, DESIGN §11.428, trial r125): `count(注記 where last(id before this same 元) = 所属)` reads the rows of
  the subset 注記, as an aggregate that names no table does wherever a row of a subset is read, and none of them has
  an `id`: it came to 0 with nothing said, a nought to believe, and in a page a ✓ of nothing. Said where it is written
  in a book and under the answer to a question, with how many rows of the subset's table have one and the formula over
  all of them (`last(logs.id before this same 元)`). Not of `count(SUBSET.COLUMN)`, where none is a number.
- `[mcp]` `[cli]` **A column asked of a subset reads the subset's rows** (DESIGN §11.428): `注記 col n = count() show n`
  was the count of every row of the subset's table, where `注記 show n = count()` is that of the subset; and it was
  said to go "under `table 注記`", which nothing can. An aggregate in it that names no table is of the subset's rows
  (**answers of such questions change**), the lines to keep are said as they are written under the subset's table
  (`col n = count(注記)`), and a window that names no table is refused with the two ways to say which rows
  (`prev(logs.内容 by 元)`; `注記 show NAME = prev(内容 by 元)`).
- `[mcp]` `[cli]` **Of several things asked with commas between them, one that goes unanswered leaves the others
  answers** (DESIGN §11.428): the whole was marked an error (`isError`, exit 1) for one name that was not there. A
  line at the head says how many are not answered; all of them, and the whole is. A question that shows a place
  (`show 開始, 開始.at`) is not given the column `at` beside it again.
- `[books]` **How many numbered sections a page goes on to is no number typed** (SR268, DESIGN §11.428): "下の 4 種類"
  before `## 1.` to `## 4.`, as how many items the list under a line has. After the first of them a number is told as
  ever.
- `[mcp]` `[cli]` An overview's column of the id a row without one is of asks for the value, `last(id before this same
  元)`, not for the row (`last(logs where id is not empty before this same 元).id`: the same, twice as long); the book a
  folder is started from says that the time a `filename` reads is told by the `zone` of the lines.
- `[books]` `[mcp]` `[cli]` **A claim of what is during each row of a pair, not so, says what is just outside it**
  (DESIGN §11.429, trial r126): `all(確認, any(最新 during this))` failed of 14 runs of 44, each with the line meant a
  millisecond before its first row, which only the lines listed by hand told. The finding says of how many of them
  such a row stands before it began or after it ended, nearer to it than to another row of the pair, how far the
  farthest is, and the words that take so much (`around this within 6ms`, with the `same K` written).
- `[books]` `[mcp]` `[cli]` **A number a column is, held as a text that not every row writes it as, is told** (SR324,
  warning, DESIGN §11.429): `内容 has "hr=0x0"` under a table with `find 内容 " hr={hr:hex}"` left out the rows that
  write `hr=0`. Said where the condition with the column in the text's place (`hr = 0`) keeps other rows, with how
  many and how one of them writes it; nothing where the rows are the same. In a book where it is written, and before
  the answer to a question; what is told of a condition (this, SR313, a value no cell holds) is told of each of
  several formulas asked at once too.
- `[books]` **A text of no letters is an empty cell, and what is the same is the same wherever values are told apart**
  (code review of 2026-12-24, DESIGN §11.430). `same K` had an empty cell and `""` as two rows of its first column and
  one of its others, `after ROW same K` as one, a pivot as two groups shown alike (and "the key '' appears more than
  once"), `count(COLUMN)` the `""` as a cell that holds something where `is empty` said it holds nothing. A formula
  that comes to `""` now leaves its cell empty, and one value stands for all that `=` says are the same, wherever
  rows are grouped, matched or counted apart: an empty cell of any kind, a number however it is shown, a length of
  time and its seconds, a day and its midnight, a row and its key, -0 and 0. **Answers change** of books with such
  cells: `count`, `countDistinct`, `same`, the groups of a pivot, `??`. Such a `same` is written to Excel as a formula.
- `[books]` `[mcp]` `[cli]` `[editor]` **An export is written over no file of the book's** (DESIGN §11.430): not a file
  the book reads (the workbook a sheet is read from, the archive a file is in), a book it uses, nor the book itself,
  whoever says it may be written over, and by where each is on the disk, a link followed. A workbook was asked by
  nothing: `output: data.xlsx` with `overwrite` put the export where the data was. What is written is also what it is
  named as (`.xlsx`; a page `.md`, `.html`, `.pdf`, `.docx`; a table `.csv`), from the editor too.
- `[mcp]` **A part of a book this session has not read is changed by its name only when the user says so** (DESIGN
  §11.430): an edit by `block` or `rename`, and what `soro_solve` writes, as a whole text is. They are asked, and what
  the book was is kept for 30 days; where the client cannot ask, the edit is refused (read the book first) and a solve
  shows its values without writing them. An edit by `old`, copied from the book, is made as ever. The question of a
  file outside the book's folder says where it is on the disk when a link leads there.
- `[books]` A pair whose rows end at the next one (`end 終了 = next`) says SR303 where what joins its rows is of kinds
  that cannot be matched (1 m and 1 s), as a pair with an end of its own does; a time a column's type says how it is
  written (`: datetime "yyyy/MM/dd HH:mm:ss"`) is moved to the book's clock as the others of its table are (**answers
  change** where the table and the book say two zones); SR323 is told of a formula of one empty column
  (`last(id ?? empty …)`), of `mark where …` and of the `where` of a table made from another.
- `[books]` `[mcp]` `[cli]` `[editor]` **The names Soro makes, and the names its words show, are English** (DESIGN
  §11.431). A book started from a folder or a file wrote its columns in Japanese whatever the log and whoever read it
  (`時刻`, `発信`, `内容`), and three names were of the language itself. **Books that say them are to be changed**: the
  column a `level` line makes is `level` (was `重さ`), the one column of a log with no `format` is `message` (was
  `内容`), the lines `rest` keeps go to `body` (was `本文`). A draft now writes `time`, `writer`, `message`, `level`,
  `thread`, `tag`, `version`, `kind`, `num`, `day`, `fileTime`; a pair `began`, `ended`, `took`; the silences `pair
  silences` with `gap since to until over usual`, `length`, `typical`; the table of several sources `all` with `col
  source = source()`; an overview's questions `earliest`, `latest`, `n`. The examples of every finding, mistake,
  completion, tool description and of both handbooks are in English names; a book made of a CSV file from the
  editor is in English though the editor is in Japanese. Names a writer gives are theirs as ever, in any language,
  and what Soro reads of Japanese data (levels, headers, `万`, `2027年1月`, units) is read as before.
- `[books]` `[mcp]` `[cli]` **An aggregate over the groups of a table is written one way: the table, `by KEYS`, then
  what is asked of each group** (DESIGN §11.436): `max(failed by file, count())`, `only(logs by kind,
  countDistinct(file))`, `sum(T where … by K, count())`, `largest(failed by file, count()).file`, as `all(T by K,
  CONDITION)` was written already and as `all(T where …, CONDITION)` and `largest(T where …, COLUMN)` are of rows.
  How many groups, `count(failed by file)`; those a condition keeps, `having`, which is to groups what `where` is to
  rows: `count(failed by file having count() > 2)`, `any(…)`, `none(…)`. `all` took its groups so and the other
  aggregates took a question within, `max(T show count() by K)`: "the same number in each group" was asked for as
  `only(count(…) by K)` by six trials. **A book is read otherwise**: a question within an aggregate (`T show … by …`
  between its brackets) is not read. A row a group holds, put in order by a part of it and read (`largest(T show r =
  first(…) by K, r.time).r`), is a pivot's column now: `col r = first(…)` and `largest(PIVOT, r.time).r`.
  `by` written where `same` is meant is told as before (DESIGN §11.437): `any(T … by K)` and `none(…)` ask the groups by
  `having` always (whether there is a group is whether there is a row), and `count(T by K)` asked by a row that has
  that K itself is refused with `count(T … same K)`.
- `[books]` `[mcp]` `[cli]` **`having` is read one way** (DESIGN §11.438): a condition of each group, of what is shown
  of it by its name or of its rows as `show` asks of them, and both in one: `T show n = count() by file having n >
  10`, `… having count() > 10 and max(level) >= "Error"`. In a question it took the names alone (`having count() > 10`
  was refused), and of the groups an aggregate goes over the formula alone.
- `[books]` **A pair's `where` is asked of its rows** (DESIGN §11.439), as its `col`s are: `where took > 5min`, `where
  ended is empty`, `where none(succeeded after this same file)` (after it ended), of a pair of runs `where count() >
  3`, and by a column of the pair that adds up rows (`col n = count()`, `where n > 3`, `sort n desc`). It was asked of
  the rows of its source that begin one: `after this` there was after the row that begins it, `during this` was
  refused, and a column that adds up rows could not be named. **An answer changes** where a pair's `where` said
  `after this`, `before this` or `around this`. And of any table, a `where` or a `sort` reads a column of the table's
  own that goes over another table by its name (`col later = count(logs after this same file)`, `where later > 100`),
  as the same written in the `where` itself was read; it was refused as "calculated over the rows of" the table.
- `[books]` **A pair with a `where` has a column of its own by a name of its source, as one without has** (DESIGN
  §11.468): `col drv = last(logs where … during this).drv` under `pair jobs from logs`, `logs` having a `drv` (the row
  that begins has that one, `began.drv`). With a `where` under the pair it was refused, "'jobs' already has a column
  'drv'" (SR204), and a condition of the pair's rows on it was told to be a copy of the source's (SR283). And a claim
  of such a pair that is not so says what it says of any pair (it added "each with those beside it as `jobs around (…)
  within 3 rows`"; nor does one of a table made from a pair now, `table slow from jobs`: the rows beside a row of a
  pair are other rows of the pair, not the lines of the log about it). And `same K` asked by a row of such a pair whose two ends are of different K is told (SR326), in
  the book and to a question, as of a pair without a `where`: nothing was said of it.
- `[books]` **A condition of the runs of a pair is not told as a copy of the same on the rows they are made of** (DESIGN
  §11.468): `count(episodes where writer = "X")`, how many runs, beside `count(logs where writer = "X")`, how many
  rows, was "written out 2 times" (SR283), with `episodes where NAME` for a subset under `logs`, which a pair of runs
  has not (its row is the run, not a row of `logs`).
- `[books]` **A table whose rows are a pair's goes in time by when they begin, as the pair does** (DESIGN §11.469):
  the rows of a pair its `where` keeps, a table made from it (`table slow from jobs`), a subset of it. It went by the
  first of its columns that holds times: of a pair `by` a column of times (`by hour`), `count(slow where after M)`
  was the rows of a later hour and not those begun after M, and `first(slow after M)` another row; of a pair of a
  start and an end the answers were the same, and an overview said "by time", the hidden time of the row that begins
  it. **An answer changes** of such tables of a pair `by` a column of times. And so many rows from a row of a subset
  of a pair, counted along the pair's rows, are counted (`count(long after first(long) within 2 rows)`): it was
  refused, "the row at a.log:3 of 'logs' is no row of 'jobs', whose rows are counted".
- `[books]` **A formula that reads the row that asks, written out again of the rows of a pivot or a compare, is told
  as of any table's: SR294** (DESIGN §11.469): `count(logs where during this)` in two checks of a pivot's rows, with
  the column to name it by under the pivot, `col NAME = …`, or by the name of the column there that is that very
  formula. It was told of a table made from the pivot's rows ("of a row of 'per'") and not of the pivot itself.
- `[books]` **A condition written out again of the rows of a pivot or a compare is told as of any table's: SR283**
  (DESIGN §11.469): `count(perDay where n > 1)` beside `sum(perDay.n where n > 1)`, with the `subset NAME where n > 1`
  to write under the pivot, or by the name of the subset there that is that very condition. They were left out, from
  before a subset could be written under those. `[mcp]` `[cli]` And a value a question's condition names is listed
  with its answer (`M = …`) where the rows are told by the pieces of a file too, `count(logs where after M)`.
- `[books]` **A row of a pair of runs is the rows of its run** (DESIGN §11.435): under `pair episodes from failed` with
  `run began to ended gap 10min`, an aggregate that names no table goes over the rows of the run, as under a pivot it
  goes over the rows behind the pivot's row: `col n = count()`, `col files = countDistinct(file)`, `col worst =
  max(level)`, `count(where …)`; with `by file`, the rows of that file's run. And the row has what a group has, what it
  is `by` and what the pair calculates: the row it began with is `began` (`began.message`), the last `ended`. It was
  the row that begins it with the time it ended beside it, as a row of a `start` and an `end` is: `count()` counted
  the rows of the pair, how many rows a run has was written `count(failed during this same file)`, and `same file`
  asked by a run that two files wrote of kept the file of its first row (trials r117, r127, r129). **Answers change**
  of aggregates that name no table under such a pair, and **a book is read otherwise** where a row of one read a
  column of its first row by its name alone (`message`, `same file` without `by file`): that is no name there now. A
  table named is the table as ever (`count(failed during this)`), and what goes along the rows goes along the pair's
  (`prev(ended)`). To Excel such a column goes as values.
- `[books]` `[mcp]` `[cli]` **`same K` asked by a row of a pair that begins in one K and ends in another is told:
  SR326** (DESIGN §11.434, trial r129): a row of a pair of a `start` and an `end` has the columns of the row that
  begins it, and so the K of `same K`. Where on some row the row that ends it holds another, what is asked after it
  ended, `first(T after this same file)`, is asked of the file it began in: a warning says on how many rows, the first
  of them, and how to ask of the other, `where K = this.ended.K`. In a column or a check under the pair, a claim of a
  page over its rows, and before the answer of a question. Not of a pair `by K`, nor of `same K` after a row named
  (`after this.ended same K`).
- `[books]` A `subset` under a pair no longer has the pair refused for showing a column that is not shown.
- `[mcp]` `[cli]` **An overview's rows that name no id say what is so in their first sentence** (DESIGN §11.434): how
  many stand between two rows of one id and how many where one ended and another begun, then a line each for the
  column, the rows that are a guess, and how to ask by it. It was one paragraph of five sentences with the counts in
  the third.
- `[mcp]` `[cli]` **A claim is asked as a page says it: `check NAME`, `check EXPRESSION`** (DESIGN §11.433, trial r128): a
  question answers with the sign the page would show (`0 rows ✓` with `show`), the line of a check asked by its name, and
  what the finding would say where it does not hold, the rows, the first of them and the question that lists them.
  It was "unexpected 'NAME'": a quote of a page is a question, and this one was not.
- `[mcp]` **`top` and `sort` after `around` and `marked` are told one way** (DESIGN §11.433): the server's check before
  the book is read answered "unexpected 'top'" where `soro query` said what to write. One place says it now, from what
  was written: the rows about one moment are `logs around first(logs where …) within 12 rows`. `TABLE marked top 3` is
  told the same (it was "unexpected 'marked'").
- `[mcp]` `[cli]` **How a question is written is judged in one place, and the server's check before the files says what
  the book says** (DESIGN §11.470): `logs top 2 where …` was "unexpected 'top'" through the server, where `soro query`
  said `top` goes last and wrote the question so; `… around X within 1s show A, B` and `… marked within 2 rows show A`
  were "unexpected 'show'", not "what to show comes first"; a condition that met `top` or `by` was not told the order
  of a question's parts. `logs sort A asc`, `logs show A, where …`, `… lines 3..5` and `count(logs) by K` were let
  through, the files read, and then refused: they are refused before. `logs marked 5` is told with the table's name.
  A question that groups whose condition cannot be read says "cannot read the condition: …" to `soro query` too (it
  began "cannot group so:").
- `[mcp]` `[cli]` **An overview says of how many rows the id it lends them is sure** (DESIGN §11.433): of the rows that
  name no id and stand among those of one, how many stand between two rows of one id, and how many where one ended and
  another begins; of those `last(id before this)` is a guess, and it gives the one named next, `first(id after this
  same file)`, and the question that shows them among their neighbours. (255 errors of a log: 244 between, and the 11
  a claim by the column failed on were the rest.) `next(id after this …)`, `prev(id before this …)` are told the
  `first(…)` and `last(…)` they meant.
- `[books]` `[mcp]` `[cli]` **A pair of runs `by K` says how many runs its rows are by the time alone** (DESIGN §11.432,
  trial r127): one outage that two processes wrote of in two files, two seconds apart, was two rows of `pair … by file`
  with `run began to ended gap 10min`, and a page counted "3 happenings" of 2. Where runs of different K stand within
  the gap of one another, the line of the pair in an answer says so, with the first of them: `pair episodes: 3 rows
  from failed; by the time alone, without `by file`, 2 runs: …`. No finding: whether they are one thing or several at
  one time is the writer's to say.
- `[books]` `[preview]` **The blank between what a page quotes and the letters beside it is not written where both are
  written without blanks** (DESIGN §11.432): `{{ 窓 }} 以内` is "2分以内", as `{{ 窓 }}以内` is, where it read "2分
  以内" (36 places of the 156 books of the trials, whatever the guide said). By the letters (kana, kanji), not by
  words, and by what the quote came to: a number before a word, "45 ファイル", a name in other letters and `2min 以内`
  are as they are written, as are two blanks and what stands as code. **A page reads otherwise** where it had such a
  blank.
- `[mcp]` `[cli]` **A row of few columns shows its cells past 120 places while the row has room** (DESIGN §11.432): up to
  320 places a row, so `logs show time, message` gives some 290 of the message where it was cut at 120 and asked again
  with `width`. A table of many columns is cut as before, and `width` says otherwise as before.
- `[mcp]` `[cli]` The book a folder is started from names the time a file's name says `fileTime`, not as a pair names
  its beginning: a row of the pair showed the pair's own under that name, the file's unseen behind it (DESIGN
  §11.429).
- `[books]` `[mcp]` `[cli]` A claim of so many rows that does not hold, `all(T, any(U around this within 3 rows same 元))`,
  says how long the farthest of the rows it missed is away as well as how many rows: the window is then written in
  time by what the data say, not by a guess. `nearest(…)`, `closest(…)`, `previous(…)` are told the row they mean,
  `last(TABLE before this)`, `first(TABLE after this)`. `only(countDistinct(T.元) by 種類)` is told the question of
  groups it is as it is written, `only(T show countDistinct(元) by 種類)` (DESIGN §11.423).
- `[books]` **A name that is a column of the row and a table of the book is refused where either could be meant** (SR203,
  DESIGN §11.419): `count(終了 during this)`, `any(終了 after this within 5min)`, `first(終了 …)`, `終了.元` in an aggregate,
  under a pair whose end is 終了 beside a `subset 終了`. The column was read, with nothing said: a count of 1 on every row,
  an `any` that was false. One of the two is renamed. Not under the table of that name (`pivot 元` with `rows 元`), nor
  where a table alone is nothing (`max(元)`). **A book that wrote such a formula is refused until one is renamed.**
- `[books]` `[mcp]` `[cli]` A text held against a column that no cell of it has is said within an `or` too, and of the rows a
  question is about (`around (logs where 元 = "…" or …)`). A claim of every row of none, `all(logs where 元 = "…", …)`, is `✓?`
  and says so, with the values the column has (SR282, DESIGN §11.419).
- `[books]` `count(A) / countDistinct(A.K)` where every K has as many: told that it is an average, and how "each has so
  many" is said, `only(A show count() by K)` and `check all(A by K, count() = N)` (SR319, DESIGN §11.419). A number typed
  in a page is told of those two, and of the count within one row of a pair the book has, before the rest (SR268).
- `[books]` **`none(TABLE where …)`: that there is no such row** (DESIGN §11.418), beside `any` and `all`: `{{ check none(失敗) }}`.
  Where it does not hold, how many rows there are, the first of them, and the question that lists them. A condition after
  a comma, `any(T, C)`, is told of its `where`.
- `[books]` `[mcp]` `[cli]` **The overview says what went up over time** (DESIGN §11.418): a number with points in a column or in
  the messages, as a version is written, each value for a while and never again: how many, the first and the last with
  their times, and the question that lists them.
- `[books]` A number typed in a page: a table or a paragraph between the items ends no list, so "4 kinds" over a list of four
  findings with their tables is not told; of a number the lines write, `only(find(T.COLUMN, "retry in {:int} s"))` is
  said first (SR268, DESIGN §11.418).
- `[books]` **`each file`: a row for each of the files themselves**, read or not (DESIGN §11.417): under `table 未読 from "*.bin"`,
  its name, size and when it was written, so that a page says how many files were not read with `{{ count(未読) }}`.
- `[books]` **Several files are each in quotes of its own** (DESIGN §11.417): `from "a b.csv", "*.txt"`. One pair of quotes about
  them all, `"a.csv, b.csv"`, is refused with the way to write it. An array of JSON called `file` is `each "file"`.
- `[books]` `soro explain` takes a row by what it is, `first(回).回復`, `last(回 where …).長さ`, `印.重さ`, and shows the row of a pair
  from its start to its end (DESIGN §11.417). `id in 失敗.id` and `where same id as 失敗` are told of `any(失敗 same id)`.
- `[books]` **A claim of so many rows that is not so says how many it takes** (DESIGN §11.416): `any(U before this within 3 rows)`
  tells the farthest of the nearest, as `within 1min` did, and, where every row has one on the other side, how far that is.
- `[books]` **What follows from a line that cannot be read is not said** (DESIGN §11.416): a `find`, `col` or `subset` that is
  not read is one finding; that its name is missing elsewhere in the book is no other.
- `[books]` **A name nothing is called by is said in a page and a question too** (DESIGN §11.416): `not any(NAME before this
  within 3 rows)` was true, and a ✓, where no row was near enough to read the name. `count(NAME)` says the name, not that it
  "has no table here".
- `[books]` A question that holds a column against a text no cell of it has says so before its 0 rows, with the values near it
  (DESIGN §11.416). `containing`, `covering`, `overlapping` after a table are told of `at`.
- `[books]` **`same K` is of the row named just before it, however it is named** (DESIGN §11.415): `after 印.時刻 same 元` and
  `after this.終了.時刻 within 5min same wc` are read (they were refused with the parts of a date), and `after this.終了 same 版`
  is the 版 of the row that ends the pair, where it was, without a word, that of the row that begins it.
- `[books]` **An aggregate of groups gathers what `show` says, a key too** (DESIGN §11.415): `only(回 show 試行 by 試行)` is the
  one value of 試行; it was how many rows each group has.
- `[books]` A pair `by K` whose column counts its source by the time alone, `count(失敗 during this)`, is told where the rows of
  another K come into it, with the form that is of its own, `during this same K` (SR318; of a question and a page too;
  DESIGN §11.415).
- `[inspect]` Of a folder's files that are binary, that Soro does not read them and a page should say so (DESIGN §11.415).
- `[editor]` The rows of a CSV file's own grid are no longer refused now and then, while the marks of a book that reads the
  file are being put in.
- `[editor]` `level` at the head of a line under a table is colored as `find` and `col` are (DESIGN §11.414).
- `[books]` **Two counts held equal say which rows are of one and not of the other** (DESIGN §11.413): `count(記録) =
  count(logs where 発信 = "Chk")` that fails names the first such row, the question that lists them and the claim of each row,
  `all(logs where 発信 = "Chk", 記録)` (SR264, SR401). Where it holds and the rows are not the same ones, its sign is `✓?`
  (SR282). Of counts of one table's rows that share some; of the starts and the ends of something nothing is said.
- `[books]` `TABLE show count() marked` (and `marked within …`) adds up the marked rows, as `around` does those about a row
  (DESIGN §11.413): it was the count of the whole table, on the line of each marked row.
- `[books]` Three forms that took the rows times the rows, or worse, no longer do (DESIGN §11.413): what a subset comes to in
  a condition on its own rows, `count(s where day = max(s.day))` (1,500 rows: 6 minutes, now under a second), and a window
  told from `first(TABLE)`, `around 失敗, first(logs) within 3 rows`, are found once; and a condition with `k = this.k`
  beside what no index tells, `k = this.k and n + this.n > 0`, is asked of the rows of that k alone (in `largest(…)` and
  `smallest(…)` too). The answers are the same.
- `[books]` **A code is compared with `0` as it is written** (DESIGN §11.412): `hr != 0`, `hr = 0`, `hr in (0, 0x103)`, as with
  `0x0`; nought is one number in hex and otherwise. Any other number, `hr = 80070005`, is refused as before.
- `[books]` **A claim of so long after a row says how far it is, where it is not so** (DESIGN §11.412): `all(失敗, any(回復 after
  this within 2min))` that fails says the farthest of them all, `0:02:25.498 after its row`, and how many have none at any
  distance (SR264, SR401; `before` and `around` too).
- `[books]` A number typed in a page (SR268), and a day (SR260), is let by for a formula of its own sentence, or of a table on
  a line of its own beside its paragraph, that is written with the same: not for one anywhere in the page (DESIGN §11.412).
- `[books]` **A page is told of the numbers typed in it by the figures alone, alike in every language** (DESIGN §11.411): SR268
  is any number that is not quoted, whatever word stands after it. Not said: 0 and 1, the number of a section of the page
  (`2.`, `1〜3`), how many items the list under the line has, a number a formula of the page is written with, and what stands
  between backticks. It takes the place of SR270 (lengths) and SR272 (numbers in a unit), which are gone: they and SR268
  went by lists of Japanese and English words, and were silent in any other language.
- `[books]` What a page and a question are told (DESIGN §11.410): a date typed in a page
  (`2026-10-24`) is told as a time of day is (SR260); a question with `show` at its end, and one of marked rows of a table
  that marks none, say how it is written; an `old` of an edit that is nearly in the book, where the two part.
- `[books]` **How far, in rows** (DESIGN §11.409): `after ROW within 3 rows`, `before …`, `around ROW within 3 rows` (or `before
  1 rows after 5 rows`), wherever a length of time stands: the very next line of a log, which no length of time says.
  `same 元` after it counts among the rows of that file: `all(検査, any(転送 after this within 1 rows same 元))`.
  - `TABLE around (TABLE where CONDITION) within 3 rows`: each row a condition keeps, among those beside it. In time too
    the rows of a condition are written without a column: `around (ジョブ where 終了 is empty) within 30s`.
  - `TABLE marked 5` is `TABLE marked within 5 rows`; the rows a `where` beside it leaves out are counted, and not shown.
  - Of a book with a pair, a number typed in a page is told with the column of that pair that says it (SR268);
    `between(…)`, `extract(…)` and `split(…)` are answered with `find(TEXT, "from {} to")` (SR216).
- `[books]` A subset the runs of a pair are made of no longer shows the columns its table hides (DESIGN §11.409).
- `[books]` **Each time something happened, a row** (DESIGN §11.408): `run 開始 to 終了 gap 10min` under a `pair`, in place of
  `start` and `end`, is a row for each run of rows close in time (of each `by`), from the first of them to the last, both
  rows by name: `count(回)`, `回.終了.at`, `count(失敗 during this)`, `first(成功 after this)`.
  - `gap usual` of rows too few to have a usual time between them (fewer than 20) takes them as one run however far
    apart: told, in a book and with the answer to a question (SR316).
  - `runs(時刻 gap … where C)` is empty on a row C does not hold for: it had the number of the run before it.
- `[books]` A length of time asked for by itself is answered as the page says it too, `4:10:22.060 (on a page: 4時間10分)`,
  in a book that has `spans`; an overview says where only the latest files of each kind are kept, so that the first row is
  not when it began (DESIGN §11.408).
- `[books]` A subset named otherwise is read so by the subsets under it and the `others` beside it, in an open editor too:
  they went on reading the name it had had until the book was opened again (DESIGN §11.408).
- `[mcp]` The guide to reading logs is in three parts, and the first is enough to write a first book and its page
  (`tasks:logs`, then `tasks:logs2` and `tasks:logs3` as the work needs them; DESIGN §11.408).
- `[books]` **`by` makes groups, `same` keeps the rows alike** (DESIGN §11.407). Within the brackets of an aggregate `by 元`
  meant "of the 元 of the row that asks", and everywhere else "each 元 apart". Now `count(T same 元)`; straight after a row
  it is of that row, `first(T where 成功 after 印 same 元, wc)`. `by` stays with what divides: a question, a pivot, a pair,
  and what goes along the rows (`prev(x by 元)`, `cumsum`, `rank`). `by` in another aggregate is refused with what to write.
  - `all(T by 元, any(where 拒否))`: a claim of each group.
- `[books]` **Subsets of a subset, `others`, `marked subset`** (DESIGN §11.407): a `subset` further in is of the rows of the one
  above it, `others 残り` after them is the rows none of them keeps, and `marked subset 拒否 where …` is starred too.
- `[books]` **A condition that is empty on a row does not keep it** (DESIGN §11.407), as `prev(失敗 by 元)` on the first row, in
  `where`, `subset` and `mark where` alike, and on one side of `or` or `not` (it was SR301 or SR303, and `?? false` was
  written). `all(T, C)` does not hold where a row's C cannot be told for an empty cell: it held, without a word.
- `[export]` `count(失敗)` in a column of the table 失敗 is a subset of counts its rows in Excel too: it counted every row (DESIGN §11.407).
- `[books]` **The same words mean the same wherever they stand** (DESIGN §11.406): every condition, key and order was
  written in every place that takes one, and what differed made alike.
  - A pivot's `sort` is the order its rows stand in: `cumsum`, `prev`, `next`, `last N` and a table made from it go
    along it (they went by the key). A `sort` by a column that itself goes along the rows is refused (SR234).
  - `after`, `before`, `during`, `at` and `around` are conditions as any: `not after 落ち`, `after A or before B`,
    `if(around 落ち within 3s, …)`. `A or B and around …` is `A or (B and around …)` under a table as in an aggregate.
  - Any window takes `sort … desc`, and puts an empty key last (it was SR303); `by` and `sort` take a comparison and `-x`.
  - `rows 時刻.date` without a name is a column `date` that is shown; `across` takes a formula so too.
  - `where count() > 3` of a pivot, which reads nothing of a row and kept them all, is refused (SR216).
- `[books]` **A `?` a line writes after `]` or `)` is `\?` in a format** (DESIGN §11.405): there a `?` says that a tag may be
  missing, `[{x}]?`, in `format`, `start`, `end`, `find` and `filename` alike, and one that says so of nothing is refused
  with what to write. Anywhere else it is the letter, after a column too (DESIGN §11.418): `find 内容 "Client/{版}?"`.
- `[books]` **`sort r.時刻` under a pivot, of a column that holds a row, puts its rows in that order** (DESIGN §11.405): it was
  passed over without a word, and the rows stood by their keys. `sort 時刻.date` under a table is read too, and a name
  a pivot has not is told, SR205.
- `[books]` `[mcp]` `[cli]` A question of groups is read as the pivot it is (DESIGN §11.405): its keys run by steps, `by 日 =
  時刻.date every day`, so a page can claim "every day"; what is shown reads the other names shown, `r = first(…), t =
  r.時刻`; and `largest(T show … by K, FORMULA)` is answered in a question as in the book.
- `[books]` A column a file names in two parts, `http.status`, is read by that name in a formula (DESIGN §11.405).
- `[books]` A row picked by the same formula twice on one line of a page is told, SR287; beside the recovery of one row of several, the formula of the last recovery of all is
  a row, to star and to quote (DESIGN §11.405).
- `[books]` **A row found by a condition that is the same whatever row asks is found once** (DESIGN §11.404): `元 =
  first(logs where 時刻.date = 2026-12-22).元`, a condition with a column of a mark, of another table's row or of what
  another table adds up to. A question of 16,541 lines took 32 seconds and takes 1.2, most of it reading them.
- `[books]` `count(where 量 != sum(上限.数))`, an aggregate of another table in the condition of one that names none, is of
  the rows of its own table, in Excel too: it was refused as a name `上限` has not. And a `cumsum` of a column that looks
  for the times of a table without any no longer says "depends on itself" by the order its cells are asked for (DESIGN §11.404).
- `[books]` The sign of a claim stands right after a full-width bracket, `（残り 0 件）✓`; the guide to logs has the errors
  known already as the rows of a table, each with what it means, that every case reads (DESIGN §11.404).
- `[books]` `check only(X) = min(X)` (or `max`, `first`, `last` of the same) is told as a claim of nothing, SR275, with
  `countDistinct(X) = 1` to write for it; and a subset that takes out several kinds by name and one more by a bare
  condition, `not (A or B) and コード != 0x…`, is told that one has no name, SR315 (DESIGN §11.403).
- `[books]` `[mcp]` `[cli]` `all(T, any(U … before this within 1s))` that fails for a line written in the row's very
  millisecond, under it, says so and the words that take it, `around this before 1s` (DESIGN §11.403).
- `[mcp]` `[cli]` A question of rows after another, `logs where … top 3, logs around …`, is told as a second question, where
  it was "unexpected 'top'"; a formula after one, to go before it (DESIGN §11.403).
- `[vscode]` Ctrl+click goes from every name a book says to where it is written: a check (`{{ check 残り無し }}`), a
  scenario, a folder; a column after a point behind a row (`first(失敗).時刻`, `最初の失敗.時刻`, `this.元`, `商品.定価`) and
  within the brackets of what counts its rows; what a pivot, a pair and a question name. A column of a file no line
  writes leads to its table's line. Words of a page's text lead nowhere.
- `[vscode]` A column renamed (F2, the preview) is renamed wherever the book means it: in the brackets of a count
  (`sum(items.price where price > 0)`), after a point behind a row, in the quotes of a page, in `filename` and `find`;
  and not where another table's column has the name. F2 renames a column of a CSV file with no `col` line, and what a
  pivot's `rows` and a pair's `start` and `end` name. A name two tables are matched by (`by 月`), and one a database or a
  sheet gives, is refused with the reason. A column a page quotes is not deleted from under it.
- `[mcp]` `[cli]` A row found alike to the last of some rows, `first(成功 after last(失敗) same 元)`, says beside it
  that those rows are of several 元, and the formula that is of each (DESIGN §11.400).
- `[mcp]` `[cli]` A question of groups that shows `prev(…)` or `next(…)` is refused with the question of the rows, without its
  `by`, written out (DESIGN §11.400).
- `[books]` **What fails in a table that reads a file and has `where`, `sort` or `top` under it is said** (DESIGN §11.399): a
  column of it that came to `#SR…`, on every row even, was in no list of errors, and `soro check` ended with 0. So were
  the keys of a pivot made from such a table, and of files put in the order of time.
- `[books]` **An aggregate goes over the groups of a question** (DESIGN §11.399): `only(失敗 show count() by 元)`, "4 times each";
  `max(失敗 show count() by 元)`; `count(失敗 show n = count() by 元 having n > 2)`; `all(…, n = 4)`, `largest(…, n)`: written as
  the question is asked, with no pivot made for one sentence.
- `[mcp]` `[cli]` Formulas and, last, a question of a table are asked together: `count(失敗), max(失敗.時刻), 全体 show 時刻 where …`
  (DESIGN §11.399). What a question shows of a group may ask as the group's row, `first(全体 where 成功 same 元 after max(時刻))`.
- `[mcp]` `[cli]` A silence (a row of a `pair` by `gap`) no longer than twice what its writer is silent as a rule is said to be
  its rhythm, where a mark, a question or a page names it (DESIGN §11.399).
- `[books]` **A code in hex is compared as a number, never in quotes** (DESIGN §11.398): `hr = "0x00000000"` is refused, with
  `hr = 0x00000000` to write; so in `!=`, `<`, `in (…)`. In quotes it was
  right only where the log writes the very same digits, and of no row or of every row where it does not (`"0x0"`,
  `"0xC025006e"`). A key stays the text its cell holds, `内訳["0x80070005"]`.
- `[books]` **What looks for "" is refused** (DESIGN §11.398): `内容 has ""`, `has any ("a", "")`, `starts ""`, `line has ""` were
  true of every row with nothing said. A text worked out to be empty is SR303 there.
- `[mcp]` `[cli]` A question whose row is found after a mark and is of another file than the mark says so, and how to keep to
  its file, `after 失敗 same 元`: as a mark of the book has said (DESIGN §11.398).
- `[mcp]` `[cli]` The draft of a log whose lines name a code, `result hr=0x80070005`, reads it: `find 内容 " hr={hr:hex}"`
  (DESIGN §11.398).
- `[books]` **A key of `same` that is empty on the rows that ask is told** (SR314, DESIGN §11.397): `all(検査, any(成功 after this
  by 元, wc))`, the rows of 検査 writing no wc, was false of every row with nothing said; before the answer to a question too.
- `[books]` A window of a table named goes along that table's rows on a row of its subset too, `all(検査, prev(logs.内容 by 元)
  has "…")`: it was refused there, and read in `where` (DESIGN §11.397).
- `[books]` `{{ check … show "（残り {} 件）" }}` puts the number at the `{}` (DESIGN §11.397).
- `[books]` **A run of digits in `shape(…)` is `<n>`**, as `<hex>` and `<guid>` are; it was `9`, which read as a number the row
  held (DESIGN §11.397). **Answers change** in a book that compares a shape with a text.
- `[books]` A place that begins no row, `after "app.log:56"`, says where the row above it is (SR310).
- `[books]` **A `!=`, `not in` or `not has` that takes mostly empty cells is told** (SR313, DESIGN §11.396): `count(logs where
  結果 != 0x0)`, 結果 read by a `find`, counts the rows that write no 結果 too. What it means is as it was; the finding says how
  many, before the answer to a question too, with the two ways that say which: `結果 is not empty and 結果 != 0x0`, `(結果 is
  empty or 結果 != 0x0)`.
- `[books]` **`value NAME = ROW` names a row and stars nothing**, `mark NAME = ROW` names it and stars it, as `subset` and
  `mark where` do for the rows of a condition (DESIGN §11.396). A value that finds no row is told (SR254).
- `[books]` A part of a condition that is a subset's own is told by its name (SR283): `警告以上 and not (…)`.
- `[mcp]` `[cli]` An overview has the silences that are no rhythm first, and says where an id joins rows of one thing,
  `Request(<hex>): …`, with the `find` and the pivot that give a row for each (DESIGN §11.396).
- `[books]` **A `find` reads a level and a time as a `format` does** (DESIGN §11.395). **Answers change**: `find 内容
  "!{重さ:level}! ({コード:hex})"` kept `ERROR` and `WARNING` as they are written, and `重さ >= "Warn"` was of no row with
  nothing said; they are Error and Warn now, and `{日:datetime MM/dd/yyyy}` of a `find` is a time.
- `[books]` **A code is compared with a number written in hex** (DESIGN §11.395): `コード = 0x80070005`, `hr in (0x0, 0x103)`,
  `hr >= 0x80000000`, with no `hex(…)` around it, however the log writes its zeros. `hex(…)` is to sort by or calculate with.
- `[mcp]` `[cli]` The draft of a log whose marks are followed by a code, `!ERROR! (0x80070005)`, reads the code too; the
  overview of a log has the commonest kinds of row at Warn and above apart; the answer to a book written says a subset in
  a line, how many and its first row (DESIGN §11.395).
- `[books]` That a cell is filled, `版 is not empty`, is no condition to name (SR283); and a name in a page is
  `App_2026-12-09_1.log:4`, not full of `\_` (DESIGN §11.395).
- `[books]` **A row of a `subset` is the row of its table** (DESIGN §11.394): `沈黙 where 後 = 印` with `mark 印 = first(失敗)`,
  `失敗` a subset, was refused. So is a row of a table that only takes some rows of another, or of one of several sources.
- `[books]` **The place of a line is a moment after `at` too** (DESIGN §11.394): `first(稼働 at "Agent.log:120")`, the run that
  line was written in, as after `after` and `during`; the question `稼働 at "Agent.log:120"` of a pivot or a pair gives that
  row, where it showed the line. A text that is no place says how one is written, and which files have it in their name.
- `[mcp]` `[cli]` **A claim asked and not so says of which rows** (DESIGN §11.394): `all(…)` and `count(…) = 0` of a question
  give how many, the first and the question that lists them, as a `check` does. It was `false` alone.
- `[books]` The overview writes the rhythm of a writer in bursts under the pair of its silences, `col 普段 = median(長さ by 発信)`,
  to tell a stop from it (DESIGN §11.394).
- `[books]` **A table quoted within a sentence of a page is said** (SR311, DESIGN §11.393): it cut the sentence in two with
  nothing said. A number alone between the braces, `{{ 21 }}`, is a number typed (SR268).
- `[books]` **A number of a file's name is shown as the name writes it** (DESIGN §11.393): `{pid:int}` of a `filename` is
  12524, not 12,524. It is a number still.
- `[books]` **Excel counted a row in a table of no rows** (DESIGN §11.393): in the workbook of an export, `count(残り) = 0` was
  FALSE and the smallest of no rows 0, by the empty row an Excel table must have. `countDistinct(… where …)` of a table of
  one row was #VALUE!.
- `[books]` The overview says silences as long as one another once, with how many there are, and those below them are seen
  (DESIGN §11.393).
- `[books]` **`during ROW to next` of a row of any table** (DESIGN §11.392): from a line of a log, or a row of a table of its
  restarts, until the next row of that table, with no end after its last; `after ROW to next` without the row itself. It was
  of a row of a pair alone.
- `[books]` **A count of the rows `before` a time that is empty is a mistake, not 0** (DESIGN §11.392). **Answers change**:
  `count(… after this before this.次)` on the last row, which has no next, was 0 with nothing said; `count`, `sum`, `any`,
  `all` and the like by a time of the row that asks that is empty are SR306.
- `[books]` **A `.json` file of one object over several lines is a table** (DESIGN §11.392): a row for each value in it, where
  it stands (`path`), its key and the value, named by the line it is written on. It was refused.
- `[books]` **`lines` chooses the lines of rows of JSON** (DESIGN §11.392): it was read past there with nothing said, and still
  every row was read. Of a file that is not read line by line it is refused, with the `where` to write.
- `[books]` SR259 (lines not read that begin as rows do) leaves out those a table `from TABLE lines "…"` reads; SR227 says
  which columns hold a secret, and the question for the rows (DESIGN §11.392).
- `[mcp]` A finding that names lines of the book in its words is no new finding when those lines have moved. The guide's
  part `write:all` is gone: it was more than one answer holds; `write` and `write:logs` are its two halves (DESIGN §11.392).
- `[books]` **A check is given a name without a label** (DESIGN §11.390): `check NAME EXPRESSION`, shown and quoted by its name. A claim
  of every row that fails for several says the question that lists them. SR268 leaves alone a number that is in the check the
  page says by its name.
- `[mcp]` **A question whose `where` has `this`, or an aggregate of another table, was refused** ("no column 'this'", DESIGN §11.390).
  An edit by `block` or `rename` leaves `old` out.
- `[editor]` **The rows of a preview could fail to be shown just after a cell was typed** (DESIGN §11.391): now and then, the rows
  asked for while the preview was being put together were answered with an error.
- `[books]` **What the code review of 2026-12-22 found** (DESIGN §11.380). **Answers change**: under a condition of time, or
  among some of the rows, the first column of `by` had an empty cell and the text "" as one group, as nowhere else; and in a
  pivot, an aggregate with both a time and `by` counted the rows of the whole table, not those of the group. `終了.id` of a
  pair `by` a column of rows of a table was a mistake (SR303). `= 100% : int` is shown as `1`, not `100%`.
- `[editor]` **An edit or an export while the book is calculated** (DESIGN §11.380): past a second, an export wrote the book of
  before and an edit was made on its lines. The export waits; the edit is refused with why. In the preview, a filter and a
  sort stay with their column when the book has a column more or fewer; the marked rows alone follow the marks after a
  cell is typed too; and in a pivot laid out as an outline the next marked row is the one gone to.
- `[editor]` **Ctrl+↓ goes to the end of a large CSV file at once** (DESIGN §11.382): down sixteen million rows it took eight
  seconds, with the grid answering nothing meanwhile; now it takes no time to be seen, in any column (DESIGN §11.385). Pressed while the file is still being read,
  it goes to the last row once all of it is, not to the last of the rows shown first; so does Ctrl+End. And the rows in
  view stay in view when all of the file is read.
- `[editor]` **A table of more than some 330,000 rows was scrolled past its end** (DESIGN §11.383): at the bottom of the scroll
  nothing was seen. And ↓ and ↑, a row at a time, could take the cell out of sight there, and the frame of the cell went a
  row too far before it stood on its cell (DESIGN §11.384).
- `[editor]` **Ctrl+Home, Ctrl+End and the other keys that jump, with no cell selected** (a file just opened, or a filter just put on)
  go there with the frame of the active cell; the grid was scrolled and no cell had it (DESIGN §11.386).
- `[editor]` **The grid does not flicker as it is dragged by its scroll bar** (DESIGN §11.388): its cells were empty nearly all the way.
- `[editor]` **The box a cell is typed in stays as the grid is scrolled** (DESIGN §11.389): the first scroll closed it and wrote what was
  in it. Typed on into, the cell comes back into view.
- `[editor]` **The keys move the cell after Ctrl+PageUp and Ctrl+PageDown, and after another tab** (DESIGN §11.387): they did nothing until
  the grid was pressed. Ctrl+PageUp and Ctrl+PageDown go to the tab beside, and no longer a page of rows as well.
- `[files]` A CSV file that is saved keeps who may read it (it took what its folder gives). On Linux `Data.csv` and
  `data.csv` are two files to the editor and to `soro_editRows` too.
- `[mcp]` A client whose roots are no folders of this machine (`vscode-vfs:`) gets no file written; the pictures of an
  exported page are not written, nor taken away, through a link that leads out of its folders.
- `[cli]` `soro check --json` of several books has one that cannot be read, with `error`.
- `[excel]` How long a row of a pair took, `col took = ended - began`, is empty in Excel too on a row nothing ended: it was
  minus 46,388 days there, the empty end taken for 0, with no note (DESIGN §11.459). What is calculated of it, `/ 1min`, the same.
- `[excel]` **How far two times are apart is in Excel what the book has** (DESIGN §11.462): five minutes between two times
  of a log were 5.00000000582 minutes there (and shown so in a wide column), 7.2 s were 7.19999992, and
  `took.seconds >= 7.2` was FALSE where the book has true. A time in Excel is a number of days, exact to half a
  microsecond or so: the difference of two is written rounded to what the times are written to (the millisecond for
  most logs, `ROUND((ended-began)*86400,3)/86400`; times finer than 10 µs are left as they were, as are two days). A
  length of time written in a formula, `17min`, is its seconds over 86400 (`(1020/86400)`), a number in seconds made a
  length of time is divided by 86400: written as a decimal of a day, Excel kept fifteen digits of it, cut off, and
  `sum(took) = 17min + 7.2s` did not hold there.
- `[excel]` Seconds added up and held against a length of time, `check sum(t.wait) = 91.5s` of a column `wait : s`, or
  `max(t.wait) <= 2min`, were seconds against days in Excel, FALSE where the book has the check hold (DESIGN §11.462):
  now `(SUM(t[wait])/86400)=(91.5/86400)`. What `sum`, `avg`, `min`, `max` and `median` come to is known to be what
  their column holds, so that `took / sum(took)` is a formula too, where it was written as values.
- `[excel]` A column of times or of lengths of time that has parts of a second is shown to the millisecond in Excel, as
  the book shows it (`0:00:07.200`, `10:07:13.250`): 7.2 s were shown as `0:00:07`, and the times of a log to the second.
- The report of a pivot that could not be made had an empty line under it, for the names of columns it does not have.
- `[editor]` After `sum(ms by ` VS Code offered `all`, which is refused there.
- **What is empty for a row that is not there is that in its cell too** (DESIGN §11.464): `col took = ended - began` of a
  pair and then `col mins = took / 1min`, in the pair or in a table made from it, was a mistake on every row nothing
  ended, "'took' is empty, and an empty cell is not zero", where `(ended - began) / 1min` in one formula is empty.
  A column that reads such a cell now calculates what the one formula does: `took * 2`, `took + 1min`,
  `round(took / 1h, 2)`, `took.seconds + 1`; `col before = prev(at)` and `at - before` on the first row;
  `n - first(T where …).n` where no row is found; `max(jobs.ended - jobs.began)`. Said as before: a comparison
  (`took > 1min`), a sum with the row itself (`next(n) + n`), `sum` and `avg` over the column, an empty cell of the
  data. **Books that change**: those that read such a column in another formula lose the SR301 of those rows, which are
  empty (with `?? value` written, nothing changes). In Excel the formula is empty by the cell it reads.
- **A table made from a pivot has the rows of the pivot** (DESIGN §11.465): each the time from the first of the rows it
  is made of to the last, as a table made from a pair has the pair's, whatever is said of a time. `table busy from
  perHost` (with a `where`, a `sort`, columns of its own) took each row for the moment it began:
  `count(busy where at outage)` was the rows begun at that very time, where the pivot's are those the time falls in;
  `during busy["a"]` was refused, and `after busy["a"]` was after it began. **Books that change**: those that ask such
  a table `at` a time, or say `after` a row of it; `at` and `around` a row of it are refused as of the pivot's (the
  moment is said by a column, `busy["a"].first`).
- `[excel]` On a row of a pair nothing ended, `(ended - began) + 1min`, `(ended - began).seconds` and what is calculated of
  them are empty in Excel as in the book: they were `#VALUE!` there, with no note (DESIGN §11.463).
- What is refused of an order within an aggregate says a way that is read (DESIGN §11.463): a rank by several keys was
  told to be `rank(…)` under a table in that order, which is refused there (now `cumsum(1)`, `cumsum(1 by K)`), the
  first and the last by several `first(NAME …)` of that table, and an order by an aggregate
  (`cumsum(1 sort count(t same kind))`) the column to make of it, `col NAME = count(t same kind)`.
- `[excel]` Two times apart are rounded to what they are written to however each is said (DESIGN §11.466): the row named
  by its key (`at - logs["a"].at`), the row a cell names (`at - ref.at`), the one of two that is there
  (`(stop ?? at) - at`, `if(stop is empty, at, stop) - at`), the later of two on the row (`max(at, stop) - at`), a time
  cut to a step (`at - floor(at, 1min)`). They were left as they are, and 7.2 s were 7.20000055 there. How far a row is
  from one named by its key, divided by a length of time (`(at - logs["a"].at) / 1min`), is a formula, where it was
  written as values. Of times written finer than 10 µs (the seven digits of many logs), which are not rounded, the
  workbook says once that how far apart two of them are may be a microsecond off the book's.
- `[excel]` A time written in a formula has every digit of its second there, `10:00:00.1234567` as
  `TIME(10,0,0)+(0.1234567/86400)`: what was finer than a millisecond was left out, and a comparison with the time, or
  how far a row is from it, was up to a millisecond off the book's.
- `[excel]` What searches a text or reads it to its end (`has`, `ends`, `len`, `right`), of a column where a cell holds the
  beginning of a longer text (the 500 characters a row of a log keeps of the lines under it), is exported as values,
  with a note (DESIGN §11.466): the book reads such a cell whole, from its file, and the workbook holds it as it is
  kept. `len(body)` was 547 in Excel where the book has 953, and a text past the cut was not found there, with nothing
  said. Columns with no such cell are formulas as before.
- `left` and `mid` that go past what a row of a log keeps of the lines under it (500 characters) read the cell whole,
  from its file, as `right` and `len` do (DESIGN §11.466): `mid(message, 790, 20)` was empty of a text `len` says is 826
  long, and `left(message, 600)` the 500 characters with the words of the cell's mark after them, with nothing said.
  **Books that change**: those that read such a cell past its 500 characters with `left` or `mid`.
- **Rows of a log that differ only past what a row keeps of the lines under it are no longer one key** (DESIGN §11.466).
  Two rows whose lines begin alike for 500 characters and differ after them (the same exception with other frames further
  in) held the very same text, and were one value of `countDistinct`, one row of a pivot, equal by `=`, alike by `same`,
  with nothing said. The mark of a cell that was cut ends with a number of what it leaves out, `… cut at 500
  characters, 2 more lines left out, rest 3fa9c21b77e0`: the cells are the same text when the rows are, and not
  otherwise. The number is told with a key of the machine's own (kept with the cache of made files), so that it says
  nothing of a secret past the cut in a page handed on; it differs from one machine to another. **Books that change**:
  those that group or compare by such a column. What is made of logs is made again, once.
- A column named `same` is put in order by turned around too, `rank(sort same desc)`: it was read as a `same` clause and
  refused, where `sort same`, `by same` and `where same = 1` read the column.
- `[excel]` An aggregate `by` a column that holds both empty cells and the text "" is exported as values, with a note: Excel
  has the two as the same, and its formula counted them together.
- `[excel]` **Formulas that Excel calculated otherwise than the book, without a word** (DESIGN §11.381). An empty cell was 0
  and false to them (`count(t where 量 = 0)`, `where 量 < 10`, `col 写 = 量`, the month of an empty date). `a` and `A` were
  one text (`by`, `=`, a row found by its key, the keys of a pivot), and `*` `?` `~` in a key were wildcards. A column that
  names a row of a table keyed by a number or a date found nothing (`#N/A`), and `count(t where 品.単価 > 15)` was of one
  price for every row. Where a column holds such cells the formula tells them apart now, and texts compared with `<` are
  exported as values, with a note. Books exported before are worth exporting again. (Writing the file is quicker; one of
  many columns with empty cells, shown again in another table, is larger.)
- `[release]` `SHA256SUMS` and the attestation are of the files the run made, not of all the Release holds.
- `[books]` **`exclude` in a book that is edited** (DESIGN §11.374): an `exclude` line written under a table left what
  read the column (`col 倍 = v * 2`) as it was before the line, and a sum stayed what it was when only a `value` its
  condition reads was changed, until the book was opened anew. What a cell is left out by is read with the cell now.
- `[books]` **A column of a `pair` named as the key of its source** (DESIGN §11.374): `col 長さ = 後 - 前` of a table with
  `key 長さ` made the book fall over (the `soro` command with it). Such a pair has no key.
- `[books]` **`places` and `sig` in a book that is edited** (DESIGN §11.375): written under a table or changed, they left a
  `view` of it, a chart and what a text quotes with the digits of before, until the book was opened anew.
- `[editor]` **★ Marks in the preview** (DESIGN §11.376): the marked rows alone stayed those of the marks before when a mark
  was written, changed or taken away; in a pivot laid out as an outline ★ changed nothing; and a table none of whose rows
  is marked was emptied by it (it is told, and its rows stay). The row selected stays selected and in sight when ★ is
  pressed (§11.377): a marked row chosen, then every row shown again, is seen with the rows round it. So it is when a
  column's filter is changed or taken away, in the preview and in the grid of a CSV file.
- `[books]` **A column of a source, of a table with a `full join`** (DESIGN §11.379): of a table of several sources
  (`from a as x, b as y`) joined in full, `count(T.x.col)` made the book fall over where the table joined had rows of its
  own, and `col c = x.col` was a mistake (SR201) on those rows. They are empty there.
- `[editor]` **What an export to Excel says** (DESIGN §11.378): the columns written as values were told a note to a column,
  273 of them of a book of a log with eleven subsets, all in one notice that hid its buttons. A note to a reason now, and
  the notice says how many there are, with `Details` to read them. `soro export` and `soro_export` say them so too.
- `[book]` **`after this` of a table of several files** (DESIGN §11.363): of a table that reads several files and puts
  their rows in the order of their times, `after this` and `before this` read the time of another row (the row was named
  by its place in the order of the files): `any(logs where … after this within 5s same 元)` held of 4 rows of 244. `this`
  is that row now. **Answers change** of books that wrote `after this`, `before this`, `during this` or `at this` over
  such a table.
- `[grammar]` **`after ROW` and `before ROW` of a line** (DESIGN §11.363): of the very time of the line, the lines of
  its own file are after it or before it by where they are in the file; those of other files are neither (SR289 says
  how many). `before this within 1s` is "just before", the line of the same millisecond above it too; `after 印.時刻`
  is after the time, in every file alike. **Answers change**: counts `after` and `before` a line of a log take the
  lines of its second written after it (before it) in its file.
- `[speed]` **`by` with a time within an aggregate** (DESIGN §11.363): `any(logs where … before this within 1s same 元)`
  went over the rows of the file for each row that asked (16,000 rows: 15 seconds); it is found by the time and then
  the file (0.13 seconds).
- `[grammar]` **Within an aggregate the condition follows the column** (DESIGN §11.363): `min((T where C).COLUMN)` is
  refused with `min(T.COLUMN where C)`. `around (T where C).COLUMN` stays.
- `[page]` **A claim that fails says how many beside the sentence** (DESIGN §11.363): `✗ (5 rows)`, `✗ (3)`; what it
  came to and where the first row is, in the finding (SR264).
- `[finding]` **SR299** (DESIGN §11.358): a `find` that begins with the mark of one level (`find 内容 "!ERROR!
  ({コード:hex})"` under `level "!ERROR!" Error, "!WARNING!" Warn`) fills its column on that level's rows only; rows of
  another level that write the same after their own mark are said, with the `find` of every level (`"! ({コード:hex})"`).
- `[tool]` **inspect** (DESIGN §11.358): the start of a folder in the user's own writes it `%LOCALAPPDATA%/…` (or
  `%APPDATA%`, `%USERPROFILE%`), as the book's finding asks, not whole.
- `[book]` **What the code review of 2026-12-21 found** (DESIGN §11.355): a condition found by one of the fast ways
  took what another way kept of its rows, by whichever row asked first (a row whose cell failed; now each way keeps
  its own). Values are grouped and told apart as `=` tells them (`by` of a fit, a question's groups, `countDistinct`, a
  chart's lines): the text "1" and the number 1, 1 m and 1 s are two; 50% and 0.5, a day and that day at 00:00 one, in a
  pivot too. A calculated column's type checks results of every kind (`"foo" : m`, a time under `: date`: SR302); a
  day under `: datetime` is that day at 00:00. A key of several columns whose texts hold the letter that joins them is
  its own key. A text or a number among the moments of `around`, or as the time of a row a time's word asks of, is
  said (an empty one is still no time); so is `at` of a row of a pivot wherever it is asked (`this.at`, `.at`, `show
  at`, a table made from it). A bound that cannot be compared is said beside an empty one written first. `mod`
  refuses a divisor of another unit. A claim kept to a log that is not there is `–` however the condition keeps it
  (`!=`, `in`, `not in`, `or`, a column of the condition) and of a table, a pivot or a subset whose own `where` keeps
  it so. `gap usual` is of the times there are: a time that failed is its own mistake, not every row's, and a gap back
  in time is not counted. `stdev` and `var` of large numbers that change a little are of the changes. The weights of a
  `fit` are put to a mean of 1 (its `xAtError` was otherwise of the scale they were written in). A claim kept to some
  sources in a way that cannot be followed (`元 = first(…).内容`), where one of them is not there, is `✓?`. A fit
  whose table is put in order or kept by what reads the fit is a ring (SR215) however the book was made. A row whose
  `by` or `where` cannot be told (a cell that failed) is a mistake of the rows of `prev`, `next`, `cumsum`, `last N`
  and of a pair whose answer it may stand in alone: one unreadable line of a log made every row of a pair by its
  writer a mistake. `runStart` and `runEnd` say a text in the column of times on the first and the last row too. The
  rows of a pivot by numbers or days are in their order with an empty value and a mistake among them (after them).
- `[cli]` `soro check` tells apart books whose names differ only in capitals where the system does (Linux).
  `soro query --rows N`; after `--`, all is the command's own (a question that begins with `--`).
- `[lsp]` The language server says it counts places in UTF-16 (`positionEncoding`), and ends with 1 when told to end without `shutdown`.
- `[mcp]` A client that says it has roots and does not name them when asked gets no file written (it was written
  anywhere). What the server reads is not limited to those folders, on purpose: docs/SECURITY-REVIEW.md says why,
  with what the extension runs before asking and the book opened in VS Code. A path with `%` is not opened in VS Code
  on Windows (cmd.exe would read it as a variable): the answer says the line to open it by.
- `[release]` The release stops before anything is made when the tag is not the version of the topmost section of
  CHANGELOG.md. Every NuGet package is the one `packages.lock.json` names, restored in locked mode. A release carries
  `SHA256SUMS`, a provenance attestation of each file (`gh attestation verify FILE --repo yotsuda/soro`) and an SBOM
  (SPDX).

- `[book]` **`subset NAME where CONDITION` under a table** (DESIGN §11.349): one line names the rows a condition keeps,
  read as a condition of a row (`where 失敗`, `not 失敗`, `count(where 失敗)` in a pivot, `mark where 失敗`) and as those
  rows (`count(失敗)`, `first(失敗).時刻`, `失敗 show …`, `{{ 失敗 }}`); not shown, no tab, no star. A condition's
  column `hidden col NAME = CONDITION` and a mark of rows at the margin `mark NAME = TABLE where …` are refused with the
  line to write. `count(失敗)` in a pivot or a question by groups is refused (SR216): it is all the rows, not each
  group's. SR285 is gone with the marks of rows.
- `[book]` **`around` of a row's condition takes the moments a table's `where` takes** (DESIGN §11.350): in a subset
  and an aggregate, `around A, B within 1s`, `around 落ち within 1s` (the rows of a table, a subset too) and
  `around 終わらない.開始 within 1s`, `around (ジョブ where 終了 is empty).開始 within 1s`; it took one row or time. The
  moments are read one way wherever `around` stands; a table's `where … around` is read as the book is (SR111 at its
  line), and a moment whose time is a cell that failed is said, not passed over.
- `[book]` **A `?` that ends a `find`'s format is a letter** (DESIGN §11.348): `find(内容, "ODSP_Sync_Client/{}?")`.
- `[answer]` **An aggregate of a row that asks about it, under a question's `where`, is said to go over the rows kept**
  (DESIGN §11.348): `last(版 before this.時刻) where changed(版)`; of all of them, `last(logs.版 before …)`. A name a
  question gives a formula that a column of the table has too is said; a question of rows after commas is said to be
  asked alone.
- `[book]` **An empty side of `and`, `or` is decided by the other side, whichever side it stands on** (DESIGN §11.345), as
  an error is: `prev(失敗 by 種類) and 結果 = "ok"` was an error on every first row of a group, and `結果 = "ok" and
  prev(…)` only where the result was ok. Where the other side does not decide, it says to write `prev(…) ?? false`.
- `[book]` **`at` of a pivot is refused** (SR208, DESIGN §11.345): no row of a pivot is written anywhere, and it was
  empty without a word. Where the rows it stands for are written is `first(at)`, `last(at)`.
- `[query]` **A column of the rows shown by groups** (`logs show 時刻 … by 型`) is refused once, with `first(時刻)`
  (DESIGN §11.345); each cell was "unknown name". A check written whole in a page, `{{ check NAME "LABEL" … }}`, is told
  the line of the book it is and `{{ check NAME show label }}`.
- `[book]` **A word that says something in words takes it in quotes** (DESIGN §11.344): `book "保守見積"`, `note "…"`
  (under a table, a pivot, a pair, a compare, a view, a chart, a fit, a column and `book`), as `title "…"` did. A `note`
  or `book` unquoted is no longer read: it is refused with the quoted line. A line of a text under `about` written not deep
  enough that begins with `note` was read as the table's note, with nothing said; now no line of a text can be one.
- `[book]` **`min(at)` and `max(at)` are refused** (DESIGN §11.343): a place is a text, and the least of them is the
  first in the order of letters (`…log:1000` before `…log:991`, one file before another by its name), not the first row.
  The place of the first and the last row in the order of the table is `first(at)`, `last(at)`.
- `[book]` **`{{ check NAME show label }}`** in a page (DESIGN §11.343, §11.358): the check's label and its sign, where
  the sentence is the claim itself (`StandaloneUpdate のどの実行も… ✓`). What stands beside the sign is said by `show`
  alone: `show`, `show "件"`, `show label`; `{{ check NAME label }}` is refused with it.
- `[finding]` **SR297** (DESIGN §11.343): the rows of a pivot named as another column of its source (`rows 日 =
  時刻.date` where the table has `日` of its own): within an aggregate of the pivot the name is that column, out of one
  the row's value.
- `[tool]` **inspect** (DESIGN §11.343): a pattern of files whose marks of how grave a line is differ is one kind, as a
  folder said; a draft writes the `filename` the names of its files say (`{種類}_{開始:datetime yyyy-MM-dd_HHmmss}_…`).
- `[book]` **`sort` takes a formula, as `by` does** (DESIGN §11.341): under a table `sort len(内容) desc`, under a pivot
  `sort count() desc` or `sort 最後 - 最初 desc`, and in a question, of each group or each row. A name is the formula of
  its column, so `sort n desc` is as it was; a formula a table has a column of is that column. Within an aggregate too
  (DESIGN §11.342): `cumsum(金額 sort 時刻.date)`, `last(名前 sort len(名前))`, and what `largest` and `smallest` choose
  by, `largest(沈黙, 後 - 前)`: a formula of each row (not of `this`), in a book and in a question.
- `[book]` **An end of a pair held against a row is that row** (DESIGN §11.340): `first(沈黙 where 後 = 失敗)` is the
  silence a row ends (it was "cannot compare a date and time with a row", though `後.at` and `後.内容` were its row's).
  A name a row does not have, of a pair or a pivot made of its rows (`失敗.前`), says that table and how to reach it. A
  question's `prev(…)` or `next(…)` without `by`, over a table of many files, says where the row before or after is of
  another file, with `by` for the same file. The draft of a folder says how many rows each table of a database it puts in has.
- `[book]` **Two counts of as many things are no claim that they are the same ones** (DESIGN §11.339):
  `countDistinct(logs.元 where 失敗) = countDistinct(logs.元 where 種類 = "StandaloneUpdate")` held 15 = 15 and got its
  ✓, though a failure in a file of another kind and a StandaloneUpdate file without one hold it too. Said (SR282, `✓?`),
  with what says "each of them": both conditions on one side where the kind is of the whole file, else a pivot of the
  files. A sort written as a formula `show` names says the name (`sort n desc`); `: hex` says `hex(コード)`; the
  overview says how far apart the bursts of a writer that writes in bursts are. The guide said a row with an empty cell
  is never chosen: `!=`, `not has` and `not in` choose it, and now it says so.

- `[book]` **`count(重さ = "Error")` is refused** (DESIGN §11.338): true and false are both values, so it counted every
  row (769 where 45 were meant) and said nothing. The rows where it holds are `count(where 重さ = "Error")`; a column of
  true and false counted alone, `count(エラー)`, is refused the same way. The
  draft of a folder names the columns of the tables of a database it puts in.
- `[logs]` **How grave a line says it is, inside it** (DESIGN §11.337): `level "!ERROR!" Error, "!WARNING!" Warn`
  under a table of a log of lines makes `重さ`, as of sections, and the draft writes it when the lines hold such marks.
- `[book]` **Of the rows an aggregate counts, a window and where each row is** (DESIGN §11.337): `max(runs(logs.時刻 gap
  1s) where 失敗)` (how many times it happened) and `max(cumsum(logs.件数) where …)` were "no table here";
  `countDistinct(logs.file() where 失敗)` says in how many files, as `countDistinct(file())` does in a pivot.
- `[query]` **Moments whose windows meet are one** (DESIGN §11.337): `around … within 2s` gave the same rows twice under
  two moments two seconds apart; they are one, "2 moments whose windows meet". Words of `has any` alike but for their
  capitals are counted as the one word they are, and a time held between two by hand is said as `during A to B`.
- `[book]` **What a file's name says, a column each: `filename "…"`** (DESIGN §11.336): `filename
  "{種類}_{日:date}_{_}_{pid:int}-{tid:int}.log"` under a table of files reads each file's name as a `format` reads a
  line, a column on every row of the file. A file whose name is not written so leaves them empty, said once (SR296).
- `[logs]` **Logs in UTF-16 with no mark before them are read** (DESIGN §11.336): they were "no text (a binary file)"
  to `soro_inspectFile`, which said to leave them out. What a folder does not read is said by its endings, as many of
  each. The draft reads who wrote a line before its colon (`{発信}: {内容}`) when every line writes one. A folder whose
  only tables are of a database gives its draft.
- `[logs]` **The overview says the time between files apart** (DESIGN §11.336): of a log written a file a run, the
  times nobody wrote from the last row of one file to the first of the next are no silence of the writers; said in a
  line, how many and how long they usually are.
- `[book]` **A column not shown says so on its own line: `hidden col`** (DESIGN §11.335): `hidden col 失敗 = 状態 =
  "FAILURE"` in place of `col 失敗 = …` and `hide 失敗`, the name written once. It takes all `col` takes (a type, `?`,
  `from`, the lines under it), under a table, a pivot, a pair or a compare. `hide` names the columns with no line of
  their own (of the file, of a pair or a pivot); a `hide` of a column that has one, and a `show` of one of `hidden col`,
  are refused and say how to write it. Findings that ask for a column of a condition say `hidden col NAME = …`; the
  preview hides and shows such a column by the word on its line.
- `[book]` **The end of a pair that lasts until the next begins has a name** (DESIGN §11.334): `end 終了 = next`, as
  every end is named (`end next` is no longer read). `終了` is the row that begins the next of its `by` later than it:
  its time (`終了 - 開始` is how long the run lasted), `終了.at`, `終了.COLUMN`; empty of the last. A pair of a run that
  stopped early no longer needs writing again with an end of its own to say how long it lasted.
- `[book]` A key of a pivot that is empty is listed `(empty)` in an answer and a page (DESIGN §11.334).
- `[extension]` **The extension carries the command line**: `soro new`, `soro check`, `soro export` work in VS Code's
  terminals with nothing more to install (the folder the extension carries is put first on their PATH). A customer's
  zip, right-clicked in the explorer, is a book beside it, as a folder is (*New Soro Book of What Is in Here*).
  docs/SUPPORT_LOGS.md says how to install (section 0).
- `[book]` **A database is read as a folder of its tables** (DESIGN §11.317): SQLite (`from "History/urls"`, a
  browser's history; `from "*/state.db/jobs"`) and LiteDB 5 (`from "queue.v5.db/LogMessage"`, a collection), known by
  their bytes, not their names. A copy is read, with its log (`-wal`), so a program may hold the database while it is
  read, and it is not written. A row is named by its rowid (`urls:1234`). An empty collection is a table of no rows, its
  columns those the table types. `soro inspect` and `soro_inspectFile` say a database's tables and a start for each.
  *Books change*: a database was refused ("Soro does not read"); LiteDB 4 still is.
- `[book]` **A text is a line `about` and the Markdown indented under it (what the book, or the table it is under, is about: the word says its part, not its form, DESIGN §11.362); a page, the Markdown under `page NAME`**
  (DESIGN §11.319). Every block of a book ends where the indent does, a text too: no fence. *Books change*: a text
  written between ```` ```md ```` and ```` ``` ```` is refused; `note` under a page is gone (all of a page is Markdown).
- `[book]` **A claim of nothing before the first of those very rows is told however the row is written** (SR275, DESIGN
  §11.333): `before first(runs where errors > 0)` written in place, and the time held against that row,
  `start < first(runs where errors > 0).start`, as `before` a mark of it was. A question's `next` or `prev` under a
  condition that comes to nothing on every row shown says it goes along the rows the condition keeps, and gives the
  column of the table (SR295 in a page). `TABLE at "FILE:LINE" context N` is N lines of the file before and after,
  those of the row with a `*`. *Answers change*: such claims are `–`, not ✓; `context` of a row of one line shows the
  lines about it.
- `[book]` **What each row of a table is asked, written out twice, is told a column of the table** (SR294, DESIGN
  §11.328): `any(log where start around this.time within 10s)` in a check of `errors` and in a page's count of a mark of
  its rows is `col NAME = any(…)` under `errors`, read by both. Also: a condition of a pair's own column, of a name the
  row that begins has too, is no longer told a copy of the source's (SR283 told the source's column, empty there); a
  quote of a page that cannot be answered says what went wrong in its sentence without the list of the names there
  are to choose from, which the finding of the line (SR257) gives.
- `[book]` **A `match` that takes what stands between words written is told the `find` that says it** (SR293,
  DESIGN §11.327): `match(text, "FileRepository\\([^\\]+)\\")` is `find(text, "FileRepository\{name}\")`, no regular
  expression and nothing to escape. Also: a whole column of a table of one row is told `only(T.column)`; the draft of a folder reads the tables of a database beside the logs
  that hold rows and say when; a question about one moment cut by `rows` says so; `soro_readBook` with `rows: 0` no
  longer throws on a chart.
- `[book]` **A count over the count of the rows of a pair, quoted in a page, is told it is so many on the whole** (SR292,
  DESIGN §11.326): `{{ round(count(log where … ) / count(starts)) }}` is not "so many each time"; the count each row
  has is a column of the pair, `col n = count(log where … during this)`, and `{{ only(starts.n) }}` says the one number
  they all have, or that they differ. Also: a table whose `time` column holds no letters of a time (the times of a
  database) is told when its rows are not in order (SR261); a question of a pair reads its two ends by their names
  (`starts where 停止 is empty` was refused); writers silent alike are one line
  of an overview.
- `[book]` **A pivot of many empty cells is made at once** (DESIGN §11.325): an empty cell of a sum is 0 in the unit
  of the column's first number, which each empty cell looked for from the column's first row; over a column of no
  number (each cell a mistake) a pivot of 4,604 rows across 530 columns did not end. It is looked for once a column
  (6 seconds). Answers are the same.
- `[book]` **A log of Windows events (`.evtx`) is read as the table of its events** (DESIGN §11.324): `from
  System.evtx`, `from "logs/*.evtx"`, `from "case.zip/logs/System.evtx"`, as Event Viewer or `wevtutil epl` saves one,
  on any machine (Soro reads its bytes; Windows is not asked). An event a row, named by its number
  (`System.evtx:26240`); the columns Get-WinEvent names (`TimeCreated`, `Id`, `Level` as `level()` writes it,
  `ProviderName`, …), then what each event holds by its name (`param1`, `TargetUserName`, `Data1`). The message Event
  Viewer shows is not there: it is put together of the programs installed where the log is read, and its values are
  the columns. `soro inspect` and `soro_inspectFile` say the kinds of event (provider and id) and the columns each
  fills; records that could not be read (a log copied while it was written) are said (SR291). Also: `TABLE at
  "System.evtx:26240"` (and of a table of a database, or of a sheet) says the row's values, where it said "no line".
  Logs of other events read by one pattern, System and Application, are one table of the columns of them all, and a
  folder of them is one table in the book to start from, with a line that says `TimeCreated` is UTC and how `zone`
  tells it by the machine's clock (DESIGN §11.331). `TABLE overview` of such a table is by the log and the machine,
  its kinds by provider and id, and those at Warn and above. An event's number, a record's and a process's are shown
  as Event Viewer shows them, `6006`, not `6,006`.
- `[tools]` **`TABLE overview` of a table of many columns is fast** (DESIGN §11.331): it looked at each column through
  all the rows, reading the file again for each; two logs of events, 473 columns, took 72 seconds, now 3. Written to
  Excel, the same table took 105 seconds for the same reason, now 5 (DESIGN §11.332); the workbook is as it was.
- `[book]` **SR221 says what differs** (DESIGN §11.331): of files of many columns, how many each has and those one has
  and the other has not, not every name of both.
- `[export]` Written to Excel as values, a column of `first`, `last`, `largest` or `smallest` says so by that word, not
  "the name '…' is not known" (DESIGN §11.330).
- `[book]` **`after` a row that has not ended is a mistake, not 0** (DESIGN §11.323): the last row of `end 終了 = next` (or
  any row of a pair no next of its began after) has no end, and nothing could be after it, so `count(… after
  last(起動))` was 0 and a check of it held whatever the log said. It is SR303 now, which says `during last(起動)`:
  what was written since it began. Also: a question that lists rows reads `A not has any (…)` (it failed, "unexpected
  'has'"); `soro inspect` and `soro_inspectFile` answer a path not found with what the nearest folder holds, nearest
  names first. *Answers change*: such an `after` (a column of a pair, `count(app after this)`, is a mistake on the rows
  that have not ended).
- `[book]` **One spelling each, three more** (DESIGN §11.320): whether a text is empty is `is empty` only (`A = ""` was
  the same thing written as a spreadsheet writes it, and is refused with the `is` to write); a day of the week is
  written as `.weekday` gives it, `weekend Sat, Sun` (`weekend sat, sun` is refused); a part of a row's lines in a
  question is `lines 120 to 160`, as `during A to B` says from one to another (`120..160` is refused with `to`).
  *Books change*: those written the other way.
- `[query]` **A place is a text, in quotes, in a question as in a formula** (DESIGN §11.321): `全体 at "Agent.log:120"`,
  `after "Agent.log:120"`, `around "Agent.log:120" within 30s`, as `全体["Agent.log:120"]` and `count(… after "…")`
  were written. A question took it bare as well, and a formula beside it in the same page did not. Bare, it is told
  how to write it. `mark at Agent.log:120` and `from` stay as they are: lines that name files.
  *Questions change*: a place written bare.
- `[book]` **A day, a week, a month is cut by its word** (DESIGN §11.322): a time is cut by `floor`, `ceil`, `round`
  to a step shorter than a day (`floor(時刻, 5min)`, `12h`); a day is `時刻.date`, a week `.week`, a month
  `.yearMonth`, and a pivot runs them `every day`, `every week`, `every month`. `floor(時刻, 1d) every 1d` was the same
  rows written a second way, as times at midnight. *Books change*: a time cut by a step of a day or more, and `every 1d`
  of times or days, are refused with the word to write. A length of time is cut by a day as before.
- `[book]` **A window within an aggregate goes along the rows the aggregate counts** (DESIGN §11.316):
  `median(next(robot.時刻) - robot.時刻 where 失敗)` is the time from one 失敗 to the next, as in a pivot and in a question.
  *Answers change*: it went along every row of the table (from each 失敗 to the next line of any kind). Along every row
  is a column, `col 次まで = next(時刻) - 時刻`. A `hide` line may stand under each column it hides (the preview shows one
  again out of the line that says it), and an `old` not in the book is told where it nearly is.
- `[query]` **An overview of a table of several sources keeps its claim of the source's own table** (DESIGN §11.315):
  `pivot 稼働 from robot` `where 発信 = "…"`, not `from 全体 where 元 = "robot" and 発信 = "…"`, where what the claim reads
  of those rows is robot's own columns. `max(T where C, 時刻)`, written as `largest(…)` is, is told the way it is written,
  `max(T.時刻 where C)`, not "expected ')'".
- `[query]` **A question's condition on a column only a table made of the one asked has is told how to ask it
  there** (DESIGN §11.313): `execution where 重さ != "Info"`, 重さ a column of `全体` (a table of several, `col 元 =
  source()`), is answered "ask `全体 where 元 = "execution" and 重さ != "Info"`", not with a list of the tables that have
  a column of that name. SR283's way to name a condition says its `hide` line too.
- `[books]` **What a sixty-eighth reading of logs found** (DESIGN §11.312).
  - **One condition written under a pivot and of the rows of a pair of the same table is told** (SR283): `pivot 稼働 from
    全体` `where 元 = "robot" and 発信 = "…"` and `largest(沈黙 where 元 = "robot" and 発信 = "…", 長さ)`, `沈黙` a pair of
    `全体`, were not held together, and a pivot's `where` was not looked at. The finding says how to name it once
    (`col NAME = …` under the table), and how each place then says it: `全体 where NAME`, `沈黙 where NAME`, `where NAME`
    under the pivot.
  - **A check's label that types a fact of the data is told** (SR290, information): a day (`12-04`), a time, a count, a
    length. The ✓ beside a label vouches for every word of it, and the check does not hold that day to the data: when
    the logs grow, the label says what was so. Not said of the bound the check holds the data to (`"30 秒以内"` over
    `<= 30s`, or over `within 窓` with `value 窓 = 30s`).
- `[export]` **What a book masks is masked in what is written out** (DESIGN §11.308): a table and a view as CSV, and the
  workbook, which, of a book that hides something, holds every cell as shown and no formula (a formula over a masked
  cell would calculate on the mask).
- `[books]` **A new book is never written over a file that came to be there meanwhile** (§11.309): `soro new`, the
  explorer's New Soro Book, a book with a pivot, and `soro_proposeBook`.
- `[inspect]` A folder's draft is in the order of its paths, the same on any disk (§11.310).
- `[export]` A list of numbers in a list item begins at its number in Word (§11.311).
- `[books]` **What only the book calls is no function written by hand** (DESIGN §11.307): `ended(…)`, `lineHas(…)`,
  `agree(…)`, `compared()`, `differing()` are refused, each with how it is written (`end` under a pair, `内容 line has
  "x"`, a compare's own check, its `state` and `differs`). A word of a formula is no unit: `長さ in where` is refused.
- `[editor]` **Completion offers what the grammar takes next, everywhere** (DESIGN §11.306). In a formula, after a value
  (`and`, `or`, `in`, `is`, `has`, `after`…), in an aggregate (`where`, `by`, `sort`, `desc`, `within`, `to`, `last`), after
  `is` (`not empty`): the words are those the parser reads there, so they keep up with the grammar. Inside `count(T where `,
  the columns of T (the asking row is `this.`). After a row and a point (`first(…).`, `T["k"].`, a mark): its columns, `at`,
  `time`. After the words of a line: `mark where`/`at`, `mask secrets`, `zone`, `weekend`, a pair's `end 終了 = next` and
  `gap … to … over usual`, `through origin`, `subject to`, `every` after `rows NAME = …`, the types of `{NAME:`, and the
  words of a question after `{{ TABLE `. A pair offers `mask` and `stripes`.
- `[preview]` **A pivot's rows chosen in the preview are written into the book again** (DESIGN §11.305). Of a pivot with
  nothing across, or one that counts its rows, nothing chosen was written, without a word (0.3.0 too).
- `[books]` Three things random edits found (DESIGN §11.302).
  - A pivot that could not be made, made in the next version (of no rows), had the names of its formulas looked for
    again: the book calculated from the one before said nothing of a name its source has (SR208), where the book opened
    anew did.
  - A column that a pair or a pivot has a table calculate for it, by a name the book does not write
    (`spans_ended_alone`), is no key (SR205): a table made from that one was given a key of no column, and a book with
    a page threw.
  - A cell worked out while the column of times of its table was looked for no longer keeps that the table was read
    before it was made (SR215): the first row of a table sorted by its own column said so, the others that it had no
    column of times.
  - The same as the first, of the rows an aggregate goes over: `count(p where levle = 1)`, with `p` a pivot not made
    in one version and made in the next, says the unknown name in the book calculated from the one before too
    (DESIGN §11.303).
- `[books]` **What a sixty-seventh reading of logs found** (DESIGN §11.301).
  - **A text with a quote in it stands between backquotes, as the log writes it**: `` find(内容, `process ""{パス}"`) ``.
    A quote written twice inside quotes (`"Started """`) is no longer read: it is refused, with the text between
    backquotes. A text with no quote in it is written in quotes, as ever (one way for each text). The lines of a table
    (`format`, `pattern`, `find`, `level`, …) read their text by the same rule. An answer says such a value between
    backquotes too, so the quotes of the log can be counted.
  - **`every` stands after `across` as after `rows`**, and **steps numbers**: `across 時 = 時刻.hour every 1` gives the
    hours 0 to 23, an hour of no row 0 (a part of a time that comes round, its whole round); `rows 帯 = floor(金額, 1000)
    every 1000` the steps from the smallest to the largest.
  - The columns a pivot's `rows` or a pair calculate in their source are not listed among the source's columns not
    shown: no name of the source reads them.
  - **An overview says once when nobody wrote** (every writer silent at once: the machine off), and then the silences of
    a writer while others wrote, writers that stopped and came back together on one line.
- `[books]` **What a sixty-sixth reading of logs found** (DESIGN §11.300).
  - **`after ROW` and `before ROW` of a line of a log say what they leave out**: the lines of the condition written
    in that line's very second are neither before it nor after it, and a count `after 最初 within 30min` was short by
    them with nothing said. SR289 (information) says how many and how to count them in (`around ROW before 0s after
    30min`), at a value, a mark, a check or a page, and a question's answer says it too.
  - **An end with nothing begun before it names the column that pairs it** (SR262): where each such end has the id of
    a row that began before it (a launch that begins three processes and ends three), `by PID` under the pair.
  - **An aggregate of an aggregate of the same rows is refused** (SR216): `max(count())` of a group came to the
    group's count. The finding says how the most of smaller groups is written.
- `[books]` **What a sixty-fifth reading of logs found** (DESIGN §11.299).
  - **`starts` and `ends` look letter for letter**: `終了コード starts "-1073"` finds the codes that begin so, and
    `状態 starts "5"` the 5xx. They took a number at their inner end as one of its own, as `has` does, and found none
    with nothing said. `has "429"` is still the number 429 alone.
  - **The days of the week are a pivot's rows in the week's order** (`rows 曜日 = 時刻.weekday`: Mon to Sun, not as they
    first appeared), and **`every day` gives all seven**, a day of no row 0.
  - **A `first(…)` that finds the first row of the oldest file a log written in turn keeps** (`stats_log.previous.txt`,
    `app.log.3`) is told it is the first row left, not when it began (SR288).
  - A book checked on part of its files says so at each table's count (`≈42,231 rows`), and its findings' head line
    names SR227's counts among what may be of those files alone.
- `[books]` **What a sixty-fourth reading of logs found** (DESIGN §11.298).
  - **`around` ends a `where` wherever one is written**, as `after`, `before`, `during` and `at` do: of a table, of a
    pivot, of a mark of rows (`mark 嵐 = 全体 where 在庫失敗 around 最初 before 0s after 1h`), alone (`where around …`).
    Its moments may be the rows of a mark by its name (`around 落ち within 2s`) and a row a formula finds
    (`around first(app where …) within 10s`, which was read without its closing bracket). The line `around …` under a
    table is gone: write it at the end of the `where`. A question's "in the book" is one pivot with that `where`.
  - **A share as a percentage: `count(A where …) / count(A) in %`** (`82.6%` in a page), not `text(…, "0%")`.
  - **The same row of a table by keys that are formulas, written out again, is told** (SR287), with `mark NAME =
    TABLE[…]` to name it once.
  - **A book that reads which rows hold a secret** (`secret(…)` in it) is told of them as an information (SR227),
    not warned again at every edit.
- `[books]` **What a sixty-third reading of logs found** (DESIGN §11.297).
  - **`series()` is one writer of a log written in turn**: `console_log` of `console_log.previous.txt`, and of `.old`,
    `.bak`, `app.log.1`. A book to start from says which of a folder's files a row is of by it (`of logs = series()`).
  - **A mark by a place in a folder of logs written in turn is told** (SR286), with the line that names its row by
    what it says and when it was written (`mark 切断 = first(全体 where 内容 has "Disconnected" at 2026-11-18
    08:02:40)`): when the log turned over, the place was another row, with nothing said.
  - **`時刻.weekday`**: the day of the week by its name, `"Mon"` to `"Sun"` in every language, ordered Mon to Sun; a
    text that is no day is refused. In Excel, `CHOOSE(WEEKDAY(…,2),…)`.
  - A condition with a time of the book (`在庫失敗 during 切断 to 再接続`) written out again is told (SR283), as one
    without is; it was cut to its column and said nothing.
  - An overview counts the levels of the rows that have one, and says which writers write none (41 lines of no level
    stood before the levels of the one writer that had them). A question with `has any (…)` says how many of its rows
    each word holds for.
- `[books]` **What a sixty-second reading of logs found** (DESIGN §11.296).
  - **`during A to B`: the rows from one row or time to another, both of it** (`count(全体 where 失敗 during 前のログオン
    to 復帰)`): from when the first began to when the second was over. `after A before B` is between the two and
    leaves out what was written in their very seconds; the bound had to be moved by hand (`before 復帰.時刻 + 1s`).
  - **A pair of the rows of a table of several sources goes by that table's time**, the column its sources read as
    a time: no `time` line. Where there is none, it is said once, not by every line of the pair.
  - **`from "*.txt" except cef, overlay`**: the files another table of the book reads are left out, whatever they come
    to be. A book to start from writes it so (it named eight files, and the ninth of their kind was read twice).
  - **A pair may have a column of its own by a name its row that begins has** (`col 終了コード = 終了.終了コード`;
    it was SR204), and `開始.終了コード` is that row's.
  - `level()` reads a level written with how deep it is: `VERBOSE1` is Trace, `DEBUG3` Debug. `text(n, "X8")` writes a
    whole number in hex (`-1073741819` is `C0000005`).
  - **A book proposed and checked on some of its files says so above its findings**; once a question has read all of
    them, an edit that reads the files as before is checked on them all. Edits refused for a book that cannot be read
    are kept for `draft: true`, as a whole text is.
  - A book to start from tells the clock of the logs that write no zone by when their files were last written (it said
    `zone +00:00` of logs written in +09:00, beside four that write UTC).
- `[books]` **What a sixty-first reading of logs found** (DESIGN §11.295). No word of a book is written otherwise.
  - **A condition written of the rows of a pair, a table or a mark made of another table's rows is told by that
    table's column that is it** (SR283): `largest(沈黙 where 発信 = "Svc", 長さ)` where the table the pair is of has
    `col サービス = 発信 = "Svc"` is answered with `沈黙 where サービス`.
  - A question about several moments: rows alike given by their first are said with how they begin
    (`app.log:2 ×20 (Could not load file or assembly…)`), not by their place alone.
- `[books]` **What a sixtieth reading of logs found** (DESIGN §11.294). No word of a book is written otherwise.
  - **A comparison after a comparison is told how it is written**, in the words that were written: `内容 has
    "timeout" = false` is answered with `内容 not has "timeout"`, `… = true` with the condition alone, `1 < A < 5`
    with `A > 1 and A < 5` (each was "unexpected '='"). Of several things asked with commas between them, the one
    that cannot be read is told by itself.
  - **A table or a mark made of another table's rows shows what that table shows**, where it says no `show` or
    `hide` of its own: the rows of `mark 過多 = 全体 where …` were listed with the columns 全体 hides.
  - **A page that lists the rows of a condition written out elsewhere is told** (SR283): `{{ 全体 show 時刻, 内容
    where … }}` under a count of the same rows, or beside a mark found by them (`{{ 過多 show 時刻, 内容 }}`).
  - **A chart along days, times, months or numbers, read as numbers, says where it leaves a stretch out**: a line
    `2026-11-13 … 2026-11-24 (12)` with what those days come to, where they stand (the twenty largest were listed,
    and that twelve days of nothing lay between two of them was a note under the table).
  - A question: the rows about several moments share out what a moment of few rows leaves of `rows`; a condition
    of the rows after `by` that looks at the rows beside each (`runStart(…)`, `changed(…)`) is no `having`.
  - `[mcp]` The guide: `tasks:logs` says to read `write:logs` before the book is written; conditions that are
    columns are hidden in one line; what each writer writes as it comes up, as a question.
- `[books]` **What an audit of the guide against the tool found** (DESIGN §11.293). Every statement of the guide was
  run; where the tool was wrong, answers change:
  - **An aggregate within another does not say which rows the outer one goes over**: `count(where 金額 >
    avg(取引.金額))` in a pivot counted every row of 取引 in each group; it counts the group's rows above the average
    of all.
  - **A solve that is straight only about the book's values is not called the best**: `if(x > 3, 0 - x, x)` asked
    from x = 1 answered `optimal` with x = 10. What the book comes to at the answer is held against the straight
    line, and it is `not linear`. `subject to x < 5` is refused (it was read as `<=`, and let 5 through of a whole
    number): `<=`.
  - **A table that writes its zone beside one that writes none** is told (SR228, information): whether the two are
    of one clock is not known, and a row of one held against the other may be hours off.
  - **The text over a chart and over a view** is read back as a table's is, and a quote in it that cannot be
    answered is a finding (it was shown in the preview alone).
  - A question takes `around MARK` (a row by its name, as `after MARK`), and `g in SCENARIO` as a page quotes it;
    `order by` and `limit` are answered with `sort` and `top` wherever in a question they stand.
  - `[mcp]` The guide: what it said that the tool does not do is put right (a row of a pair by a key, months filled
    in by `rows`, SR261 of one file, a table by the name of a column on a row, `!= empty`); what `tasks` said again
    of the grammar now points to `write`; no product's own names in the guide, the tools' descriptions and the
    completions.
- `[books]` **What a code review of 2026-12-17 found** (DESIGN §11.292). Answers change where a book leaned on what
  was wrong:
  - **The next of a pair's row is the next of its `by`**: a row of `end 終了 = next`, a row that did not end, `during ROW to
    next` and `after ROW to next` last until the same `by` begins again. Of two writers, A at 10:00, B at 10:01 and A
    at 11:00, the first of A was over at 10:01. Where its `by` begins nothing more, a row of a pair that says what
    ends one (a job by its id) lasts until the next of the pair, as it did; the last row of `end 終了 = next` has no end.
  - **A row whose time is a cell that failed says so** where `after`, `before`, `around`, `during` or `at` asks its
    time, and so does a row of a pivot with such a row among its own: it was a row with no time, and an error
    written on it was counted by nobody. An empty time is no time, as before.
  - `count(T where 金額 > this.A and 金額 < this.B)` with A empty and B a cell that failed is the mistake whichever is
    written first (it was no row with the empty one first).
  - **A claim that leans on a log that is not there** (`table app? from …`): one written under that table, or of the
    table of all the logs kept to that source (`where 元 = "app"`), is `–` (SR284); one of two tables with one of
    them not there, or through a column that counts its rows, is `✓?` (SR282). Each was a ✓. The line `claims of
    the texts` counts the `✓?` and the `–` among those that hold, as the line of the checks does.
  - `runStart(…)` and `runEnd(…)` of the first row and the last, its time none or a cell that failed, are no longer
    true: what every other row without a time says.
  - A column of the row that ends a row of a pair, asked by a question where the book writes none of it, is found
    for all the rows at once, and by the same groups of `by` as the book's own.
  - A window that no row reads says an unknown column after `sort`, and a `last` that differs by the row (`true or
    cumsum(金額 sort 未知列)` said nothing).
- `[cli]` `[editor]` **A book that cannot be read is not written out**, by any way: `soro export` (the workbook and
  `--tab`) ends with 1 and says the errors of its text and names, and so does the editor's Export; only soro-mcp
  refused it. `soro` takes `--rows=5`, refuses an option given twice and an option where a value belongs, and
  `soro check` of several books goes on past a book that throws.
- `[mcp]` **A file is written where it is on the disk**: with a client that names its folders, a path through a link
  (a junction, a symbolic link) that leads out of them is refused. A call that throws is not answered either when
  its line cannot be put in the record (`SORO_MCP_RECORD`). A path named as free is no folder and no dead link.
- `[editor]` A page that writes `SOROCHART0SOROCHART` no longer has a chart put there (HTML, PDF, Word). What a
  score's SVG may hold is narrower (no animation of any kind, no font of its own); the widths of columns the
  preview keeps, and the filters it hands on, are looked at within; five edits of a book whose refusal by the
  editor went unsaid are said.
- `[books]` **A claim that may say less than its sentence is told where its inner part is a column** (SR282, `✓?`):
  `check all(稼働, 直前のStudio)` with `col 直前のStudio = any(全体 where … before this.開始 within 窓)` under the
  pivot, as the handbook has a long claim written. Written so, the weaker claim was told nothing and got its ✓.
  (DESIGN §11.291)
- `[books]` **A condition written out again is told wherever the copies stand** (SR283): in a page, in a mark, in a
  check, in a column of a pivot of the table (it was told of one page alone). Where the table has a column that
  is that very condition, the column's name is said, of a single copy too; where a mark names those rows, the
  mark. Not of the columns of one pivot over the same rows.
- `[books]` **A mark that stars most of the rows of its table is told** (SR285): `mark 接続失敗行 = robot where
  接続失敗`, written for the name alone, starred 26,880 rows of 33,690. The name of a condition is a column.
- `[books]` `count(MARK)` of a mark that is one row says that it is one row of its table, and how the rows a
  condition keeps are named (it was "unknown name", with the name itself among the values listed).
- `[mcp]` `soro_proposeBook` with `show: "findings"` no longer says "lines were taken out" of a page of which no
  line changed (a table it quotes had).
- `[books]` **A pair whose rows last until the next begins**: `end 終了 = next` under a pair, in place of a condition: `終了` is the row that begins the next.
  For a writer that says each start on a line of its log (`start 開始 = 内容 starts "Studio version:"`): a row for
  each start, lasting until the next, so that "each time it starts" can be counted (`count(T where … during this)`
  under it) and held (`check all(起動, …)`). The starts were told by silence alone (`runStart`), which counts a
  pause as a start and a quick restart as none. A pair with no `end` at all is still a mistake. (DESIGN §11.290)
- `[inspect]` A draft names a tag in brackets by what it is where some lines leave it empty (`[]` on 84 lines kept
  `[robot-request-id={…}]?` from being written), a W3C traceparent `traceparent`, and says of a tag named by its
  place when it mostly repeats the first.
- `[pages]` The time over the rows about each of several moments (`{{ T around 印.時刻 within 30s }}`) is written
  as `times "…"` says, as the sentences and the tables of the page are.
- `[books]` **The name of an end of a pair is its row**: its time as a value, as it was, and after a point a column
  of that row, anywhere in the book: `終了.message`, `ジョブ["a1"].終了.at`, and of a silence `途絶.前.at`,
  `途絶.後.at`, `途絶.後.版` in a page, with nothing added under the pair. `end.COLUMN`, which was read under the pair
  alone, is not written any more (**a book that writes it is told `end` is no name**: write the name the pair gave
  its end). An overview's block for the silences no longer adds `col 再開 = end.at`. (DESIGN §11.289)
- `[books]` **A claim that holds has one of three signs**: ✓; `✓?` where a finding says it may say less than its
  sentence (SR282: "within a minute of a start" written as "of any line"); `–` where it holds whatever the data are
  (SR275) or of logs that are not there (SR284). In a page, on the line of a check in the editor, and at the head of
  the report (`checks: 2 of 2 hold (1 of them ✓?: see SR282)`). They were ✓ beside the finding, and the ✓ was read.
- `[mcp]` `soro_proposeBook`, refusing a text at the path of a book it has not read, names a path beside it that is
  free (`logs-2.soro`).
- `[speed]` A condition that holds rows against something of a row that is not there (`price > this.終了.price` of a
  job that did not end) answers at once: it asked every row.
- `[books]` **Whether a cell holds nothing is asked with `is`**: `終了 is empty`, `終了 is not empty`
  (`col 未完 = 終了 is empty`, `start 開始 = initiatedBy is not empty`, `count(ジョブ where 終了 is empty)`). It was `=
  empty` and `!= empty`, and `col 未完 = 終了 = empty` read as one thing given to two names; `=` and `!=` beside `empty`
  are refused now, and told how it is asked. `empty` is still the value of no cell (`if(A > 0, A, empty)`, `A ?? 0`).
  The drafts of `soro_inspectFile` and `soro new`, the blocks of an overview, what the preview writes into a pivot
  and what the findings propose are written so. **Every book that wrote `= empty` or `!= empty` is to be written
  again.**
- `[preview]` `[export]` **A page is the first tab wherever in the book it is written** (several pages: in the order
  written, before every table and chart), and the first sheet of the workbook written out. The tabs were in the
  order of the book, a page after its tables was told to be moved to the top, and one written after four marks of
  rows, which are no tabs, was told so wrongly.
- `[books]` **A name nothing is called by is told the name that was meant**: `unknown name 'levle': did you mean
  'level'?`, of a column, a value, a table (a letter apart; two, of a name of five letters or more), a column a table
  has not, and a check a page names (`{{ check 終わろ }}`: `the book has no check named '終わろ': did you mean
  '終わる'?`). `count(ジョフ)` at the margin, a table's name a letter wrong, said only that `count` had no table.
- `[query]` `[mcp]` Runs a question gave no name head its answer `run` (it was `runs_時刻_gap_usual`), and the key a
  pivot's `rows` gave no name (`rows 版, runs(時刻 gap usual)`) is no longer listed among its columns not shown as
  `_2`: the pivot's line says the key by what it is. A `first(… sort 開始 desc)` refused is told `last(TABLE where
  …)` too, of a table in that order as it stands. SR270 (a length of time typed in a page) says its three ways
  apart.
- `[books]` **Not told any more: what only a book of an earlier way wrote.** A line under a `col` that begins with
  a source's name, a line of a `scenario` without `given`, the lines under a `given`, an `expect` or a `subject to`
  that stands alone, `{時刻:zone}` in a `format`, a check named in a page by its label (`{{ check "…" }}`) and a
  `mark CONDITION` under a table were each recognised and told the new way; they are read as any line, type or
  text nobody knows, and told how such a thing is written now.
- `[books]` **What a column is in one source of a table of several begins with `of`**: `of db = 日時` under its
  `col` (several sources of one formula, `of robot, oidc = 本文 ?? 内容`), as a pivot's column says which source it is
  of. It began with the source's name, `db = 日時`: the one line of a book no word began, told from the lines about
  it by how far in it stood; that is no line of a book now. Every line of a book but a row (`- a, b`) begins with
  its word.
- `[books]` **Three more things are written one way**. Under a
  `scenario`, a `test` and a `solve` every line begins with its word, as every line of a book: `given 売上 = 1200万円`
  under a scenario and under a test alike (a scenario's values had no word, a test's stood under a `given` alone),
  `expect 利益 = 200万円`, `subject to 総費用 <= 450万円`, a line for each; `given`, `expect` and `subject to` alone,
  with their lines further in, are refused. A check of the book is said in a page by its name, `{{ check 終わる }}`,
  not by its label. And how a time is written is said after `datetime` wherever a time is read: of a column of a file
  too, `col 日時 : datetime "M/d/yyyy h:mm:ss tt"` (and `: date "dd.MM.yyyy"`), the column itself then a time, with no
  second column made of it; and a count from 1970 in a `format` too, `{時刻:datetime unixms}`.
- `[books]` **A test expects any condition**, as a `check` says one: `expect 判定 = "合格"`, `expect all(明細, 金額 >
  0円)`. Two numbers alone were compared, and `<` as `<=`: a test that expected less passed on the same.
- `[tools]` `soro_inspectFile` and `soro inspect` say of a column of a CSV file whose times or days are written
  another way (`12/17/2026 9:05:00 AM`, `17.12.2026`) how they are written, and the start they give types it so.
- `[books]` **Four more things are written one way** (a book that wrote the other is told the one): the line a
  section of a log starts with is `start "…"`, as a pair's rows `start` and a run has its `runStart` (it was `begin`);
  what a chart says of itself is in quotes, `title "検量線"`, `xlabel "濃度 / mg/L"`, `ylabel "…"` (read bare too
  before, the quotes of one way the text of the other); a `folder` is in quotes, with a name before it or without
  (`folder logs C:/logs`, the quotes forgotten, was one folder of that whole name); and the width of a histogram's
  bins has its unit right after the number, `bins 0.05s`, as a number is written anywhere (`bins 0.05 s` was read
  there alone).
- `[books]` **One way to write four things** (a book that wrote the other is told the one):
  what an aggregate takes last comes after all that is said of its rows, then a comma:
  `percentile(所要 where 種別 = "x" same 発信, 95%)` (was `percentile(所要, 95% where …)`), `all(T where … by 月, CONDITION)`,
  `largest(T where … same 発信, 長さ)` (which was not read with a `by`). The row of a table by a column is
  `smallest(T …, COLUMN)` or `largest(…)` alone: `first(T … sort COLUMN)` and `last(…)`, the same rows written another
  way, are refused, and `first`, `last` of a table go by its own order (`last(版 sort 時刻)`, a value of a group, stays).
  `around` says from so long before to so long after inside an aggregate as a question does:
  `count(T around this.時刻 before 2s after 5min)`; it took `within` alone there. An order is as it goes or `desc`:
  `sort A asc`, read as `sort A` under a table, in a question and in `rank(…)`, is refused there as it was in an aggregate.
- `[books]` **Files that may not be there**: `table helm? from logs "Helm/*.log"` is a table of no rows where there is
  no such file, and nothing is said: a book kept for every case reads what a product may write, and a customer
  sends some of it. A table without the `?` that finds no file is an error as before (a pattern mistyped is not
  taken for no rows), said once: it has the columns its own lines name (a `format`'s, `names`, each `col NAME :
  TYPE`), so what reads them is of no rows and no error of its own. One kind of log missing was an error of every
  formula that read a column of it.
- `[books]` **A claim of a log that is not there is not borne out** (SR284): `{{ check sum(稼働.失敗数) = 0 }}` of a table
  whose files this folder has none of holds of no rows; a page shows `–` for it, not ✓, with a warning, and a
  check of the book carries a note.
- `[books]` **A table of no rows has the column of times the book says**: `count(fatal after 印) = 0` was an error, "no
  column of times", on the day no row was fatal (the column was found by reading a cell). It is the one typed a
  time, the one a `format` reads as a time, or the one of the name the table it is made from has.
- `[books]` **After a row of a pair until its next begins**: `after ROW to next` is the time from when a job was over
  until the next of its pair begins, the rest of `during ROW to next` after `during ROW`; of one that did not end
  there is none. A timeout written after a job had ended and one written while a job ran stood in one column.
  (The 55th trial.)
- `[books]` **A claim that holds of any row where a start may be meant is told** (SR282, a note): `all(稼働, any(全体
  where 元 = "studio" before this.開始 within 1min))` holds wherever Studio was writing at all when its lines come
  closer together than the minute; the finding says how far apart they come and how the start is said
  (`runStart(…)`). Nothing is said of a claim that looks among rows further apart than its while.
- `[books]` **One condition written out twice in a page is told** (SR283, a note), with the column that names it.
- `[MCP]` `[CLI]` **A question names the pivot its answer ends with**: `… by 発信, runs(時刻 gap usual) sort 最初 as
  稼働`. Runs the question gave no name have none in that pivot either.
- `[books]` **The first and the last row of a run are conditions of the rows**: `runStart(時刻 gap 10min by 発信)`,
  `runEnd(…)`, with what `runs(…)` takes, cut at the same rows. "Each start of the service is within a minute of a
  start of Studio" was checked as "of some line of Studio", for want of a way to say the line it came up at but by
  what the line says.
- `[books]` **`gap usual`**: `runs(時刻 gap usual)` (and `runStart`, `runEnd`) cut the runs where the rows are long
  apart against how often they are written: twenty times the usual time between them, a minute at least, as `TABLE
  overview` counts a silence and a pair's `gap … over usual` keeps one. The runs of a pivot and the silences of a pair
  then share out the time by one measure. The overview's block to paste writes it, `rows runs(時刻 gap usual)`, in
  place of a length rounded.
- `[books]` **A number looked for with `has` is a number of its own**: at an end of the text looked for that is a
  digit, no digit and no letter a–z stands beside it. `has "429"` finds `HTTP 429`, `code=429;`, `エラー429が発生`, and
  no longer `Duration 14290ms`, `00:00:00.4291234` or an id in hex (250 rows of a robot's log for the 11 meant); so
  `starts`, `ends` and `line has`. `0x` may stand before it (`has "80070005"` of `0x80070005`), and digits written straight after a letter are a name's, which goes on (`has "Win32"` of `Win32Exception`). The note a question
  gave of such a search is gone. **Answers that change**: a text beginning or ending with a digit that was found
  inside a longer number, an id or a name (`429` in `429ms`: write `has "429ms"`; the digits wherever they stand,
  `match(内容, "429") != empty`). Written to Excel, `has`, `starts` and `ends` are formulas only of a text written in
  the formula with no digit at its ends, else values (`A has B` of two columns was a formula).
- `[books]` `TABLE overview` gives, under its silences, the question of what anyone wrote during the longest (`全体
  after Robot0.log:37245 before Robot.log:69883`), and with the pair that keeps silences `col 再開 = end.at`, where
  each was ended. Its words for runs are without a name (`rows 発信, runs(…)`): named, the number of the run is a
  column of a page's table.
- `[books]` **A row of a pair or of a pivot is a time, and `before` it, `during` it and `after` it share out the
  times.** The time is half-open: from the moment it began, up to the moment it was over. A job or a run is over the
  moment after its last line (the line is of it); one that did not end, when the next of its pair begins; a silence
  (`gap 前 to 後`) begins the moment after the line before it and is over when the next line is written, so neither
  of its two lines is in it. `after ROW` is from when it was over on, `before ROW` before it began, and every line is
  before, during or after a row, never two of them. "Nothing after the service stopped" is said of the run the line
  is in, `count(robot where … after first(稼働 at 停止)) = 0`, and no longer counts the rest of its stopping; a count
  that should be nought `after` a line says how long after that line its first row is, and this way of writing it.
  **Answers that change**: `after` a row of a pair was after it *began* (now `after ROW.開始`, `after 途絶.前`);
  `during` a silence, and `at` among silences, had its two lines in it; `before` a silence left the line before it
  out. `after` and `before` a row of a pivot were refused.
- `[books]` **The conditions go on with `and` after a time**: `count(robot where 発信 = "x" after 停止 within 1h and
  内容 has "Started")`. The time and the length after `within` took everything that followed ("`1h and 内容 has …` is
  none"); they now end at the next `and`. An `or` there is refused, with the brackets to write.
- `[books]` Two times of one row held against, `時刻 > 途絶.前 and 時刻 < 途絶.後`, where `during 途絶` says the same:
  said (SR280, info), in a formula and in a page.
- `[books]` **`TABLE overview` says what was written only while another was silent**: a kind of row (a writer and
  the shape of its line) not one of which falls where a writer with silences was writing. `Connect timed out`, 26,880
  rows of one service, were the time another was down. Under it, the first of them as a claim to paste into the book
  as it stands: a pivot of when the other wrote (its `where`, `runs(時刻 gap 10min)` with the gap the silences were
  counted by, the first and the last of each run), how many rows of the kind each run holds, and the `check` that
  they are none.
- `[books]` A number typed in a page is not said (SR268) where a formula the page quotes is written with that length:
  "the rows 30 秒 about it" beside `{{ … within 30s }}` is what was asked, not something read off the data.
- `[books]` A question's `around TABLE where …).COLUMN`, its opening bracket left out, says the brackets. What is
  said of a mark with the name of a column (SR271) says outright that at the margin and in a page nothing is to change.
- `[books]` **A name nothing is called by is said of the formula, whatever its rows hold.** It was said only where
  a row came to read it. So `check count(errors where levle = "Fatal") = 0` held on a day `errors` had no rows;
  `count(log where level = "Error" and levle = "Fatal")` was 0 where no row was an Error (the other side of `and` had
  decided, written first or last); the branch of an `if` no row took, and what stands after `??` where no cell was
  empty, were never read; and a column of a table of no rows said nothing until the table had a row. A formula is now
  gone through before it is worked out, each name looked for where it would be read (a column of the rows an aggregate
  goes over, a value, a table and its column, `by` and `sort`), and one that is unknown is the answer on every row:
  the check does not hold, the count is the error, and the column says it once with the line. Of a table without
  rows too, and in a question, a `value`, a `mark`, a `fit` and a table's `where`. **A book whose formula read such
  a name and came to a number or a ✓ all the same now says the name is unknown.** Nothing else changes: where it
  cannot be told before the rows are read, the rows say what they say, as before.

- `[books]` **And where no row is asked at all.** A `where` under a table, a pivot or the rows of a mark, over a
  source that has no rows (`table fatal from errors` with `where levle = "Fatal"`, on a day without errors: nothing
  was said, and `check count(fatal) = 0` held); what a column of a table of several sources is in a source without
  rows (`other = levle` under it); a table where a value is read, a whole column of a table no row of which is read
  there, and a column of the rows a pivot's row stands for, in a branch no row takes or over no rows (they were said
  only by a row that came to them).

- `[books]` **An `exclude` whose condition reads an unknown name leaves nothing out and says the name**: it was a
  warning that "no row is so", and with `or` (`exclude 長さ where 長さ2 = 70 or 班 = "A"`) the rows the other side held
  for were left out without a word of the name. One whose condition cannot be told for some rows (`メモ > 3` of a
  column of text) says for how many, the first and why, and leaves nothing out there: it said "no row is so", or
  nothing. **A book with such an `exclude` now has an error; and with the unknown name beside an `or`, the cells it
  left out are back in every calculation.**

- `[books]` The rows of a mark with a name (`mark 切断 = robot where …`) say what is wrong with their condition
  once. It was said again as a mark under the source, with how to write a mark of one row.

- `[books]` **The logs a customer sends, read with nothing unpacked and nothing typed.** `soro new case.zip` writes
  the book beside the zip (it said nothing in it was read as a table, under the book `soro inspect` gave for it);
  `soro inspect app.log`, a log written as text named without a folder, answers (it said "The path is empty"). An
  event log exported as CSV, `日時,レベル,ソース,イベントID,メッセージ`, stands in the table of all the logs with its
  level and its message (the one line that said what went wrong had neither), and `level()` reads the levels
  Windows writes in Japanese (詳細, 情報, 警告, エラー, 重大). Of a column of times, `soro inspect` says the first
  and the last by when they are (as texts, 9:59 came after 10:23).
- `[books]` **`mask secrets` hides tokens in addresses and settings too**: `?token=…`, the `sig=…` of a shared access
  signature, `refresh_token: …` (what is long and holds a digit: `token: expired` is none), the keys of a connection
  string (`AccountKey=`, `SharedAccessKey=`), `Authorization: Basic …`, and tokens that say what they are (GitHub's
  `ghp_`, Slack's `xoxb-`, `sk_live_`, `sk-`). And a book to start from (`soro new`, the draft of a folder) says
  `mask secrets` itself when the files it looked at hold one.
- `[books]` A column that reads `T[key]` of a table whose key is then taken away says that the table has no key, as
  the book opened anew does (it went on saying what was wrong between the [ ]).
- `[books]` **A CSV file open in an editor is read by the sign its first lines tell, as it is from the disk.** It was
  read with commas whatever stood between its fields: a file of semicolons (or of tabs, or bars) came to a table of one
  column in the book for as long as it was open in the text editor, and back when it was closed.

- `[books]` **The row that asks is `this`**: between the brackets of an aggregate, a name alone is a column of the rows
  it goes over (or a value, a mark of the book), and the row the formula stands on is `this`. Its column is
  `this.COLUMN`, in the condition and in the time alike: `count(実行 where timeStamp < this.開始)`, `first(全体 where 重さ >=
  "Error" after this.時刻 within 2min)`, `first(話題表 where this.入力 has 語).話題`, and of a table's own rows, which
  nothing could say before, `sum(金額 where 月 <= this.月)`. The row itself is said where a time is: in a column of a
  pair or a pivot, `count(robot where 接続失敗 during this)`, `during this to next`, `after this`. One row was said three
  ways in one pair of brackets: a name alone was read of the asking row where the rows read had no column of it (which
  row it was of could not be told from what was written, and changed without a word when a column was added to the one
  table or taken from the other), after `after`, `before`, `during`, `around`, `at` and `within` a name alone was the
  asking row's column always, and in a column of a pair or a pivot the name of its table was its row, where everywhere
  else it is the table. **A book that read the asking row's column by its name alone, or the row by its table's
  name, is told the `this` to write.** Only `by` names a column of both rows (`by 月`); a mark or a value of the book is
  its name alone, as ever (`after 再起動`). The row that asks that one, of an aggregate within an aggregate, is
  `this.this`. **A table's name with a column is the column of the table, never a row that asks**: of the row gone
  over where that is its own (`count(T where T.x > 1)`), else the whole column. `稼働.開始` read the nearest row of
  稼働, the one gone over or the one asking by the same letters, and was a second way to write `this.開始`: it is
  refused with the `this` to write (a column that came by a join, of a row that asks: `this.顧客.名前`). The same in a
  question, in a workbook of Excel, and offered in the editor.
- `[books]` **A list after `has` says which of it**: `内容 has any ("429", "503")`, `has all (…)`, `not has any (…)`
  (none of them), and so after `starts`, `ends`, `has word` and `line has`. A list alone, `has ("a", "b")`, was any of
  them after `has` and all of them after `line has`, and one who meant both of two got the rows of either: it is
  refused, with the two ways to write it. (SR263, which told of it, is gone.)
- `[books]` **A `mark` names a row of whatever table and stars it**: a row of a pivot too, `mark 復帰 = first(稼働
  where …)`, starred in the pivot's own tab with its name, as a row written in the book is. A `mark` of what is no row
  is refused (SR281). A named bookmark taken away in the preview takes its line out of the book, and becomes a `value`
  where the book reads the name.
- `[books]` A column that adds up one that asks `after` or `before` of a table with no times said "depends on itself"
  when the book was opened, and what the other column says while it was typed (what a whole column came to was kept
  from while a column of times was being looked for).
- `[books]` `percentile(t.ms, P)` with a P of the asking row gave every row what the first to ask came to. `last N`
  takes a number written or a value of the book, the same for every row, and says so of a column.

- `[books]` **`at MOMENT`: the rows a time is in.** Of a `pair` or a pivot, the rows that were going on then (a row
  written at that time would be `during` them: a job from its start to its end, one that did not end until the next
  began; a pivot's row from the first of its rows to the last); of any other table, the rows of that very time.
  `first(稼働 at 途絶.前)` is the run a silence began in, `col ジョブ = first(ジョブ at this.時刻).jobId` the job each line of
  a log was written in, `ジョブ at 2026-11-12 14:53:22` the same asked as a question. Written where `after`, `before`
  and `during` are. It was said by the row's number, or by two columns of the row held against the time, which left
  out a job that did not end and asked every row for every row. (`TABLE at FILE:LINE` is the row written there, as
  before.)
- `[books]` **What one side of `and` or `or` cannot say is decided by the other, a cell that failed too**: `金額 > 100
  and 種別 = "a"` of a row whose 金額 is no number is false where 種別 is not a, whichever is written first. It was an
  error with the failed cell on the left and false with it on the right. **A condition that was an error on a row may
  now be true or false there.**
- `[books]` A condition one of whose parts fails on some row no more slows the book down: an aggregate asked for by
  every row (`count(items where dear after at)`) went over the table for each of them once one cell of the column
  was no number (five such cells: fifty seconds for 5,000 rows, now one). So where the cell that failed is of the
  very column held against the asking row (`count(where 金額 > this.下限)`, `組 = this.組`), and where it is read by
  what is asked of the rows a time finds (4,000 rows: four seconds, now a tenth of one).
- `[books]` **A time that is none is said of the aggregate, whatever its rows are**: `count(t where 種別 = "z" after
  開始)` with 開始 a text (or `within` no length, `during` no row of a pair, a table without times) is that mistake.
  It was 0 where no row was of the kind, and the mistake where one was. **Such an aggregate that came to a number
  now says what is wrong.**
- `[books]` `first(t where 種別 = this.種別 and 金額 > this.下限)` over a column of few values no more puts the rows
  it finds in order for every row that asks (64,000 rows: seven seconds, now under one).
- `[books]` A row with no id that asks for the rows of its id, `count(where jobId = this.jobId)`, finds them (the
  rows with none, as `=` reads two empty cells) without asking every row: a log of which most lines name no job
  asked all its rows for each of them (4,000 rows: six seconds, now a tenth of one). So a row on which what is
  held against the column failed (`kind = this.kind` where the row's kind is no kind): the error is said where the
  rest of the condition keeps a row, found without asking them all (4,000 rows: five seconds, now well under one).
  And what is held against a column that is of another sort of thing than its cells, `year = this.date`: the
  mistake it is on every row is said so too (a sample of 3,000 rows took three seconds to open, now a tenth).
- `[books]` Three ways of writing took the rows times the rows over a large table, found by timing every way of
  writing over 64,000 rows and 256,000: now each grows as the rows do. `count(where tag = this.tag and msg has
  "done")` where most rows have no tag (256,000 rows: over a minute, now two seconds); a column that equals with a
  time and a column held over something, `first(t where who = this.who and qty >= this.least after this.at within
  5min)` (18 seconds, now three); and `first(p at this.時刻)` of a pivot's rows, in a column of a long table (37
  seconds, now two and a half: the pivot was listed again, and put in its order, for every row that
  asked).
- `[books]` Typed in the editor, a book whose column reads a pair made from its own table (`col ジョブ開始 =
  first(ジョブ at this.時刻).開始`) could say of every row that the pair "is read while the tables are made" (SR215)
  after an edit, where the same book opened anew said nothing: the column was worked out ahead of the pair, to
  see whether it had come to the same. What is worked out ahead stops at a table not made yet. So of a value such
  a column reads (`value 件数 = count(ジョブ)`).
- `[books]` A column a tenth of whose cells failed (keys its type's table has not, cells that are no numbers), held
  against the asking row beside something else (`count(where 金額 > this.下限 and 組 = this.組)`), no more costs
  that tenth of the table for every row that asks (16,000 rows: nine seconds, now under one).
- `[books]` What a second reading of the code found (of this version, before it was out). **An aggregate whose
  condition cannot be said of a row (an empty cell) and fails on it too is the mistake, whatever rows the table
  holds**: `count(明細 where 金額 > 100 and 種別 = this.種別)` of a row whose 種別 failed was 0 where the only rows
  not under 100 had no 金額, and the mistake once a row was over it; so with `at` and with a time beside what is held
  against the asking row. **`cumsum` no more adds 1円 and 1ドル** after a first number of any unit (the sum of no
  rows). **The first and the last of a pivot's rows `at` a time** go by the order the pivot lists them in (`sort`,
  `top`) where the condition fails on a row. **A row of a `pair` whose end (or start) is a cell that failed says that
  mistake to `at` and `during`**: it was taken as one that did not end, going on until the next began or for ever; an
  empty end alone is one that did not end. **`this.` is refused after `after`, `before`, `during`, `around`, `at`,
  `within`, as the second of `percentile(…, P)` and as the N of `last N`**, with the name alone to write: read where
  the formula stands, it named the row one further out, without a word. **`changed(版 where …)`** is no change on a
  row the condition does not hold for (it was held against the last row it holds for). A calendar read before the
  table of its `holidays` was made (a pivot written above it) no more says so of every cell that reads it after.
- `[books]` **The rows a condition keeps, by a name**: `mark 切断 = robot where 内容 has "terminated"` at the margin.
  Read as a table (`count(切断)`, `first(切断).at`, `{{ 切断 }}`), its rows starred in `robot`, and no tab of its own:
  a condition asked for once to mark a row and again to count was written twice.
- `[books]` **What an empty cell leaves unsaid is decided by the other side of `or` and `and`**: `状態 >= 400 or 内容
  has "ERROR"` takes a row with no 状態 that says ERROR. The whole condition was unsaid when the empty cell stood on
  the left, and decided by the left when it stood on the right. **A condition with `or` may choose more rows than it
  did.**
- `[books]` SR278: two columns of a table that ask for the same row (`last(ジョブ before this.時刻).jobId`, `….終了`), with the
  column to hold it. SR279: a mark found by a time typed in its formula.


- `[books]` **`changed(版 by 発信)`**: whether a row's value is another than on the row before that has one (of the same
  発信): the rows a version or a state changes at. The first row with a value is no change, and a row with none
  neither. It was `版 != prev(版 by 発信) and prev(版 by 発信) != empty`, whose second half was the one left out.
- `[books]` **`largest(TABLE where …, COLUMN)` and `smallest(…)`**: the row whose column is the largest, the smallest.
  **`first(… sort COLUMN desc)` is refused, with the `largest` to write**: turned around, it was a second way to say
  `last(… sort COLUMN)`.
- `[books]` **A time is read with the zone written after it**, a blank between them or none: `{時刻:datetime}` reads
  `2026-12-02 15:08:30.860 +09:00`, `… UTC`. **`{時刻:datetime} {時刻:zone}` is refused, with what to write**, and a
  name of a format is written once, with no exception. **A book that read the zone as a column of its own
  (`{時刻:datetime} {tz} […]`) reads no line** until that column is taken out; its times then have their zone.
- `[books]` `exception()` and `shape()` name an assembly by its name alone: `'X, Version=1.0.0.0, Culture=neutral,
  PublicKeyToken=…'` and the same without a version were two kinds of one failure. `exceptionType(TEXT)` is the
  exception without what it says. **A table that groups by them may have fewer groups.**
- `[ai]` `soro_proposeBook`: a section of a page is written anew by its heading, `block: "page 所見 ## 2."`.
  `soro_query`: `width`, how many places a cell takes in the rows listed.


- `[books]` A check that nothing is so, `count(robot where … after 停止) = 0`, which does not hold says where the
  first of the rows it counted is and what that row says: `= 22; the first at Robot.log:75117 (Application is
  shutting down...)`. The count alone said that it failed, not why. Of counts added up, the first of the one that
  counted any; `all(…)` says its first row the same way.
- `[books]` **A mark by a condition is `mark where CONDITION`.** `mark where 重さ = "Error"` under a table, as every
  other condition of a table is said. **A book that says `mark 重さ = "Error"` under a table is refused**, with the
  line to write: it stood like `mark NAME = ROW` at the margin, a name given to a row, and was read so.
- `[books]` **`during` a row of a pivot**: from the first of the rows the pivot's row is made of to the last, both
  among them. Each time a service ran is a row of a pivot of `rows 区間 = runs(時刻 gap 10min)`, and `col 失敗 =
  count(robot where 接続失敗 during this)` under it is what was written meanwhile (`during first(稼働)` elsewhere).
- `[books]` **What a pair or a pivot is made of is no column of its source.** The `開始` and `終了` of `pair ジョブ from
  実行`, and what a pivot's `rows 日 = 時刻.date` calculates, were columns of the source too, not shown, by the names
  written: `count(実行 where timeStamp < 開始)` in a column of a table with a `開始` of its own read the pair's, empty on
  most rows, and came to 0 where 64 was right, with nothing said; a pair written later changed what a formula
  elsewhere meant. They are columns of the pair and of the pivot alone. **A book that said them of the source's rows
  from elsewhere** (`count(実行 where 開始 != empty)`, `robot where 日 = …` outside the pivot) **is told the name is
  unknown**: the pair's rows are `ジョブ`, `count(ジョブ)`.
- `[books]` A claim that could not but hold is said (SR275): `count(robot where 発信 = "svc" after 停止後) = 0` with
  `mark 停止後 = last(robot where 発信 = "svc")` holds whatever the data are, and its ✓ said nothing. Of a check of the
  book and of a claim of a page; `before` the `first` of those rows too.
- `[books]` `rows 版, runs(時刻 gap 10min)`: a formula without a name in a pivot's `rows` parts the rows and is no
  column (it was `区間 = runs(…)` with `hide 区間` under it).
- `[books]` `countDistinct((robot where 接続失敗).時刻.date)` was "expected ')' but found '.'": what follows the column
  of the rows a condition keeps is read as after any column.
- `[inspect]` Of a folder, a table whose name another has is named by what tells it apart, the rest of its files'
  name or its folder, before a number: `helm`, not `uipath_studio2`.
- `[books]` A claim of a page that nothing is so, `{{ check count(…) = 0 }}`, which does not hold: its finding
  (SR264) says where the first of the rows is, as a check of the book does.
- `[ai]` `soro_proposeBook`: a whole `text` that is refused is kept for ten minutes, and `edits` with `draft: true`
  change it: the whole is proposed again without being sent again.
- `[ai]` `soro_inspectFile` of a folder (or a file) outside the folders the client works in answered as an error,
  its whole answer and the draft of a book with it: saying where a book may be written marked the call as failed.
- `[ai]` The guide to reading logs is in two parts, each one answer: `tasks:logs` (where to begin, the tables, the
  questions) and `tasks:logs2` (marks, what ran and what did not end, the page, presenting).
- `[books]` In the preview, a press on the ★ of a bookmarked row (or the name by it) goes to the line of the book
  that bookmarks it: `mark NAME = …`, or the `mark at …` that says its place.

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
