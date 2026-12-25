using System.Text;

namespace Soro.Tests;

/// <summary>A large log is read in pieces side by side: what is made of it is what one reader makes, to the byte.</summary>
public class PatternRowsTests
{
    const string Pattern = @"^(?<時刻>\d{2}:\d{2}:\d{2}(?:[.,]\d+)?)\s+(?<重さ>[A-Z]+)\s+(?<内容>.*)$";

    // A log with what a cut can fall among: lines before the first row, the lines of a stack trace under a row (some
    // long enough to be left out), empty lines, lines ended by a carriage return alone or with a line feed, and words
    // whose characters are several bytes.
    static string Log()
    {
        var text = new StringBuilder("started by hand\n   (no time on this line)\n\n");
        // (Lines before the first row across several pieces, and under one row across many: more than fill its cell.)
        for (int i = 0; i < 300; i++) text.Append(i % 9 == 0 ? "\n" : $"  前置き {i}\n");
        var rng = new Random(7);
        for (int i = 0; i < 3000; i++)
        {
            if (i == 1500) for (int t = 0; t < 4000; t++) text.Append(t % 13 == 0 ? "\n\n" : t == 2000 ? new string('y', 9000) + $" tail {t}\n" : t % 101 == 0 ? new string('x', 700) + "\n" : $"    body {t}\n");
            string end = (i % 7) switch { 0 => "\r\n", 3 => "\r", _ => "\n" };
            text.Append($"{10 + i / 3600 % 10:00}:{i / 60 % 60:00}:{i % 60:00}.{i % 1000:000} {(i % 5 == 0 ? "ERROR" : "INFO")} 要求 {i} を処理しました{end}");
            if (i % 11 == 0) for (int t = 0; t < rng.Next(1, 40); t++) text.Append($"   at Soro.Frame{t}.行{t}() in 場所{t}.cs:line {t}\n");
            if (i % 13 == 0) text.Append("\n\n");
            if (i % 17 == 0) text.Append("  RES BODY: " + new string('あ', rng.Next(10, 300)) + "\n");
        }
        return text.ToString();
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, @"^\d{2}:\d{2}:\d{2}")]
    public void A_log_read_in_pieces_is_made_into_the_CSV_one_reader_makes(bool mark, string? lines)
    {
        var dir = TestDirs.New();
        var whole = Path.Combine(dir, "whole.log");
        File.WriteAllText(whole, Log(), new UTF8Encoding(mark));
        var once = File.ReadAllBytes(PatternRows.Csv(whole, Pattern, lines, null, default, long.MaxValue / 4));
        // (Some hundreds of cuts: among the lines of traces, empty lines, and characters of several bytes.)
        foreach (long apart in new long[] { 1000, 7919, 65536 })
        {
            // (Another file of the same text: what is made of a file is kept for it.)
            var cut = Path.Combine(dir, $"cut{apart}.log");
            File.Copy(whole, cut);
            var pieces = File.ReadAllBytes(PatternRows.Csv(cut, Pattern, lines, null, default, apart));
            Assert.True(once.AsSpan().SequenceEqual(pieces), $"pieces of {apart} bytes made another CSV ({pieces.Length:#,0} bytes, not {once.Length:#,0})");
        }
    }

    // (A log of what a program sent held its binary bodies as the character that stands for bytes that do not read,
    // written in UTF-8: counted as bytes that do not read, they made 32 logs of 609 Shift_JIS.)
    [Fact]
    public void A_log_whose_bodies_are_the_character_for_bytes_that_do_not_read_is_read_as_UTF_8()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "sent.log");
        var text = new StringBuilder();
        for (int i = 0; i < 200; i++) text.Append($"10:00:{i % 60:00}.000 REQ ログ分析 {i}\n  REQ BODY PK��� {new string('�', 40)}\n");
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        Assert.Equal("10:00:00.000 REQ ログ分析 0", PatternRows.AllLines(path).First());
    }

    [Fact]
    public void The_lines_of_a_file_are_those_a_reader_of_lines_reads()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "a.log");
        var text = Log() + "last line without an end";
        File.WriteAllText(path, text, new UTF8Encoding(true));
        var expected = new List<string>();
        using (var reader = new StringReader(text)) while (reader.ReadLine() is { } line) expected.Add(line.TrimEnd());
        Assert.Equal(expected, PatternRows.AllLines(path));
        // A file that ends with a carriage return, and one that is nothing but a line feed.
        File.WriteAllText(path, "a\r\nb\r");
        Assert.Equal(["a", "b"], PatternRows.AllLines(path));
        File.WriteAllText(path, "\n");
        Assert.Equal([""], PatternRows.AllLines(path));
        File.WriteAllText(path, "");
        Assert.Empty(PatternRows.AllLines(path));
    }

    // (Times of a day given their day were read by one thread, as whether a day has passed is of the time before: each
    // piece now dates its own, and those that start after a midnight are read again from their day.)
    [Fact]
    public void A_log_over_midnights_read_in_pieces_is_dated_as_one_reader_dates_it()
    {
        var dir = TestDirs.New();
        var text = new StringBuilder("started by hand\n\n");
        for (int i = 0; i < 300; i++) text.Append($"  前置き {i}\n");
        for (int i = 0; i < 6000; i++)
        {
            // (From 22:00, 47 seconds apart: over four midnights, which a cut can fall at or next to.)
            var clock = TimeSpan.FromTicks((TimeSpan.FromHours(22) + TimeSpan.FromSeconds(i * 47L)).Ticks % TimeSpan.TicksPerDay);
            text.Append($"{clock:hh\\:mm\\:ss}.{i % 1000:000} {(i % 5 == 0 ? "ERROR" : "INFO")} 要求 {i}\n");
            if (i % 11 == 0) text.Append("   at Soro.Frame.行() in 場所.cs:line 1\n");
        }
        var whole = Path.Combine(dir, "whole.log");
        File.WriteAllText(whole, text.ToString(), new UTF8Encoding(false));
        var dated = new PatternRows.Dated(new DateOnly(2027, 1, 5), ["時刻"]);
        var once = File.ReadAllBytes(PatternRows.Csv(whole, Pattern, null, null, default, long.MaxValue / 4, dated: dated));
        var read = Encoding.UTF8.GetString(once);
        Assert.Contains("\n2027-01-05 22:00:00.000,ERROR,", read);
        Assert.Contains("\n2027-01-09 ", read);
        Assert.DoesNotContain("2027-01-10", read);
        foreach (long apart in new long[] { 1000, 4099, 65536 })
        {
            var cut = Path.Combine(dir, $"cut{apart}.log");
            File.Copy(whole, cut);
            var pieces = File.ReadAllBytes(PatternRows.Csv(cut, Pattern, null, null, default, apart, dated: dated));
            Assert.True(once.AsSpan().SequenceEqual(pieces), $"pieces of {apart} bytes dated another CSV ({pieces.Length:#,0} bytes, not {once.Length:#,0})");
        }
    }

    // ---- what goes on a row is cut (DESIGN.md §11.117) ----

    static string Body(Workbook wb, int row) => wb.Format(wb.GetCell(wb.FindTable("t")!, row, wb.FindTable("t")!.Find("内容")!));

    static Workbook Read(string log, string under = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "a.log"), log, new UTF8Encoding(false));
        return new Workbook($"table t from \"a.log\"\n  format \"{{時刻:time}} [{{重さ}}] {{内容}}\"\n  col 行 = line()\n{under}", dir);
    }

    // (A robot's log wrote the answer of a server as one line of JSON under its time: left out whole, `has` found nothing
    // of it, and said 0.)
    [Fact]
    public void A_line_too_long_for_a_row_is_cut_not_left_out_and_nothing_goes_on_after_it()
    {
        var wb = Read($"10:00:00 [INFO]\nGetResourceUrl Available {new string('x', 600)} far away\nshort\n\n10:00:01 [INFO]\n{new string('y', 400)}\n{new string('z', 400)}\n10:00:02 [INFO] whole\n  under\n10:00:03 [INFO]\n{new string('w', 700)}\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 1", wb.Query("count(t where 内容 has \"GetResourceUrl Available\")"));
        // As much as there is room for; after the cut, no line more, though it would have had room.
        Assert.StartsWith("GetResourceUrl Available xxx", Body(wb, 0));
        // (And a number of what was left out, after the mark: Rest.)
        Assert.Matches("x… cut at 500 characters, 1 more line left out" + Rest + "$", Body(wb, 0));
        Assert.Matches("z… cut at 500 characters" + Rest + "$", Body(wb, 1));
        Assert.Equal("whole\n  under", Body(wb, 2));
        Assert.Matches("^" + new string('w', 500) + "… cut at 500 characters" + Rest + "$", Body(wb, 3));
        // The rows after a cut keep their lines.
        Assert.Equal(["1", "5", "8", "10"], Enumerable.Range(0, 4).Select(r => wb.Format(wb.GetCell(wb.FindTable("t")!, r, wb.FindTable("t")!.Find("行")!))));
    }

    [Fact]
    public void What_was_cut_is_a_finding_and_is_said_by_a_question_that_looks_through_it()
    {
        var wb = Read($"10:00:00 [INFO] a\n10:00:01 [INFO]\nstart {new string('x', 600)} far away\n10:00:02 [INFO]\n{new string('y', 600)}\n",
            "table u from t\n  where 重さ = \"INFO\"\n  col 始まり = firstLine(内容)\ntable v from t, t as w\n  col 内容\n  col 重さ\n");
        // (That cells are cut is no finding any more: a cell says so itself, and what searches the column reads the row whole.)
        Assert.DoesNotContain(wb.Diagnostics, d => d.Code is "SR255" or "SR258");
        // The text stands in the file: the 0 is not the whole answer, and it says so. Of the table, of one made from it,
        // of a formula over the column.
        // (Said so before the answer, it was read past: now the row is read whole from its file, and the text is found.
        // DESIGN.md §11.134.) Of the table, of one made from it, of a formula over the column, of its first line.
        foreach (var asked in new[] { "count(t where 内容 has \"far away\")", "t where 内容 has \"far away\"", "t show count() where 内容 has \"far away\" by 重さ",
            "count(u where 内容 has \"far away\")", "t show match(内容, \"away\")", "count(v where v.内容 has \"far away\")", "count(u where 始まり has \"far away\")" })
            Assert.DoesNotContain("Not looked through", wb.Query(asked));
        Assert.Contains("=> 1", wb.Query("count(t where 内容 has \"far away\")"));
        Assert.Contains("=> 1", wb.Query("count(u where 始まり has \"far away\")"));
        // A text made of the cell as it is kept is of that much: said.
        Assert.StartsWith("(Not looked through: what stands past the 500 characters a row keeps of the lines under it, in 2 rows of t (t at \"a.log:2\" gives the first whole): the text searched is made of the cell as it is kept.", wb.Query("count(t where upper(内容) has \"FAR AWAY\")"));
        Assert.Contains("far away", wb.Query("t at \"a.log:2\""));
        // Not of a question that looks through another column, or through none; nor of a word in quotes.
        foreach (var asked in new[] { "count(t)", "count(t where 重さ has \"INFO\")", "t where 重さ = \"内容 has\"", "t show 時刻, 内容" })
            Assert.DoesNotContain("Not looked through", wb.Query(asked));
        // Nothing cut, nothing said.
        Assert.DoesNotContain(Read("10:00:00 [INFO] a\n  under\n").Diagnostics, d => d.Code == "SR255");
    }

    // (The first half of a JWT has no shape of one: cut there, `mask secrets` would show it.)
    [Fact]
    public void A_cut_that_falls_in_a_secret_is_made_before_it()
    {
        var jwt = "eyJhbGciOiJSUzI1NiJ9." + new string('A', 300) + "." + new string('B', 100);
        var wb = Read($"10:00:00 [INFO]\n{new string('x', 400)} token {jwt} after\n10:00:01 [INFO]\n{new string('x', 400)} \"password\": \"Bearer {jwt}\"\n10:00:02 [INFO]\n{jwt} {new string('x', 500)}\n", "  mask secrets\n");
        Assert.Matches("^" + new string('x', 400) + " token … cut at 500 characters" + Rest + "$", Body(wb, 0));
        Assert.DoesNotContain("eyJ", Body(wb, 1));
        // (A secret that is whole before the cut stays: it is known for one, and masked.)
        Assert.StartsWith(jwt, Body(wb, 2));
        Assert.StartsWith("‹secret› xxx", wb.Shown(wb.FindTable("t")!, 2, wb.FindTable("t")!.Find("内容")!));
        // Nor is half of a character left.
        var kanji = Read($"10:00:00 [INFO]\n{new string('x', 499)}𠮷𠮷\n");
        Assert.Matches("^" + new string('x', 499) + "… cut at 500 characters" + Rest + "$", Body(kanji, 0));
    }

    // What a mark ends with: the number that tells what the cell leaves out.
    const string Rest = ", rest [0-9a-f]{12}";

    // (Two rows whose lines begin alike and differ past what a row keeps held the very same text, mark and all: one
    // value of countDistinct, one key of a pivot, `=` each other, alike by `same`, with nothing said. The same exception
    // with other frames further in is so. The mark tells what was left out by a number, and the cells are the same
    // text when the rows are, not otherwise. DESIGN.md §11.466.)
    [Fact]
    public void Rows_that_differ_past_what_a_row_keeps_are_not_one_key_and_rows_that_are_the_same_are()
    {
        string Row(int second, string end) => $"10:00:{second:00} [INFO] failed\n{new string('a', 400)}\n{new string('b', 400)} {end}\n   at Frame.{end}()\n";
        var wb = Read(Row(0, "one") + Row(1, "two") + Row(2, "one") + "10:00:03 [INFO] short\n",
            "  col alike = count(t same 内容)\n  col asFirst = 内容 = first(t).内容\npivot p from t\n  rows 内容\n  col n = count()\nvalue different = countDistinct(t.内容)\n");
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var t = wb.FindTable("t")!;
        string Cell(int row, string column) => wb.Format(wb.GetCell(t, row, t.Find(column)!));
        Assert.Equal(Body(wb, 0), Body(wb, 2));
        Assert.NotEqual(Body(wb, 0), Body(wb, 1));
        Assert.Equal(Body(wb, 0)[..500], Body(wb, 1)[..500]);
        Assert.Matches("… cut at 500 characters, 1 more line left out" + Rest, Body(wb, 0));
        Assert.Equal(["2", "1", "2", "1"], Enumerable.Range(0, 4).Select(r => Cell(r, "alike")));
        Assert.Equal(["true", "false", "true", "false"], Enumerable.Range(0, 4).Select(r => Cell(r, "asFirst")));
        Assert.Equal(3, wb.FindTable("p")!.RowCount);
        Assert.Contains("=> 3", wb.Query("different"));
        // (And read whole all the same, by what searches the cell or reads it to its end.)
        Assert.Contains("=> 1", wb.Query("count(t where 内容 has \"Frame.two\")"));
        Assert.Contains("=> \"Frame.one()\"", wb.Query("right(first(t).内容, 11)"));
    }

    [Fact]
    public void A_group_the_pattern_finds_more_than_once_is_what_it_found_put_together()
    {
        var dir = TestDirs.New();
        var path = Path.Combine(dir, "letters.log");
        File.WriteAllText(path, "a,b,c,rest\nx,end\n", new UTF8Encoding(false));
        var rows = File.ReadAllLines(PatternRows.Csv(path, @"^(?:(?<字>\w),)+(?<残り>.*)$"));
        Assert.Equal(["字,残り", "abc,rest", "x,end"], rows);
    }
}
