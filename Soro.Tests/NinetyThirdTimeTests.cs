namespace Soro.Tests;

/// <summary>
/// The 93rd trial (DESIGN.md §11.356): a product's setup logs. `by` within an aggregate or a window takes a formula of
/// the row, as `sort` there, a question's `by` and a pivot's `rows` do; a row an aggregate picks, written out again, is
/// said (SR287), as a row by its keys was; a sentence of a page that speaks of every one of some rows with no claim in
/// its paragraph is said (SR298).
/// </summary>
public class NinetyThirdTimeTests
{
    const string Lines = "table logs\n  col 時刻 : datetime\n  col 元 : text\n  col 内容 : text\n"
        + "  - 2026-10-24 02:39:30, \"u.log\", \"WebClient(A1): BeginDownloadAttempt\"\n"
        + "  - 2026-10-24 02:39:31, \"u.log\", \"WebClient(B2): BeginDownloadAttempt\"\n"
        + "  - 2026-10-24 02:39:34, \"u.log\", \"WebClient(A1): result hr=0x8020006F\"\n"
        + "  - 2026-10-24 02:39:35, \"u.log\", \"WebClient(B2): result hr=0x00000000\"\n"
        + "  - 2026-10-24 02:39:40, \"u.log\", \"WebClient(A1): BeginDownloadAttempt\"\n"
        + "  - 2026-10-24 02:39:44, \"u.log\", \"WebClient(A1): result hr=0x00000000\"\n"
        + "  col hr = find(内容, \"result hr={:hex}\")\n";

