namespace Soro.Tests;

/// <summary>
/// What the 150th reading found (Soro-Lab r150, DESIGN.md §11.537): `col began = datetime(day + " " + hm, "yyyy-MM-dd
/// HHmm")` of the parts of a file's name, under `written +00:00` with a `zone` under `book`, stood nine hours before
/// the `modified` beside it, and nothing said so: the times a `filename` reads were moved, those `datetime()` made of
/// a text were not. A time `datetime()` makes of a text is read as a cell of a column typed `datetime` is.
/// </summary>
public class OneHundredFiftiethTimeTests
{
    const string Csv = "id,plain,zoned,utc,east,day,clock\n1,2026-10-14 03:55:00,2026-10-14 03:55:00+00:00,2026-10-14T03:55:00Z,2026-10-14 05:55:00+02:00,2026-10-14,03:55:00\n";
    const string Cols = """
          key id
          col plain : text
          col zoned : text
          col utc : text
          col east : text
          col clock : text
          col a = datetime(plain)
          col b = datetime(zoned)
          col c = datetime(utc)
          col d = datetime(day, clock)
          col e = datetime(plain, "yyyy-MM-dd HH:mm:ss")
          col f = datetime(east, "yyyy-MM-dd HH:mm:sszzz")
          col g = datetime(plain) + 1h

        """;

    static Workbook Calc(string head, string under, string more = "")
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "z.csv"), Csv);
        Directory.CreateDirectory(Path.Combine(dir, "logs"));
        File.WriteAllText(Path.Combine(dir, "logs", "App-2026-10-14.0355.100.1.log"), "hello\n");
        return new Workbook($"{head}table z from \"z.csv\"\n{under}{Cols}{more}", dir);
    }

    static string Row(Workbook wb, string table = "z") => wb.Query($"{table} show a, b, c, d, e, f, g");

    [Fact]
    public void A_time_made_of_a_text_is_of_the_clock_the_table_is_written_by()
    {
        // Every way `datetime()` reads a text: as the cells of a column typed `datetime` are read.
        var wb = Calc("book\n  zone +09:00\n\n", "  written +00:00\n", "table cells from \"z.csv\"\n  written +00:00\n  key id\n  col plain : datetime\n  col zoned : datetime\n  col utc : datetime\n  col east : datetime\n");
        Assert.Empty(wb.Diagnostics);
        string moved = "2026-10-14 12:55:00";
        Assert.Matches($@"^\s*{moved}\s+{moved}\s+{moved}\s+{moved}\s+{moved}\s+{moved}\s+2026-10-14 13:55:00\s", Row(wb).Split('\n').First(l => l.Contains("2026")));
        Assert.Matches($@"{moved}\s+{moved}\s+{moved}\s+{moved}", wb.Query("cells show plain, zoned, utc, east"));
        // And on the rows of a table made from it, and where an aggregate reads its rows.
        wb = Calc("book\n  zone +09:00\n\n", "  written +00:00\n", "table made from z\n  col h = datetime(plain)\n\nvalue first = min(datetime(z.plain))\n");
        Assert.Contains(moved, wb.Query("made show h"));
        Assert.Contains(moved, wb.Query("first"));
    }

    [Fact]
    public void A_time_made_of_the_parts_of_a_files_name_is_where_filename_reads_it()
    {
        var wb = Calc("book\n  zone +09:00\n\n", "", """
            table files from "logs/*.log"
              each file
              written +00:00
              find file "App-{day}.{hm}.{pid}.{seq}."
              col began = datetime(day + " " + hm, "yyyy-MM-dd HHmm")

            table named from "logs/*.log"
              each file
              written +00:00
              filename "App-{began:datetime yyyy-MM-dd.HHmm}.{pid}.{seq}.{ext}"

            """);
        Assert.Contains("2026-10-14 12:55:00", wb.Query("files show began"));
        Assert.Contains("2026-10-14 12:55:00", wb.Query("named show began"));
    }

    [Fact]
    public void With_no_written_a_text_of_no_zone_is_of_the_books_clock_and_one_with_its_zone_is_moved_to_it()
    {
        var wb = Calc("book\n  zone +09:00\n\n", "");
        string stays = "2026-10-14 03:55:00", moved = "2026-10-14 12:55:00";
        Assert.Matches($@"^\s*{stays}\s+{moved}\s+{moved}\s+{stays}\s+{stays}\s+{moved}\s+2026-10-14 04:55:00\s", Row(wb).Split('\n').First(l => l.Contains("2026")));
    }

    [Fact]
    public void With_no_zone_said_a_time_is_told_as_it_is_written_whatever_this_machines_clock()
    {
        // (`datetime(TEXT, "… zzz")` was told by the clock of the machine that calculated the book.)
        var wb = Calc("", "");
        string stays = "2026-10-14 03:55:00";
        Assert.Matches($@"^\s*{stays}\s+{stays}\s+{stays}\s+{stays}\s+{stays}\s+2026-10-14 05:55:00\s+2026-10-14 04:55:00\s", Row(wb).Split('\n').First(l => l.Contains("2026")));
    }

    [Fact]
    public void Written_and_no_zone_refuses_a_text_that_writes_another_zone()
    {
        // As of a column of cells (SR228, DESIGN.md §11.490): which of the two clocks the time is told by is not guessed.
        var wb = Calc("", "  written +00:00\n");
        string said = wb.Query("z show a, b, c, f");
        Assert.Matches(@"2026-10-14 03:55:00\s+2026-10-14 03:55:00\s+2026-10-14 03:55:00", said);
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR228" && d.Message.Contains("+02:00") && d.Message.Contains("Say it under `book`: zone +00:00"));
    }
}
