using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 97th trial (DESIGN.md §11.360): a product's setup logs, a file to each run. A mark found after a formula of a
/// row, not a name, in another file is said beside it as one after a mark; `{{ only(…) }}` is a claim of the sentence
/// it stands in; a question says which rows by `where` and `around` in either order, and `top` after `around` is said
/// with what to write; `and` and `or` without brackets are said of a question whose condition has a `by` in brackets;
/// a sentence that counts rows by a condition and quotes one row picked without it, not one of them, is said (SR300).
/// </summary>
public class NinetySeventhTimeTests
{
    // Two runs at once, Install's and Update's, each a file. Install fails a download at 02:39:40; Update ends one well at
    // 02:39:45, and Install itself at 02:39:50.
    static string Folder()
    {
        var dir = TestDirs.New();
        void Log(string name, params (int At, string Said)[] lines)
        {
            var sb = new StringBuilder();
            foreach (var (at, said) in lines)
                sb.Append(FormattableString.Invariant($"{new DateTime(2026, 10, 24, 2, 39, 0).AddSeconds(at):MM/dd/yyyy HH:mm:ss.fff} WebClient: {said}\r\n"));
            File.WriteAllText(Path.Combine(dir, name), sb.ToString());
        }
        Log("Install_1.log", (30, "using BITS"), (40, "!WARNING! Download error 'Ring'"), (50, "OnStopBinding(), hr=0x00000000"), (55, "!ERROR! Failed to copy"));
        Log("Update_1.log", (31, "using BITS"), (45, "OnStopBinding(), hr=0x00000000"), (56, "!ERROR! Failed to copy"));
        Log("StandaloneUpdate_1.log", (57, "using URLMon"), (58, "!ERROR! Failed to copy"));
        return dir;
    }

    const string Read = "table logs from \"*_*.log\"\n  filename \"{種類}_{番:int}.log\"\n  format \"{時刻:datetime MM/dd/yyyy HH:mm:ss.fff} {発信}: {内容}\"\n"
        + "  level \"!ERROR!\" Error, \"!WARNING!\" Warn\n  col 元 = file()\n  sort 時刻\n  subset 失敗 where 内容 has \"Download error\"\n  subset 写せない where 内容 has \"Failed to copy\"\n";

    // r97: `mark 回復 = first(… after last(DL失敗))` took a line of Update's log for the recovery of a failure in Install's,
    // and the answer said only where the mark was: the note of §11.357 was of a mark after a mark by its name.
    [Fact]
    public void A_mark_found_after_a_formula_of_a_row_in_another_file_is_said_beside_it()
    {
        var said = TextReport.Render(new Workbook(Read + "mark 復帰 = first(logs where 内容 has \"OnStopBinding\" after last(失敗))\n", Folder()))
            .Split('\n').Single(l => l.StartsWith("mark 復帰 ", StringComparison.Ordinal));
        Assert.Contains("Update_1.log:2", said);
        Assert.Contains("of another file than last(失敗), Install_1.log, which it is after", said);
        Assert.Contains("`mark 最後 = last(失敗)`, and `and 元 = 最後.元 after 最後`", said);
        // (Of the same file, as it says: nothing more.)
        var chosen = new Workbook(Read + "mark 復帰 = first(logs where 内容 has \"OnStopBinding\" and 元 = last(失敗).元 after last(失敗))\n", Folder());
        Assert.DoesNotContain("another file", TextReport.Render(chosen));
        // (After a time of the row, not the row: a time is of no file.)
        Assert.DoesNotContain("another file", TextReport.Render(new Workbook(Read + "mark 復帰 = first(logs where 内容 has \"OnStopBinding\" after last(失敗).時刻)\n", Folder())));
    }

    // r97: "すべて同じ日 {{ only(DL失敗.時刻.date) }}" was said to hold no claim (SR298), and `{{ check only(…) }}` was told
    // only that a date is no claim.
    [Fact]
    public void Only_quoted_is_the_claim_of_its_sentence()
    {
        static IEnumerable<Diagnostic> Of(string page)
        {
            var wb = new Workbook(Read + "\npage 所見\n" + page, Folder());
            CsvExport.Page(wb, wb.Decl.Pages[0]);
            return [.. wb.Diagnostics.Concat(wb.QuoteFindings()).Where(d => d.Code is "SR298" or "SR257")];
        }
        Assert.Empty(Of("  すべて同じ日 {{ only(写せない.時刻.date) }} に {{ count(写せない) }} 行。\n"));
        Assert.Contains("SR298", Of("  すべて {{ count(写せない) }} 行で出る。\n").Select(d => d.Code));
        var check = Assert.Single(Of("  同じ日 {{ check only(写せない.時刻.date) }}。\n"));
        Assert.Equal("SR257", check.Code);
        Assert.Contains("is a claim as it is quoted, {{ only(写せない.時刻.date) }}", check.Message);
    }