    // r93: "the result of this download" was the next `result hr=` of the same WebClient id, and `by` took a name alone:
    // a column for the id first. It takes the formula, made a column of the book that is not shown.
    [Fact]
    public void By_within_an_aggregate_or_a_window_takes_a_formula_of_the_row()
    {
        string by = "find(内容, \"WebClient({})\")";
        var wb = new Workbook(Lines
            + $"  col 結果 = first(logs where hr is not empty after this.時刻 same {by}).hr\n"
            + $"  col 回 = cumsum(1 by {by})\n"
            + $"  col 前 = prev(時刻 by {by})\n", TestDirs.New());
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var answer = wb.Query("logs show 内容, 結果, 回");
        Assert.Matches(@"WebClient\(A1\): BeginDownloadAttempt\s+0x8020006F\s+1", answer);
        Assert.Matches(@"WebClient\(B2\): BeginDownloadAttempt\s+0x00000000\s+1", answer);
        Assert.Matches(@"WebClient\(A1\): result hr=0x00000000\s+4", answer.Split('\n').Single(l => l.Contains("A1): result hr=0x00000000")));
        // (The same as of a column of the id, by its name.)
        var named = new Workbook(Lines + $"  col wc = {by}\n  col 結果 = first(logs where hr is not empty after this.時刻 same wc).hr\n  col 回 = cumsum(1 by wc)\n", TestDirs.New());
        Assert.Equal(named.Query("logs show 結果, 回"), wb.Query("logs show 結果, 回"));
        // (Not shown, nor said among the columns.)
        Assert.DoesNotContain(wb.FindTable("logs")!.Shown, c => c.Name.StartsWith("by: ", StringComparison.Ordinal));
        Assert.DoesNotContain("by: ", wb.Query("logs"));
        // (Of another table's rows, the row that asks of its own: the formula is read of both.)
        var other = new Workbook(Lines + "\ntable 試行 from logs\n  where 内容 has \"Begin\"\n"
            + $"  col 結果 = first(logs where hr is not empty after this.時刻 same {by}).hr\n", TestDirs.New());
        Assert.DoesNotContain(other.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Matches(@"0x8020006F[\s\S]*0x00000000[\s\S]*0x00000000", other.Query("試行 show 結果"));
        // (In a question, as in the book.)
        Assert.Contains("0x8020006F", wb.Query($"logs show r = first(logs where hr is not empty after this.時刻 same {by}).hr where 内容 has \"Begin\""));
    }

    [Fact]
    public void By_a_formula_is_refused_where_no_row_asks_and_of_this_or_an_aggregate()
    {
        var margin = new Workbook(Lines + "\nvalue n = count(logs where hr is not empty same find(内容, \"WebClient({})\"))\n", TestDirs.New());
        var said = margin.Diagnostics.Single(d => d.Code == "SR212").Message;
        Assert.Contains("`same find(内容, \"WebClient({})\")`", said);
        Assert.Contains("`rows NAME = find(内容, \"WebClient({})\")`", said);
        Assert.DoesNotContain("by: ", said);
        var self = new Workbook(Lines + "  col x = count(logs same this.元)\n", TestDirs.New());
        Assert.Contains(self.Diagnostics, d => d.Code == "SR111" && d.Message.Contains("no `this.` there"));
        var whole = new Workbook(Lines + "  col x = count(logs same max(時刻))\n", TestDirs.New());
        Assert.Contains(whole.Diagnostics, d => d.Code == "SR111" && d.Message.Contains("not an aggregate"));
    }

    // r93: `mark 回復 = first(logs where … and 元 = last(失敗).元 after last(失敗))`: the same row picked twice, and a copy
    // changed alone would pick another with the mark still ✓.
    [Fact]
    public void A_row_an_aggregate_picks_written_out_again_is_said()
    {
        const string Failing = "  subset 失敗 where hr is not empty and hr != 0x00000000\n";
        var twice = new Workbook(Lines + Failing + "\nmark 回復 = first(logs where hr = 0x00000000 and 元 = last(失敗 where 内容 has \"A1\").元 after last(失敗 where 内容 has \"A1\"))\n", TestDirs.New());
        var said = twice.Diagnostics.Single(d => d.Code == "SR287").Message;
        Assert.Contains("`last(失敗 where 内容 has \"A1\")` is written out 2 times", said);
        Assert.Contains("`mark NAME = last(失敗 where 内容 has \"A1\")`", said);
        // (Named once, and written again: its name is said.)
        var named = new Workbook(Lines + Failing + "\nmark 最後 = last(失敗 where 内容 has \"A1\")\nvalue t = last(失敗 where 内容 has \"A1\").時刻\n", TestDirs.New());
        Assert.Contains(named.Diagnostics, d => d.Code == "SR287" && d.Message.Contains("'最後' is that row") && d.Message.Contains("`after 最後`"));
        // (Said by its name, or once: nothing. Of each row, `this.` or `by`, each asks another: nothing.)
        Assert.DoesNotContain(new Workbook(Lines + Failing + "\nmark 最後 = last(失敗)\nmark 回復 = first(logs where hr = 0x00000000 and 元 = 最後.元 after 最後)\n", TestDirs.New()).Diagnostics, d => d.Code == "SR287");
        Assert.DoesNotContain(new Workbook(Lines + Failing + "\nvalue t = last(失敗 where 内容 has \"A1\").時刻\n", TestDirs.New()).Diagnostics, d => d.Code == "SR287");
        // (`last(失敗)` alone is a name of the row already.)
        Assert.DoesNotContain(new Workbook(Lines + Failing + "\nvalue t = last(失敗).時刻 - first(失敗).時刻 + (last(失敗).時刻 - last(失敗).時刻)\n", TestDirs.New()).Diagnostics, d => d.Code == "SR287");
        Assert.DoesNotContain(new Workbook(Lines + Failing + "  col a = last(失敗 before this.時刻).時刻\n  col b = last(失敗 before this.時刻).元\n", TestDirs.New()).Diagnostics, d => d.Code == "SR287");
    }

    // Random edits, run 612 of orders.soro: two tables whose keys are of each other's type, and a row held against a
    // text followed the keys round for ever: the process ended in a stack overflow (before this trial too). A row whose
    // keys come round stands for itself, and is no text.
    [Fact]
    public void Keys_that_come_round_to_a_row_end_where_they_began()
    {
        var wb = new Workbook("table A\n  key k\n  col k : B\n  col v : int\n  - y, 1\n\ntable B\n  key j\n  col j : A\n  - y\n\n"
            + "table C\n  col a : A\n  col n = a.v\n  - y\n\nvalue u = count(C where a = \"y\")\nvalue z = countDistinct(C.a)\n"
            + "pivot P from C\n  rows a\n  col n = count()\n", TestDirs.New());
        Assert.Contains(wb.Diagnostics, d => d.Code == "SR303" && d.Message.Contains("cannot compare a row of 'A' with text"));
        Assert.EndsWith("=> 1", wb.Query("z"));
        Assert.EndsWith("=> 1", wb.Query("A[\"y\"].v"));
        Assert.Equal(1, wb.FindTable("P")!.RowCount);
    }

    // r93: "0xC025006E は 172 行、いずれも『…』と並んで出る" with no claim, where a number typed would have been said.
    [Fact]
    public void A_sentence_of_every_one_with_no_claim_in_its_paragraph_is_said()
    {
        string Page(string text) => Lines + "\npage 所見\n  " + text.Replace("\n", "\n  ") + "\n";
        var none = new Workbook(Page("結果は {{ count(logs where hr is not empty) }} 行、いずれも同じ流れで出る。"), TestDirs.New());
        var said = none.Diagnostics.Single(d => d.Code == "SR298").Message;
        Assert.Contains("(いずれも; line ", said);
        Assert.Contains("{{ check all(TABLE where …, CONDITION) }}", said);
        Assert.Contains(new Workbook(Page("Each of the {{ count(logs) }} rows: every one of them is a download."), TestDirs.New()).Diagnostics, d => d.Code == "SR298" && d.Message.Contains("every"));
        // (A claim in the paragraph, a guess, a heading, the word in quotes, a sentence quoting nothing: nothing.)
        Assert.DoesNotContain(new Workbook(Page("結果は {{ count(logs) }} 行、いずれも同じ流れで出る {{ check all(logs, 元 = \"u.log\") }}"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
        Assert.DoesNotContain(new Workbook(Page("結果は {{ count(logs) }} 行、いずれも同じ流れで出る\nと読む {{ check all(logs, 元 = \"u.log\") }}"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
        Assert.DoesNotContain(new Workbook(Page("結果は {{ count(logs) }} 行、いずれも同じ流れで出る（推測）。"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
        Assert.DoesNotContain(new Workbook(Page("Error は {{ count(logs) }} 行あるが、ほとんどは毎回出る決まり文句。"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
        Assert.DoesNotContain(new Workbook(Page("## {{ count(logs) }} 行はすべて同じ"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
        Assert.DoesNotContain(new Workbook(Page("{{ count(logs) }} 行に「すべて失敗」とある。"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
        Assert.DoesNotContain(new Workbook(Page("いずれも同じ流れで出る。行は {{ count(logs) }}。"), TestDirs.New()).Diagnostics, d => d.Code == "SR298");
    }
}
