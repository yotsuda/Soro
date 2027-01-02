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
    // ("どの X も" with blanks and figures in X, up to 16 letters: "どのサーバーへの ping も", "どの Error 行も", "どの行の前後
    // 30 分にも" were not the word, a name in Latin letters standing between blanks. Soro-Lab r152, DESIGN.md §11.538.)
    [GeneratedRegex(@"(?<!ほぼ|ほとんど|ほとんどが|ほとんどは)(?:すべて|全て|全部)|いずれも|一度も|例外なく|どれも|どの(?!よう|程度|くらい|ぐらい|ため|辺|あたり)[\p{L}\p{Nd} ]{1,16}?(?:にも|でも|も)|(?<![\p{L}])(?:every|always|never|each of|all of|none of|not one|without exception)(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfEveryOne();

    // What holds a sentence to the data: a check, or a question that is one already.
    [GeneratedRegex(@"^\s*check\b|(?<![\p{L}\p{Nd}_.])(?:all|none|any|only)\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex HoldsToTheData();

    // "The rest", "ほかは", "残りは", "それ以外は": of every row but those just counted. Said as "every" is where the sentence
    // holds nothing to the data; and said after the sentence's claim too, which is of what stands before it: "1 日を超える
    // のはこの {{ count(longQuiet) }} 回だけで {{ check count(longQuiet) = 2 }}、ほかは 1 日おきの報告の間" had its ✓, and of
    // the other 94, 28 were not a day apart. (The other words are not told after a claim: "すべて" there says again, more
    // often than not, what the claim holds.) Soro-Lab r138, DESIGN.md §11.525.
    [GeneratedRegex(@"(?:その他|ほか|他|残り|以外)(?:の\p{L}{1,8}?)?[はも]|(?<![\p{L}])(?:the rest|the others|all others|all the others|everything else|all else)(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OfTheRest();

    void SayEveryUnheld()
    {
        int told = 0;
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
                foreach (var sentence in SentencesOf(text.Text.Split('\n'), _ => false))
                {
                    if (sentence.Heading || !sentence.Said.Contains("{{", StringComparison.Ordinal)) continue;
                    if (Regex.Matches(sentence.Beside, @"\{\{(.*?)\}\}").Any(m => HoldsToTheData().IsMatch(m.Groups[1].Value))) continue;
                    // (Where the last claim of the sentence ends: what it holds stands before it.)
                    int held = Regex.Matches(sentence.Said, @"\{\{(.*?)\}\}").Where(m => HoldsToTheData().IsMatch(m.Groups[1].Value)).Select(m => m.Index + m.Length).DefaultIfEmpty(0).Max();
                    // (Not of what is quoted, nor of what is said in another's words or as code.)
                    // (In their place, as long, what is no letter and no blank: the words are not read across a quote.)
                    string plain = Regex.Replace(sentence.Said, @"\{\{.*?\}\}|`[^`]*`|「[^」]*」|『[^』]*』|""[^""]*""", m => new string('￼', m.Length));
                    // ("The rest" with nothing quoted after it: "ほかの時期は {{ count(a) - count(b) }} 行だけ" counts the rest, and
                    // "最古の残りは {{ 最初.at }}" names one of them, which the quote holds. Both were told, of the pages of
                    // the trials, before this was asked.)
                    Match? Unquoted(int from)
                    {
                        for (var m = OfTheRest().Match(plain, from); m.Success; m = m.NextMatch())
                            if (sentence.Said.IndexOf("{{", m.Index, StringComparison.Ordinal) < 0) return m;
                        return null;
                    }
                    if (held > 0)
                    {
                        if (Unquoted(held) is not { } rest) continue;
                        if (told++ >= 6) return;
                        lock (_said) _said.Add((text.At, 1 + sentence.Line, new Diagnostic("SR322", Severity.Info,
                            $"The page '{page.Name}' (line {LineOf(text.At) + 1 + sentence.Line}): the sentence says `{rest.Value}` after its claim, and the claim is of what stands before it: nothing holds what is said of the rest to the data. "
                            + "A claim of its own after it, before the full stop: `{{ check all(TABLE where not …, CONDITION) }}` (of every row of the rest), "
                            + "`{{ check none(TABLE where not … and …) }}` (of not one): ✓ where it holds, and where it does not, the rows", 0)));
                        continue;
                    }
                    if ((OfEveryOne().Match(plain) is { Success: true } every ? every : Unquoted(0)) is not { } word) continue;
                    if (told++ >= 6) return;
                    lock (_said) _said.Add((text.At, 1 + sentence.Line, new Diagnostic("SR322", Severity.Info,
                        $"The page '{page.Name}' (line {LineOf(text.At) + 1 + sentence.Line}): the sentence says `{word.Value}` beside what it quotes, and nothing holds it to the data: "
                        + "what is quoted is a number, and that it is so of every one is typed. Before its full stop, the claim: "
                        + "`{{ check all(TABLE where …, CONDITION) }}` (of every row), `{{ check none(TABLE where …) }}` (of not one), "
                        + "`{{ check all(TABLE by COLUMN, CONDITION OF A GROUP) }}` or `{{ only(TABLE by COLUMN, count()) }}` (the same of each group): ✓ where it holds, and where it does not, the rows", 0)));
                }
    }
}