    // r97: `… around "…:522" before 3min after 30s where 発信 != "FSManagerImpl"` was refused, "`where` comes before
    // `around`", and `… around X within 0s top 1` was "cannot read the length: unexpected 'top'".
    [Fact]
    public void A_question_says_which_rows_by_where_and_around_in_either_order()
    {
        var wb = new Workbook(Read, Folder());
        string before = wb.Query("logs show 内容, at where 元 = \"Update_1.log\" around \"Install_1.log:2\" within 10s");
        string after = wb.Query("logs show 内容, at around \"Install_1.log:2\" within 10s where 元 = \"Update_1.log\"");
        Assert.Contains("Update_1.log:2", before);
        Assert.DoesNotContain("Install_1.log", before.Split('\n').Skip(1).Where(l => !l.Contains("around")));
        Assert.Equal(before, after);
        // (Both, as one condition: each keeps its own.)
        string both = wb.Query("logs show 内容, at where 元 != \"StandaloneUpdate_1.log\" or 発信 = \"x\" around \"Install_1.log:2\" within 10s where 重さ = \"Warn\"");
        Assert.Contains("1 rows", both);
        // (Of groups, before the keys.)
        Assert.Equal(wb.Query("logs show count() where 元 = \"Update_1.log\" around \"Install_1.log:2\" within 10s by 元"),
            wb.Query("logs show count() around \"Install_1.log:2\" within 10s where 元 = \"Update_1.log\" by 元"));
        var top = wb.Query("logs around \"Install_1.log:2\" within 0s top 1");
        Assert.Contains("`top` is not read after `around`", top);
        Assert.Contains("logs[\"FILE:LINE\"]", top);
    }

    // r97: `where 発信 = "Chk" or prev(…) has "…" and false` said nothing of the `and` and the `or`: the condition was cut
    // at the `by` in the brackets, and could not be read to be looked at.
    [Fact]
    public void And_and_or_without_brackets_are_said_of_a_question_with_a_by_in_brackets()
    {
        var said = new Workbook(Read, Folder()).Query("logs show 内容 where 重さ = \"Warn\" or prev(内容 by 元) has \"BITS\" and 重さ = \"Error\"");
        Assert.Contains("`and` and `or` without parentheses", said);
    }

    // r97: "{{ count(BITS確認 where BITS直後) }} 行は … の直後に出ていて（例：{{ first(BITS確認).at }}）": the example was
    // a row that was not after it.
    [Fact]
    public void A_row_quoted_beside_a_count_by_a_condition_and_not_one_of_those_counted_is_said()
    {
        static IEnumerable<Diagnostic> Of(string page, string more = "") => new Workbook(Read + more + "\npage 所見\n" + page, Folder()).Diagnostics.Where(d => d.Code == "SR300");
        var said = Assert.Single(Of("  {{ count(写せない where 種類 = \"Update\") }} 行は Update で出た（例：{{ first(写せない).at }}）。\n"));
        Assert.Equal(Severity.Info, said.Severity);
        Assert.Contains("Install_1.log:4", said.Message);
        Assert.Contains("`first(写せない where 種類 = \"Update\")`", said.Message);
        // (Picked by the condition, a row that is one of them, a row named, another sentence: nothing.)
        Assert.Empty(Of("  {{ count(写せない where 種類 = \"Update\") }} 行は Update で出た（例：{{ first(写せない where 種類 = \"Update\").at }}）。\n"));
        Assert.Empty(Of("  {{ count(写せない where 種類 = \"Install\") }} 行は Install で出た（例：{{ first(写せない).at }}）。\n"));
        Assert.Empty(Of("  {{ count(写せない where 種類 = \"Update\") }} 行は Update で出た（最初は {{ 最初.at }}）。\n", "mark 最初 = first(写せない)\n"));
        Assert.Empty(Of("  {{ count(写せない where 種類 = \"Update\") }} 行は Update で出た。最初は {{ first(写せない).at }}。\n"));
        // (A condition that picks a group by another row, r95: the row quoted is of all of them.)
        Assert.Empty(Of("  {{ first(写せない).時刻 }} から {{ last(写せない).at }} まで、それぞれ {{ count(写せない where 元 = first(写せない).元) }} 回。\n"));
    }
}
