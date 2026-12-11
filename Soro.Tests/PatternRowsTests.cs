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
            if (i == 1500) for (int t = 0; t < 4000; t++) text.Append(t % 13 == 0 ? "\n\n" : t % 101 == 0 ? new string('x', 700) + "\n" : $"    body {t}\n");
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
