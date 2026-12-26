using System.Runtime.CompilerServices;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// A question is read once into its parts (Workbook.Question, DESIGN.md §11.470), and what says whether it can be read
/// before any file is (Workbook.Unreadable) asks the same parts as what answers it. Held to that here, by questions of
/// every shape, well and badly written: what is refused before the files are read is not answered by the book, and
/// what the book cannot read was refused before.
/// </summary>
public class QuestionTests
{
    static Workbook Book()
    {
        var dir = TestDirs.New();
        var sb = new StringBuilder();
        var at = new DateTime(2026, 12, 1, 10, 0, 0);
        for (int i = 0; i < 40; i++)
            sb.Append($"{at.AddSeconds(30 * i):yyyy-MM-dd HH:mm:ss} [{(i % 10 == 9 ? "Error" : "Info")}] [{(i % 2 == 0 ? "Svc" : "Client")}] {(i % 10 == 9 ? "failed" : "beat")} {i}\n");
        File.WriteAllText(Path.Combine(dir, "app.log"), sb.ToString(), new UTF8Encoding(false));
        return new Workbook("table app from \"app.log\"\n  format \"{時刻:datetime} [{重さ:level}] [{発信}] {内容}\"\n  mark where 重さ >= \"Error\"\n  sort 時刻\n", dir);
    }

    static (string Answer, bool Unanswered) Ask(Workbook wb, string question)
    {
        var before = Workbook.NotAnswered.Value;
        var box = new StrongBox<bool>();
        Workbook.NotAnswered.Value = box;
        try
        {
            string answer = wb.Query(question).Replace("\r\n", "\n");
            return (answer, box.Value);
        }
        finally { Workbook.NotAnswered.Value = before; }
    }

    public static readonly string[] Questions =
    [
        // rows
        "app", "app where 重さ = \"Error\"", "app show 時刻, 内容 where 重さ = \"Error\" sort 時刻 desc top 3", "app where 重さ = \"Error\" show 時刻, 内容",
        "app show 時刻 after 2026-12-01 10:05:00 before 2026-12-01 10:10:00", "app sort len(内容) desc top 2", "app show n = len(内容) sort n desc top 2",
        "app where 重さ = = 1", "app where (内容 has \"a\"", "app show 時刻 where 内容 has \"a\" = false", "app top 2 where 重さ = \"Error\"", "app show 時刻, where 重さ = \"Error\"",
        "app sort", "app sort 時刻 asc", "app show len(内容 sort 時刻", "app where 重さ = \"Error\" sort len(内容 desc", "app show", "app where",
        // groups
        "app show count() by 発信", "app show n = count() by 発信 having n > 1 sort n desc top 2", "app by 発信", "app show count() where 重さ = \"Error\" by 発信",
        "app show count() by 発信 where 重さ = \"Error\"", "app show count() by 分 = floor(時刻, 5min) every 5min", "app show count() by 発信 as 発信別",
        "app show count() by", "app by 発信 where count() > 1", "app show count( by 発信", "app top 5 by 発信", "count(app) by 発信", "app show count() by 発信 having",
        "app show count() by 発信 sort n having n > 1", "app show count() by 発信 having (n > 1", "app show count() by 発信 as", "app show count() by len(内容",
        "app show count() by 発信 around 2026-12-01 10:05:00 within 1min", "app show count() by 発信 around 2026-12-01 10:05:00",
        // about moments
        "app around 2026-12-01 10:05:00 within 30s", "app show 時刻, 内容 around 2026-12-01 10:05:00 before 10s after 1min", "app around 2026-12-01 10:05:00 within 30s where 発信 = \"Svc\"",
        "app around \"app.log:10\" within 2 rows", "app around (app where 重さ = \"Error\") within 1 rows",
        "app around 2026-12-01 10:05:00", "app around 2026-12-01 10:05:00 within", "app around 2026-12-01 10:05:00 within 30s where (", "app around within 30s",
        "app around 2026-12-01 10:05:00 within 30s sort 時刻", "app around 2026-12-01 10:05:00 within 30s top 3", "app around (app where within 1 rows",
        // marked
        "app marked", "app marked within 2 rows", "app marked within 30s", "app show 時刻 marked", "app marked where 発信 = \"Svc\"",
        "app marked 5", "app marked within", "app marked within 2 rows where (", "app marked top 3", "app marked sort 時刻",
        // a place, an overview
        "app at \"app.log:3\"", "app at \"app.log:3\" lines 1..2", "app at \"app.log:3\" context 2", "app overview", "app at 2026-12-01 10:05:00",
        // columns of its own
        "app col n = len(内容) show n", "app col n = len(内容), m = n * 2 show n, m where m > 10", "app col n len(内容) show n", "app col n = len(内容 show n",
        "app col n = len(内容) col m = 2 show n", "app col n = len(内容) show n where (",
        // several
        "count(app), count(app where 重さ = \"Error\")", "count(app, count(app)", "count(app), app show 内容", "count((app), max(", "count(app), app show 内容, app show 時刻",
        "count(app), app show 内容 where (", "count(app where, app show 内容",
        // several questions, a `;` between them
        "app show 時刻 top 2; app show count() by 発信", "count(app); app marked; app where 内容 has \"a;b\"", "app show 時刻 top 2; app top 2 where 重さ = \"Error\"",
        "app sort 時刻 asc; app marked 5",
        // a formula
        "count(app where 重さ = \"Error\")", "count(app where", "1 +", "max(app.時刻) - min(app.時刻)", "count(app where 内容 = 内容)",
        // parts out of their order
        "app around 2026-12-01 10:05:00 within 30s show 時刻, 内容", "app around first(app where 重さ = \"Error\") within 1 rows show 内容", "app marked within 2 rows show 内容",
        "app where 重さ = \"Error\" top 1 by 発信", "app where 重さ = \"Error\" context 0 top 1", "app show count() by 発信 where 重さ = \"Error\" top 1 sort 発信",
        // SQL's words, a claim
        "app where 重さ = \"Error\" order by 時刻", "app limit 3", "check count(app) > 0", "check count(app where 重さ = \"Error\") = 0",
    ];

