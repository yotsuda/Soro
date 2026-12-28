namespace Soro.Tests;

/// <summary>
/// The 92nd trial (DESIGN.md §11.353): a product's setup logs. A subset's name at the head of an aggregate is its rows
/// on a row of its own table too, as everywhere else; the counts of each word of `has any` in a question's answer are of
/// all the rows the question keeps, not only those `top` shows, and the answer says how many it kept.
/// </summary>
public class NinetySecondTimeTests
{
    const string Lines = "table logs\n  col 時刻 : datetime\n  col 元 : text\n  col 種類 : text\n  col 内容 : text\n"
        + "  - 2026-12-07 00:50:14, \"a.log\", \"StandaloneUpdate\", \"start\"\n"
        + "  - 2026-12-07 00:50:15, \"a.log\", \"StandaloneUpdate\", \"Failed to copy 0x80070005\"\n"
        + "  - 2026-12-08 00:50:14, \"b.log\", \"StandaloneUpdate\", \"start\"\n"
        + "  - 2026-12-08 00:50:15, \"b.log\", \"StandaloneUpdate\", \"Failed to copy 0x80070005\"\n"
        + "  - 2026-12-09 00:50:14, \"c.log\", \"Update\", \"none 0xC0250078\"\n"
        + "  - 2026-12-09 00:50:15, \"c.log\", \"Update\", \"none 0xC0250078\"\n"
        + "  - 2026-12-09 00:50:16, \"c.log\", \"Update\", \"none 0xC0250078\"\n"
        + "  subset 単独 where 種類 = \"StandaloneUpdate\"\n"
        + "  subset 失敗 where 内容 has \"Failed to copy\"\n";

