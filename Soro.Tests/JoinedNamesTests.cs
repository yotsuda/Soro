namespace Soro.Tests;

/// <summary>
/// A name a column reads that is a column a join brings, `prev(all.time by took)` of a table joined to 'all': what the
/// check of the names found is so while the join stands, and is found again when the join fails (random edits 495,
/// DESIGN.md §11.350).
/// </summary>
public class JoinedNamesTests
{
    [Fact]
    public void A_name_a_join_brought_is_looked_at_again_when_the_join_fails()
    {
        string dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "samples"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("samples");
        string logs = Path.Combine(dir, "samples", "tour", "logs");
        var work = TestDirs.New();
        foreach (var f in new[] { "app.log", "db.csv", "web.jsonl" }) File.Copy(Path.Combine(logs, f), Path.Combine(work, f));
        string path = Path.Combine(work, "book.soro");
        string original = File.ReadAllText(Path.Combine(logs, "incident.soro")).Replace("\r\n", "\n");
        string joined = original.TrimEnd('\n') + "\n\ntable t_1 from slow\n  join all on took = line\n  col f_2 = prev(all.time by took)\n";
        // (The sources by other names: 'all' has no `time` then, the join fails, and `all.time` is no column.)
        string broken = joined.Replace("table all from app as app, web.jsonl as web, db.csv as db", "table all from app as web, web.jsonl as app, db.csv as db");
        Assert.NotEqual(joined, broken);
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        foreach (var text in new[] { original, joined, broken, joined })
        {
            File.WriteAllText(path, text);
            Assert.Equal(Equivalence.Seen(new Workbook(text, work)), Seen(path));
        }
    }
}
