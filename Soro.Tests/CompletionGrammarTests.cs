using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Soro.Lsp;
using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// What completion offers, held against the grammar itself (DESIGN.md §11.306): the words of each kind of block as the
/// parser lists them when it refuses one, the words of a formula as the parser reads them (ExprParser.WordsAt), and the
/// words that follow a word at the head of a line. A word the grammar gains is offered, or one of these fails.
/// </summary>
[Collection("server settings")]
public class CompletionGrammarTests
{
    const string Head = "value limit = 250円\ntable kinds from \"kinds.csv\"\n  key kind\ntable items from \"items.csv\"\n  key id\n  col price : 円\n  col twice = price * 2\npivot byKind from items\n  rows kind\n  col all = sum(price)\n\nunit 円\n";

    static string Dir()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), "id,kind,price,bought\na,tool,100,2027-01-05\nb,server,200,2027-02-10\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(dir, "kinds.csv"), "kind,label\ntool,Tools\nserver,Servers\n", new UTF8Encoding(false));
        return dir;
    }

    // The words the parser says a block takes, as its refusal of a word it does not know lists them.
    static List<string> Listed(string header, string indent) => [.. Phrases(header, indent).Select(w => w.Split(' ')[0]).Distinct()];

    static List<string> Phrases(string header, string indent)
    {
        var wb = new Workbook(Head + header + indent + "zzz x\n", Dir());
        var said = wb.Diagnostics.Select(d => d.Message).First(m => m.Contains("'zzz'"));
        var list = Regex.Match(said, @"(?:under \w+|does not stand under \w+) \(([^)]*)\)|\(at the left edge: ([^)]*)\)") is { Success: true } m ? m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value : "";
        return [.. list.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0 && !w.StartsWith("or a row", StringComparison.Ordinal))];
    }

    // The coloring of the editor (editors/vscode/syntaxes) names the words one by one: each the parser lists is among them
    // (`level` was not, DESIGN.md §11.414).
    [Theory]
    [InlineData("", "")]
    [InlineData("table t from items\n", "  ")]
    [InlineData("pivot p from items\n  rows kind\n", "  ")]
    [InlineData("pair j from items\n  time bought\n", "  ")]
    [InlineData("compare c from items with kinds on kind\n", "  ")]
    [InlineData("fit f from items\n", "  ")]
    [InlineData("chart c from byKind\n", "  ")]
    [InlineData("view v from items\n", "  ")]
    [InlineData("solve s\n", "  ")]
    public void Every_word_a_block_takes_is_colored_at_the_head_of_its_lines(string header, string indent)
    {
        var dir = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(dir, "editors"))) dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("editors");
        using var grammar = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "editors", "vscode", "syntaxes", "soro.tmLanguage.json")));
        var rules = new List<(Regex Head, List<int> Keywords)>();
        foreach (var rule in grammar.RootElement.GetProperty("patterns").EnumerateArray())
        {
            var (text, groups) = rule.TryGetProperty("begin", out var begin) ? (begin, "beginCaptures") : rule.TryGetProperty("match", out var match) ? (match, "captures") : default;
            if (groups == null || !rule.TryGetProperty(groups, out var captures)) continue;
            rules.Add((new Regex(text.GetString()!), [.. captures.EnumerateObject().Where(c => c.Value.GetProperty("name").GetString()!.StartsWith("keyword.", StringComparison.Ordinal)).Select(c => int.Parse(c.Name))]));
        }
        bool Colored(string line, string word) => rules.Any(r => r.Head.Match(line) is { Success: true } m
            && r.Keywords.Any(k => m.Groups[k] is { Success: true } g && g.Index == indent.Length && g.Length == word.Length));
        var words = Phrases(header, indent);
        Assert.True(words.Count > 3, $"the parser's list was not found: {string.Join(", ", words)}");
        Assert.Empty(words.Where(w => !Colored(indent + w, w) && !Colored($"{indent}{w} x", w)));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("table t from items\n", "  ")]
    [InlineData("pivot p from items\n  rows kind\n", "  ")]
    [InlineData("pair j from items\n  time bought\n", "  ")]
    [InlineData("compare c from items with kinds on kind\n", "  ")]
    [InlineData("fit f from items\n", "  ")]
    [InlineData("chart c from byKind\n", "  ")]
    [InlineData("view v from items\n", "  ")]
    [InlineData("solve s\n", "  ")]
    public async Task Every_word_a_block_takes_is_offered_at_the_head_of_its_lines(string header, string indent)
    {
        var listed = Listed(header, indent);
        Assert.True(listed.Count > 3, $"the parser's list was not found: {string.Join(", ", listed)}");
        var offered = (await CompletionAuditTests.Offered(header + indent)).Select(l => l.Split(' ')[0]).ToHashSet();
        Assert.Empty(listed.Where(w => !offered.Contains(w)));
        Assert.Empty(offered.Where(o => Regex.IsMatch(o, "^[a-z]+$") && !listed.Contains(o)));
    }

    // The words of a formula: right after a value only the grammar's, where a name stands those beside the names.
    [Theory]
    [InlineData("price ", "and or not in is has starts ends line after before during at around")]
    [InlineData("count(items ", "where same by sort last and or not in is has starts ends line after before during at around")]
    [InlineData("count(items where kind is ", "not empty")]
    [InlineData("count(items where kind is not ", "empty")]
    [InlineData("count(items where kind has ", "word")]
    [InlineData("count(items sort price ", "where same by sort desc last not in is has starts ends line")]
    [InlineData("count(items after bought ", "where same by sort last and after before during at around within to")]
    [InlineData("count(items sort ", "")]
    [InlineData("sum(price same ", "")]
    [InlineData("sum(price by ", "")]                   // (`all` was offered: its brackets read as a call, refused with no place)
    [InlineData("price in ", "")]                       // a unit: any name
    [InlineData("runs(bought ", "and or is has starts ends gap")]
    [InlineData("", "not after before during at around")]      // a `where`: a time alone ends a condition of rows
    public void The_words_of_a_formula_are_those_the_parser_reads_there(string text, string words)
    {
        var calls = ExprParser.Aggregates.Concat(["any", "all", "first", "last", "next", "prev", "largest", "smallest", "runs", "changed", "if"]).ToHashSet();
        Assert.Equal(words, string.Join(" ", ExprParser.WordsAt(text, calls).Words));
    }

    // Each place, and what is offered there (the names and the functions of a formula left out of the expected: `…`).
    [Theory]
    [InlineData("table q from items\n  col x = price ", "and or not in is has starts ends line after before during at around")]
    [InlineData("table q from items\n  col x = count(items where kind is ", "not empty")]
    [InlineData("table q from items\n  col x = first(items where kind = \"tool\").", "id kind price bought twice at")]
    [InlineData("mark m = first(items where kind = \"tool\")\nvalue v = m.", "id kind price bought twice at")]
    [InlineData("value v = items[\"a\"].", "id kind price bought twice at")]
    [InlineData("table k from kinds\n  col n = count(items where kind = this.", "kind label")]
    [InlineData("table q from items\n  mark ", "where at")]
    [InlineData("mark ", "at name = …")]
    [InlineData("table q from items\n  mask ", "secrets id kind price bought twice")]
    [InlineData("table q from items\n  mask price, ", "secrets id kind bought twice")]
    [InlineData("book\n  mask ", "secrets")]
    [InlineData("book\n  zone ", "+09:00 Z local")]
    [InlineData("table q from items\n  written ", "+09:00 Z local")]
    [InlineData("book\n  weekend ", "Mon Tue Wed Thu Fri Sat Sun none")]
    [InlineData("book\n  weekend Sat, ", "Mon Tue Wed Thu Fri Sun")]
    [InlineData("table q from items\n  format \"[{t:", "datetime date time int number word hex text level")]
    [InlineData("pivot p from items\n  rows m = bought.yearMonth ", "every")]
    [InlineData("pair j from items\n  time bought\n  end ", "name = … name = next")]
    [InlineData("pair j from items\n  time bought\n  gap 前 ", "to")]
    [InlineData("pair j from items\n  time bought\n  gap 前 to 後 ", "over")]
    [InlineData("pair j from items\n  time bought\n  gap 前 to 後 over ", "usual")]
    [InlineData("pair j from items\n  time bought\n  stripes ", "gray blue green orange violet off")]
    [InlineData("fit f from items\n  y price\n  x price\n  through ", "origin")]
    [InlineData("solve s\n  subject ", "to")]
    [InlineData("about\n  {{ items ", "show where marked around overview sort top by at after before during")]
    [InlineData("about\n  {{ check price ", "and or not in is has starts ends line after before during at around")]
    [InlineData("table q from items\n  mark where kind ", "and or not in is has starts ends line after before during at around")]
    [InlineData("table q from items\n  exclude price ", "and or not in is has starts ends line after before during at around")]
    public async Task What_follows_a_word_is_offered(string place, string offered)
    {
        Assert.Equal(offered, string.Join(" ", await CompletionAuditTests.Offered(place)));
    }

    [Fact]
    public async Task Inside_an_aggregate_over_a_table_its_columns_are_offered()
    {
        var labels = await CompletionAuditTests.Offered("table k from kinds\n  col n = count(items where ");
        Assert.Contains("price", labels);                  // a column of items, the rows gone over
        Assert.DoesNotContain("label", labels);            // a column of kinds is `this.label`
        Assert.Contains("this", labels);
        Assert.Contains("price", await CompletionAuditTests.Offered("mark m = first(items where "));
    }

    [Fact]
    public void Every_word_a_question_is_offered_is_one_it_reads()
    {
        var wb = new Workbook(Head + "table logs from items\n  col t = datetime(text(bought) + \" 00:00\")\n  time t\n  mark where kind = \"tool\"\n", Dir());
        var asked = new Dictionary<string, string>
        {
            ["show"] = "logs show kind", ["where"] = "logs where kind = \"tool\"", ["marked"] = "logs marked", ["around"] = "logs around first(logs).t within 1d",
            ["overview"] = "logs overview", ["sort"] = "logs sort price", ["top"] = "logs top 1", ["by"] = "logs by kind", ["at"] = "logs at \"items.csv:2\"",
            ["after"] = "logs after first(logs).t", ["before"] = "logs before first(logs).t", ["during"] = "logs during first(logs) to last(logs)",
        };
        Assert.Equal(asked.Keys.Order(), Server.QuestionWords.Select(w => w.Word).Order());
        foreach (var (word, question) in asked)
            Assert.False(Regex.IsMatch(wb.Query(question), @"^cannot read|unexpected '"), $"{word}: {wb.Query(question)}");
    }

    [Fact]
    public void Every_type_of_a_format_offered_is_one_it_reads()
    {
        foreach (var type in PatternRows.Types) PatternRows.FromFormat($"{{x:{type}}} {{rest}}");
        Assert.Throws<SyntaxException>(() => PatternRows.FromFormat("{x:zzz} {rest}"));
    }
}
