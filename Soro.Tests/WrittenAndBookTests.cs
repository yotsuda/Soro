using Soro;
using Xunit;

namespace Soro.Tests;

/// <summary>
/// How the whole book is, said under `book`; and the clock a file's times are written by, `written` under its table,
/// apart from the clock the book tells by, `zone`. DESIGN.md §11.490.
/// </summary>
public class WrittenAndBookTests
{
    static string Dir(params (string Name, string Text)[] files)
    {
        var dir = TestDirs.New();
        foreach (var (name, text) in files) File.WriteAllText(Path.Combine(dir, name), text);
        return dir;
    }

    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => d.Message));

    static string Cell(Workbook wb, string table, int row, string column)
    {
        var t = wb.FindTable(table)!;
        return wb.Format(wb.GetCell(t, row, t.Find(column)!)).Trim();
    }

    const string Days = "table off\n  key day\n  col day : date\n  - 2027-01-01\n";

    [Fact]
    public void How_the_whole_book_is_stands_under_book()
    {
        var wb = new Workbook("book \"All of it\"\n  note \"what it is for\"\n  zone +09:00\n  times \"MM-dd HH:mm\"\n  spans \"d日h時間m分s秒\"\n  weekend Fri, Sat\n  holidays off\n  colors ocean\n  style soft\n  readonly\n  mask secrets\n\n" + Days, Dir());
        Assert.Equal("", Errors(wb));
        var said = wb.Decl;
        Assert.Equal(("All of it", "what it is for", "+09:00", "MM-dd HH:mm", "Fri, Sat", "off", "ocean", "soft"), (said.Title, said.Note, said.Zone, said.Times, said.Weekend, said.Holidays, said.Colors, said.Style));
        Assert.Equal(["日", "時間", "分", "秒"], said.Spans);
        Assert.True(said.ReadOnly && said.MaskSecrets);
        // (Without a title: `book` alone.)
        var bare = new Workbook("book\n  zone Z\n", Dir());
        Assert.Equal("", Errors(bare));
        Assert.Equal("Z", bare.Decl.Zone);
    }

    [Theory]
    [InlineData("zone +09:00")]
    [InlineData("times \"MM-dd\"")]
    [InlineData("spans \"d日h時間m分s秒\"")]
    [InlineData("weekend Fri, Sat")]
    [InlineData("holidays off")]
    [InlineData("colors ocean")]
    [InlineData("style soft")]
    [InlineData("readonly")]
    [InlineData("mask secrets")]
    public void At_the_margin_each_is_refused_with_where_it_stands(string line)
    {
        var wb = new Workbook(line + "\n" + Days, Dir());
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Contains($"stands under `book`, two spaces in:\nbook\n  {line}", said.Message);
    }

    [Fact]
    public void What_is_no_line_of_book_is_refused_under_it()
    {
        Assert.Contains("`book` is said once", Errors(new Workbook("book \"a\"\nbook \"b\"\n", Dir())));
        Assert.Contains("unknown keyword 'zones' under book (note, zone, times, spans, weekend, holidays, colors, style, readonly, mask)", Errors(new Workbook("book\n  zones Z\n", Dir())));
        Assert.Contains("`folder` is written at the margin", Errors(new Workbook("book\n  folder \"logs\"\n", Dir())));
        Assert.Contains("`zone` is said once for a book", Errors(new Workbook("book\n  zone Z\n  zone +09:00\n", Dir())));
        Assert.Contains("`written` stands under the table whose files are written by that clock", Errors(new Workbook("book\n  written Z\n", Dir())));
    }

    [Fact]
    public void A_book_used_says_how_a_book_is_under_its_own_book_and_keeps_its_title()
    {
        var dir = Dir(("common.soro", "book \"Common\"\n  note \"kept for every case\"\n  zone +09:00\n  mask secrets\nvalue a = 1\n"));
        var wb = new Workbook("book \"Case\"\nuse \"common.soro\"\n", dir);
        Assert.Equal("", Errors(wb));
        Assert.Equal(("Case", null, "+09:00", true), (wb.Decl.Title, wb.Decl.Note, wb.Decl.Zone, wb.Decl.MaskSecrets));
        // (A setting at the margin of the book used is refused there as here.)
        File.WriteAllText(Path.Combine(dir, "old.soro"), "zone +09:00\nvalue b = 2\n");
        Assert.Contains("stands under `book`", Errors(new Workbook("use \"old.soro\"\n", dir)));
    }

    const string Log = "table app from \"app.csv\"\n";

    [Fact]
    public void Written_is_the_clock_of_a_file_and_zone_the_clock_the_book_tells_by()
    {
        var dir = Dir(("app.csv", "time,what\n2027-01-01 10:00:00,boot\n"));
        // (A log of UTC, told by the clock of +09:00.)
        var moved = new Workbook("book\n  zone +09:00\n" + Log + "  written +00:00\n", dir);
        Assert.Equal("", Errors(moved));
        Assert.Equal("2027-01-01 19:00:00", Cell(moved, "app", 0, "time"));
        // (No `written`: of the clock the book tells by.)
        Assert.Equal("2027-01-01 10:00:00", Cell(new Workbook("book\n  zone +09:00\n" + Log, dir), "app", 0, "time"));
        // (No `zone`: told as written, and known to be of that clock.)
        var alone = new Workbook(Log + "  written +00:00\n", dir);
        Assert.Equal("", Errors(alone));
        Assert.Equal("2027-01-01 10:00:00", Cell(alone, "app", 0, "time"));
        Assert.Equal(["+00:00"], alone.FindTable("app")!.Find("time")!.Zones);
        Assert.Equal("", Errors(new Workbook(Log + "  written local\n", dir)));
    }

    [Fact]
    public void Written_and_zone_are_each_refused_where_the_other_stands()
    {
        var dir = Dir(("app.csv", "time,what\n2027-01-01 10:00:00,boot\n"));
        Assert.Contains("the clock a file's times are written by is `written +00:00` here; the clock the book tells every time by is `zone`, under `book`", Errors(new Workbook(Log + "  zone +00:00\n", dir)));
        Assert.Contains("the clock the book tells every time by is said under `book`: zone +09:00", Errors(new Workbook(Log + "table late from app\n  zone +09:00\n", dir)));
        Assert.Contains("it stands under the table that reads the file", Errors(new Workbook(Log + "table late from app\n  written +09:00\n", dir)));
        Assert.Contains("under the table that reads the file (each source its own)", Errors(new Workbook(Log + "table other from \"app.csv\"\ntable all from app, other\n  written +09:00\n", dir)));
        Assert.Contains("`written` is said once for a table", Errors(new Workbook(Log + "  written Z\n  written +09:00\n", dir)));
        Assert.Contains("written +00:00 (or written Z; written local for this machine's)", Errors(new Workbook(Log + "  written UTC+9\n", dir)));
        // (A table of several sources tells by its own clock where the book says none: `zone` stays there.)
        Assert.Equal("", Errors(new Workbook(Log + "table other from \"app.csv\"\ntable all from app, other\n  zone +09:00\n  col time\n", dir)));
    }

    [Fact]
    public void Written_beside_times_of_another_clock_asks_for_the_clock_to_tell_by()
    {
        // (A count from 1970 is of UTC, a time that writes its zone of that zone: with `written` for the others and no
        // `zone`, one table would be told by two clocks. It was the table's `zone` that told them all.)
        var dir = Dir(("app.csv", "time,ts,said\n2027-01-01 10:00:00,1797292800000,2026/12/15 09:00 +01:00\n"), ("mixed.csv", "time\n2027-01-01 10:00:00\n2027-01-01T10:00:00Z\n2027-01-01T10:00:00+09:00\n"));
        var counted = new Workbook(Log + "  written +09:00\n  col ts : datetime unixms\n", dir);
        Assert.Contains("'ts' counts from 1970-01-01 00:00 UTC, and 'app' says `written +09:00` for the times that write no zone", Errors(counted));
        Assert.Contains("Say it under `book`: zone +09:00", Errors(counted));
        var zoned = new Workbook(Log + "  written local\n  col said : datetime \"yyyy/MM/dd HH:mm zzz\"\n", dir);
        Assert.Contains("'said' is written with its zone, and 'app' says `written local`", Errors(zoned));
        var mixed = new Workbook("table m from \"mixed.csv\"\n  written +00:00\n", dir);
        Assert.Contains("'time' holds times that write their zone (+09:00), and 'm' says `written +00:00` for those that write none", Errors(mixed));
        // (With the clock said, each is moved to it.)
        var told = new Workbook("book\n  zone +09:00\ntable m from \"mixed.csv\"\n  written +00:00\n" + Log + "  written +09:00\n  col ts : datetime unixms\n  col said : datetime \"yyyy/MM/dd HH:mm zzz\"\n", dir);
        Assert.Equal("", Errors(told));
        Assert.Equal(["2027-01-01 19:00:00", "2027-01-01 19:00:00", "2027-01-01 10:00:00"], Enumerable.Range(0, 3).Select(r => Cell(told, "m", r, "time")));
        Assert.Equal(("2027-01-01 10:00:00", "2026-12-15 17:00:00"), (Cell(told, "app", 0, "time"), Cell(told, "app", 0, "said")));
        // (A file whose zones are all the clock `written` says: nothing to ask.)
        File.WriteAllText(Path.Combine(dir, "mixed.csv"), "time\n2027-01-01 10:00:00\n2027-01-01T10:00:00Z\n");
        Assert.Equal("", Errors(new Workbook("table m from \"mixed.csv\"\n  written +00:00\n", dir)));
    }
}
