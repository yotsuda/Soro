using System.Text;
using System.Text.RegularExpressions;

namespace Soro.Tests;

/// <summary>
/// What the 144th reading found (Soro-Lab r144, DESIGN.md §11.531): the answer about C:\Windows\INF came after two and a
/// half minutes, nearly all of them the question of who holds its files open; it said "Not read (521)" and gave a table
/// that counts 525; its book counted the lines that begin with `!!!` and not those with `!`, which the pattern of the
/// same logs said of one of "3 kinds"; and a question that listed several rows gave the first of each cell's lines and
/// "(+8 lines)".
/// </summary>
public class OneHundredFortyFourthTimeTests
{
    static readonly UTF8Encoding Utf8 = new(false);

    [Fact]
    public void Who_holds_files_open_is_asked_for_so_long_and_no_longer()
    {
        var dir = TestDirs.New();
        var files = Enumerable.Range(0, 1200).Select(i => Path.Combine(dir, $"f{i:0000}.log")).ToArray();
        foreach (var f in files) File.WriteAllText(f, "x", Utf8);
        if (!HeldOpen.Told)
        {
            // (Not told there: no holder, and none left to ask of.)
            var none = HeldOpen.Within(files, TimeSpan.FromSeconds(30));
            Assert.Equal((0, 0), (none.Holders.Count, none.NotAsked));
            return;
        }
        // (Held by a program that is not this one: the shell, writing into the last of them.)
        var holder = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/d /c \"ping -n 40 127.0.0.1 > held.log\"") { WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            for (int i = 0; i < 100 && !File.Exists(Path.Combine(dir, "held.log")); i++) Thread.Sleep(50);
            // All of them within the time, by several askers: each file asked of once, the held one wherever it stands.
            var (holders, notAsked) = HeldOpen.Within([.. files, Path.Combine(dir, "held.log")], TimeSpan.FromSeconds(60));
            Assert.Equal(0, notAsked);
            Assert.Contains(holders, h => h.Pid == holder.Id);
            // No time: none asked of, and that is told, which is not "none holds them".
            var (unasked, left) = HeldOpen.Within([.. files, Path.Combine(dir, "held.log")], TimeSpan.Zero);
            Assert.Equal((0, files.Length + 1), (unasked.Count, left));
        }
        finally
        {
            try { holder.Kill(entireProcessTree: true); holder.WaitForExit(5000); } catch (InvalidOperationException) { }
            holder.Dispose();
        }
    }

    static void Bytes(string dir, string name)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, name))!);
        File.WriteAllBytes(Path.Combine(dir, name), [.. Enumerable.Range(0, 600).Select(i => (byte)(i % 7 == 0 ? 0 : i))]);
    }

    static void Text(string dir, string name)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, name))!);
        File.WriteAllText(Path.Combine(dir, name), string.Concat(Enumerable.Range(0, 30).Select(i => $"{i} name of counter {i}\n")), Utf8);
    }

    // What the folder's answer says is not read, how many, and the table it gives to count them, counted.
    static (int Said, string From, int Counted) NotRead(string dir)
    {
        string line = Assert.Single(Inspector.Describe(dir).Split('\n'), l => l.StartsWith("Not read (", StringComparison.Ordinal));
        int said = int.Parse(Regex.Match(line, @"^Not read \(([\d,]+)\)").Groups[1].Value.Replace(",", ""));
        string from = Regex.Match(line, @"`table unread from ([^`]*)`").Groups[1].Value;
        var wb = new Workbook($"table unread from {from}\n  each file\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        return (said, from, int.Parse(Regex.Match(wb.Query("count(unread)"), @"=> ([\d,]+)").Groups[1].Value.Replace(",", "")));
    }

    [Fact]
    public void The_table_that_counts_the_files_not_read_finds_them_and_no_other()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), string.Concat(Enumerable.Range(0, 5).Select(i => $"2026-09-11 09:{i:00}:00 INFO line {i}\n")), Utf8);
        foreach (var name in new[] { "a.PNF", "b.PNF", "c.PNF" }) Bytes(dir, name);
        // An ending that texts have too, which are in no table (their lines begin with no time): by the names of those
        // of bytes, which no text has.
        foreach (var sub in new[] { "0000", "0409" })
        {
            Bytes(dir, $"lib/{sub}/perfc.dat");
            Text(dir, $"lib/{sub}/perfh.dat");
        }
        var (said, from, counted) = NotRead(dir);
        Assert.Equal((5, "\"*.PNF\", \"**/perfc.dat\"", 5), (said, from, counted));
        Assert.Contains("How many they are is said in a page by a table of the files themselves, `table unread from", Inspector.Describe(dir));

        // One of a name that a text has in another folder: each by its path.
        Bytes(dir, "lib/0411/perfh.dat");
        (said, from, counted) = NotRead(dir);
        Assert.Equal((6, "\"*.PNF\", \"lib/0000/perfc.dat\", \"lib/0409/perfc.dat\", \"lib/0411/perfh.dat\"", 6), (said, from, counted));

        // Too many to name so: the table is of the others, and says of how many.
        foreach (var i in Enumerable.Range(0, 9)) { Bytes(dir, $"more/{i}/x.dat"); }
        Text(dir, "more/9/x.dat");
        (said, from, counted) = NotRead(dir);
        Assert.Equal((15, "\"*.PNF\"", 3), (said, from, counted));
        Assert.Contains("How many of them a page says by a table of the files themselves, which finds 3 of the 15 (the others are named by no pattern that finds them alone): `table unread from \"*.PNF\"`", Inspector.Describe(dir));
    }

    // A log of sections as setupapi writes them; `marked`: with lines that begin with `!!!` and with `!`.
    static string Sections(int from, bool marked) => string.Concat(Enumerable.Range(from, 6).Select(i =>
        $">>>  [Device Install - dev{i}]\n>>>  Section start 2026/09/11 10:{i:00}:34.937\n      cmd: installer.exe /s\n"
        + (marked ? $"!!!  dvs: Failed to find driver package {i}\n!    inf: No better matching drivers {i}\n!    inf: No devices were updated {i}\n" : "     inf: Opened INF\n")
        + $"<<<  Section end 2026/09/11 10:{i:00}:35.100\n<<<  [Exit status: {(marked ? "FAILURE(0x00000103)" : "SUCCESS")}]\n\n"));

    [Fact]
    public void Logs_of_sections_that_begin_and_end_alike_are_one_kind_to_a_pattern_too()
    {
        var dir = TestDirs.New();
        // (Two whose first lines hold no mark, the larger; one that holds both.)
        File.WriteAllText(Path.Combine(dir, "setup.dev.20260911.log"), Sections(0, false) + Sections(6, false), Utf8);
        File.WriteAllText(Path.Combine(dir, "setup.dev.20260912.log"), Sections(12, false) + Sections(18, false), Utf8);
        File.WriteAllText(Path.Combine(dir, "setup.dev.20260920.log"), Sections(24, true), Utf8);
        string ofPattern = Inspector.Describe(Path.Combine(dir, "setup.dev.*.log")).Replace("\r\n", "\n");
        Assert.Contains("They are read alike: one table reads them all, `table <name> from \"setup.dev.*.log\"`. What follows is of setup.dev.20260920.log", ofPattern);
        Assert.Contains("  col marks = matchCount(message, \"^!!!\")", ofPattern);
        Assert.Contains("  col weakMarks = matchCount(message, \"^!\\s\")", ofPattern);
        // And the book of their folder, which asks of them by that pattern, counts both.
        string ofFolder = Inspector.Describe(dir).Replace("\r\n", "\n");
        Assert.Contains("1 kind(s) a table reads", ofFolder);
        Assert.Contains("  col weakMarks = matchCount(message, \"^!\\s\")", ofFolder);
        Assert.Contains("  level \"^!!!\" Error, \"^!\\s\" Warn", ofFolder);
        // As written, it counts them.
        var wb = new Workbook("table t from \"setup.dev.*.log\"\n" + string.Join("\n", ofFolder.Split('\n').SkipWhile(l => !l.StartsWith("table ", StringComparison.Ordinal)).Skip(1).TakeWhile(l => l.StartsWith("  ", StringComparison.Ordinal))) + "\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains("=> 12", wb.Query("sum(t.weakMarks)"));
        Assert.Contains("=> 6", wb.Query("sum(t.marks)"));
    }

    [Fact]
    public void Cells_of_several_lines_are_given_whole_under_the_rows_of_a_list()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "setup.log"), Sections(0, true), Utf8);
        var wb = new Workbook("table t from \"setup.log\"\n  start \">>>  [{title}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  end \"<<<  [Exit status\"\n  sort time\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        // Few lines in all: each row's, under the list, by where the row is written.
        string few = wb.Query("t show title, hits = matchAll(message, \"^!.*\") top 2").Replace("\r\n", "\n");
        Assert.Contains("!!!  dvs: Failed to find driver package 0 (+2 lines)", few);
        Assert.Contains("  hits, whole, at setup.log:1:\n    !!!  dvs: Failed to find driver package 0\n    !    inf: No better matching drivers 0\n    !    inf: No devices were updated 0\n  hits, whole, at setup.log:", few);
        // One row: as before, without its place.
        Assert.Contains("  hits, whole:\n    !!!  dvs: Failed to find driver package 0\n", wb.Query("t show title, hits = matchAll(message, \"^!.*\") top 1").Replace("\r\n", "\n"));
        // More lines than are given: how they are had, once.
        File.WriteAllText(Path.Combine(dir, "long.log"), string.Concat(Enumerable.Range(0, 6).Select(i =>
            $">>>  [Device Install - dev{i}]\n>>>  Section start 2026/09/11 10:{i:00}:34.937\n" + string.Concat(Enumerable.Range(0, 12).Select(n => $"!    inf: warning {n} of {i}\n")) + "<<<  [Exit status: SUCCESS]\n\n")), Utf8);
        var longer = new Workbook("table t from \"long.log\"\n  start \">>>  [{title}]\"\n  find \">>>  Section start {time:datetime yyyy/MM/dd HH:mm:ss.fff}\"\n  end \"<<<  [Exit status\"\n  sort time\n", dir);
        string many = longer.Query("t show title, hits = matchAll(message, \"^!.*\")").Replace("\r\n", "\n");
        Assert.DoesNotContain("hits, whole", many);
        Assert.Single(Regex.Matches(many, Regex.Escape($"the lines are given whole under the rows where they are {TextReport.MostWholeLines} or fewer in all")));
        Assert.Contains("`top 1` for one whatever its lines", many);
        // (Three of them are 36 lines.)
        Assert.Contains("  hits, whole, at long.log:1:\n    !    inf: warning 0 of 0\n", longer.Query("t show title, hits = matchAll(message, \"^!.*\") top 3").Replace("\r\n", "\n"));
    }
}
