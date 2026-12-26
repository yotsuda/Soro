using System.Text;

namespace Soro.Tests;

/// <summary>
/// The 70th trial (DESIGN.md §11.314): a check's name that begins with a digit is said of the name, and a name of the
/// book is renamed wherever the book says it (soro_proposeBook's `rename`), not where another name holds its letters.
/// </summary>
public class SeventiethTimeTests
{
    static (Workbook Book, string Path) Written(string book)
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), "2026-12-01 10:00:00 [Svc] beat\n2026-12-01 10:00:30 [Svc] fail\n", new UTF8Encoding(false));
        var path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, book, new UTF8Encoding(false));
        return (new Workbook(book, dir), path);
    }

    // r70 wrote `check 429の後も心拍 "…" all(…)` and was told `unexpected '429 のあとも心拍が続く'`, of the label.
    [Fact]
    public void A_check_name_that_begins_with_a_digit_is_said_of_the_name()
    {
        var (wb, _) = Written("value x = 1\ncheck 429の後 \"ラベル\" x = 1\nunit の後\n");
        var said = Assert.Single(wb.Diagnostics, d => d.Severity == Severity.Error);
        Assert.Equal("SR110", said.Code);
        Assert.Contains("'429の後' is not a name", said.Message);
        // A formula that begins with a number and a unit is a formula still.
        var (plain, _) = Written("check 5min > 1min\n");
        Assert.DoesNotContain(plain.Diagnostics, d => d.Severity == Severity.Error);
    }

    const string Book = "value 窓 = 1min\nvalue 復帰の窓 = 5min\n"
        + "check 起動 \"窓 の内に起動\" count(app where 内容 has \"beat\") = 1\n"
        + "mark 失敗 = first(app where 内容 has \"fail\")\n\n"
        + "page 所見\n  {{ 窓 }} と {{ 復帰の窓 }} {{ check 起動 }} 窓 {{ 失敗.at }}\n\n"
        + "table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {内容}\"\n  col 近い = 時刻 - first(app).時刻 <= 窓 // 窓\n";

    [Fact]
    public void A_name_is_renamed_where_the_book_says_it_and_nowhere_else()
    {
        var (wb, path) = Written(Book);
        Assert.DoesNotContain(wb.Diagnostics, d => d.Severity == Severity.Error);
        var edit = BookWriter.Renaming(wb, path, Book, "窓", "起動の窓", out var wrong);
        Assert.Null(wrong);
        var check = BookWriter.Renaming(wb, path, Book, "起動", "Studio起点", out wrong);
        Assert.Null(wrong);
        var (written, message) = BookWriter.Propose(path, null, [edit!, check!]);
        Assert.True(written, message);
        var now = File.ReadAllText(path);
        Assert.Contains("value 起動の窓 = 1min\nvalue 復帰の窓 = 5min\n", now);
        // The label, the words of the page and the comment are as they were; the page's `{{ }}` and the formula follow.
        Assert.Contains("check Studio起点 \"窓 の内に起動\"", now);
        Assert.Contains("{{ 起動の窓 }} と {{ 復帰の窓 }} {{ check Studio起点 }} 窓 {{ 失敗.at }}", now);
        Assert.Contains("<= 起動の窓 // 窓\n", now);
    }

    [Fact]
    public void A_rename_that_would_be_guessed_is_refused()
    {
        var (wb, path) = Written(Book.Replace("  col 近い", "  col 失敗 = 1\n  col 近い"));
        Assert.Null(BookWriter.Renaming(wb, path, File.ReadAllText(path), "失敗", "最初の失敗", out var wrong));
        Assert.Contains("has a column '失敗' too", wrong);
        Assert.Null(BookWriter.Renaming(wb, path, File.ReadAllText(path), "近い", "x", out wrong));
        Assert.Contains("is a column", wrong);
        Assert.Null(BookWriter.Renaming(wb, path, File.ReadAllText(path), "窓", "復帰の窓", out wrong));
        Assert.Contains("is a name of the book already", wrong);
        // A table a table of several sources reads: `source()` says it in quotes.
        var several = "table app from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {内容}\"\ntable other from \"app.log\"\n  format \"{時刻:datetime} [{発信}] {内容}\"\n"
            + "table all from app, other\n  col 元 = source()\n";
        var (wb2, path2) = Written(several);
        Assert.Null(BookWriter.Renaming(wb2, path2, several, "app", "アプリ", out wrong));
        Assert.Contains("source()", wrong);
    }
}
