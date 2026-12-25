using System.Text;

namespace Soro.Tests;

/// <summary>
/// The same words mean the same wherever they stand (DESIGN.md §11.406): each condition, each key and each order below is
/// written in every place that takes one, and must come to the same there. The rows of T are told apart by 桁, a power
/// of two each, so that a sum of them says which rows it is of. A new place, or a new word, goes in the lists here.
/// </summary>
public class OneMeaningTests
{
    const string Book = """
        zone local

        value 境 = 3
        mark 札 = first(T where 種 = "再")

        table 部表 from "部.csv"
          key 元

        table T from "t.csv"
          col 時刻 : datetime
          col 重さ : text
          col 元 : 部表
          col 倍 = 値 * 2
          col 次値 = next(値)
          col 累 = cumsum(桁)
          col 平均 = avg(値 same 元)
          col 後 = first(T where 種 = "成" after this.時刻 same 元)
          col 符 = if(種 = "失", "0x00000000", 種 = "成", "0x80070005", "0")
          subset 失 where 種 = "失"

        pair 組 from T
          start 始 = 種 = "失"
          end 終 = 種 = "成"
          by 元

        pair 回 from T
          run 初 to 末 gap 1h
          by 元

        pivot 元別 from T
          rows 元
          col n = count()
          col 最後 = max(時刻)
          col 終行 = last(T same 元)

        """;

