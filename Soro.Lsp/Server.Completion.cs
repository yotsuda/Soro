using System.Collections.Concurrent;
using System.Text.Json;
using Soro.Syntax;
using StreamJsonRpc;

namespace Soro.Lsp;

// What can be written at the cursor, the call being written, and what a name under the mouse is.
public sealed partial class Server
{
    // The words a line under each kind of block starts with, each with what it is for (shown beside it in the list).
    static readonly (string Word, string For)[] TableWords =
    [
        ("col", "a column: its type (col amount : 円) or a formula (col margin = sales - cost)"), ("hidden col", "a column the table reads and does not show (hidden col took = ended - began)"),
        ("subset", "the rows a condition keeps, by a name (subset failed where state = \"FAILURE\"): where failed, count(failed), first(failed); further in, of the rows of the one above"), ("marked subset", "a subset whose rows are starred too"), ("others", "the rows none of the subsets above it keeps, by a name (others unsorted)"), ("marked others", "those, starred too"), ("key", "the columns that name a row"),
        ("check", "what must hold for every row"), ("warn", "what should hold for every row: a warning when it does not"), ("total", "columns to add up in a row at the bottom"),
        ("show", "the columns shown, in this order"), ("hide", "columns not shown that the book does not make (of the file; a pair's, a pivot's): one it makes is `hidden col`"),
        ("where", "of a table made from another: only the rows this holds for"), ("sort", "of a table made from another: the order of the rows"),
        ("join", "of a table made from another: each row beside the rows of TABLE that go with it (join customers on customerId); a row that has none is left out"),
        ("left join", "as join, and a row that has none is kept, with the joined columns empty"),
        ("full join", "as left join, and the rows of TABLE that no row took are added"),
        ("stripes", "the shade of every other row: gray, blue, green, orange, violet or off"),
        ("readonly", "the cells of the table are not changed from the preview of the book"),
        ("exclude", "cells of the file left out of every calculation, with why: exclude rerun where length = 70cm \"miscounted\" (shown struck through; a scenario with `exclude none` uses them again)"),
        ("places", "how many places after the point a column is shown with: places T 3 (0.900 s, 1.674 s)"),
        ("sig", "how many significant figures a column is shown with: sig conc 3 (52.1, 5.21, 0.0350)"),
        ("mark", "rows that are bookmarked: by a condition (mark where message has \"timeout\"), or by a key (mark at \"design\"); the preview shows them alone or with the rows about them"),
        ("top", "of a table made from another: only the first so many rows, after sort (top 20)"),
        ("mask", "kept out of what is shown (report, answers, preview): mask secrets (what looks like a token or a password in any cell), or mask COLUMN (that column whole)"),
        ("lines", "of a table from a text file read by a pattern: only the lines this finds are read, the others are left out first (lines \"^\\d{2}:\\d{2}:\\d{2}\")"),
        ("rest", "of a table from a text file read by a pattern: the column the lines under a row go into (a stack trace, a message on the line after its time), not its last group (rest body)"),
        ("start", "of a table from a text file written in sections of many lines: the line a section begins with, as a format, its columns in braces (start \">>>  [{title}]\"); the lines of a section are in message, or the column `rest` names"),
        ("find", "columns of what a column holds, a column each where the format names one (find message \"/Win/Patch/{fromVersion}/{toVersion}/\"); of a table of sections, without a column, of the first line of a section written so (find \"Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\")"),
        ("end", "of such a table: how the line a section ends with begins (end \"<<<  [Exit status\"); what follows, to the next that begins, is of no section"),
        ("level", "of a table whose rows hold many lines (sections): how grave a row is by the lines it holds, the first written that finds one, else Info (level \"^!!!\" Error, \"^!\\s\" Warn): a column level, as other logs have"),
        ("time", "the column the table's rows are in time by (time timeStamp): what `around`, `after` and `.time` of a row go by"),
        ("written", "of a table that reads files: the clock their times are written by, where they say no zone (written +00:00: a log of UTC); they are moved to the clock the book tells by, `zone` under `book`"),
        ("zone", "of a table of several sources: the clock it tells their times by, where the book says none (zone +09:00)"),
        ("day", "of a table from a text file read by a format: the day of its times of a day ({time:time}), day fileDate() (the day the name of the file says; a time an hour or more earlier than the one before is of the next day) or day 2026-12-01"),
        ("filename", "of a table from files: what the name of each file says, a column each on every row of it, as a format reads a line (filename \"{kind}_{day:date}_{_}_{pid:int}.log\"; empty where a name is not written so)"),
        ("format", "of a table from a text file (a log written as text): each line as it is written, its columns in braces (format \"{time:datetime} => [{level}] {message}\"; types datetime, date, time, int, number, word, text; a space is any blanks; the last column runs to the end of the line)"),
        ("pattern", "of a table from a text file (a log written as text): the regular expression each line is read by, its named groups the columns (pattern \"^(?<time>\\S+ \\S+) \\[(?<level>\\w+)\\] (?<message>.*)$\")"),
        ("widths", "of a table from a file of columns at fixed places: how wide each column is (widths 8, 12, 20; a kanji takes two places)"),
        ("each", "a row for each of the files themselves, read or not (each file: its columns file, size, modified); or, of rows of JSON, for each item of the array a column holds, with the rest of its row (each message_content; an item's keys are columns message_content_type, …)"),
        ("names", "of a table from a file whose first line is not the names of its columns: the names (names id, name, amount); the first line is then a row"),
        ("range", "of a table from a sheet of Excel (from \"grades.xlsx/task1\"): the cells read, the first row naming the columns (range B3:F40; range B3, to the last that holds anything)"),
        ("note", "what the table is"),
    ];
    static readonly (string Word, string For)[] PairWords =
    [
        ("by", "what a row that begins and the row that ends it have alike (by jobId)"),
        ("start", "start NAME = CONDITION: the rows of the source that begin; NAME holds their time"),
        ("end", "end NAME = CONDITION: the rows that end; NAME holds the time of the one that ends the row, empty where none does, and NAME.COLUMN is a column of that row (ended.message, ended.at), anywhere in the book. `end ended = next`: no row ends one, and each lasts until the next begins, which is its end"),
        ("run", "run NAME to NAME gap 10min (or gap usual), in place of start and end: a row for each run of the rows of a `by`, from the first of them to the last (how many times something happened, and when)"),
        ("gap", "gap NAME to NAME over usual (or over 10min), in place of start and end: a row for each silence of a `by`, from its last row before to its next"),
        ("time", "the column of times of the source, where its format does not name it"),
        ("col", "a column calculated for each row (col took = ended - began)"), ("hidden col", "a column calculated and not shown"), ("subset", "the rows a condition keeps, by a name: where NAME, count(NAME), first(NAME)"), ("marked subset", "a subset whose rows are starred too"), ("others", "the rows none of the subsets above it keeps, by a name (others unsorted)"), ("marked others", "those, starred too"),
        ("where", "only the rows this holds for"), ("sort", "the order of the rows"), ("top", "the first so many rows"),
        ("show", "the columns shown (show *: all of the row that begins)"), ("hide", "columns not shown that the book does not make (of the file; a pair's, a pivot's): one it makes is `hidden col`"),
        ("total", "columns to add up in a row at the bottom"), ("check", "what must hold for every row"), ("warn", "what should hold"),
        ("mark", "rows to mark"),
        ("mask", "kept out of what is shown: mask secrets, or mask COLUMN"),
        ("stripes", "the shade of every other row: gray, blue, green, orange, violet or off"), ("note", "what the pair is"),
    ];
    static readonly (string Word, string For)[] CompareWords =
    [
        ("except", "except COLUMN, …: columns both tables have by one name that are not held against each other (a note, the time a row was written)"),
        ("same", "same COLUMN = COLUMN_OF_THE_OTHER: two columns of different names, held against each other; same COLUMN within 1円: how far apart the two may be (a number of the column's unit, or a length of time, within 3d)"),
        ("col", "a column calculated for each row (col diff = paid - amount: empty in a row of one table alone)"), ("hidden col", "a column calculated and not shown"), ("subset", "the rows a condition keeps, by a name: where NAME, count(NAME), first(NAME)"), ("marked subset", "a subset whose rows are starred too"), ("others", "the rows none of the subsets above it keeps, by a name (others unsorted)"), ("marked others", "those, starred too"),
        ("where", "only the rows this holds for are listed (where state != \"same\"); every row is still held against its other"),
        ("sort", "the order of the rows"), ("top", "the first so many rows"),
        ("show", "the columns shown, in this order (state, differs and the rest when not said)"), ("hide", "columns not shown that the book does not make (of the file; a pair's, a pivot's): one it makes is `hidden col`"),
        ("total", "columns to add up in a row at the bottom"), ("check", "what must hold for every row"), ("warn", "what should hold"),
        ("mark", "rows to mark"),
        ("places", "how many places after the point a column is shown with"), ("sig", "how many significant figures a column is shown with"),
        ("mask", "kept out of what is shown: mask secrets, or mask COLUMN"),
        ("stripes", "the shade of every other row: gray, blue, green, orange, violet or off"), ("note", "what the compare is"),
    ];
    static readonly (string Word, string For)[] PivotWords =
    [
        ("rows", "the columns whose values make the rows"), ("across", "the column whose values become columns"),
        ("cell", "what is calculated where a row and a column meet"), ("col", "a column calculated for each row (col total = sum(amount))"), ("hidden col", "a column calculated and not shown"), ("subset", "the rows a condition keeps, by a name: where NAME, count(NAME), first(NAME)"), ("others", "the rows none of the subsets above it keeps, by a name (others unsorted)"),
        ("total", "columns to add up in a row at the bottom"), ("where", "only the rows of the table this holds for"),
        ("sort", "the order its rows are listed in (sort n desc); it is then shown flat, not as an outline"), ("top", "only the first so many rows are listed, after sort (top 20)"),
        ("mask", "kept out of what is shown: mask secrets, or mask COLUMN"),
        ("places", "how many places after the point a column is shown with: places average 2"), ("sig", "how many significant figures a column is shown with: sig average 3"),
        ("check", "what must hold for every row"), ("warn", "what should hold for every row: a warning when it does not"), ("show", "the columns shown, in this order"), ("hide", "columns not shown that the book does not make (of the file; a pair's, a pivot's): one it makes is `hidden col`"), ("note", "what the pivot is"),
    ];
    static readonly (string Word, string For)[] FitWords =
    [
        ("y", "what is fitted: a column, or a formula of the row (y period * period)"), ("x", "what it is fitted against: one column, or a formula of the row"),
        ("where", "only the rows this holds for (a row whose x or y is empty is left out, and counted: NAME.skipped)"),
        ("weight", "how much each row counts (weight 1 / (err * err))"), ("through origin", "the line goes through 0, 0: no intercept is found"),
        ("by", "a line for each value of this column (NAME[\"A\"].slope)"), ("note", "what the fit is"),
    ];
    static readonly (string Word, string For)[] ViewWords = [("across", "the key column whose values go across"), ("show", "the columns under each of them"),
        ("stripes", "the shade of every other row: gray, blue, green, orange, violet or off"), ("note", "what the view is")];
    static readonly Dictionary<string, string> ChartKindSays = new()
    {
        ["bar"] = "bars, side by side: to compare numbers",
        ["barh"] = "bars lying, the names down the left: to compare numbers of things with long names, or of many",
        ["stack"] = "bars, one on another: the parts of each whole, and the wholes",
        ["hist"] = "a histogram: how many rows have a value of `y` in each bin (`bins WIDTH`: how wide a bin is)",
        ["line"] = "a line: how a number goes along days or months",
        ["area"] = "a line with what is under it filled: how much, along days or months",
        ["scatter"] = "points, each where its two numbers are (`x`, `y`); `line COLUMN` draws a column as a line through them (a fitted line)",
        ["pie"] = "a pie: the parts of one whole (one column, a slice for each row)",
    };
    static readonly (string Word, string For)[] SolveWords =
    [
        ("vary", "the values that may be changed: numbers written in the book (value NAME = 10)"),
        ("maximize", "what is to be as large as it can be: a formula"), ("minimize", "what is to be as small as it can be: a formula"),
        ("subject to", "a condition, a line for each: subject to A <= B (or A >= B, A = B)"), ("note", "what is asked, and why"),
    ];
    const string GivenFor = "a value of the book as another, a line for each: given NAME = NUMBER; the rows of a table: given TABLE show COLUMN, COLUMN, and `- a, b` under it";
    static readonly (string Word, string For)[] ScenarioWords = [("given", GivenFor), ("exclude none", "every cell the tables leave out (`exclude`) used again"), ("note", "what the scenario is for")];
    static readonly (string Word, string For)[] TestWords = [("given", GivenFor), ("expect", "what must hold then, a line for each: expect A = B (any condition, as a `check` says one)"), ("note", "why it is tested")];
    static readonly Dictionary<string, string> ChartLookSays = new()
    {
        ["standard"] = "as it comes: Soro's own, on the ground of the editor",
        ["paper"] = "warm light: red, blue, green, yellow, orange", ["field"] = "cool light: green, blue, orange, red, yellow",
        ["classic"] = "neutral light: blue, orange, green, red, yellow", ["calm"] = "soft light: blue, orange, green, red, teal",
        ["vivid"] = "white, saturated: blue, orange, green, red, yellow", ["ocean"] = "cool light, sea and sand: blue, teal, yellow, orange, red",
        ["slate"] = "quiet light, business: blue, teal, orange, green, red", ["dusk"] = "warm light, evening: pink, orange, yellow, blue, red",
        ["sakura"] = "pale light, pastel: pink, blue, green, yellow, purple", ["ember"] = "dark, warm: orange, yellow, red, blue, green",
        ["night"] = "dark, cool: blue, orange, green, red, yellow", ["ink"] = "dark: orange, blue, green, red, yellow",
        ["soft"] = "round and thick: round bars, a smooth line, no lines across, a pie with a hole",
        ["sharp"] = "square: square bars, square marks on a line",
        ["fine"] = "thin and bare: thin bars, a thin line, no lines across",
    };
    static readonly (string Word, string For)[] ChartWords = [("kind", "what is drawn: bar, barh, stack, hist, line, area, scatter or pie (a chart says one)"), ("x", "what it is drawn along: the column whose values stand along the bottom (left out: what the key says a row is)"), ("y", "the numbers it draws: one column or several (a chart names them)"), ("by", "a series for each value of this column"),
        ("line", "under `kind scatter`: the columns drawn as a line through the points"), ("fit", "under `kind scatter`: the line of a fit through the points (fit curve)"), ("error", "error COLUMN, …: how far each value of `y` may be off, a column for each in its order: a bar through each value"), ("xlabel", "xlabel \"…\": what is along the bottom, in words (conc / mg/L)"), ("ylabel", "ylabel \"…\": what is up the side, in words"), ("xmin", "xmin 0: where the bottom begins at most (along a column of numbers, or of a histogram)"), ("ymin", "ymin 0: where the side begins at most"), ("xlog", "xlog: the bottom in powers of ten (1, 10, 100 as far apart; along a column of numbers)"), ("ylog", "ylog: the side in powers of ten (of a line or a scatter)"), ("bins", "bins 0.05s: how wide each bin of a `kind hist` is (left out: a width found from the values)"), ("legend", "legend \"…\", \"…\": what each thing drawn is called, in the order drawn"), ("colors", "the colors of this chart, when not the book's"), ("style", "the shapes of this chart, when not the book's"), ("note", "what the chart is")];
    // Under `book`: how the whole book is.
    static readonly (string Word, string For)[] BookWords =
    [
        ("zone", "zone +09:00: the clock every time of the book is told by (zone local: this machine's). Times that say no zone are of it; a file written by another clock says so under its table, written +00:00"),
        ("times", "times \"MM-dd HH:mm:ss\": how a time is written where a text quotes one alone ({{ spot.time }}); text(time, \"…\") says another for one quote"),
        ("spans", "spans \"d日h時間m分s秒\": the words a length of time is said with where a text quotes one (5分24秒 for 5min 24s)"),
        ("weekend", "weekend Sat, Sun: the days of the week that are no working days (Saturday and Sunday when not said)"),
        ("holidays", "holidays daysOff: the table whose dates are no working days (workday, workdays, isWorkday)"),
        ("colors", "colors NAME: what the charts of the book are drawn in (standard, or a set of Kakiwari's: paper, ocean, night…)"),
        ("style", "style NAME: the shapes the charts of the book are drawn with (standard, soft, sharp, fine)"),
        ("readonly", "no table of the book is changed from its preview (under a table: that one)"),
        ("mask", "mask secrets: what looks like a token or a password is hidden wherever the book is shown, its tables, values, texts and findings (a column is masked under its table)"),
        ("note", "what the book is"),
    ];
    static readonly (string Word, string For)[] TopWords =
    [
        ("table", "table NAME from \"FILE.csv\", or from another table"), ("pivot", "pivot NAME from TABLE"), ("pair", "pair NAME from TABLE: a row for each row that begins something, with the time of the row that ends it"), ("compare", "compare NAME from TABLE with TABLE on COLUMN: the rows of two tables held against each other, each beside the one row of the other that holds the same in COLUMN; its columns state (same, differs, only in TABLE) and differs (which columns). A check of the book: that they all agree"), ("fit", "fit NAME from TABLE, and under it y COLUMN and x COLUMN: the straight line nearest the rows (NAME.slope, NAME.intercept, NAME.r, NAME.at(x), NAME.xAt(y))"), ("view", "view NAME from TABLE"),
        ("chart", "chart NAME from TABLE, and under it kind bar (or line, pie…) and y COLUMN"), ("value", "value NAME = FORMULA"), ("unit", "unit NAME: a unit of the book's own, said before it is written after a number or as a type (unit 円); with how many of another one of it is, unit 人月 = 20人日, which `in` turns by. The SI's units, the litre and s, ms, min, h, d need no line"), ("check", "what must hold"), ("warn", "what should hold: a warning when it does not"), ("book", "book \"TITLE\": the title of the book, and under it how the whole book is (zone, times, spans, weekend, holidays, colors, style, readonly, mask secrets)"),
        ("page", "page NAME: a tab of text alone, written in Markdown on the lines under it, indented. page NAME \"TITLE\": what the tab is called. `attach sources, evidence` after them: what is written out with the page, a footnote of what each number was worked out from, and the rows it rests on"),
        ("solve", "solve NAME: values to be found, so that conditions hold and something is as large or as small as it can be"),
        ("scenario", "scenario NAME, scenario NAME \"LABEL\": the book as it would be with other values (`given VALUE = NUMBER` under it, a line each); the scenarios are laid out side by side"),
        ("test", "test NAME, test NAME \"WORDS\": what the book must come to with given values (`given VALUE = NUMBER` and `expect CONDITION` under it, a line each)"),
        ("places", "how many places after the point a value is shown with: places g 3"), ("sig", "how many significant figures a value is shown with: sig g 3"),
        ("use", "use \"common/acme.soro\": the tables, values, checks… of another book, as if written here; its files from where it is"),
        ("folder", "folder \"C:/logs\": the folder the files a table names (from …) are found in, when their path is not whole"),
        ("mark", "mark at FILE:LINE: rows of files that are bookmarked, in every table that reads them (a mark by a condition stands under its table)"),
    ];
    // What a formula calls: each with what it is given, and what it gives.
    static readonly (string Name, string For)[] Scalars =
    [
        ("if", "if(condition, then, else): more ways, a condition and its value each, the last what is left: if(c1, a, c2, b, else)"), ("round", "round(number, digits or step): to so many digits, or the nearest multiple of a step with a unit or a length, round(amount, 100円), round(time, 5min)"), ("floor", "floor(time, length): the start of its slot, floor(time, 5min); floor(number, step)"), ("ceil", "ceil(number, step): up to a multiple, ceil(qty, 12個); ceil(time, length): the end of its slot"), ("abs", "abs(number): without its sign"), ("workday", "workday(date, days): the working day so many after the date, as Excel's WORKDAY (holidays and weekend under `book`)"), ("workdays", "workdays(start, end): how many working days, both counted, as NETWORKDAYS"), ("isWorkday", "isWorkday(date): whether it is a working day"), ("mod", "mod(number, by): what is left of the number divided by the other, mod(17, 5) is 2"),
        ("sqrt", "sqrt(number): the square root, its unit halved (the root of m2 is m)"), ("pi", "pi(): 3.14159…"), ("exp", "exp(number): e raised to it"), ("ln", "ln(number): the natural logarithm"), ("log10", "log10(number): the logarithm to base 10"),
        ("text", "text(value) or text(value, \"format\"): as a text (text(time, \"yyyy-MM-dd HH\"))"), ("number", "number(text): the number a text writes (\"1,200\" → 1200)"), ("int", "int(text): the whole number a text writes (\"42\" → 42; 3.5 is said, round() makes it whole)"),
        ("timespan", "timespan(text): the length of time a text writes (\"4100ms\", \"2.5s\", \"0:01:30\")"),
        ("date", "date(text) or date(text, \"format\"): the date a text writes (date(day, \"dd/MM/yyyy\"))"),
        ("datetime", "datetime(text) or datetime(text, \"format\"): the time a text writes (datetime(when, \"dd/MM/yyyy HH:mm:ss\")); of a number counted from 1970-01-01 00:00 UTC, datetime(n, \"unixms\") (milliseconds) or datetime(n, \"unix\") (seconds)"),
        ("len", "len(text): how many letters"), ("trim", "trim(text): without blanks at its ends"),
        ("lower", "lower(text): in small letters"), ("upper", "upper(text): in capital letters"),
        ("left", "left(text, count): its first letters"), ("right", "right(text, count): its last letters"), ("mid", "mid(text, from, count): letters from the from-th (from 1)"),
        ("replace", "replace(text, old, new): every old put as new"),
        ("match", "match(text, \"pattern\"): what a regular expression finds; with a group, what the group holds (match(message, \"code=(\\d+)\"))"),
        ("matchAll", "matchAll(text, \"pattern\"): every part of the text the pattern finds, a line each (matchAll(message, \"^!!!.*\"))"),
        ("matchCount", "matchCount(text, \"pattern\"): how many parts of the text the pattern finds"),
        ("find", "find(text, \"format\"): what the text holds at its {}, written as a `format` is, no regular expression (find(message, \"Initialising client {} with senderID\"); {:int} for a number, {_} for what is read and not kept); empty where the text is not written so. Columns named by what they read: a line under the table, find message \"… {product} …\""),
        ("leftOf", "leftOf(text, \"mark\"): what stands before the first mark in the text (leftOf(title, \" - \")); all of it where the mark is not"),
        ("rightOf", "rightOf(text, \"mark\"): what stands after the first mark in the text; empty where the mark is not"),
        ("leftOfLast", "leftOfLast(text, \"mark\"): what stands before the last mark in the text (the folder of a path: leftOfLast(dir, \"\\\"))"),
        ("rightOfLast", "rightOfLast(text, \"mark\"): what stands after the last mark in the text (the name at the end of a path: rightOfLast(dir, \"\\\")); empty where the mark is not"),
        ("bracket", "bracket(text, n): what the n-th [ ] of the text holds, from 1 (bracket(message, 2) of [0x0][type:9] is type:9); empty where the text has fewer"),
        ("rowOf", "rowOf(TABLE): the row of another table that reads the same file, which the line of this row is in (of a table of the lines of a section, the section: rowOf(section).title, rowOf(section).time)"),
        ("above", "above(\"pattern\"): of a row of a table of lines, what the nearest line above it in its file that the pattern finds holds (its group), within the section the line is in: the heading a line stands under (above(\"\\{Update Device: ([^}]+)\\}\"))"),
        ("hex", "hex(text): the number a text writes in hex, 0x00000103 and 103h are 259, to sort by or calculate with. A code is compared without it: code = 0x103, code >= 0xe0000000"),
        ("shape", "shape(text): the text with each run of digits <n>, each GUID <guid>, a number in hex <hex> and what a URL asks ?…, so lines that differ only by an id, a time or a count come to one (by shape(message)); shape(text, \"pattern\"): what the pattern finds is kept as it is"),
        ("level", "level(text): a level of a log, however it is written, as one of Trace, Debug, Info, Warn, Error, Fatal (INF, Information and I are Info); another text as it is"),
        ("exception", "exception(text): the first exception a text names, with what it says (System.TimeoutException: Connect timed out); empty when it names none"),
        ("exceptionType", "exceptionType(text): the first exception a text names, alone (System.TimeoutException): what the rows of one failure share when what they say differs"),
        ("secret", "secret(text): the kind of secret the text seems to hold (a JWT, a Bearer token), empty where none: TABLE where secret(message) is not empty"),
        ("firstLine", "firstLine(text): the first line of a text that is not empty"),
        ("body", "body(text): the lines of a text after its first that is not empty (the stack trace under an error)"),
    ];
    // What a row is read from: in a formula of a table that reads files. (Offered after what is used more.)
    static readonly (string Name, string For)[] Places =
    [
        ("file", "file(): the name of the file the row is read from (web.log)"), ("stem", "stem(): that name without its ending (web)"), ("series", "series(): the log a file is one of, its name without the day or number of a log written in turn (setupapi.dev of setupapi.dev.20260911_102534.log, Agent of Agent0.log)"),
        ("ext", "ext(): the ending of the file's name (log)"), ("path", "path(): the whole path of the file"),
        ("folder", "folder(): the name of the folder the file is in; folder(2): of the folder that one is in"),
        ("folderPath", "folderPath(): the path of the folder the file is in; folderPath(2): one folder up"),
        ("asof", "asof(): when the files the book reads were last written, the last of them: what its numbers are as of ({{ asof() }})"),
        ("any", "any(TABLE where CONDITION): whether there is a row of the table the condition holds for (true or false: count(…) > 0). \"Not one\": none(…)"),
        ("none", "none(TABLE where CONDITION): that no row of the table is so (true or false: count(…) = 0): \"none failed\", {{ check none(failed) }}. A check of it that does not hold says how many are, and where the first is"),
        ("all", "all(TABLE where CONDITION, WHAT): whether WHAT holds for every one of those rows (all(jobs where ended is not empty, took < 1min)); the `where` may be left out. A check of it that does not hold says for how many rows, and where the first is"),
        ("first", "first(TABLE where CONDITION): the first row of a table, in its order, that the condition holds for; a column after a point, or .at, where it is written: first(all where message has \"timeout\").time. first(COLUMN): the first value of the rows, of a group in a pivot (first(version)); first(version sort time): in that column's order"),
        ("largest", "largest(TABLE where CONDITION, COLUMN): the row of those whose column is the largest (the longest silence: largest(silences where writer = \"x\", length)); a column after a point, or .at"),
        ("smallest", "smallest(TABLE where CONDITION, COLUMN): the row of those whose column is the smallest"),
        ("last", "last(TABLE where CONDITION): the last row of a table, in its order, that the condition holds for: last(all where level = \"Error\").at. last(COLUMN): the last value of the rows, of a group in a pivot (last(version))"),
        ("fileDate", "fileDate(): the day the name of the file says (2025-11-30_Server1.log), or the name of a folder it is in; datetime(fileDate(), time) a time of day on it"),
        ("line", "line(): the line of the file the row is written on"),
        ("formula", "formula(COLUMN): of a row read from a sheet of Excel, the formula of its cell in that column (=D4*2); empty where what is in the cell was typed"),
        ("lineCount", "lineCount(): how many lines of the file the row is, its own and those under it up to the next row (a stack trace under an error): sum(lineCount()) of a group is how much of the log it is"),
        ("source", "source(): the name of the source the row is of, in a table of several (from \"web.log\" as web, \"db.csv\" as db)"),
    ];
    // What is called with nothing in its brackets, ever; and what may be called with nothing or with something (folder(),
    // folder(2); count(), count(column)).
    static readonly HashSet<string> NoArguments = ["file", "stem", "series", "ext", "path", "fileDate", "line", "lineCount", "source", "asof"];
    static readonly HashSet<string> MayHaveArguments = ["folder", "folderPath", "count"];
    static readonly (string Name, string For)[] Aggregates =
    [
        ("sum", "sum(column): added up"), ("count", "count(column): how many hold a value; count(): how many rows"), ("avg", "avg(column): the average; avg(a, b, c): of those values of the row, what is empty left out"),
        ("max", "max(column): the largest (of texts: by their letters, so \"25.9.0\" is larger than \"25.10.0\")"), ("min", "min(column): the smallest"), ("median", "median(column): the middle one"),
        ("only", "only(column): the one value the rows hold (the version of a run: only(version)); a mistake that names the rows when they hold more than one"),
        ("product", "product(column): multiplied together"), ("countNumbers", "countNumbers(column): how many are numbers; countNumbers(a, b, c): how many of those values of the row are there"), ("countDistinct", "countDistinct(column): how many different values (on how many days: countDistinct(day))"),
        ("list", "list(column): the values one after another, a comma between (list(version sort time): in a column's order)"), ("listDistinct", "listDistinct(column): each different value once, a comma between (which files: listDistinct(file))"),
        ("stdev", "stdev(column): the deviation of a sample"), ("stdevp", "stdevp(column): the deviation of all there is"),
        ("var", "var(column): the variance of a sample"), ("varp", "varp(column): the variance of all there is"),
        ("cumsum", "cumsum(column): added up down to this row"), ("prev", "prev(column): the row before (prev(time by thread): of the same thread)"),
        ("next", "next(column): the row after (the time until the next line: next(time) - time)"),
        ("changed", "changed(version by writer): whether the value is another than on the row before that has one, of the same writer (the rows a version changes at; the first row with a value is no change)"),
        ("runs", "runs(time gap 5min): which run of rows this row is in, 1, 2, …, a run ending where 5 minutes pass without a row (gap usual: where it is long against how often the rows are written; by writer: of each apart)"),
        ("runStart", "runStart(time gap 5min): whether the row is the first of its run (what came up at this line; gap usual, by writer as runs takes them)"),
        ("runEnd", "runEnd(time gap 5min): whether the row is the last of its run (the last line before it went quiet)"),
        ("rank", "rank(by dept sort amount desc): where this row stands, 1 the largest of its dept (the same value, the same place)"),
        ("percentile", "percentile(column, 95%): the value 95% of them are at or under (p95 of a latency)"),
    ];

