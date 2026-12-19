using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 85th trial (DESIGN.md §11.339): a product's setup logs, a file to each run. A sort written as what a name shows
/// says the name; two counts of as many different things of different rows are said to be no claim that they are the
/// same ones (SR282); `hex` taken for a type says hex(…); `!=` takes an empty cell, as the handbook now says; and the
/// overview says how far apart the bursts of a writer that writes in bursts are.
/// </summary>
public class EightyFifthTimeTests
{
    // Two runs, a file each; the first line of each says the version, every fifth line is an error.
    static string Folder()
    {
        var dir = TestDirs.New();
        var start = new DateTime(2026, 10, 24, 2, 39, 30);
        for (int run = 0; run < 2; run++)
        {
            var t = start.AddMinutes(run * 10);
            var sb = new StringBuilder();
            for (int i = 0; i < 20; i++)
            {
                string said = i == 0 ? $"agent ODSP_Sync_Client/26.{200 + run}.0001" : i % 5 == 0 ? "!ERROR! (0x80070005) Failed" : $"step {i}";
                sb.Append(FormattableString.Invariant($"{t:MM/dd/yyyy HH:mm:ss.fff} Setup: {said}\r\n"));
                t = t.AddSeconds(5);
            }
            File.WriteAllText(Path.Combine(dir, $"Update_{start.AddMinutes(run * 10):yyyy-MM-dd_HHmmss}.log"), sb.ToString());
        }
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n"
        + "  level \"!ERROR!\" Error\n  col 元 = stem()\n  col 版 = match(内容, \"ODSP_Sync_Client/([\\d.]+)\")\n  hidden col エラー = 重さ = \"Error\"\n";

    static string Answer(Workbook wb, string asked) => wb.Query(asked).Split("=> ")[^1].Trim();

    // r85: `show n = count(), … sort count() desc` was refused with the names shown, and the one meant was not said.
    [Fact]
    public void A_sort_written_as_what_a_name_shows_says_the_name()
    {
        var wb = new Workbook(Read, Folder());
        var said = wb.Query("logs show n = count(), m = countDistinct(元) by 発信 sort count() desc");
        Assert.Contains("`count()` is shown as `n`: sort n desc", said);
        Assert.Contains("is shown as `m`: sort m", wb.Query("logs show n = count(), m = countDistinct(元) by 発信 sort countDistinct( 元 )"));
        // What is shown by no name of it: the names, as before.
        Assert.Contains("sort names what is shown (発信, n)", wb.Query("logs show n = count() by 発信 sort max(時刻)"));
    }

    // r85: "each StandaloneUpdate run fails to copy" was claimed as two counts of files, which hold of as many files and
    // not the same ones.
    [Fact]
    public void Two_counts_of_as_many_things_of_other_rows_are_said_to_be_no_claim_of_the_same_ones()
    {
        string read = Read + "  col 種類 = leftOf(stem(), \"_\")\n";
        // Of a kind of file (a condition of every row of the file or of none): both conditions on one side.
        var wb = new Workbook(read + "check 毎回 \"each Update run has an error\" countDistinct(logs.元 where エラー) = countDistinct(logs.元 where 種類 = \"Update\")\n", Folder());
        var said = Assert.Single(wb.Diagnostics, d => d.Code == "SR282").Message;
        Assert.Contains("not the same ones", said);
        Assert.Contains("countDistinct(logs.元 where 種類 = \"Update\" and エラー) = countDistinct(logs.元 where 種類 = \"Update\")", said);
        Assert.Equal(Telling.Less, wb.Checks[0].Tells);
        // Of some rows of the file only (the line that says the version is not the error): a pivot of the files, for
        // the two conditions on one side would hold of no row.
        var rows = new Workbook(read + "check countDistinct(logs.元 where エラー) = countDistinct(logs.元 where 版 is not empty)\n", Folder());
        var pivot = Assert.Single(rows.Diagnostics, d => d.Code == "SR282").Message;
        Assert.Contains("`pivot 各 from logs` with `rows 元`, `col あり = count(where 版 is not empty)` and `col 該当 = count(where エラー)`, and `check all(各 where あり > 0, 該当 > 0)`", pivot);
        var written = new Workbook(read + "pivot 各 from logs\n  rows 元\n  col あり = count(where 版 is not empty)\n  col 該当 = count(where エラー)\ncheck all(各 where あり > 0, 該当 > 0)\n", Folder());
        Assert.DoesNotContain(written.Diagnostics, d => d.Severity != Severity.Info);
        Assert.Equal(0, written.Checks[0].Failed);
        // A claim of a page, likewise.
        var page = new Workbook(read, Folder());
        Assert.Contains("✓?", page.Embed("{{ check countDistinct(logs.元 where エラー) = countDistinct(logs.元 where 種類 = \"Update\") }}"));
        // What it is meant to be, nothing said.
        foreach (var strong in new[]
        {
            "check countDistinct(logs.元 where 種類 = \"Update\" and エラー) = countDistinct(logs.元 where 種類 = \"Update\")\n",
            "check countDistinct(logs.元 where エラー) = countDistinct(logs.元)\n",
            "check countDistinct(logs.元 where エラー) = 2\n",
        })
        {
            var held = new Workbook(read + strong, Folder());
            Assert.DoesNotContain(held.Diagnostics, d => d.Code == "SR282" || d.Severity == Severity.Error);
        }
        // An `or` beside another condition keeps its brackets in what is said.
        var or = new Workbook(read + "check countDistinct(logs.元 where エラー or 内容 has \"step 3\") = countDistinct(logs.元 where 種類 = \"Update\")\n", Folder());
        Assert.Contains(or.Diagnostics, d => d.Code == "SR282" && d.Message.Contains("where 種類 = \"Update\" and (エラー or 内容 has \"step 3\"))"));
    }

    // r85: `col コード : hex = match(…)` was written for a code in hex, and was refused as no type with the types listed.
    [Fact]
    public void Hex_taken_for_a_type_says_how_a_code_in_hex_is_read()
    {
        var wb = new Workbook(Read + "  col コード : hex = match(内容, \"\\((0x\\w+)\\)\")\n", Folder());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR218" && d.Message.Contains("hex(コード) is its number"));
        var ok = new Workbook(Read + "  col コード = match(内容, \"\\((0x\\w+)\\)\")\n", Folder());
        Assert.Equal("6", Answer(ok, "count(logs where hex(コード) = 0x80070005)"));
    }

    // r85: whether `!=` takes an empty cell was not known, and `is not empty` was put before it to be sure. It does take
    // it (the handbook said a row with an empty cell is never chosen): `A != x` is every row `A = x` is not.
    [Fact]
    public void Not_equal_takes_an_empty_cell()
    {
        var wb = new Workbook(Read, Folder());
        Assert.Equal("40", Answer(wb, "count(logs where 版 != \"none\")"));
        Assert.Equal("2", Answer(wb, "count(logs where 版 is not empty and 版 != \"none\")"));
        Assert.Equal("38", Answer(wb, "count(logs where 版 not in (\"26.200.0001\", \"26.201.0001\"))"));
        // An order says nothing of it.
        Assert.Equal("1", Answer(wb, "count(logs where 版 > \"26.200.0001\")"));
    }

    // r85: a writer woken every twelve hours that writes for a few seconds was "at once" with 263 silences, and a day
    // without it was read as something that happened.
    [Fact]
    public void The_overview_says_how_far_apart_the_bursts_of_a_writer_are()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        var t = new DateTime(2026, 10, 1, 2, 0, 0);
        for (int burst = 0; burst < 8; burst++)
        {
            var at = t.AddHours(12 * burst);
            for (int i = 0; i < 6; i++) sb.Append(FormattableString.Invariant($"{at.AddMilliseconds(i):MM/dd/yyyy HH:mm:ss.fff} {(i % 2 == 0 ? "Waker" : "Sender")}: step {burst * 6 + i} of the run at {at:HH:mm}\r\n"));
        }
        File.WriteAllText(Path.Combine(dir, "Update_1.log"), sb.ToString());
        var wb = new Workbook("table logs from \"*.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n", dir);
        var said = wb.Query("logs overview");
        Assert.Contains("2ms, bursts 12h apart", said);
        Assert.Contains("bursts … apart:", said);
        // A writer of a steady rhythm is said as before.
        var steady = new Workbook(Read, Folder()).Query("logs overview");
        Assert.DoesNotContain("bursts", steady);
    }
}