    // r92: `all(logs where 単独, any(失敗 same 元))` was refused (SR216) as a count of a column of true and false over every
    // row, which it was not: on a row of logs, the table the subset is of, its name was read as its hidden column, where on
    // a row of any other table (`all(単独, …)`) and in the evaluation it was the subset's rows.
    [Fact]
    public void A_subset_at_the_head_of_an_aggregate_is_its_rows_on_a_row_of_its_own_table()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        Assert.EndsWith("=> true", wb.Query("all(logs where 単独, any(失敗 same 元))"));
        Assert.EndsWith("=> true", wb.Query("all(単独, any(失敗 same 元))"));
        Assert.EndsWith("=> true", wb.Query("all(logs where 単独, count(失敗 same 元) = 1)"));
        Assert.Contains("=> false\n  (not so of ", wb.Query("all(logs, any(失敗 same 元))"));
        Assert.DoesNotContain("SR216", wb.Query("all(logs where 単独, any(失敗 same 元))"));
        // (A column of the table that counts them: the same.)
        var book = new Workbook(Lines + "  col n = count(失敗 same 元)\n  col f = first(失敗 same 元).時刻\n", TestDirs.New());
        Assert.DoesNotContain(book.Diagnostics, d => d.Code == "SR216");
        Assert.Matches(@"a\.log\s+1", book.Query("logs show 元, n"));
        Assert.Matches(@"c\.log\s+0", book.Query("logs show 元, n"));
        // (On a row of another subset of the table, which has the hidden column too, linked to logs': its rows all the same.
        // `count(失敗 same 元)` there counted every row of the file, true and false alike, and a file with no failure held.)
        var lacking = new Workbook(Lines.Replace("\"b.log\", \"StandaloneUpdate\", \"Failed to copy 0x80070005\"", "\"b.log\", \"StandaloneUpdate\", \"done\""), TestDirs.New());
        Assert.Contains("=> false\n  (not so of ", lacking.Query("all(単独, any(失敗 same 元))"));
        Assert.Contains("=> false\n  (not so of ", lacking.Query("all(logs where 単独, any(失敗 same 元))"));
        Assert.Matches(@"b\.log\s+false\s+0", lacking.Query("単独 show 元, a = any(失敗 same 元), n = count(失敗 same 元)"));
        Assert.Matches(@"a\.log\s+true\s+1", lacking.Query("単独 show 元, a = any(失敗 same 元), n = count(失敗 same 元)"));
        // (Of each group of a pivot of the table, still refused: there it is all of them, not the group's.)
        var pivot = new Workbook(Lines + "\npivot p from logs\n  rows 元\n  col k = count(失敗)\n", TestDirs.New());
        Assert.Contains(pivot.Diagnostics, d => d.Code == "SR216" && d.Message.Contains("count(where 失敗)"));
    }

    // r92 (and r85, r89, r90): "every file of the kind has a failure" was written of the rows of the kind, as the guide
    // has it, and wished for of the files: what did not hold was said of rows ("not so of 3 rows"). Of a condition that
    // reads the row only by one key, it is said of that key.
    [Fact]
    public void An_all_whose_condition_reads_the_row_by_one_key_says_how_many_of_the_key_it_does_not_hold_for()
    {
        string lacking = Lines.Replace("\"b.log\", \"StandaloneUpdate\", \"Failed to copy 0x80070005\"", "\"b.log\", \"StandaloneUpdate\", \"done\"");
        string Said(string claim)
        {
            var wb = new Workbook(lacking + "\ncheck " + claim + "\n", TestDirs.New());
            return wb.Diagnostics.Single(d => d.Code == "SR401").Message;
        }
        Assert.Contains("not so of 1 元 of 2 (2 rows); the first, 元 \"b.log\", row ", Said("all(単独, any(失敗 same 元))"));
        Assert.Contains("not so of 1 元 of 2 (2 rows); the first, 元 \"b.log\", row ", Said("all(logs where 種類 = \"StandaloneUpdate\", any(logs where 内容 has \"Failed\" same 元))"));
        Assert.Contains("not so of 1 元 of 3 (2 rows); the first, 元 \"b.log\"", Said("all(logs, count(失敗 same 元) = 1 or any(logs where 内容 has \"0xC0250078\" same 元))"));
        // (A condition that reads the row otherwise, or by no key: of rows, as before.)
        Assert.Contains("not so of 3 rows, the first row ", Said("all(単独, 内容 has \"Failed\")"));
        Assert.Contains("not so of 5 rows, the first row ", Said("all(logs where 元 != \"a.log\", any(失敗 same 元) or 内容 = \"x\")"));
    }

    // r92: under `top 8`, "0x80070005" 0 was the count of the eight shown, and was read as a word `has` had missed, where
    // 58 rows the condition kept held it.
    [Fact]
    public void The_words_of_has_any_are_counted_over_all_the_rows_kept()
    {
        var wb = new Workbook(Lines, TestDirs.New());
        var said = wb.Query("logs show 時刻 where 内容 has any (\"0xC0250078\", \"0x80070005\") sort 時刻 desc top 2");
        Assert.Contains("logs: 2 of 5 rows the question keeps (`top 2`), of 7", said);
        Assert.Contains("(of all 5 of them, not only those shown, each word of `has any`: \"0xC0250078\" 3, \"0x80070005\" 2)", said);
        // (Without `top`, as before.)
        var whole = wb.Query("logs show 時刻 where 内容 has any (\"0xC0250078\", \"0x80070005\")");
        Assert.Contains("logs: 5 of 7 rows", whole);
        Assert.Contains("(of them, each word of `has any`: \"0xC0250078\" 3, \"0x80070005\" 2)", whole);
    }

    // r92: "Opened in VS Code" was said as soon as `code` had started, and was passed on to the user, and no window had
    // opened. What is said now is how `code` ended: here of commands that stand in for it.
    [Fact]
    public void A_book_handed_to_VS_Code_says_how_code_ended()
    {
        var dir = TestDirs.New();
        string book = Path.Combine(dir, "b.soro");
        string Command(string name, string body)
        {
            bool windows = OperatingSystem.IsWindows();
            string file = Path.Combine(dir, name + (windows ? ".cmd" : ".sh"));
            File.WriteAllText(file, windows ? "@echo off\r\n" + body + "\r\n" : "#!/bin/sh\n" + body.Replace("exit /b", "exit") + "\n");
            if (!windows) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            return file;
        }
        Assert.Equal(" Handed to VS Code to open (`code` ended without an error): do not open it yourself.",
            Soro.Mcp.BookTools.Open(book, Command("fine", "exit /b 0")));
        var failed = Soro.Mcp.BookTools.Open(book, Command("failed", "echo no window here 1>&2\nexit /b 3".Replace("\n", OperatingSystem.IsWindows() ? "\r\n" : "\n")));
        // (Said whole where it fails: it has failed twice in a run of all the tests, and what was said was cut at forty letters.)
        Assert.True(failed!.StartsWith(" VS Code did not open it (`code` ended with 3: no window here): to open it, `code \"", StringComparison.Ordinal), failed);
        Assert.Contains("b.soro", failed);
        // (And where a program it started still holds what it writes its errors to, as VS Code may: what it had said by
        // its end is said. Read to the end of that, it was said a second after `code` ended as nothing, and so it was
        // where the run of all the tests kept every thread busy. DESIGN.md §11.531.)
        var held = Soro.Mcp.BookTools.Open(book, Command("held", OperatingSystem.IsWindows()
            ? "echo no window here 1>&2\r\nstart /b ping -n 9 127.0.0.1 >nul\r\nexit /b 3"
            : "echo no window here 1>&2\n(sleep 8 &)\nexit /b 3"));
        Assert.True(held!.StartsWith(" VS Code did not open it (`code` ended with 3: no window here): to open it, `code \"", StringComparison.Ordinal), held);
        Assert.StartsWith(" VS Code did not open it (`code`", Soro.Mcp.BookTools.Open(book, Path.Combine(dir, "no-such-command")));
        Assert.Null(Soro.Mcp.BookTools.Open(book, null));
    }
}