    // The words after which the names of columns come: when one is chosen from the list, the list of columns opens.
    // What a formula calls, by name: a word of the grammar that is called too (`any(…)`, `next(…)`) is offered where a name
    // stands as what is called.
    static readonly HashSet<string> CallNames = [.. Scalars.Select(s => s.Name), .. Aggregates.Select(a => a.Name), .. Places.Select(p => p.Name)];

    // The words of a formula's grammar (ExprParser.Words), as completion says them.
    static readonly Dictionary<string, string> WordSays = new()
    {
        ["show"] = "over the groups of a question: only(T show count() by file), max(T show count() by file)",
        ["where"] = "the rows to go over: count(T where level = \"Error\")", ["same"] = "of the rows alike the row named before it, this one where none is: first(logs after spot same file), sum(amount same dept)", ["by"] = "of each value of a column apart: prev(time by writer), all(T by file, any(where failed))",
        ["sort"] = "the order of the rows: first(T sort time), rank(sort amount desc)", ["desc"] = "the other way: the largest first",
        ["last"] = "the last N rows up to this one: avg(sales sort month last 3)", ["weight"] = "how much each row counts in an average: avg(price weight qty)", ["and"] = "both", ["or"] = "either", ["not"] = "the other way: not has, not in, not A",
        ["in"] = "one of a list: level in (\"Error\", \"Fatal\"); of a unit, the same in another: length in m", ["is"] = "whether a cell holds nothing: is empty, is not empty",
        ["empty"] = "a cell that holds nothing", ["has"] = "holds a text: message has \"timeout\", has any (…), has all (…), has word \"x\"",
        ["any"] = "one of the list: has any (\"429\", \"503\")", ["all"] = "every one of the list: has all (\"a\", \"b\")", ["word"] = "a whole word: has word \"fail\"",
        ["starts"] = "begins with: starts \"ERR\", starts any (…)", ["ends"] = "ends with: ends \".dll\"", ["line"] = "the line as written: line has \"x\"",
        ["after"] = "the rows after a row or a time: after restart, after this.began", ["before"] = "the rows before a row or a time",
        ["during"] = "the rows while a row lasts: during this, during outage", ["at"] = "the rows a time is in: at this.time",
        ["around"] = "the rows about a row: around spot within 30s", ["within"] = "how far: within 30s, within 3 rows", ["rows"] = "how far, in rows: after this within 1 rows", ["to"] = "until: after this to next, during A to B",
        ["next"] = "the row of its pair or table that comes next: after this to next", ["gap"] = "where the rows are far apart: runs(time gap 10min)",
        ["usual"] = "the silence a writer is told by: gap usual", ["this"] = "the row that asks: this.month, during this", ["true"] = "true", ["false"] = "false",
    };

