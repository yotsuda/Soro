using System.IO.Compression;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// What a support engineer does first with the logs a customer sends, gone through with the real thing (DESIGN.md
/// §11.274): a zip is a book in one step, an event log exported as CSV is read with its level and its message, what
/// looks like a secret is hidden in the book to start from, and tokens in addresses are secrets too.
/// </summary>
public class SupportCaseTests
{
    static string Errors(Workbook wb) => string.Join("\n", wb.Diagnostics.Where(d => d.Severity == Severity.Error).Select(d => $"{d.Code}: {d.Message}"));
    static string Cell(Workbook wb, string table, int row, string column) => wb.Format(wb.GetCell(wb.FindTable(table)!, row, wb.FindTable(table)!.Find(column)!)).Trim();

    const string Token = "sk_live_9f8e7d6c5b4a3f2e1d0c";

    static string Case(string dir)
    {
        var raw = Directory.CreateDirectory(Path.Combine(dir, "raw", "logs")).FullName;
        var agent = new StringBuilder();
        var start = new DateTime(2027, 3, 2, 9, 0, 0);
        for (int i = 0; i < 60; i++)
            agent.Append($"[{start.AddSeconds(i * 7):yyyy-MM-dd HH:mm:ss.fff}] [{(i % 20 == 7 ? "Error" : "Info")}] {(i % 6 == 2 ? $"Config refreshed from https://ctl.example.test/api?token={Token}" : i % 20 == 7 ? "Unhandled exception\n   at Agent.Run()" : "Heartbeat sent")}\n");
        File.WriteAllText(Path.Combine(raw, "Agent1.log"), agent.ToString());
        File.WriteAllText(Path.Combine(raw, "Service.log"), string.Concat(Enumerable.Range(0, 40).Select(i => $"{start.AddSeconds(i * 11):yyyy-MM-ddTHH:mm:ss.fff} {(i == 9 ? "ERROR" : "INFO")} svc request {1000 + i} handled\n")));
        // (An event log exported as CSV, as Windows writes it in Japanese: hours of one digit, the levels in Japanese.)
        File.WriteAllText(Path.Combine(dir, "raw", "Application.csv"), "日時,レベル,ソース,イベントID,メッセージ\n2027/03/02 9:35:04,情報,Service Control Manager,7036,サービスはsessions中の状態に入りました\n"
            + "2027/03/02 10:23:45,エラー,Tcpip,4227,TCP/IP は、送信接続の試行に失敗しました\n2027/03/02 9:59:05,警告,Disk,51,ページング操作中にエラーが検出されました\n", new UTF8Encoding(true));
        var zip = Path.Combine(dir, "case-12345.zip");
        ZipFile.CreateFromDirectory(Path.Combine(dir, "raw"), zip);
        return zip;
    }

    [Fact]
    public void A_zip_a_customer_sent_is_a_book_beside_it_in_one_step()
    {
        var dir = TestDirs.New();
        var zip = Case(dir);
        var book = Path.Combine(dir, "case-12345.soro");
        Assert.True(Inspector.AsFolder(zip));
        Assert.False(Inspector.AsFolder(Path.Combine(zip, "logs", "Service.log")));

        var (text, said) = Inspector.NewBook(zip, book);
        Assert.True(text != null, said);
        // (Read from the zip, named from where the book is.)
        Assert.Contains("folder \"case-12345.zip\"\n", text);
        Assert.DoesNotContain(dir.Replace('\\', '/'), text);
        Assert.Contains("table agent from \"logs/Agent*.log\"", text);
        // (The event log's level and message are columns of the table of them all, its levels as the others'.)
        Assert.Contains("    of application = level(レベル)\n", text);
        Assert.Contains("    of application = メッセージ\n", text);
        // (A token is in the agent's log: the book to start from hides it.)
        Assert.StartsWith("book \"case-12345\"\n\nmask secrets\n", text);

        File.WriteAllText(book, text);
        var wb = Workbook.Load(book);
        Assert.Equal("", Errors(wb));
        var report = TextReport.Render(wb, 200);
        Assert.DoesNotContain(Token, report);
        Assert.Contains("token= ‹secret›", report);
        Assert.Contains("TCP/IP は、送信接続の試行に失敗しました", report);
        Assert.EndsWith("=> 1", wb.Query("count(all where source = \"application\" and level = \"Error\")").Trim());
        Assert.EndsWith("=> 1", wb.Query("count(all where source = \"application\" and level = \"Warn\")").Trim());

        // (A folder in the zip: a book of that folder, beside the zip.)
        var (inner, innerSaid) = Inspector.NewBook(Path.Combine(zip, "logs"), Path.Combine(dir, "logs.soro"));
        Assert.True(inner != null, innerSaid);
        Assert.Contains("folder \"case-12345.zip/logs\"\n", inner);
    }

    [Fact]
    public void A_folder_without_a_secret_gets_no_line_that_masks()
    {
        var dir = TestDirs.New();
        var logs = Directory.CreateDirectory(Path.Combine(dir, "logs")).FullName;
        File.WriteAllText(Path.Combine(logs, "app.log"), "2027-03-14 09:58:02.114 [INFO] start\n2027-03-14 09:58:03.020 [WARN] slow\n");
        File.WriteAllText(Path.Combine(logs, "db.csv"), "at,took\n2027-03-14 09:58:03.100,3.7s\n");
        var (text, _) = Inspector.NewBook(logs, Path.Combine(dir, "logs.soro"));
        Assert.NotNull(text);
        Assert.DoesNotContain("mask secrets", text);
    }

    [Fact]
    public void One_log_that_holds_a_secret_is_a_book_that_masks_it()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "app.log"), string.Concat(Enumerable.Range(0, 30).Select(i => $"[2027-03-02 09:00:{i:00}.000] [Info] {(i % 5 == 0 ? "Login ok password=hunter2secret99 for svc" : "Heartbeat")}\n")));
        var (text, _) = Inspector.NewBook(Path.Combine(dir, "app.log"), Path.Combine(dir, "app.soro"));
        Assert.NotNull(text);
        Assert.Contains("table app from \"app.log\"\n  mask secrets\n", text);
        File.WriteAllText(Path.Combine(dir, "app.soro"), text);
        var wb = Workbook.Load(Path.Combine(dir, "app.soro"));
        Assert.Equal("", Errors(wb));
        Assert.DoesNotContain("hunter2secret99", TextReport.Render(wb, 50));
    }

    [Theory]
    [InlineData("GET https://ctl.example.test/api?token=sk_live_9f8e7d6c5b4a3f2e1d0c done", "sk_live_9f8e7d6c5b4a3f2e1d0c")]
    [InlineData("blob https://acct.blob.core.windows.net/c/f?sv=2022-11-02&sig=AbCdEf0123456789AbCdEf0123456789%3D&se=2027", "AbCdEf0123456789AbCdEf0123456789")]
    [InlineData("refresh_token: 1//0gAbCdEfGhIjKlMnOpQrStUv-WxYz", "1//0gAbCdEfGhIjKlMnOpQrStUv")]
    [InlineData("DefaultEndpointsProtocol=https;AccountName=acct;AccountKey=Zm9vYmFyMTIzNDU2Nzg5MGFiY2RlZg==;EndpointSuffix=core.windows.net", "Zm9vYmFyMTIzNDU2Nzg5MGFiY2RlZg")]
    [InlineData("Endpoint=sb://ns.servicebus.windows.net/;SharedAccessKeyName=Root;SharedAccessKey=abcDEF123456ghiJKL7890mnop=", "abcDEF123456ghiJKL7890mnop")]
    [InlineData("request header Authorization: Basic dXNlcjpwYXNzd29yZDEyMzQ1Ng== sent", "dXNlcjpwYXNzd29yZDEyMzQ1Ng")]
    [InlineData("pushing with ghp_0123456789abcdefghijABCDEFGHIJ456789 to origin", "ghp_0123456789abcdefghijABCDEFGHIJ456789")]
    [InlineData("slack webhook xoxb-123456789012-abcdefghijkl used for alerts", "xoxb-123456789012-abcdefghijkl")]
    public void A_token_written_out_is_a_secret(string line, string secret)
    {
        Assert.NotNull(Workbook.SecretIn(line));
        Assert.DoesNotContain(secret, Workbook.WithoutSecrets(line));
        Assert.Contains("‹secret›", Workbook.WithoutSecrets(line));
    }

    [Theory]
    [InlineData("the token: expired, asking for another one")]
    [InlineData("CancellationToken=System.Threading.CancellationToken123 passed on")]
    [InlineData("design=compact2 signal=strong17 assigned to worker 12")]
    [InlineData("Basic checks passed for 12 of 12 hosts in the pool")]
    [InlineData("task-queue sk-1 drained, basket sk_2 kept as it was")]
    public void What_only_names_a_token_is_none(string line)
    {
        Assert.Null(Workbook.SecretIn(line));
        Assert.Equal(line, Workbook.WithoutSecrets(line));
    }

    [Fact]
    public void The_levels_of_an_event_log_in_Japanese_are_the_levels()
    {
        var wb = new Workbook("table t\n  key k\n  col 元\n  col level = level(元)\n  col 重い = level >= \"Warn\"\n  - 1, 情報\n  - 2, 警告\n  - 3, エラー\n  - 4, 重大\n  - 5, 詳細\n  - 6, その他\n", TestDirs.New());
        Assert.Equal("", Errors(wb));
        Assert.Equal(["Info", "Warn", "Error", "Fatal", "Trace", "その他"], Enumerable.Range(0, 6).Select(r => Cell(wb, "t", r, "level")));
        Assert.Equal(["false", "true", "true", "true", "false"], Enumerable.Range(0, 5).Select(r => Cell(wb, "t", r, "重い")));
    }

    [Fact]
    public void The_first_and_the_last_of_a_column_of_times_are_told_by_when_they_are()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "events.csv"), "日時,n\n2027/03/02 10:23:45,1\n2027/03/02 9:35:04,2\n2027/03/02 18:03:47,3\n2027/03/02 9:59:05,4\n");
        Assert.Contains("  from 2027/03/02 9:35:04 to 2027/03/02 18:03:47", Inspector.Describe(Path.Combine(dir, "events.csv")));
        File.WriteAllText(Path.Combine(dir, "days.csv"), "day,n\n2027/10/1,1\n2027/1/5,2\n2027/9/30,3\n");
        Assert.Contains("  from 2027/1/5 to 2027/10/1", Inspector.Describe(Path.Combine(dir, "days.csv")));
    }
}