    // What only the book can refuse, though it is of the writing: what `show` and `sort` name may be a column of the
    // table by any words (`show unit price`, `show created by`), which the files alone tell; and a second question of
    // rows is one once its first word is known for a table.
    static readonly HashSet<string> OnlyTheBookKnows =
    [
        "app show len(内容 sort 時刻", "app where 重さ = \"Error\" sort len(内容 desc", "app show count() by", "app show count( by 発信",
        "count(app), app show 内容, app show 時刻",
    ];

    [Fact]
    public void What_is_refused_before_the_files_are_read_is_what_the_book_says_and_the_book_refuses_no_writing_it_let_through()
    {
        var wb = Book();
        var apart = new List<string>();
        int refused = 0;
        foreach (var q in Questions)
        {
            var early = Workbook.Unreadable(q);
            var (answer, unanswered) = Ask(wb, q);
            if (early != null) refused++;
            // (Refused before the files are read, and answered by the book: the worst of them.)
            if (early != null && !unanswered) apart.Add($"refused, and the book answers: {q}\n  {early}");
            // (Refused by both, in other words: which is heard depends on who asks.)
            else if (early != null && !answer.Contains(early)) apart.Add($"other words: {q}\n  before: {early}\n  book: {answer.Split('\n')[0]}");
            // (Let through, the files read, and then refused for how it is written.)
            else if (early == null && unanswered != OnlyTheBookKnows.Contains(q)) apart.Add($"{(unanswered ? "let through, then refused" : "said to be the book's to refuse, and answered")}: {q}\n  book: {answer.Split('\n')[0]}");
        }
        Assert.True(apart.Count == 0, string.Join("\n", apart));
        // (Of these questions, those badly written are many: the list holds what it is meant to.)
        Assert.InRange(refused, 30, Questions.Length);
    }

    // What the book said of a writing and the check before the files did not: through the MCP server, where the check
    // answers first, these were "unexpected 'top'", "unexpected 'show'", or the files were read and then the refusal came.
    [Theory]
    [InlineData("app top 2 where 重さ = \"Error\"", "`top 2` is said last, after the condition and the order, as it keeps the first rows of those: app where 重さ = \"Error\" top 2")]
    [InlineData("app at \"app.log:3\" lines 1..2", "from one line to another is written with `to`: … lines 1 to 2")]
    [InlineData("app sort 時刻 asc", "`asc` is not written")]
    [InlineData("app show 時刻, where 重さ = \"Error\"", "a column is missing after `app show`: write `app show A, B`")]
    [InlineData("app show", "a column is missing after `app show`")]
    [InlineData("app marked 5", "so many rows about each is `within 5 rows`: app marked within 5 rows")]
    [InlineData("app around 2026-12-01 10:05:00 within 30s show 時刻, 内容", "what to show comes first in a question, right after the table: `app show 時刻, 内容 … around 2026-12-01 10:05:00 within 30s`")]
    [InlineData("app marked within 2 rows show 内容", "what to show comes first in a question, right after the table: `app show 内容 … marked within 2 rows`")]
    [InlineData("app where 重さ = \"Error\" top 1 by 発信", "the parts of a question go in this order: `TABLE col … show … where … by … having … sort … top N`")]
    [InlineData("count(app) by 発信", "cannot read 'count(app) by 発信': unexpected 'by'")]
    public void What_the_book_says_of_a_writing_is_said_before_the_files_are_read(string question, string told)
    {
        Assert.Contains(told, Workbook.Unreadable(question));
        var (answer, unanswered) = Ask(Book(), question);
        Assert.True(unanswered);
        Assert.Contains(told, answer);
    }

    // A claim among several things asked is read as a page reads it, and is no reason to refuse them all.
    [Fact]
    public void A_claim_among_several_asked_is_not_held_against_them()
    {
        Assert.Null(Workbook.Unreadable("1 +, check count(app) > 0"));
        var (answer, _) = Ask(Book(), "1 +, check count(app) > 0");
        Assert.StartsWith("(1 of the 2 asked is not answered, as said under it; the rest are.)", answer);
        Assert.EndsWith("check count(app) > 0\n  => ✓", answer);
    }

    public static readonly string[] RowsAsked =
    [
        "app show 内容 where 重さ = \"Error\"", "app show 内容 sort 時刻 desc top 3", "app show 内容 after 2026-12-01 10:05:00 before 2026-12-01 10:08:00",
        "app show 内容 where 発信 = \"Svc\" sort len(内容) desc top 4",
        "app show 内容 around 2026-12-01 10:05:00 within 30s", "app show 内容 around 2026-12-01 10:05:00 before 10s after 1min",
        "app show 内容 where 発信 = \"Svc\" around 2026-12-01 10:05:00 within 1min", "app show 内容 around 2026-12-01 10:05:00 within 1min where 発信 = \"Svc\"",
        "app show 内容 around \"app.log:10\" within 2 rows", "app show 内容 around (app where 重さ = \"Error\") within 1 rows",
        "app show 内容 around 2026-12-01 10:05:00, 2026-12-01 10:15:00 within 30s", "app show 内容 around (app where 重さ = \"Error\").時刻 within 30s",
        "app show 内容 where 発信 = \"Client\" around (app where 重さ = \"Error\") within 2 rows", "app show 内容 around (app where 重さ = \"Error\") within 2 rows where 発信 = \"Svc\"",
        "app show 内容 marked", "app show 内容 marked within 1 rows", "app show 内容 marked within 30s", "app show 内容 where 発信 = \"Client\" marked",
        "app show 内容 marked within 1 rows where 発信 = \"Svc\"", "app show 内容 where 発信 = \"Svc\" marked within 30s", "app show 内容 marked before 30s after 1min",
    ];

    // The rows of a question are found in two places, for an answer (Asked, Around) and for a table of a page
    // (RowsOf, RowsAbout), each with the window, the condition before it or after it, the order and how many: the same
    // rows, in the same order, whichever is asked. (Told by what each row says, which no heading holds.)
    [Fact]
    public void The_rows_of_a_question_are_the_same_asked_and_quoted_in_a_page()
    {
        var wb = Book();
        static List<string> Rows(string said) => [.. System.Text.RegularExpressions.Regex.Matches(said, @"\b(?:beat|failed) \d+\b").Select(m => m.Value)];
        foreach (var q in RowsAsked)
        {
            var asked = Rows(wb.Query(q, 1000));
            Assert.True(asked.Count is > 0 and <= Workbook.MaxQuotedRows, $"{q}: {asked.Count} rows");
            Assert.True(asked.SequenceEqual(Rows(wb.Embed("{{ " + q + " }}"))), $"{q}\n  asked:  {string.Join(", ", asked)}\n  quoted: {string.Join(", ", Rows(wb.Embed("{{ " + q + " }}")))}");
        }
    }
}