    // Whether what is written ends inside the brackets of an aggregate (`countDistinct(logs.`): the bracket open last, not
    // closed, stands after the name of one.
    static bool InAggregate(string before)
    {
        int depth = 0;
        for (int i = before.Length - 1; i >= 0; i--)
        {
            if (before[i] == ')') depth++;
            else if (before[i] == '(' && depth-- == 0)
                return System.Text.RegularExpressions.Regex.Match(before[..i], @"([\p{L}_][\p{L}\p{N}_]*)\s*$") is { Success: true } m
                    && m.Groups[1].Value is "count" or "countDistinct" or "sum" or "avg" or "min" or "max" or "median" or "percentile" or "first" or "last" or "any" or "all" or "none" or "largest" or "smallest" or "stdev" or "stdevp" or "var" or "varp" or "product" or "countNumbers" or "list" or "listDistinct";
        }
        return false;
    }

    // The value written before a point at the end of `text` (`first(T where …)`, `T["k"]`, `途絶`, `途絶.前`): from the
    // point back to where it begins, its brackets as a whole. Null where none is.
    static string? Operand(string text)
    {
        int i = text.Length, depth = 0;
        while (i > 0)
        {
            char c = text[i - 1];
            if (c is ')' or ']') depth++;
            else if (c is '(' or '[') { if (depth == 0) break; depth--; }
            else if (depth == 0 && !(Lexer.IsNameChar(c) || c == '.')) break;
            else if (depth > 0 && c == '"') { int q = text.LastIndexOf('"', i - 2); if (q < 0) return null; i = q + 1; }
            i--;
        }
        var said = text[i..].Trim();
        return said.Length == 0 || said.StartsWith('.') ? null : said;
    }

    // What a question asks of a table (`{{ TABLE … }}` in a page, soro_query), after its name: each as the question reads it.
    public static readonly (string Word, string For)[] QuestionWords =
    [
        ("show", "the columns, or what is counted: show time, message; show count() by file"), ("where", "the rows a condition keeps"),
        ("marked", "the marked rows: marked, marked within 5 rows, marked within 30s"), ("around", "the rows about moments, or rows: around spot within 30s, around spot within 3 rows"),
        ("overview", "who wrote, when, how often, its silences, its levels and the shapes of what it says"),
        ("sort", "the order of the rows"), ("top", "the first so many rows"), ("by", "counted by a column: by file"),
        ("at", "a row whole, by where it is written: at \"Agent.log:120\""), ("after", "the rows after a row or a time"),
        ("before", "the rows before a row or a time"), ("during", "the rows while a row of a pair lasts"),
    ];

