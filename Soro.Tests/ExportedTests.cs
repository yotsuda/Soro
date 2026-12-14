namespace Soro.Tests;

/// <summary>
/// An export writes over a file there only when Soro wrote it as it is: one made otherwise, or changed since (in
/// Excel), is the reader's, and is asked about. And a write cut off leaves the file as it was.
/// </summary>
public class ExportedTests
{
    static Workbook Book(string dir)
    {
        File.WriteAllText(Path.Combine(dir, "book.soro"), "table t\n  col a\n  - 1\n");
        return Workbook.Load(Path.Combine(dir, "book.soro"));
    }

    [Fact]
    public void A_file_Soro_wrote_is_written_over_and_one_made_or_changed_otherwise_is_not_without_asking()
    {
        var dir = TestDirs.New();
        var target = Path.Combine(dir, "book.xlsx");
        Assert.True(Exported.MayWrite(target));                 // not there

        XlsxExport.Write(Book(dir), target);
        Assert.True(Exported.MayWrite(target));                 // as Soro wrote it

        File.AppendAllText(target, "edited in Excel");
        Assert.False(Exported.MayWrite(target));                // changed since

        var byHand = Path.Combine(dir, "hand.xlsx");
        File.WriteAllText(byHand, "made by hand");
        Assert.False(Exported.MayWrite(byHand));
        Assert.Contains("hand.xlsx is there already", Exported.NotOurs(byHand));
    }

    [Fact]
    public void A_write_that_fails_leaves_the_file_there_as_it_was_and_nothing_beside_it()
    {
        var dir = TestDirs.New();
        var target = Path.Combine(dir, "t.csv");
        File.WriteAllText(target, "before");
        Assert.Throws<InvalidOperationException>(() => Exported.Write(target, stream =>
        {
            stream.Write("half"u8);
            throw new InvalidOperationException("cut off");
        }));
        Assert.Equal("before", File.ReadAllText(target));
        Assert.Equal(["t.csv"], Directory.GetFiles(dir).Select(Path.GetFileName));
    }

    [Fact]
    public void Writes_of_one_file_at_once_do_not_mix_each_leaves_the_file_whole()
    {
        // (Each wrote beside the file under one name: two at once wrote into one file, and what took the file's place
        // was the one's start and the other's end.)
        var dir = TestDirs.New();
        var target = Path.Combine(dir, "t.csv");
        var texts = Enumerable.Range(0, 8).Select(i => new string((char)('a' + i), 200_000)).ToArray();
        Parallel.ForEach(texts, new ParallelOptions { MaxDegreeOfParallelism = 8 }, text =>
        {
            try { Exported.Write(target, stream => { foreach (var c in text.Chunk(1000)) { stream.Write(System.Text.Encoding.ASCII.GetBytes(c)); Thread.Yield(); } }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the place taken by another for longer than a second
        });
        Assert.Contains(File.ReadAllText(target), texts);
        Assert.Equal(["t.csv"], Directory.GetFiles(dir).Select(Path.GetFileName));
    }

    [Fact]
    public void A_CSV_file_guards_a_text_Excel_would_run_as_a_formula_only_when_asked()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "book.soro"), """
            table t
              col a
              col n
              - "=HYPERLINK(""http://x"")", -5
              - "@sum", 1
            """);
        var wb = Workbook.Load(Path.Combine(dir, "book.soro"));
        var plain = Path.Combine(dir, "plain.csv");
        var guarded = Path.Combine(dir, "guarded.csv");
        CsvExport.Write(wb, wb.FindTable("t")!, plain);
        CsvExport.Write(wb, wb.FindTable("t")!, guarded, guardFormulas: true);
        Assert.Equal("a,n\r\n\"=HYPERLINK(\"\"http://x\"\")\",-5\r\n@sum,1\r\n", File.ReadAllText(plain));
        Assert.Equal("a,n\r\n\"'=HYPERLINK(\"\"http://x\"\")\",-5\r\n'@sum,1\r\n", File.ReadAllText(guarded));     // -5 is a number: as it is
    }
}
