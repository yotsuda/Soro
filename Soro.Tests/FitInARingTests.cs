namespace Soro.Tests;

/// <summary>
/// A fit whose table is put in order by a column that reads the fit (`sort 残差 desc`, `col 残差 = 周期二乗 -
/// 直線.at(L)`): a ring, the table read while it is made (SR215), in the book opened anew and in the book made from the
/// one before alike. Random edits, number 590 (measure.soro): after a file the ring does not read was changed, the
/// book made from the one before made the fit of the table it kept, and said that fit had no rows (SR308).
/// </summary>
public class FitInARingTests
{
    static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }

    [Fact]
    public void A_fit_in_a_ring_with_its_table_is_said_alike_after_another_file_changes()
    {
        var work = TestDirs.New();
        foreach (var file in Directory.GetFiles(SamplePath("measure"))) File.Copy(file, Path.Combine(work, Path.GetFileName(file)));
        string path = Path.Combine(work, "measure.soro");
        string text = File.ReadAllText(path).Replace("\r\n", "\n")
            .Replace("  col 残差 = 周期二乗 - 直線.at(L)\n", "  col 残差 = 周期二乗 - 直線.at(L)\n  sort 残差 desc\n  where 二回目 = 20.13\n");
        File.WriteAllText(path, text);
        Assert.Equal(Equivalence.Seen(new Workbook(text, work)), Seen(path));
        string other = Path.Combine(work, "試料.csv");
        var lines = File.ReadAllLines(other).ToList();
        lines.RemoveAt(2);
        File.WriteAllLines(other, lines);
        Assert.Equal(Equivalence.Seen(new Workbook(text, work)), Seen(path));
    }

    static string SamplePath(string path)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir)!;
        return Path.Combine(dir, "samples", path);
    }
}