    // The table an aggregate goes over where the text ends inside its brackets: `count(T where …`, `first(T sort …`, of the
    // innermost bracket left open whose first word is a name (a table, as the caller checks). Null where none is open so.
    static string? GoneOver(string text)
    {
        int depth = 0;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            char c = text[i];
            if (c == ')') depth++;
            else if (c == '(' && depth-- == 0)
            {
                var first = System.Text.RegularExpressions.Regex.Match(text[(i + 1)..], @"^\s*([\p{L}_][\p{L}\p{N}_]*)\s");
                // (Only an aggregate's bracket that a name precedes: not a list, `in ("a", "b")`.)
                return i > 0 && Lexer.IsNameChar(text[i - 1]) && first.Success ? first.Groups[1].Value : null;
            }
        }
        return null;
    }

    // The words whose line says something in words, in quotes: `note "…"`, `book "…"`, `title "…"` (BookParser.Said).
    static readonly HashSet<string> TakesWords = ["note", "book", "xlabel", "ylabel"];
    static readonly HashSet<string> TakeColumns = ["col", "key", "total", "show", "hide", "sort", "rows", "across", "by", "same", "x", "y", "except", "same", "given"];

    /// <summary>
    /// What can be written at the cursor: at the start of a line, the words a line starts with there; after a
    /// word that takes columns (`col `, `show a, `), the columns of the table; after `from `, the tables and the files.
    /// </summary>
    /// <summary>
    /// What can be written at the cursor, **in the order of the alphabet** (2026-12-07, the user: a few letters typed
    /// bring what is wanted, and a list in one order is found in). The groups it is made of below (columns, then what
    /// is called, …) say what is offered; the order is by the names alone.
    /// </summary>
    [JsonRpcMethod("textDocument/completion")]
    public async Task<object?> Completion(JsonElement p)
    {
        if (await Offered(p) is not { } offered) return null;
        var items = System.Text.Json.JsonSerializer.SerializeToNode(offered);
        if (items is System.Text.Json.Nodes.JsonArray list)
            foreach (var item in list)
                if (item is System.Text.Json.Nodes.JsonObject one && one["label"]?.GetValue<string>() is { } label)
                {
                    // (`data`: the place it has among what is offered here by what it is: columns, then what is called…
                    // Nothing shows by it; the tests read which groups are offered, and in what order they were thought of.)
                    one["data"] = one["sortText"]?.GetValue<string>() ?? "";
                    one["sortText"] = label.ToLowerInvariant();
                    // (No `textEdit` where an item has none: the property is left out, not written as null. Written as
                    // null, VS Code's client fails on the item and nothing of the list is shown, "No suggestions": every
                    // list made of Item was so for two commits, 2026-12-26. Seen again in the e2e with this line taken
                    // out and the server built: the words of a table are not offered.)
                    if (one.ContainsKey("textEdit") && one["textEdit"] is null) one.Remove("textEdit");
                }
        return items;
    }

    async Task<object?> Offered(JsonElement p)
    {
        var uri = p.GetProperty("textDocument").GetProperty("uri").GetString()!;
        if (await Settled(uri) is not { } doc) return null;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        int at = p.GetProperty("position").GetProperty("line").GetInt32(), character = p.GetProperty("position").GetProperty("character").GetInt32();
        if (at >= lines.Length) return null;
        var before = BookParser.WholeBefore(lines, at, Math.Min(character, lines[at].Length));
        var book = doc.Book;
        // In a text (under `about` or `page NAME`), nothing is the book: nothing is offered. But for what a text quotes of the book
        // (`{{ … }}`): there a value, a table and what a formula calls are written, as after `value NAME =`.
        bool quoting = false;
        // Whether what is written is rows of a table a text quotes, `{{ TABLE where … }}`: read as between the brackets of
        // `first(TABLE where …`.
        bool rowsAsked = false;
        if (InText(lines, at))
        {
            int open = before.LastIndexOf("{{", StringComparison.Ordinal);
            if (open < 0 || before.IndexOf("}}", open, StringComparison.Ordinal) >= 0) return null;
            var asked = before[(open + 2)..].TrimStart();
            // `{{ TABLE show ` the columns of that table; `{{ TABLE where ` what a condition on its rows is made of.
            // (The `show` may come after the rows are chosen, `{{ TABLE where … sort … show `: the last one of the question.
            // The columns are those one may write: none the book made for itself, `jobs_s` of a pair. DESIGN.md §11.461.)
            var of = System.Text.RegularExpressions.Regex.Match(asked, @"^([\p{L}_][\p{L}\p{N}_]*)\s+(?:.*\s)?show\s+(.*)$");
            if (of.Success && book?.FindTable(of.Groups[1].Value) is { } quoted && !of.Groups[2].Value.Contains(" where "))
            {
                var said = of.Groups[2].Value.Split(',');
                if (!said[^1].Trim().All(c => Lexer.IsNameChar(c) || c == '.')) return null;
                var taken = said.SkipLast(1).Select(n => n.Trim()).ToHashSet();
                return quoted.Sayable.Where(c => (Lexer.IsName(c.Name) || c.Alias != null) && !taken.Contains(c.Name)).Select((c, i) => (object)new { label = c.Name, kind = 5, sortText = $"{i:D4}", insertText = c.Name }).ToList();
            }
            // `{{ TABLE `: what a question asks of a table (as soro_query asks it).
            if (System.Text.RegularExpressions.Regex.Match(asked, @"^([\p{L}_][\p{L}\p{N}_]*)\s+\p{L}*$") is { Success: true } asking && book?.FindTable(asking.Groups[1].Value) != null)
                return QuestionWords.Select((w, i) => (object)new { label = w.Word, kind = 14, detail = w.For, sortText = $"{i:D4}", insertText = w.Word + " " }).ToList();
            // `{{ TABLE where `, `sort`, `by`, a word of time: the rows of the table, chosen and put in order as between the
            // brackets of an aggregate, `first(TABLE where … sort …`. What is offered there is offered here, and after what
            // is whole, the two words a question ends with.
            if (System.Text.RegularExpressions.Regex.IsMatch(asked, @"^([\p{L}_][\p{L}\p{N}_]*)\s+(?:where|sort|by|after|before|during|around|at)\s")
                && book?.FindTable(asked[..asked.IndexOfAny([' ', '\t'])]) is { } askedOf)
            {
                // (`{{ TABLE … by `: what its rows are counted by, columns of it.)
                if (System.Text.RegularExpressions.Regex.Match(asked, @"\sby\s+((?:[\p{L}_][\p{L}\p{N}_.]*\s*,\s*)*)[\p{L}\p{N}_.]*$") is { Success: true } counted)
                {
                    var taken = counted.Groups[1].Value.Split(',').Select(n => n.Trim()).ToHashSet();
                    return askedOf.Sayable.Where(c => (Lexer.IsName(c.Name) || c.Alias != null) && !taken.Contains(c.Name)).Select((c, i) => (object)new { label = c.Name, kind = 5, sortText = $"{i:D4}", insertText = c.Name }).ToList();
                }
                (asked, rowsAsked) = ("first(" + asked, true);
            }
            // (`{{ check NAME `, of a check of the book: what is said of it, its label or what its left came to. §11.343.)
            if (System.Text.RegularExpressions.Regex.Match(asked, @"^check\s+([\p{L}_][\p{L}\p{N}_]*)\s+\p{L}*$") is { Success: true } checkNamed
                && book?.Checks.Any(c => c.Decl.Name == checkNamed.Groups[1].Value) == true)
                return new[] { ("show label", "its label and its sign: the label is the sentence"), ("show", "what its left came to and the sign: 0 ✓") }
                    .Select((w, i) => (object)new { label = w.Item1, kind = 14, detail = w.Item2, sortText = $"{i:D4}", insertText = w.Item1 }).ToList();
            // (`{{ check NAME show `: its label. §11.358.)
            if (System.Text.RegularExpressions.Regex.Match(asked, @"^check\s+([\p{L}_][\p{L}\p{N}_]*)\s+show\s+\p{L}*$") is { Success: true } showNamed
                && book?.Checks.Any(c => c.Decl.Name == showNamed.Groups[1].Value) == true)
                return new[] { (object)new { label = "label", kind = 14, detail = "its label and its sign: the label is the sentence", sortText = "0000", insertText = "label" } }.ToList();
            // (`{{ solve `: the solves of the book, each by its name.)
            if (System.Text.RegularExpressions.Regex.IsMatch(asked, @"^solve\s+[\p{L}\p{N}_]*$") && book is { Decl.Solves.Count: > 0 } && book.FindTable("solve") == null)
                return book.Decl.Solves.Select((s, i) => (object)new { label = s.Name, kind = 21, detail = "how the solve stands: what it came to and ✓, or ✗ and the condition that does not hold", sortText = $"{i:D4}", insertText = s.Name }).ToList();
            // (`{{ check CONDITION }}`: a claim, its condition a formula.)
            if (asked.StartsWith("check ", StringComparison.Ordinal)) asked = asked[6..];
            // (The rest is read as a formula written at the margin.)
            before = "value _ = " + asked;
            quoting = true;
        }
        // After `//`, the line is a note to the reader: nothing of the book is written there.
        if (!quoting)
        {
            char inQuotes = '\0';
            for (int i = 0; i + 1 < before.Length; i++)
            {
                if (Lexer.Step(ref inQuotes, before[i])) continue;
                if (before[i] == '/' && before[i + 1] == '/') return null;
            }
        }

        // The block the line is in: the line before it that starts at the margin.
        int head = at;
        while (head >= 0 && (head == at || lines[head].Length == 0 || char.IsWhiteSpace(lines[head][0]) || lines[head].StartsWith("//", StringComparison.Ordinal))) head--;
        var block = head < 0 ? [] : lines[head].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string kind = block.Length > 0 ? block[0] : "", name = block.Length > 1 ? block[1] : "";
        // Under a scenario or a test, after `given `: the values of the book, each to be given a number; after its `=`,
        // and after a test's `expect `, what a formula at the margin is made of.
        if (kind is "scenario" or "test" && before.Length > 0 && char.IsWhiteSpace(before[0]))
        {
            string under = before.TrimStart();
            if (under.StartsWith('-')) return null;
            if (System.Text.RegularExpressions.Regex.Match(under, @"^given\s+(.*)$") is { Success: true } given)
            {
                string said = given.Groups[1].Value;
                // (And the tables that can be given rows: those that read a CSV file or are written in the book. After
                // `TABLE show `, the columns its rows are given by.)
                if (said.All(Lexer.IsNameChar))
                    return (book?.Decl.Values ?? []).Select((v, i) => (object)new { label = v.Name, kind = 21, detail = v.Formula.Text.Trim(), sortText = $"{i:D4}", insertText = v.Name + " = " })
                        .Concat((book?.Tables ?? []).Where(t => !t.Decl.IsPivot && t.Decl.SourceTable == null).Select((t, i) => (object)new { label = t.Name + " show", kind = 7, detail = "rows of this table, one a line under it: - a, b", sortText = $"{500 + i:D4}", insertText = t.Name + " show " })).ToList();
                var rowsOf = System.Text.RegularExpressions.Regex.Match(said, @"^([\p{L}_][\p{L}\p{N}_]*)\s+show\s+(.*)$");
                if (rowsOf.Success && !said.Contains('=') && book?.FindTable(rowsOf.Groups[1].Value) is { } givenTable)
                {
                    var listedColumns = rowsOf.Groups[2].Value.Split(',');
                    if (!listedColumns[^1].Trim().All(Lexer.IsNameChar)) return null;
                    var taken = listedColumns.SkipLast(1).Select(n => n.Trim()).ToHashSet();
                    return givenTable.Columns.Where(c => c.Kind == ColumnKind.Data && Lexer.IsName(c.Name) && !taken.Contains(c.Name)).Select((c, i) => (object)new { label = c.Name, kind = 5, sortText = $"{i:D4}", insertText = c.Name }).ToList();
                }
                if (!said.Contains('=')) return null;
                before = "value _ = " + said[(said.IndexOf('=') + 1)..];
            }
            else if (kind == "test" && System.Text.RegularExpressions.Regex.Match(under, @"^expect\s+(.*)$") is { Success: true } expected) before = "value _ = " + expected.Groups[1].Value;
        }
        // Under a solve: after `vary `, the values that are numbers written in the book; in what is made large or small and
        // in a condition, what a formula at the margin is made of (it is asked of the book, as a `value` line is).
        if (kind == "solve" && before.Length > 0 && char.IsWhiteSpace(before[0]))
        {
            string under = before.TrimStart();
            int depth = before.Length - under.Length;
            var varying = System.Text.RegularExpressions.Regex.Match(under, @"^vary\s+(.*)$");
            if (varying.Success && depth <= 2)
            {
                var said = varying.Groups[1].Value.Split(',');
                if (!said[^1].Trim().All(Lexer.IsNameChar)) return null;
                var taken = said.SkipLast(1).Select(n => n.Trim()).ToHashSet();
                return (book?.Decl.Values ?? []).Where(v => !taken.Contains(v.Name) && (v.Formula.Root is NumberLit || v.Formula.Root is UnaryExpr { Operand: NumberLit }))
                    .Select((v, i) => (object)new { label = v.Name, kind = 21, detail = v.Formula.Text.Trim(), sortText = $"{i:D4}", insertText = v.Name }).ToList();
            }
            var formula = System.Text.RegularExpressions.Regex.Match(under, @"^(?:maximize|minimize|subject\s+to)\s+(.*)$");
            if (formula.Success) before = "value _ = " + formula.Groups[1].Value;
        }
        var table = book?.FindTable(name);
        TableData? Source() => kind switch
        {
            "pivot" or "pair" => table?.Decl.SourceTable is { } s ? book!.FindTable(s) : null,
            // (The table is the line's last word: a chart's title in quotes may stand between its name and `from`.)
            "view" or "chart" or "fit" => block.Length > 3 ? book?.FindTable(block[^1]) : null,
            _ => table,
        };

        // (`place`: ' ' puts an item before the others of the list, '~' after them; a pattern is a line to fill in, its name chosen first.)
        static object Item(string label, int itemKind, string? detail = null, string? insert = null, bool again = false, int order = 0, char? place = null, bool pattern = false, string? filter = null, object? edit = null) => new
        {
            label, kind = itemKind, detail, insertText = insert ?? label, insertTextFormat = pattern ? 2 : 1, filterText = filter, sortText = $"{place}{order:D4}",
            // (What it takes the place of, where that is more than the word at the cursor: see Above.)
            textEdit = edit,
            // A word that takes columns: once it is in, the list of the columns is asked for.
            command = again ? new { title = "", command = "editor.action.triggerSuggest" } : null,
        };
        // (A word that takes words, `note "…"`: the quotes put in with it, the cursor between them. §11.344.)
        IEnumerable<object> Words((string Word, string For)[] words) =>
            words.Select((w, i) => TakesWords.Contains(w.Word) ? Item(w.Word, 14, w.For, w.Word + " \"$1\"", order: i, pattern: true)
                : Item(w.Word, 14 /* keyword */, w.For, w.Word + " ", TakeColumns.Contains(w.Word) || w.Word is "stripes", i));
        // The first value a column holds (of its first rows): what it is like, shown beside its name.
        Value? Sample(TableData? of, Column c)
        {
            if (of == null || book == null) return null;
            try { return Enumerable.Range(0, Math.Min(of.RowCount, 50)).Select(r => book.GetCell(of, r, c)).FirstOrDefault(v => v is NumberValue or TextValue or DateValue or DateTimeValue or SpanValue or MonthValue or BoolValue); }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException) { return null; }
        }
        string? About(TableData? of, Column c)
        {
            string? type = c.Type.Kind == TypeKind.Infer ? null : c.Type.ToString();
            if (Sample(of, c) is not { } v) return type;
            var shown = book!.Shown(of!, v, c);
            if (shown.Length > 24) shown = shown[..24] + "…";
            return type == null ? $"e.g. {shown}" : $"{type}, e.g. {shown}";
        }
        IEnumerable<object> Columns(TableData? of, IEnumerable<string> taken, Func<Column, bool>? which = null) =>
            (of?.Sayable ?? []).Where(c => !taken.Contains(c.Name) && (Lexer.IsName(c.Name) || c.Alias != null) && which?.Invoke(c) != false).Select((c, i) => Item(c.Name, 5 /* field */, About(of, c), order: i));

        // The folder above, offered within a path typed in quotes. After a folder gone into, `"changed/`, it goes back
        // out of it: the folder is taken away (`"`), where `../` put after it left `"changed/../`. After nothing, or
        // after `../`, it is `../` more. (`typed`: the path as far as the cursor; `into`: its folders, with their `/`.)
        object Above(string typed, string into, Func<string, string> open)
        {
            var last = System.Text.RegularExpressions.Regex.Match(into, @"[^/]+/$");
            if (!last.Success || last.Value == "../") return Item("../", 19, "the folder above", open("../"), again: true, order: 900);
            // (The folder and what is typed after it are what the item takes the place of, and what it is found by.)
            int from = before.Length - (typed.Length - into.Length) - last.Length;
            return Item("../", 19, "the folder above", "", again: true, order: 900, filter: last.Value + "../",
                edit: new { range = new { start = new { line = at, character = from }, end = new { line = at, character = before.Length } }, newText = "" });
        }

        // A folder to go into, offered within a path. The folder the path has just come out of, `"../changed/` typed in
        // a book that is in `changed`, goes back into it by taking the `../` away (`"`): the path is as short as it can
        // be said, and does not name the folder the files are found from. (`root`: the folder the path is from.)
        object Below(string name, string detail, int order, string typed, string into, string root, Func<string, string> open)
        {
            if (into.EndsWith("../", StringComparison.Ordinal)
                && string.Equals(Path.GetFileName(Path.GetFullPath(Path.Combine(root, into[..^3])).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), name, Workbook.PathComparison))
                return Item(name + "/", 19, detail, "", again: true, order: order, filter: "../" + name + "/",
                    edit: new { range = new { start = new { line = at, character = before.Length - (typed.Length - into.Length) - 3 }, end = new { line = at, character = before.Length } }, newText = "" });
            return Item(name + "/", 19, detail, open(name + "/"), again: true, order: order);
        }

        // After `use "`: the books beside this one (not itself), and the folders to go into (DESIGN.md §11.232).
        var using_ = System.Text.RegularExpressions.Regex.Match(before, "^use\\s+\"(?<typed>[^\"]*)$");
        if (using_.Success)
        {
            var typedPath = using_.Groups["typed"].Value.Replace('\\', '/');
            // (The book's name closes the quote where nothing after the cursor does: see `from`.)
            string shutting = lines[at][Math.Min(character, lines[at].Length)..].StartsWith('"') ? "" : "\"";
            string into = typedPath.Contains('/') ? typedPath[..(typedPath.LastIndexOf('/') + 1)] : "";
            var items = new List<object>();
            try
            {
                var folder = Path.GetFullPath(Path.Combine(doc.Dir, into));
                items.AddRange(Directory.EnumerateFiles(folder, "*.soro").Where(f => !string.Equals(f, doc.Path, Workbook.PathComparison)).Order()
                    .Select((f, i) => Item(Path.GetFileName(f), 17 /* file */, "a book: its tables, values and checks are this one's too", Path.GetFileName(f) + shutting, order: i)));
                items.AddRange(Directory.EnumerateDirectories(folder).Select(Path.GetFileName).OfType<string>().Where(d => !d.StartsWith('.') && d is not ("node_modules" or "bin" or "obj")).Order()
                    .Select((d, i) => Below(d, "a folder: the books in it", 300 + i, typedPath, into, doc.Dir, name => name)));
                if (Directory.GetParent(folder) != null && !typedPath[into.Length..].StartsWith('.')) items.Add(Above(typedPath, into, name => name));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            return items;
        }

        // After the name of a block: `from`.
        if (System.Text.RegularExpressions.Regex.IsMatch(before, @"^(table|pivot|pair|compare|fit|view|chart)\s+[\p{L}_][\p{L}\p{N}_]*\??\s+\p{L}*$"))
            return new List<object> { Item("from", 14, "what it is made from", "from ", again: true) };

        // After `from `: the tables of the book, and for a table the files beside it, each in quotes as a book writes a
        // file (`from "items.csv"`); inside a quote, the files and folders of the path typed so far. DESIGN.md §11.441.
        // After a comma the next of them, `from "a.csv", "b.csv"`, `from robot, studio`: of the kind the first is (files
        // after a file, tables after a table), without those the line names already.
        var from = System.Text.RegularExpressions.Regex.Match(before, @"^(table|pivot|pair|compare|fit|view|chart)\s+(?<own>\S+)\s+from\s+(?<named>(?:(?:""[^""]*""|[^\s"",]+)(?:\s+as\s+[^\s"",]+)?\s*,\s*)*)(?:(?<quote>"")(?<path>[^""]*)|(?<path>[^\s"",]*))$");
        if (from.Success)
        {
            // (What the line names before the cursor, each as it is written, a file without its quotes.)
            var sources = System.Text.RegularExpressions.Regex.Matches(from.Groups["named"].Value, @"(?:""(?<file>[^""]*)""|(?<table>[^\s"",]+))(?:\s+as\s+[^\s"",]+)?\s*,").ToList();
            bool afterFile = sources.Count > 0 && sources[0].Groups["file"].Success, afterTable = sources.Count > 0 && !afterFile;
            var files = sources.Where(m => m.Groups["file"].Success).Select(m => m.Groups["file"].Value.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var tables = sources.Where(m => m.Groups["table"].Success).Select(m => m.Groups["table"].Value).ToHashSet(StringComparer.Ordinal);
            // (Right after the comma, with no blank typed: the blank is put in with the name.)
            string lead = before.EndsWith(',') ? " " : "";
            bool shut = lines[at][Math.Min(character, lines[at].Length)..].StartsWith('"');
            // (What is typed so far may lead into a folder: `"runs/`, `"../data/`. The list is of that folder, and what is put in is the name alone.)
            bool quoted = from.Groups["quote"].Success;
            var typedPath = quoted ? from.Groups["path"].Value.Replace('\\', '/') : "";
            string into = typedPath.Contains('/') ? typedPath[..(typedPath.LastIndexOf('/') + 1)] : "";
            // (Any table but the one this line names: the block the line is in is this line itself, not the one before it.)
            var items = quoted || afterFile ? [] : (book?.Tables ?? []).Where(t => t.Name != from.Groups["own"].Value && !tables.Contains(t.Name))
                .Select((t, i) => Item(t.Name, 7 /* class */, t.Decl.IsPivot ? "pivot" : "table", lead.Length > 0 ? lead + t.Name : null, order: 100 + i)).ToList();
            if (from.Groups[1].Value == "table" && !afterTable)
                try
                {
                    // (From the book's `folder` when it says one: the files of `from` are found there.)
                    var folder = Path.GetFullPath(Path.Combine(book?.FilesDir ?? doc.Dir, into));
                    // (Outside a quote the quotes are put in with the name: a file whole, a folder with its quote left open.)
                    // (Inside a quote the name alone, where the quote is closed after the cursor, as the editor closes it
                    // when it is typed; where it is not, a quote typed before other words or with that turned off, the
                    // file's name closes it: `from "items.csv` was left open.)
                    string Whole(string name) => quoted ? (shut ? name : name + "\"") : lead + "\"" + name + "\"";
                    string Open(string name) => quoted ? name : lead + "\"" + name;
                    // (A .gz, as what it holds; a zip, as a folder: `case.zip/` and the files in it. DESIGN.md §11.224.)
                    static bool Read(string name) => Path.GetExtension(name).ToLowerInvariant() is ".csv" or ".tsv" or ".tab" or ".jsonl" or ".ndjson" or ".log" or ".txt" or ".dat" or ".prn";
                    items.AddRange(Directory.EnumerateFiles(folder).Where(f => (Read(f) || Packed.IsGz(f) && Read(f[..^3])) && !files.Contains(into + Path.GetFileName(f))).Order().Select((f, i) => Item(Path.GetFileName(f), 17 /* file */, insert: Whole(Path.GetFileName(f)), order: i)));
                    items.AddRange(Directory.EnumerateFiles(folder, "*.zip").Order().Select((f, i) => Item(Path.GetFileName(f) + "/", 19 /* folder */, "a zip: read as a folder, `\"" + Path.GetFileName(f) + "/**/*.log\"`", Open(Path.GetFileName(f) + "/"), order: 200 + i)));
                    // The folders in it, to go into (not the hidden ones), and the one above it, last: a book mostly reads what lies beside it or under it.
                    items.AddRange(Directory.EnumerateDirectories(folder).Select(Path.GetFileName).OfType<string>().Where(d => !d.StartsWith('.') && d is not ("node_modules" or "bin" or "obj")).Order()
                        .Select((d, i) => Below(d, "a folder: the files in it", 300 + i, typedPath, into, book?.FilesDir ?? doc.Dir, Open)));
                    if (Directory.GetParent(folder) != null && !typedPath[into.Length..].StartsWith('.')) items.Add(Above(typedPath, into, Open));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            return items;
        }

        // ---- on a line that joins ----

        // What is written of a table put beside another (`join TABLE as NAME on COLUMN = COLUMN`, the same after a compare's
        // `with`): `own` the table being written, `basis` the one it is made from.
        List<object>? Beside(string said, string own, TableData? basis)
        {
            // The table to join: any table but this one.
            if (!said.Any(char.IsWhiteSpace))
                return (book?.Tables ?? []).Where(t => t.Name != own).Select((t, i) => Item(t.Name, 7 /* class */, t.Decl.IsPivot ? "pivot" : "table", t.Name + " ", again: true, order: i)).ToList();
            var parts = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var other = book?.FindTable(parts[0]);
            int onAt = Array.IndexOf(parts, "on");
            // After the table: `on` (what the rows are matched by), or `as` (another name for it, when it is joined twice).
            if (onAt < 0)
                return System.Text.RegularExpressions.Regex.IsMatch(said, @"^\S+(\s+as\s+\S+)?\s+\p{L}*$")
                    ? new List<object> { Item("on", 14, "the columns the rows are matched by: on COLUMN (the same name in both), or on COLUMN = COLUMN_OF_" + parts[0], "on ", again: true, order: 0) }
                        .Concat(parts.Length == 1 || parts.Length == 2 && !said.EndsWith(' ') ? [Item("as", 14, "another name for the joined table: its columns are read as NAME.COLUMN", "as ", order: 1)] : Array.Empty<object>()).ToList()
                    : null;
            // After `on`: a column of the table this one is made from; after `=`, a column of the joined table.
            var last = said[(said.LastIndexOf(" on ", StringComparison.Ordinal) + 4)..].Split(',')[^1];
            if (last.Contains('='))
                return last[(last.IndexOf('=') + 1)..].Trim().All(Lexer.IsNameChar) ? Columns(other, []).ToList() : null;
            if (!last.Trim().All(c => Lexer.IsNameChar(c) || c == '.')) return null;
            // (The columns both have come first: joined on by one name, nothing more is written.)
            return (basis?.Sayable ?? []).Where(c => Lexer.IsName(c.Name) || c.Alias != null).OrderBy(c => other?.Find(c.Name) == null)
                .Select((c, n) => Item(c.Name, 5 /* field */, About(basis, c), order: n)).ToList();
        }

        var joining = System.Text.RegularExpressions.Regex.Match(before, @"^\s+(?:(?:left|full)\s+)?join\s+(.*)$");
        if (joining.Success && kind == "table") return Beside(joining.Groups[1].Value, name, block.Length > 3 ? book?.FindTable(block[3]) : null);

        // The line of a compare, after its first table: `with`, then the other table and what the rows are paired by.
        var comparing = System.Text.RegularExpressions.Regex.Match(before, @"^compare\s+(?<own>\S+)\s+from\s+(?<from>\S+)\s+(?<rest>.*)$");
        if (comparing.Success)
        {
            var after = comparing.Groups["rest"].Value;
            if (!after.StartsWith("with ", StringComparison.Ordinal))
                return after.All(char.IsLetter) ? new List<object> { Item("with", 14, "the table its rows are held against: with TABLE on COLUMN", "with ", again: true) } : null;
            return Beside(after[5..].TrimStart(), comparing.Groups["own"].Value, book?.FindTable(comparing.Groups["from"].Value));
        }

        // What is a formula, as another line writes one: at the margin `mark NAME = ` (as `value NAME =`); under a table a
        // condition, `mark where `, `exclude `, a pair's `start NAME = ` and `end NAME = ` (as `where`).
        if (System.Text.RegularExpressions.Regex.Match(before, @"^mark\s+([\p{L}_][\p{L}\p{N}_]*)\s*=(.*)$") is { Success: true } markNamed)
            before = "value " + markNamed.Groups[1].Value + " =" + markNamed.Groups[2].Value;
        else if (before.Length > 0 && char.IsWhiteSpace(before[0])
            && System.Text.RegularExpressions.Regex.Match(before.TrimStart(), @"^(?:mark\s+where|exclude|(?:start|end)\s+[\p{L}_][\p{L}\p{N}_]*\s*=)\s(.*)$") is { Success: true } condition)
            before = before[..(before.Length - before.TrimStart().Length)] + "where " + condition.Groups[1].Value;

        // `{NAME:` in a format (of a table's `format`, a `find`, a pattern, `find(TEXT, "…")`): the types a field is read as.
        if (System.Text.RegularExpressions.Regex.IsMatch(before, @"""[^""]*\{[\p{L}_][\p{L}\p{N}_]*:\p{L}*$"))
            return PatternRows.Types.Select((type, i) => Item(type, 25 /* type */, order: i)).ToList();

        // ---- in a formula, and around it ----

        // (`hidden col NAME …` is a column's line as `col NAME …` is: what follows its words is offered alike.)
        var line = System.Text.RegularExpressions.Regex.Replace(before.TrimStart(), @"^hidden\s+(?=col\s)", "");
        bool indented = before.Length > 0 && char.IsWhiteSpace(before[0]);
        // `col NAME ` with nothing after: what comes next is `=` (a formula) or `:` (a type). A column the file has gets a
        // type first; a new name can only be a formula. Chosen, it is put in with a blank, and the list after it opens.
        var named = System.Text.RegularExpressions.Regex.Match(line, @"^col\s+([\p{L}_][\p{L}\p{N}_]*)\s+$");
        if (indented && named.Success && kind is "table" or "pivot" or "pair" or "compare")
        {
            bool there = kind == "table" && table?.Find(named.Groups[1].Value) is { Kind: not ColumnKind.Computed };
            // (A column the file has cannot be a formula too: only its type is said.)
            var next = new List<object>();
            if (!there) next.Add(Item("=", 24 /* operator */, "a formula: what the column is, calculated for each row", "= ", again: true, order: 0));
            if (kind == "table") next.Add(Item(":", 24, "its type: a unit (円), int, number, date, month, or a table it names a row of", ": ", again: true, order: there ? 0 : 1));
            return next;
        }

        // `value NAME ` with nothing after: `=` comes next.
        if (!indented && System.Text.RegularExpressions.Regex.IsMatch(line, @"^value\s+[\p{L}_][\p{L}\p{N}_]*\s+$"))
            return new List<object> { Item("=", 24 /* operator */, "what the value is: a number with its unit (250円), or a formula", "= ", again: true) };

        // Where a formula is written: after `col NAME =`, `cell`, `check`, `warn`, `where`, and at the margin `value NAME =`, `check` and `warn`.
        var written = System.Text.RegularExpressions.Regex.Match(line, indented
            ? @"^(col)\s+[\p{L}_][\p{L}\p{N}_]*\s*=(.*)$|^(cell|check|warn|where)\s(.*)$"
            : @"^(value)\s+[\p{L}_][\p{L}\p{N}_]*\s*=(.*)$|^(check|warn)\s(.*)$");
        if (written.Success)
        {
            string starts = written.Groups[1].Success ? written.Groups[1].Value : written.Groups[3].Value;
            string text = written.Groups[1].Success ? written.Groups[2].Value : written.Groups[4].Value;
            // (`check 残り無し count(…`: the check's name, and then its formula. Not a name of the book, which a formula begins with.)
            if (starts is "check" or "warn" && Soro.Syntax.BookParser.NameAlone(text) is var (checkName, claim)
                && book?.FindTable(checkName) == null && book?.Decl.Values.Any(v => v.Name == checkName) != true && table?.Find(checkName) == null) text = claim;
            // After `:` at the end of a column's line: its type.
            if (starts == "col" && System.Text.RegularExpressions.Regex.IsMatch(text, @":\s*[^\s:]*$") || System.Text.RegularExpressions.Regex.IsMatch(line, @"^col\s+[\p{L}_][\p{L}\p{N}_]*\s*:\s*[^\s:=]*$"))
                return Types();
            // After a row and a point: the columns of its table, and where it is written. A row is what the book names one (a
            // mark, `途絶`), or what gives one: `first(T where …).`, `largest(T where …, C).`, `T["key"].`. What it is, is asked
            // of the book; one it cannot work out (it reads `this`) is the row of the table it names.
            if (System.Text.RegularExpressions.Regex.Match(text, @"\.[\p{L}\p{N}_]*$") is { Success: true } point && Operand(text[..point.Index]) is { Length: > 0 } operand
                && book != null && book.FindTable(operand) == null && operand != Workbook.This && (indented ? table?.Find(operand) : null) == null && Source()?.Find(operand) == null)
            {
                TableData? rowOf = null;
                try { if (book.Evaluate(operand) is RowValue row) rowOf = book.FindTable(row.Table); }
                catch (Exception e) when (e is SyntaxException or InvalidOperationException or ArgumentException or KeyNotFoundException) { }
                rowOf ??= System.Text.RegularExpressions.Regex.Match(operand, @"^(?:first|last|largest|smallest)\(\s*([\p{L}_][\p{L}\p{N}_]*)|^([\p{L}_][\p{L}\p{N}_]*)\[") is { Success: true } gives
                    ? book.FindTable(gives.Groups[1].Success ? gives.Groups[1].Value : gives.Groups[2].Value) : null;
                if (rowOf != null)
                {
                    var ofRow = Columns(rowOf, []).ToList();
                    if (rowOf.Find("at") == null) ofRow.Add(Item("at", 5, "where the row is written: Agent.log:120", order: 990));
                    if (rowOf.Find("time") == null && book.TimesOf(rowOf) != null) ofRow.Add(Item("time", 5, "the time of the row, by the column its table goes by time with", order: 991));
                    return ofRow;
                }
            }
            // `table.`: the columns of that table.
            var dotted = System.Text.RegularExpressions.Regex.Match(text, @"([\p{L}_][\p{L}\p{N}_]*)\.[\p{L}\p{N}_]*$");
            // `this.`: the columns of the table the line is in, whose row asks what an aggregate reads of other rows.
            if (dotted.Success && dotted.Groups[1].Value == Workbook.This && indented && table?.Find(Workbook.This) == null) return Columns(table, []).ToList();
            // `NAME.` of a table joined under another name (`join 拠点 as 出発`): that table's columns.
            if (dotted.Success && book?.FindTable(dotted.Groups[1].Value) == null && indented
                && (table?.Decl.Joins ?? Source()?.Decl.Joins ?? []).FirstOrDefault(j => j.Alias == dotted.Groups[1].Value) is { } renamed)
                return Columns(book?.FindTable(renamed.Table), []).ToList();
            if (dotted.Success && book?.FindTable(dotted.Groups[1].Value) == null)
            {
                // `date.`: the parts a date has (its month with the year, its year, its day); of a month, its year.
                var owner = (indented ? table?.Find(dotted.Groups[1].Value) : null) ?? Source()?.Find(dotted.Groups[1].Value);
                var holder = indented && table?.Find(dotted.Groups[1].Value) != null ? table : Source();
                var first = owner == null || holder == null ? null : Enumerable.Range(0, Math.Min(holder.RowCount, 50)).Select(r => book!.GetCell(holder, r, owner)).FirstOrDefault(v => v is not EmptyValue);
                var parts = first switch
                {
                    DateValue => [Item("yearMonth", 10 /* property */, "the date cut at its month: 2027-01 (to group rows by)", order: 0), Item("year", 10, "the year: 2027", order: 1),
                        Item("month", 10, "the month of the year: 1 to 12", order: 2), Item("day", 10, "the day of the month: 15", order: 3),
                        Item("week", 10, "the date cut at its week: the Monday it begins with, 2027-01-04 (to group rows by week)", order: 4),
                        Item("weekday", 10, "the day of the week by its name: \"Mon\" to \"Sun\", in the order of the week", order: 5)],
                    MonthValue => [Item("year", 10, "the year: 2027", order: 0), Item("month", 10, "the month of the year: 1 to 12", order: 1)],
                    SpanValue => [Item("milliseconds", 10, "all of it in thousandths of a second: 0:00:01.500 is 1500", order: 4), Item("seconds", 10, "all of it in seconds, a number: 1:30:00 is 5400", order: 0), Item("minutes", 10, "all of it in minutes: 1:30:00 is 90", order: 1),
                        Item("hours", 10, "all of it in hours: 1:30:00 is 1.5", order: 2), Item("days", 10, "all of it in days: 36:00:00 is 1.5", order: 3)],
                    DateTimeValue => [Item("date", 10, "its day: 2027-01-31 (to group rows by day)", order: 0), Item("hour", 10, "the hour of the day: 0 to 23", order: 1),
                        Item("minute", 10, "the minute of the hour: 0 to 59", order: 2), Item("second", 10, "the second of the minute: 0 to 59", order: 3),
                        Item("yearMonth", 10, "its day cut at its month: 2027-01", order: 4), Item("year", 10, "the year: 2027", order: 5),
                        Item("month", 10, "the month of the year: 1 to 12", order: 6), Item("day", 10, "the day of the month: 15", order: 7),
                        Item("week", 10, "its day cut at its week: the Monday it begins with, 2027-01-04", order: 8),
                        Item("weekday", 10, "the day of the week by its name: \"Mon\" to \"Sun\", in the order of the week", order: 9)],
                    _ => (List<object>?)null,
                };
                // After the name of an end of a pair (`終了.`, `途絶.後.`): the columns of the row at that end, those of the
                // pair's source, and where it is written; after the parts of its time. DESIGN.md §11.289.
                string end = dotted.Groups[1].Value;
                if (book?.Tables.Select(book.PairWritten).FirstOrDefault(t => t?.Decl is { } d && (d.PairStart?.Name == end || d.PairEnd?.Name == end))?.Source is { } ended)
                {
                    parts ??= [];
                    parts.AddRange(ended.Sayable.Where(c => Lexer.IsName(c.Name)).Select((c, i) => Item(c.Name, 5 /* field */, About(ended, c), order: 100 + i)));
                    if (ended.Find("at") == null) parts.Add(Item("at", 5, "where the row at that end is written: Agent.log:120", order: 99));
                }
                return parts;
            }
            if (dotted.Success)
            {
                // (Of the table the line is in: not the column the line itself says.)
                var self = starts == "col" && dotted.Groups[1].Value == name ? System.Text.RegularExpressions.Regex.Match(line, @"^col\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value : "";
                var dottedTable = book?.FindTable(dotted.Groups[1].Value);
                var ofTable = Columns(dottedTable, [self]).ToList();
                // (And where each row is, of a table that reads files: `countDistinct(logs.file() where …)`. §11.337.)
                if (dottedTable?.Decl is { } decl && (decl.SourceFile != null || decl.Parts.Any(p => p.IsFile)) && InAggregate(text[..dotted.Index]))
                {
                    ofTable.Add(Item("file()", 3 /* function */, "the file each row is of, of the rows an aggregate counts: countDistinct(TABLE.file() where …)", order: 980));
                    ofTable.Add(Item("line()", 3, "the line each row is at in its file", order: 981));
                    ofTable.Add(Item("series()", 3, "the log each row's file is one of (Agent of Agent0.log)", order: 982));
                }
                return ofTable;
            }
            // After a column and `=` or `!=`: the values the column holds, to compare it with (texts in their quotes, months as they are).
            var compared = System.Text.RegularExpressions.Regex.Match(text, @"([\p{L}_][\p{L}\p{N}_]*)\s*!?=\s*(?:(?<quote>"")(?<typed>[^""]*)|[\p{L}\p{N}_]*)$");
            var held = new List<object>();
            if (compared.Success && indented)
            {
                var holder = table?.Find(compared.Groups[1].Value) != null ? table : Source();
                var column = holder?.Find(compared.Groups[1].Value);
                bool quoted = compared.Groups["quote"].Success;
                if (column != null && Sample(holder, column) is TextValue or MonthValue)
                {
                    var distinct = new HashSet<string>();
                    foreach (var v in Enumerable.Range(0, Math.Min(holder!.RowCount, 5000)).Select(r => book!.GetCell(holder, r, column)))
                    {
                        string? said = v switch { TextValue t when !t.S.Contains('"') && t.S.Length <= 60 => t.S, MonthValue when !quoted => book!.Format(v), _ => null };
                        // (What the table masks is not offered: the sign that stands for it is no value.)
                        if (said == null || book!.Shown(holder, v, column) != book.Format(v) || !distinct.Add(said) || distinct.Count > 40) continue;
                        // (A code in hex is compared without quotes, DESIGN.md §11.398: within them it is not offered.)
                        bool code = v is TextValue && Soro.Syntax.ExprParser.Compared(said).StartsWith("0x", StringComparison.Ordinal);
                        if (code && quoted) continue;
                        // (Inside the quotes already: the rest of the text, and the quote that closes it.)
                        held.Add(v is MonthValue || code ? Item(said, 12 /* value */, order: distinct.Count, place: ' ')
                            : quoted ? Item(said, 12, insert: said + "\"", order: distinct.Count, place: ' ')
                            : Item($"\"{said}\"", 12, order: distinct.Count, place: ' ', filter: said));
                    }
                }
                if (quoted) return held;
            }
            // A name is to come: at the start, after a blank, an operator, a bracket or a comma. (Not in the middle of a number: 0円.)
            var partial = System.Text.RegularExpressions.Regex.Match(text, @"(^|[\s(,+\-*/=<>])[\p{L}_][\p{L}\p{N}_]*$|(^|[\s(,+\-*/=<>])$");
            if (!partial.Success) return null;
            // The words of the grammar that may come here, as the parser reads them (ExprParser.WordsAt): after a value only
            // they (`and`, `where`, `desc`, `within`…), where a name stands those beside the names (`not`, `word` after `has`).
            var begun = System.Text.RegularExpressions.Regex.Match(text, @"[\p{L}_][\p{L}\p{N}_]*$").Value;
            var (grammar, nameStands) = ExprParser.WordsAt(text[..^begun.Length], CallNames);
            // (A time alone, `after 再起動`, ends a condition of rows: a `where`. A value, a column or a check is no condition of rows.)
            if (starts != "where" && text[..^begun.Length].Trim().Length == 0) grammar.RemoveAll(w => w is "after" or "before" or "during" or "at");
            // (Of rows, not of an aggregate over them: no `last 3`. A question chooses its rows once, and after their order
            // says only how many and which columns: `TABLE sort ms where …` is not read.)
            if (rowsAsked)
            {
                bool chosen = System.Text.RegularExpressions.Regex.IsMatch(text, @"^\s*first\(\S+\s+where\s"), ordered = System.Text.RegularExpressions.Regex.IsMatch(text, @"\ssort\s");
                grammar.RemoveAll(w => w == "last" || w == "where" && (chosen || ordered) || ordered && w is "by" or "sort" or "same" or "after" or "before" or "during" or "at" or "around");
            }
            // (After a value they are all there is, first. Where a name stands, after the names, the values and the tables: a
            // formula mostly begins with a column or what is called, seldom with `not`.)
            var words = grammar.Select((w, i) => Item(w, 14 /* keyword */, WordSays.GetValueOrDefault(w), w + " ", again: true, order: nameStands ? 980 + i : i, place: nameStands ? null : ' ')).ToList();
            // (Of the rows a text quotes, `{{ TABLE where … `: after what is whole, how many of them and which columns.)
            if (rowsAsked && System.Text.RegularExpressions.Regex.IsMatch(text[..^begun.Length], @"[\p{L}\p{N}_"")\]]\s+$")
                && !System.Text.RegularExpressions.Regex.IsMatch(text[..^begun.Length], @"\b(?:where|sort|by|and|or|not|after|before|during|around|at|within|has|in|is|starts|ends|word|any|all|top|to)\s+$"))
                words.AddRange(QuestionWords.Where(w => w.Word is "top" or "show").Select((w, i) => Item(w.Word, 14, w.For, w.Word + " ", again: true, order: 995 + i, place: nameStands ? null : ' ')));
            if (!nameStands) return held.Concat(words).ToList();

            // (One that is given nothing is put in whole, with its closing bracket: there is nothing to type between them. One
            // that may be given something or nothing is put in whole too, the cursor between the brackets and the list open
            // there: closed, it is given nothing.)
            IEnumerable<object> Calls((string Name, string For)[] some, int from) =>
                some.Select((f, i) => NoArguments.Contains(f.Name) ? Item(f.Name, 3 /* function */, f.For, f.Name + "()", order: from + i)
                    : MayHaveArguments.Contains(f.Name) ? Item(f.Name, 3 /* function */, f.For, f.Name + "($0)", again: true, order: from + i, pattern: true)
                    : Item(f.Name, 3 /* function */, f.For, f.Name + "(", again: true, order: from + i));
            // (Not the column the line itself says: a column is not calculated from itself.)
            var own = starts == "col" ? System.Text.RegularExpressions.Regex.Match(line, @"^col\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value : "";
            IEnumerable<object> Named(TableData? of, int from) =>
                (of?.Sayable ?? []).Where(c => (Lexer.IsName(c.Name) || c.Alias != null) && c.Name != own).Select((c, i) => Item(c.Name, 5 /* field */, About(of, c), order: from + i));
            // (Not the value the line itself says.)
            var ownValue = starts == "value" ? System.Text.RegularExpressions.Regex.Match(line, @"^value\s+([\p{L}_][\p{L}\p{N}_]*)").Groups[1].Value : "";
            var values = (book?.Decl.Values ?? []).Where(v => v.Name != ownValue).Select((v, i) => Item(v.Name, 21 /* constant */, v.Formula.Text, order: 600 + i));
            // (Every table but the one the line is in; a line at the margin is in none.)
            var tables = (book?.Tables ?? []).Where(t => !indented || t.Name != name).Select((t, i) => Item(t.Name, 7 /* class */, t.Decl.IsPivot ? "pivot" : "table", t.Name + ".", again: true, order: 700 + i));
            var all = new List<object>(held.Concat(words));
            // (Inside an aggregate over a table, `count(T where …`, a name alone is a column of T: its columns stand in
            // place of those of the line's table, whose row is `this`. DESIGN.md §11.257.)
            var over = GoneOver(text) is { } goneOver ? book?.FindTable(goneOver) : null;
            if (indented && kind == "pivot")
            {
                // A pivot's formula is of many rows: what adds them up comes first, then the pivot's own columns (calculated
                // with by name), then those of the table it is made of (to go inside sum(…)).
                all.AddRange(Calls(Aggregates, 0));
                if (starts == "col") all.AddRange(Named(table, 100));
                all.AddRange(Named(over ?? Source(), 300));
                all.AddRange(Calls(Scalars, 500));
            }
            else
            {
                // A table's formula is of one row: its columns first, then what is called.
                all.AddRange(Named(over ?? (indented ? table : null), 0));
                all.AddRange(Calls(Scalars, 300));
                all.AddRange(Calls(Aggregates, 400));
                if (indented) all.AddRange(Calls(Places, 450));
            }
            all.AddRange(values);
            all.AddRange(tables);
            // (`this.列`: in what an aggregate reads of the rows it goes over, the row that asks. DESIGN.md §11.257.)
            // (After a word of time it is the row itself, `during this`: no point put after it. DESIGN.md §11.276.)
            if (indented)
            {
                bool row = System.Text.RegularExpressions.Regex.IsMatch(text, @"\b(during|after|before|around|at)\s+[\p{L}_]*$");
                all.Add(Item(Workbook.This, 14 /* keyword */, "the row that asks, between the brackets of an aggregate: its column this.month (count(T where month <= this.month after this.began)), the row itself after a word of time (during this). A name alone there is a column of the rows gone over, or a value or a mark of the book", row ? Workbook.This : Workbook.This + ".", again: !row, order: 990));
            }
            // A name the list has twice (a column of the pivot and of its table) is offered once.
            var seen = new HashSet<string>();
            return all.Where(item => seen.Add((string)item.GetType().GetProperty("label")!.GetValue(item)!)).ToList();
        }
        // After `col NAME :` (no formula): its type.
        if (indented && System.Text.RegularExpressions.Regex.IsMatch(line, @"^col\s+[\p{L}_][\p{L}\p{N}_]*\s*:\s*[^\s:=]*$")) return Types();

        List<object> Types()
        {
            // The types there are, the units the book says (`unit 円` at the margin) and those of them its columns are
            // made of already (円/人日), and the tables a column can name a row of.
            var units = (book?.Decl.Units.Keys ?? Enumerable.Empty<string>()).Concat((book?.Decl.Tables ?? []).SelectMany(t => t.Cols).Select(c => c.TypeText?.Trim()).OfType<string>()
                .Where(u => u.Length > 0 && u is not ("int" or "number" or "text" or "date" or "datetime" or "timespan" or "yearMonth" or "bool" or "level" or "%") && !u.StartsWith("datetime ", StringComparison.Ordinal) && !u.StartsWith("date ", StringComparison.Ordinal)
                    && book?.FindTable(u) == null && Unit.TryParse(u, out var written) && book?.Unsaid(written) == null)).Distinct().ToList();
            var types = units.Select((u, i) => Item(u, 11 /* unit */, "a unit of this book: amounts of it add up, and do not mix with another", order: i))
                .Concat(new (string Type, string For)[]
                {
                    ("int", "a whole number: 12"), ("number", "a number, with decimals or not: 12.5"), ("%", "a ratio, shown in percent: 0.25 is 25%"),
                    ("date", "a day: 2027-01-05"), ("datetime", "a day and a time: 2027-01-05 10:24:19"),
                    ("datetime unixms", "of a column of numbers that count the milliseconds since 1970-01-01 00:00 UTC (1700000000000): read as the times they are, by the clock of the book's `zone`"),
                    ("datetime unix", "the same of seconds (1700000000)"), ("timespan", "a length of time: 1:30:00 (in a formula 90min, 1.5h, 3d, 45s)"), ("yearMonth", "a month of a year: 2027-01"), ("text", "words, as they are"), ("bool", "true or false"),
                    ("level", "a log's level, read as level() writes one: INFO, Information and I are Info"),
                }.Select((type, i) => Item(type.Type, 25 /* type */, type.For, order: 100 + i)))
                .Concat((book?.Tables ?? []).Where(t => t.Name != name && !t.Decl.IsPivot).Select((t, i) => Item(t.Name, 7, "a row of this table", order: 200 + i)));
            // The units Soro knows without a line, a few of them last: the SI's with their prefixes, the litre, the words
            // of time. (Any other is said at the margin first, `unit 円`, and is then offered above.)
            var known = new[] { "kg", "m", "s", "ms", "L" }.Where(u => !units.Contains(u) && book?.FindTable(u) == null)
                .Select((u, i) => Item(u, 11, "a unit Soro knows (the SI's with their prefixes, the litre, s, ms, min, h, d). Another is said at the margin first: unit 円", order: 300 + i));
            return types.Concat(known).ToList();
        }

        // A text in Markdown: `about`, and under it, two spaces further in, the place for the text.
        object Text() => Item("about", 15 /* a block to fill in */, "a text in Markdown, indented under it: what the book, or the table, is about (shown over the tables, or over the table)", TextBlock(), place: '~', pattern: true);
        // (Begun as a page's is: a heading to write over (at the margin), an empty line as Markdown wants one after a
        // heading, and a line that quotes the book: under a table, a column of that table. The editor puts every line as
        // far in as the first, so the text is indented by two spaces only.)
        string TextBlock()
        {
            bool under = before.Length > 0 && char.IsWhiteSpace(before[0]);
            // (Not under a table: its name stands over its text in the preview already.)
            return "about\n" + (under ? "" : "  # ${1:Title}\n\n") + "  " + Quote(under ? table : null) + "$0";
        }
        // At the margin (a word begun there, or nothing yet): the words a block starts with. `page` comes whole: its name
        // to type, and under it the Markdown it is (a page is nothing else).
        // (Its text comes with a line that quotes the book, so that a reader sees a text can: the sum of the first column
        // of numbers the book has, else its first value, else a sum of two numbers. The formula is chosen, to write over.)
        string Quote(TableData? first = null)
        {
            foreach (var t in (book?.Tables ?? []).OrderBy(t => t != first).ThenBy(t => t.Decl.IsPivot))
                if (Lexer.IsName(t.Name) && t.Columns.FirstOrDefault(c => Lexer.IsName(c.Name) && Sample(t, c) is NumberValue { Percent: false }) is { } c)
                    return $"{c.Name}: {{{{ ${{2:sum({t.Name}.{c.Name})}} }}}}";
            return (book?.Decl.Values ?? []).FirstOrDefault() is { } v ? $"{v.Name}: {{{{ ${{2:{v.Name}}} }}}}" : "{{ ${2:1 + 2} }}";
        }
        // ---- what a word at the head of a line takes, where it is a word of the grammar (each as the parser reads it) ----
        {
            var said = before.TrimStart();
            bool under = before.Length > 0 && char.IsWhiteSpace(before[0]);
            List<object> Choose(params (string Word, string For)[] some) =>
                some.Select((w, i) => Item(w.Word, 14 /* keyword */, w.For, w.Word + " ", again: true, order: i)).ToList();
            object Fill(string label, string about, string insert) => Item(label, 15 /* a line to fill in */, about, insert, place: '~', pattern: true);
            // `mark `: under a table, by a condition or by a key; at the margin, rows of files, or a row (or the rows of a
            // condition) by a name.
            if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^mark\s+\p{L}*$"))
            {
                if (under) return kind is "table" or "pair" or "compare" ? Choose(("where", "the rows a condition keeps: mark where level = \"Error\""), ("at", "a row by its key: mark at \"design\"")) : null;
                var marks = Choose(("at", "rows of files: mark at \"Agent.log:120\", \"db.csv:3\""));
                marks.Add(Fill("name = …", "a row by a name (mark outage = largest(silences where …, length)), or the rows a condition keeps (mark drops = robot where …)", "${1:name} = $0"));
                return marks;
            }
            // `mask `: at the margin, secrets; under a table, secrets or its columns.
            if (System.Text.RegularExpressions.Regex.Match(said, @"^mask\s+(.*)$") is { Success: true } masking && masking.Groups[1].Value.Split(',')[^1].Trim().All(Lexer.IsNameChar))
            {
                var secrets = Item("secrets", 14, "what looks like a token or a password, in any cell", order: 0, place: ' ');
                if (kind == "book") return under ? new List<object> { secrets } : null;
                if (!under || kind is not ("table" or "pair" or "compare" or "pivot")) return null;
                var taken = masking.Groups[1].Value.Split(',').SkipLast(1).Select(n => n.Trim()).ToHashSet();
                var masked = taken.Contains("secrets") ? new List<object>() : new List<object> { secrets };
                masked.AddRange(Columns(table, taken));
                return masked;
            }
            // `zone `: under `book` (and a table of several sources); `written `: under a table that reads files.
            if (under && (System.Text.RegularExpressions.Regex.IsMatch(said, @"^zone\s+\S*$") && kind is "book" or "table" || System.Text.RegularExpressions.Regex.IsMatch(said, @"^written\s+\S*$") && kind == "table"))
                return new List<object> { Item("+09:00", 20, "the zone as a time writes it", order: 0), Item("Z", 20, "UTC", order: 1), Item("local", 20, "this machine's zone", order: 2) };
            // `weekend `: the days of the week (those not said yet), or none.
            if (under && kind == "book" && System.Text.RegularExpressions.Regex.Match(said, @"^weekend\s+(.*)$") is { Success: true } weekend && weekend.Groups[1].Value.Split(',')[^1].Trim().All(char.IsLetter))
            {
                var days = weekend.Groups[1].Value.Split(',').SkipLast(1).Select(d => d.Trim()).ToHashSet();
                var off = Workbook.Weekdays.Where(d => !days.Contains(d)).Select((d, i) => Item(d, 20, order: i)).ToList();
                if (days.Count == 0) off.Add(Item("none", 20, "no day of the week is off", order: 9));
                return off;
            }
            if (under && kind == "pair")
            {
                // `end 終了 = next`: none ends one, each lasts until the next begins; `gap 前 to 後 over usual`.
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^end\s+\p{L}*$"))
                    return new List<object> { Fill("name = …", "a row that ends one: end ended = CONDITION", "${1:name} = $0"), Fill("name = next", "no row ends one: each lasts until the next of its `by` begins, and that is its end", "${1:name} = next") };
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^run\s+\S+\s+\p{L}*$")) return Choose(("to", "the name of the last row of the run"));
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^run\s+\S+\s+to\s+\S+\s+\p{L}*$")) return Choose(("gap", "how long without a row ends a run: gap 10min, gap usual"));
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^run\s+\S+\s+to\s+\S+\s+gap\s+\p{L}*$")) return Choose(("usual", "where long against how often the rows are written: of what writes all the while; of failures, a length (gap 10min)"));
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^gap\s+\S+\s+\p{L}*$")) return Choose(("to", "the name of the row after the silence"));
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^gap\s+\S+\s+to\s+\S+\s+\p{L}*$")) return Choose(("over", "how long a silence is: over usual, over 10min"));
                if (System.Text.RegularExpressions.Regex.IsMatch(said, @"^gap\s+\S+\s+to\s+\S+\s+over\s+\p{L}*$")) return Choose(("usual", "twenty times the usual time between its rows, and a minute at least"));
            }
            if (under && kind == "fit" && System.Text.RegularExpressions.Regex.IsMatch(said, @"^through\s+\p{L}*$")) return Choose(("origin", "the line goes through 0, 0"));
            if (under && kind == "solve" && System.Text.RegularExpressions.Regex.IsMatch(said, @"^subject\s+\p{L}*$")) return Choose(("to", "the condition the values found are to meet"));
            // `rows NAME = FORMULA ` of a pivot (and `across`): its steps, `every`, where the formula is whole.
            if (under && kind == "pivot" && System.Text.RegularExpressions.Regex.Match(said, @"^(?:rows|across)\s.*[\p{L}_][\p{L}\p{N}_]*\s*=(?<formula>[^,]*\S)\s+\p{L}*$") is { Success: true } stepped
                && ExprParser.WordsAt(stepped.Groups["formula"].Value + " ", CallNames) is { NameStands: false })
                return Choose(("every", "its steps, each a row though no row is of it: every 5min, every 1000"));
        }

        // After `colors ` and `style ` (under `book` for the book, under a chart for that chart): the sets there are.
        var look = System.Text.RegularExpressions.Regex.Match(before, @"^\s*(colors|style)\s+\p{L}*$");
        if (look.Success && char.IsWhiteSpace(before[0]) && kind is "book" or "chart")
            return ChartLooks.Of(look.Groups[1].Value).Select((n, i) => Item(n, 20 /* an enum member */, ChartLookSays.GetValueOrDefault(n, ""), order: i)).ToList();
        // After `kind ` under a chart: the kinds of chart.
        if (kind == "chart" && System.Text.RegularExpressions.Regex.IsMatch(before, @"^\s+kind\s+\p{L}*$"))
            return (book?.Decl.Charts.FirstOrDefault(c => c.Name == name) is { } chart ? KindsOf(chart) : ChartDecl.Kinds).Select((k, i) => Item(k, 20 /* an enum member */, ChartKindSays.GetValueOrDefault(k, k), order: i)).ToList();
        if (before.Length == 0 || !char.IsWhiteSpace(before[0]))
        {
            string quote = before.All(Lexer.IsNameChar) ? Quote() : "";
            // `chart` comes as a chart worth drawing, each part of it chosen in turn to write over: of the pivot nearest
            // above the line (a chart is of few rows, and a pivot makes few), else of the table nearest above; its first
            // column of numbers, as bars, or as a line when the rows go along days or months.
            string? Drawn()
            {
                if (book == null) return null;
                bool Number(TableData t, Column c) => Lexer.IsName(c.Name) && !t.Keys.Contains(c) && Sample(t, c) is NumberValue;
                var of = book.Tables.Where(t => Lexer.IsName(t.Name) && t.Columns.Any(c => Number(t, c)))
                    .OrderByDescending(t => t.Decl.IsPivot).ThenByDescending(t => book.LineOf(t.Decl.At) <= at + 1).ThenByDescending(t => book.LineOf(t.Decl.At)).FirstOrDefault();
                if (of == null) return null;
                var value = of.Columns.FirstOrDefault(c => Number(of, c) && Sample(of, c) is NumberValue { Percent: false }) ?? of.Columns.First(c => Number(of, c));
                // Along the bottom: what the key says a row is; without a key, the first column that is no number (said
                // with `x` when it is not the one the chart would take by itself, the first).
                var along = of.Keys.FirstOrDefault() ?? of.Columns.FirstOrDefault(c => Lexer.IsName(c.Name) && Sample(of, c) is not (NumberValue or null));
                bool days = along != null && Sample(of, along) is DateValue or MonthValue or DateTimeValue;
                string x = of.Keys.Count == 0 && along != null && along != of.Columns.First(c => c != value) ? $"\n  x ${{4:{along.Name}}}" : "";      // (x stands over y, as it is read)
                return $"chart ${{1:name}} from ${{2:{of.Name}}}\n  kind {(days ? "line" : "bar")}{x}\n  y ${{3:{value.Name}}}$0";
            }
            string? drawn = before.All(Lexer.IsNameChar) ? Drawn() : null;
            return before.All(Lexer.IsNameChar)
                ? Words(TopWords).Select((item, i) => TopWords[i].Word == "page"
                    ? Item("page", 15 /* a block to fill in */, TopWords[i].For, "page ${1:name}\n  # ${1:name}\n\n  " + quote + "$0", order: i, pattern: true)
                    // (No table to draw yet: the word, and the kinds to choose from after its stroke.)
                    : TopWords[i].Word == "scenario" ? Item("scenario", 15, TopWords[i].For, "scenario ${1:name}\n  given ${2:value} = $0", order: i, pattern: true)
                    : TopWords[i].Word == "test" ? Item("test", 15, TopWords[i].For, "test ${1:name}\n  given ${2:value} = ${3:number}\n  expect ${4:value} = $0", order: i, pattern: true)
                    : TopWords[i].Word == "solve" ? Item("solve", 15, TopWords[i].For, "solve ${1:name}\n  vary ${2:value}\n  maximize ${3:formula}\n  subject to ${4:formula} <= ${5:limit}$0", order: i, pattern: true)
                    : TopWords[i].Word == "chart" ? drawn != null ? Item("chart", 15, TopWords[i].For, drawn, order: i, pattern: true) : Item("chart", 15, TopWords[i].For, "chart ${1:name} from ${2:table}\n  kind bar\n  y $0", order: i, pattern: true)
                    : item).Append(Text()).ToList()
                : null;
        }
        // Under a block, at the start of the line: the words of that kind of block.
        var typed = before.TrimStart();
        // (`left ` and `full `: `join` comes next.)
        if (kind == "table" && System.Text.RegularExpressions.Regex.IsMatch(typed, @"^(left|full)\s+\p{L}*$"))
            return new List<object> { Item("join", 14, "join TABLE on COLUMN", "join ", again: true) };
        if (typed.All(Lexer.IsNameChar))
            return (kind switch { "book" => Words(BookWords), "table" => Words(TableWords), "pivot" => Words(PivotWords), "pair" => Words(PairWords), "compare" => Words(CompareWords), "fit" => Words(FitWords), "view" => Words(ViewWords), "chart" => Words(ChartWords), "solve" => Words(SolveWords), "scenario" => Words(ScenarioWords), "test" => Words(TestWords), _ => (IEnumerable<object>)[] })
                .Concat(kind is "table" or "pivot" or "pair" or "compare" or "view" or "chart" ? [Text()] : []).ToList();

        // After `stripes `: the shades.
        if (kind is "table" or "view" or "pair" or "compare" && System.Text.RegularExpressions.Regex.IsMatch(typed, @"^stripes\s+\p{L}*$"))
            return TableDecl.Shades.Select((shade, i) => Item(shade, 16 /* color */, order: i)).ToList();

        // After a word that takes columns: the columns, without those the line has already.
        var takes = System.Text.RegularExpressions.Regex.Match(typed, @"^(\p{L}+)\s+(.*)$");
        if (!takes.Success || !TakeColumns.Contains(takes.Groups[1].Value)) return null;
        string word = takes.Groups[1].Value, rest = takes.Groups[2].Value;
        // After a column to sort by: `desc`, for the other way.
        if (word == "sort" && System.Text.RegularExpressions.Regex.IsMatch(rest.Split(',')[^1], @"^\s*[\p{L}_][\p{L}\p{N}_]*\s+\p{L}*$"))
            return new List<object> { Item("desc", 14, "from the largest down") };
        // `col` names one column, then says its type or its formula: the list is for the name only. The others take a list.
        if (word is "col" or "across" or "by" or "x" ? rest.Any(c => !Lexer.IsNameChar(c)) : rest.Split(',')[^1].Trim().Any(c => !Lexer.IsNameChar(c) && c != '*')) return null;
        var listed = rest.Split(',').SkipLast(1).Select(n => n.Trim().Split(' ')[0]).ToHashSet();
        // After `show` and `hide`: nor those another `show` or `hide` line of the block names (a block may have several,
        // and a column both shown and hidden is said twice over, once against itself).
        if (word is "show" or "hide")
            for (int other = head + 1; other < lines.Length && (lines[other].Length == 0 || char.IsWhiteSpace(lines[other][0]) || lines[other].StartsWith("//", StringComparison.Ordinal)); other++)
                if (other != at && System.Text.RegularExpressions.Regex.Match(lines[other], @"^\s+(?:show|hide)\s+(.*)$") is { Success: true } said)
                    listed.UnionWith(said.Groups[1].Value.Split("//")[0].Split(',').Select(n => n.Trim()).Where(n => n.Length > 0));
        var source = Source();
        // (Of a compare: the first of its two tables.)
        TableData? First() => table?.Decl.SourceTable is { } first ? book!.FindTable(first) : null;
        IEnumerable<object> Sums(TableData? of)
        {
            int i = 0;
            foreach (var c in of?.Sayable ?? [])
            {
                if (!Lexer.IsName(c.Name) || Sample(of, c) is not NumberValue { Percent: false, Plain: false } n) continue;
                // An empty cell is nothing to add: said in the formula, as zero of the column's unit.
                bool empty = Enumerable.Range(0, Math.Min(of!.RowCount, 5000)).Any(r => book!.GetCell(of, r, c) is EmptyValue);
                string inside = empty ? $"{c.Name} ?? 0{(n.Unit.IsNone || n.Unit.IsAny ? "" : n.Unit.ToString())}" : c.Name;
                yield return Item($"name = sum({inside})", 15, $"the sum of {c.Name}", $"${{1:name}} = sum({inside})", order: i++, place: '~', pattern: true);
            }
            yield return Item("name = count()", 15, "the number of rows", "${1:name} = count()", order: i, place: '~', pattern: true);
        }
        return ((kind, word) switch
        {
            // A column of a table that has no line of its own yet: `col` gives it a type. (A new one, with a formula, is typed.)
            // And a new one, calculated: its name is typed, then its formula.
            // (Of a table of several sources, what only some of them have: `版?`, empty in the others, DESIGN.md §11.122.)
            // (`hide` names the columns with no line of their own: one with a line is not shown by it, `hidden col`.)
            ("table" or "pivot" or "pair" or "compare", "hide") => Columns(table, listed, c => c.Decl is not { } own || table?.Decl.Cols.Contains(own) != true),
            ("table", "col") => Columns(table, table?.Decl.Cols.Select(c => c.Name) ?? [], c => c.Kind != ColumnKind.Computed)
                .Concat((table == null ? [] : book!.InSomeSources(table)).Select((c, i) => Item(c.Name + "?", 5 /* field */, $"a column of {c.Having}, empty in the other sources", order: 500 + i)))
                .Concat(rest.Length == 0 ? [Item("name = …", 15 /* a line to fill in */, "a new column, calculated for each row", "${1:name} = $0", place: '~', pattern: true)] : []),
            // (Its own calculated columns too: a table is sorted by what it calculates for each row.)
            ("table", "sort") => Columns(table, listed),
            // (What is added up is a number, or a length of time.)
            ("table", "total") => Columns(table, listed, c => Sample(table, c) is NumberValue or SpanValue),
            ("table", _) => Columns(table, listed),
            ("pivot", "rows" or "across") => Columns(source, listed),
            // (A pair: what joins its two rows and the column of their times are columns of its source; the rest, its own.)
            ("pair", "by" or "time") => Columns(source, listed),
            ("pair", "start" or "end") => rest.Contains('=') ? Columns(source, listed) : [],
            ("pair", _) => Columns(table, listed),
            // (A compare: what is left out is a column both its tables have; what is held against another, one of the first.)
            ("compare", "except") => Columns(First(), listed, c => table?.Decl.Joins is [{ } other] && book!.FindTable(other.Table)?.Find(c.Name) != null),
            ("compare", "same") => Columns(First(), listed),
            ("compare", "col") => rest.Length == 0 ? [Item("name = …", 15 /* a line to fill in */, "a new column, calculated for each row", "${1:name} = $0", place: '~', pattern: true)] : [],
            ("compare", _) => Columns(table, listed),
            // A pivot's column is a new name and a formula over the rows: the sums of the table's numbers, and the count, to start from.
            ("pivot", "col") => rest.Length == 0 ? Sums(source) : [],
            // (`total cell`: the cells where a row and a column meet are added up too.)
            ("pivot", "total") => (table?.Decl.Cell != null && !listed.Contains("cell") ? new[] { Item("cell", 14, "the cells where a row and a column meet", place: ' ') } : [])
                .Concat(Columns(table, listed, c => c.Kind != ColumnKind.Cell && !table!.Keys.Contains(c))),
            ("pivot", _) => Columns(table, listed),
            // (A bar and a line are as long as a number is.)
            ("chart", "y") => Columns(source, listed, c => Sample(source, c) is NumberValue),
            // (A fit: what it is made of is columns of its table, of numbers.)
            ("fit", "y" or "x") => Columns(source, listed, c => Sample(source, c) is NumberValue or SpanValue),
            ("fit", "by") => Columns(source, listed),
            ("view" or "chart", _) => Columns(source, listed),
            _ => [],
        }).ToList();
    }

    // Whether a line is in a text: under a line `about` (or `page NAME`), further in than it. The line being written is taken
    // as far in as the cursor stands (an empty line, two spaces under a text's first line, is of the text).
    static bool InText(string[] lines, int at)
    {
        if (at >= lines.Length) return false;
        var asWritten = (string[])lines.Clone();
        if (asWritten[at].Trim().Length == 0) asWritten[at] += "x";
        return BookParser.InText(asWritten)[at] && !BookParser.IsText(asWritten[at]);
    }

    /// <summary>Inside the brackets of what a formula calls: what it is given, the one being written marked.</summary>
    [JsonRpcMethod("textDocument/signatureHelp")]
    public async Task<object?> SignatureHelp(JsonElement p)
    {
        if (await Settled(p.GetProperty("textDocument").GetProperty("uri").GetString()!) is not { } doc) return null;
        var lines = doc.Text.Replace("\r\n", "\n").Split('\n');
        int at = p.GetProperty("position").GetProperty("line").GetInt32(), character = p.GetProperty("position").GetProperty("character").GetInt32();
        if (at >= lines.Length) return null;
        var before = BookParser.WholeBefore(lines, at, Math.Min(character, lines[at].Length));
        // (Not in a line of words: a note, the title of the book, a comment.)
        if (System.Text.RegularExpressions.Regex.IsMatch(before, @"^\s*(note|book)\s|^\s*//") || InText(lines, at)) return null;

        // The brackets open at the cursor, each with the name before it and the commas passed inside it.
        var open = new List<(string Name, int Commas)>();
        char quoted = '\0';
        for (int i = 0; i < before.Length; i++)
        {
            char c = before[i];
            if (Lexer.Step(ref quoted, c)) continue;
            else if (c == '(')
            {
                int start = i;
                while (start > 0 && Lexer.IsNameChar(before[start - 1])) start--;
                open.Add((before[start..i], 0));
            }
            else if (c == ')' && open.Count > 0) open.RemoveAt(open.Count - 1);
            else if (c == ',' && open.Count > 0) open[^1] = (open[^1].Name, open[^1].Commas + 1);
        }
        if (open.Count == 0) return null;
        var (name, commas) = open[^1];
        var called = Scalars.Concat(Aggregates).Concat(Places).FirstOrDefault(f => f.Name == name);
        if (called.Name == null) return null;
        // `sum(column): added up`: how it is written, then what it gives.
        int colon = called.For.IndexOf(':');
        string label = colon < 0 ? called.For : called.For[..colon];
        var given = label[(label.IndexOf('(') + 1)..label.IndexOf(')')].Split(", ", StringSplitOptions.RemoveEmptyEntries);
        return new
        {
            signatures = new[] { new { label, documentation = colon < 0 ? null : called.For[(colon + 1)..].Trim(), parameters = given.Select(g => new { label = g }).ToArray() } },
            activeSignature = 0,
            activeParameter = Math.Min(commas, Math.Max(given.Length - 1, 0)),
        };
    }

    /// <summary>On the line of a calculated column or a `value`: how its first row, or the value, came out.</summary>
    [JsonRpcMethod("textDocument/hover")]
    public async Task<object?> Hover(JsonElement p)
    {
        if (await Settled(p.GetProperty("textDocument").GetProperty("uri").GetString()!) is not { } doc || doc.Book is not { } book) return null;
        int line = p.GetProperty("position").GetProperty("line").GetInt32() + 1;

        string? text = null;
        // (On whichever line of a statement written over several: it said nothing on the lines it goes on over.)
        bool On(Statement at) => book.LineOf(at) is > 0 and var first && line >= first && line <= first + book.Tree.MoreLines(at);
        if (book.Decl.Values.FirstOrDefault(v => On(v.At)) is { } value) text = book.Explain(value.Name);
        // (On a fit's line, or a line under it: the line it found, with its errors.)
        else if (book.Decl.Fits.Where(f => book.LineOf(f.At) <= line).MaxBy(f => book.LineOf(f.At)) is { } fit && book.Fits.FirstOrDefault(f => f.Name == fit.Name) is { } found
            && (book.LineOf(fit.At) == line || Enumerable.Range(book.LineOf(fit.At), line - book.LineOf(fit.At) + 1).All(l => l == book.LineOf(fit.At) || doc.Text.Split('\n') is var all && l - 1 < all.Length && all[l - 1].StartsWith(' '))))
            text = book.FitSaid(found).TrimEnd();
        else
        {
            foreach (var t in book.Tables)
            {
                var column = t.Columns.FirstOrDefault(c => c.Decl is { Formula: not null } decl && On(decl.At));
                if (column == null) continue;
                text = t.RowCount == 0 ? $"'{t.Name}' has no rows yet." : book.ExplainCell(t, 0, column);
                break;
            }
        }
        return text == null ? null : new { contents = new { kind = "markdown", value = "```\n" + text + "\n```" } };
    }
}
