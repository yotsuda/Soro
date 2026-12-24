using System.Text.RegularExpressions;

namespace Soro;

// A sentence of a page that says "every", "すべて", "どの行も", quotes the data, and holds nothing to them: "更新判定の
// {{ count(更新判定) }} 回すべてがこの形" was written with the count alone, and of four of the rows it was not so, which was
// seen only when the check was added by hand. The guide asks for a `check` wherever a finding says every one or not
// one; a number typed is told (SR268), and a claim in words beside a quote went by. Told by the words alone: what the
// sentence means is not read, and so it is said only of a sentence that quotes the data and has no claim in it or
// after its full stop. Soro-Lab r124, DESIGN.md §11.426. SR322.
public sealed partial class Workbook
{
    // (Not of "ほぼすべて", "ほとんど全部", which say it is not every one; nor of "毎回", how often, which the pages of
    // the trials said of what a run prints, not of rows held to a condition.)
    [GeneratedRegex(@"(?<!ほぼ|ほとんど|ほとんどが|ほとんどは)(?:すべて|全て|全部)|いずれも|一度も|例外なく|どれも|どの(?!よう|程度|くらい|ぐらい|ため|辺|あたり)\p{L}{1,8}?(?:にも|でも|も)|(?<![\p{L}])(?:every|always|never|each of|all of|none of|not one|without exception)(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfEveryOne();

    // What holds a sentence to the data: a check, or a question that is one already.
    [GeneratedRegex(@"^\s*check\b|(?<![\p{L}\p{Nd}_.])(?:all|none|any|only)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex HoldsToTheData();

    void SayEveryUnheld()
    {
        int told = 0;
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
                foreach (var sentence in SentencesOf(text.Text.Split('\n'), _ => false))
                {
                    if (sentence.Heading || !sentence.Said.Contains("{{", StringComparison.Ordinal)) continue;
                    var quoted = Regex.Matches(sentence.Said + "\n" + sentence.Beside, @"\{\{(.*?)\}\}").Select(m => m.Groups[1].Value).ToList();
                    if (quoted.Exists(q => HoldsToTheData().IsMatch(q))) continue;
                    // (Not of what is quoted, nor of what is said in another's words or as code.)
                    string plain = Regex.Replace(sentence.Said, @"\{\{.*?\}\}|`[^`]*`|「[^」]*」|『[^』]*』|""[^""]*""", " ");
                    if (OfEveryOne().Match(plain) is not { Success: true } word) continue;
                    if (told++ >= 6) return;
                    lock (_said) _said.Add((text.At, 1 + sentence.Line, new Diagnostic("SR322", Severity.Info,
                        $"The page '{page.Name}' (line {LineOf(text.At) + 1 + sentence.Line}): the sentence says `{word.Value}` beside what it quotes, and nothing holds it to the data: "
                        + "what is quoted is a number, and that it is so of every one is typed. Before its full stop, the claim: "
                        + "`{{ check all(TABLE where …, CONDITION) }}` (of every row), `{{ check none(TABLE where …) }}` (of not one), "
                        + "`{{ check all(TABLE by COLUMN, CONDITION OF A GROUP) }}` or `{{ only(TABLE by COLUMN, count()) }}` (the same of each group): ✓ where it holds, and where it does not, the rows", 0)));
                }
    }
}