    static string Folder()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "部.csv"), "元,部,限\nA,西,2\nB,東,4\nC,西,9\n");
        File.WriteAllText(Path.Combine(dir, "t.csv"), "番,桁,全,時刻,元,種,値,空,重さ,旗,a.b\n"
            + "1,1,x,2026-01-01 10:00:00,A,失,1,,Info,true,5\n"
            + "2,2,x,2026-01-01 10:00:01,B,失,5,7,Error,false,6\n"
            + "3,4,x,2026-01-01 10:00:01,B,失,2,,Warn,true,5\n"
            + "4,8,x,2026-01-01 23:59:59,B,成,3,1,Info,true,6\n"
            + "5,16,x,2026-01-02 00:00:00,A,成,4,,Fatal,false,7\n"
            + "6,32,x,2026-01-04 10:00:09,A,再,5,2,Warn,false,5\n"
            + "7,64,x,2026-02-01 10:00:09,A,失,9,2,Debug,true,5\n"
            + "8,128,x,2026-02-02 10:00:09,B,再,2,3,Error,true,8\n");
        // (What T is held against, where a book compares: row 3 of another 値, row 5 not there, a row 9 of its own.)
        File.WriteAllText(Path.Combine(dir, "u.csv"), "番,桁,全,時刻,元,種,値,空,重さ,旗,a.b\n"
            + "1,1,x,2026-01-01 10:00:00,A,失,1,,Info,true,5\n"
            + "2,2,x,2026-01-01 10:00:01,B,失,5,7,Error,false,6\n"
            + "3,4,x,2026-01-01 10:00:01,B,失,7,,Warn,true,5\n"
            + "4,8,x,2026-01-01 23:59:59,B,成,3,1,Info,true,6\n"
            + "6,32,x,2026-01-04 10:00:09,A,再,5,2,Warn,false,5\n"
            + "7,64,x,2026-02-01 10:00:09,A,失,9,2,Debug,true,5\n"
            + "8,128,x,2026-02-02 10:00:09,B,再,2,3,Error,true,8\n"
            + "9,256,x,2026-02-03 10:00:09,A,成,1,,Info,true,5\n");
        // (A book another uses: what it says is given where it is used, as a book open in an editor is.)
        File.WriteAllText(Path.Combine(dir, "借.soro"), "// written by the test that uses it\n");
        return dir;
    }

    static readonly string dir = Folder();

    static readonly string[] Conditions = [
        "値 > 3", "値 > 境", "値 >= 札.値", "値 = 5", "値 != 5", "値 in (1, 5)", "値 not in (1, 5)", "値 is empty", "空 is not empty", "旗", "not 旗", "旗 = false",
        "倍 > 6", "次値 > 3", "累 < 20", "平均 > 3", "失", "not 失", "失 and 値 > 1", "T.値 > 3", "T.失",
        "種 = \"失\"", "種 has \"失\"", "種 in (\"失\", \"再\")", "種 not has any (\"失\", \"再\")", "重さ >= \"Warn\"", "重さ in (\"Warn\", \"Error\")",
        "元 = \"A\"", "元.部 = \"西\"", "値 > 元.限", "部表[元].限 > 2", "元別[元].n > 4", "元.元 = \"A\"",
        "時刻.date = 2026-01-01", "時刻 < 2026-01-02", "時刻.hour = 10", "時刻.weekday = \"Mon\"", "時刻.yearMonth = 2026-02", "時刻 > 札.時刻", "floor(時刻, 1h) = 2026-01-01T10:00",
        "後 is empty", "後.値 > 3", "後.時刻 - 時刻 > 1h", "a.b = 5", "T.a.b = 5",
        "値 > avg(T.値)", "値 = max(T.値)", "値 > avg(値)", "値 > avg(値 same 元)", "値 = max(値 same 元)", "count(T where 種 = \"再\") > 1", "値 > count(T where 種 = \"再\")",
        "any(T where 種 = \"成\" after this.時刻 same 元)", "any(T where 種 = \"成\" and 元 = this.元 and 時刻 > this.時刻)", 
        "prev(値) > 2", "prev(T.値) > 2", "next(種 by 元) = \"成\"", "changed(元)", "changed(種 by 元)", "runs(時刻 gap 1h) = 1", "rank(sort 値) <= 3", "cumsum(値) > 10",
        "after 札", "before 札", "at 札", "around 札 within 3d", "after 2026-01-02", "after 札.時刻", "種 = \"失\" after 札", "during 2026-01-01 to 2026-01-02", "during first(組)", "after last(失)", "at \"t.csv:4\"", "at = \"t.csv:4\"", "after \"t.csv:4\"",
        "any(組 at this.時刻)", "時刻 = max(T.時刻 where 種 = \"失\")", "時刻 > max(失.時刻)", "時刻 = max(時刻)", "時刻 = max(時刻 same 元)", "値 = 元別[元].n", "部表[\"A\"].限 < 値", "only(T.全) = \"x\"", "全 = only(全)",
        "if(旗, 値 > 2, false)", "true", "値 > 1 or 値 is empty", "符 = 0", "符 != 0", "0 < 符", "符 in (0, 0x80070005)", "符 = 0x0",
        "this.値 > 3", "this.this = 札", "len(種) = 1", "値 / 0 > 1", "値 = 9 ", "prev(旗 by 元)", "not prev(旗 by 元)", "値 > 1 and prev(旗 by 元)", "prev(旗 by 元) or 値 > 3", "any(T where 種 = \"成\" after this same 元)", "after 札 same 元", "種 = \"失\" or before 札 same 元", "around 札 within 3d same 元", "around 札 within 2 rows", "after 札 within 1 rows", "before 札 within 2 rows same 元", "around 失 within 1 rows", "around (T where 種 = \"再\") within 1 rows same 元", "around 札 before 1 rows after 2 rows or 番 = 1", "after \"t.csv:4\" within 2 rows", "any(T where 種 = \"成\" after this within 2 rows)", "any(T after this within 1 rows same 元)", "count(T same 元, 種) > 1", "T.nonesuch > 1", "最後 > 時刻", "元別.n > 3", "count() > 3", "source() = \"t.csv\"", "line() = 3",
        "rank(sort 値 * -1) <= 3", "rank(sort 値 * -1 desc) <= 3", "cumsum(1 sort 値 * -1) <= 3", "prev(番 sort 値 * -1) > 2", "rank(by 元 sort 値 * -1) = 1", "rank(sort 後.時刻 - 時刻) = 1", "rank(sort 値 * 境) <= 3", "sum(値 sort 値 * -1 last 2) > 8", "rank(sort 時刻.date) = 1", "cumsum(1 by 値 > 3) <= 2", "rank(by 時刻.date sort 値 * -1) = 1", "count(T where 値 > 1 same 値 > 3) > 3",
    ];

    static readonly string[] Keys = [
        "元", "種", "旗", "時刻.date", "時刻.yearMonth", "時刻.weekday", "時刻.hour", "floor(時刻, 1h)", "元.部", "倍", "次値", "平均", "失", "空", "値", "値 > 3", "a.b", "T.元", "T.種", "重さ", "後", "後.元", "後.時刻.date", "後.at",
        "if(値 > 3, \"大\", \"小\")", "部表[元].部", "元別[元].n", "left(種, 1)", "runs(時刻 gap 1h)", "runs(時刻 gap 1h by 元)", "prev(種)", "prev(種 by 元)", "count(T same 元)", "max(値)", "max(値 same 元)", "max(T.値)", "境", "札.値", "nonesuch", "時刻.dat",
        "時刻.date every day", "時刻.yearMonth every month", "floor(時刻, 1d) every 1d", "at", "値 is empty", "cumsum(値)", "first(T where 種 = \"再\" same 元).番", "any(組 at this.時刻)", "1",
    ];

    static readonly string[] Orders = [
        "値", "値 desc", "時刻", "時刻 desc", "時刻.date", "時刻.date desc", "時刻.weekday", "元", "元.部", "元.限", "重さ", "重さ desc", "倍", "空", "空 desc", "a.b", "T.値", "T.時刻", "後", "後.値", "後.時刻", "後.時刻 desc", "後.時刻 - 時刻",
        "値 * -1", "-値", "値 > 3", "旗", "失", "部表[元].限", "元別[元].n", "元別[元].最後", "種, 値", "種, 値 desc", "種 desc, 値", "prev(値)", "累", "平均", "avg(値 same 元)", "count(T same 元)", "next(値)", "rank(sort 値)", "境", "札.値", "nonesuch", "時刻.dat", "値 is empty", "at",
        "値 desc 番", "left(種, 1)", "部表.限", "at desc",
    ];

    static readonly string[] Values = [
        "count(T)", "sum(T.値)", "avg(T.値)", "max(T.時刻)", "max(T.時刻).date", "first(T).番", "last(T).番", "last(T).時刻", "札.番", "札.at", "札.元.部", "境", "境 * 2", "count(失)", "count(T.失)", "count(失 where 値 > 1)", "sum(失.値)", "sum(失.値 where 値 > 1)", "only(T.全)", "last(失).後.番",
        "count(T where 値 > 3)", "count(T.値 where 値 > 3)", "count(T where 値 > avg(値))", "count(T where 値 > avg(T.値))", "count(T where 値 > avg(値 same 元))", "largest(T, 値).番", "smallest(T, 時刻).番", "largest(T where 種 = \"失\", 値).番", "last(T sort 値).番", "first(T sort 時刻.date desc).番", "last(T.番 sort 値)", "first(T.番 where 種 = \"再\")",
        "countDistinct(T.元)", "countDistinct(T.時刻.date)", "countDistinct(T.元.部)", "count(T after 札)", "count(T where after 札)", "count(T where 種 = \"再\" after 札)", "count(T during 札 to last(T))", "sum(T.値 after 札)", "count(T after 札 same 元)", "count(T where 元 = 札.元)", "count(T before 札 same 元, 種)", "all(T by 元, count() > 1)", "all(T where 値 > 1 by 元, any(where 旗))", "all(T, count(T same 元) > 1)",
        "max(T by 元, count())", "count(T by 元)", "count(T by 元 having count() > 3)", "largest(T by 元, count()).元", "only(T by 全, countDistinct(元))", "all(T, 値 > 0)", "all(T where 値 is not empty, 値 > 0)", "any(T where 値 > 8)", "any(T, 値 > 8)", "any(失)", "none(T where 値 > 8)", "none(T, 値 > 8)",
        "元別[\"A\"].n", "元別[\"C\"].n", "元別[\"A\"].終行.番", "max(元別.n)", "count(元別)", "count(元別 where n > 3)", "largest(元別, n).元", "first(元別).最後", "sum(元別.n)", "部表[\"A\"].限", "count(組)", "count(組 where 終 is empty)", "first(組).始", "last(組).終", "max(組.終 - 組.始)", "count(T during first(組))", "first(T at first(組).始).番",
        "count(T where next(値) > 値)", "max(next(T.時刻) - T.時刻)", "max(T.時刻 - prev(T.時刻))", "countDistinct(runs(T.時刻 gap 1h))", "count(T where changed(元))", "count(T where prev(値) > 2)", "percentile(T.値, 50%)", "median(T.値)", "avg(1, 2, 3)", "max(境, 5)", "count()", "値", "sum(値)", "this.値", "T.値", "count(T where nonesuch = 1)", "sum(T.nonesuch)", "nonesuch", "count(T.時刻.date)", "sum(T.値 * 2)", "sum(T.値 * T.桁)", "count(T where T.値 > 3)", "min(T.値 where 旗)", "min(T.値 same 元)", "first(T where 番 = 99).値", "first(T where 番 = 99) is empty", "sum(T.a.b)", "max(T.重さ)", "first(T).後.値", "(last(T).時刻 - first(T).時刻).days", "last(T).時刻 - first(T).時刻", "count(T where at = \"t.csv:4\")", "sum(T.値) / count(T) in %", "札", "first(T)", "組", "T", "失",
    ];

    static string Lf(string s) => s.Replace("\r\n", "\n");

    static string Short(string message) => message.Length > 90 ? message[..90] : message;

    static string Ask(Workbook wb, string question)
    {
        string said = Lf(wb.Query(question));
        int at = said.LastIndexOf("=> ", StringComparison.Ordinal);
        if (at < 0 && System.Text.RegularExpressions.Regex.Match(said, @"\n  sum\((桁計?|札数?)\)[^\n]*\n[ -]*\n?\s*([^\n]+)") is { Success: true } one) return one.Groups[2].Value.Trim();
        return (at >= 0 ? said[(at + 3)..].Split('\n')[0] : "?? " + said.Replace("\n", " | ")).Trim();
    }

    // What the book with these lines says when asked: its errors (of the lines added), or the answer.
    static string Of(string dir, string under, string after, string question)
    {
        try
        {
            string text = Lf(Book).Replace("  subset 失 where", (under.Length > 0 ? under.TrimEnd('\n') + "\n" : "") + "  subset 失 where") + after;
            var wb = new Workbook(text, dir);
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error);
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            string said = Ask(wb, question);
            return System.Text.RegularExpressions.Regex.Match(said, @"error (SR\d+)[^:]*: (.*)") is { Success: true } e ? $"{e.Groups[1].Value} {Short(e.Groups[2].Value)}" : said.Length > 200 ? said[..200] : said;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    static bool Wrong(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, @"^(\?\?|SR\d|EXC)");

    // What does not come to the same: of each thing asked, what every place says (but for `apart`, places that are told
    // of it otherwise, each for a reason said below), and that it is an answer (`refused`: that none gives one).
    static void Same(IReadOnlyList<string> of, Func<string, (string Place, Func<string> Says)[]> places, Func<string, string[]> apart, HashSet<string> refused)
    {
        var unlike = new string?[of.Count];
        Parallel.For(0, of.Count, i =>
        {
            string what = of[i];
            var told = apart(what);
            var said = places(what).Select(p => (p.Place, Says: p.Says(), Apart: told.Contains(p.Place))).ToList();
            var kinds = said.Where(s => !s.Apart).Select(s => Wrong(s.Says) ? "refused" : s.Says).Distinct().ToList();
            // (A place that stands apart refuses: it gives no other answer without a word.)
            var loud = said.Where(s => s.Apart).All(s => Wrong(s.Says));
            if (kinds is [var one] && one == "refused" == refused.Contains(what) && loud) return;
            unlike[i] = what + "\n" + string.Join("\n", said.GroupBy(s => s.Says).Select(g => $"    [{string.Join(", ", g.Select(s => s.Place))}] {g.Key}"));
        });
        var all = unlike.Where(u => u != null).ToList();
        Assert.True(all.Count == 0, string.Join("\n", all));
    }

    // A condition an empty cell leaves untold on some rows: `where` leaves those rows out, wherever it stands; as a value
    // (a column of true and false, `if`) it is neither, and is said (SR301).
    static readonly HashSet<string> Untold = ["次値 > 3", "後.値 > 3", "後.時刻 - 時刻 > 1h", "prev(値) > 2", "prev(T.値) > 2", "not prev(旗 by 元)", "値 > 1 and prev(旗 by 元)", "prev(旗 by 元) or 値 > 3", "prev(番 sort 値 * -1) > 2", "sum(値 sort 値 * -1 last 2) > 8"];

    // (Looking over: what each place says of each thing, written to the file SORO_MEANING_OUT names.)
    static void Tell(string name, IReadOnlyList<string> of, Func<string, (string Place, Func<string> Says)[]> places)
    {
        if (Environment.GetEnvironmentVariable("SORO_MEANING_OUT") is not { Length: > 0 } to) return;
        var told = new string[of.Count];
        Parallel.For(0, of.Count, i =>
        {
            var said = places(of[i]).Select(p => (p.Place, Says: p.Says())).ToList();
            told[i] = (said.Select(s => Wrong(s.Says) ? "refused" : s.Says).Distinct().Count() == 1 ? "  " : "!!") + " " + of[i] + "\n"
                + string.Join("\n", said.GroupBy(s => s.Says).Select(g => $"       [{string.Join(", ", g.Select(s => s.Place))}] {g.Key}"));
        });
        File.WriteAllText(Path.Combine(to, name + ".txt"), string.Join("\n", told) + "\n", new UTF8Encoding(false));
    }

    static readonly string[] Takers = ["after {0}", "before {0}", "at {0}", "during {0}", "around {0} within 3d", "around {0} within 1 rows", "after {0} within 2d", "during {0} to next", "during 札 to {0}", "during {0} to 札"];

    static readonly string[] Taken = [
        "札", "first(T where 種 = \"再\")", "first(失)", "後", "first(組)", "last(組)", "first(組).始", "first(組).終", "first(回)", "first(回).初", "first(回).末", "元別[\"A\"]", "元別[\"B\"].終行", "元別[\"A\"].最後",
        "\"t.csv:4\"", "2026-01-02", "2026-01-02T00:00", "札.時刻", "max(T.時刻 where 種 = \"成\")", "失", "組", "回", "元別", "(T where 種 = \"再\")", "T", "this", "境", "nonesuch", "this.後", "this.時刻", "時刻", "元別[\"A\"].元", "組[1]",
    ];

    // (What is a time, and no row: nothing is counted from it by rows, and it has no next.)
    static readonly HashSet<string> Moments = ["first(組).始", "first(組).終", "first(回).初", "first(回).末", "元別[\"A\"].最後", "2026-01-02", "2026-01-02T00:00", "札.時刻", "max(T.時刻 where 種 = \"成\")"];

    // What no place takes: `taker` of `taken`.
    static bool NotTaken(string taker, string taken) => taken switch
    {
        // (A column of the rows asked of, by its name alone or of a row that does not ask; a number; no name; a row of a
        // table without times; a row counted to in a table without a key.)
        "後" or "境" or "nonesuch" or "this.後" or "this.時刻" or "時刻" or "元別[\"A\"].元" or "組[1]" => true,
        // (The rows of a pivot stand for times from one to another: no moments.)
        "元別" => true,
        // (Rows, not one row: the moments of `around`.)
        "失" or "組" or "回" or "(T where 種 = \"再\")" or "T" => !taker.StartsWith("around"),
        // (A row of a pivot is the time from the first of its rows to the last: no one moment, no row to count from, and
        // `to next` is of a row with a next.)
        "元別[\"A\"]" => taker is "at {0}" or "around {0} within 3d" or "around {0} within 1 rows" or "during {0} to next",
        // (The row that asks: none, but of a pivot's column, whose row asks. At it and about it is no row but itself.)
        "this" => taker is "at {0}" or "around {0} within 3d" or "around {0} within 1 rows" or "during {0} to next",
        // (The last of the pair has not ended.)
        "last(組)" => taker.StartsWith("after"),
        _ when Moments.Contains(taken) => taker is "during {0}" or "during {0} to next" or "around {0} within 1 rows",
        // (`during ROW` is of a row that began and ended: of a pair, of a pivot.)
        _ => taker == "during {0}" && taken is not ("first(組)" or "first(回)"),
    };

    // What `after`, `before`, `at`, `during` and `around` take, a row of each kind of table, a time, a place, wherever the
    // condition stands. DESIGN.md §11.445. (SORO_MEANING_OUT: a folder to write what every place says into.)
    [Fact]
    public void A_time_is_said_by_the_same_rows_and_times_wherever_it_stands()
    {
        var all = Taken.SelectMany(r => Takers.Select(t => (Said: string.Format(t, r), Taker: t, Taken: r))).DistinctBy(a => a.Said).ToList();
        var of = all.ToDictionary(a => a.Said);
        Tell("taken", [.. all.Select(a => a.Said)], PlacesOfT);
        Same([.. all.Select(a => a.Said)], PlacesOfT,
            c => of[c].Taken switch
            {
                // (A subset's rows are those of the whole table, of a group's rows it is said otherwise: SR216.)
                "first(失)" => ["pivotcol", "groupcol"],
                // (No row asks, but where the formula is a pivot's column: its row, the time its rows are of.)
                "this" => [.. PlacesOfT(c).Select(p => p.Place).Where(p => p is not ("pivotcol" or "groupcol"))],
                _ => [],
            },
            [.. all.Where(a => NotTaken(a.Taker, a.Taken)).Select(a => a.Said)]);
    }

    // A row of a pivot is no one moment, whichever of its columns of times stands first.
    [Fact]
    public void A_row_of_a_pivot_is_no_moment_whatever_its_columns()
    {
        foreach (string columns in new[] { "  col 最後 = max(時刻)\n  col 最初 = min(時刻)\n", "  col 最初 = min(時刻)\n  col 最後 = max(時刻)\n", "  col n = count()\n" })
        {
            string pivot = $"\npivot P from T\n  rows 元\n{columns}";
            Assert.Contains("'P[\"A\"]' is a row of the pivot 'P', which stands for the time", Of(dir, "", pivot, "sum(T.桁 where at P[\"A\"])"));
            Assert.Contains("'P[\"A\"]' is a row of the pivot 'P', which stands for the time", Of(dir, "", pivot, "sum(T.桁 where around P[\"A\"] within 3d)"));
            Assert.Contains("'P[\"A\"]' is a row of the pivot 'P', which stands for the time", Of(dir, "", pivot, "T show sum(桁) where around P[\"A\"] within 3d"));
            // (A is of rows 1, 5, 6 and 7: after it, 8; during it, the seven; before it, none.)
            Assert.Equal("128", Of(dir, "", pivot, "sum(T.桁 where after P[\"A\"])"));
            Assert.Equal("127", Of(dir, "", pivot, "sum(T.桁 where during P[\"A\"])"));
            Assert.Equal("0", Of(dir, "", pivot, "sum(T.桁 where before P[\"A\"])"));
        }
        const string Both = "\npivot P from T\n  rows 元\n  col 最後 = max(時刻)\n  col 最初 = min(時刻)\n";
        Assert.Equal("1", Of(dir, "", Both, "sum(T.桁 where at P[\"A\"].最初)"));
        Assert.Equal("64", Of(dir, "", Both, "sum(T.桁 where at P[\"A\"].最後)"));
        Assert.Equal("31", Of(dir, "", Both, "sum(T.桁 where around P[\"A\"].最初 within 3d)"));
    }

    [Fact]
    public void A_condition_keeps_the_same_rows_wherever_it_stands()
    {
        Tell("conditions", Conditions, PlacesOfT);
        Same(Conditions, PlacesOfT,
    c => c switch
    {
        _ when Untold.Contains(c) => ["col", "if"],
        // (Of what the aggregate goes over, the same on each of its rows, where the formula it adds up says it: SR216.)
        "値 > avg(値)" or "時刻 = max(時刻)" or "全 = only(全)" => ["if"],
        // (Empty on a row, and nothing else said with it: a column that is empty there; `if` has to be told.)
        "prev(旗 by 元)" => ["if"],
        // (Of the groups, where there are some: `having`.)
        "count() > 3" => ["if", "pivot", "groups", "groups before"],
        // (A subset's rows are those of the whole table, of a group's rows it is said otherwise: SR216.)
        "after last(失)" => ["pivotcol", "groupcol"],
        _ => [],
    },
    ["T.a.b = 5", "this.値 > 3", "this.this = 札", "値 / 0 > 1", "T.nonesuch > 1", "最後 > 時刻", "元別.n > 3", "source() = \"t.csv\""]);
    }

    static (string Place, Func<string> Says)[] PlacesOfT(string c) =>
    [
        ("table", () => Of(dir, "", $"\ntable X from T\n  where {c}\n", "sum(X.桁)")),
        ("subset", () => Of(dir, $"  subset X where {c}", "", "sum(X.桁)")),
        ("nested", () => Of(dir, $"  subset W where true\n    subset X where {c}", "", "sum(X.桁)")),
        ("others", () => Of(dir, $"  subset W where true\n    subset V where {c}\n    others X", "", "sum(T.桁) - sum(X.桁)")),
        ("col", () => Of(dir, $"  col X = {c}", "", "sum(T.桁 where X)")),
        ("agg", () => Of(dir, "", "", $"sum(T.桁 where {c})")),
        ("value", () => Of(dir, "", $"\nvalue X = sum(T.桁 where {c})\n", "X")),
        ("ask", () => Of(dir, "", "", $"T show sum(桁) where {c}")),
        ("pivot", () => Of(dir, "", $"\npivot X from T\n  rows 全\n  col s = sum(桁)\n  where {c}\n", "sum(X.s)")),
        ("pivotcol", () => Of(dir, "", $"\npivot X from T\n  rows 全\n  col s = sum(桁 where {c})\n", "sum(X.s)")),
        ("groups", () => Of(dir, "", "", $"sum(T by 全 where {c}, sum(桁))")),
        ("groups before", () => Of(dir, "", "", $"sum(T where {c} by 全, sum(桁))")),
        ("groupcol", () => Of(dir, "", "", $"sum(T by 全, sum(桁 where {c}))")),
        ("if", () => Of(dir, "", "", $"sum(T.桁 * if({c}, 1, 0))")),
        ("brackets", () => Of(dir, "", "", $"sum(T.桁 where ({c}))")),
        ("with and", () => Of(dir, "", "", $"sum(T.桁 where true and ({c}))")),
    ];

    // The rows a check under T does not hold of (their 桁 added up), or what the book says is wrong.
    static string Checked(string under)
    {
        try
        {
            var wb = new Workbook(Lf(Book).Replace("  subset 失 where", under + "\n  subset 失 where"), dir);
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error && d.Code != "SR401");
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            var check = wb.Checks.Single(c => c.Table == "T");
            return $"{check.FailedRows.Sum(r => 1L << r)}" + (check.NotEvaluated > 0 ? $" ({check.NotEvaluated} untold)" : "") + (check.Failed != check.FailedRows.Count ? $" ({check.Failed} of {check.FailedRows.Count})" : "");
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    static readonly Func<long, string> Those = b => $"{b}";
    static readonly Func<long, string> HowMany = b => $"{System.Numerics.BitOperations.PopCount((ulong)b)}";
    static readonly Func<long, string> First = b => b == 0 ? "empty" : $"{b & -b}";
    static readonly Func<long, string> Last = b => b == 0 ? "empty" : $"{1L << System.Numerics.BitOperations.Log2((ulong)b)}";

    // What each place more says of a condition, and what that is of the rows the condition keeps (their 桁 added up, as
    // `sum(T.桁 where …)` says them): those rows; how many; the first of them, the last; whether there are any.
    static (string Place, Func<string> Says, Func<long, string> Of)[] PlacesAsked(string c) =>
    [
        // (Row 6 is marked by the book: 札.)
        ("mark", () => Of(dir, $"  mark where {c}", "", "T show sum(桁) marked"), b => $"{b | 32}"),
        ("marked subset", () => Of(dir, $"  marked subset X where {c}", "", "T show sum(桁) marked"), b => $"{b | 32}"),
        ("exclude", () => Of(dir, $"  exclude 全 where {c} \"x\"", "", "sum(T.桁 where 全 is empty)"), Those),
        ("check", () => Checked($"  check not ({c})"), Those),
        ("warn", () => Checked($"  warn not ({c})"), Those),
        ("ask where first", () => Of(dir, "", "", $"T where {c} show sum(桁)"), Those),
        ("any of a group", () => Of(dir, "", "", $"sum(T by 番, if(any(where {c}), only(桁), 0))"), Those),
        ("count of a group", () => Of(dir, "", "", $"sum(T by 番, count(where {c}) * only(桁))"), Those),
        ("none of a group", () => Of(dir, "", "", $"255 - sum(T by 番, if(none(where {c}), only(桁), 0))"), Those),
        ("all of a group", () => Of(dir, "", "", $"sum(T by 番, if(all(where true, {c}), only(桁), 0))"), Those),
        ("count of a pivot", () => Of(dir, "", $"\npivot X from T\n  rows 番\n  col s = count(where {c}) * only(桁)\n", "sum(X.s)"), Those),
        ("col of another", () => Of(dir, "", $"\ntable Y from T\n  col X = {c}\n", "sum(Y.桁 where X)"), Those),
        ("subset of another", () => Of(dir, "", $"\ntable Y from T\n  subset X where {c}\n", "sum(X.桁)"), Those),
        ("two wheres", () => Of(dir, "", $"\ntable X from T\n  where true\n  where {c}\n", "sum(X.桁)"), Those),
        ("table of a table", () => Of(dir, "", $"\ntable Y from T\n\ntable X from Y\n  where {c}\n", "sum(X.桁)"), Those),
        // (A line is of two points or more.)
        ("fit", () => Of(dir, "", $"\nfit X from T\n  y 桁\n  x 番\n  where {c}\n", "X.n"), b => System.Numerics.BitOperations.PopCount((ulong)b) < 2 ? "refused" : HowMany(b)),
        ("count", () => Of(dir, "", "", $"count(T where {c})"), HowMany),
        ("first", () => Of(dir, "", "", $"first(T where {c}).桁"), First),
        ("mark of the book", () => Of(dir, "", $"\nmark M = first(T where {c})\n", "M.桁"), First),
        ("last", () => Of(dir, "", "", $"last(T where {c}).桁"), Last),
        ("largest", () => Of(dir, "", "", $"largest(T where {c}, 桁).桁"), Last),
        ("any", () => Of(dir, "", "", $"any(T where {c})"), b => b != 0 ? "true" : "false"),
        ("none", () => Of(dir, "", "", $"none(T where {c})"), b => b == 0 ? "true" : "false"),
        ("all", () => Of(dir, "", "", $"all(T, {c})"), b => b == 255 ? "true" : "false"),
    ];

    static readonly string[] OfGroups = ["any of a group", "count of a group", "none of a group", "all of a group", "count of a pivot"];

    // A condition that reads the rows beside a row, or adds up the rows it stands among: within an aggregate of a
    // group, those are the group's rows, another thing than the table's, and it is not asked there.
    static bool OfTheRowsAbout(string c) => System.Text.RegularExpressions.Regex.IsMatch(c, @"\b(prev|next|changed|runs|rank|cumsum)\(|\b(avg|max|only)\((値|時刻|全)\b|count\(\)|\blast \d");

    // The places that take a condition otherwise than `sum(T.桁 where …)` does: a mark, cells left out, a check, a
    // question that begins with the condition, an aggregate of a group, a table made from T, a fit, and what else is
    // asked of the rows kept (how many, the first, the last, whether any). DESIGN.md §11.446.
    [Fact]
    public void What_is_asked_of_the_rows_a_condition_keeps_is_of_those_rows()
    {
        var unlike = new string?[Conditions.Length];
        Parallel.For(0, Conditions.Length, i =>
        {
            string c = Conditions[i], kept = Of(dir, "", "", $"sum(T.桁 where {c})");
            bool refused = !long.TryParse(kept, out long rows);
            string[] apart = c switch
            {
                // (Empty on some rows: a column of true and false, and a check, are told. As Untold of the other places.)
                _ when Untold.Contains(c) => ["check", "warn", "col of another"],
                "prev(旗 by 元)" => ["check", "warn"],
                // (`all(ROWS, CONDITION)`: what comes after the condition with no `and` is of the rows, before the comma.)
                "種 = \"失\" after 札" => ["all", "all of a group"],
                // (A subset's rows are those of the whole table, of a group's rows it is said otherwise: SR216.)
                "after last(失)" => OfGroups,
                // (On a row of a table that takes the rows of T, the column is the name alone: SR207.)
                "T.値 > 3" or "T.失" or "prev(T.値) > 2" => ["col of another", "subset of another", "table of a table"],
                _ => [],
            };
            var said = PlacesAsked(c).Where(p => !(OfGroups.Contains(p.Place) && (OfTheRowsAbout(c) || c == "元別.n > 3")))
                .Select(p => (p.Place, Says: p.Says(), Due: refused || apart.Contains(p.Place) ? "refused" : p.Of(rows))).ToList();
            // (`exclude` tells its rows by the columns of the file alone: a calculated column, or rows added up, it refuses.)
            var off = said.Where(s => s.Due == "refused" ? !Wrong(s.Says) : s.Says != s.Due
                && !(s.Place == "exclude" && s.Says.StartsWith("SR273", StringComparison.Ordinal) && (s.Says.Contains("is calculated") || s.Says.Contains("adds up rows")))).ToList();
            if (off.Count > 0) unlike[i] = $"{c}: {kept}\n" + string.Join("\n", off.GroupBy(s => (s.Says, s.Due)).Select(g => $"    [{string.Join(", ", g.Select(s => s.Place))}] {g.Key.Says}  (due: {g.Key.Due})"));
        });
        var all = unlike.Where(u => u != null).ToList();
        Assert.True(all.Count == 0, string.Join("\n", all));
    }

    // A table whose rows stand for rows of T (a pair, its runs, a pivot), asked as T is above: its name, the column
    // that tells its rows apart and what each row holds of it (in the order of its rows), a column to make groups of
    // one row by, a number to fit against, and the book with lines under the table and after the book.
    // (`Marked`: the row the book marks, 札, where it is one of them.)
    sealed record Rows(string Name, string Tag, long[] Tags, string Key, string X, long Marked, Func<string, string, string> Book);

    static string Under(string end, string under) => Lf(Book).Replace(end, end + (under.Length > 0 ? under.TrimEnd('\n') + "\n" : ""));

    static string NoneMarked(string said) => said.Contains(": 0 of ") && said.Contains("are marked") ? "0" : said;

    static readonly Rows OfPairs = new("組", "桁", [1, 2, 4, 64], "番", "番", 0, (under, after) => Under("  end 終 = 種 = \"成\"\n  by 元\n", under) + after);
    static readonly Rows OfRuns = new("回", "桁計", [1, 6, 8, 16, 32, 64, 128], "桁計", "桁計", 32, (under, after) => Under("  run 初 to 末 gap 1h\n  by 元\n", "  col 桁計 = sum(桁)\n" + under) + after);
    static readonly Rows OfPivot = new("P", "札", [1, 2, 4], "元", "札", 0, (under, after) => Lf(Book) + Named + (under.Length > 0 ? under.TrimEnd('\n') + "\n" : "") + after);

    static string SaidBy(string text, string question)
    {
        try
        {
            var wb = new Workbook(text, dir);
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error);
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            string said = Ask(wb, question);
            return System.Text.RegularExpressions.Regex.Match(said, @"error (SR\d+)[^:]*: (.*)") is { Success: true } e ? $"{e.Groups[1].Value} {Short(e.Groups[2].Value)}" : said.Length > 200 ? said[..200] : said;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    static string CheckedBy(Rows g, string under)
    {
        try
        {
            var wb = new Workbook(g.Book(under, ""), dir);
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error && d.Code != "SR401");
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            var check = wb.Checks.Single(c => c.Table == g.Name);
            return $"{check.FailedRows.Sum(r => g.Tags[r])}" + (check.NotEvaluated > 0 ? $" ({check.NotEvaluated} untold)" : "") + (check.Failed != check.FailedRows.Count ? $" ({check.Failed} of {check.FailedRows.Count})" : "");
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    static (string Place, Func<string> Says, Func<long, string> Of)[] PlacesAskedOf(Rows g, string c)
    {
        string t = g.Name, tag = g.Tag;
        long full = g.Tags.Sum();
        string Q(string under, string after, string q) => SaidBy(g.Book(under, after), q);
        IEnumerable<long> In(long b) => g.Tags.Where(x => (b & x) == x);
        Func<long, string> many = b => $"{In(b).Count()}", first = b => In(b).Select(x => $"{x}").FirstOrDefault("empty"), last = b => In(b).Select(x => $"{x}").LastOrDefault("empty");
        return
        [
            ("mark", () => NoneMarked(Q($"  mark where {c}", "", $"{t} show sum({tag}) marked")), b => $"{b | g.Marked}"),
            ("marked subset", () => NoneMarked(Q($"  marked subset X where {c}", "", $"{t} show sum({tag}) marked")), b => $"{b | g.Marked}"),
            ("check", () => CheckedBy(g, $"  check not ({c})"), Those),
            ("ask where first", () => Q("", "", $"{t} where {c} show sum({tag})"), Those),
            ("any of a group", () => Q("", "", $"sum({t} by {g.Key}, if(any(where {c}), only({tag}), 0))"), Those),
            ("count of a group", () => Q("", "", $"sum({t} by {g.Key}, count(where {c}) * only({tag}))"), Those),
            ("none of a group", () => Q("", "", $"{full} - sum({t} by {g.Key}, if(none(where {c}), only({tag}), 0))"), Those),
            ("all of a group", () => Q("", "", $"sum({t} by {g.Key}, if(all(where true, {c}), only({tag}), 0))"), Those),
            ("count of a pivot", () => Q("", $"\npivot X from {t}\n  rows {g.Key}\n  col s = count(where {c}) * only({tag})\n", "sum(X.s)"), Those),
            ("col of another", () => Q("", $"\ntable Y from {t}\n  col X = {c}\n", $"sum(Y.{tag} where X)"), Those),
            ("subset of another", () => Q("", $"\ntable Y from {t}\n  subset X where {c}\n", $"sum(X.{tag})"), Those),
            ("two wheres", () => Q("", $"\ntable X from {t}\n  where true\n  where {c}\n", $"sum(X.{tag})"), Those),
            ("table of a table", () => Q("", $"\ntable Y from {t}\n\ntable X from Y\n  where {c}\n", $"sum(X.{tag})"), Those),
            ("fit", () => Q("", $"\nfit X from {t}\n  y {tag}\n  x {g.X}\n  where {c}\n", "X.n"), b => In(b).Count() < 2 ? "refused" : many(b)),
            ("count", () => Q("", "", $"count({t} where {c})"), many),
            ("first", () => Q("", "", $"first({t} where {c}).{tag}"), first),
            ("mark of the book", () => Q("", $"\nmark M = first({t} where {c})\n", $"M.{tag}"), first),
            ("last", () => Q("", "", $"last({t} where {c}).{tag}"), last),
            ("largest", () => Q("", "", $"largest({t} where {c}, {tag}).{tag}"), last),
            ("any", () => Q("", "", $"any({t} where {c})"), b => b != 0 ? "true" : "false"),
            ("none", () => Q("", "", $"none({t} where {c})"), b => b == 0 ? "true" : "false"),
            ("all", () => Q("", "", $"all({t}, {c})"), b => b == full ? "true" : "false"),
        ];
    }

    // What does not come to what it is due, of one condition asked of such rows. `apart`: the places that refuse it;
    // `skip`: those that read it of other rows, and are not asked.
    static string Unlike(Rows g, string c, string[] apart, Func<string, bool> skip)
    {
        string kept = SaidBy(g.Book("", ""), $"sum({g.Name}.{g.Tag} where {c})");
        bool refused = !long.TryParse(kept.Replace(",", ""), out long rows);
        var said = PlacesAskedOf(g, c).Where(p => !skip(p.Place)).Select(p => (p.Place, Says: p.Says(), Due: refused || apart.Contains(p.Place) ? "refused" : p.Of(rows))).ToList();
        var off = said.Where(s => s.Due == "refused" ? !Wrong(s.Says)
            // (The first of the rows a condition holds of is found before a row further on that it cannot be told of.)
            && !(refused && s.Place is "first" or "mark of the book")
            : s.Says != s.Due
            // (Empty on some rows: a check, and a column of true and false, are told. As Untold of T.)
            && !(s.Place is "check" or "col of another" && s.Says.StartsWith("SR301", StringComparison.Ordinal))).ToList();
        return off.Count == 0 ? "" : $"{c}: {kept}\n" + string.Join("\n", off.GroupBy(s => (s.Says, s.Due)).Select(g => $"    [{string.Join(", ", g.Select(s => s.Place))}] {g.Key.Says}  (due: {g.Key.Due})")) + "\n";
    }

    static readonly string[] OfATableMade = ["col of another", "subset of another", "table of a table"];

    // A window goes along the rows it stands among: within an aggregate of a group, the group's.
    static bool Along(string c) => System.Text.RegularExpressions.Regex.IsMatch(c, @"\b(prev|next|changed|runs|rank|cumsum)\(");

    // What adds up the rows a row stands for (`count()`, `max(値)`, `any(where …)`, no table named): of a table made from
    // a pair of runs or a pivot, a table as any other, it is of that table's rows (DESIGN.md §11.445).
    static bool AddsUpItsRows(string c) => System.Text.RegularExpressions.Regex.IsMatch(c, @"\b(count|countDistinct|max|sum|any|last|only)\((?!T\b|回|元別)");

    // The rows of a pair, of its runs and of a pivot, asked as those of T are above: a mark, a check, a question that
    // begins with the condition, an aggregate of a group of them, a table made from them, a fit, and what else is asked
    // of the rows kept. DESIGN.md §11.447.
    [Fact]
    public void What_is_asked_of_the_rows_of_a_pair_and_of_a_pivot_a_condition_keeps_is_of_those_rows()
    {
        var unlike = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(PairConditions, c => unlike.Add(Unlike(OfPairs, c, c switch
        {
            // (On a row of a table that takes the rows of the pair, the column is the name alone: SR207.)
            "組.値 > 1" => OfATableMade,
            _ => [],
        },
        // (Of the rows of the group: a window, and what adds up the rows it stands among.)
        place => OfGroups.Contains(place) && (Along(c) || c is "count() > 3" or "値 > avg(値)" or "始 = min(始 same 元)"))));
        Parallel.ForEach(RunConditions, c => unlike.Add(Unlike(OfRuns, c, [], place => OfGroups.Contains(place) && Along(c) || OfATableMade.Contains(place) && AddsUpItsRows(c))));
        Parallel.ForEach(PivotConditions, c => unlike.Add(Unlike(OfPivot, c,
            // (A pivot's rows stand for many: no condition marks them. SR110.)
            ["mark", "marked subset"],
            // (A table made from a pivot has the times of its column of times, not those its rows stood for.)
            place => OfGroups.Contains(place) && Along(c) || OfATableMade.Contains(place) && (AddsUpItsRows(c) || c == "at 札"))));
        Assert.True(unlike.All(u => u.Length == 0), string.Concat(unlike.Order()));
    }


    // `all(T, C)` is read as "no row of which C is not so", with a `not` that is written nowhere: the rows that one keeps
    // are not those `count(T where C)` keeps, whichever of the two a book works out first. (They were kept by the words
    // of the condition, the same for both.)
    [Fact]
    public void Every_row_and_how_many_are_asked_of_one_condition_in_one_book()
    {
        foreach (var (first, then) in new[] { ("all(T, 全 = \"x\")", "count(T where 全 = \"x\")"), ("count(T where 全 = \"x\")", "all(T, 全 = \"x\")") })
        {
            var wb = new Workbook(Lf(Book), dir);
            var said = new[] { first, then }.ToDictionary(q => q, q => Lf(wb.Query(q)));
            Assert.Contains("=> true", said["all(T, 全 = \"x\")"]);
            Assert.DoesNotContain("no row of", said["all(T, 全 = \"x\")"]);
            Assert.Contains("=> 8", said["count(T where 全 = \"x\")"]);
        }
        // (In a book: a subset, a pair's start and a check of the same words.)
        Assert.Equal("true", Of(dir, "", "\nvalue X = all(失, 種 = \"失\")\n", "X"));
        Assert.Equal("true", Of(dir, "", "\nvalue n = count(T where 種 = \"失\")\nvalue X = all(組, 種 = \"失\")\n", "X"));
        Assert.Equal("false", Of(dir, "", "\nvalue X = all(T, 種 = \"失\")\nvalue n = count(T where 種 = \"失\")\n", "X"));
        Assert.Equal("4", Of(dir, "", "\nvalue X = all(T, 種 = \"失\")\nvalue n = count(T where 種 = \"失\")\n", "n"));
        Assert.Equal("true", Of(dir, "", "\nvalue n = count(T where 値 > 0 and 種 = \"失\")\nvalue X = all(T where 値 > 0, 値 > 0 and 種 = \"失\" or 種 != \"失\")\n", "X"));
    }

    // A row of a pair is `at` the times it lasted, within an aggregate of a group of such rows as anywhere: in a pivot of
    // the pair and in a question of its groups it was asked of the row of the file the pair's row began with, at its own
    // time. (The first of B, begun on row 2, has not ended: it is going on at 札, and at 2026-01-04.)
    [Fact]
    public void A_row_of_a_pair_is_at_the_times_it_lasted_within_a_group_too()
    {
        foreach (string at in new[] { "at 札", "at 札.時刻", "at 2026-01-04", "true and at 2026-01-04" })
        {
            Assert.Equal((at, "2"), (at, SaidBy(OfPairs.Book("", ""), $"sum(組.桁 where {at})")));
            Assert.Equal((at, "2"), (at, SaidBy(OfPairs.Book("", ""), $"sum(組 by 元, sum(桁 where {at}))")));
            Assert.Equal((at, "2"), (at, SaidBy(OfPairs.Book("", $"\npivot X from 組\n  rows 元\n  col s = sum(桁 where {at})\n  col n = count(where {at})\n"), "sum(X.s) * sum(X.n)")));
        }
        Assert.Equal("3", SaidBy(OfPairs.Book("", ""), "sum(組 by 元, count(where at \"t.csv:4\"))"));
    }

    // A mark's condition that cannot be told of some rows says so, as a table's `where` does: those rows were not
    // marked, with nothing said. (The last of the pair has not ended, and nothing is after it.)
    [Fact]
    public void A_mark_that_cannot_be_told_of_a_row_says_so()
    {
        var wrong = new Workbook(OfPairs.Book("  mark where any(T where 種 = \"再\" after this)", ""), dir).Diagnostics.Where(d => d.Severity == Severity.Error).ToList();
        Assert.Contains("mark: `where any(T where 種 = \"再\" after this)` cannot be told for the row", Assert.Single(wrong).Message);
        Assert.Contains("it is not marked: 'this' has not ended", wrong[0].Message);
        Assert.DoesNotContain(new Workbook(OfPairs.Book("  mark where 終 is empty", ""), dir).Diagnostics, d => d.Severity == Severity.Error);
        Assert.DoesNotContain(new Workbook(Lf(Book).Replace("  subset 失 where", "  mark where 次値 > 3\n  subset 失 where"), dir).Diagnostics, d => d.Severity == Severity.Error);
    }

    // Within an aggregate of a group, the table the groups are of, named before a column of the condition, is the row's
    // own column, as in every condition of its rows: the aggregate stays of the group's rows. Named with the column the
    // aggregate works on, it is the whole table. (旗 is true of rows 1, 3, 4, 7, 8; 値 > 3 of rows 2, 5, 6, 7.)
    [Fact]
    public void The_table_of_the_groups_named_in_a_condition_of_a_group_is_its_rows()
    {
        foreach (string c in new[] { "値 > 3", "T.値 > 3" })
        {
            Assert.Equal("true   1 | false  3", System.Text.RegularExpressions.Regex.Match(Of(dir, "", "", $"T show n = count(where {c}) by 旗 sort 旗 desc"), @"true +\d+ \| +false +\d+").Value.Replace("|   ", "| "));
            Assert.Equal("6,596", Of(dir, "", "", $"sum(T by 旗, sum(桁 where {c}) ^ 2)"));
            Assert.Equal("6,596", Of(dir, "", $"\npivot X from T\n  rows 旗\n  col s = sum(桁 where {c})\n", "sum(X.s ^ 2)"));
            Assert.Equal("2", Of(dir, "", $"\npivot X from T\n  rows 旗\n  col n = count(where {c})\n", "max(X.n) - min(X.n)"));
            Assert.Equal("137", Of(dir, "", $"\npair X from T\n  run 初 to 末 gap 1h\n  by 元\n  col n = count(where {c})\n  col 桁計 = sum(桁)\n", "sum(X.桁計 where n = 0)"));
        }
        // (The whole of T, by the column added up: the same for every group.)
        Assert.Equal("25,992", Of(dir, "", "", "sum(T by 旗, sum(T.桁 where T.値 > 3) ^ 2)"));
        Assert.Equal("228", Of(dir, "", "\npivot X from T\n  rows 旗\n  col s = sum(T.桁 where 値 > 3)\n", "sum(X.s)"));
        // (What is told of the whole table named in a question of groups: of the table the groups are of, its rows in a
        // group with no name before them; of a subset, the rows of the group that are of it.)
        // (Another table's column there is of no row of the group: a whole column, as in any condition of the rows.)
        Assert.Contains("SR207", Of(dir, "", "", "sum(T by 旗, count(where 元別.n > 3))"));
        Assert.Contains("SR207", Of(dir, "", "\npivot X from T\n  rows 旗\n  col n = count(where 部表.限 > 3)\n", "sum(X.n)"));
        Assert.Contains("SR207", SaidBy(OfPairs.Book("", ""), "sum(組 by 元, count(where T.値 > 3))"));
        Assert.Contains("`all(where true, 値 > 3)`", Of(dir, "", "", "sum(T by 元, if(all(T, 値 > 3), 1, 0))"));
        Assert.Contains("`count()`", Of(dir, "", "", "sum(T by 元, count(T))"));
        Assert.Contains("`count(where 値 > 3)`", Of(dir, "", "", "sum(T by 元, count(T where 値 > 3))"));
        Assert.Contains("`count(where 失)`", Of(dir, "", "", "sum(T by 元, count(失))"));
    }

    // Cells are left out by a time as by any condition of the columns of the file: a day, a place, a mark of the book.
    [Fact]
    public void Cells_are_left_out_by_a_time()
    {
        foreach (var (c, rows) in new[] { ("after 2026-01-02", "224"), ("after 札", "192"), ("at \"t.csv:4\"", "6"), ("after 札 same 元", "64"), ("around 札 within 3d", "56"), ("during 2026-01-01 to 2026-01-02", "31") })
            Assert.Equal((c, rows), (c, Of(dir, $"  exclude 全 where {c} \"x\"", "", "sum(T.桁 where 全 is empty)")));
        // (The column of times itself, some of its cells left out: the rows after the day, by the cells that are left.)
        Assert.Contains("tells the rows by their time, '時刻', which has cells left out itself", new Workbook(Lf(Book).Replace("  subset 失 where", "  exclude 時刻 where 値 = 2 \"x\"\n  exclude 全 where after 2026-01-02 \"x\"\n  subset 失 where"), dir).Diagnostics.First(d => d.Code == "SR273" && d.Severity == Severity.Error).Message);
        Assert.Contains("tells the rows by their time, '時刻', which has cells left out itself", new Workbook(Lf(Book).Replace("  subset 失 where", "  exclude 時刻 where 種 = \"再\" after 2026-01-02 \"x\"\n  subset 失 where"), dir).Diagnostics.First(d => d.Code == "SR273" && d.Severity == Severity.Error).Message);
    }

    [Fact]
    public void A_time_is_a_condition_as_any_other()
    {
        // 札 is row 6: after it, 64 + 128; within three days of it, 8 + 16 + 32.
        (string Condition, string Rows)[] all =
        [
            ("種 = \"失\" and after 札", "64"), ("after 札 and 種 = \"失\"", "64"), ("種 = \"失\" or after 札", "199"), ("not after 札", "63"),
            ("not (after 札)", "63"), ("(種 = \"失\" after 札) or 番 = 1", "65"), ("after 札 or 番 = 1", "193"), ("around 札 within 3d or after 札", "248"),
            ("種 = \"成\" and around 札 within 3d", "24"), ("not around 札 within 3d", "199"), ("not after 札 before 2026-02-02", "191"),
            ("番 = 1 or after 札 before 2026-02-02", "65"), ("種 = \"失\" around 札 within 3d", "0"), ("around 札 within 3d and 種 = \"成\"", "24"),
            ("番 = 1 or 種 = \"成\" and around 札 within 3d", "25"), ("around 札 within 3d and 種 = \"成\" or 番 = 1", "25"), ("種 = \"成\" and around 札 within 3d or 番 = 1", "25"),
            ("(番 = 1 or 種 = \"成\") and around 札 within 3d", "24"), ("番 = 1 or 種 = \"成\" around 札 within 3d", "24"),
        ];
        string folder = Folder();
        foreach (var (c, rows) in all)
        {
            Assert.Equal((c, rows), (c, Of(folder, "", $"\ntable X from T\n  where {c}\n", "sum(X.桁)")));
            Assert.Equal((c, rows), (c, Of(folder, $"  subset X where {c}", "", "sum(X.桁)")));
            Assert.Equal((c, rows), (c, Of(folder, "", "", $"sum(T.桁 where {c})")));
            Assert.Equal((c, rows), (c, Of(folder, "", "", $"T show sum(桁) where {c}")));
            Assert.Equal((c, rows), (c, Of(folder, "", "", $"sum(T where {c} by 全, sum(桁))")));
            Assert.Equal((c, rows), (c, Of(folder, "", "", $"sum(T.桁 * if({c}, 1, 0))")));
        }
    }

    [Fact]
    public void A_key_makes_the_same_groups_wherever_it_stands() => Same(Keys, k =>
    [
        ("rows", () => Of(dir, "", $"\npivot X from T\n  rows k = {k}\n  col s = sum(桁)\n", "sum(X.s ^ 2)")),
        ("rows bare", () => Of(dir, "", $"\npivot X from T\n  rows {k}\n  col s = sum(桁)\n", "sum(X.s ^ 2)")),
        // (A window runs within the other keys: beside 番, of one row each, it is another thing.)
        ("rows of a pivot", () => Of(dir, "", $"\npivot X from T\n  rows {(k is "runs(時刻 gap 1h)" or "prev(種)" or "cumsum(値)" ? "" : "番, ")}k = {k}\n  col 桁 = sum(桁)\n\npivot Y from X\n  rows k\n  col s = sum(桁)\n", "sum(Y.s ^ 2)")),
        ("by", () => Of(dir, "", "", $"sum(T by k = {k}, sum(桁) ^ 2)")),
        ("by bare", () => Of(dir, "", "", $"sum(T by {k}, sum(桁) ^ 2)")),
        ("col", () => Of(dir, $"  col k = {k}", "\npivot X from T\n  rows k\n  col s = sum(桁)\n", "sum(X.s ^ 2)")),
        ("agg by", () => Of(dir, $"  col X = sum(桁 same {k})", "", "sum(T.桁 * T.X)")),
        ("agg by of another", () => Of(dir, "", $"\ntable Y from T\n  col X = sum(T.桁 same {k})\n", "sum(Y.桁 * Y.X)")),
        ("cumsum by", () => Of(dir, $"  col X = cumsum(桁 by {k})", "", "2 * sum(T.桁 * T.X) - sum(T.桁 ^ 2)")),
    ],
    k => k switch
    {
        // (A name alone is a column's: one of a value, of where a row is written, groups nothing worth a group.)
        "境" or "at" => ["rows bare", "by bare", "agg by", "agg by of another", "cumsum by"],
        "1" => ["rows bare"],
        // (`every` is of the keys that are listed, a row each.)
        _ when k.Contains(" every ") => ["col", "agg by", "agg by of another", "cumsum by"],
        // (Of the rows beside a row, or alike it: a column first, as `by` reads the same of the row that asks and the rows it goes over.)
        _ when System.Text.RegularExpressions.Regex.IsMatch(k, @"^(runs|prev|count|max|cumsum|any)\(") => ["agg by", "agg by of another", "cumsum by"],
        _ => [],
    },
    ["nonesuch", "時刻.dat", "floor(時刻, 1d) every 1d"]);

    [Fact]
    public void A_value_of_the_book_is_what_a_question_says() => Same(Values, v =>
    [
        ("value", () => Of(dir, "", $"\nvalue X = {v}\n", "X")),
        ("ask", () => Of(dir, "", "", v)),
    ],
    v => [],
    ["count(T.失)", "last(T sort 値).番", "first(T sort 時刻.date desc).番", "any(T, 値 > 8)", "none(T, 値 > 8)", "max(組.終 - 組.始)", "count()", "値", "sum(値)", "this.値", "T.値", "count(T where nonesuch = 1)",
        "sum(T.nonesuch)", "nonesuch", "min(T.値 same 元)", "sum(T.a.b)", "組", "T", "失"]);

    const string Listing = "  col 値 = only(値)\n  col 時刻 = only(時刻)\n  col 元 = only(元)\n  col 後 = only(後)\n  col 種 = only(種)\n  col 旗 = only(旗)\n  col 空 = only(空)\n  col 重さ = only(重さ)\n";

    [Fact]
    public void An_order_puts_the_rows_the_same_way_wherever_it_stands() => Same(Orders, o =>
    [
        ("table", () => Of(dir, "", $"\ntable X from T\n  sort {o}\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table of table", () => Of(dir, "", $"\ntable P from T\n  sort {o}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("window", () => Of(dir, $"  col i = cumsum(1 sort {o})", "", "sum(T.番 * 10 ^ T.i)")),
        ("pivot", () => Of(dir, "", $"\npivot P from T\n  rows 番\n{Listing}  sort {o}\n  col i = cumsum(1)\n", "sum(P.番 * 10 ^ P.i)")),
        ("table of pivot", () => Of(dir, "", $"\npivot P from T\n  rows 番\n{Listing}  sort {o}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
    ],
    o => o switch
    {
        // (By several: a table in that order.)
        _ when o.StartsWith("種") => ["window"],
        // (Of columns the pivot has not.)
        "倍" or "a.b" or "T.値" or "T.時刻" or "失" or "累" or "平均" => ["pivot", "table of pivot"],
        // (Of a table each row of which is given, over the rows it goes over, `sort` says which rows those are: SR234. A pivot's rows are its groups.)
        "avg(値 same 元)" or "rank(sort 値)" => ["table", "table of table", "window"],
        // (Over another table by its name, the one this is made from too: a value of each row, as in a `where`. Within
        // a window, the rows are put in order by a formula of each. DESIGN.md §11.439.)
        "count(T same 元)" => ["window"],
        _ => [],
    },
    ["prev(値)", "next(値)", "境", "nonesuch", "時刻.dat", "at", "at desc", "値 desc 番", "部表.限"]);

    // A pivot's `sort` is the order its rows stand in: for what goes along them, and for a table made from it.
    [Fact]
    public void A_pivots_sort_is_the_order_of_what_goes_along_its_rows()
    {
        const string Sorted = "\npivot P from T\n  rows 種, 元\n  col s = sum(値)\n  col 累計 = cumsum(s)\n  col 前 = prev(s)\n  col 二つ = sum(s last 2)\n  sort s desc\n";
        // 失 A 10, 失 B 7, 再 A 5, 成 A 4, 成 B 3, 再 B 2.
        var wb = new Workbook(Lf(Book) + Sorted + "\ntable X from P\n  col 累計2 = cumsum(s)\n", dir);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        string[] Cells(string table, string column)
        {
            var t = wb.FindTable(table)!;
            return [.. wb.Listed(t).Select(r => wb.Shown(t, r, t.Find(column)!))];
        }
        Assert.Equal(["10", "7", "5", "4", "3", "2"], Cells("P", "s"));
        Assert.Equal(["10", "17", "22", "26", "29", "31"], Cells("P", "累計"));
        Assert.Equal(["", "10", "7", "5", "4", "3"], Cells("P", "前"));
        Assert.Equal(["", "17", "12", "9", "7", "5"], Cells("P", "二つ"));
        Assert.Equal(["10", "17", "22", "26", "29", "31"], Cells("X", "累計2"));
        // (An order made of what goes along the rows in that order is no order.)
        Assert.StartsWith("SR234", Of(dir, "", Sorted.Replace("sort s desc", "sort 累計 desc"), "1"));
    }

    [Fact]
    public void A_key_without_a_name_goes_by_what_it_is_of()
    {
        string Columns(string rows, string more = "")
        {
            var wb = new Workbook(Lf(Book) + $"\npivot X from T\n  rows {rows}\n{more}  col n = count()\n", dir);
            Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
            return string.Join(" ", wb.FindTable("X")!.Sayable.Select(c => c.Name));
        }
        Assert.Equal("date n", Columns("時刻.date"));
        Assert.Equal("元 部 n", Columns("元, 元.部"));
        Assert.Equal("元 n", Columns("T.元"));
        Assert.Equal("値_3 n", Columns("値 > 3"));
    }

    // ---- the rows of a pair ----

    // A pair of the book with lines more under it, and lines after the book; what it says when asked.
    static string OfPair(string pair, string under, string after, string question)
    {
        string last = pair == "組" ? "  end 終 = 種 = \"成\"\n  by 元\n" : "  run 初 to 末 gap 1h\n  by 元\n";
        try
        {
            string text = Lf(Book).Replace(last, last + (under.Length > 0 ? under.TrimEnd('\n') + "\n" : "")) + after;
            var wb = new Workbook(text, dir);
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error);
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            string said = Ask(wb, question);
            return System.Text.RegularExpressions.Regex.Match(said, @"error (SR\d+)[^:]*: (.*)") is { Success: true } e ? $"{e.Groups[1].Value} {Short(e.Groups[2].Value)}" : said.Length > 200 ? said[..200] : said;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    // The rows of 組 (a start and an end, by 元): begun on rows 1, 2, 3, 7 of T, told apart by the 桁 of that row.
    static readonly string[] PairConditions = [
        "終 is empty", "終 is not empty", "終 - 始 > 1h", "終.値 > 2", "始.値 > 1", "値 > 1", "元 = \"A\"", "元.部 = \"西\"", "種 = \"失\"", "倍 > 2", "旗",
        "count(T during this) > 2", "any(T where 種 = \"再\" after this)", "any(T after this same 元)", "none(T where 種 = \"成\" after this same 元)", "count(T during this to next) > 2",
        "after 札", "before 札", "at 札", "during 札", "around 札 within 3d", "after 2026-01-02", "始 < 2026-01-02", "始.date = 2026-01-01", "終.時刻.date = 2026-01-02",
        "prev(終) is empty", "prev(終 by 元) is empty", "rank(sort 終 - 始) = 1", "cumsum(1) > 1", "count() > 3", "count(組) > 3", "count(組 same 元) > 1", "this.値 > 1", "T.値 > 3", "組.値 > 1",
        "値 > avg(値)", "値 > avg(組.値)", "any(組 at this.始)", "true", "始 = min(始 same 元)", "last(T during this).種 = \"成\"", "first(T after this).種 = \"再\"",
    ];

    [Fact]
    public void A_condition_keeps_the_same_rows_of_a_pair_wherever_it_stands() => Same(PairConditions, PlacesOfPair,
    c => c switch
    {
        // (Empty on a row that did not end: `where` leaves it out; a column of true and false, and `if`, are told. As Untold.)
        "終 - 始 > 1h" or "終.値 > 2" => ["col", "if"],
        // (Of all the rows of the pair, the same on each: of groups it is `having`, and no aggregate of an aggregate. As of T.)
        "count() > 3" => ["pivot", "groups", "if"],
        "値 > avg(値)" => ["if"],
        _ => [],
    },
    // (After a row that has not ended there is nothing: said, wherever it is asked. `during` takes a row of a pair. The
    // table the pair is made from, by its name, is a whole column on a row of the pair.)
    ["any(T where 種 = \"再\" after this)", "any(T after this same 元)", "none(T where 種 = \"成\" after this same 元)", "first(T after this).種 = \"再\"", "during 札", "this.値 > 1", "T.値 > 3"]);

    static (string Place, Func<string> Says)[] PlacesOfPair(string c) =>
    [
        // (Under a pair of its own, which names itself X.)
        ("where", () => OfPair("組", "", $"\npair X from T\n  start 始 = 種 = \"失\"\n  end 終 = 種 = \"成\"\n  by 元\n  where {c.Replace("組", "X")}\n", "sum(X.桁)")),
        ("subset", () => OfPair("組", $"  subset X where {c}", "", "sum(X.桁)")),
        ("col", () => OfPair("組", $"  col X = {c}", "", "sum(組.桁 where X)")),
        ("table", () => OfPair("組", "", $"\ntable X from 組\n  where {c}\n", "sum(X.桁)")),
        ("agg", () => OfPair("組", "", "", $"sum(組.桁 where {c})")),
        ("value", () => OfPair("組", "", $"\nvalue X = sum(組.桁 where {c})\n", "X")),
        ("ask", () => OfPair("組", "", "", $"組 show sum(桁) where {c}")),
        ("pivot", () => OfPair("組", "", $"\npivot X from 組\n  rows 全\n  col s = sum(桁)\n  where {c}\n", "sum(X.s)")),
        ("groups", () => OfPair("組", "", "", $"sum(組 where {c} by 全, sum(桁))")),
        ("if", () => OfPair("組", "", "", $"sum(組.桁 * if({c}, 1, 0))")),
    ];

    // ---- the rows of a compare ----

    // T held against U (u.csv: row 3 of another 値, row 5 not there, a row 9 of its own), as 照: its rows told apart by
    // 印, the 桁 of T's row, and 512 of the row U alone has. With lines more under it, and lines after the book.
    const string Compared = "\ntable U from \"u.csv\"\n  col 時刻 : datetime\n  col 重さ : text\n\ncompare 照 from T with U on 番\n  col 印 = if(桁 is empty, 512, 桁)\n";

    static string OfCompare(string under, string after, string question)
    {
        try
        {
            var wb = new Workbook(Lf(Book) + Compared + (under.Length > 0 ? under.TrimEnd('\n') + "\n" : "") + after, dir);
            // (That the two do not agree is what the compare says, SR401, and no line that is wrong.)
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error && d.Code != "SR401");
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            string said = Ask(wb, question);
            return System.Text.RegularExpressions.Regex.Match(said, @"error (SR\d+)[^:]*: (.*)") is { Success: true } e ? $"{e.Groups[1].Value} {Short(e.Groups[2].Value)}" : said.Length > 200 ? said[..200] : said;
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    static readonly string[] CompareConditions = [
        "state = \"same\"", "state != \"same\"", "state = \"differs\"", "differs has \"値\"", "state has \"only\"", "値 > 1", "U.値 > 1", "U.値 != 値", "U.値 - 値 > 0", "旗", "U.旗", "元 = \"A\"", "U.元 = \"A\"", "元.部 = \"西\"", "種 = \"失\"",
        "値 is empty", "U.値 is empty", "倍 > 2", "印 > 100", "after 札", "before 札", "at 札", "around 札 within 3d", "around 札 within 1 rows", "after 2026-01-02", "時刻 < 2026-01-02", "U.時刻 > 2026-02-02", "時刻.date = 2026-01-01",
        "prev(値) > 2", "changed(元)", "rank(sort 値) <= 3", "cumsum(1) > 2", "count() > 3", "count(照) > 3", "count(T same 元) > 3", "count(照 same 元) > 3", "rank(sort U.値 - 値) = 1", "cumsum(1 sort 番 * -1) <= 2", "値 > avg(値)", "値 > avg(照.値)", "this.値 > 1", "T.値 > 3", "照.値 > 1",
        "true", "any(T where 種 = \"成\" after this same 元)", "any(U where 番 = this.番)", "count(U where 値 > this.値) > 2", "失", "last(T before this).種 = \"失\"",
    ];

    [Fact]
    public void A_condition_keeps_the_same_rows_of_a_compare_wherever_it_stands()
    {
        Tell("conditions of a compare", CompareConditions, PlacesOfCompare);
        Same(CompareConditions, PlacesOfCompare, c => c switch
        {
            // (Empty on the row one of the two alone has: `where` leaves it out; a column of true and false, and `if`, are told. As Untold.)
            "値 > 1" or "U.値 > 1" or "U.値 - 値 > 0" or "倍 > 2" or "時刻 < 2026-01-02" or "U.時刻 > 2026-02-02" or "prev(値) > 2" or "rank(sort 値) <= 3" or "照.値 > 1" => ["col", "if"],
            // (And what is true or false itself, empty there: `if` asks for one of the two.)
            "旗" or "U.旗" or "失" => ["if"],
            // (Of all the rows of the compare, the same on each: of groups it is `having`, and no aggregate of an aggregate. As of T.)
            "count() > 3" => ["pivot", "groups", "if"],
            _ => [],
        },
        // (Rows are counted from a row of the table asked; an average over a column with an empty cell; `this` and a whole
        // column, as of T; and after or before the row U alone has, which has no time, there is nothing to tell.)
        ["around 札 within 1 rows", "値 > avg(値)", "値 > avg(照.値)", "this.値 > 1", "T.値 > 3", "any(T where 種 = \"成\" after this same 元)", "last(T before this).種 = \"失\""]);
    }

    // (What a question of the rows together says: its one number.)
    static string Together(string said) => said.StartsWith("?? 照:", StringComparison.Ordinal) && said.LastIndexOf('|') is > 0 and var at ? said[(at + 1)..].Trim() : said;

    static (string Place, Func<string> Says)[] PlacesOfCompare(string c) =>
    [
        // (Under a compare of its own, which names itself X.)
        ("where", () => OfCompare("", $"\ncompare X from T with U on 番\n  col 印 = if(桁 is empty, 512, 桁)\n  where {c.Replace("照", "X")}\n", "sum(X.印)")),
        ("subset", () => OfCompare($"  subset X where {c}", "", "sum(X.印)")),
        ("col", () => OfCompare($"  col X = {c}", "", "sum(照.印 where X)")),
        ("table", () => OfCompare("", $"\ntable X from 照\n  where {c}\n", "sum(X.印)")),
        ("agg", () => OfCompare("", "", $"sum(照.印 where {c})")),
        ("value", () => OfCompare("", $"\nvalue X = sum(照.印 where {c})\n", "X")),
        ("ask", () => Together(OfCompare("", "", $"照 show sum(印) where {c}"))),
        ("pivot", () => OfCompare("", $"\npivot X from 照\n  rows 全\n  col s = sum(印)\n  where {c}\n", "sum(X.s)")),
        ("groups", () => OfCompare("", "", $"sum(照 where {c} by 全, sum(印))")),
        ("if", () => OfCompare("", "", $"sum(照.印 * if({c}, 1, 0))")),
    ];

    // The rows of a compare asked of each time, and of the rows of the compare as what a time is said by.
    [Fact]
    public void A_time_keeps_the_same_rows_of_a_compare_wherever_it_stands()
    {
        string[] taken = [.. Taken, "first(照)", "last(照)", "first(照 where state = \"differs\")", "照", "(照 where state = \"differs\")", "first(照).時刻", "first(照).U.時刻", "U", "first(U)"];
        Alike("taken of a compare", [.. taken.SelectMany(r => Takers.Select(t => string.Format(t, r))).Distinct()], PlacesOfCompare);
    }

    static readonly string[] CompareOrders = [
        "値", "値 desc", "U.値", "U.値 desc", "U.値 - 値", "state", "state desc, 番 desc", "differs", "元", "元.部", "時刻", "時刻 desc", "U.時刻", "時刻.date", "桁 desc", "番 * -1", "種, 値", "倍", "空", "印", "印 desc",
        "prev(値)", "rank(sort 値)", "count(照 same 元)", "avg(値 same 元)", "値 is empty", "T.値", "照.値", "nonesuch", "at", "this.値", "count(U where 値 > this.値)", "count(U where 値 > this.値) desc, 番",
    ];

    const string CompareLines = "\ncompare X from T with U on 番\n  col 印 = if(桁 is empty, 512, 桁)\n";

    [Fact]
    public void An_order_puts_the_rows_of_a_compare_the_same_way_wherever_it_stands() => Alike("orders of a compare", CompareOrders, o =>
    [
        ("compare", () => OfCompare("", $"{CompareLines}  sort {o.Replace("照", "X")}\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table", () => OfCompare("", $"\ntable X from 照\n  sort {o}\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table of table", () => OfCompare("", $"\ntable P from 照\n  sort {o}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table of compare", () => OfCompare("", $"{CompareLines.Replace("compare X", "compare P")}  sort {o.Replace("照", "P")}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("window", () => OfCompare($"  col i = cumsum(1 sort {o})", "", "sum(照.番 * 10 ^ 照.i)")),
    ],
    o => o switch
    {
        // (The compare by its own name, over the rows `sort` puts in order: SR234, as of any table.)
        "count(照 same 元)" => ["compare", "table of compare", "window"],
        // (Within a window: by one column or formula, of each row, no aggregate; and the table the compare is made from by
        // its name is a whole column there, where a `sort` line reads the row's own. Left so, as of a pair: DESIGN.md §11.445.)
        _ when o.Contains(", ") || o.StartsWith("count(U where", StringComparison.Ordinal) || o == "T.値" => ["window"],
        _ => [],
    });

    // The rows of 元別 (a pivot by 元: A and B of four rows each, C of none), told apart by 札数, a power of two each.
    static readonly string[] PivotConditions = [
        "n > 3", "count() > 3", "max(値) > 5", "sum(値) > 12", "any(where 種 = \"再\")", "count(where 値 > 4) > 1", "元 = \"A\"", "元.部 = \"西\"", "最後 > 2026-02-01T12:00", "終行.番 = 8",
        "n > avg(元別.n)", "n = max(元別.n)", "count(元別) > 2", "count(T) > 7", "count(T same 元) > 3", "値 > 3", "種 = \"失\"", "this.n > 3", "true", "n is empty", "最後 is empty",
        "after 札", "before 札", "during 札", "at 札", "prev(n) is empty", "cumsum(n) > 4", "rank(sort n desc) = 1", "rank(sort n * -1) = 1", "cumsum(1 sort n * 2 - 終行.番) > 1", "countDistinct(種) > 2", "last(値 sort 時刻) > 3", "元別.n > 3", "T.値 > 3",
    ];

    [Fact]
    public void A_condition_keeps_the_same_rows_of_a_pivot_wherever_it_stands() => Same(PivotConditions, PlacesOfPivot,
    c => c switch
    {
        // (Empty on the row of no rows, C: `where` leaves it out; a column of true and false, and `if`, are told. As Untold.)
        "max(値) > 5" or "最後 > 2026-02-01T12:00" or "last(値 sort 時刻) > 3" => ["col", "if"],
        _ => [],
    },
    // (A column of the rows behind a row is of several rows; another pivot's column, and the source's by its name, whole columns.)
    ["値 > 3", "種 = \"失\"", "this.n > 3", "during 札", "元別.n > 3", "T.値 > 3"]);

    static (string Place, Func<string> Says)[] PlacesOfPivot(string c) =>
    [
        ("col", () => Of(dir, "", $"\npivot P from T\n  rows 元\n  col n = count()\n  col 最後 = max(時刻)\n  col 終行 = last(T same 元)\n  col 札数 = 2 ^ cumsum(1)\n  col X = {c}\n", "sum(P.札数 where X)")),
        ("subset", () => Of(dir, "", $"\npivot P from T\n  rows 元\n  col n = count()\n  col 最後 = max(時刻)\n  col 終行 = last(T same 元)\n  col 札数 = 2 ^ cumsum(1)\n  subset X where {c}\n", "sum(X.札数)")),
        ("table", () => Of(dir, "", $"{Tagged}\ntable X from P\n  where {c}\n", "sum(X.札数)")),
        ("agg", () => Of(dir, "", Tagged, $"sum(P.札数 where {c})")),
        ("value", () => Of(dir, "", $"{Tagged}\nvalue X = sum(P.札数 where {c})\n", "X")),
        ("ask", () => Of(dir, "", Tagged, $"P show sum(札数) where {c}")),
        ("groups", () => Of(dir, "", Tagged, $"sum(P where {c} by 元, sum(札数))")),
        ("if", () => Of(dir, "", Tagged, $"sum(P.札数 * if({c}, 1, 0))")),
    ];

    const string Tagged = "\npivot P from T\n  rows 元\n  col n = count()\n  col 最後 = max(時刻)\n  col 終行 = last(T same 元)\n  col 札数 = 2 ^ cumsum(1)\n";

    // The rows of 回 (runs of rows within an hour, by 元): each the rows of its run, told apart by the 桁 they add up to.
    static readonly string[] RunConditions = [
        "count() > 1", "countDistinct(種) > 1", "max(値) > 3", "sum(値) > 4", "末 - 初 > 0s", "初.値 > 1", "末.値 > 2", "元 = \"A\"", "元.部 = \"西\"", "any(where 種 = \"成\")", "count(where 値 > 2) > 0",
        "count(T during this) > 1", "any(T where 種 = \"再\" after this)", "any(T after this same 元)", "after 札", "before 札", "during 札", "at 札", "around 札 within 3d", "初 < 2026-01-02",
        "prev(末) is empty", "prev(末 by 元) is empty", "cumsum(1) > 3", "rank(sort sum(値)) = 1", "rank(sort 末 - 初) = 1", "cumsum(1 sort 初.値 * -1) > 1", "count(回) > 3", "count(回 same 元) > 3", "値 > 1", "種 = \"失\"", "this.元 = \"A\"", "true", "last(値 sort 時刻) > 2", "only(種) = \"失\"",
    ];

    [Fact]
    public void A_condition_keeps_the_same_runs_of_a_pair_wherever_it_stands() => Same(RunConditions, PlacesOfRuns,
    c => [],
    // (A run has no column of one of its rows: the first is `初.値`. A window is put in order by a formula of each row.)
    ["during 札", "rank(sort sum(値)) = 1", "値 > 1", "種 = \"失\"", "this.元 = \"A\""]);

    static (string Place, Func<string> Says)[] PlacesOfRuns(string c) =>
    [
        ("where", () => OfPair("回", "", $"\npair X from T\n  run 初 to 末 gap 1h\n  by 元\n  col 桁計 = sum(桁)\n  where {c}\n", "sum(X.桁計)")),
        ("subset", () => OfPair("回", $"  col 桁計 = sum(桁)\n  subset X where {c}", "", "sum(X.桁計)")),
        ("col", () => OfPair("回", $"  col 桁計 = sum(桁)\n  col X = {c}", "", "sum(回.桁計 where X)")),
        ("table", () => OfPair("回", "  col 桁計 = sum(桁)", $"\ntable X from 回\n  where {c}\n", "sum(X.桁計)")),
        ("agg", () => OfPair("回", "  col 桁計 = sum(桁)", "", $"sum(回.桁計 where {c})")),
        ("value", () => OfPair("回", "  col 桁計 = sum(桁)", $"\nvalue X = sum(回.桁計 where {c})\n", "X")),
        ("ask", () => OfPair("回", "  col 桁計 = sum(桁)", "", $"回 show sum(桁計) where {c}")),
        ("groups", () => OfPair("回", "  col 桁計 = sum(桁)", "", $"sum(回 where {c} by 元, sum(桁計))")),
        ("if", () => OfPair("回", "  col 桁計 = sum(桁)", "", $"sum(回.桁計 * if({c}, 1, 0))")),
    ];

    // Each thing said alike by every place: one answer of them all, or none of any. (Which of the two is not said here:
    // a place that refuses alone, or answers otherwise, is what is looked for.)
    static void Alike(string name, IReadOnlyList<string> of, Func<string, (string Place, Func<string> Says)[]> places, Func<string, string[]>? apart = null)
    {
        Tell(name, of, places);
        var unlike = new string?[of.Count];
        Parallel.For(0, of.Count, i =>
        {
            var told = apart?.Invoke(of[i]) ?? [];
            var said = places(of[i]).Select(p => (p.Place, Says: p.Says())).ToList();
            // (`apart`: the places that do not read it, each for a reason said where they are listed, and say so.)
            if (said.Where(s => !told.Contains(s.Place)).Select(s => Wrong(s.Says) ? "refused" : s.Says).Distinct().Count() == 1
                && said.Where(s => told.Contains(s.Place)).All(s => Wrong(s.Says)) && (told.Length == 0 || said.Any(s => !Wrong(s.Says)))) return;
            unlike[i] = of[i] + "\n" + string.Join("\n", said.GroupBy(s => s.Says).Select(g => $"    [{string.Join(", ", g.Select(s => s.Place))}] {g.Key}"));
        });
        var all = unlike.Where(u => u != null).ToList();
        Assert.True(all.Count == 0, string.Join("\n", all));
    }

    // ---- the groups a condition keeps ----

    // The groups of T by 種 (失: rows 1, 2, 3 and 7; 成: 4 and 5; 再: 6 and 8), told apart by the 桁 of their rows added
    // up, 71, 24 and 160: what is said of a group, `having`, in a question, in an aggregate over the groups, and of the
    // rows of the pivot the groups are. DESIGN.md §11.438.
    static readonly string[] GroupConditions = [
        "count() > 2", "n > 2", "max(値) > 4", "sum(値) > 7", "any(where 元 = \"B\")", "count(where 値 > 4) > 0", "種 = \"失\"", "種 != \"再\"", "countDistinct(元) > 1", "最後 > 2026-02-01T12:00",
        "n > 2 and max(値) > 5", "n > 2 or max(値) > 5", "count() = max(T by 種, count())", "n > avg(T by 種, count())", "count(T) > 7", "count(T same 種) > 2", "値 > 3", "種 = \"失\" and 値 > 3", "true", "after 札", "before 札", "during 札",
        "rank(sort n desc) = 1", "rank(sort s) = 1", "prev(n) is empty", "cumsum(n) > 4", "last(値 sort 時刻) > 3", "only(全) = \"x\"", "T.値 > 3", "this.n > 2", "n is empty", "s > 100", "count() > 境", "any(where 失)", "count(失) > 3",
        "min(時刻) < 札.時刻", "sum(値) / count() > 3", "len(種) = 1", "n in (2, 4)", "not (n > 2)", "avg(値) > avg(T.値)", "max(値) = max(T.値)", "count(where 値 > avg(値)) > 1", "nonesuch > 1", "s > sum(桁) - 1", "count() > 2 and 種 != \"失\"",
    ];

    const string Grouped = "\npivot P from T\n  rows 種\n  col s = sum(桁)\n  col n = count()\n  col 最後 = max(時刻)\n";
    const string Shown = "T show s = sum(桁), n = count(), 最後 = max(時刻) by 種";

    // What a question of groups says of them: the s of the groups it lists, added up.
    static string OfGroupsListed(string after, string question)
    {
        try
        {
            var wb = new Workbook(Lf(Book) + after, dir);
            var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error);
            if (wrong != null) return $"{wrong.Code} {Short(wrong.Message)}".Replace("\n", " ");
            string said = Lf(wb.Query(question));
            if (System.Text.RegularExpressions.Regex.Match(said, @"error (SR\d+)[^:]*: (.*)") is { Success: true } e) return $"{e.Groups[1].Value} {Short(e.Groups[2].Value)}";
            var lines = said.Split('\n');
            int head = Array.FindIndex(lines, l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s+種\s+s\b"));
            if (head < 0) return System.Text.RegularExpressions.Regex.IsMatch(lines[0], @"— (0|no) groups") ? "0" : "?? " + said.Replace("\n", " | ");
            long sum = 0;
            for (int i = head + 1; i < lines.Length && lines[i].StartsWith("  ", StringComparison.Ordinal) && lines[i].Trim().Length > 0; i++)
                if (lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var s, ..] && long.TryParse(s, out long n)) sum += n;
            return $"{sum}";
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return $"EXCEPTION {e.GetType().Name} {Short(e.Message)}"; }
    }

    // (Within an aggregate the groups show nothing by a name: what the names stand for, as `having` reads either.)
    static string Unnamed(string c) => System.Text.RegularExpressions.Regex.Replace(c, @"(?<![\p{L}\p{Nd}_.])(n|s|最後)(?![\p{L}\p{Nd}_(])", m => m.Value switch { "n" => "count()", "s" => "sum(桁)", _ => "max(時刻)" });

    static (string Place, Func<string> Says)[] PlacesOfGroups(string c) =>
    [
        ("ask", () => OfGroupsListed("", $"{Shown} having {c}")),
        ("ask sorted", () => OfGroupsListed("", $"{Shown} having {c} sort s top 5")),
        ("agg", () => Of(dir, "", "", $"sum(T by 種 having {Unnamed(c)}, sum(桁))")),
        ("value", () => Of(dir, "", $"\nvalue X = sum(T by 種 having {Unnamed(c)}, sum(桁))\n", "X")),
        ("col", () => Of(dir, "", $"{Grouped}  col X = {c}\n", "sum(P.s where X)")),
        ("subset", () => Of(dir, "", $"{Grouped}  subset X where {c}\n", "sum(X.s)")),
        ("table", () => Of(dir, "", $"{Grouped}\ntable X from P\n  where {c}\n", "sum(X.s)")),
        ("agg of pivot", () => Of(dir, "", Grouped, $"sum(P.s where {c})")),
        ("ask of pivot", () => System.Text.RegularExpressions.Regex.Match(Of(dir, "", Grouped, $"P show sum(s) where {c}"), @"^\?\? P: .*\|\s*(\S+)$") is { Success: true } m ? m.Groups[1].Value : Of(dir, "", Grouped, $"P show sum(s) where {c}")),
        ("if", () => Of(dir, "", Grouped, $"sum(P.s * if({c}, 1, 0))")),
    ];

    [Fact]
    public void A_condition_keeps_the_same_groups_wherever_it_stands() => Alike("conditions of groups", GroupConditions, PlacesOfGroups, c => c switch
    {
        // (Within a window, no aggregate to put the rows in order by, and the groups within an aggregate have no name
        // for what they show: the seam left of a window's `sort`, DESIGN.md §11.445.)
        "rank(sort n desc) = 1" or "rank(sort s) = 1" => ["agg", "value"],
        _ => [],
    });

    // A row of a pivot is told in time by when it began, the first of the rows it is made of, whatever columns of times
    // the pivot has and in whichever order they are written (it was the first of them: `after 札` was 失 and 再 with
    // `最後` first, and no group with `最初` first); `at` is of the whole time it lasted. So are the groups of a
    // question, whatever it shows, and those within an aggregate. DESIGN.md §11.453.
    [Fact]
    public void A_row_of_a_pivot_is_told_by_when_it_began_whatever_its_columns()
    {
        // 失: rows 1, 2, 3 and 7 (from 01-01 10:00:00 to 02-01); 成: 4 and 5 (01-01 23:59:59 to 01-02); 再: 6 and 8 (from 札, 01-04, to 02-02).
        (string Asked, string Comes)[] told = [
            ("after 札", "0"), ("before 札", "95"), ("at 札", "231"), ("around 札 within 3d", "184"), ("during 2026-01-01 to 2026-01-03", "95"),
            ("after 2026-01-01T12:00", "184"), ("before 2026-01-01T12:00", "71"), ("at 2026-01-01T12:00", "71"), ("after \"t.csv:4\"", "184"),
        ];
        foreach (string columns in new[] { "  col 最後 = max(時刻)\n", "  col 最初 = min(時刻)\n  col 最後 = max(時刻)\n", "  col 最後 = max(時刻)\n  col 最初 = min(時刻)\n", "", "  col 最後 = max(時刻)\n  sort 最後 desc\n" })
        {
            string pivot = $"\npivot P from T\n  rows 種\n  col s = sum(桁)\n{columns}";
            string shown = "T show s = sum(桁)" + string.Concat(System.Text.RegularExpressions.Regex.Matches(columns, @"col (\S+ = \S+)").Select(m => ", " + m.Groups[1].Value)) + " by 種";
            foreach (var (asked, comes) in told)
            {
                Assert.Equal((columns, asked, comes), (columns, asked, Of(dir, "", pivot, $"sum(P.s where {asked})")));
                Assert.Equal((columns, asked, comes), (columns, asked, Of(dir, "", pivot + $"\ntable X from P\n  where {asked}\n", "sum(X.s)")));
                Assert.Equal((columns, asked, comes), (columns, asked, Of(dir, "", pivot + $"  col X = {asked}\n", "sum(P.s where X)")));
                Assert.Equal((columns, asked, comes), (columns, asked, Of(dir, "", "", $"sum(T by 種 having {asked}, sum(桁))")));
                Assert.Equal((columns, asked, comes), (columns, asked, OfGroupsListed("", $"{shown} having {asked}")));
            }
            // (The column is the pivot's own, and not shown: not among its columns, in a question, or in what is wrong.)
            var wb = new Workbook(Lf(Book) + pivot, dir);
            Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
            Assert.DoesNotContain("began", wb.Query("P"));
            Assert.DoesNotContain(wb.FindTable("P")!.Shown, c => c.Name.Contains("began"));
            Assert.Equal("2026-01-01 10:00:00", Ask(wb, "P[\"失\"].time"));
        }
        // (A pivot of rows that have no times: none to tell its rows by, said.)
        Assert.StartsWith("SR216", Of(dir, "", "\npivot P from 部表\n  rows 部\n  col n = count()\n", "sum(P.n where after 札)"));
    }

    // What is said of the groups an aggregate goes over is said by the words written: not by the pivot they are before
    // `having` chooses among them, nor by its column that says which are kept. DESIGN.md §11.452.
    [Fact]
    public void What_is_wrong_with_the_groups_within_an_aggregate_is_said_by_what_was_written()
    {
        foreach (string c in new[] { "during 札", "値 > 3", "T.値 > 3", "nonesuch > 1", "count(失) > 3" })
        {
            string asked = $"sum(T by 種 having {c}, sum(桁))";
            var wb = new Workbook(Lf(Book) + $"\nvalue X = {asked}\n", dir);
            var said = wb.Diagnostics.Where(d => d.Severity == Severity.Error).SelectMany(d => new[] { d.Message, d.Table ?? "", d.Column ?? "" }).ToList();
            Assert.NotEmpty(said);
            said.Add(new Workbook(Lf(Book), dir).Query(asked));
            Assert.Contains(said, s => s.Contains($"`having {c}`"));
            Assert.All(said, s => { Assert.DoesNotContain("keptOfGroups", s); Assert.DoesNotContain("(before having)", s); });
        }
    }

    // The rows of a pair, of its runs and of a pivot asked of each time (`after`, `before`, `at`, `during`, `around` of a
    // row of each kind of table, a time, a place): the same rows wherever the condition stands. A place is the line
    // written there, whichever table is asked: of the rows of a pair it was the row of the pair begun on that line where
    // each row was asked, and the line where the condition was read on the file's rows. DESIGN.md §11.445.
    [Fact]
    public void A_time_keeps_the_same_rows_of_a_pair_and_of_a_pivot_wherever_it_stands()
    {
        string[] all = [.. Taken.SelectMany(r => Takers.Select(t => string.Format(t, r))).Distinct()];
        Alike("taken of a pair", all, PlacesOfPair);
        Alike("taken of runs", all, PlacesOfRuns);
        Alike("taken of a pivot", all, PlacesOfPivot);
        // (The pair's rows begin on lines 2, 3, 4 and 8 of t.csv, the two of B in one second: before line 4, the first two;
        // after it, the last; from it to the next line, the one begun on it.)
        Assert.Equal("3", OfPair("組", "", "", "sum(組.桁 * if(before \"t.csv:4\", 1, 0))"));
        Assert.Equal("3", OfPair("組", "", "", "sum(組.桁 where before \"t.csv:4\")"));
        Assert.Equal("64", OfPair("組", "", "", "sum(組.桁 * if(after \"t.csv:4\", 1, 0))"));
        Assert.Equal("4", OfPair("組", "  col X = during \"t.csv:4\" to next", "", "sum(組.桁 where X)"));
        // (A line no row of the pair begins on is a line as any: it was the row of the pair where there was one.)
        Assert.Equal("7", OfPair("組", "", "", "sum(組.桁 * if(before \"t.csv:5\", 1, 0))"));
        Assert.Equal("7", OfPair("組", "", "", "sum(組.桁 where before \"t.csv:5\")"));
        // (The row of the pair, by itself: after it ended, on line 5.)
        Assert.Equal("64", OfPair("組", "", "", "sum(組.桁 * if(after first(組 where 桁 = 4), 1, 0))"));
        // (Its own name in the moments its `where` ends with is the pair, every row of it.)
        Assert.Equal("7", OfPair("組", "", "\npair X from T\n  start 始 = 種 = \"失\"\n  end 終 = 種 = \"成\"\n  by 元\n  where around first(X) within 3d\n", "sum(X.桁)"));
        Assert.Equal("71", OfPair("組", "", "\npair X from T\n  start 始 = 種 = \"失\"\n  end 終 = 種 = \"成\"\n  by 元\n  where around X within 1 rows\n", "sum(X.桁)"));
    }

    // ---- the order of rows that are times, and of groups ----

    static readonly string[] PairOrders = [
        "始", "始 desc", "終", "終 desc", "終 - 始", "終 - 始 desc", "値", "値 desc", "元", "元 desc, 始 desc", "元.部", "始.date", "終.値", "桁 desc", "番 * -1", "種, 値", "倍", "空",
        "count(T during this)", "count(T during this) desc", "prev(始)", "rank(sort 値)", "count(組 same 元)", "avg(値 same 元)", "終 is empty", "T.値", "組.値", "nonesuch", "at", "this.値", "始.値 desc",
    ];

    const string PairLines = "\npair X from T\n  start 始 = 種 = \"失\"\n  end 終 = 種 = \"成\"\n  by 元\n";

    [Fact]
    public void An_order_puts_the_rows_of_a_pair_the_same_way_wherever_it_stands() => Alike("orders of a pair", PairOrders, o =>
    [
        ("pair", () => OfPair("組", "", $"{PairLines}  sort {o.Replace("組", "X")}\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table", () => OfPair("組", "", $"\ntable X from 組\n  sort {o}\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table of table", () => OfPair("組", "", $"\ntable P from 組\n  sort {o}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("table of pair", () => OfPair("組", "", $"{PairLines.Replace("pair X", "pair P")}  sort {o.Replace("組", "P")}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.番 * 10 ^ X.i)")),
        ("window", () => OfPair("組", $"  col i = cumsum(1 sort {o})", "", "sum(組.番 * 10 ^ 組.i)")),
    ],
    o => o switch
    {
        // (The pair by its own name, over the rows `sort` puts in order: SR234, as of any table.)
        "count(組 same 元)" => ["pair", "table of pair", "window"],
        // (Within a window: by one column or formula, of each row, no aggregate; and the table the pair is made from by its
        // name is a whole column there, where a `sort` line reads the row's own. Left so: DESIGN.md §11.445.)
        _ when o.Contains(", ") || o.StartsWith("count(T during this)") || o == "T.値" => ["window"],
        _ => [],
    });

    static readonly string[] RunOrders = [
        "初", "初 desc", "末", "末 desc", "末 - 初", "末 - 初 desc", "count()", "count() desc", "sum(値)", "sum(値) desc", "max(値) desc, 初", "元", "元 desc, 初 desc", "元.部", "初.値", "末.値 desc", "初.date",
        "桁計", "桁計 desc", "count(T during this)", "prev(初)", "rank(sort 桁計)", "count(回 same 元)", "値", "種", "nonesuch", "at", "countDistinct(種) desc, 初",
    ];

    const string RunLines = "\npair X from T\n  run 初 to 末 gap 1h\n  by 元\n  col 桁計 = sum(桁)\n";

    [Fact]
    public void An_order_puts_the_runs_of_a_pair_the_same_way_wherever_it_stands() => Alike("orders of runs", RunOrders, o =>
    [
        ("pair", () => OfPair("回", "", $"{RunLines}  sort {o.Replace("回", "X")}\n  col i = cumsum(1)\n", "sum(X.桁計 * 1000 ^ X.i)")),
        ("table", () => OfPair("回", "  col 桁計 = sum(桁)", $"\ntable X from 回\n  sort {o}\n  col i = cumsum(1)\n", "sum(X.桁計 * 1000 ^ X.i)")),
        ("table of table", () => OfPair("回", "  col 桁計 = sum(桁)", $"\ntable P from 回\n  sort {o}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.桁計 * 1000 ^ X.i)")),
        ("table of pair", () => OfPair("回", "", $"{RunLines.Replace("pair X", "pair P")}  sort {o.Replace("回", "P")}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.桁計 * 1000 ^ X.i)")),
        ("window", () => OfPair("回", $"  col 桁計 = sum(桁)\n  col i = cumsum(1 sort {o})", "", "sum(回.桁計 * 1000 ^ 回.i)")),
    ],
    o => o switch
    {
        "count(回 same 元)" => ["pair", "table of pair", "window"],
        // (What a run adds up of its rows: the pair's own `sort` reads it, a table made from the pair and a window do
        // not. Left so: DESIGN.md §11.445.)
        _ when System.Text.RegularExpressions.Regex.IsMatch(o, @"^(count|sum|max|countDistinct)\((値|種)?\)") => ["table", "table of table", "window"],
        _ when o.Contains(", ") || o.StartsWith("count(T during this)") => ["window"],
        _ => [],
    });

    static readonly string[] PivotOrders = [
        "n", "n desc", "最後", "最後 desc", "元", "元 desc", "元.部", "元.部, n desc", "count()", "count() desc", "max(値)", "max(値) desc", "sum(値) desc", "終行.番", "終行.時刻 desc", "n * -1",
        "count(T same 元)", "prev(n)", "rank(sort n)", "avg(P.n)", "値", "種", "nonesuch", "at", "countDistinct(種) desc, 元", "last(値 sort 時刻)", "n is empty", "札 desc",
    ];

    [Fact]
    public void An_order_puts_the_rows_of_a_pivot_the_same_way_wherever_it_stands() => Alike("orders of a pivot", PivotOrders, o =>
    [
        ("pivot", () => Of(dir, "", $"{Named}  sort {o}\n  col i = cumsum(1)\n", "sum(P.札 * 10 ^ P.i)")),
        ("table", () => Of(dir, "", $"{Named}\ntable X from P\n  sort {o}\n  col i = cumsum(1)\n", "sum(X.札 * 10 ^ X.i)")),
        ("table of table", () => Of(dir, "", $"{Named}\ntable Q from P\n  sort {o}\n\ntable X from Q\n  col i = cumsum(1)\n", "sum(X.札 * 10 ^ X.i)")),
        ("table of pivot", () => Of(dir, "", $"{Named}  sort {o}\n\ntable X from P\n  col i = cumsum(1)\n", "sum(X.札 * 10 ^ X.i)")),
        ("window", () => Of(dir, "", $"{Named}  col i = cumsum(1 sort {o})\n", "sum(P.札 * 10 ^ P.i)")),
    ],
    o => o switch
    {
        // (What a group adds up of its rows, and what goes along the groups by an order of its own: the pivot's own `sort`
        // reads it, a table made from the pivot and a window do not. Left so: DESIGN.md §11.445.)
        _ when System.Text.RegularExpressions.Regex.IsMatch(o, @"^(count|sum|max|countDistinct)\((値|種)?\)|^rank\(|^last\(") => ["table", "table of table", "window"],
        _ when o.Contains(", ") || o is "count(T same 元)" or "avg(P.n)" => ["window"],
        _ => [],
    });

    // (The rows of the pivot told apart by 札, of what each is and not of where it stands: A 1, B 2, C 4.)
    const string Named = "\npivot P from T\n  rows 元\n  col n = count()\n  col 最後 = max(時刻)\n  col 終行 = last(T same 元)\n  col 札 = if(元 = \"A\", 1, 元 = \"B\", 2, 4)\n";

    // A `where` that reads nothing of a row, only adds all of them up, keeps all or none: it is of the groups (`having`).
    [Fact]
    public void A_where_of_no_row_is_said()
    {
        Assert.StartsWith("SR216", Of(dir, "", "\npivot X from T\n  rows 元\n  col n = count()\n  where count() > 3\n", "1"));
        Assert.Contains("having", new Workbook(Lf(Book), dir).Query("T show n = count() by 元 where count() > 3"));
        Assert.Equal("255", Of(dir, "", "", "T show sum(桁) where count(T where 種 = \"再\") > 1"));
    }

    // What a formula comes to does not turn on what else the book writes: each of these alone in the book, and all of
    // them in one book (in this order and the other way round), say the same. What a chunk remembers is kept by words,
    // and words the parser reads with more than is written (`all`'s "not", `changed`'s "that has a value") were the
    // words of another formula: whichever was worked out first gave the other its rows. DESIGN.md §11.447, §11.448.
    static readonly string[] ColumnsBeside = [
        "prev(空 where 旗)", "changed(空 where 旗)", "next(空 where 旗)", "prev(空 where 旗 and 空 is not empty)", "cumsum(1 where 旗)", "changed(旗)", "prev(値 where 旗)", "changed(空)", "prev(番 where 空 is not empty)",
        "changed(空 where 旗 by 元)", "changed(値 where 旗)", "changed(番 where 旗)", "prev(空 where 旗 by 元)", "runs(時刻 gap 1h where 旗)", "runStart(時刻 gap 1h where 旗)", "count(where 旗)", "avg(値 where 旗 sort 番 last 2)",
        "count(T where 種 = \"失\")", "all(T, 種 = \"失\")", "any(T where 種 = \"失\")", "all(T where 旗, 種 = \"失\")", "count(T where 旗 and 種 = \"失\")",
        "count(T where 値 > this.値)", "count(T where 値 > this.値 and 旗)", "all(T where 値 > this.値, 旗)", "any(T where 種 = \"成\" after this.時刻 same 元)", "first(T where 種 = \"成\" after this.時刻 same 元).番", "count(T after this.時刻)",
        "count(T where 旗 after this.時刻)", "all(T after this.時刻, 旗)", "all(T where 元 = this.元, 旗)", "count(T where 元 = this.元 and 旗)", "count(T where 元 = this.元 and not 旗)", "sum(値 same 元)", "sum(値 where 旗 same 元)",
        "count(T where 旗 same 元)", "all(失, 旗)", "count(失 where 旗)", "last(T where 旗 before this.時刻).番", "count(組 at this.時刻)", "all(組 at this.時刻, 元 = \"B\")", "count(組 where 元 = \"B\" at this.時刻)", "all(T, 旗)", "count(T where 旗)", "count(T where not 旗)",
    ];

    static readonly string[] GroupsBeside = [
        "count(where 種 = \"失\")", "all(where true, 種 = \"失\")", "any(where 種 = \"失\")", "sum(桁 where 種 = \"失\")", "all(where 旗, 種 = \"失\")", "count(where 旗 and 種 = \"失\")", "sum(桁 where 旗)", "count(where 旗)", "all(where true, 旗)", "any(where 旗)",
        "max(値 where 種 = \"失\")", "count(where not 旗)", "all(桁, 種 = \"失\")", "count(桁 where 種 = \"失\")", "all(値, 旗)", "sum(値 where 旗)", "avg(値 where 旗)", "countDistinct(種 where 旗)",
        "count(where 旗 after 札)", "all(where after 札, 旗)", "sum(桁 where 旗 after 札)", "all(桁 where after 札, 旗)", "all(桁, 旗)", "min(値 where 旗)", "max(値 where not 旗)", "all(値, not 旗)", "count(値 where 旗)", "count(値 where not 旗)", "sum(桁 where changed(空))", "all(桁, changed(空))",
    ];

    static readonly string[] ValuesBeside = [
        "count(T where 種 = \"失\")", "all(T, 種 = \"失\")", "any(T where 種 = \"失\")", "sum(T.桁 where 種 = \"失\")", "first(T where 種 = \"失\").番", "all(T where 旗, 種 = \"失\")", "count(T where 旗 and 種 = \"失\")", "all(T, 旗)", "count(T where 旗)",
        "count(T where not 旗)", "all(失, 旗)", "count(失 where 旗)", "any(T where changed(空))", "count(T where changed(空 where 旗))", "count(T where prev(空 where 旗) is not empty)", "count(T where 全 = \"x\")", "all(T, 全 = \"x\")",
        "count(T where 旗 after 札)", "all(T after 札, 旗)", "count(T where not 旗 after 札)", "any(T where 旗 after 札)", "count(組 where 元 = \"B\")", "all(組, 元 = \"B\")", "count(回 where 元 = \"B\")", "all(回, 元 = \"B\")", "all(元別, n > 3)", "count(元別 where n > 3)",
        "sum(元別.n where n > 3)", "all(T, changed(空))", "count(T where changed(空))", "countDistinct(T.種 where 旗)", "median(T.値 where 旗)", "all(T, 値 > 境)", "count(T where 値 > 境)", "all(T.値, 旗)", "sum(T.値 where 旗)", "all(失.値, 旗)", "sum(失.値 where 旗)",
    ];

    [Fact]
    public void What_a_formula_comes_to_does_not_turn_on_what_is_written_beside_it()
    {
        var differing = new List<string>();
        // Where a formula is written, the word before its colon, and what tells its answer: a column of T (T), of the
        // pair (組), of the pair of runs (回), of a pivot of T (群), of a pivot of the pair (組群), of a table of some rows
        // of T (絞); a value (値); a question, written nowhere and asked of the book (問); and a condition, as a subset
        // of T (条), as the `where` of a table from T (表), as a check of each row of T (検) or of the book (験), as what
        // marks rows of T (印), as what leaves cells of T out (除), as what begins (始) or ends (終) a row of a pair, and as
        // the rows a fit is of (線). Where the book compares: a column of the rows of T held against U's (照). Where it
        // uses another book: a column of the table that book reads (借), a value of that book (借値), and a column of a
        // pivot this book makes of that table (借群).
        static (string Line, Func<Workbook, string> Says) Written(string kind, string n, string f)
        {
            Func<Workbook, string> Asked(string question) => wb => Lf(wb.Query(question));
            Func<Workbook, string> Checked(string? table) => wb => wb.Checks.FirstOrDefault(c => c.Table == table && c.Decl.Formula.Text.Trim() == f) is { } c
                ? $"{(c.Passed ? "holds" : "fails")}: of {c.Rows}, {c.Failed} fail ({string.Join(",", c.FailedRows)}), {c.NotEvaluated} untold" : "error SR: no such check";
            return kind switch
            {
                "T" or "組" or "回" or "群" or "組群" or "絞" or "照" or "借" or "借群" => ($"  col {n} = {f}\n", Asked($"{kind} show {n}")),
                "値" or "借値" => ($"value {n} = {f}\n", Asked(n)),
                "線" => ($"\nfit {n} from T\n  y 値\n  x 番\n  where {f}\n", Asked($"{n}.slope")),
                "問" => ("", Asked(f)),
                "条" => ($"  subset {n} where {f}\n", Asked($"sum(T.桁 where {n})")),
                "表" => ($"\ntable {n} from T\n  where {f}\n", Asked($"sum({n}.桁)")),
                "検" => ($"  check {f}\n", Checked("T")),
                "験" => ($"check {f}\n", Checked(null)),
                "印" => ($"  mark where {f}\n", Asked("T show 番 marked")),
                "除" => ($"  exclude 重さ where {f} \"left out\"\n", Asked("T show 番 where 重さ is empty")),
                "始" => ($"\npair {n} from T\n  start 始 = {f}\n  end 終 = 種 = \"成\"\n", Asked($"{n} show 始.番, 終.番")),
                "終" => ($"\npair {n} from T\n  start 始 = 種 = \"失\"\n  end 終 = {f}\n", Asked($"{n} show 始.番, 終.番")),
                _ => throw new ArgumentException(kind),
            };
        }
        // (`compares`: the book holds T against U, as 照. `uses`: the book uses another, which reads T's file as 借; the
        // line that uses it stands first where what is written first is of that book, and last where it is not.)
        void Beside(string place, string[] items, bool compares = false, bool uses = false)
        {
            var kinds = items.Select(item => item[..item.IndexOf(": ", StringComparison.Ordinal)]).ToArray();
            var formulas = items.Select(item => item[(item.IndexOf(": ", StringComparison.Ordinal) + 2)..]).ToArray();
            string Said(Workbook wb, int i) => Written(kinds[i], $"c{i}", formulas[i]).Says(wb);
            // (The marks of a table are one set of rows, and so are the cells left out of a column: one of each in a book.)
            List<int> OneOfEach(IEnumerable<int> which)
            {
                var once = new HashSet<string>();
                return [.. which.Where(i => kinds[i] is not ("印" or "除") || once.Add(kinds[i]))];
            }
            Workbook With(List<int> which)
            {
                // (In the order given, where they are written: the columns of a table are worked out in the order of its lines.)
                string Lines(params string[] of) => string.Concat(which.Where(i => of.Contains(kinds[i])).Select(i => Written(kinds[i], $"c{i}", formulas[i]).Line));
                string Block(string kind, string head) => Lines(kind) is { Length: > 0 } cols ? head + cols : "";
                string book = Lf(Book).Replace("  subset 失 where", Lines("T", "条", "検", "印", "除") + "  subset 失 where").Replace("  by 元\n\npair 回", "  by 元\n" + Lines("組") + "\npair 回")
                    .Replace("  by 元\n\npivot 元別", "  by 元\n" + Lines("回") + "\npivot 元別")
                    + "\n" + Lines("値", "験") + Lines("表", "始", "終", "線") + Block("群", "\npivot 群 from T\n  rows 元\n") + Block("絞", "\ntable 絞 from T\n  where 値 > 1\n") + Block("組群", "\npivot 組群 from 組\n  rows 元\n")
                    + (compares ? "\ntable U from \"u.csv\"\n  col 時刻 : datetime\n  col 重さ : text\n\ncompare 照 from T with U on 番\n" + Lines("照") : "") + Block("借群", "\npivot 借群 from 借\n  rows 元\n");
                if (!uses) return new Workbook(book, dir);
                string used = "table 借 from \"t.csv\"\n  col 時刻 : datetime\n  col 重さ : text\n" + Lines("借") + "\n" + Lines("借値");
                bool first = which.Count > 0 && kinds[which[0]] is "借" or "借値";
                return new Workbook(first ? "use \"借.soro\"\n" + book : book + "\nuse \"借.soro\"\n", dir, new BookSources { OpenBooks = p => Path.GetFileName(p) == "借.soro" ? used : null });
            }
            // (Each is a formula the book reads and can tell, alone: what is wrong of itself is not what is looked at here,
            // and a line that is not read would leave the others beside nothing.)
            var alone = new string[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                var wb = With([i]);
                // (A check that does not hold is an answer, not a line that is wrong.)
                var wrong = wb.Diagnostics.FirstOrDefault(d => d.Severity == Severity.Error && !(kinds[i] is "検" or "験" && d.Message.StartsWith("check ", StringComparison.Ordinal))
                    // (Nor is what a compare says of two tables that do not agree.)
                    && !(compares && d.Code == "SR401"));
                Assert.True(wrong == null, $"{place}: {items[i]}: {wrong?.Message}");
                alone[i] = Said(wb, i);
                Assert.False(alone[i].Contains("error SR", StringComparison.Ordinal) || alone[i].Contains("has no column", StringComparison.Ordinal), $"{place}: {items[i]}: {alone[i]}");
            }
            if (Environment.GetEnvironmentVariable("SORO_MEANING_OUT") is { Length: > 0 } dump) File.AppendAllLines(Path.Combine(dump, "alone.txt"), items.Select((item, i) => $"{place}: {item} => {alone[i].Replace("\n", " | ")}"));
            void Same(Workbook wb, int i, string beside)
            {
                if (Said(wb, i) is var said && said != alone[i]) differing.Add($"{place}: {items[i]}{beside}\n  alone:  {alone[i].Replace("\n", " | ")}\n  beside: {said.Replace("\n", " | ")}");
            }
            // (All in one book, written and asked in this order and the other way round: the first asked of a book opened
            // anew is the first worked out.)
            foreach (var order in new[] { Enumerable.Range(0, items.Length), Enumerable.Range(0, items.Length).Reverse() })
            {
                var written = OneOfEach(order);
                var all = With(written);
                foreach (int i in written) Same(all, i, "");
            }
            // (And two by two, where one of many may be hidden by a third worked out before both: the one written first
            // is worked out first, a question by being asked, and the other is the one looked at.)
            for (int i = 0; i < items.Length; i++)
                for (int j = 0; j < items.Length; j++)
                {
                    if (i == j || OneOfEach([j, i]) is not { Count: 2 } both) continue;
                    var two = With(both);
                    if (kinds[j] == "問") Said(two, j);
                    Same(two, i, $" after {items[j]}");
                }
        }
        Beside("a column of T", [.. ColumnsBeside.Select(f => "T: " + f)]);
        Beside("a column of a pivot", [.. GroupsBeside.Select(f => "群: " + f)]);
        Beside("a value", [.. ValuesBeside.Select(f => "値: " + f)]);
        Beside("a column of a pair", [.. PairsBeside.Select(f => "組: " + f), .. PairGroupsBeside.Select(f => "組群: " + f)]);
        Beside("a column of a table of some rows", [.. KeptBesideThem.Select(f => "絞: " + f)]);
        // (One condition in every place that takes one, and counted, and asked of every row.)
        Beside("one condition", [.. ConditionsBeside.SelectMany(c => new[] { $"条: {c}", $"表: {c}", $"値: count(T where {c})", $"値: all(T, {c})", $"値: sum(T.桁 where {c})", $"群: count(where {c})", $"群: all(桁, {c})", $"群: sum(桁 where {c})" })]);
        Beside("one condition, further", [.. FurtherBeside.SelectMany(c => (string[])[$"条: {c}", $"検: {c}", $"験: all(T, {c})", $"験: count(T where {c}) > 2", $"印: {c}", .. (c.StartsWith("changed", StringComparison.Ordinal) ? Array.Empty<string>() : [$"除: {c}"]), $"始: {c}", $"終: {c}", $"値: count(T where {c})", $"値: all(T, {c})"])]);
        Beside("a column of the runs", [.. RunsBeside.Select(f => "回: " + f)]);
        Beside("a question", [.. QuestionsBeside.Select(f => "問: " + f), "値: count(T where 旗)", "値: all(T, 旗)", "T: changed(旗)", "T: prev(値 where 旗)", "群: all(桁, 旗)", "群: sum(桁 where 旗)", "条: 旗"]);
        Beside("a column of a compare", [.. ComparedBeside.Select(f => "照: " + f), "値: count(照 where 旗)", "値: all(照, 旗)", "値: count(U where 旗)", "値: all(U, 旗)", "値: sum(照.桁 where 旗)", "T: changed(旗)", "T: prev(値 where 旗)"], compares: true);
        Beside("the rows a fit is of", [.. FitBeside.SelectMany(c => new[] { $"線: {c}", $"値: count(T where {c})", $"値: all(T, {c})", $"条: {c}", $"群: sum(桁 where {c})", $"群: all(桁, {c})" })]);
        Beside("a book that is used", [.. UsedBeside], uses: true);
        if (Environment.GetEnvironmentVariable("SORO_MEANING_OUT") is { Length: > 0 } to) File.WriteAllLines(Path.Combine(to, "beside.txt"), differing);
        Assert.True(differing.Count == 0, $"{differing.Count} differ:\n" + string.Join("\n", differing.Take(12)));
    }

    static readonly string[] PairsBeside = [
        "count(T during this)", "all(T during this, 旗)", "count(T where 旗 during this)", "count(T where not 旗 during this)", "any(T where 旗 during this)", "sum(T.桁 where 旗 during this)", "changed(元)", "prev(元 where 元 = \"B\")",
        "changed(元 where 元 = \"B\")", "count(組 where 元 = \"B\")", "all(組, 元 = \"B\")", "all(T, 旗)", "count(T where 旗)", "any(T where 旗 after this.始)", "all(T after this.始, 旗)", "count(T where 旗 after this.始)", "count(T where not 旗 after this.始)",
    ];

    static readonly string[] PairGroupsBeside = ["count(where 終 is empty)", "all(where true, 終 is empty)", "count(where 終 is not empty)", "any(where 終 is empty)", "count()"];

    static readonly string[] KeptBesideThem = [
        "prev(空 where 旗)", "changed(旗)", "changed(空 where 旗)", "prev(値 where 旗)", "changed(値 where 旗)", "cumsum(1 where 旗)", "count(where 旗)", "count(絞 where 旗)", "all(絞, 旗)", "sum(絞.桁 where 旗)", "all(絞.桁, 旗)",
        "count(T where 旗)", "all(T, 旗)", "count(絞 where 値 > 1)", "all(絞, 値 > 1)", "all(T, 値 > 1)", "count(T where 値 > 1)", "count(絞 where 値 > this.値 and 旗)", "all(絞 where 値 > this.値, 旗)",
    ];

    static readonly string[] FurtherBeside = ["旗", "種 = \"失\"", "changed(空)", "changed(旗)"];

    static readonly string[] RunsBeside = [
        "count()", "count(where 旗)", "all(where true, 旗)", "sum(桁 where 旗)", "all(桁, 旗)", "max(値 where 旗)", "count(T where 旗)", "all(T, 旗)", "count(T where 旗 during this)", "all(T during this, 旗)", "count(where not 旗)", "any(where 旗)",
    ];

    static readonly string[] QuestionsBeside = [
        "T show n = count(where 旗) by 元", "T show n = all(where true, 旗) by 元", "T show s = sum(桁 where 旗) by 元", "T show a = all(桁, 旗) by 元", "count(T where 旗)", "all(T, 旗)", "sum(T.桁 where 旗)", "T show 番 where 旗", "T show 番 where not 旗",
        "T show 番 where changed(旗)", "T show p = prev(値 where 旗)", "T show c = changed(旗)", "T show c = changed(空 where 旗)", "T show p = prev(空 where 旗)", "sum(T by 元, count(where 旗))", "sum(T by 元, sum(桁 where 旗))", "T show n = count(where 旗) by 元 having all(where true, 旗)",
        "T show n = count() by 元 having count(where 旗) > 2", "T show 番, 値 where 旗 top 2", "T show 番 where 旗 marked",
    ];

    static readonly string[] ComparedBeside = [
        "count(照 where 旗)", "all(照, 旗)", "sum(照.桁 where 旗)", "all(照.桁, 旗)", "count(照 where state = \"differs\")", "all(照, state = \"differs\")", "changed(旗)", "prev(値 where 旗)", "changed(値 where 旗)",
        "count(T where 旗)", "all(T, 旗)", "count(U where 旗)", "all(U, 旗)", "count(where 旗)", "count(U where 番 = this.番 and 旗)", "all(U where 番 = this.番, 旗)", "count(照 where U.旗)", "all(照, U.旗)",
    ];

    static readonly string[] FitBeside = ["旗", "種 = \"失\"", "値 > 1", "空 is not empty", "not 旗"];

    static readonly string[] UsedBeside = [
        "借: changed(旗)", "借: prev(値 where 旗)", "借: changed(空 where 旗)", "借: count(借 where 旗)", "借: all(借, 旗)", "借: count(where 旗)", "借値: count(借 where 旗)", "借値: all(借, 旗)", "借値: sum(借.桁 where 旗)",
        "値: count(借 where 旗)", "値: all(借, 旗)", "値: sum(借.桁 where 旗)", "値: all(借.桁, 旗)", "値: count(借 where changed(旗))", "借群: all(桁, 旗)", "借群: sum(桁 where 旗)", "借群: count(where 旗)", "借群: all(where true, 旗)",
        "値: count(T where 旗)", "値: all(T, 旗)", "T: changed(旗)", "T: prev(値 where 旗)",
    ];

    static readonly string[] ConditionsBeside = ["旗", "種 = \"失\"", "値 > 1", "changed(空)", "空 is not empty", "値 > 境", "changed(旗)"];
}
