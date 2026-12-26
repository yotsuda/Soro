using System.Text;
using System.Text.RegularExpressions;

namespace Soro.Tests;

/// <summary>What the 37th trial reported (Soro-Lab r37, DESIGN.md §11.165): times kept as numbers, weeks, and rows of JSON of many columns.</summary>
public class ThirtySeventhTimeTests
{
    static void NoErrors(Workbook wb) => Assert.True(wb.Diagnostics.All(d => d.Severity != Severity.Error), string.Join("\n", wb.Diagnostics.Select(d => $"{d.Code} line {d.Line}: {d.Message}")));
    static string[] Column(Workbook wb, string table, string column) => [.. Enumerable.Range(0, wb.FindTable(table)!.RowCount).Select(r => wb.Format(wb.GetCell(wb.FindTable(table)!, r, wb.FindTable(table)!.Find(column)!)).Trim())];
    static string Asked(Workbook wb, string book, string question) => (Workbook.Unreadable(question) ?? Workbook.UnknownNames(book, question) ?? wb.Query(question)).Replace("\r\n", "\n").TrimEnd();

    // 1,700,000,000 seconds since 1970 is 2023-11-14 22:13:20 UTC, a Tuesday; in +09:00 the Wednesday after.
    const long Moment = 1_700_000_000_000;
    const long Day = 86_400_000;

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "history.jsonl"),
            $"{{\"display\":\"open a.lys\",\"timestamp\":{Moment},\"seconds\":{Moment / 1000}}}\n" +
            $"{{\"display\":\"go on\",\"timestamp\":{Moment + 1000},\"seconds\":{Moment / 1000 + 1}}}\n" +
            $"{{\"display\":\"a deck, x.kwr\",\"timestamp\":{Moment + 14 * Day},\"seconds\":{Moment / 1000 + 14 * 86400}}}\n", new UTF8Encoding(false));
        return dir;
    }

    [Fact]
    public void A_column_of_numbers_counted_from_1970_is_read_as_the_times_they_are()
    {
        // (`col 時刻 = 1970-01-01 09:00:00 + timestamp * 1ms`: the nine hours of one machine, written into the book.)
        string book = "book\n  zone +09:00\ntable h from \"history.jsonl\"\n  col timestamp : datetime unixms\n  col seconds : datetime unix\n  col 日 = timestamp.date\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        Assert.Equal(["2023-11-15 07:13:20", "2023-11-15 07:13:21", "2023-11-29 07:13:20"], Column(wb, "h", "timestamp"));
        Assert.Equal(Column(wb, "h", "timestamp"), Column(wb, "h", "seconds"));
        Assert.Equal(["2023-11-15", "2023-11-15", "2023-11-29"], Column(wb, "h", "日"));
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code == "SR269");
        Assert.Equal("14d 00:00:00", wb.Embed("{{ text(max(h.timestamp) - min(h.timestamp)) }}").Trim());

        // No zone said: by the clock of UTC, and said so.
        var utc = new Workbook(book.Replace("book\n  zone +09:00\n", ""), Dir());
        NoErrors(utc);
        Assert.Equal("2023-11-14 22:13:20", Column(utc, "h", "timestamp")[0]);
        Assert.Contains(utc.Diagnostics, d => d.Code == "SR269" && d.Severity == Severity.Info && d.Message.Contains("`zone +09:00`"));

        // The book's zone is the clock of the whole book, whatever a table says under it (it was the table's first: two
        // tables of one book were then told by two clocks. DESIGN.md §11.178). A table's own, when the book says none.
        // (`written` under the table is of its times that say no zone: a count from 1970 is told by the book's clock.
        // With `written` and no clock of the book, which they are told by is not said: refused. DESIGN.md §11.490.)
        var own = new Workbook(book.Replace("  col timestamp", "  written -05:00\n  col timestamp"), Dir());
        Assert.Equal("2023-11-15 07:13:20", Column(own, "h", "timestamp")[0]);
        var alone = new Workbook(book.Replace("book\n  zone +09:00\n", "").Replace("  col timestamp", "  written -05:00\n  col timestamp"), Dir());
        Assert.Contains(alone.Diagnostics, d => d.Code == "SR228" && d.Severity == Severity.Error && d.Message.Contains("Say it under `book`: zone -05:00"));
    }

    [Fact]
    public void A_count_read_by_the_wrong_unit_is_told_with_the_right_one()
    {
        var ms = new Workbook("table h from \"history.jsonl\"\n  col timestamp : datetime unix\n  col seconds : datetime unixms\n", Dir());
        var h = ms.FindTable("h")!;
        var asSeconds = Assert.IsType<ErrorValue>(ms.GetCell(h, 0, h.Find("timestamp")!));
        Assert.Contains("a count of milliseconds, which is `unixms` (2023-11-14 so)", asSeconds.Message);
        var asMillis = Assert.IsType<ErrorValue>(ms.GetCell(h, 0, h.Find("seconds")!));
        Assert.Contains("a count of seconds, which is `unix` (2023-11-14 so)", asMillis.Message);

        // What is no way a time is written, and the word alone.
        Assert.Contains(new Workbook("table h from \"history.jsonl\"\n  col timestamp : datetime epoch\n", Dir()).Diagnostics, d => d.Code == "SR218" && d.Message.Contains("`datetime unix` (seconds), `datetime unixms` (milliseconds) or `datetime unixus` (microseconds)"));
        Assert.Contains(new Workbook("table h from \"history.jsonl\"\n  col timestamp : unixms\n", Dir()).Diagnostics, d => d.Code == "SR218" && d.Message.Contains("col timestamp : datetime unixms"));
    }

    [Fact]
    public void A_number_is_made_a_time_in_a_formula()
    {
        string book = "book\n  zone +09:00\ntable h from \"history.jsonl\"\n  col at = datetime(timestamp, \"unixms\")\n  col s = datetime(seconds, \"unix\")\n  col d = date(timestamp, \"unixms\")\n  col t = datetime(text(seconds), \"unix\")\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        Assert.Equal(["2023-11-15 07:13:20", "2023-11-15 07:13:21", "2023-11-29 07:13:20"], Column(wb, "h", "at"));
        Assert.Equal(Column(wb, "h", "at"), Column(wb, "h", "s"));
        Assert.Equal(Column(wb, "h", "at"), Column(wb, "h", "t"));
        Assert.Equal("2023-11-15", Column(wb, "h", "d")[0]);
        Assert.Contains("needs a number", wb.Embed("{{ datetime(\"soon\", \"unix\") }}"));
    }

    [Fact]
    public void A_file_of_such_numbers_is_said_to_hold_times()
    {
        var said = Inspector.Describe(Path.Combine(Dir(), "history.jsonl")).Replace("\r\n", "\n");
        Assert.Contains("they look like times counted from 1970-01-01 00:00 UTC, in milliseconds (Unix time): 2023-11-14 22:13:20 to 2023-11-28 22:13:20 UTC. `col timestamp : datetime unixms` reads them as times", said);
        Assert.Contains("\n  col timestamp : datetime unixms\n", said);
        Assert.Contains("\n  col seconds : datetime unix\n", said);
        Assert.Contains("`zone local` under `book`", said);
        Assert.DoesNotContain("col timestamp : <unit", said);
    }

    [Fact]
    public void The_week_of_a_day_is_its_Monday_and_weeks_run_without_a_gap()
    {
        // (`時刻.date - ((時刻.date - 2026-09-14).days - 7 * round(…)) * 1d`, with a Monday typed by hand.)
        string book = "book\n  zone +09:00\ntable h from \"history.jsonl\"\n  col timestamp : datetime unixms\n  col 週 = timestamp.week\n\npivot 週別 from h\n  rows 週 every week\n  col 入力 = count()\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        Assert.Equal(["2023-11-13", "2023-11-13", "2023-11-27"], Column(wb, "h", "週"));
        Assert.Equal(["2023-11-13", "2023-11-20", "2023-11-27"], Column(wb, "週別", "週"));
        Assert.Equal(["2", "0", "1"], Column(wb, "週別", "入力"));
        // Of a Monday, itself; of a Sunday, the Monday six days before; across the end of a year.
        Assert.Equal("2023-11-13, 2023-11-13, 2024-12-30", wb.Embed("{{ (2023-11-13).week }}, {{ (2023-11-19).week }}, {{ (2025-01-01).week }}").Trim());
        Assert.Contains("2023-11-27", Asked(wb, book, "h show n = count() by w = timestamp.week"));

        // Days that begin no week are not run a week after another.
        var days = new Workbook(book.Replace("rows 週 every week", "rows 日 = timestamp.date every week"), Dir());
        Assert.Contains(days.Diagnostics, d => d.Code == "SR241" && d.Message.Contains("`rows week = time.week every week`"));
    }

    [Fact]
    public void A_name_by_the_words_a_text_holds_from_a_table_of_words()
    {
        // (As the guide writes it: nine conditions were one `if` of a line, where a table of words did it already.)
        string book = "table 話題表\n  col 語 : text\n  col 話題 : text\n  - .lys, Lily#\n  - deck, Kakiwari\n  - .kwr, Slides\n\n"
            + "table h from \"history.jsonl\"\n  col 話題 = first(話題表 where this.display has 語).話題 ?? \"other\"\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        // The first row that fits says the name: `a deck, x.kwr` holds two of the words.
        Assert.Equal(["Lily#", "other", "Kakiwari"], Column(wb, "h", "話題"));
    }

    [Fact]
    public void The_rows_that_hold_a_secret_are_found_by_what_they_are()
    {
        // (`mark 秘密の行 = 履歴["history.jsonl:2144"]`: the place a finding named, typed, which moves as the file is written on.)
        var dir = Dir();
        File.AppendAllText(Path.Combine(dir, "history.jsonl"), $"{{\"display\":\"use eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcdefghijk\",\"timestamp\":{Moment + Day},\"seconds\":1}}\n");
        string book = "book\n  mask secrets\ntable h from \"history.jsonl\"\n  col 秘密 = secret(display)\nmark 秘密の行 = first(h where secret(display) is not empty)\n";
        var wb = new Workbook(book, dir);
        NoErrors(wb);
        Assert.Equal(["", "", "", "a JWT"], Column(wb, "h", "秘密"));
        Assert.Equal("1 at history.jsonl:4", wb.Embed("{{ count(h where secret(display) is not empty) }} at {{ 秘密の行.at }}").Trim());
        // (The book reads which rows they are: told as an information, DESIGN.md §11.298.)
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR227" && d.Severity == Severity.Info && d.Message.Contains("the book reads which rows they are"));
    }

    [Fact]
    public void A_column_grouped_by_that_is_empty_on_every_row_asked_of_is_said()
    {
        string book = "table h from \"history.jsonl\"\n  col 機器 = match(display, \"device (\\w+)\")\n  col 拡張子 = match(display, \"\\.(\\w+)\")\n";
        var wb = new Workbook(book, Dir());
        NoErrors(wb);
        var said = Asked(wb, book, "h show n = count() by seconds, 機器");
        Assert.Contains("(`機器` is empty on every row asked of here: it tells none of them apart. It is `match(display, \"device (\\w+)\")`, which finds nothing on these rows", said);
        Assert.DoesNotContain("is empty on every row", Asked(wb, book, "h show n = count() by 拡張子"));
    }

    [Fact]
    public void Columns_of_one_name_but_for_a_number_are_said_as_one()
    {
        // (The items of a list few rows hold: seventy columns, seventy descriptions, each with what was pasted as its example.)
        var dir = TestDirs.New();
        var rows = new StringBuilder();
        for (int i = 0; i < 40; i++)
            rows.Append($"{{\"display\":\"prompt {i}\",\"n\":{i}" + (i == 7 ? ",\"pasted\":{" + string.Join(",", Enumerable.Range(1, 5).Select(k => $"\"{k}\":{{\"id\":{k},\"type\":\"text\",\"content\":\"{new string('x', 200)}\\nmore\"}}")) + "}" : "") + "}\n");
        File.WriteAllText(Path.Combine(dir, "h.jsonl"), rows.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(Path.Combine(dir, "h.jsonl")).Replace("\r\n", "\n");
        Assert.Contains("pasted__*_{id, type, content} (15 columns): one name but for a number, and nearly all empty: 1 of 40 rows fill any of them", said);
        Assert.Contains("  pasted__1_content: text, 1 filled, like: " + new string('x', 80) + "…\n", said);
        Assert.DoesNotContain("pasted__2_id", said);
        Assert.Contains("\n  hide pasted__*\n", said);
        // The book of it says them as one too, each time it is written.
        var wb = new Workbook("table h from \"h.jsonl\"\n  hide pasted__*\n", dir);
        NoErrors(wb);
        Assert.Contains("not shown: pasted__*_{id, type, content} (15 columns)", TextReport.Render(wb, 3));
        Assert.Equal(["a", "q*_score (4 columns)", "b2"], TextReport.Folded(["a", "q1_score", "q2_score", "q3_score", "b2", "q10_score"]));
    }

    [Fact]
    public void The_start_of_a_log_of_sections_says_how_grave_each_is_and_two_paths_as_one_are_told()
    {
        var dir = TestDirs.New();
        var log = new StringBuilder("[Device Install Log]\n\n");
        for (int i = 0; i < 6; i++)
            log.Append($">>>  [Install {i}]\n>>>  Section start 2026/11/17 02:29:{i:00}.140\n     dvs: done\n!    inf: Odd: {i}\n!!!  inf: Refused: no\n<<<  Section end 2026/11/17 02:30:{i:00}.140\n<<<  [Exit status: SUCCESS]\n\n");
        File.WriteAllText(Path.Combine(dir, "setupapi.dev.log"), log.ToString(), new UTF8Encoding(false));
        var said = Inspector.Describe(Path.Combine(dir, "setupapi.dev.log")).Replace("\r\n", "\n");
        Assert.Contains("\n  level \"^!!!\" Error, \"^!\\s\" Warn   // level", said);
        var wb = new Workbook("table s from \"setupapi.dev.log\"\n" + string.Join("\n", said.Split('\n').SkipWhile(l => !l.StartsWith("table <name>")).Skip(1).TakeWhile(l => l.StartsWith("  "))) + "\n", dir);
        NoErrors(wb);
        Assert.Equal("Error", Column(wb, "s", "level")[0]);

        string two = @"C:\Windows\INFC:\Users\me\history.jsonl";
        Assert.Equal($@"No file at {two}. It names a drive twice: two paths written as one? Ask of each: C:\Windows\INF and C:\Users\me\history.jsonl", Inspector.Describe(two));
    }

    [Fact]
    public void What_is_left_of_a_number_divided_by_another()
    {
        var wb = new Workbook("value a = mod(17, 5)\nvalue b = mod(-1, 7)\nvalue c = mod(7.5, 2)\nvalue d = mod(6, 3)\n", TestDirs.New());
        NoErrors(wb);
        Assert.Equal("2, 6, 1.5, 0", wb.Embed("{{ a }}, {{ b }}, {{ c }}, {{ d }}").Trim());
        Assert.Contains("which is 0", wb.Embed("{{ mod(1, 0) }}"));
    }
}
