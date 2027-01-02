using System.Text;
using System.Text.RegularExpressions;
using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // The parts of a question of rows: `TABLE`, `TABLE show A, B`, `TABLE where CONDITION`, `TABLE show A, B where CONDITION`
    // (the columns, as `show` chooses them under a table, before the rows: DESIGN.md §11.89; ShowFirst has put them so).
    // The words are those that stand at the top: a `where` in brackets is the formula's it stands in (`n = count(t where
    // t.時刻 > 時刻)` was cut at it, and its `)` said to be unexpected. DESIGN.md §11.124). Null: no such question.
    static (string Table, string? Show, string? Where)? RowParts(string text)
    {
        text = text.Trim();
        int where = TopLevel(text, " where ");
        string head = where < 0 ? text : text[..where];
        int show = TopLevel(head + " ", " show ");
        string table = (show < 0 ? head : head[..show]).Trim();
        if (!Lexer.IsName(table)) return null;
        return (table, show < 0 ? null : head[Math.Min(head.Length, show + 6)..].Trim(), where < 0 ? null : text[(where + 7)..].Trim());
    }

    // `ROWS around MOMENTS WINDOW`: the rows asked of (as RowParts reads them), the moments, and how long about them.
    static (string Table, string? Show, string? Where, string Moments, string Window)? AroundParts(string text)
    {
        text = text.Trim();
        if (TopLevel(text, " around ") is not (>= 0 and var at) || BookParser.BeforeAround(text[..at], text[at..]) is not { } before || RowParts(before) is not var (table, show, where)) return null;
        if (MomentsAndWindow(text[(at + 8)..]) is not var (moments, window))
            // (No length of time after the moments: said with how it is written, not as a word that cannot be read.)
            return (table, show, where, text[(at + 8)..].Trim(), "");
        // (A `where` after the window chooses rows as one before `around` does, and is read so: `around` and `where` both
        // say which rows, and either order means one thing. It was refused, "`where` comes before `around`". Soro-Lab r97,
        // DESIGN.md §11.360.)
        if (TopLevel(window, " where ") is >= 0 and var after)
        {
            string more = " " + window[(after + 7)..].Trim() + " ";
            window = window[..after].Trim();
            // (`top`, `sort` after that condition are no part of it: left after the window, where what is said of them
            // is said, OrderAfter. They were "cannot read the condition: unexpected 'top'".)
            if (new[] { " top ", " sort " }.Select(w => TopLevel(more, w)).Where(at => at >= 0).DefaultIfEmpty(-1).Min() is >= 0 and var order)
                (more, window) = (more[..order], window + more[order..].TrimEnd());
            more = more.Trim();
            where = where == null ? more : $"({where}) and ({more})";
        }
        return (table, show, where, moments, window);
    }

    // What follows `around`: the moments, and the window after them, from its first word outside brackets (`around (logs
    // where … after this within 5min) within 3 rows`). Null: no window.
    static (string Moments, string Window)? MomentsAndWindow(string said)
    {
        said = said.Trim();
        int from = new[] { " within ", " before ", " after " }.Select(w => TopLevel(said, w)).Where(at => at > 0).DefaultIfEmpty(-1).Min();
        // (A bracket opened or closed too many: the window as it stands, for what is wrong to be said of the brackets.)
        if (from < 0 && !Balanced(said) && Regex.Match(said, @"\s(?:within|before|after)\s") is { Success: true, Index: > 0 } any) from = any.Index;
        return from < 0 ? null : (said[..from].Trim(), said[from..].Trim());
    }

    // `ROWS marked`, `ROWS marked within 5 rows`, `ROWS marked within 30s`: the rows asked of, and how far about each marked one.
    static (string Table, string? Show, string? Where, string? Window)? MarkedParts(string text)
    {
        text = text.Trim();
        if (TopLevel(text + " ", " marked ") is not (>= 0 and var at) || RowParts(text[..at]) is not var (table, show, where)) return null;
        string tail = text[Math.Min(text.Length, at + 8)..].Trim();
        // (A `where` after it, as after `around`: either order. DESIGN.md §11.360.)
        if (TopLevel(" " + tail, " where ") is >= 0 and var after)
        {
            string more = (" " + tail)[(after + 7)..].Trim();
            tail = (" " + tail)[..after].Trim();
            where = where == null ? more : $"({where}) and ({more})";
        }
        if (tail.Length == 0) return (table, show, where, null);
        // (A number alone, `marked 5`: said with how it is written.)
        // (`top`, `sort` right after it: a question of the marked rows too, for what is said of the word. OrderAfter.)
        return tail.All(char.IsAsciiDigit) || Regex.IsMatch(tail, @"^(?:within|before|after)\s+.+$|^(?:top|sort)\b") ? (table, show, where, tail) : null;
    }

    /// <summary>
    /// Answers a question without changing the book. `TABLE` or `TABLE where CONDITION` lists rows
    /// (`TABLE show COLUMN, COLUMN` with or without a condition after it: those columns of them, in that order);
    /// anything else is an expression, as in a `value` line: `sum(明細.金額 where 役割 = "実装")`.
    /// </summary>
    /// <para><paramref name="places"/>: rows are listed with where each is written (`db.csv:3`, as `mark at` names it). A list of marked rows always is. Null: so for the rows of a table that reads files (a row of a pivot, or of a table written in the book, is in none).</para>
    public string Query(string text, int maxRows = 50, bool? places = null) =>
        // (What the book made for itself of a pair or a compare with a `where` is said by the name written: ByItsName.)
        ByItsName(Answered(text, maxRows, places));

    /// <summary>
    /// The questions of one asking, a `;` between them: `logs show n = count() by level; jobs where took > 10min top 5`.
    /// Null when it is one. (A comma after a question of rows is the question's own, its columns and keys, so two of
    /// them with a comma between were refused, "one is asked at a time": four readers of seven wrote them so, each a
    /// call more. Soro-Lab kits/cases, 2026-12-26, DESIGN.md §11.472.)
    /// </summary>
    internal static List<string>? Several(string text)
    {
        if (!text.Contains(';')) return null;
        var parts = BookParser.SplitOutside(text, ';').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        return parts.Count > 1 ? parts : null;
    }

    string Answered(string text, int maxRows, bool? places)
    {
        // (Each under what was asked, where its answer does not begin with that: which rows are whose is read off.)
        if (Several(text) is { } several)
            return EachAsked(several, one => Query(one, maxRows, places) is var its && (NotAnswered.Value is { Value: true } || its.StartsWith(one, StringComparison.Ordinal)) ? its : $"{one}\n{its}");
        // (A table the book does not have, asked of: said so before the question is read any further. §11.234.)
        if (NoSuchTable(text) is { } none) return No(none);
        // (`g in 外れ値も入れた場合`: asked of a scenario, as a page quotes it. A quote is a question, and the same
        // words asked here were read as a unit, "Soro does not know how many 外れ値も入れた場合 that is": what was
        // tried as a question could not be the quote. DESIGN.md §11.293.)
        if (InScenario(text) is var (asked, scenario))
        {
            var (there, wrong) = Variants.BookOf(this, scenario);
            return there == null ? No(wrong!) : there.Query(asked, maxRows, places);
        }
        // (`all(…), count(…), logs show … where …`: each answered in turn, the question of rows with the commas after it.)
        var q = Question.Read(text);
        if (q.With(name => _tables.ContainsKey(name)) is var (formulas, question, apart))
            return apart != null ? No(apart) : EachAsked([.. formulas, question], one => Query(one, maxRows, places));
        // (`order by` and `limit` of SQL, wherever in a question they stand: said with how Soro writes them. After a
        // condition or a `sort` they were "unexpected 'desc'", "write the columns to sort by". DESIGN.md §11.293.)
        if (AsSqlOrders(text) is { } sql) return No(sql);
        if (q.Columns is var (onTable, added, rest, badCols)) return (badCols ?? ColumnsWrong(added)) is { } badColumns ? No(badColumns) : WithColumns(onTable, added, rest, maxRows, places);
        if (GroupsOfPart(text) is { } ofPart) return No(ofPart);
        // (What is said of the groups made for the question, by the words it wrote: OfGroupsWritten.)
        if (SortedAsked(text) is { } sorting) return sorting.OfGroupsWritten(sorting.WrongAsked() is { } wrongAsked ? No(wrongAsked) : sorting.Query(text, maxRows, places));
        if (Wider(text) is { } wider) return wider.Query(text, maxRows, places);
        text = q.Text;
        var (before, counted) = (_notWhole.Value, new long[1]);
        _notWhole.Value = counted;
        string answer;
        try { answer = Asked(q, maxRows, places); }
        finally { _notWhole.Value = before; }
        // (`\\w` in a pattern of a question: said before an answer of none, which it is for it. §11.155, §11.157.)
        if (TwoBackslashes(text) is { } twice && Regex.IsMatch(answer, @"=> 0\s*$|=> empty\s*$|: 0 of |\b0 rows\b", RegexOptions.Multiline)) answer = $"({twice})\n{answer}";
        // (A row that was cut and could not be read from its file, which is gone or was written anew: searched as it is
        // kept, and said. DESIGN.md §11.134.)
        if (Interlocked.Read(ref counted[0]) is > 0 and var unread)
            answer = $"(Not looked through: {(unread == 1 ? "a row that was cut" : $"{unread:#,0} rows that were cut")} could not be read whole from {(unread == 1 ? "its file" : "their files")} (a file gone or written anew since the book was read: read the book again, soro_readBook; or one written in UTF-16, which SR265 of the book says); searched as far as a row keeps, {PatternRows.MostCarried} characters of the lines under it.)\n{answer}";
        // (`and` and `or` side by side without parentheses: how it was read, before the answer, where it is read before the
        // rows are (after a table of 60 rows it was passed over). DESIGN.md §11.105, §11.108.)
        if (MixedIn(text) is { } read) answer = $"(`and` and `or` without parentheses: read as {read}. Write the parentheses as it is meant.)\n{answer}";
        // (A time held between two written by hand, `時刻 >= … and 時刻 <= …`: the words of time say it, and take a row or a
        // mark in place of a time. Soro-Lab r83, DESIGN.md §11.337.)
        if (Regex.Match(text, $@"\b(?<c>[\p{{L}}_][\p{{L}}\p{{Nd}}_]*)\s*(?<o1>>=|>)\s*(?<a>{TimeByHand})\s+and\s+\k<c>\s*(?<o2><=|<)\s*(?<b>{TimeByHand})") is { Success: true } between
            && Tables.Any(t => text.Contains(t.Name, StringComparison.Ordinal) && TimeOf(t)?.Name == between.Groups["c"].Value))
        {
            string a = between.Groups["a"].Value, b = between.Groups["b"].Value;
            answer = (between.Groups["o1"].Value, between.Groups["o2"].Value) switch
            {
                (">=", "<=") => $"(`{between.Value}` is `during {a} to {b}`, both of it, said of the rows with no column before it, `TABLE during … to …`, `TABLE where CONDITION during … to …`: so a row or a mark is said in place of a time)",
                (">", "<") => $"(`{between.Value}` is `after {a} before {b}`, neither of it, said of the rows with no column before it, `TABLE after … before …`, `TABLE where CONDITION after … before …`: so a row or a mark is said in place of a time)",
                _ => null,
            } is { } said ? $"{said}\n{answer}" : answer;
        }
        // (`line() >= 50 and line() <= 56`, to see a row among those beside it: so many rows from its place say it. (Not
        // `during "FILE:50" to "FILE:56"`, which is by the times of the two.) Soro-Lab r113, DESIGN.md §11.409.)
        if (Regex.Match(text, @"\bline\(\)\s*>=?\s*(\d{1,9})\s+and\s+line\(\)\s*<=?\s*(\d{1,9})\b") is { Success: true } range && int.Parse(range.Groups[2].Value) - int.Parse(range.Groups[1].Value) is >= 0 and <= 100)
            answer = $"(`{range.Value}`: the rows beside one row are said from its place, `TABLE around \"FILE:LINE\" within 3 rows`)\n{answer}";
        if (AcrossFiles(text) is { } across) answer = $"({across})\n{answer}";
        // (Rows with nothing to compare, taken by a `!=`: before the answer they make up. SR313, DESIGN.md §11.396.)
        foreach (var taken in EmptiesTakenBy(q)) answer = $"({taken})\n{answer}";
        // (A number a column is, held as a text that not every row writes it as. SR324, DESIGN.md §11.429.)
        foreach (var asText in NumbersAsTextBy(q)) answer = $"({asText})\n{answer}";
        // (A number looked for that finds no row, and is written within longer ones. SR331, DESIGN.md §11.529.)
        foreach (var goesOn in NumbersGoOnBy(q)) answer = $"({goesOn})\n{answer}";
        // (A value a column is held against that is in none of its cells: an answer of none is of it. DESIGN.md §11.416.)
        foreach (var nowhere in HeldNowhereBy(q)) answer = $"({nowhere})\n{answer}";
        // (A `by` asked with an empty key: SR314, DESIGN.md §11.397.)
        foreach (var empty in EmptyKeysBy(q)) answer = $"({empty})\n{answer}";
        // (`gap usual` of rows too few to have a usual time: SR316, DESIGN.md §11.408.)
        foreach (var few in FewToBeUsualBy(text)) answer = $"({few})\n{answer}";
        // (A pair of `gap … over usual` with no row: what the measure is here. DESIGN.md §11.520.)
        foreach (var noGap in NoneOverUsualBy(text)) answer = $"({noGap})\n{answer}";
        // (A pair `by K` whose rows count its source by the time alone: SR318, DESIGN.md §11.415.)
        foreach (var every in OfEveryKeyBy(q)) answer = $"({every})\n{answer}";
        // (`same K` asked by a row of a pair that is of more than one K: SR326, DESIGN.md §11.434.)
        foreach (var oneEnd in SameOfOneEndBy(q)) answer = $"(SR326: {oneEnd})\n{answer}";
        // (An average of counts that are all one number: how "each has so many" is said. SR319, DESIGN.md §11.419.)
        foreach (var each in AsManyEachBy(text)) answer = $"({each})\n{answer}";
        // (Rows whose text was cut, and the question looks through it: before the answer alike. DESIGN.md §11.117.)
        // (Whatever it says besides cells, as the row a mistake was met at: without what looks like a secret, when the book
        // masks secrets.)
        return Hidden(CutIn(text) is { } cut ? $"{cut}\n{answer}" : answer);
    }

    // Several things asked with commas between them, each answered in turn. One of them that goes unanswered (it cannot
    // be read, a name it says is not there, it comes to an error) is said so under itself, and the others are answers:
    // the whole was marked not answered, ten answers of eleven read as an error for one name. All of them: not answered.
    // Soro-Lab r125, DESIGN.md §11.428, §11.467.
    string EachAsked(IReadOnlyList<string> each, Func<string, string> ask)
    {
        var asker = NotAnswered.Value;
        var answers = new List<string>();
        int unanswered = 0;
        foreach (var one in each)
        {
            var its = new System.Runtime.CompilerServices.StrongBox<bool>();
            NotAnswered.Value = its;
            try { answers.Add(ask(one)); }
            finally { NotAnswered.Value = asker; }
            if (its.Value)
            {
                unanswered++;
                // (Why, alone, says nothing of which: under what was asked.)
                if (!answers[^1].StartsWith(one, StringComparison.Ordinal)) answers[^1] = $"{one}\n  not answered: {answers[^1]}";
            }
        }
        if (unanswered == each.Count) No("");
        return (unanswered > 0 && unanswered < each.Count ? $"({unanswered} of the {each.Count} asked {(unanswered == 1 ? "is" : "are")} not answered, as said under {(unanswered == 1 ? "it" : "each")}; the rest are.)\n\n" : "") + string.Join("\n\n", answers);
    }

    // What is asked with commas between, formulas and then a question of a table's rows or groups, `all(…), count(…), logs
    // col 版 = … show 時刻, 版 where …`: the formulas, and the question. A comma after the question's table is the
    // question's (its columns, its keys), so there is one of them, the last: where it stands among them, what goes with
    // which can be read one way. It was refused, "a question of rows is a call of its own", and of a `col` in words that
    // did not say so: what is to be made sure of together was asked in as many calls. Soro-Lab r91, r107, DESIGN.md
    // §11.399. Null: no such list (`Wrong`: a second question after the first).
    static (List<string> Formulas, string Question, string? Wrong)? WithQuestion(string text, Func<string, bool> isTable)
    {
        if (!text.Contains(',')) return null;
        var parts = Syntax.BookParser.SplitOutside(text, ',');
        int first = parts.FindIndex(p => QuestionHead().Match(p) is { Success: true } head && isTable(head.Groups[1].Value));
        if (first < 0 || parts.Take(first).Any(p => p.Trim().Length == 0)) return null;
        // (A comma where the question can take none, after its condition or its `top N`: what follows is another. It was
        // read as a part of the condition, and the whole was "unexpected 'top'". Soro-Lab r109, DESIGN.md §11.403.)
        for (int i = first; i + 1 < parts.Count; i++)
        {
            string asked = string.Join(",", parts.Skip(first).Take(i - first + 1)).Trim(), next = parts[i + 1].Trim();
            if (!Ended(asked) || asked.Length > 0 && char.IsDigit(asked[^1]) && next.Length > 0 && char.IsDigit(next[0])) continue;
            if (QuestionHead().Match(next) is { Success: true } other && isTable(other.Groups[1].Value))
                return ([], "", $"'{string.Join(",", parts.Skip(i + 1)).Trim()}' is a second question of rows, after '{asked}': one is asked at a time, last, after any formulas (`count(…), max(…), TABLE show A, B where …`). Ask the two apart, or with a `;` between them (`TABLE show A where …; OTHER show B`)");
            if (Regex.IsMatch(next, @"^[\p{L}_][\p{L}\p{Nd}_]*\("))
                return ([], "", $"'{next}' stands after a question of rows, '{asked}': the question goes last, after the formulas (`{next}, {asked}`)");
        }
        // (Of the words that begin no column of the first: `logs show A, 失敗 show B`.)
        if (parts.Skip(first + 1).FirstOrDefault(p => QuestionHead().Match(p) is { Success: true } next && next.Groups[2].Value is "show" or "col" or "overview" or "marked" && isTable(QuestionHead().Match(p).Groups[1].Value)) is { } second)
            return ([], "", $"'{second.Trim()}' is a second question of rows: the commas after the first ('{parts[first].Trim()}') are its own, so one is asked at a time, last, after any formulas (`count(…), max(…), TABLE show A, B where …`); two with a `;` between them (`TABLE show A, B; OTHER show C`)");
        return first == 0 ? null : ([.. parts.Take(first).Select(p => p.Trim())], string.Join(",", parts.Skip(first)).Trim(), null);
    }

    // Whether a question of rows is written to where no comma goes on with it: after `top N`, or in a condition (`where`,
    // `having`) that no part with a list of its own (`show`, `by`, `sort`, the moments of `around`) follows.
    static bool Ended(string asked)
    {
        if (Regex.IsMatch(asked, @"\stop\s+[0-9]+$")) return true;
        int Last(string word)
        {
            int last = -1;
            for (int at = TopLevel(asked + " ", $" {word} "); at >= 0; at = TopLevel(asked + " ", $" {word} ", at + word.Length + 1)) last = at;
            return last;
        }
        return Math.Max(Last("where"), Last("having")) is >= 0 and var condition && new[] { "show", "col", "by", "sort", "around" }.All(list => Last(list) < condition);
    }

    [GeneratedRegex(@"^\s*([\p{L}_][\p{L}\p{Nd}_]*)\s+(show|col|where|by|sort|top|around|marked|at|overview)\b")]
    private static partial Regex QuestionHead();

    const string TimeByHand = @"\d{4}-\d{2}-\d{2}(?:[ T]\d{1,2}:\d{2}(?::\d{2}(?:\.\d+)?)?)?";

    // `prev(内容)` or `next(…)` without `by`, asked of a table of many files: it goes along all their rows in the table's
    // order, and the row before a file's first is another file's, written by another run. "Is the row before Chk the one
    // that says BITS" came to 9 rows that were not, and 8 of them were the first of their file, the row before them the
    // last of another; nothing said so. The window is the table's order, as `cumsum`, `runs` and `changed` are, and a
    // log turned over goes on in the next file: what the row before is stays as it is, and is said where it crosses a
    // file. In a question only: a book that means it would be told so for ever, with no other way to say it. Null: no
    // such window, or it crosses none. Soro-Lab r86, DESIGN.md §11.340.
    string? AcrossFiles(string text)
    {
        foreach (Match m in Regex.Matches(text, @"\b(?:prev|next)\("))
        {
            int open = m.Index + m.Length - 1, depth = 0, close = -1;
            for (int i = open; i < text.Length && close < 0; i++)
                if (text[i] == '(') depth++;
                else if (text[i] == ')' && --depth == 0) close = i;
            if (close < 0) continue;
            string said = text[m.Index..(close + 1)];
            CallExpr call;
            try { if (ExprParser.Parse(said).Root is not CallExpr { Name: "prev" or "next", By.Count: 0 } c) continue; call = c; }
            catch (SyntaxException) { continue; }
            // (Of which table: one named in it, `prev(logs.内容)`; else of the aggregate it stands in, `count(logs where …)`,
            // the nearest outward; else the table a question of rows asks of.)
            TableData? t = (call.Arg is PathExpr { Segs: [NameSeg named, _, ..] } ? FindTable(named.Name) : null) ?? Within(m.Index);
            if (t == null && RowParts(text) is var (asked, _, _)) t = FindTable(asked);
            if (t == null) continue;
            var (crossed, files) = Crossing(t);
            if (crossed == 0) continue;
            // (Each file but one begins after another's row, and ends before one: the rest are rows of files written at once.)
            int amid = crossed - (files.Count - 1);
            string by = OfFile(t) is { } ofFile
                ? $"{call.Name}({said[(said.IndexOf('(') + 1)..^1].Trim()} by {ofFile})"
                : $"{call.Name}({said[(said.IndexOf('(') + 1)..^1].Trim()} by file), with `col file = file()` under '{t.Name}'";
            string where = call.Name == "prev" ? "before" : "after";
            return $"`{said}` goes along the rows of '{t.Name}' in its order, its {files.Count:#,0} files together: the row {where} is of another file at {crossed:#,0} {(crossed == 1 ? "place" : "places")} "
                + $"({(call.Name == "prev" ? "the first row of each file but the first" : "the last row of each file but the last")}{(amid > 0 ? $", and {amid:#,0} where files were written at the same time" : "")}). The row {where} in the same file: {by}";
        }
        // (So many rows from the row that asks, within an aggregate, alike: `any(完了 after this within 1 rows)`. Of a row
        // named, the rows listed say their places themselves. DESIGN.md §11.409.)
        foreach (Match m in Regex.Matches(text, @"\b(?:after|before|around)\s+this\s+(?:within|before|after)\s+(?>\S+)\s+rows?\b(?:\s+after\s+(?>\S+)\s+rows?\b)?(?!\s+same\b)"))
        {
            if (Within(m.Index) is not { } asked) continue;
            var t = CountedAlong(asked);
            var (crossed, files) = Crossing(t);
            if (crossed == 0) continue;
            return $"`{m.Value}` counts along the rows of '{t.Name}' in its order, its {files.Count:#,0} files together: the next row is of another file at {crossed:#,0} {(crossed == 1 ? "place" : "places")}. Among the rows of the same file: `{m.Value} same {OfFile(t) ?? "file"}`{(OfFile(t) == null ? $", with `col file = file()` under '{t.Name}'" : "")}";
        }
        return null;

        // The table of the aggregate a place of the question stands in, the nearest outward.
        TableData? Within(int at)
        {
            TableData? t = null;
            for (int i = at - 1, d = 0; t == null && i >= 0; i--)
            {
                if (text[i] == ')') d++;
                else if (text[i] == '(' && d-- == 0 && Regex.Match(text[(i + 1)..], @"^\s*([\p{L}_][\p{L}\p{Nd}_]*)\b") is { Success: true } head) { t = FindTable(head.Groups[1].Value); d = 0; }
            }
            return t;
        }
        // At how many places the next row of a table is of another file, and its files.
        (int Crossed, HashSet<string> Files) Crossing(TableData t)
        {
            int crossed = 0;
            string? before = null;
            var files = new HashSet<string>(Workbook.PathComparer);
            for (int r = 0; r < t.RowCount; r++)
            {
                if (RowPlace(t, r) is not var (file, _)) continue;
                if (before != null && !string.Equals(file, before, Workbook.PathComparison)) crossed++;
                files.Add(file);
                before = file;
            }
            return (crossed, files);
        }
        static string? OfFile(TableData t) => t.Columns.FirstOrDefault(c => c.Decl?.Formula?.Text.Trim() is "file()" or "stem()" or "path()")?.Name;
    }

    /// <summary>
    /// `QUESTION in SCENARIO`, at the end of a question or a quote: the question, and the scenario of the book it is asked
    /// in. Null: it ends in no scenario's name (`長さ in m`, of a unit, is the expression it was).
    /// </summary>
    (string Asked, string Scenario)? InScenario(string written) =>
        Regex.Match(written.Trim(), @"^(?<q>.+?)\s+in\s+(?<n>[\p{L}_][\p{L}\p{Nd}_]*)$", RegexOptions.Singleline) is { Success: true } said
            && Decl.Scenarios.Any(s => s.Name == said.Groups["n"].Value) ? (said.Groups["q"].Value.Trim(), said.Groups["n"].Value) : null;

    /// <summary>
    /// Set, when one asks (the MCP server), to learn whether a question went unanswered: it could not be read, named
    /// what is not there, or could not be worked out. The answer is the text all the same, which says why; this tells it
    /// from an answer without reading it (`isError`. §11.235). Null: nobody asks.
    /// </summary>
    public static readonly AsyncLocal<System.Runtime.CompilerServices.StrongBox<bool>?> NotAnswered = new();

    /// <summary>Why a question went unanswered, as the answer says it: and so marked, for one who asks (<see cref="NotAnswered"/>).</summary>
    static string No(string why)
    {
        if (NotAnswered.Value is { } box) box.Value = true;
        return why;
    }

    /// <summary>
    /// A question of a table the book does not have (`全体 overview`, `ログ where …`: a name, and what goes after a table's
    /// name): said as everywhere, with the tables there are, and one whose name differs only in its case. Null: not such
    /// a question. (It was said as a question that could not be read, "unexpected 'overview'". §11.234.)
    /// </summary>
    string? NoSuchTable(string query)
    {
        var asked = Regex.Match(query.Trim(), @"^([\p{L}_][\p{L}\p{Nd}_]*)\s+(overview|show|where|around|marked|at|sort|top|col|by|having|after|before|during)\b");
        if (!asked.Success) return null;
        var name = asked.Groups[1].Value;
        if (FindTable(name) != null || Views.Any(v => v.Name == name)) return null;
        var near = Tables.Select(t => t.Name).FirstOrDefault(t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase));
        return $"unknown table '{name}' (tables: {TableNames()}){(near != null ? $"; there is '{near}'" : "")}";
    }


    // The book as one that speaks of the columns a question names, when it left some of them aside (a column of a file
    // read in outline that the book does not name: not read whole, and text whatever it holds; DESIGN.md 10.8, §11.125):
    // the version after this one, the same text, those columns read as the ones the book names are, whole and once, and
    // of the kind their rows say. Null: the question names none of them, and this book answers.
    // (Asked of the book as it was, `max(t.時刻) - min(t.時刻)` said the times were text, of a file soro_inspectFile had
    // said held times; and `t show max(len(文)) by 番` read a cell at a time from the disk, wherever the rows of each group
    // were in the file: 135 seconds of 200,000 rows.)
    // A name is spoken of as the book speaks of one: it stands in the text asked, be it part of another word (too many
    // columns read is slow, too few would be wrong). Kept, and made wider by the next question that names another.
    Workbook? Wider(string asked)
    {
        // (A book calculated on part of its files is asked as it is: read again, it would read them all.)
        if (Sampled.Count > 0) return null;
        HashSet<string>? named = null;
        // (Of the tables the book makes of its own too: a file of a table of several sources.)
        foreach (var t in _keyed.Values)
        {
            if (t.Aside.Count == 0) continue;
            foreach (var c in t.Columns)
                if (IsAside(t, c) && asked.Contains(c.Name, StringComparison.Ordinal)) (named ??= []).Add(c.Name);
        }
        if (named == null) return null;
        lock (_widening)
        {
            if (_wider is { _spoken: { } spoken } known && named.IsSubsetOf(spoken)) return known;
            if (_wider?._spoken is { } before) named.UnionWith(before);
            if (_spoken != null) named.UnionWith(_spoken);
            return _wider = new Workbook(Text, BaseDir, _sources, default, _wider ?? this, null, named);
        }
    }

    Workbook? _wider;
    readonly object _widening = new();

    // ---- a question with columns of its own: `TABLE col NAME = FORMULA, … show … where … by …` (DESIGN.md §11.126) ----

    const string ColHow = "the columns of a question, after its table and before the rest: TABLE col NAME = FORMULA, NAME = FORMULA show … where … by …";

    // The parts of such a question: the table, the columns, and the question that is left (` show … where …`, as it
    // follows the table's name). Null: it has none. `Wrong`: it has, and they cannot be read so.
    // (`robot col 所要 = timespan(match(内容, "Duration:([\d:.]+)")) show max(所要), median(所要) where …`: the formula was
    // written three times, once in each thing asked; named in `show`, it was no column for the next to read.)
    static (string Table, List<(string Name, string Formula)> Columns, string Left, string? Wrong)? ColParts(string text)
    {
        if (ColHead.Match(text.Trim()) is not { Success: true } head) return null;
        string after = " " + text.Trim()[head.Length..] + " ";
        int end = after.Length;
        foreach (var word in new[] { " show ", " where ", " by ", " around ", " marked ", " sort ", " top " })
            if (TopLevel(after, word) is >= 0 and var at && at < end) end = at;
        var columns = new List<(string, string)>();
        foreach (var part in TopLevelParts(after[..end]))
        {
            if (Regex.Match(part, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)\s*(.+)$") is not { Success: true } named) return (head.Groups[1].Value, columns, "", $"cannot read `{part}`: {ColHow}");
            // (`col A = … col B = …`: the second `col` was read into the formula of the first, "unexpected 'col'".)
            if (TopLevel(" " + part + " ", " col ") >= 0 && Regex.IsMatch(part, @"\scol\s+[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)"))
                return (head.Groups[1].Value, columns, "", $"`col` is written once, and a comma stands between its columns: {ColHow}");
            columns.Add((named.Groups[1].Value, named.Groups[2].Value.Trim()));
        }
        return (head.Groups[1].Value, columns, after[end..].TrimEnd(), null);
    }
    static readonly Regex ColHead = new(@"^([\p{L}_][\p{L}\p{Nd}_]*)\s+col\s+", RegexOptions.CultureInvariant);

    // What a question with columns of its own comes to: asked of the book with those columns written under the table, as
    // `col` lines, the version after this one (made of it: what the columns do not change is not calculated again). So a
    // column of a question is what the same line in the book would be, a window in it over the table whole, read by
    // `where`, `by` and `show` as any column is; and the lines to write in the book are those. The book is not changed.
    // (The last such version is kept: the next question of the same columns asks it again.)
    string WithColumns(string table, List<(string Name, string Formula)> columns, string rest, int maxRows, bool? places)
    {
        if (FindTable(table) is not { } t) return No($"unknown table '{table}' (tables: {TableNames()})");
        // (A book calculated on part of its files would be read whole.)
        if (Sampled.Count > 0) return No($"the book was calculated on part of its files, and a question adds no column to it: write `col {columns[0].Name} = …` under '{table}' in the book");
        // (Of a subset: the columns are of the table it is rows of, written under that one, and what a formula of them
        // reads of other rows is of the subset's rows, as `show NAME = …` of it and a condition of it read them: the
        // table asked is the table (DESIGN.md §11.359). The lines went in after the subset's own, columns of its table,
        // and `BITS注記 col n = count()` was the 16,777 rows of logs where `BITS注記 show n = count()` is 254; said to go
        // "under `table BITS注記`", which nothing can. Soro-Lab r125, DESIGN.md §11.428.)
        var under = CountedAlong(t);
        var written = columns.ToList();
        if (!ReferenceEquals(under, t))
            for (int i = 0; i < columns.Count; i++)
            {
                if (OfSubsetRows(columns[i].Formula, t, under, out var unsaid) is { } ofIts) columns[i] = (columns[i].Name, ofIts);
                else if (unsaid != null) return No(unsaid);
            }
        var lines = columns.Select(c => $"  col {c.Name} = {c.Formula}").ToList();
        int head = LineOf(under.Decl.At);
        if (head <= 0) return No($"'{table}' is made by the book, and a question adds no column to it: ask of the table it is made of");
        string key = table + "\n" + string.Join("\n", lines);
        Workbook with;
        lock (_widening)
        {
            if (_withColumns is var (asked, known) && asked == key) with = known;
            else
            {
                var text = Text.Split('\n').ToList();
                text.InsertRange(head, lines.Select(l => l + (head > 0 && text[head - 1].EndsWith('\r') ? "\r" : "")));
                with = new Workbook(string.Join('\n', text), BaseDir, _sources, default, this, null, _spoken);
                _withColumns = (key, with);
            }
        }
        bool Added(Diagnostic d) => d.Line > head && d.Line <= head + lines.Count;
        // (A line that cannot be read, a name it has not: there is no such column to ask of.)
        if (with.Diagnostics.FirstOrDefault(d => Added(d) && d.Severity == Severity.Error && d.Code[2] is '1' or '2') is { } unread)
            return No($"cannot add `{lines[unread.Line - head - 1].Trim()}` to '{table}': {unread.Code}: {unread.Message}");
        var answer = new StringBuilder(with.Query(table + rest, maxRows, places));
        // (An answer that begins with what was asked says it as it was asked, its columns too.)
        if (answer.ToString().StartsWith(table + rest, StringComparison.Ordinal))
            answer.Remove(0, table.Length).Insert(0, $"{table} col {string.Join(", ", written.Select(c => $"{c.Name} = {c.Formula}"))}");
        // What went wrong in its cells, as the book would say it of the line; then the lines to keep, before the pivot
        // that reads them.
        var kept = new StringBuilder();
        // (Not that it searches a text that is cut: the answer says so before it.)
        foreach (var d in with.Diagnostics.Where(d => Added(d) && d.Code != "SR258")) kept.Append($"  {d.Code}, {lines[d.Line - head - 1].Trim()}: {d.Message}\n");
        kept.Append($"In the book, under `{(under.Decl.IsPivot ? "pivot" : under.Decl.SaidAsPair ? "pair" : under.Decl.IsCompare ? "compare" : "table")} {under.Name}`{(ReferenceEquals(under, t) ? "" : $", which '{table}' is rows of")}:\n{string.Join("\n", lines)}\n");
        int pivot = answer.ToString().IndexOf("In the book, as a pivot", StringComparison.Ordinal);
        return pivot >= 0 ? answer.Insert(pivot, kept.ToString()).ToString() : answer.Append('\n').Append(kept).ToString().TrimEnd();
    }

    (string Key, Workbook Book)? _withColumns;

    // A column asked of a subset, as it is written under the subset's table: an aggregate that names no table goes over
    // the subset's rows, the subset named in it (`count()` is `count(BITS注記)`, `last(id before this)` is
    // `last(BITS注記.id before this)`). Null with `unsaid`: a window, which goes along the rows of the table its column
    // is of, and a column of the subset there is none; null without: nothing to change.
    string? OfSubsetRows(string formula, TableData subset, TableData whole, out string? unsaid)
    {
        unsaid = null;
        Formula f;
        try { f = ExprParser.Parse(formula); }
        catch (SyntaxException) { return null; }
        string said = formula;
        foreach (var r in RowReaders(f, f.Root).OrderByDescending(r => r.Node.Start))
        {
            if (r.OfTable || r.Of is PathExpr { Segs: [NameSeg { Name: var first }, ..] segs } && first != This && FindTable(first) != null && (!r.Window || segs.Count > 1)) continue;
            string written = f.Slice(r.Node), call = Regex.Replace(written, @"\s+", " ").Trim();
            if (!r.Window && r.Call != null && AggregateOfAll(written, r.Call, subset.Name) is { } ofIts)
            {
                said = said[..r.Node.Start] + ofIts + said[r.Node.End..];
                continue;
            }
            string? all = r.Call != null ? AggregateOfAll(written, r.Call, whole.Name) : null;
            unsaid = $"`{call}` reads rows other than its own, and a column is of '{whole.Name}', which '{subset.Name}' is rows of: say which rows it {(r.Window ? "goes along" : "goes over")}. "
                + $"All of '{whole.Name}', {(all != null ? $"`{Regex.Replace(all, @"\s+", " ").Trim()}`" : $"the table named in it, `{whole.Name}.COLUMN`")}; those of '{subset.Name}' alone, in `show`: `{subset.Name} show NAME = {call}`";
            return null;
        }
        return said == formula ? null : said;
    }

    // The book as it reads for a question whose aggregates put their rows in order by a formula the book sorts nothing by
    // (`cumsum(t.金額 sort len(名前))`, `largest(t, 金額 * 2)`): the version after this one, the same text, with those
    // columns made (BookParser.Also), as a book that wrote them would make them. Null: the book has them, or none is asked.
    // DESIGN.md §11.342.
    Workbook? SortedAsked(string text)
    {
        var wanted = BookParser.SortsAsked(text, Decl).Where(s => FindTable(s.Table) is { } t && t.Find(s.Sort) == null).ToList();
        var groups = BookParser.GroupsIn(text).Where(g => FindTable(g.Text) == null).ToList();
        if (wanted.Count + groups.Count == 0 || Sampled.Count > 0) return null;
        // (What this version was itself made for goes with it: a question that needs both is asked again of the one made.)
        var (sorts, asks) = (_madeWith.Sorts.Concat(wanted).Distinct().ToList(), _madeWith.Groups.Concat(groups).DistinctBy(g => g.Text).ToList());
        string key = string.Join("\n", sorts.Select(s => s.Table + "\u001f" + s.Sort).Concat(asks.Select(g => g.Text)));
        lock (_widening)
        {
            if (_askedFor is var (asked, known) && asked == key) return known;
            var before = (BookParser.Also.Value, BookParser.AlsoGroups.Value);
            (BookParser.Also.Value, BookParser.AlsoGroups.Value) = (sorts, asks);
            try
            {
                var with = new Workbook(Text, BaseDir, _sources, default, this, null, _spoken) { _madeWith = (sorts, asks) };
                _askedFor = (key, with);
                return with;
            }
            finally { (BookParser.Also.Value, BookParser.AlsoGroups.Value) = before; }
        }
    }

    // What is wrong with the tables made for a question (a name in it that is not there): said of the question, whose
    // aggregate over a table of no rows came to `empty` with nothing said. Null: nothing.
    string? WrongAsked()
    {
        List<string> said;
        lock (_said) said = [.. _said.Where(s => s.Said.Severity == Severity.Error && s.At != null && _tree.Asked.Contains(s.At) && LineShown(s.At) == 0).Select(s => $"{s.Said.Code}: {Hidden(s.Said.Message)}").Distinct()];
        return said.Count == 0 ? null : string.Join("\n", said);
    }

    // The columns and the tables this version was made with for a question (none: it is the book's own version).
    (IReadOnlyList<(string Table, string Sort)> Sorts, IReadOnlyList<GroupsAsked> Groups) _madeWith = ([], []);

    // A question over groups asked of a book calculated on part of its files: it makes no table for it (the whole would be read).
    string? GroupsOfPart(string text)
    {
        if (Sampled.Count == 0 || BookParser.GroupsIn(text).FirstOrDefault(g => FindTable(g.Text) == null) is not { } g) return null;
        return $"the book was calculated on part of its files, and makes no table of groups for a question: ask `{g.Text}` alone, or write the formula in the book";
    }

    (string Key, Workbook Book)? _askedFor;

    /// <summary>What an aggregate is put in order by, as it is written: a column's name, or the formula (`sort: len(名前)` is `len(名前)`).</summary>
    internal static string? SortSaid(string? sort) =>
        sort is { } s ? BookParser.Said(s) : sort;

    // The column a table is said to be in time by: the one `time COLUMN` under it names; of a pair, the time its rows
    // begin at; and of a table whose rows are a pair's (the rows of one its `where` keeps, `table 遅い from ジョブ`, a
    // subset of it), that pair's. Such a table went by the first of its columns that holds times: of a pair `by` a
    // column of times (`by hour` of `col hour = floor(time, 1h)`), the hour, and `count(jobs where after M)` was the
    // rows of a later hour, 3, where the pair without a `where` told those begun after M, 4; of a pair of a start and
    // an end, the hidden time of the row that begins it, which an overview named (`runs(time gap usual)`). Not of a
    // pivot's rows, which go by when the first of the rows behind them began. DESIGN.md §11.469.
    string? TimeSaidOf(TableData t) =>
        t.Decl.IsPair || t.Decl.PairStart != null ? t.Decl.PairStart?.Name
        : t.Decl.PairTime ?? (RowsOf(t) is { Pivot: null, Pair.Decl.PairStart: { } begins } ? begins.Name : null);

    // The column a table's rows are in time by: the first it is sorted by, when that holds times; else the first that does.
    // (Asked only through TimeOf, which marks that it is being found: the cells read to find it may meet what is so only
    // meanwhile, a table not made yet, and are not kept then. `around` asked here itself, and a column of the table that
    // read a table made from it was kept "read before it is made" in a book opened anew. Random edits, number 664.)
    Column? TimeColumnFound(TableData t)
    {
        // (Of its first rows: the column is worked out whole once it is the one.)
        bool Times(Column c)
        {
#if DEBUG
            var noting = t_notToNote;
            t_notToNote = c;
            try
            {
#endif
            return Enumerable.Range(0, Math.Min(t.RowCount, 200)).Select(r => GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is DateTimeValue;
#if DEBUG
            }
            finally { t_notToNote = noting; }
#endif
        }
        // (Said: `time COLUMN` under the table; of a pair, the time its rows begin at.)
        if (TimeSaidOf(t) is { } said && t.Find(said) is { } named) return named;
        // (Of a pivot, and of a table made from its rows: when each row began, the first of the rows it is made of, as
        // a row of a pair is told by when it began. It was the first column of the pivot that holds times, whichever
        // the book wrote first: `after M` of a pivot with `col last = max(time)` above `col first = min(time)` was
        // other rows than with the two the other way round, and nothing said. None where the rows it is made of have
        // no times. DESIGN.md §11.453.)
        if (t.Find(BookParser.RowsBegan) is { } began)
        {
            var pivot = t;
            while (!pivot.Decl.IsPivot && pivot.Source is { } up) pivot = up;
            return pivot.Decl.SourceTable is { } from && _tables.TryGetValue(from, out var under) && TimeOf(under) != null ? began : null;
        }
        if (t.Decl.Sort is [var (first, _), ..] && t.Find(first) is { } sorted && Times(sorted)) return sorted;
        // (A column that itself asks for the table's time, `after`, `before` or `during` in its formula, last: it is no
        // column to tell them by, and read first it would be told there is none before the others were looked at.)
        static bool Asks(Column c) => c.Decl?.Formula is { } formula && AsksTime().IsMatch(formula.Text);
        var found = t.Columns.FirstOrDefault(c => !Asks(c) && Times(c)) ?? t.Columns.FirstOrDefault(c => Asks(c) && Times(c));
        return found != null || t.RowCount > 0 ? found : TimeSaid(t);
    }

    // The column of times of a table of no rows, where no cell tells: by what the book says of it. A column typed a
    // time (`col timeStamp : datetime`), the one a `format` reads as one (`{時刻:datetime}`, `{時刻:time}`), and of a
    // table made from others, the column by the name theirs has. (A table of no rows had none, and `count(robot where …
    // after 印)` was a mistake, "no column of times", on the day the log held no such line and in the case that had no
    // such log: where the count is nought. DESIGN.md §11.283.)
    Column? TimeSaid(TableData t)
    {
        if (t.Columns.FirstOrDefault(c => c.Type.Kind == TypeKind.DateTime) is { } typed) return typed;
        foreach (var line in t.Decl.Shape)
            if (line.Text.TrimStart().StartsWith("format ", StringComparison.Ordinal)
                && Regex.Match(line.Text, @"\{([\p{L}_][\p{L}\p{Nd}_]*):(?:datetime|time)\b") is { Success: true } read && t.Find(read.Groups[1].Value) is { } formatted) return formatted;
        var from = new List<string>();
        if (t.Decl.SourceTable is { } source) from.Add(source);
        from.AddRange(t.Decl.Parts.Where(p => !p.IsFile).Select(p => p.Source));
        foreach (var name in from)
            if (_tables.TryGetValue(name, out var of) && !ReferenceEquals(of, t) && TimeOf(of) is { } theirs && t.Find(theirs.Name) is { } same) return same;
        return null;
    }

    [GeneratedRegex(@"\b(after|before|during|around)\b|\bat\s+[\p{L}\p{Nd}_(]")]
    private static partial Regex AsksTime();

    // The questions that are no formula, as the question is read and as it is checked before the book is (`Unreadable`):
    // one pattern for both, so the check never refuses what the question reads (DESIGN.md §11.107).
    // (`TABLE where COND around …`, `… marked …`: the table narrowed first, the rows a log of many lines a second writes
    // left out of what is looked at about a time. DESIGN.md §11.109.)
    // (`TABLE show A, B where … around …`: the columns first, as in every question of rows. DESIGN.md §11.112.)
    // (AroundParts, MarkedParts above.)
    static readonly Regex WindowSaid = new(@"^(?:within\s+(?<both>.+)|before\s+(?<before>.+?)(?:\s+after\s+(?<after>.+))?|after\s+(?<after>.+))$", RegexOptions.CultureInvariant);

    // `within 30s`: so long before and after a moment; `before 10s after 3min` (or either alone): so long before it and so
    // long after, a job's start looked at mostly after it (DESIGN.md §11.108). Null when the lengths are no lengths of time.
    (TimeSpan Before, TimeSpan After)? Window(string said)
    {
        if (WindowSaid.Match(said.Trim()) is not { Success: true } m) return null;
        TimeSpan? Length(Group g) => !g.Success ? TimeSpan.Zero : Evaluate(g.Value.Trim()) is SpanValue { S: var s } && s >= TimeSpan.Zero ? s : null;
        if (m.Groups["both"].Success) return Length(m.Groups["both"]) is { } both ? (both, both) : null;
        return Length(m.Groups["before"]) is { } before && Length(m.Groups["after"]) is { } after ? (before, after) : null;
    }
    const string WindowHow = "a length of time: `within 30s` (or 5min, 2h), or `before 10s after 3min`; or so many rows, `within 3 rows`";

    // Of a table that marks nothing: how it would, and the rows about those of a condition, which need no mark. (Asked
    // `logs where C marked within 6 rows`, "write a mark" was all that was said, and the times of the rows were copied by
    // hand into another question. Soro-Lab r114, DESIGN.md §11.410.)
    static string NoMarks(TableData t, string? show, string? where, string? window)
    {
        string first = show == null ? t.Name : $"{t.Name} show {show.Trim()}", how = window != null && WindowSaid.IsMatch(window.Trim()) || window != null && InRowsAbout(window) != null ? window.Trim() : "within 5 rows";
        return $"'{t.Name}' marks no rows: write `mark where CONDITION` or `mark at FILE:LINE` under it. The rows of a condition need no mark: "
            + (where == null ? "" : $"`{first} where {where.Trim()}` lists them, ")
            + $"`{first} around ({t.Name} where {where?.Trim() ?? "CONDITION"}) {how}` each among those beside it";
    }

    // What a table shows is said first of a question, where it is written last (`… around X within 1s show 時刻, 内容`,
    // which was "cannot read the length: unexpected 'show'"). Soro-Lab r114, DESIGN.md §11.410.
    static string? ShowFirst(string table, string asked) =>
        TopLevel(asked, " show ") is >= 0 and var at
            ? $"what to show comes first in a question, right after the table: `{table} show {asked[(at + 6)..].Trim()} … {asked[..at].Trim()}`" : null;

    // `top`, `sort` after the window of `around` or `marked`: what is written in their place, from what was written. The
    // rows about moments are listed in the table's order under each, and nothing orders or cuts them; what was meant by
    // `top 1` is the rows about one moment, which is `around first(…)`. One place says it, for the question and for the
    // check before the book is read (Unreadable): through the MCP server the check answered first, with "unexpected
    // 'top'" alone, while `soro query` said the whole of it. Soro-Lab r128, DESIGN.md §11.433; r97, §11.360.
    static string? OrderAfter(string word, string table, string? moments, string window, string? asked = null)
    {
        string tail = " " + window;
        if (Regex.Match(tail, @"\s(top|sort)\b") is not { Success: true } order || TopLevel(tail, order.Value) < 0) return null;
        string kept = tail[..order.Index].Trim(), how = kept.Length > 0 ? kept : "within 5 rows";
        string head = $"`{order.Groups[1].Value}` is not read after `{word}`: the rows about each of the {(word == "around" ? "moments" : "marked rows")} are given, all of them, in the table's order (`rows` says how many rows are shown). ";
        if (word == "marked")
            return head + $"About fewer of them: a condition before it, `{table} where CONDITION marked {how}`; about one row, `{table} around first({table} where CONDITION) {how}`. The rows of a condition in an order, with none beside them: `{table} where … sort … top N`";
        // (The moments as rows: `(T where C)` or a table's name. Times written out, or a column of them, have no first row to name.)
        string said = (moments ?? "").Trim();
        string? rows = said.StartsWith('(') && said.EndsWith(')') && Balanced(said[1..^1]) ? said[1..^1].Trim() : Lexer.IsName(said) ? said : null;
        return head + (rows != null
            ? $"About one of them: `{asked ?? table} around first({rows}) {how}` (or `last(…)`, `largest(…, COLUMN)`); about fewer, a narrower condition within the brackets."
            : $"About fewer of them: fewer moments named; about one row, `{asked ?? table} around first(TABLE where CONDITION) {how}`; the one row by where it is written, {table}[\"FILE:LINE\"].")
            + $" The rows of a condition in an order, with none beside them: `{table} where … sort … top N`";
    }

    // The rows a question asks of, as it writes them: `TABLE`, `TABLE show A, B`, `TABLE show A, B where C` (RowParts).
    static string Rows(string table, string? show, string? where) => table + (show == null ? "" : $" show {show.Trim()}") + (where == null ? "" : $" where {where.Trim()}");

    // What is wrong with a window after `marked`.
    static string MarkedHow(string table, string window) => ShowFirst(table, "marked " + window) ?? OrderAfter("marked", table, null, window) ??
        (window.All(char.IsAsciiDigit) ? $"so many rows about each is `within {window} rows`: {table} marked within {window} rows" : $"after `marked`, {WindowHow}: {table} marked within 5 rows");
    static readonly Regex DottedLines = new(@"^\S+\s+at\s+"".+?:\d+""\s+lines\s+(\d+)\s*\.\.\s*(\d+)$", RegexOptions.CultureInvariant);
    static readonly Regex WholeRowQuery = new(@"^(\S+)\s+at\s+""([^""]+?):(\d+)""(?:\s+lines\s+(?:""(?<only>.*)""|(?<from>\d+)\s+to\s+(?<to>\d+))|\s+context\s+(?<about>\d+))?$", RegexOptions.CultureInvariant);

    // A sentence of a page that counts rows of a table under a condition and quotes one row of that table picked
    // without it, the row not one of those counted: "{{ count(X where C) }} 行は … の直後に出ていて（例：{{ first(X).at }}）"
    // gave as the example a row that was not after it. What it says, and the row of the condition; null of anything
    // else. A row picked on purpose without the condition is named (`mark 最初 = first(X)`): a name is not looked at.
    // SR300. Soro-Lab r97, DESIGN.md §11.360.
    string? ExampleOutside(string sentence)
    {
        var quotes = Regex.Matches(sentence, @"\{\{(.*?)\}\}").Select(q => q.Groups[1].Value.Trim()).Where(q => !q.StartsWith("check", StringComparison.Ordinal)).ToList();
        if (quotes.Count < 2) return null;
        static IEnumerable<CallExpr> Calls(Expr? e) => e switch
        {
            CallExpr c => new[] { c }.Concat(c.Args.SelectMany(Calls)).Concat(Calls(c.Arg)).Concat(Calls(c.Where)),
            BinaryExpr b => Calls(b.Left).Concat(Calls(b.Right)),
            UnaryExpr u => Calls(u.Operand),
            MemberExpr m => Calls(m.Of),
            _ => [],
        };
        static string? TableOf(CallExpr c) => c.Arg is PathExpr { Segs: [NameSeg { Name: var n }, ..] } ? n : null;
        static string Bare(string s) => Regex.Replace(s, @"\s+", "");
        var counted = new List<(string Table, string Condition)>();
        var picked = new List<(string Table, string Said, string Condition)>();
        foreach (var q in quotes)
        {
            Formula f;
            try { f = ExprParser.Parse(Regex.Replace(q, @"\s+show\b.*$", "")); }
            catch (SyntaxException) { continue; }
            foreach (var c in Calls(f.Root))
            {
                if (!c.IsAggregate || TableOf(c) is not { } table || FindTable(table) == null) continue;
                if (c.Name is "count" or "sum" or "avg" or "countDistinct" or "min" or "max" or "median")
                {
                    // (A condition that picks by another row, `元 = first(取得失敗).元`, says of which group, not of what
                    // kind: "from {{ first(X).時刻 }} to {{ last(X).時刻 }}, {{ count(X where 元 = first(X).元) }} times in
                    // each" is of all of them. r95.)
                    if (c.Where is { Unwritten: null } && c.By.Count == 0 && !Calls(c.Where).Any(x => x.IsAggregate)) counted.Add((table, f.Slice(c.Where).Trim()));
                }
                else if (c.Name is "first" or "last" && c.By.Count == 0 && !f.Slice(c).Contains("this.", StringComparison.Ordinal))
                    picked.Add((table, f.Slice(c).Trim(), c.Where == null ? "" : f.Slice(c.Where)));
            }
        }
        foreach (var (table, said, its) in picked)
            foreach (var (of, condition) in counted)
            {
                if (of != table || Bare(its).Contains(Bare(condition), StringComparison.Ordinal)) continue;
                if (Evaluate(said) is not RowValue row || row.Table != table || FindTable(table) is not { } t) continue;
                if (Kept(t, condition, [row.Row], out _) is not [])
                    continue;
                string also = condition.Contains(" or ", StringComparison.Ordinal) ? $"({condition})" : condition;
                string inside = its.Length == 0 ? $"{said[..^1]} where {condition})" : $"{said[..^1]} and {also})";
                return $"the sentence counts the rows of '{table}' where {condition} and quotes `{said}`, a row that is not one of them ({PlaceName(t, row.Row) ?? RowLabel(t, row.Row)}). Of those counted: `{inside}`; if this row is meant, a mark for it (`mark earliest = {said}`) says so by its name";
            }
        return null;
    }

    static string? MixedIn(string text)
    {
        // (The condition after each `where` at the top, up to the next word of the question there: one cut at a `by` in
        // brackets, `where A or prev(内容 by 元) has "…" and B`, could not be read, and nothing was said. Soro-Lab r97,
        // DESIGN.md §11.360.)
        var conditions = new List<string>();
        for (int at = 0; (at = TopLevel(text, " where ", at)) >= 0; at += 7)
        {
            int end = text.Length;
            foreach (var word in new[] { " by ", " sort ", " top ", " show ", " across ", " cell ", " around ", " having ", " marked", " where " })
                if (TopLevel(text + " ", word, at + 7) is >= 0 and var stop && stop < end) end = stop;
            conditions.Add(text[(at + 7)..end]);
        }
        foreach (var said in new[] { text }.Concat(conditions))
        {
            try { if (MixedLogic(ExprParser.Parse(said)) is { } read) return read; }
            catch (SyntaxException) { }
        }
        return null;
    }

    // The rows of a table (in its order) whose time is from so long before one of these moments to so long after it.
    List<int> Within(TableData t, Column time, List<DateTime> moments, (TimeSpan Before, TimeSpan After) window)
    {
        moments.Sort();
        // (The first moment a row may be after, by the window: at or after its time less the window after a moment;
        // the row is about it when that moment is no later than its time and the window before one.)
        bool Near(DateTime at)
        {
            int i = moments.BinarySearch(at - window.After);
            if (i < 0) i = ~i;
            return i < moments.Count && moments[i] <= at + window.Before;
        }
        return [.. Listed(t).Where(r => GetCell(t, r, time) is DateTimeValue { T: var at } && Near(at))];
    }

    // `TABLE around 2026-11-12 14:53:22, 終わらないジョブ.最初 within 30s`: the rows of so long about those moments, without
    // a mark: times as a formula writes them, or a column of times of another table, each of its rows a moment
    // (DESIGN.md §11.106).
    string? Around(Question q, int maxRows)
    {
        if (q.About is not var (name, show, condition, momentsSaid, windowSaid) || FindTable(name) is not { } t) return null;
        if (OrderAfter("around", name, momentsSaid, windowSaid, Rows(name, show, condition)) is { } ordered) return No(ordered);
        if (InRowsAbout(momentsSaid, windowSaid) is { } inRows) return AroundRows(t, show, condition, inRows, windowSaid, maxRows);
        if (About(t, momentsSaid, windowSaid, out var wrong) is not var (about, time, moments, window)) return No(wrong!);
        string narrowed = "";
        if (condition != null)
        {
            if (Kept(t, condition, about, out var bad) is not { } kept) return No(bad!);
            narrowed = $" where {condition}";
            about = kept;
        }
        var made = new List<(Column Column, Formula Formula)>();
        List<Column>? only = null;
        Value[]? once = null;
        if (show != null)
        {
            if (!Showing(t, show, made, out var listed, out var badShow)) return No(badShow!);
            only = listed;
            // (What adds up the rows, alone: said once, of the rows about the moments. DESIGN.md §11.124.)
            if (Together(t, only, made)) { if ((once = Once(new RowSet(t, InOrder(about)), made, out badShow)) == null) return No(badShow!); }
            else
            {
                if (Unsaid(t, condition, made) is { } badWhere) return No(badWhere);
                if (!Made(t, about, made, about.Count, out badShow)) return No(badShow!);
            }
        }
        var told = new StringBuilder();
        told.AppendLine($"{t.Name}{narrowed}: {about.Count} rows {windowSaid.Trim()} of {moments.Count} moments, by {time.Name}" + (once != null ? "; of them together:" : ""));
        if (once != null) { Together(told, t, made, once); return told.ToString().TrimEnd(); }
        if (about.Count == 0) return told.ToString().TrimEnd();
        if (ThoseColumns(t, show, $"around {momentsSaid.Trim()} {windowSaid.Trim()}") is { Length: > 0 } those) told.AppendLine(those);
        // (Of several moments, the rows of each under it, so many of each: of four moments, 185 rows, and the 60 shown were
        // of the first two alone. Of very many, the rows in order, and where they stop is said. DESIGN.md §11.109.)
        if (moments.Count > 1 && Meeting(moments, window).Count <= MostMomentsApart)
        {
            // (How many rows of each are given: `rows` is of them all, shared out. A question of four moments and 506
            // rows did not say whether its 80 were of each or of all. DESIGN.md §11.144.)
            // What a moment of few rows leaves of its share goes to those of more, the fewest first. (Of three moments
            // and `rows` 30, one had 1 row, and the other two, of 63 and 26, were cut at 10 each: 21 rows given of 30.
            // Soro-Lab r60, DESIGN.md §11.294.)
            // (Moments whose windows meet are one: their rows together under the two, once. Two logs that wrote one failure
            // two seconds apart gave the same six rows twice, under two moments. Soro-Lab r83, DESIGN.md §11.337.)
            var ofEach = Meeting(moments, window).Select(g => (Moment: g,
                Its: about.Where(r => GetCell(t, r, time) is DateTimeValue { T: var at } && at >= g.First - window.Before && at <= g.Last + window.After).ToList())).ToList();
            var share = new int[ofEach.Count];
            int left = Math.Max(maxRows, MinRowsAMoment * ofEach.Count), waiting = ofEach.Count;
            foreach (int i in Enumerable.Range(0, ofEach.Count).OrderBy(i => ofEach[i].Its.Count))
            {
                share[i] = Math.Min(ofEach[i].Its.Count, left / waiting--);
                left -= share[i];
            }
            if (ofEach.Where((of, i) => of.Its.Count > share[i]).ToList() is { Count: > 0 } cut)
                told.AppendLine($"(`rows` is shared among the moments, what one of few rows leaves going to the others: {(cut.Count == ofEach.Count ? "each" : $"{cut.Count} of them")} cut short, rows alike one after another as one. More of each: a larger `rows`, {RowsForEach(ofEach.Sum(of => of.Its.Count), ofEach.Count)}; more of one: ask about that moment alone.)");
            for (int k = 0; k < ofEach.Count; k++)
            {
                var (m, its) = ofEach[k];
                told.AppendLine();
                told.AppendLine(Met(m.First, m.Last, m.Count, its.Count));
                if (its.Count == 0) continue;
                // (More than are given: rows alike that stand one after another are given by their first, and how many
                // each stands for is said. The twenty rows of a moment were one warning written twenty times, a DLL's
                // name apart, and the question was asked again with a `where` to see past them. DESIGN.md §11.167.)
                var runs = its.Count > share[k] ? Alike(t, its, only ?? t.Shown, time) : null;
                var given = runs == null ? its : [.. runs.Select(run => run.Row)];
                int from = FromMoment(t, time, given, share[k], m.First, window);
                TextReport.Grid(told, this, t, [.. given.Skip(from).Take(share[k])], its.Count, totals: false, only, places: true);
                if (from > 0) told.AppendLine($"  ({LeftBefore(t, time, given, from)})");
                // (Each with how its longest text begins: by its place alone, which of the rows above it was had to be
                // looked for, or asked again. Soro-Lab r61, DESIGN.md §11.295.)
                string Begins(int row)
                {
                    string longest = (only ?? t.Shown).Where(c => !ReferenceEquals(c, time) && c.Name != "at")
                        .Select(c => GetCell(t, row, c) is TextValue { S: var s } ? (s.AsSpan().IndexOfAny('\r', '\n') is >= 0 and var end ? s[..end] : s).Trim() : "").MaxBy(s => s.Length) ?? "";
                    return longest.Length == 0 ? "" : $" ({(longest.Length > 40 ? longest[..40].TrimEnd() + "…" : longest)})";
                }
                if (runs?.Skip(from).Take(share[k]).Where(run => run.Count > 1).ToList() is { Count: > 0 } folded)
                    told.AppendLine($"  (rows alike, one after another, are given by their first: {string.Join(", ", folded.Take(8).Select(run => $"{PlaceName(t, run.Row) ?? RowLabel(t, run.Row)} ×{run.Count}{Begins(run.Row)}"))}{(folded.Count > 8 ? ", …" : "")})");
            }
            return told.ToString().TrimEnd();
        }
        int first = moments.Count == 1 ? FromMoment(t, time, about, maxRows, moments[0], window) : 0;
        TextReport.Grid(told, this, t, [.. about.Skip(first).Take(maxRows)], about.Count, totals: false, only, places: true);
        // (What cut them is `rows` alone, and how many it gave is said: of one moment, "ask fewer moments" said nothing of
        // how to see the rest, and 94 rows cut at 50 read as cut for some other reason. Soro-Lab r76.)
        if (about.Count > maxRows && GetCell(t, about[Math.Min(about.Count, first + maxRows) - 1], time) is DateTimeValue { T: var last })
            told.AppendLine($"(`rows` gives {maxRows} of the {about.Count} rows, {(first > 0 && GetCell(t, about[first], time) is DateTimeValue { T: var since } ? $"from {Format(new DateTimeValue(since))} " : "")}up to {Format(new DateTimeValue(last))}"
                + (first > 0 ? $", from the moment's rows and {first} before them" : "") + ": for the rest, ask with more `rows`, "
                + (moments.Count > 1 ? "ask fewer moments, " : "") + "or narrow with `where`)");
        return told.ToString().TrimEnd();
    }
    const int MostMomentsApart = 12, MinRowsAMoment = 10;

    // `TABLE around ROWS within 3 rows`: the rows so many from those, `*` before those themselves. (Told by rows, they are in
    // the table's order as one list: a row's own time says nothing of where it stands. DESIGN.md §11.409.)
    string AroundRows(TableData t, string? show, string? condition, Formula around, string windowSaid, int maxRows)
    {
        if (RowsFoundBy(t, around, out var wrong) is not { } found) return No(wrong!);
        var about = found.Rows;
        if (condition != null)
        {
            if (Kept(t, condition, about, out var bad) is not { } kept) return No(bad!);
            about = kept;
        }
        var made = new List<(Column Column, Formula Formula)>();
        List<Column>? only = null;
        Value[]? once = null;
        if (show != null)
        {
            if (!Showing(t, show, made, out only, out var badShow)) return No(badShow);
            if (Together(t, only, made)) { if ((once = Once(new RowSet(t, InOrder(about)), made, out badShow)) == null) return No(badShow!); }
            else if (Unsaid(t, condition, made) is { } badWhere) return No(badWhere);
            else if (!Made(t, about, made, about.Count, out badShow)) return No(badShow);
        }
        var told = new StringBuilder();
        told.AppendLine($"{t.Name}{(condition != null ? $" where {condition}" : "")}: {about.Count} rows {windowSaid.Trim()} of {(found.Of == 1 ? "1 row" : $"{found.Of} rows")}"
            + (once != null ? "; of them together:" : about.Any(found.From.Contains) ? $" (* marks {(found.Of == 1 ? "it" : "those")})" : ""));
        if (once != null) Together(told, t, made, once);
        if (once == null && about.Count > 0 && ThoseColumns(t, show, $"around … {windowSaid.Trim()}") is { Length: > 0 } those) told.AppendLine(those);
        if (once == null && about.Count > 0) Signed(told, t, [.. about.Take(maxRows)], about.Count, only, r => found.From.Contains(r) ? "*" : " ");
        return told.ToString().TrimEnd();
    }

    // Rows with their places, each after its sign: which are the ones they are about.
    void Signed(StringBuilder told, TableData t, IReadOnlyList<int> rows, int of, List<Column>? columns, Func<int, string>? sign)
    {
        var grid = new StringBuilder();
        TextReport.Grid(grid, this, t, rows, of, totals: false, columns, places: true);
        var lines = grid.ToString().Replace("\r\n", "\n").TrimEnd().Split('\n');
        for (int i = 0; i < lines.Length; i++)
            told.AppendLine((sign == null ? "" : i >= 1 && i - 1 < rows.Count ? sign(rows[i - 1]) : " ") + lines[i]);
    }

    // The `rows` that gives every row of the moments, or 30 of each where that is many. (Eight moments, each cut at its share
    // of 50: the question was asked again of one moment, not with more `rows`, as there was no way said to see more of
    // each. Soro-Lab r98, DESIGN.md §11.361.)
    static string RowsForEach(int all, int moments) =>
        all <= 500 ? $"`rows` {all} gives them all" : $"`rows` {moments * 30} gives 30 of each";

    // Where the rows given of a moment begin, when not all of its rows are given: at its own rows, with as many before them
    // as `before` is long beside `after`, one at least where there are any. (Of eight moments `before 1s after 60s`, each
    // cut at 10 rows, every moment gave its first ten, of the second before it, and neither the moment's own line nor
    // anything after it was seen: what was found after each was what was asked about. Soro-Lab r90, DESIGN.md §11.346.)
    int FromMoment(TableData t, Column time, List<int> rows, int count, DateTime moment, (TimeSpan Before, TimeSpan After) window)
    {
        if (rows.Count <= count) return 0;
        int at = rows.FindIndex(r => GetCell(t, r, time) is DateTimeValue { T: var x } && x >= moment);
        if (at < 0) at = rows.Count;
        double part = window.Before + window.After is { Ticks: > 0 } whole ? (double)window.Before.Ticks / whole.Ticks : 0.5;
        int before = Math.Max((int)Math.Round(part * count), at > 0 && window.Before > TimeSpan.Zero ? 1 : 0);
        return Math.Clamp(at - before, 0, rows.Count - count);
    }

    // What is left out before the rows given of a moment.
    string LeftBefore(TableData t, Column time, List<int> rows, int from) =>
        $"{from} {(from == 1 ? "row" : "rows")} before these, from {(GetCell(t, rows[0], time) is DateTimeValue { T: var x } ? Format(new DateTimeValue(x)) : "?")}, not given: those of the moment and after it come first";

    // The moments in order, those whose windows meet as one: the first and the last of each, and how many it is of.
    static List<(DateTime First, DateTime Last, int Count)> Meeting(IEnumerable<DateTime> moments, (TimeSpan Before, TimeSpan After) window)
    {
        var met = new List<(DateTime First, DateTime Last, int Count)>();
        foreach (var m in moments.Order())
            if (met.Count > 0 && m - window.Before <= met[^1].Last + window.After) met[^1] = (met[^1].First, m, met[^1].Count + 1);
            else met.Add((m, m, 1));
        return met;
    }

    string Met(DateTime first, DateTime last, int count, int rows) => count == 1
        ? $"― {Format(new DateTimeValue(first))}: {rows} rows"
        : $"― {Format(new DateTimeValue(first))} to {(Format(new DateTimeValue(last)) is var to && first.Date == last.Date && Format(new DateValue(DateOnly.FromDateTime(last))) is var day && to.StartsWith(day + " ", StringComparison.Ordinal) ? to[(day.Length + 1)..] : Format(new DateTimeValue(last)))}: {count} moments whose windows meet, {rows} rows";

    // Rows in runs of rows alike: the same in every column shown but the time, a text by its shape (`shape()`: numbers,
    // ids, paths and names in quotes apart) of its first line. The first row of each run, and how many rows it is of.
    List<(int Row, int Count)> Alike(TableData t, List<int> rows, IReadOnlyList<Column> columns, Column time)
    {
        string Kind(int r) => string.Join('\u0001', columns.Where(c => !ReferenceEquals(c, time) && c.Name != "at").Select(c => GetCell(t, r, c) switch
        {
            DateTimeValue => "",
            TextValue { S: var s } => Shape(s.AsSpan().IndexOfAny('\r', '\n') is >= 0 and var end ? s[..end] : s),
            var v => Format(v),
        }));
        var runs = new List<(int Row, int Count)>();
        string? last = null;
        foreach (var r in rows)
        {
            var kind = Kind(r);
            if (kind == last) runs[^1] = (runs[^1].Row, runs[^1].Count + 1);
            else runs.Add((r, 1));
            last = kind;
        }
        return runs;
    }

    // The rows of a table about some moments, as a question says them, `TABLE around MOMENTS WINDOW`: read as `around`
    // in a formula (ExprParser.Around), and then as a table's `where` reads its own. What the window is written as, with
    // `where` after it, is said first: the table is narrowed before `around`.
    (List<int> Rows, Column Time, List<DateTime> Moments, (TimeSpan Before, TimeSpan After) Window)? About(TableData t, string momentsSaid, string windowSaid, out string? said)
    {
        said = null;
        if (WhereAfter(windowSaid) is { } where)
        {
            said = $"`where` comes before `around`, as it narrows the table looked in: {t.Name} where {where} around {momentsSaid.Trim()} {windowSaid[..windowSaid.IndexOf(" where ", StringComparison.Ordinal)].Trim()}";
            return null;
        }
        if (ShowFirst(t.Name, $"around {momentsSaid.Trim()} {windowSaid.Trim()}") is { } showFirst) { said = showFirst; return null; }
        // (`… around X within 0s top 1` was "cannot read the length: unexpected 'top'", which said nothing of what to
        // write. Soro-Lab r97, DESIGN.md §11.360.)
        if (OrderAfter("around", t.Name, momentsSaid, windowSaid) is { } ordered) { said = ordered; return null; }
        Formula around;
        try { around = ExprParser.Around($"around {momentsSaid.Trim()} {windowSaid.Trim()}"); }
        catch (SyntaxException e) { said = e.Message; return null; }
        return About(t, around, out said);
    }

    // The rows of a table about the moments `around` says (its Root), with the column of times they are told by, the
    // moments in order and the window; null, with what is wrong in `said`. The moments are read as wherever `around`
    // stands (MomentTimes), and the window as there (WindowOf). DESIGN.md §11.350.
    (List<int> Rows, Column Time, List<DateTime> Moments, (TimeSpan Before, TimeSpan After) Window)? About(TableData t, Formula around, out string? said)
    {
        said = null;
        if (around.Root is not CallExpr { Name: "around", Args.Count: 2 or 3 } c) { said = $"after the moments, {WindowHow}: {t.Name} around 2026-11-12 14:53:22 within 30s"; return null; }
        if (TimeOf(t) is not { } time) { said = $"'{t.Name}' has no column of times to look about those moments by"; return null; }
        var margin = new Ctx(null, 0, null, around, null);
        if (WindowOf(c, margin, out var badWindow) is not var (within, back)) { said = (badWindow as ErrorValue)?.Message; return null; }
        var moments = new List<DateTime>();
        foreach (var part in c.Args[0] is CallExpr { Name: ExprParser.Moments } several ? several.Args : [c.Args[0]])
        {
            if (MomentTimes(part, t, margin, out var wrong) is not { } ticks) { said = (wrong as ErrorValue)?.Message ?? $"`{around.Slice(part)}` is no time"; return null; }
            moments.AddRange(ticks.Select(k => new DateTime(k)));
        }
        AllCellsOf(t, time);
        // (The cells of the times are read below as they stand, GetCell: noted here, once, as read whole. Not noted,
        // a table of the rows `around` a moment and a page that quoted them stayed when the times changed by what
        // they read, a value of the book. DESIGN.md §11.449.)
        Note(t, time);
        var window = (Before: back, After: within);
        var about = Within(t, time, moments, window);
        return (about, time, [.. moments.Distinct()], window);
    }

    // Whether every bracket a text opens it closes, and none it closes before it opens (outside quotes).
    static bool Balanced(string text)
    {
        int depth = 0;
        char quoted = '\0';
        foreach (char ch in text)
        {
            if (Lexer.Step(ref quoted, ch)) continue;
            else if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']' && --depth < 0) return false;
        }
        return depth == 0;
    }

    // `… around … within 30s where 元 != "uia"`: the condition written after the window, for it to be said where it goes.
    static string? WhereAfter(string window) => Regex.Match(window, @"\swhere\s+(.+)$") is { Success: true } m ? m.Groups[1].Value.Trim() : null;

    // (Of rows about moments with every column of a table of many: that `show` chooses them. Soro-Lab r114.)
    const int ManyColumns = 8;
    string ThoseColumns(TableData t, string? show, string about)
    {
        if (show != null || t.Shown.Count < ManyColumns) return "";
        var some = t.Shown.Take(3).ToList();
        if (TimeOf(t) is { } time && !some.Contains(time)) some[^1] = time;
        return $"(all {t.Shown.Count} columns; of some alone, what to show comes first: `{t.Name} show {string.Join(", ", some.Select(c => c.Name))}, at … {about}`)";
    }

    // Of a condition that met a word of the question's order (`where … top 1 by 発信`: what follows `where` is read as the
    // condition up to `by`), that order. ("unexpected 'top'" alone, and the parts were put in order by guess. DESIGN.md §11.329.)
    static string OutOfOrder(SyntaxException e) =>
        Regex.IsMatch(e.Message, @"^unexpected '(top|sort|having|by|show|col)'")
            ? " (the parts of a question go in this order: `TABLE col … show … where … by … having … sort … top N`)"
        // (`logs where … context 0 top 1` was only "unexpected 'context'". Soro-Lab r87, DESIGN.md §11.343.)
        : Regex.IsMatch(e.Message, @"^unexpected '(context|lines)'")
            ? " (`context N` and `lines …` are of one row whole, after its place: `TABLE at \"FILE:LINE\" context 5`; the place of a row is its `at`, `TABLE show at where …`. The rows about each row the table marks (`mark where …` under it): `TABLE marked within 5 rows`, or by time `TABLE marked within 30s`)" : "";

    // The rows of these that a condition holds of, in their order; null with what is wrong in `said`.
    List<int>? Kept(TableData t, string condition, IEnumerable<int> rows, out string? said)
    {
        said = null;
        Formula where;
        try { where = ExprParser.Parse(condition); }
        catch (SyntaxException ex) { said = $"cannot read the condition: {ex.Message}{OutOfOrder(ex)}"; return null; }
        var kept = new List<int>();
        // (A name it reads that nothing is called by: said, of a table of no rows too. See WrongName.)
        if (WrongName(where.Root, RowCtx(t, 0, where, null)) is { } unknown) { said = OfQuestion(t, where, unknown); return null; }
        foreach (int r in rows)
        {
            var v = Chooses(Eval(where.Root, RowCtx(t, r, where, null)));
            if (v is ErrorValue e) { said = $"row {Quote(RowLabel(t, r))}: error {e.Code}: {e.Message}"; return null; }
            if (v is not BoolValue b) { said = $"the condition must come to true or false, but it is {Kind(v)}"; return null; }
            if (b.B) kept.Add(r);
        }
        return kept;
    }

    /// <summary>The most lines `TABLE at FILE:LINE` gives of a row.</summary>
    public const int MostWholeLines = 2000;

    /// <summary>The most characters it gives of one (its first lines, and how to ask for the rest), and the most lines of those asked by a pattern.</summary>
    public const int MostWholeCharacters = 24000, MostChosenLines = 300;

    // The most lines a pattern of several ways finds with nothing said of how many each way found.
    const int MostLinesUnsaid = 50;

    // The ways of a pattern: what stands between the `|` at its outermost, `(a|b|c)` and `a|b|c`. One: no `|` there.
    static List<string> Ways(string pattern)
    {
        string p = pattern;
        // (One pair of brackets around all of it is taken off.)
        if (p.Length > 2 && p[0] == '(' && p[^1] == ')' && !p.StartsWith("(?", StringComparison.Ordinal))
        {
            int depth = 0, closes = -1;
            for (int i = 0; i < p.Length && closes < 0; i++)
            {
                if (p[i] == '\\') { i++; continue; }
                if (p[i] == '(') depth++;
                else if (p[i] == ')' && --depth == 0) closes = i;
            }
            if (closes == p.Length - 1) p = p[1..^1];
        }
        var ways = new List<string>();
        int level = 0, from = 0;
        bool inClass = false;
        for (int i = 0; i < p.Length; i++)
        {
            char c = p[i];
            if (c == '\\') { i++; continue; }
            if (inClass) { if (c == ']') inClass = false; continue; }
            if (c == '[') inClass = true;
            else if (c == '(') level++;
            else if (c == ')') level--;
            else if (c == '|' && level == 0) { ways.Add(p[from..i]); from = i + 1; }
        }
        ways.Add(p[from..]);
        return [.. ways.Where(w => w.Length > 0)];
    }

    // A question for the row written at a place, `TABLE at FILE:LINE`. Null: not one; `稼働 at 2026-11-12 14:53:22`, a
    // time and no place (no letter before its last colon, as PlaceAsked tells them), asks for the rows that time is in.
    static Match? WholeRowAsked(string text) =>
        WholeRowQuery.Match(text.Trim()) is { Success: true } asked && asked.Groups[2].Value.Any(char.IsLetter)
            && !TryDateTime($"{asked.Groups[2].Value.Trim().Trim('"')}:{asked.Groups[3].Value}", out _) ? asked : null;

    // `全体 at "Robot.log:69864"`: the row written at that line, whole, as the file has it: its line and the lines under it
    // up to the next row (a stack trace whose end is past the 500 characters a cell keeps, DESIGN.md §11.106).
    string? WholeRow(Question q)
    {
        // (`lines 120..160`, a range as other languages write it: in Soro one line to another is `to`, as `during A to B`
        // says it. DESIGN.md §11.320.)
        if (q.Dotted is { } dotted)
            return No($"from one line to another is written with `to`: … lines {dotted.Groups[1].Value} to {dotted.Groups[2].Value}");
        if (q.Place is not { } asked || FindTable(asked.Groups[1].Value) is null) return null;
        string said = asked.Groups[2].Value.Trim().Trim('"');
        if (!int.TryParse(asked.Groups[3].Value, out int line)) return No($"no file has a line {asked.Groups[3].Value}");
        var files = DataFiles.Where(f => Names(said, f)).ToList();
        if (files.Count == 0) return No($"the book reads no file '{said}'{(DataFiles.Any(f => FileName(f).Contains(said, StringComparison.OrdinalIgnoreCase)) ? NoPlace(FindTable(asked.Groups[1].Value), new TextValue(said)) : "")}");
        if (files.Count > 1) return No($"'{said}' names {files.Count} files the book reads ({string.Join(", ", files.Take(3).Select(FileName))}): name one by its folder too, {FileName(files[0])}:{line}");
        var file = files[0];
        // (A row of what was written out as a table, of a sheet, a database or a log of Windows events: its place is no
        // line of the file (an event's number, a rowid), and the row is its cells, each that holds something by its
        // column: an event of 383 columns, nearly all empty. It was "has no line 26240". DESIGN.md §11.324.)
        // (Nor is a file that is a row itself, `each file`, a text to show.)
        var root = FindTable(asked.Groups[1].Value);
        while (root is { Decl.EachFile: false, Source: { } under }) root = under;
        if (Sheets.Laid(file) != null || root is { Decl.EachFile: true })
        {
            if (RowAtPlace(FindTable(asked.Groups[1].Value)!, $"{FileName(file)}:{line}", out var wrong) is not { } placed) return No(wrong ?? $"{FileName(file)} has no row {line}");
            var of = _tables[placed.Table];
            var whole = new StringBuilder($"{FileName(file)}:{line}, a row of '{of.Name}':\n");
            var (secrets, masked) = MaskOf(of);
            foreach (var column in of.Columns)
                if (GetCell(of, placed.Row, column) is var v && v is not EmptyValue)
                    whole.Append("  ").Append(column.Name).Append(": ")
                        .Append((masked.Contains(column.Name) ? Masked : secrets ? WithoutSecrets(Format(v), column.Name) : Format(v)).Replace("\n", "\n    ")).Append('\n');
            return whole.ToString().TrimEnd();
        }
        // (A row begins at a line the table reading the file reads as one; a file read so by none: its rows are a line each.)
        var readBy = _keyed.Values.Concat(Tables).FirstOrDefault(t => t.Decl.Pattern != null && t.Files.Contains(file, Workbook.PathComparer));
        // (Every line up to the one asked is matched: the compiled pattern the file was read with.)
        var begins = readBy == null ? null : PatternRows.Reading(readBy.Decl.Pattern!);
        var lines = new List<string>();
        int start = 0, last = 0;
        bool more = false;
        // (Shared: a log is read as it is being written.)
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
        // (As the table read the file: a log in Shift_JIS was shown here as UTF-8, its Japanese broken, beside cells of
        // the same lines that were right. DESIGN.md §11.155.)
        using var reading = new StreamReader(stream, PatternRows.EncodingOf(file).Encoding, detectEncodingFromByteOrderMarks: true);
        // (Of a section, to the line it ends with: what follows is of no section.)
        var ends = readBy?.Decl.Sections.FirstOrDefault(x => x.StartsWith("\tend\t", StringComparison.Ordinal)) is { } closing ? PatternRows.Reading(closing[5..]) : null;
        bool ended = false;
        // `… lines "REGEX"`, `… lines 120 to 160`: of the row, the lines a pattern finds, or those of so many lines of the
        // file, each with its line. A section of two thousand lines is not read to find the seven of its errors.
        Regex? only = null;
        if (asked.Groups["only"].Success)
        {
            try { only = new Regex(AnySpace.Pattern(asked.Groups["only"].Value), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)); }
            catch (ArgumentException e) { return No($"'{asked.Groups["only"].Value}' is not a pattern: {e.Message}"); }
        }
        (int From, int To)? part = null;
        if (asked.Groups["from"].Success)
        {
            if (!int.TryParse(asked.Groups["from"].Value, out int first) || !int.TryParse(asked.Groups["to"].Value, out int through))
                return No($"no file has a line {asked.Groups["to"].Value}");
            part = (first, through);
        }
        // (`… context 25`: so many lines of the file before and after the line asked, below.)
        int? about = asked.Groups["about"].Success && int.TryParse(asked.Groups["about"].Value, out int aboutLines) ? aboutLines : null;
        bool some = only != null || part != null;
        int most = some ? int.MaxValue : MostWholeLines, all = 0;
        // (A line within a row, under its first: the row from its first line. The lines before the line asked are kept
        // from the last that began a row; past so many of them, the row is given from the line asked.)
        for (int n = 1; reading.ReadLine() is { } l; n++)
        {
            last = n;
            bool begin = begins == null || begins.IsMatch(l.AsSpan().TrimEnd());
            if (n <= line)
            {
                if (begin || lines.Count == most) { lines.Clear(); start = n; ended = false; }
                if (!ended) lines.Add(l);
                if (ends != null && !begin && ends.IsMatch(l.AsSpan().TrimEnd())) ended = true;
                continue;
            }
            if (begin) break;
            if (ended) continue;
            if (lines.Count == most) { more = true; break; }
            lines.Add(l);
            if (ends != null && ends.IsMatch(l.AsSpan().TrimEnd())) ended = true;
        }
        if (last < line || line < 1) return No($"{FileName(file)} has no line {line}");
        while (lines.Count > 1 && lines[^1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
        // (A column the table masks whole is somewhere in the line: where, only the pattern tells. It is not shown.)
        if (Tables.Concat(_keyed.Values).FirstOrDefault(t => t.Files.Contains(file, Workbook.PathComparer) && MaskOf(t).Columns.Count > 0) is { } masking)
            return No($"the row whole would show what '{masking.Name}' masks ({string.Join(", ", MaskOf(masking).Columns)}): ask for its columns, {asked.Groups[1].Value} show COLUMN, COLUMN where …");
        // (An empty line after a row is no line of it: "line 55 is within the row that begins at line 54" stood over a row
        // of one line. Soro-Lab r123.)
        var within = start >= line ? "" : line - start >= lines.Count ? $"; line {line} is empty, after the row that begins at line {start}" : $"; line {line} is within the row that begins at line {start}";
        all = lines.Count;
        string name = FileName(file), row = $"{asked.Groups[1].Value} at \"{name}:{start}\"";
        // (`… context 25`: so many lines of the file before and after the line asked, whatever rows they are of, as grep's
        // -C gives them, each with its line; those of the row the line is in with a * before them. The line of a row of a
        // table of lines (`lines "^!!!"`) is what its `at` gives: the lines about it, without a sum done by hand (§11.159).
        // It was of the row alone: of a row of one line, that line, under a head that said lines 553 to 559. Soro-Lab r80.)
        if (about is { } wide)
        {
            int from = Math.Max(1, line - wide), to = line + wide, end = start + all - 1;
            var about2 = new List<string>();
            stream.Position = 0;
            using var again = new StreamReader(stream, PatternRows.EncodingOf(file).Encoding, detectEncodingFromByteOrderMarks: true);
            for (int n = 1; n <= to && again.ReadLine() is { } l; n++)
                if (n >= from && about2.Count < MostChosenLines) about2.Add($"{(n >= start && n <= end ? "*" : " ")} {n}: {l.TrimEnd()}");
            int through = from + about2.Count - 1;
            string its = start == end ? $"line {start}" : $"lines {start} to {end}";
            return $"{name}:{line}, lines {from} to {through} of the file (the row is {its}, each with a *):\n" + string.Join("\n", about2);
        }
        if (some)
        {
            // (Each with the line of the file it is written on: a mark names a row so, and the next question a part.)
            var chosen = new List<string>();
            int found = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                int at = start + i;
                bool wanted;
                try { wanted = part is var (from, to) ? at >= from && at <= to : only!.IsMatch(lines[i].TrimEnd()); }
                catch (RegexMatchTimeoutException) { return No($"the pattern '{asked.Groups["only"].Value}' took too long on line {at}"); }
                if (!wanted) continue;
                found++;
                if (chosen.Count < MostChosenLines) chosen.Add($"  {at}: {lines[i].TrimEnd()}");
            }
            string what = part is var (a, b) ? $"lines {a} to {b}" : $"the lines written `{asked.Groups["only"].Value}`";
            if (found == 0) return $"{name}:{start}, a row of {all:#,0} lines (to line {start + all - 1}){within}: none of {what}";
            // (Of more than are shown, by a pattern of several ways: how many of each, to ask for fewer. A pattern of five
            // found 12,722 lines, 12,000 of them by one of the five. §11.159.)
            // (And of more than a screen of them, shown or not: 172 lines came for a pattern of three ways, one of them a
            // common word, and nothing said which. §11.163.)
            string byWay = "";
            if (found > MostLinesUnsaid && only != null && Ways(asked.Groups["only"].Value) is { Count: > 1 } ways)
            {
                var each = new List<string>();
                foreach (var way in ways)
                {
                    try { var one = new Regex(AnySpace.Pattern(way), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)); each.Add($"`{way}` {lines.Count(l => one.IsMatch(l.TrimEnd())):#,0}"); }
                    catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException) { }
                }
                if (each.Count > 1) byWay = $"\n  (of them, by the ways of the pattern: {string.Join(", ", each)})";
            }
            return $"{name}:{start}, a row of {all:#,0} lines (to line {start + all - 1}){within}: {what}, {found:#,0}{(found > chosen.Count ? $", the first {chosen.Count}" : "")}:\n" + string.Join("\n", chosen) + byWay;
        }
        // (No more than is read at once: a section of 2,002 lines, 190 thousand characters, was more than an answer
        // holds, and its lines were read outside Soro. The first of them, and how to ask for the rest.)
        int shown = 0, room = MostWholeCharacters;
        while (shown < lines.Count && (room -= lines[shown].TrimEnd().Length + 3) >= 0) shown++;
        shown = Math.Max(1, shown);
        string cut = shown < lines.Count || more
            ? $"\n  … {(more ? "more than " : "")}{all - shown:#,0} more lines, to line {start + all - 1}{(more ? " and on" : "")}. Of a row so long: the lines written some way, `{row} lines \"^!!!\"` (a pattern; each with its line of the file), or a part of it, `{row} lines {start + shown} to {start + shown + 99}`"
            : "";
        return $"{name}:{start}, the row whole ({all} lines{(more ? $", the first {MostWholeLines}" : "")}{within}):\n" + string.Join("\n", lines.Take(shown).Select(l => "  " + l.TrimEnd())) + cut;
    }

    // `check NAME`, `check EXPRESSION` as a question: not a table named `check` asked of (`check where …`).
    static readonly Regex ClaimAsked = new(@"^\s*check\s+(?!(?:overview|show|where|around|marked|at|sort|top|col|by|having|after|before|during)\b)\S", RegexOptions.CultureInvariant);

    // `solve NAME`, quoted or asked: the name, where the book has no table called `solve` (that one is asked of as any
    // table, `solve where …`, and a column alone after it is shown by `show`).
    static readonly Regex SolveAsked = new(@"^\s*solve\s+([\p{L}_][\p{L}\p{Nd}_]*)\s*$", RegexOptions.CultureInvariant);

    string? SolveNamed(string question) =>
        SolveAsked.Match(question) is { Success: true } named && Lexer.IsName(named.Groups[1].Value) && FindTable("solve") == null ? named.Groups[1].Value : null;

    // Whether a quote of a page is a claim of it, with a sign: `check …`, and a solve by its name.
    bool Claims(string question) => Regex.IsMatch(question.TrimStart(), @"^check\s") || SolveNamed(question) is { } solved && Decl.Solves.Any(d => d.Name == solved);

    // A solve asked as a page says it, `solve NAME`: its lines, what the page would show, and each of its conditions
    // with the two sides as they stand.
    string SolveStanding(string question)
    {
        var answer = QuotedNow(question, code: true);
        if (answer.Unanswered is { } why && why != NotSo) return No(why);
        var decl = Decl.Solves.First(d => d.Name == SolveNamed(question));
        var state = Solver.State(this, decl);
        var said = new StringBuilder($"{question.Trim()}   ({WrittenAt(decl.At)})\n  => {answer.Text}");
        if (decl.Sense != null) said.Append($"\n  {decl.Sense} {decl.Objective}: {state.Objective}");
        foreach (var c in state.Conditions) said.Append($"\n  {(c.Holds ? "✓" : "✗")} {c.Condition.Text.Trim()}: {c.Says}");
        said.Append("\n  (as the values of the book stand: whether better ones are to be found is asked of soro_solve)");
        return said.ToString();
    }

    // A claim asked as a page says it, `check NAME` of a check of the book or `check EXPRESSION`: its sign as the page
    // would show it (with what `show` puts beside it), and what the finding of the page would say of it: the rows it
    // is not so of, the first of them and the question that lists them; that it is a claim of nothing, or may say less
    // than its sentence. A quote is a question (§11.293), and this one was not: "unexpected 'NAME'". A check with a
    // name was seen to fail only by proposing the book again, and its rows were asked for by its condition copied
    // out. Soro-Lab r128, DESIGN.md §11.433.
    string Claimed(string question)
    {
        var answer = QuotedNow(question, code: true);
        if (answer.Unanswered is { } why && why != NotSo) return No(why);
        var said = new StringBuilder(question);
        string name = Regex.Match(question, @"^check\s+([\p{L}_][\p{L}\p{Nd}_]*)(?:\s+show\b.*)?$", RegexOptions.Singleline) is { Success: true } byName ? byName.Groups[1].Value : "";
        var named = Checks.Where(c => c.Decl.Name == name).ToList();
        foreach (var check in named)
            said.Append($"\n  {(check.Decl.Warn ? "warn" : "check")} {name}{(check.Decl.Label is { } label ? " " + Lexer.Literal(label) : "")} {check.Decl.Formula.Text.Trim()}   ({(check.Table is { } under ? $"of each row of {under}, " : "")}{WrittenAt(check.Decl.At)})");
        said.Append($"\n  => {answer.Text}");
        if (answer.Unanswered == NotSo)
        {
            if (answer.First is { } first) said.Append($"\n  ({first})");
            // (Of each row of a table: how many it is not so of, and the rows by the condition turned about.)
            foreach (var check in named.Where(c => c.Table != null && !c.Passed))
                said.Append($"\n  (not so of {check.Failed:#,0} of the {check.Rows:#,0} rows of {check.Table}{(check.NotEvaluated > 0 ? $", and not calculated of {check.NotEvaluated:#,0}" : "")}: `{check.Table} where not ({check.Decl.Formula.Text.Trim()})`)");
        }
        else if (answer.NoLog is { } none) said.Append($"\n  (a claim of what {none}, SR284)");
        else if (answer.Vacuous is { } vacuous) said.Append($"\n  (a claim of nothing, SR275: it {vacuous})");
        else if (answer.Weak is { } weak) said.Append($"\n  ({weak})");
        return said.ToString();
    }

    string Asked(string text, int maxRows, bool? places) => Asked(Question.AsRead(text), maxRows, places);

    string Asked(Question q, int maxRows, bool? places)
    {
        string text = q.Text;
        // (Several with commas between them are each asked, below.)
        if (ClaimAsked.IsMatch(text) && FindTable("check") == null && BookParser.SplitOutside(text, ',') is not { Count: > 1 }) return Claimed(text.Trim());
        if (SolveNamed(text) != null) return SolveStanding(text);
        // (What is wrong with how it is written, as the check before the files are read says it: WrongWritten.)
        if (WrongWritten(q, name => FindTable(name) != null) is { } written) return No(written);
        // (Before the rows about moments: `… by 元 around …` counts those rows by a column.)
        // (Whether it was answered, known here too: a `where` after `by` refused, as of the groups, was said to be read as
        // one of the rows before the refusal. §11.235.)
        var outer = NotAnswered.Value;
        var refused = new System.Runtime.CompilerServices.StrongBox<bool>();
        NotAnswered.Value = refused;
        string? grouped;
        try { grouped = Grouped(q, maxRows); }
        finally { NotAnswered.Value = outer; }
        if (refused.Value && outer != null) outer.Value = true;
        if (grouped != null)
            return WhereAfterBy(text) && !refused.Value ? "(`where` after `by` is read as a condition of the rows, as before it; a condition of the groups is `having`.)\n" + grouped : grouped;
        if (Around(q, maxRows) is { } nearby) return nearby;
        // (`稼働 at "Agent.log:120"`, of a pivot or a pair: the row of it that line was written in, as `稼働 at` of any
        // moment. A row of it is written on no line, and the line was shown, whatever table was asked. DESIGN.md §11.394.)
        if (q.Place is { } placeOf && !placeOf.Groups["only"].Success && !placeOf.Groups["from"].Success && !placeOf.Groups["about"].Success
            && FindTable(placeOf.Groups[1].Value) is { } lasting && (GroupsOf(lasting) != null || PairOf(lasting) != null))
        {
            text = $"{lasting.Name} where at \"{placeOf.Groups[2].Value}:{placeOf.Groups[3].Value}\"";
            q = Question.AsRead(text);
        }
        else if (WholeRow(q) is { } whole) return whole;
        if (Overview(q, maxRows) is { } overview) return overview;

        // `TABLE marked`, `TABLE marked within 5 rows`: the rows the table marks (`mark` under it), alone or each with so
        // many rows before and after it, in the table's order (a `where` chooses among them: DESIGN.md §11.409).
        // `TABLE marked within 30s`: with the rows of so long before and after each, by the table's time (a log of many
        // lines a second beside one of a few a day: so many rows says nothing there. DESIGN.md §11.105).
        if (q.Marked is var (markedOf, show, narrow, windowAsked) && FindTable(markedOf) is { } marking)
        {
            if (!HasMarks(marking)) return No(NoMarks(marking, show, narrow, windowAsked));
            string? within = null;
            List<int> about;
            (TimeSpan Before, TimeSpan After) window = default;
            Column? time = null;
            if (windowAsked != null && InRowsAbout(windowAsked) is { } inRows)
            {
                if (RowsMarked(marking, inRows, out var badRows) is not { } found) return No(badRows!);
                about = found.Rows;
                within = $"{windowAsked.Trim()} of each";
                if (narrow != null) { if (Kept(marking, narrow, about, out var bad) is { } kept) about = kept; else return No(bad!); }
            }
            else if (windowAsked != null)
            {
                if (Window(windowAsked) is not { } windowSaid) return No(MarkedHow(marking.Name, windowAsked));
                window = windowSaid;
                if ((time = TimeOf(marking)) == null) return No($"'{marking.Name}' has no column of times to look about the marked rows by: `{marking.Name} marked within 5 rows` shows so many rows before and after each");
                AllCellsOf(marking, time);
                Note(marking, time);
                about = Within(marking, time, [.. MarkedRows(marking).Select(r => GetCell(marking, r, time)).OfType<DateTimeValue>().Select(v => v.T)], window);
                within = $"{windowAsked.Trim()} of each, by {time.Name}";
                if (narrow != null) { if (Kept(marking, narrow, about, out var bad) is { } kept) about = kept; else return No(bad!); }
            }
            else if (narrow != null)
            {
                if (Kept(marking, narrow, Enumerable.Range(0, marking.RowCount), out var bad) is not { } kept) return No(bad!);
                about = About(marking, kept, 0);
            }
            else about = About(marking, [.. Enumerable.Range(0, marking.RowCount)], 0);
            var marked = MarkedRows(marking).ToHashSet();
            // (The rows a `mark at` names, by hand, apart from those a condition marks: ★ before them, DESIGN.md §11.71.)
            var named = NamedMarkedRows(marking).ToHashSet();
            var told = new StringBuilder();
            told.AppendLine($"{marking.Name}{(narrow != null ? $" where {narrow}" : "")}: {marked.Count} of {marking.RowCount} rows are marked" + (named.Count > 0 ? $", {named.Count} of them named by `mark at` (★)" : "")
                + (within != null ? $"; shown with the rows {within} ({about.Count} rows; * marks the marked ones{(named.Count > 0 ? ", ★ the named ones" : "")})" : ""));
            if (about.Count == 0) return told.ToString().TrimEnd();
            var made = new List<(Column Column, Formula Formula)>();
            List<Column>? columns = null;
            if (show != null)
            {
                if (!Showing(marking, show, made, out var listed, out var badShow)) return No(badShow!);
                // (What adds up the rows, alone: said once, of those rows, as of those `around` a row. `show count() marked`
                // was the count of the whole table on the line of each marked row. DESIGN.md §11.413.)
                if (Together(marking, listed, made))
                {
                    if (Once(new RowSet(marking, InOrder(about)), made, out badShow) is not { } together) return No(badShow!);
                    told.AppendLine($"{about.Count} rows, of them together:");
                    Together(told, marking, made, together);
                    return told.ToString().TrimEnd();
                }
                if (Unsaid(marking, narrow, made) is { } badWhere) return No(badWhere);
                if (!Made(marking, about, made, about.Count, out badShow)) return No(badShow!);
                columns = listed;
            }
            bool sign = within != null || named.Count > 0;
            // (Which are the marked ones, and which named, is said before each line: with rows about them, or with rows named.)
            void Listing(IReadOnlyList<int> rows, int of) => Signed(told, marking, rows, of, columns, sign ? r => named.Contains(r) ? "★" : marked.Contains(r) ? "*" : " " : null);
            // (Of a few marked rows looked about by time, the rows of each under it, so many of each, as `around` shows
            // them: of five marks, the 60 rows shown were of the first two. DESIGN.md §11.112.)
            var moments = time == null ? [] : MarkedRows(marking).Select(r => GetCell(marking, r, time)).OfType<DateTimeValue>().Select(v => v.T).Distinct().Order().ToList();
            if (moments.Count > 1 && Meeting(moments, window) is { Count: <= MostMomentsApart } met)
            {
                int each = Math.Max(MinRowsAMoment, maxRows / met.Count);
                foreach (var m in met)
                {
                    var its = about.Where(r => GetCell(marking, r, time!) is DateTimeValue { T: var at } && at >= m.First - window.Before && at <= m.Last + window.After).ToList();
                    told.AppendLine();
                    told.AppendLine(Met(m.First, m.Last, m.Count, its.Count));
                    Listing([.. its.Take(each)], its.Count);
                }
            }
            else Listing([.. about.Take(maxRows)], about.Count);
            return told.ToString().TrimEnd();
        }
        if (RowsOf(q, maxRows, out var said, out var shadowed, out var beforeTop) is var (t, rows, only, once))
        {
            var sb = new StringBuilder();
            // (What adds up the rows, alone: said once, of the rows the condition keeps. DESIGN.md §11.124.)
            if (once != null)
            {
                sb.AppendLine($"{t.Name}: {rows.Count} of {Listed(t).Count} rows; of them together:");
                Together(sb, t, once.Value.Made, once.Value.Values);
                foreach (var note in EmptyAmongAsked(t, q)) sb.AppendLine($"  (SR323: {note})");
                return sb.ToString().TrimEnd();
            }
            // (Of `top N`, how many the question kept before it: "8 of 16,058 rows" said nothing of the 58 the condition
            // kept, and the counts under it were read as of all of them. Soro-Lab r92.)
            var all = beforeTop ?? rows;
            sb.AppendLine(all.Count > rows.Count
                ? all.Count == Listed(t).Count ? $"{t.Name}: {rows.Count} of {all.Count:#,0} rows (`top {rows.Count}`)"
                : $"{t.Name}: {rows.Count} of {all.Count:#,0} rows the question keeps (`top {rows.Count}`), of {Listed(t).Count:#,0}"
                : $"{t.Name}: {rows.Count} of {Listed(t).Count} rows");
            // (Of all the rows kept, before `top`: of the eight shown, "0x80070005" 0 was read as a word `has` had missed. r92.)
            // (Of `has any (…)`, how many of the rows each word holds for: 281 rows of six words, and which word found them
            // could not be seen, nearly all of them a path that held one. Soro-Lab r63, DESIGN.md §11.297.)
            // (Not under a `not`: `発信 not has any (…)` and `not (発信 has any (…))` keep the rows that hold none of them, each
            // word 0 of them. The `not` was read as the column's name, `not has "jpac"` asked, and the question failed. Soro-Lab r74.)
            if (all.Count > 0 && Regex.Match(text, @"([\p{L}_][\p{L}\p{Nd}_]*)\s+has\s+any\s*\(((?:\s*(?:""[^""]*""|`(?:[^`]|``)*`)\s*,?)+)\)") is { Success: true } any
                && any.Groups[1].Value != "not" && !UnderNot(text, any.Index))
            {
                var words = Lexer.Texts().Matches(any.Groups[2].Value).Select(m => Lexer.WholeText(m.Value, out _)).OfType<string>().ToList();
                var counts = new List<string>();
                // (Words that are one but for their capitals are one word to `has`, counted once: "Version" 7 and "version"
                // 7 read as two kinds of row. Soro-Lab r83, DESIGN.md §11.337.)
                var same = words.GroupBy(w => w, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var word in same)
                {
                    var one = ExprParser.Parse($"{any.Groups[1].Value} has {Lexer.Literal(word.Key)}");
                    counts.Add($"{string.Join(" and ", word.Select(Lexer.Literal))} {all.Count(r => Eval(one.Root, new Ctx(t, r, null, one, null)) is BoolValue { B: true }):#,0}");
                }
                if (words.Count > 1) sb.AppendLine($"  (of {(all.Count > rows.Count ? $"all {all.Count:#,0} of them, not only those shown" : "them")}, each word of `has any`: {string.Join(", ", counts)}"
                    + (same.Any(g => g.Count() > 1) ? $"; `has` takes no heed of capitals, and {string.Join(", ", same.Where(g => g.Count() > 1).Select(g => string.Join(" and ", g.Select(Lexer.Literal))))} are one word" : "") + ")");
            }
            // (Where each is written, by default for the rows of files: what a finding cites, and `mark at` names.)
            if (rows.Count > 0) TextReport.Grid(sb, this, t, [.. rows.Take(maxRows)], rows.Count, totals: false, only,
                // (Not beside a place the question shows itself, `show 開始, 件数, 開始.at`: the same place twice. r125.)
                places ?? (!t.Decl.IsPivot && Under(t, rows[0]).Table != null && only?.Any(c => c.Name == "at" || c.Name.EndsWith(".at", StringComparison.Ordinal)) != true), asked: true);
            // (More rows than are shown: what to ask next, said. Fifty wide rows of 279 came back in the order of time, nine
            // in ten of them of no use, and the next question was the same one narrowed by guessing. Soro-Lab F0015.)
            if (rows.Count > maxRows)
                sb.AppendLine($"  (the first {maxRows} of {rows.Count:#,0}, in the table's order. To see what they are before reading them: `{t.Name} show count() by COLUMN where …` counts them by a column, `… by shape(COLUMN)` by what a text says; `… sort COLUMN desc top 20` takes the largest)");
            Mistakes(sb, t, rows.Take(maxRows), only);
            if (shadowed != null) sb.AppendLine($"  ({shadowed})");
            foreach (var note in EmptyAmongAsked(t, q)) sb.AppendLine($"  (SR323: {note})");
            return sb.ToString().TrimEnd();
        }
        if (said != null) return No(said);

        Formula formula;
        try { formula = ExprParser.Parse(text); }
        catch (SyntaxException ex)
        {
            // (Several, with commas between them, `振り子の傾き, g`: each answered in turn. Values alone were asked so by
            // showing them on every row of a table, nine rows of the same number. Soro-Lab F0038.)
            if (Syntax.BookParser.SplitOutside(text, ',') is { Count: > 1 } several && several.All(p => p.Trim().Length > 0) && !Regex.IsMatch(text, @"\d,\d"))
            {
                var each = several.Select(p => p.Trim()).ToList();
                // (One of them that cannot be read is said by what is wrong with it, when another of them can be: of
                // the whole it was "unexpected ','", and what the one was told, how it is written, was lost.)
                // (And the others are answered all the same, as beside one that is read and comes to an error: three of
                // nine that could not be read were three questions asked again, each for the next one's refusal. None of
                // them read: the whole is no list, and is said as it was written.)
                bool read = false;
                foreach (var one in each)
                    try { if (!ClaimAsked.IsMatch(one)) ExprParser.Parse(one); read = true; break; }
                    catch (SyntaxException) { }
                if (!read) return No($"cannot read '{text}': {ex.Message}");
                // (One of them asked of a scenario, `g, g in 外れ値も入れた場合`: that one there, as it is asked alone.)
                return EachAsked(each, one => InScenario(one) != null ? Query(one, maxRows, places) : Asked(one, maxRows, places));
            }
            return No($"cannot read '{text}': {ex.Message}");
        }

        var trace = new List<(string Text, Value Value)>();
        var result = Worked(formula, new Ctx(null, 0, null, formula, trace));
        var answer = new StringBuilder();
        answer.AppendLine(formula.Text);
        foreach (var (name, value) in trace)
            if (name != formula.Text) answer.AppendLine($"  {name} = {Seen(value, name, null)}");
        answer.Append($"  => {Result(result, formula.Text, null)}");
        // (A claim that is not so, `all(TABLE, CONDITION)` or `count(TABLE where …) = 0`: of how many rows, the first of
        // them, and the question that lists them, as a check says it. It was `false` alone, and the condition was
        // written again, turned about, to see one. Soro-Lab r102, DESIGN.md §11.394.)
        if (result is BoolValue { B: false } && (Failing(formula) ?? FirstOfCounted(formula)) is { } fell) answer.Append($"\n  ({fell})");
        // (One that is so and could not but be: asked before it is written in a page, where it is SR275. §11.403.)
        if (result is BoolValue { B: true } && Vacuous(formula) is { } vacuous) answer.Append($"\n  (a claim of nothing, SR275: it {vacuous})");
        // (As many rows on each side of a claim, and not the same ones: as the claim is told in a page, SR282. §11.413.)
        else if (result is BoolValue { B: true } && AsManyRowsApart(formula) is { } many) answer.Append($"\n  ({many})");
        // (Rows of the very time of the row `after` or `before` names, which it leaves out: §11.300.)
        if (result is not ErrorValue)
            foreach (var note in SameMoments(formula).Concat(RowsOfAnotherFile(formula)).Concat(OneOfSeveral(formula)).Concat(SilencesAsEver(formula)).Concat(EmptyAmong(formula, null).Select(n => "SR323: " + n))) answer.Append($"\n  ({note})");
        // (A name that is not there, a formula that cannot be read as the book reads it: not answered. An error of the
        // data, `#SR301` of a division by zero, is the answer.)
        if (result is ErrorValue { Code: var code } && (code.StartsWith("SR1", StringComparison.Ordinal) || code.StartsWith("SR2", StringComparison.Ordinal))) No("");
        return answer.ToString();
    }

    /// <summary>What a formula comes to, asked of the book as a `value` line would be (an error value when it cannot be read or calculated).</summary>
    public Value Evaluate(string text)
    {
        Formula formula;
        try { formula = ExprParser.Parse(text); }
        catch (SyntaxException ex) { return new ErrorValue(ex.Formula != null ? "SR111" : "SR110", $"cannot read '{text}': {ex.Message}"); }
        return Worked(formula, new Ctx(null, 0, null, formula, null));
    }

    // The rows a question lists (`TABLE`, `TABLE where CONDITION`); null when it is no question of rows, or cannot be
    // answered (then `said` is why).
    // `Columns`: the columns asked for after the table's name (`TABLE show A, B`), null when none were (then all of them).
    // `sort A, B desc` and `top N` after: in that order, so many of them, as the lines under a table say it (DESIGN.md §11.94).
    // `showing`: how many of the rows will be shown, the first: a formula `show` says is calculated for those.
    // `Once`: what the question shows is of its rows together (`T show count(), max(ms) where …`): each thing asked and
    // what it came to, said once; Rows are then those it is of.
    (TableData Table, List<int> Rows, List<Column>? Columns, (List<(Column Column, Formula Formula)> Made, Value[] Values)? Once)? RowsOf(Question q, int showing, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? said, out string? shadowed, out List<int>? beforeTop)
    {
        said = null;
        shadowed = null;
        beforeTop = null;
        string whole = q.Text;
        var (_, sort, top) = q.Ordered;
        // (`logs top 2 where qty > 2`, `logs show job, qty top 3 sort qty desc`: so many rows are kept last, of those the
        // condition keeps in the order said, and `top` is written last. "cannot read 'qty top 3': unexpected 'top'" did
        // not say where it goes. DESIGN.md §11.460.)
        if (TopEarly(q, _tables.ContainsKey) is { } early)
        {
            said = early;
            return null;
        }
        if (q.Rows is not var (name, show, condition)) return null;
        if (!_tables.TryGetValue(name, out var t))
        {
            // (With columns after it, it can only be a table that was meant.)
            if (show != null) said = $"unknown table '{name}' (tables: {TableNames()})";
            return null;
        }
        Note(t.Rows);
        var made = new List<(Column Column, Formula Formula)>();
        List<Column>? only = null;
        if (show != null)
        {
            if (!Showing(t, show, made, out var listed, out said)) return null;
            only = listed;
        }
        List<int> rows;
        if (condition == null) rows = [.. Listed(t)];
        else if (Kept(t, condition, Listed(t), out said) is { } kept) rows = kept;
        else return null;
        // (Nothing but what adds them up: said once, of the rows the condition keeps, as SQL answers a SELECT of aggregates
        // without a GROUP BY (DESIGN.md §11.124). Every row said the same, of every row of the table whatever `where` kept:
        // a count of 33,690 on each of 6,761 rows.)
        if (Together(t, only, made))
            return Once(new RowSet(t, condition == null && t.Groups == null ? new AllRows(t.RowCount) : InOrder(rows)), made, out said) is { } values ? (t, rows, only, (made, values)) : null;
        // What `show` calculates of each row reads the rows of the table, as the same formula does anywhere: the condition
        // chooses the rows shown, and changes nothing a formula reads. Where it could have been meant to, the formula says
        // which rows, or is refused (DESIGN.md §11.359).
        if (Unsaid(t, condition, made) is { } unsaid) { said = unsaid; return null; }
        if (sort != null)
        {
            var keys = new List<(Column Column, bool Descending)>();
            foreach (var part in TopLevelParts(sort))
            {
                var sm = Regex.Match(part, @"^(.*?)(?:\s+(asc|desc))?$");
                if (sm.Groups[2].Value == "asc") { said = ExprParser.NoAsc; return null; }
                string[] words = sm.Groups[2].Value == "desc" ? [sm.Groups[1].Value.Trim(), "desc"] : [sm.Groups[1].Value.Trim()];
                if (words[0].Length == 0) { said = $"write what to sort by: {t.Name} sort A, B desc, len(message)"; return null; }
                var column = t.Find(words[0]);
                // (A formula, `sort len(内容) desc`: worked out for the rows kept, as one `show` gives, and sorted by. As the
                // `sort` of a table of the book and of a question that groups take one. DESIGN.md §11.341.)
                if (column == null && !Lexer.IsName(words[0]) && made.All(x => x.Column.Name != words[0]))
                {
                    Formula formula;
                    try { formula = ExprParser.Parse(words[0]); }
                    catch (SyntaxException ex) { said = $"cannot sort by '{words[0]}': {ex.Message}"; return null; }
                    var sortedBy = new Column(BookParser.SortedBy + words[0], ColumnKind.Data) { Shows = formula };
                    if ((said = Unsaid(t, condition, [(sortedBy, formula)])) != null || !Made(t, rows, [(sortedBy, formula)], rows.Count, out said)) return null;
                    keys.Add((sortedBy, words.Length == 2));
                    continue;
                }
                // (A name `show` gives a formula, `show 時刻, 所要 = timespan(match(内容, "…")) sort 所要 desc`: worked out for
                // every row the condition keeps, to put them in order by; as the same written as a column, `T col 所要 = …`,
                // was. It was refused as no column of the table. DESIGN.md §11.127.)
                if (column == null && made.FirstOrDefault(m => m.Column.Name == words[0]) is { Column: { } shown } named)
                {
                    if (!Made(t, rows, [named], rows.Count, out said)) return null;
                    column = shown;
                }
                else if (column == null) { said = $"'{t.Name}' has no column '{words[0]}' to sort by (columns: {ColumnNames(t)}){MadeHaving(t, words[0])}"; return null; }
                else AllCellsOf(t, column);
                keys.Add((column, words.Length == 2 && words[1] == "desc"));
            }
            rows = [.. Sorted(t, rows, keys)];
        }
        beforeTop = rows;
        if (top is { } n && rows.Count > n) rows = rows[..n];
        if (!Made(t, rows, made, showing, out said)) return null;

        shadowed = NamedAsColumn(t, made.Select(m => (m.Column.Name, m.Formula)), condition != null);
        return (t, rows, only, null);
    }

    // `TABLE top 2 where …`, `TABLE show A top 3 sort A desc`: `top` before what it is said after, and where it goes. Null: it is not.
    static string? TopEarly(Question q, Func<string, bool> isTable)
    {
        string whole = q.Text;
        return q.Ordered.Top == null && TopLevel(whole, " top ") is >= 0 and var early && Regex.Match(whole[(early + 5)..], @"^\s*([0-9]+)\s+(?=(?:where|sort|show)\b)") is { Success: true } soon
            && isTable(Regex.Match(whole.TrimStart(), @"^\S*").Value)
            ? $"`top {soon.Groups[1].Value}` is said last, after the condition and the order, as it keeps the first rows of those: {whole[..early].Trim()} {whole[(early + 5 + soon.Length)..].Trim()} top {soon.Groups[1].Value}"
            : null;
    }

    // A column of a question's own whose formula cannot be read, `T col n = len(内容 show n`: which, and why. Null: each reads.
    static string? ColumnsWrong(List<(string Name, string Formula)> columns)
    {
        foreach (var (name, formula) in columns)
        {
            try { ExprParser.Parse(formula); }
            catch (SyntaxException e) { return $"cannot read `col {name} = {formula}`: {e.Message}"; }
        }
        return null;
    }

    // A comma after `show` with no column after it, or `show` with none.
    static string ShowMissing(string table) => $"a column is missing after `{table} show`: write `{table} show A, B`";

    // (A name a question gives a formula that a column of the table has too, `by 種類 = match(内容, "…")` of a table whose
    // `filename` made 種類: the answer is of the formula, and a `where 種類 = "Install"` beside it reads the column. One
    // name, two things, as a pivot's `rows` of such a name (SR297) and a book's column of a name taken (SR202): said. Not
    // where the formula is that column, or reads it, `by 内容 = firstLine(内容)`: the same thing said otherwise. Soro-Lab r91.)
    static string? NamedAsColumn(TableData t, IEnumerable<(string Name, Formula Formula)> named, bool condition)
    {
        foreach (var (name, formula) in named)
            if (t.Find(name) != null && !Names(formula.Root).Contains(name))
                return $"'{name}' is a column of '{t.Name}' too: here it is `{Regex.Replace(formula.Text, @"\s+", " ").Trim()}`{(condition ? ", and the condition reads the column" : "")}; another name tells them apart, `{name}2 = …`";
        return null;
    }

    // What a formula of a row says of the other rows it reads, where a `where` outside it (of a question, of a pivot)
    // narrows the table. No `where` outside a formula changes the rows it reads (DESIGN.md §11.359): a window, `prev(内容
    // by 元)`, goes along the rows of its table, and an aggregate
    // with no table named, `last(版 before this.時刻)`, `count(same 元)`, goes over them, wherever it is written. Where the
    // narrowing could have been meant, the formula says which rows: all of them by the table's name (`prev(logs.内容 by
    // 元)`, `last(logs.版 before …)`), the rows kept by a `where` of its own (`prev(内容 where 発信 = "Chk" by 元)`), or
    // the rows are named, a subset, and asked of. Without it, refused: null when it
    // says. (Both were meant, and each read the other way said a table that looked right: `by 区間 = runs(時刻 gap 10min)`
    // under `where 発信 = "UserHost"` meant the runs of UserHost's rows (§11.113), and `by 直前 = shape(prev(内容 by 元))`
    // under `where 発信 = "Chk"` the line before each in its file, 201 Chk lines said to follow a Chk line (Soro-Lab r90,
    // r96). A note beside the answer was not read.) An aggregate's own rows are its own: a window in it goes along them,
    // `max(next(時刻) - 時刻)` of a group (§11.124); so are a group's, of a window of a key beside others (§11.114).
    internal static string? Unsaid(Formula formula, string table, string? condition, Func<string, bool> isTable)
    {
        foreach (var r in RowReaders(formula, formula.Root))
        {
            if (r.OfTable || r.Of is PathExpr { Segs: [NameSeg { Name: var first }, ..] segs } && first != This && isTable(first) && (!r.Window || segs.Count > 1)) continue;
            string written = formula.Slice(r.Node), call = Regex.Replace(written, @"\s+", " ").Trim();
            string? of = !r.Window && r.Call != null ? AggregateOfAll(written, r.Call, table)
                : r.Of is PathExpr { Segs: [NameSeg { Name: var name }, ..] } && name != This && r.Of.Start - r.Node.Start is var at && at > 0 && at < written.Length ? written[..at] + table + "." + written[at..] : null;
            string all = of != null ? $"`{Regex.Replace(of, @"\s+", " ").Trim()}`" : $"a column of '{table}', `col NAME = {call}`, read here by its name";
            if (condition != null && !r.OwnWhere)
            {
                string kept = condition.Trim();
                if (Regex.IsMatch(kept, @"\b(?:and|or)\b")) kept = $"({kept})";
                string over = r.Window ? BookParser.WindowsOver(call, kept).Replace($"where ({kept})", $"where {kept}") : AggregateOver(call, kept);
                over = Regex.Replace(Regex.Replace(over, @"\s+\)", ")"), @"\s{2,}", " ");
                return $"`{call}` reads rows of '{table}' other than its own, and the condition keeps some of them: say which it {(r.Window ? "goes along" : "goes over")}. "
                    + $"All of them, {all}; those the condition keeps, `{over}`; or name those, `subset NAME where {condition.Trim()}` under '{table}', and ask of NAME";
            }

        }
        return null;
    }

    // A window or an aggregate a formula of a row reads other rows by, as written: `Of`, what it reads of each row; `Call`,
    // the call itself, null of `runs(…)`, `runStart`, `runEnd` and `changed(…)`, which are read as formulas of `prev`.
    record struct RowReader(Expr Node, CallExpr? Call, Expr? Of, bool Window, bool OfTable, bool OwnWhere);

    // Not those inside an aggregate, which are of its rows.
    static IEnumerable<RowReader> RowReaders(Formula f, Expr? e)
    {
        if (e == null) yield break;
        if (Sugar(f, e) is { } sugar)
        {
            var tokens = Lexer.Tokenize(f.Slice(e));
            int depth = 0;
            bool where = false;
            foreach (var t in tokens)
            {
                if (t.Kind == Tok.Sym && t.Text is "(" or "[") depth++;
                else if (t.Kind == Tok.Sym && t.Text is ")" or "]") depth--;
                else if (depth == 1 && t.Kind == Tok.Name && t.Text == "where") where = true;
            }
            yield return new RowReader(e, null, sugar.Arg, true, false, where);
            yield break;
        }
        switch (e)
        {
            case CallExpr c when c.IsWindow || BookParser.IsWindowName(c.Name):
                yield return new RowReader(c, c, c.Arg, true, c.OfTable != null, c.Where != null);
                foreach (var r in RowReaders(f, c.Arg).Concat(c.Args.SelectMany(a => RowReaders(f, a)))) yield return r;
                break;
            case CallExpr { IsAggregate: true } c:
                yield return new RowReader(c, c, c.Arg, false, c.OfTable != null, !Conjuncts(c.Where).All(InTimeWord));
                break;
            case CallExpr c:
                foreach (var r in RowReaders(f, c.Arg).Concat(c.Args.SelectMany(a => RowReaders(f, a)))) yield return r;
                break;
            case UnaryExpr u:
                foreach (var r in RowReaders(f, u.Operand)) yield return r;
                break;
            case BinaryExpr b:
                foreach (var r in RowReaders(f, b.Left).Concat(RowReaders(f, b.Right))) yield return r;
                break;
            case MemberExpr m:
                foreach (var r in RowReaders(f, m.Of)) yield return r;
                break;
        }
    }

    // Of an expression that is `runs(…)`, `runStart(…)`, `runEnd(…)` or `changed(…)` as written: the `prev` or `next` it is
    // read as, whose argument is what it reads of each row.
    static CallExpr? Sugar(Formula f, Expr e)
    {
        if (e.End <= e.Start || !Regex.IsMatch(f.Slice(e), @"^(?:runs|runStart|runEnd|changed)\s*\(")) return null;
        var tokens = Lexer.Tokenize(f.Slice(e));
        int depth = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == Tok.Sym && tokens[i].Text is "(" or "[") depth++;
            else if (tokens[i].Kind == Tok.Sym && tokens[i].Text is ")" or "]" && --depth == 0) { if (i != tokens.Count - 1 && tokens[i + 1].Kind != Tok.End) return null; break; }
        }
        return First(e);
        static CallExpr? First(Expr? e) => e switch
        {
            CallExpr { Name: "prev" or "next", Arg: not null } c => c,
            CallExpr c => First(c.Arg) ?? c.Args.Select(First).FirstOrDefault(x => x != null),
            BinaryExpr b => First(b.Left) ?? First(b.Right),
            UnaryExpr u => First(u.Operand),
            _ => null,
        };
    }

    static IEnumerable<Expr> Conjuncts(Expr? e) => e switch
    {
        null => [],
        BinaryExpr { Op: "and", Grouped: false } b => Conjuncts(b.Left).Concat(Conjuncts(b.Right)),
        _ => [e],
    };

    static bool InTimeWord(Expr e) => ExprParser.OfTime(e);

    // The aggregate with the condition put in, before its `by`, `sort` or words of time, as it is written.
    static string AggregateOver(string call, string condition)
    {
        var tokens = Lexer.Tokenize(call);
        int depth = 0;
        foreach (var token in tokens)
        {
            if (token.Kind == Tok.Sym && token.Text is "(" or "[") depth++;
            else if (token.Kind == Tok.Sym && token.Text is ")" or "]" && --depth == 0
                || depth == 1 && token.Kind == Tok.Name && token.Text is "same" or "by" or "sort" or "after" or "before" or "during" or "around" or "at")
                return call[..token.Start].TrimEnd() + $" where {condition} " + call[token.Start..];
        }
        return call;
    }

    // The aggregate over the whole table, the table named: `last(logs.版 before …)`, `count(logs same 元)`. Null where what it
    // reads is no column by its name.
    static string? AggregateOfAll(string call, CallExpr c, string table)
    {
        int open = call.IndexOf('(');
        if (open < 0) return null;
        if (c.Arg == null) return call[..(open + 1)] + table + (call[(open + 1)..].TrimStart().StartsWith(')') ? "" : " ") + call[(open + 1)..].TrimStart();
        if (c.Arg is not PathExpr { Segs: [NameSeg { Name: var name }, ..] } || name == This) return null;
        int at = c.Arg.Start - c.Start;
        return at > open && at < call.Length ? call[..at] + table + "." + call[at..] : null;
    }

    // Rows in the order of their table (a pivot listed in an order of its own gives them otherwise).
    static IReadOnlyList<int> InOrder(List<int> rows)
    {
        for (int i = 1; i < rows.Count; i++) if (rows[i] < rows[i - 1]) return [.. rows.Order()];
        return rows;
    }

    // What a question's condition leaves unsaid in what `show` calculates of each row (DESIGN.md §11.359): null when
    // each formula says the rows it reads.
    string? Unsaid(TableData t, string? condition, IEnumerable<(Column Column, Formula Formula)> made) =>
        condition == null ? null : made.Select(m => Unsaid(m.Formula, t.Name, condition, n => FindTable(n) != null)).FirstOrDefault(s => s != null);

    // Whether what a question shows is of its rows together, not of each of them: nothing but what adds them up
    // (`count()`, `最初 = min(時刻)`, `median(next(時刻) - 時刻)`), which comes to the same on every row.
    bool Together(TableData t, List<Column>? only, List<(Column Column, Formula Formula)> made)
    {
        if (only == null || made.Count == 0 || made.Count != only.Count) return false;
        foreach (var (_, formula) in made)
        {
            bool adds = false;
            if (!OfAll(t, formula.Root, new Ctx(t, 0, null, formula, null), ref adds) || !adds) return false;
        }
        return true;
    }

    // Whether a formula reads nothing of the row of the table it is asked on. `adds`: and adds up the table's rows (an
    // aggregate without a table's name, and no `same`, which is of the row's own group).
    bool OfAll(TableData t, Expr e, Ctx on, ref bool adds)
    {
        switch (e)
        {
            case PathExpr p:
                if (p.Segs[0] is NameSeg first && (t.Find(first.Name) != null || first.Name == t.Name && p.Segs is [_, NameSeg, ..])) return false;
                foreach (var index in p.Segs.OfType<IndexSeg>())
                    foreach (var key in index.Keys) if (!OfAll(t, key, on, ref adds)) return false;
                return true;
            case UnaryExpr u: return OfAll(t, u.Operand, on, ref adds);
            case MemberExpr m: return OfAll(t, m.Of, on, ref adds);
            case BinaryExpr b: return OfAll(t, b.Left, on, ref adds) && OfAll(t, b.Right, on, ref adds);
            case CallExpr { IsWindow: true }: return false;
            case CallExpr { IsAggregate: true } c:
                if (c.By.Count > 0) return false;
                // (Of a table named: of its rows whatever row asks, unless it reads this table's row among them.)
                // (`first(TABLE where …)` is a row of that table; `first(版)` the first of the values of these rows.)
                // (`sum(金額 where 月 <= this.月)`: of the row that asks, be the rows gone over this table's or another's.)
                if (ReadsAsking(c)) return false;
                var named = AsksRow(c, on) ? c.Arg is PathExpr { Segs: [NameSeg of] } ? FindTable(of.Name) : null : CountedTable(c, on) ?? QualifiedTable(c, on);
                if (named == null) { adds |= !AsksRow(c, on); return true; }
                return ReferenceEquals(named, t) || !Names(c).Any(n => named.Find(n) == null && (t.Find(n) != null || n == t.Name));
            case CallExpr c:
                foreach (var arg in c.Args) if (!OfAll(t, arg, on, ref adds)) return false;
                return true;
            default: return true;
        }
    }

    // What a question shows of its rows together, each thing once, over those rows; null with what is wrong in `said`.
    Value[]? Once(RowSet rows, List<(Column Column, Formula Formula)> made, out string? said)
    {
        said = null;
        var values = new Value[made.Count];
        for (int i = 0; i < made.Count; i++)
        {
            values[i] = Worked(made[i].Formula, new Ctx(null, 0, null, made[i].Formula, null) { Group = rows });
            if (values[i] is ErrorValue wrong) { said = $"'{made[i].Column.Name}': error {wrong.Code}: {wrong.Message}"; return null; }
        }
        return values;
    }

    // That, set out: the names, and under them what each came to.
    void Together(StringBuilder sb, TableData t, List<(Column Column, Formula Formula)> made, Value[] once) =>
        TextReport.Plain(sb, [.. made.Select(m => m.Column.Name)], [.. once.Select(v => v is NumberValue or SpanValue)],
            [[.. once.Select((v, i) => TextReport.OneLine(Told(t, made[i].Formula.Text, v), TextReport.MostWidth(made[i].Formula)))]], 1);

    // A value a question answers with, as it is shown: without what the table masks.
    string Told(TableData t, string formula, Value v)
    {
        var (secrets, _) = MaskOf(t);
        return v is ErrorValue e ? "#" + e.Code : ReadsMasked(formula, v, t) ? Masked : secrets ? WithoutSecrets(Format(v), NameSaid(formula)) : Format(v);
    }

    // The columns `show` names of a table, in that order (`TABLE show A, B`, of a list of rows, about a moment, about the
    // marked rows: the same everywhere, DESIGN.md §11.112). What it says that is no column of the table, a formula
    // (`left(内容, 200)`, `n = len(内容)`), is a column of its own, put in `made` to be calculated for the rows asked for
    // alone once they are known (DESIGN.md §11.102). False with what is wrong in `said`.
    bool Showing(TableData t, string list, List<(Column Column, Formula Formula)> made, out List<Column> only, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? said)
    {
        said = null;
        only = [];
        var parts = TopLevelParts(list).Select(n => n.Trim()).ToList();
        foreach (var name in parts)
        {
            if (name.Length == 0) { said = ShowMissing(t.Name); return false; }
            // (`show *`, `show job, *`, `show logs.*`: the columns a pattern names, as the `show` under a table says them:
            // `*` alone, all the others, those the table does not show too (of a pair, the columns of the row that
            // begins). A column named by its own name keeps the place its name has. `jobs show *` was "cannot read '*'",
            // and the columns a table does not show were asked one by one. A `*` between two names is a product, as in
            // any formula. DESIGN.md §11.460.)
            if (Regex.IsMatch(name, @"^[\p{L}\p{Nd}_.*]+$") && (name[0] == '*' || name[^1] == '*'))
            {
                var like = new Regex("^" + string.Join(".*", name.Split('*').Select(Regex.Escape)) + "$");
                var named = parts.Select(t.Find).OfType<Column>().ToHashSet();
                var some = t.Sayable.Where(c => like.IsMatch(c.Name)).ToList();
                if (some.Count == 0) { said = $"no column of '{t.Name}' has a name like '{name}' (columns: {ColumnNames(t)})"; return false; }
                foreach (var c in some) if (!only.Contains(c) && !named.Contains(c)) only.Add(c);
                continue;
            }
            if (t.Find(name) is null && !Regex.IsMatch(name, @"^distinct\s", RegexOptions.IgnoreCase) && !Lexer.IsName(name))
            {
                // (A heading in quotes, `"糸の長さ L / m" = text(L, "0.00")`: any words, for a table a page quotes. A name
                // was all that could stand there, `長さ_m`, and the headings were put right in the Markdown by hand after.
                // Soro-Lab F0034.)
                var named = Regex.Match(name, @"^(?:(?<n>[\p{L}_][\p{L}\p{Nd}_]*)|""(?<n>[^""]+)"")\s*=(?!=)\s*(?<f>.+)$", RegexOptions.Singleline);
                Formula formula;
                try { formula = ExprParser.Parse(named.Success ? named.Groups["f"].Value : name); }
                catch (SyntaxException ex) { said = $"cannot read '{name}': {ex.Message}"; return false; }
                // (What only cuts a column, `left(firstLine(内容), 150)`, is headed by the column: a table of a page was
                // headed by the formula. Not where the column is shown beside it, or twice so. DESIGN.md §11.140.)
                string heading = named.Success ? named.Groups["n"].Value : name;
                if (!named.Success && CutOf(formula.Root) is { } cut && t.Find(cut) != null && only.All(c => c.Name != cut) && !TopLevelParts(list).Any(n => n.Trim() == cut)) heading = cut;
                var shown = new Column(heading, ColumnKind.Data) { Shows = formula };
                made.Add((shown, formula));
                only.Add(shown);
                continue;
            }
            // `at`: where each row is written (`Robot.log:75177`), as a list of rows has it and `.at` gives it of a row: a
            // column wherever columns are named, of a text that quotes rows too, where a report wants it most (it was
            // refused there as no column of the table. DESIGN.md §11.130). A column of that name is the column.
            if (name == "at" && t.Find(name) == null)
            {
                var place = new Column("at", ColumnKind.Data) { Shows = AtPlace };
                made.Add((place, AtPlace));
                only.Add(place);
                continue;
            }
            if (t.Find(name) is not { } column)
            {
                said = Regex.Match(name, @"^distinct\s+(.+)$", RegexOptions.IgnoreCase) is { Success: true } distinct
                    ? $"each value once, with how many rows have it: {t.Name} by {distinct.Groups[1].Value}"
                    : $"'{t.Name}' has no column '{name}' (columns: {ColumnNames(t)}){OfSources(t, name)}{MadeHaving(t, name)}";
                return false;
            }
            if (!only.Contains(column)) only.Add(column);
        }
        return true;
    }

    // The column a formula only cuts: `left(内容, 150)`, `firstLine(内容)`, `trim(left(firstLine(内容), 80))`.
    static string? CutOf(Expr e) => e switch
    {
        CallExpr { Name: "left" or "right" or "mid" or "firstLine" or "trim", Args: [var of, ..] } => of is PathExpr { Segs: [NameSeg name] } ? name.Name : CutOf(of),
        _ => null,
    };

    // What stands for the column `at` a question names: no formula says where a row is written; the place is asked of
    // the row (PlaceName), where the formulas of the others are worked out.
    static readonly Formula AtPlace = ExprParser.Parse("line()");

    // A column a table has not, which a table made of it has (`studio show count() by 例外`: 例外 is made in 全体, which
    // reads studio): said after the columns it has, so that it is asked there. DESIGN.md §11.126.
    string MadeHaving(TableData t, string name, string? asked = null)
    {
        bool Of(TableData other, int depth) => depth < 8 && (ReferenceEquals(other.Source, t) || other.Decl.SourceTable == t.Name
            || other.Decl.Parts.Any(p => !p.IsFile && p.Source == t.Name) || other.Source is { } under && !ReferenceEquals(under, other) && Of(under, depth + 1));
        var made = Tables.Where(o => !ReferenceEquals(o, t) && o.Find(name) != null && Of(o, 0)).ToList();
        var having = made.Select(o => $"'{o.Name}'").ToList();
        if (having.Count == 0) return "";
        // (A table of several sources that has a column of `source()`: its rows of this one are asked by it, `全体 where
        // 元 = "execution" and 重さ != "Info"`. r69: the list of tables did not say which reads this one, nor how.)
        if (made is [var one] && one.Decl.Parts.FirstOrDefault(p => !p.IsFile && p.Source == t.Name) is { } part
            && one.Decl.Cols.FirstOrDefault(c => c.Formula?.Root is CallExpr { Name: "source", IsAggregate: false }) is { } whose)
            return $"; '{name}' is a column of '{one.Name}', which has the rows of '{t.Name}': ask `{one.Name} where {whose.Name} = {Lexer.Literal(part.Alias)} and {(asked == null ? "…" : asked.Contains(" or ", StringComparison.Ordinal) ? $"({asked})" : asked)}`";
        return $"; '{name}' is a column of {string.Join(", ", having)}, made of '{t.Name}': ask of {(having.Count == 1 ? "it" : "one of them")}";
    }

    // An unknown name of a question's condition that a table made of this one has: said so, in place of the other tables
    // of that name (the evaluator's list knows only the tables made first). r69.
    string OfQuestion(TableData t, Formula where, ErrorValue e)
    {
        if (e.Code != "SR201") return $"error {e.Code}: {e.Message}";
        foreach (var n in Names(where.Root))
            if (t.Find(n) == null && MadeHaving(t, n, where.Text.Trim()) is { Length: > 0 } made)
            {
                int cut = e.Message.IndexOf($"; '{n}' is a column of ", StringComparison.Ordinal);
                return $"error {e.Code}: {(cut >= 0 ? e.Message[..cut] : e.Message)}{made}";
            }
        return $"error {e.Code}: {e.Message}";
    }

    // The formulas `show` says, calculated for the rows that will be shown alone (a log of a million lines asked `show
    // left(内容, 200)` shows 20 of them). False with what is wrong in `said`.
    // (Of the rows of the table, whatever rows are shown: a formula reads them as it does anywhere. DESIGN.md §11.359.)
    bool Made(TableData t, IReadOnlyList<int> rows, List<(Column Column, Formula Formula)> made, int showing, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? said)
    {
        said = null;
        foreach (var (shown, formula) in made)
        {
            var cells = new CellStore(t.RowCount);
            for (int i = 0; i < rows.Count && i < showing; i++)
                cells.Set(rows[i], ReferenceEquals(formula, AtPlace) ? Place(t, rows[i], lines: false)
                    : Worked(formula, RowCtx(t, rows[i], formula, null)));
            // (A formula that cannot be calculated for the first row, a name the table has not: said, as a column it has not is.)
            if (rows.Count > 0 && cells[rows[0]] is ErrorValue wrong) { said = $"'{shown.Name}': error {wrong.Code}: {wrong.Message}"; return false; }
            shown.Cells = cells;
            shown.Calc = t.Rows;
        }
        return true;
    }

    // What went wrong in the cells a question shows of its own formulas, each mistake once under the answer, with the first
    // row or group it is of: a cell says `#SR216` alone, and the book, which says why of its own columns, does not have the
    // question's (the same formula written in the book was refused with how to write it; asked, it was a column of
    // `#SR216`). DESIGN.md §11.126.
    static void Mistakes(StringBuilder sb, IEnumerable<(string Column, string Of, Value Value)> cells)
    {
        foreach (var said in cells.Where(c => c.Value is ErrorValue).GroupBy(c => (c.Column, ((ErrorValue)c.Value).Code, ((ErrorValue)c.Value).Message)))
            sb.AppendLine($"  #{said.Key.Code}, {said.Key.Column} of {said.First().Of}{(said.Count() > 1 ? $" and of {said.Count() - 1:#,0} more" : "")}: {said.Key.Message}");
    }

    // The same, of the rows of a table a question lists: of the columns it made (`show n = …`).
    void Mistakes(StringBuilder sb, TableData t, IEnumerable<int> rows, List<Column>? shown)
    {
        if (shown?.Where(c => c.Shows != null && c.Cells != null).ToList() is not { Count: > 0 } made) return;
        Mistakes(sb, rows.SelectMany(r => made.Select(c => (c.Name, "row " + Quote(LabelShown(t, r)), c.Cells![r] ?? (Value)EmptyValue.Instance))));
    }

    // A question of rows without its `sort …` and `top N`, and those.
    static (string Asked, string? Sort, int? Top) SortTop(string text)
    {
        text = text.Trim();
        int? top = null;
        if (Regex.Match(text, @"\s+top\s+([0-9]+)$") is { Success: true } topped) { top = int.TryParse(topped.Groups[1].Value, out var most) ? most : int.MaxValue; text = text[..topped.Index]; }
        string? sort = null;
        if (TopLevel(text, " sort ") is >= 0 and var at) { sort = text[(at + 6)..].Trim(); text = text[..at]; }
        return (text, sort, top);
    }

    // ---- what a text quotes of the book ----

    /// <summary>The most rows a text shows of a table it quotes: more would bury the text. (How many more there are is said.)</summary>
    public const int MaxQuotedRows = 20;

    /// <summary>What stands before the name of a chart a text quotes, in the line over its numbers: the preview knows the chart by it, and draws it there.</summary>
    public const string ChartCaption = "chart: ";

    /// <summary>
    /// A text of the book (Markdown) with what it quotes put in: `{{ sum(明細.金額) }}` is the value, as the book shows
    /// it; `{{ 明細 where 金額 > 100万円 }}` (or `{{ 明細 }}`) is those rows as a table, the columns the table shows
    /// (`{{ 明細 show 品目, 金額 where … }}`: those columns, in that order), at most <see cref="MaxQuotedRows"/> rows of them. What cannot be answered is said in its place. Not in code: between
    /// backticks, and in a block between lines of ~~~, the braces stay as they are written.
    /// </summary>
    public string Embed(string markdown) => Embedded(markdown).Text;

    /// <summary>
    /// <see cref="Embed"/> for a reader of the page away from the book (it is written out as Markdown): a claim that
    /// holds, `{{ check … }}`, is the sentence alone, with what it came to when it says `show`, not the ✓ that tells the
    /// writer the data bears it out. One that does not hold keeps its ✗. (A ✓ stood in the middle of the sentences of a
    /// report to be handed in, and was taken out by hand. Soro-Lab F0038.)
    /// </summary>
    public string EmbedForReaders(string markdown)
    {
        if (!markdown.Contains("{{", StringComparison.Ordinal)) return markdown;
        Embedded(markdown);         // (what is said of its quotes, among the findings, is of the page as the book shows it)
        return _forReaders.GetOrAdd(markdown, m => EmbedNow(m, marks: false).Item1);
    }

    /// <summary>
    /// <see cref="EmbedForReaders(string)"/> with a footnote to each quote that was answered: <paramref name="note"/> is
    /// given the question and gives the mark that stands after what it came to (`[^2]`), or null for none. A table quoted
    /// has it after the name of its first column. Not in code. (A page written out with its sources: DESIGN.md §11.230.)
    /// </summary>
    public string EmbedForReaders(string markdown, Func<string, string?> note)
    {
        if (!markdown.Contains("{{", StringComparison.Ordinal)) return markdown;
        Embedded(markdown);
        return EmbedNow(markdown, marks: false, note).Item1;
    }

    // What a quote came to with its footnote's mark: after a value; a table, in its line of names after the first; else
    // after the last line that says anything.
    static string Noted(string said, string mark)
    {
        if (!said.Contains('\n')) return said + mark;
        var lines = said.Split('\n');
        int table = Array.FindIndex(lines, l => l.StartsWith("| ", StringComparison.Ordinal));
        if (table >= 0 && lines[table].IndexOf(" |", 1, StringComparison.Ordinal) is > 0 and var cell)
            lines[table] = lines[table].Insert(cell, mark);
        else if (Array.FindLastIndex(lines, l => l.Trim().Length > 0) is >= 0 and var last)
            lines[last] = lines[last].TrimEnd() + mark;
        return string.Join('\n', lines);
    }

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _forReaders = new(StringComparer.Ordinal);

    /// <summary>
    /// <see cref="Embed"/>, and for each line of what it makes, the line of <paramref name="markdown"/> it comes from
    /// (from 0; -1 for a line no line of it wrote: the warning over a book calculated on part of its files). A table
    /// quoted is several lines of one, and empty lines are taken away. Lines is null when nothing is quoted: each line
    /// is its own. (So that a click on a text in the preview goes to the line it is written on.)
    /// </summary>
    public (string Text, int[]? Lines) Embedded(string markdown)
    {
        if (!markdown.Contains("{{", StringComparison.Ordinal)) return (markdown, null);
        // Worked out once for the book: a calculated book does not change (a changed one is another book, which takes
        // what each quote came to when neither it nor what it read changed: Quoted), and the preview is made again each
        // time a table is looked at otherwise. (`{{ count(全体.行 where …) }}` over a log of 1.4 million rows took 3.7
        // seconds each time ★ Marks was pressed, for the same answer.)
        return _embedded.GetOrAdd(markdown, EmbedNow);
    }

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string, int[]?)> _embedded = new(StringComparer.Ordinal);

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, int[][]> _spans = new(StringComparer.Ordinal);

    /// <summary>
    /// Where what <see cref="Embedded"/> makes of a text differs from the text as written, in the order written: each
    /// `[line, from, to, shownLine, shownFrom, shownEndLine, shownTo, quote]`, the letters `from` to `to` (not `to`
    /// itself) of a line of the text (from 0), and what stands for them in the text shown, from a place on a line of
    /// it to a place on the same line or a later one (rows quoted are several lines). `quote` is 1 of `{{ … }}` (with
    /// the blank beside it that is not written, when one is not; 2 where the rows its number is of can be told,
    /// <see cref="RowsOfQuote"/>; 3 where it came to a place, a line of a file the book reads, <see cref="FileAt"/>),
    /// 0 of `\{{`. Everything else of a line shown is the
    /// line written, letter for letter. Null of a text that quotes nothing. (So that what is selected in the text is
    /// found in the preview, and what is selected there in the text. DESIGN.md §11.474.)
    /// </summary>
    public int[][]? SpansOf(string markdown) => Embedded(markdown).Lines == null ? null : _spans.GetValueOrDefault(markdown);

    (string, int[]?) EmbedNow(string markdown) => EmbedNow(markdown, marks: true);

    (string, int[]?) EmbedNow(string markdown, bool marks, Func<string, string?>? note = null)
    {
        // Each line is made apart (`result`), and taken, line by line, with the line it is made of (`of`).
        var shown = new List<(string Line, int Of)>();
        var failed = new List<(int Line, string Code, Severity Severity, string Said)>();
        var result = new StringBuilder();
        int of = -1;
        int claims = 0, held = 0, less = 0, nothing = 0;
        // What a quote comes to; and what is to be said of it with its line: that it was not answered, or that it searched
        // a text that is cut (as a question says before its answer: a page said `0` of a search, and nothing more).
        string Put(string question, bool code, bool alone = false)
        {
            var answer = Quoted(question, code);
            // (What the text claims, counted: said with the checks of the book. §11.153.)
            if (Claims(question) && (answer.Unanswered == null || answer.Unanswered == NotSo))
            {
                claims++;
                if (answer.Unanswered == null) held++;
                // (Of those that hold, by the sign each got: `–`, `✓?`.)
                if (answer.Unanswered == null && answer.Text.EndsWith(NotTold, StringComparison.Ordinal)) nothing++;
                else if (answer.Unanswered == null && answer.Text.EndsWith(Doubted, StringComparison.Ordinal)) less++;
            }
            // (What a text claims and does not hold: said as that. DESIGN.md §11.146.)
            if (answer.Unanswered is { } why)
                failed.Add(why == NotSo ? (of, "SR264", Severity.Warning, $"a text claims what does not hold: {{{{ {question} }}}}{(answer.First is { } first ? $": {first}" : "")}")
                    : (of, "SR257", Severity.Warning, $"a text asks what is not answered: {{{{ {question} }}}}: {why}"));
            else if (answer.NoLog is { } none) failed.Add((of, "SR284", Severity.Warning, $"a text claims what {none}: {{{{ {question} }}}}"));
            else if (answer.Vacuous is { } vacuous) failed.Add((of, "SR275", Severity.Warning, $"a text claims what {vacuous}: {{{{ {question} }}}}"));
            else if (answer.Weak is { } weak) failed.Add((of, "SR282", Severity.Info, $"a text's claim may say less than its sentence: {weak}"));
            else if (CutIn(question) is { } cut) failed.Add((of, "SR258", Severity.Info, cut.TrimStart('(').TrimEnd(')')));
            // (For a reader: a claim that holds without its ✓, and the space before it with it.)
            string said = !marks && answer.Unanswered == null && Claims(question) && new[] { Doubted, "✓", NotTold }.FirstOrDefault(answer.Text.EndsWith) is { } sign
                ? answer.Text[..^sign.Length].TrimEnd() : answer.Text;
            // (Its footnote, for a reader: of what was answered, and of a claim that does not hold. Not of a claim that holds
            // on a line of its own, which is nothing.)
            if (note != null && !code && !(alone && said.Length == 0) && (answer.Unanswered == null || answer.Unanswered == NotSo) && note(question) is { } mark)
                said = Noted(said, mark);
            return said;
        }
        // Where the line made differs from the line written (`put`, by places in `result`): what a quote came to, and
        // `{{` written of `\{{`. Taken with the line, as places in the lines made (`spans`: see SpansOf).
        var put = new List<(int From, int To, int At, int End, int Quote)>();
        var spans = new List<int[]>();
        void Take()
        {
            if (of >= 0)
            {
                var made = result.ToString();
                foreach (var (from, to, at, end, quote) in put)
                {
                    int start = Math.Min(at, made.Length), stop = Math.Min(Math.Max(end, start), made.Length);
                    int line = made.AsSpan(0, start).Count('\n'), last = line + made.AsSpan(start, stop - start).Count('\n');
                    int Column(int place) => place == 0 ? 0 : place - (made.LastIndexOf('\n', place - 1) + 1);
                    spans.Add([of, from, to, shown.Count + line, Column(start), shown.Count + last, Column(stop), quote]);
                }
                foreach (var part in made.Split('\n')) shown.Add((part, of));
            }
            put.Clear();
            result.Clear();
        }
        bool block = false, quoted = false;
        // (The last count a line quotes that ends in a colon, and leads in what stands under it: CountedOfFewer.)
        string? lead = null;
        foreach (var line in markdown.Split('\n'))
        {
            Take();
            of++;
            // (A block of code in the text: between lines of ~~~, or of ``` in a text opened with four backticks.)
            if (line.TrimStart().StartsWith("~~~", StringComparison.Ordinal) || line.TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; result.Append(line); continue; }
            if (block) { result.Append(line); continue; }
            if (line.Trim() is { Length: > 0 } written)
            {
                var table = Regex.Match(written, @"^\{\{\s*([\p{L}_][\p{L}\p{Nd}_]*)\s*\}\}$");
                if (table.Success && lead != null && CountedOfFewer(lead, table.Groups[1].Value) is { } fewer) failed.Add((of, "SR327", Severity.Info, fewer));
                lead = !table.Success && written[^1] is ':' or '：' && Regex.Matches(written, @"\{\{(.*?)\}\}") is [.., var last] ? last.Groups[1].Value.Trim() : null;
            }
            for (int i = 0; i < line.Length;)
            {
                if (line[i] == '\\' && string.CompareOrdinal(line, i + 1, "{{", 0, 2) == 0) { put.Add((i, i + 3, result.Length, result.Length + 2, 0)); result.Append("{{"); i += 3; }
                else if (line[i] == '`')
                {
                    // A span of code: to the same number of backticks again. What it quotes is put in as code, as it is, not
                    // as Markdown (`` `{{ first(t).at }}` `` was left as written, without a word, and a session saw it only
                    // in the page).
                    int ticks = i;
                    while (ticks < line.Length && line[ticks] == '`') ticks++;
                    int close = line.IndexOf(new string('`', ticks - i), ticks, StringComparison.Ordinal);
                    int end = close < 0 ? line.Length : close + (ticks - i);
                    if (close < 0) { result.Append(line, i, end - i); i = end; continue; }
                    result.Append(line, i, ticks - i);
                    for (int j = ticks; j < close;)
                    {
                        if (line[j] == '\\' && string.CompareOrdinal(line, j + 1, "{{", 0, 2) == 0 && j + 3 <= close) { put.Add((j, j + 3, result.Length, result.Length + 2, 0)); result.Append("{{"); j += 3; }
                        else if (line[j] == '{' && j + 1 < close && line[j + 1] == '{' && line.IndexOf("}}", j + 2, close - j - 2, StringComparison.Ordinal) is >= 0 and var shut)
                        {
                            int before = result.Length;
                            result.Append(Put(line[(j + 2)..shut].Trim(), code: true));
                            put.Add((j, shut + 2, before, result.Length, 1));
                            quoted = true;
                            j = shut + 2;
                        }
                        else result.Append(line[j++]);
                    }
                    result.Append(line, close, end - close);
                    i = end;
                }
                else if (line[i] == '{' && i + 1 < line.Length && line[i + 1] == '{' && line.IndexOf("}}", i + 2, StringComparison.Ordinal) is >= 0 and var closing)
                {
                    var said = Put(line[(i + 2)..closing].Trim(), code: false, alone: line[..i].Trim().Length == 0 && line[(closing + 2)..].Trim().Length == 0);
                    string asked = line[(i + 2)..closing].Trim(), after = line[(closing + 2)..];
                    // (A table within a sentence, "版は上がっている（{{ 版別 }} の …）": the table stood in the middle of it, and
                    // the sentence went on under it, with nothing said. Text before it alone is no such: the table comes
                    // under that. Soro-Lab r101, DESIGN.md §11.393.)
                    if (said.Contains('\n') && Regex.Replace(after, @"\{\{.*?\}\}", "").Trim().Length > 0)
                    {
                        var its = Regex.Match(asked, @"^[\p{L}_][\p{L}\p{Nd}_]*") is { Success: true } first ? FindTable(first.Value) : null;
                        string value = its != null ? $"{{{{ count({its.Name}) }}}}, {{{{ last({its.Name}).{(ShownOf(its) is [var column, ..] ? column.Name : "COLUMN")} }}}}" : "{{ count(TABLE) }}, {{ last(TABLE).COLUMN }}";
                        failed.Add((of, "SR311", Severity.Warning, $"a table stands within a sentence, and cuts it in two: {{{{ {asked} }}}} is {(Charts.Any(c => c.Name == asked) ? "a chart" : "rows")}, on a line of its own; in the sentence, a value: {value}"));
                    }
                    // (The one blank between what is quoted and the letters beside it is not written where both are of a
                    // script written without blanks: `{{ 窓 }} 以内` is "2分以内", as `{{ 窓 }}以内` is. A quote is written
                    // with a blank on either side, which is right of a number, "45 ファイル", and of a name in other
                    // letters, and was written of a length said in kanji in 36 places of 156 books, "5分 以内に", whatever
                    // the guide said: what the page reads as turns on what the quote came to, which who writes it does
                    // not see. By the letters alone, whatever the words. Soro-Lab r105, r122, r127, DESIGN.md §11.432.)
                    // (`from`: where what the quote takes the place of begins: with the blank before it, when that is not written.)
                    bool joined = false;
                    int from = i;
                    if (said.Length > 0 && !said.Contains('\n'))
                    {
                        if (Sampled.Count == 0 && Unspaced(said[0]) && i >= 2 && line[i - 1] == ' ' && Unspaced(line[i - 2]) && result.Length > 0 && result[^1] == ' ') { result.Length--; from = i - 1; }
                        joined = Unspaced(said[^1]) && after.Length >= 2 && after[0] == ' ' && Unspaced(after[1]);
                    }
                    // (A claim written out as nothing, for a reader: one blank of the two around it.)
                    if ((said.Length == 0 || note != null && Regex.IsMatch(said, @"^\[\^\d+\]$")) && result.Length > 0 && result[^1] == ' ' && (closing + 2 >= line.Length || line[closing + 2] is ' ' or '.' or ',' or ';' or ':' or ')' or '。' or '、'))
                    {
                        result.Length--;
                        if (i > 0 && line[i - 1] == ' ') from = i - 1;
                    }
                    // (Rows on a line of their own that is set in, under an item of a list: the table stands at the margin, and
                    // what the line was set in by is no line before it. It came out as a line of blanks, which a preview
                    // drew as an empty row of a table. Soro-Lab r123.)
                    if (said.Contains('\n') && line[..i].Trim().Length == 0) { result.Clear(); put.Clear(); from = 0; }
                    // (A value of part of the files: marked where it stands, as the line above the text says.)
                    int here = result.Length;
                    result.Append(Sampled.Count > 0 && !said.Contains('\n') ? "≈" + said : said);
                    quoted = true;
                    i = closing + (joined ? 3 : 2);
                    // (3: a place, a line of a file the book reads, `db.csv:3`: pressed in the preview, the file opens there.
                    // 2: a number whose rows can be told, Workbook.RowsOfQuote: pressed, they open under it. A place that
                    // is a row's is 3: the one row it is of is that line.)
                    put.Add((from, i, here, result.Length, said.Contains('\n') ? 1 : Sampled.Count == 0 && PlaceShown().IsMatch(said) && FileAt(said) != null ? 3 : TellsRows(asked) ? 2 : 1));
                }
                else result.Append(line[i++]);
            }
        }
        Take();
        // (A table stands apart from what is around it: no more empty lines than that takes. None before the text, none after it.)
        var kept = new List<(string Line, int Of)>();
        // (`where`: of each line made, where it is among those kept; -1 of one that is not.)
        var where = new int[shown.Count];
        for (int n = 0; n < shown.Count; n++)
        {
            bool keep = shown[n].Line.Length > 0 || kept.Count > 0 && kept[^1].Line.Length > 0;
            where[n] = keep ? kept.Count : -1;
            if (keep) kept.Add(shown[n]);
        }
        if (kept.Count > 0 && kept[^1].Line.Length == 0)
        {
            kept.RemoveAt(kept.Count - 1);
            where[Array.LastIndexOf(where, kept.Count)] = -1;
        }
        // A book calculated on part of its files (to check it first, Sampled): what the text quotes is of those files
        // only, and says so above it, as the answer that shows it does (DESIGN.md §11.100).
        int above = 0;
        if (quoted && Sampled.Count > 0) { kept.InsertRange(0, [($"> ⚠ The numbers below are of part of the files only: {string.Join("; ", Sampled)}.", -1), ("", -1)]); above = 2; }
        if (marks && note == null)
        {
            // The places, among the lines kept: one that begins or ends on a line not kept (an empty one) is of the
            // lines kept between; one wholly on such lines is of nothing shown, and is not told.
            var told = new List<int[]>();
            foreach (var s in spans)
            {
                int first = s[3], last = s[5], start = s[4], stop = s[6];
                while (first <= last && where[first] < 0) { first++; start = 0; }
                while (last >= first && where[last] < 0) { last--; stop = last >= 0 ? shown[last].Line.Length : 0; }
                if (first <= last) told.Add([s[0], s[1], s[2], where[first] + above, start, where[last] + above, stop, s[7]]);
            }
            _spans[markdown] = [.. told];
        }
        if (marks && failed.Count > 0) _unanswered[markdown] = failed;
        if (marks && claims > 0) _claims[markdown] = (held, claims, less, nothing);
        return (string.Join("\n", kept.Select(s => s.Line)), [.. kept.Select(s => s.Of)]);
    }

    // What is to be said of the quotes of a text, by the line of the text each is written on (from 0): kept with the
    // text, for the findings to say it with its line of the book.
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, List<(int Line, string Code, Severity Severity, string Said)>> _unanswered = new(StringComparer.Ordinal);

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, (int Held, int All, int Less, int Nothing)> _claims = new(StringComparer.Ordinal);

    /// <summary>
    /// What the texts of the book claim, `{{ check … }}`: how many, and how many hold. Of the texts that were put
    /// together, as <see cref="QuoteFindings"/> is. (A page showed two ✓ and the answer ended `checks: 0 of 0 hold`.)
    /// `Less`, `Nothing`: of those that hold, the ones whose sign is `✓?` and `–`, as the checks of the book are told
    /// apart (they were counted among those that hold with nothing said; and a text written twice was counted once).
    /// </summary>
    public (int Held, int All, int Less, int Nothing) Claims()
    {
        var texts = Decl.Texts.Concat(Decl.Tables.SelectMany(t => t.Texts)).Concat(Decl.Views.SelectMany(v => v.Texts)).Concat(Decl.Charts.SelectMany(c => c.Texts)).Concat(Decl.Pages.SelectMany(p => p.Texts)).Select(t => t.Text);
        int held = 0, all = 0, less = 0, nothing = 0;
        // (A text that claims is put together to be counted, if nothing has asked for it yet: an answer that showed only
        // the lines of a page that changed counted no claim, and its line `claims of the texts` was gone. Soro-Lab F0038.)
        foreach (var text in texts)
        {
            if (!_claims.ContainsKey(text) && Regex.IsMatch(text, @"\{\{\s*check\s")) Embedded(text);
            if (_claims.TryGetValue(text, out var of)) { held += of.Held; all += of.All; less += of.Less; nothing += of.Nothing; }
        }
        return (held, all, less, nothing);
    }

    /// <summary>
    /// What the texts of the book ask in `{{ }}` that could not be answered (a column that is not there, a formula that
    /// fails), each a finding with its line: where it stands in the text it is a `⚠` among the lines of a page, and a
    /// book written with one said `Written` and found nothing (DESIGN.md §11.127). Of the texts that were put together
    /// (a report gives them, a preview shows them): what a text quotes is worked out when the text is asked for, not
    /// when the book is calculated.
    /// </summary>
    public IReadOnlyList<Diagnostic> QuoteFindings()
    {
        var found = new List<Diagnostic>();
        // (The quotes that search a text that is cut: said once for those that miss the same rows, with their lines. Said
        // of each, it was one long sentence many times over. DESIGN.md §11.130.)
        var searching = new List<(string Cut, int Line)>();
        void Of(IEnumerable<Syntax.TextDecl> texts, string? table)
        {
            foreach (var text in texts)
                if (_unanswered.TryGetValue(text.Text, out var failed))
                    foreach (var (line, code, severity, said) in failed)
                        if (code == "SR258") searching.Add((said, LineOf(text.At) + 1 + line));
                        else found.Add(new Diagnostic(code, severity, said, LineOf(text.At) + 1 + line, table));
        }
        Of(Decl.Texts, null);
        foreach (var t in Decl.Tables) Of(t.Texts, t.Name);
        foreach (var v in Decl.Views) Of(v.Texts, null);
        foreach (var c in Decl.Charts) Of(c.Texts, null);
        foreach (var p in Decl.Pages) Of(p.Texts, null);
        foreach (var same in searching.GroupBy(s => s.Cut))
        {
            var lines = same.Select(s => s.Line).Distinct().Order().ToList();
            found.Add(new Diagnostic("SR258", Severity.Info, $"{(lines.Count == 1 ? "A text quotes a search" : "Texts quote searches")} of a text that is cut, and what {(lines.Count == 1 ? "it comes" : "they come")} to may miss rows: {(lines.Count == 1 ? "line" : "lines")} {string.Join(", ", lines.Take(MostLinesSaid))}{(lines.Count > MostLinesSaid ? $" and {lines.Count - MostLinesSaid} more" : "")}. {same.Key}", lines[0]));
        }
        // (What follows from a line that could not be read is that line's to say, as of the book's own findings.)
        found.RemoveAll(FollowsUnread);
        return found;
    }

    // A time of day written to its second in a page, outside what it quotes (`10:56:00`, where `{{ 印.時刻 }}` would say
    // it): typed by hand, it does not follow the data, and each of three sessions left some so, for the trouble of the
    // quote (DESIGN.md §11.131). Said once for a page, with the lines. Not a day, nor a number of seconds: a heading says
    // those too. Not in code, between backticks or in a block.
    [GeneratedRegex(@"(?<![\d:.])\d{1,2}:\d{2}:\d{2}(?![\d:])")]
    private static partial Regex TimeTyped();

    // A day written out in a page by its figures, `2026-10-24` (one with a time of day after it is that time, above). "On
    // the same day (2026-10-24 and 2026-12-23)" went by beside the counts and the lengths that were said. By its figures
    // alone, whatever the language of the page; not one within a name (`Update_2026-10-24_022853.log`). Soro-Lab r114,
    // DESIGN.md §11.410.
    [GeneratedRegex(@"(?<![A-Za-z\p{Nd}_\-/.:])(?<day>\d{4}([-/])\d{1,2}\1\d{1,2})(?![\p{Nd}_\-/:]|\.\p{L}|[T ]\d{1,2}:\d{2}:\d{2})")]
    private static partial Regex DayWritten();

    static DateOnly? DayFrom(string written) =>
        DateOnly.TryParseExact(written.Replace('/', '-'), "yyyy-M-d", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day) ? day : null;

    // The number of a section of a page at the start of its line, `2. ` of a list or `## 2. ` of a heading; of a section
    // within one, `4.1. `, and in a heading without the full stop, `### 4.1 `. (That one was a number typed, SR268, and
    // the heading was written without its number. Soro-Lab r134, DESIGN.md §11.519.) In bold or in italics too, as a
    // heading is written by one who writes no `#`: `**4.1. …**`, `**4.1.** …`. With its full stop there: `**2.5 s**` at
    // the start of a line is a number. (`**4.1. …**` was a number typed, and was made a heading. Soro-Lab r145, §11.532.)
    [GeneratedRegex(@"^\s*(?:#+\s*)?(?:\*{1,3}|_{1,3})?(?<n>\d{1,2}(?:\.\d{1,2})*)[.)](?:\*{1,3}|_{1,3})?\s|^\s*#+\s*(?<n>\d{1,2}(?:\.\d{1,2})+)\s")]
    private static partial Regex SectionNumbered();

    // The number of a section within one at the start of its line with no full stop and no `#`, `4.1 …`, `**4.1 …**`:
    // so written, `2.5 s` is a number too. It is a section's where the page, above it, has the section it is within
    // (`4.`) and the one before it (`4.1`, of `4.2`): then it is one of the page's own, wherever the page says it.
    // (`4.1 …` and `4.2 …` under `## 4. …` were numbers typed, and were made a list without them; the third reading that
    // numbered its sections so. Soro-Lab r146, DESIGN.md §11.533.)
    [GeneratedRegex(@"^\s*(?:\*{1,3}|_{1,3})?(?<n>\d{1,2}(?:\.\d{1,2})+)(?:\*{1,3}|_{1,3})?\s")]
    private static partial Regex SectionWithinWritten();

    static string? SectionWithin(string line, HashSet<string> sections)
    {
        if (SectionWithinWritten().Match(line) is not { Success: true } m) return null;
        string n = m.Groups["n"].Value, of = n[..n.LastIndexOf('.')];
        int last = int.Parse(n[(of.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture);
        return sections.Contains(of) && (last == 1 || sections.Contains(FormattableString.Invariant($"{of}.{last - 1}"))) ? n : null;
    }

    // The number a text ends with, with its full stop: `… of 2.`.
    [GeneratedRegex(@"(?<![\p{Nd}.,:/_\-])(?<n>\d{1,2})\.$")]
    private static partial Regex EndsInNumber();

    // A run of letters of code and figures: a number, or a name, a path, a version, a code that has figures in it.
    [GeneratedRegex(@"[A-Za-z_\p{Nd}.,:/\\\-#+=@%]+")]
    private static partial Regex WrittenTogether();

    // A number alone, with a length of time's unit as a formula writes it or as a share: `30`, `1,234`, `-2.5`, `30s`, `93%`.
    [GeneratedRegex(@"^[-+]?(?<n>\p{Nd}[\p{Nd},]*(?:\.\p{Nd}+)?)(?:ms|s|min|h|d|%)?$")]
    private static partial Regex NumberWhole();

    // The numbers typed in a line of a page or in a label, outside what it quotes and what stands between backticks: typed,
    // a number does not follow the data. By the figures alone and never by the words beside them, so that a page is told
    // the same in every language. (They were told by the word after them, 回, 件, 秒, `times`, `rows`: a list of the words
    // of two languages, which grew with every trial and was silent in a third. DESIGN.md §11.411.)
    // Not said: 0 and 1, which a sentence uses as words (none, one of them, for each one); the number of a section of the
    // page as it is written there, `2.`, or several of them, `1〜3`; one written with a nought before it, `0412`, which
    // counts nothing. (Who asks leaves out the numbers a formula beside it is written with.)
    static IEnumerable<(int At, string Written, decimal N)> NumbersTyped(string plain, IReadOnlySet<string>? sections = null)
    {
        if (sections != null) plain = NumbersJoined().Replace(plain, m => Regex.Split(m.Value, @"\P{Nd}+").All(sections.Contains) ? new string(' ', m.Length) : m.Value);
        foreach (Match run in WrittenTogether().Matches(plain))
        {
            string said = run.Value.TrimEnd('.', ',', ':', '-', '/');
            // (`2.` of a section, and `4.1` of one within it, with or without the full stop: the two numbers say what it is.)
            if (sections != null && sections.Contains(said) && (run.Value == said + "." || said.Contains('.'))) continue;
            if (NumberWhole().Match(said) is { Success: true } m && NumberOf(m.Groups["n"].Value) is { } n && n is not (0 or 1) && !(m.Groups["n"].Value is ['0', >= '0' and <= '9', ..])) yield return (run.Index, said, n);
        }
    }

    // Numbers joined by a sign: `1〜3`, `2–4`, `2・4・5`, `1, 3`.
    [GeneratedRegex(@"(?<![\p{L}\p{Nd}.,:/\-])\p{Nd}{1,2}(?:\s?[〜～~–—・,、/\-]\s?\p{Nd}{1,2})+(?![\p{Nd}:/\-])")]
    private static partial Regex NumbersJoined();

    // (Figures of any script: `３０` is 30.)
    static decimal? NumberOf(string figures) =>
        decimal.TryParse(figures.Normalize(System.Text.NormalizationForm.FormKC).Replace(",", ""), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;

    // The numbers a formula is written with: the 30 of `within 30s`, the 3 of `within 3 rows`, the 0.5 of `<= 0.5`. Not
    // the parts of a day (`2026-10-24`), nor a code in hex. In whatever unit it is written, `1000円`, `5cm`, `3人月`
    // (only the units of time were taken for one: the label "合計は 1000 円" over `total = 1000円` was told that it
    // types 1000 of the data. DESIGN.md §11.508).
    [GeneratedRegex(@"(?<![\p{L}\p{Nd}_.])\d[\d,]*(?:\.\d+)?(?![\p{Nd}_]|[xX][0-9A-Fa-f])")]
    private static partial Regex NumberInFormula();

    static IEnumerable<decimal> NumbersOf(string formula) =>
        NumberInFormula().Matches(Regex.Replace(formula, @"\d{4}-\d{1,2}(?:-\d{1,2})?", " ")).Select(m => NumberOf(m.Value)).OfType<decimal>();

    // A number and nothing else between the braces of a page, `21`, `2.5`, `93%`, `30s`, `9.8 m/s²`: it asks the book nothing.
    [GeneratedRegex(@"^\s*[-+]?\d[\d,]*(?:\.\d+)?\s*[\p{L}%％²³/]*\s*$")]
    private static partial Regex NumberAlone();

    // A line that is an item of a list (`- `, `* `, `1. `), and how far in it stands.
    [GeneratedRegex(@"^(\s*)(?:[-*+]|\d+[.)])\s+\S")]
    private static partial Regex ListItem();

    // How many items the list right under a line has (of the line's own, not of a list within it); 0, none. A table quoted
    // between two items, or more said of one, further in, ends no list; and one that is numbered goes on for as long as its
    // numbers do, whatever stands between them (a page of findings: `1. **…**`, a paragraph, a table, `2. **…**`). "4 種類"
    // over such a list was a number typed, as its first table ended it at 3. Soro-Lab r120, DESIGN.md §11.418.
    static int ItemsUnder(string[] lines, int line)
    {
        int under = line + 1;
        while (under < lines.Length && lines[under].Trim().Length == 0) under++;
        if (under >= lines.Length || ListItem().IsMatch(lines[line]) || ListItem().Match(lines[under]) is not { Success: true } first) return 0;
        string indent = first.Groups[1].Value;
        int items = 0, number = 0;
        for (int k = under; k < lines.Length; k++)
        {
            if (lines[k].Trim().Length == 0)
            {
                int next = k + 1;
                while (next < lines.Length && !NextItem(lines[next]) && (lines[next].Trim().Length == 0 || QuoteAlone().IsMatch(lines[next]) || Depth(lines[next]) > indent.Length || number > 0 && !lines[next].TrimStart().StartsWith('#'))) next++;
                if (next == lines.Length || !NextItem(lines[next])) break;
                k = next;
            }
            if (ListItem().Match(lines[k]) is { Success: true } item && item.Groups[1].Value == indent) { items++; number = NumberAt(lines[k]); }
            else if (Depth(lines[k]) <= indent.Length) break;
        }
        return items;

        static int Depth(string of) => of.Length - of.TrimStart().Length;
        static int NumberAt(string of) => Regex.Match(of, @"^\s*(\d{1,3})[.)]\s") is { Success: true } m ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        // (Of a numbered list, the item of the next number: `1.` again, after a paragraph, begins another.)
        bool NextItem(string of) => ListItem().Match(of) is { Success: true } next && next.Groups[1].Value == indent && NumberAt(of) == (number > 0 ? number + 1 : 0);
    }

    // A line of a page that is what it quotes and no more, `{{ 回 show 開始, 終了 }}`: a table, a chart.
    [GeneratedRegex(@"^\s*(?:\{\{[^{}]*\}\}\s*)+$")]
    private static partial Regex QuoteAlone();

    // One sentence of a page: what it says, the line it begins on, where it stands (a paragraph goes on from line to line),
    // and what is quoted on lines of its own beside its paragraph.
    sealed record Sentence(string Said, int Line, List<(int Line, int From, int To)> Parts, bool Heading, string Beside);

    // The sentences of a text of a page, outside its blocks of code: of a heading, an item of a list, or a paragraph.
    // `namesASection`: whether a text ends with the number of a section, whose full stop ends no sentence.
    static List<Sentence> SentencesOf(string[] lines, Func<string, bool> namesASection)
    {
        static bool Fence(string line) => line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal);
        static bool Heading(string line) => line.TrimStart().StartsWith('#');
        var found = new List<Sentence>();
        for (int i = 0; i < lines.Length; i++)
        {
            if (Fence(lines[i])) { do i++; while (i < lines.Length && !Fence(lines[i])); continue; }
            if (lines[i].Trim().Length == 0) continue;
            int top = i, bottom = i;
            bool heading = Heading(lines[i]);
            while (!heading && bottom + 1 < lines.Length && lines[bottom + 1].Trim().Length > 0 && !Heading(lines[bottom + 1]) && !ListItem().IsMatch(lines[bottom + 1]) && !Fence(lines[bottom + 1])) bottom++;
            // (The tables under the paragraph and over it, or on lines of their own within it, are of each of its sentences.)
            var beside = new List<string>();
            for (int k = top; k <= bottom; k++) if (QuoteAlone().IsMatch(lines[k])) beside.Add(lines[k]);
            foreach (int step in new[] { -1, 1 })
                for (int k = step < 0 ? top - 1 : bottom + 1; k >= 0 && k < lines.Length && (lines[k].Trim().Length == 0 || QuoteAlone().IsMatch(lines[k])); k += step) beside.Add(lines[k]);
            var own = new List<(string Said, List<(int Line, int From, int To)> Parts)>();
            var now = new System.Text.StringBuilder();
            var parts = new List<(int Line, int From, int To)>();
            void Ends()
            {
                if (now.Length > 0) own.Add((now.ToString(), parts));
                now.Clear();
                parts = [];
            }
            for (int k = top; k <= bottom; k++)
            {
                // (Not cut within a quote or code, `!ERROR! (0x80070005) Failed …`, nor after the number of a section.)
                string masked = Regex.Replace(lines[k], @"\{\{.*?\}\}|`[^`]*`|「[^」]*」|『[^』]*』|""[^""]*""", m => new string('\u0001', m.Length));
                int from = 0;
                foreach (int to in Regex.Matches(masked, @"[。！？]|[.!?](?=\s|$)").Select(m => m.Index + 1).Append(lines[k].Length))
                {
                    bool ends = to > from && masked[to - 1] is '。' or '！' or '？' or '.' or '!' or '?';
                    if (ends && namesASection(masked[..to])) { if (to < lines[k].Length) continue; ends = false; }
                    if (lines[k][from..to].Trim() is { Length: > 0 } piece)
                    {
                        now.Append(now.Length > 0 ? " " : "").Append(piece);
                        parts.Add((k, from, to));
                    }
                    from = to;
                    if (ends) Ends();
                }
            }
            Ends();
            // (And a quote after the full stop of a sentence, `前後 30 秒。{{ … }}`: no sentence of its own.)
            beside.AddRange(own.Select(o => o.Said).Where(o => QuoteAlone().IsMatch(o)));
            string tables = string.Join("\n", beside);
            found.AddRange(own.Select(o => new Sentence(o.Said, o.Parts[0].Line, o.Parts, heading, tables)));
            i = bottom;
        }
        return found;
    }

    void SayTypedTimes()
    {
        if (Decl.Pages.Count == 0) return;
        // (What to quote in its place is said as this book would: a book of times by its marks and its times, one of none
        // by its values and cells. "{{ 後の印.時刻 - 前の印.時刻 }}" was said to a book of a pendulum's periods, which has
        // no time and no mark. Soro-Lab F0035.)
        bool timed = Tables.Any(t => TimeOf(t) != null);
        // (A row named by its key, "70 cm の 2 回目": the name of a row, not a number of the data that may change.)
        var rowNames = RowsNamedInUnits();
        bool NamesARow(string plain, int at) => rowNames.Any(name => string.CompareOrdinal(plain, at, name, 0, name.Length) == 0 && (at + name.Length == plain.Length || !char.IsAsciiLetterOrDigit(plain[at + name.Length])));
        foreach (var page in Decl.Pages)
        {
            var typed = new List<(TextDecl Text, int Line, string[] Written)>();
            // The numbers of the page's own sections. "The failures of 2. below" names one: its full stop ends no
            // sentence, and it is no number of the data. (Cut there, a sentence was told that its claim, after the number,
            // was not in it. Soro-Lab r114, DESIGN.md §11.410.)
            var sections = new HashSet<string>();
            foreach (var text in page.Texts)
            {
                bool code = false;
                foreach (var line in text.Text.Split('\n'))
                    if (line.TrimStart().StartsWith("```", StringComparison.Ordinal) || line.TrimStart().StartsWith("~~~", StringComparison.Ordinal)) code = !code;
                    else if (!code && SectionNumbered().Match(line) is { Success: true } numbered) sections.Add(numbered.Groups["n"].Value);
                    else if (!code && SectionWithin(line, sections) is { } within) sections.Add(within);
            }
            bool NamesASection(string upTo) => EndsInNumber().Match(upTo) is { Success: true } m && sections.Contains(m.Groups["n"].Value);
            // (How many numbered sections the page has, `1.` to `4.`, said before the first of them, "下の 4 種類": of the
            // page as it is written, as how many items a list under the line has. It was a number typed, and nothing of
            // the data says it. Soro-Lab r125, DESIGN.md §11.428.)
            int toCome = 0;
            while (sections.Contains((toCome + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))) toCome++;
            if (toCome < 2) toCome = -1;
            var counted = new List<(TextDecl Text, int Line, string[] Written)>();
            bool bracedSo = false;
            // The numbers and the days the formulas of a sentence are written with (`within 30s`, `>= 3`): the same number
            // typed beside them, "the rows 30 秒 about it", is what was asked and nothing taken from the data by eye.
            // (It was said of every page that told its reader the window it quotes. DESIGN.md §11.279.)
            // (And of a check the page says by its name, `{{ check 直後 }}`, those of its formula: written whole in the page
            // they are the page's. A window the check has changed is another length then, and the one typed is said.
            // Soro-Lab r100, DESIGN.md §11.390.)
            // (Of its own sentence, and of what stands on lines of its own beside its paragraph, the table it leads in: not
            // of the whole page, where the 2 of a `within 2min` let a "2 行ずつ" of another paragraph by. Soro-Lab r115,
            // DESIGN.md §11.412.)
            void Asked(string of, HashSet<decimal> asked, HashSet<DateOnly> days)
            {
                foreach (Match quote in Regex.Matches(of, @"\{\{(.*?)\}\}"))
                {
                    string quoted = quote.Groups[1].Value;
                    // (`{{ 30s }}`, `{{ "20 倍" }}`: typed itself, or a text, and no formula the page asks.)
                    if (NumberAlone().IsMatch(quoted) || Regex.IsMatch(quoted, @"^\s*""[^""]*""\s*$")) continue;
                    if (CheckSaidByName().Match(quoted) is { Success: true } byName)
                        quoted = string.Join("\n", AllChecks().Where(c => c.Check.Name == byName.Groups[1].Value).Select(c => c.Check.Formula.Text));
                    asked.UnionWith(NumbersOf(quoted));
                    foreach (Match written in Regex.Matches(quoted, @"\d{4}-\d{2}-\d{2}"))
                        if (DayFrom(written.Value) is { } day) days.Add(day);
                }
            }
            foreach (var text in page.Texts)
            {
                bool block = false;
                var lines = text.Text.Split('\n');
                var sentences = SentencesOf(lines, NamesASection);
                var known = new (HashSet<decimal> Numbers, HashSet<DateOnly> Days)?[sentences.Count];
                // (The sentence a place of a line is in, and what its formulas are written with.)
                (HashSet<decimal> Numbers, HashSet<DateOnly> Days) AskedAt(int line, int at)
                {
                    int s = sentences.FindIndex(one => one.Parts.Any(p => p.Line == line && at >= p.From && at < p.To));
                    if (s < 0) return ([], []);
                    if (known[s] is { } before) return before;
                    var (asked, days) = (new HashSet<decimal>(), new HashSet<DateOnly>());
                    Asked(sentences[s].Said + "\n" + sentences[s].Beside, asked, days);
                    known[s] = (asked, days);
                    return (asked, days);
                }
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].TrimStart().StartsWith("~~~", StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; continue; }
                    if (block) continue;
                    if (toCome > 0 && SectionNumbered().IsMatch(lines[i])) toCome = -1;
                    // (What is quoted, put as a sign that is no letter: `{{ n }} 回` is not a number before 回, nor part of one.)
                    // (Each as long as it was: where a number stands says which sentence it is of.)
                    int row = i;
                    string plain = Regex.Replace(Regex.Replace(lines[i], @"\{\{.*?\}\}", m => new string('\u0001', m.Length)), "`[^`]*`", m => new string('\u0001', m.Length));
                    string[] times = [.. TimeTyped().Matches(plain).Select(m => m.Value),
                        .. DayWritten().Matches(plain).Select(m => m.Groups["day"]).Where(d => DayFrom(d.Value) is { } day && !AskedAt(row, d.Index).Days.Contains(day)).Select(d => d.Value)];
                    if (times.Length > 0) typed.Add((text, i, times));
                    // (A number typed between the braces, `各 {{ 21 }} 個`: as typed as without them. It went by as a quote.
                    // Soro-Lab r101, DESIGN.md §11.393.)
                    string[] braced = [.. Regex.Matches(Regex.Replace(lines[i], "`[^`]*`", "\u0001"), @"(?<!\\)\{\{(.*?)\}\}").Where(m => NumberAlone().IsMatch(m.Groups[1].Value)).Select(m => m.Value)];
                    bracedSo |= braced.Length > 0;
                    // (Without the number of its own section, the tags of HTML, and the days, said above.)
                    string words = Regex.Replace(SectionNumbered().Replace(plain, m => new string(' ', m.Length)), @"<[^<>]*>", m => new string(' ', m.Length));
                    int under = ItemsUnder(lines, i);
                    string[] numbers = [.. NumbersTyped(words, sections).Where(n => n.N != under && n.N != toCome && !AskedAt(row, n.At).Numbers.Contains(n.N) && !NamesARow(words, n.At)).Select(n => n.Written)];
                    if (numbers.Length + braced.Length > 0) counted.Add((text, i, [.. numbers, .. braced]));
                    // (What one sentence quotes is held together, SR300.)
                    foreach (var sentence in sentences)
                        if (sentence.Line == i && !sentence.Heading && ExampleOutside(sentence.Said) is { } outside)
                            lock (_said) _said.Add((text.At, 1 + i, new Diagnostic("SR300", Severity.Info, $"The page '{page.Name}' (line {LineOf(text.At) + 1 + i}): {outside}", 0)));
                    // (Two times of one row held against, where `during` the row says it: SR280, BetweenEnds.)
                    if (lines[i].Contains(" and ", StringComparison.Ordinal))
                        foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                            foreach (var between in BetweenEnds(quote.Groups[1].Value))
                                lock (_said) _said.Add((text.At, 1 + i, new Diagnostic("SR280", Severity.Info, $"The page '{page.Name}' (line {LineOf(text.At) + 1 + i}): {between}", 0)));
                    // (A count over the count of the rows of a pair or a pivot: so many for each on the whole. SR292.)
                    if (lines[i].Contains('/'))
                        foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                            if (PerRowOnTheWhole(quote.Groups[1].Value) is { } onTheWhole)
                                lock (_said) _said.Add((text.At, 1 + i, new Diagnostic("SR292", Severity.Info, $"The page '{page.Name}' (line {LineOf(text.At) + 1 + i}): {onTheWhole}", 0)));
                }
            }
            string Lines<T>(List<T> of, Func<T, (TextDecl Text, int Line)> at) =>
                $"{(of.Count == 1 ? "line" : "lines")} {string.Join(", ", of.Take(MostLinesSaid).Select(t => LineOf(at(t).Text.At) + 1 + at(t).Line))}{(of.Count > MostLinesSaid ? $" and {of.Count - MostLinesSaid} more" : "")}";
            static string InBraces(bool so) => so ? " (A number alone between the braces, {{ 21 }}, asks the book nothing: it is typed as much as without them.)" : "";
            // (Of what happened within each time the book has as a pair, how often and how long: "BITS を 4 回続けて試し、各
            // 35 秒ほど" was written "何度か" when the count was said, the form for it not being. Soro-Lab r113, DESIGN.md §11.409.)
            string Within()
            {
                // (`pair`: the table of the name written; `its`: the pair it is, which says its ends. PairWritten.)
                if (Tables.Select(t => (pair: t, its: PairWritten(t))).FirstOrDefault(p => p.its is { Decl.PairGap: null, Source: not null }) is not ({ } pair, { } its))
                    return "how many times it happened, and how long it took, a pair: `pair episodes from TABLE` with `run began to ended gap 10min` (rows close in time as one) or `start began = CONDITION`, `end ended = CONDITION` under it, `col length = ended - began`, and {{ count(episodes) }}, {{ median(episodes.length) }}; ";
                return $"how long one of '{pair.Name}' takes, a column of it, `col length = {its.Decl.PairRun?.End ?? its.Decl.PairEnd?.Name} - {its.Decl.PairRun?.Start ?? its.Decl.PairStart?.Name}`, and {{{{ median({pair.Name}.length) }}}}; how many within one of them, `col attempts = count({CountedAlong(pair.Source!).Name} where … during this)`, and {{{{ max({pair.Name}.attempts) }}}}; ";
            }
            if (typed.Count > 0)
            {
                var written = typed.SelectMany(t => t.Written).ToList();
                bool days = written.Any(w => !w.Contains(':')), ofDay = written.Any(w => w.Contains(':'));
                var said = new Diagnostic("SR260", Severity.Info, $"{(written.Count == 1 ? days ? "A date is" : "A time of day is" : $"{written.Count} {(!days ? "times of day" : !ofDay ? "dates" : "dates and times of day")} are")} typed in the page '{page.Name}' ({Lines(typed, t => (t.Text, t.Line))}: {string.Join(", ", written.Take(4).Select(w => $"`{w}`"))}{(written.Count > 4 ? ", …" : "")}): typed, a time does not follow the data. Quote it: a mark for the row (`mark spot = first(TABLE where …)`) and {{{{ spot.time }}}}"
                    + (days ? "; its day, {{ spot.time.date }}; the one day all of some rows are of, {{ only(TABLE.time.date where …) }}" : "")
                    + (ofDay ? "; how long after another, {{ first(TABLE where … after spot).time - spot.time }}" : "")
                    + (days ? $". (A day that is none of the data, when a version came out: a text quoted, {{{{ \"{written.First(w => !w.Contains(':'))}\" }}}}, which stands as it is and is not said. Nor is a day that a formula of its own sentence, or of a table beside it, asks by.)" : ""), 0);
                lock (_said) _said.Add((typed[0].Text.At, 1 + typed[0].Line, said));
            }
            if (counted.Count > 0)
            {
                var written = counted.SelectMany(c => c.Written).ToList();
                // (What is asked for most stands first: the sentence is long, and what stood late in it was not read. "Four
                // tries in the one time it happened" was quoted by a count of the rows of the last file, right by chance,
                // with the pair there and its column said after six other things; "two in each run" by an average, with
                // `only(… by …)` said after four. Soro-Lab r121, DESIGN.md §11.419.)
                bool paired = timed && Tables.Any(t => PairWritten(t) is { Decl.PairGap: null, Source: not null });
                string how = "how many, {{ count(TABLE where …) }}; " + (paired ? Within() : "")
                    + "how many each of some groups has, where it is one number, {{ only(TABLE where … by COLUMN, count()) }}, or {{ only(PIVOT.COLUMN) }} of a pivot of them the book has (that each has so many, as a claim: {{ check all(TABLE where … by COLUMN, count() = 2) }}); "
                    + "of how many kinds, {{ countDistinct(TABLE.COLUMN where …) }}" + (timed ? " (days, `TABLE.time.date`)" : "") + "; how many files, read or not, {{ count(TABLE) }} of a table `from \"*.bin\"` with `each file` under it"
                    + "; a share, {{ text(count(A) / count(B), \"0%\") }}; "
                    + (timed ? "from one row to another, {{ later.time - earlier.time }} (a mark for each: `mark spot = first(TABLE where …)`, `first(TABLE where … after spot)`); " + (paired ? "" : Within())
                        : "a cell, {{ TABLE[KEY].COLUMN }}, with as many places as it is to have, {{ text(NAME, \"0.00\") }}; how many times one value is another, {{ text(a / b, \"0.0\") }}; ")
                    + "one the lines of the data write, {{ only(find(TABLE.COLUMN, \"retry in {:int} s\")) }} (of every line that says it, held to be the same), of one row {{ find(first(TABLE where …).COLUMN, \"(max {:int})\") }}";
                var said = new Diagnostic("SR268", Severity.Info, $"{(written.Count == 1 ? "A number is" : $"{written.Count} numbers are")} typed in the page '{page.Name}' ({Lines(counted, c => (c.Text, c.Line))}: {string.Join(", ", written.Take(6).Select(w => $"`{w}`"))}{(written.Count > 6 ? ", …" : "")}): typed, a number does not follow the data.{InBraces(bracedSo)} By what the number is: (1) read off the data: quote it, {how}; (2) what a condition holds rows to: a value of the book, `value limit = 2`, and {{{{ limit }}}}; (3) none of the data: a code or part of a name between backticks, `200`, `Windows 11`; any other a text quoted, {{{{ \"20 times\" }}}}, which stands as it is. (Not said: 0 and 1, the number of a section of the page as it is written there, `2.`, or of several, `1〜3`, how many items the list under the line has, how many numbered sections the page goes on to, and a number that a formula of its own sentence, or of a table beside it, is written with.)", 0);
                lock (_said) _said.Add((counted[0].Text.At, 1 + counted[0].Line, said));
            }
        }
    }

    // A check of a name alone (`check NAME FORMULA`, no label) whose name the book has already, a value, a table or a
    // column of the table it stands under: read so, `check 売上 合計 > 3` with an operator left out would be the claim
    // 合計 > 3 by the name of 売上, and hold with nothing said. Refused; a label says which is meant. DESIGN.md §11.390.
    void SayChecksNamed()
    {
        foreach (var (c, of) in AllChecks())
        {
            if (c is not { Label: null, Name: { } name }) continue;
            string? what = Decl.Values.FirstOrDefault(v => v.Name == name) is { } value ? value.OfMark ? "a mark" : "a value"
                : _tables.ContainsKey(name) ? "a table" : of != null && FindTable(of)?.Find(name) != null ? $"a column of '{of}'" : null;
            if (what != null)
                Error("SR111", $"`check {name} {c.Formula.Text}`: '{name}' is {what}, and a formula has an operator after it (`and`, `=`, `-`, …). As the name of the check, another name, or a label with it: check {name} \"LABEL\" {c.Formula.Text}", c.At, of);
        }
    }

    // `check NAME`, `check NAME show`, `check NAME show label` between the braces of a page.
    [GeneratedRegex(@"^\s*check\s+([\p{L}_][\p{L}\p{Nd}_]*)\s*(?:show\b.*)?$")]
    private static partial Regex CheckSaidByName();

    // A day as a label writes it by its figures: `2026-12-04`, `2026/12/04`, `12-04` (a month and a day of two figures each).
    [GeneratedRegex(@"(?<![\p{Nd}\-/.:])(?:\d{4}[-/]\d{1,2}[-/]\d{1,2}|(?:0[1-9]|1[0-2])-(?:0[1-9]|[12]\d|3[01]))(?![\p{Nd}\-/.:])")]
    private static partial Regex DayTyped();

    // What a check's label types of the data: a day, a time of day, a count, a length (`check 無言の停止 "12-04 の停止に
    // 終了の行はない" …`). The ✓ beside a label vouches for every word of it, and the check holds none of those to the
    // data: when the data grow and the claim is of other rows (the longest silence another one), the label says the old
    // day, ✓. A label is the claim's name, and stays as it is written (its `{{ }}` is not taken: §11.289 F); a fact of the
    // data is said in the sentence that quotes the claim. Not what the check's own formula writes, the bound it holds
    // the data to (`"30 秒以内"` over `<= 30s`, `"0 件"` over `= 0`). Soro-Lab r68, DESIGN.md §11.312. SR290.
    void SayTypedInLabels()
    {
        void Look(CheckDecl c)
        {
            if (c.Label is not { Length: > 0 } label) return;
            // (And the values it names, `within 窓` of `value 窓 = 1min`, and the columns of the tables it reads,
            // `all(稼働, 直前のStudio)`: a bound written there is the check's too, "1 分以内" its label. Soro-Lab r59.)
            var read = Names(c.Formula.Root).ToHashSet(StringComparer.Ordinal);
            var columns = Decl.Tables.Where(t => read.Contains(t.Name)).SelectMany(t => t.Cols).Where(col => read.Contains(col.Name) && col.Formula != null).Select(col => col.Formula!).ToList();
            foreach (var col in columns) read.UnionWith(Names(col.Root));
            string formula = string.Join("\n", Decl.Values.Where(v => read.Contains(v.Name)).Select(v => v.Formula.Text)
                .Concat(columns.Select(col => col.Text)).Prepend(c.Formula.Text));
            string plain = Regex.Replace(label, "`[^`]*`", "\u0001");
            var typed = new List<(int At, string Written)>();
            var moments = DayTyped().Matches(plain).Concat(TimeTyped().Matches(plain)).Where(m => !formula.Contains(m.Value, StringComparison.Ordinal)).Select(m => (m.Index, m.Value)).ToList();
            var held = NumbersOf(formula).ToHashSet();
            var amounts = NumbersTyped(plain).Where(n => !held.Contains(n.N)).Select(n => (n.At, n.Written)).ToList();
            typed.AddRange(amounts);
            typed.AddRange(moments);
            var said = typed.OrderBy(m => m.At).Select(m => m.Written).ToList();
            if (said.Count == 0) return;
            string name = c.Name is { } n ? $"check {n}" : "the check";
            string quote = c.Name is { } named ? $"{{{{ check {named} }}}}" : "{{ check … }}";
            var diagnostic = new Diagnostic("SR290", Severity.Info, $"The label of {name} types {string.Join(", ", said.Select(w => $"`{w}`"))}, of the data: the ✓ beside a label vouches for all of it, and the check does not hold that to the data (when the data grow, the label says what was so). Leave it out of the label, which names the claim, and say it in the sentence that quotes it, from the data: {string.Join("; ", new[] { moments.Count > 0 ? $"{{{{ spot.time.date }}}} … {quote}" : null, amounts.Count > 0 ? $"{{{{ count(TABLE where …) }}}}, {{{{ later.time - earlier.time }}}} … {quote}" : null }.OfType<string>())}. (Not said of what the check's own formula writes, the bound it holds the data to.)", 0);
            lock (_said) _said.Add((c.At, 0, diagnostic));
        }
        foreach (var c in Decl.Checks) Look(c);
        foreach (var d in Decl.Tables) foreach (var c in d.Checks) Look(c);
    }

    // The keys of rows that are a number in a unit, `70 cm`, of tables of a few rows: a page names a row so. Not of the
    // units of time, nor a share.
    HashSet<string> RowsNamedInUnits()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in Tables.Where(t => t.RowCount is > 0 and <= 1000))
            foreach (var key in t.Keys)
                for (int r = 0; r < t.RowCount; r++)
                    if (GetCell(t, r, key) is NumberValue { Percent: false } n && !n.Unit.IsNone && n.Unit.ToString() is { Length: > 0 } unit && unit is not ("ms" or "s" or "min" or "h" or "d"))
                        foreach (var u in new[] { unit, unit.Replace('²', '2').Replace('³', '3') })
                            foreach (var between in new[] { " ", "" })
                                names.Add($"{n.N.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture)}{between}{u}");
        return names;
    }

    // A time or a length of time as a text of the book says it, in a sentence and in a table it quotes alike: a time as
    // `times "…"` at the margin says, a length by its two largest parts. Null: as anywhere. (A sentence said `19s` and
    // `12-11 10:58:14`, and the table under it `0:00:18.867` and `2026-12-11 10:58:14.211`. DESIGN.md §11.133.)
    string? Saying(Value v) => v switch
    {
        DateTimeValue { T: var at } when Decl.Times is { } times => at.ToString(times, System.Globalization.CultureInfo.InvariantCulture),
        SpanValue { S: var span } when span != TimeSpan.Zero => SpanSaid(span, Decl.Spans),
        _ => null,
    };

    // What stands in a text for `{{ question }}`: a unit of the book, made when a text is shown (a text that was not
    // changed, of a book whose tables it quotes were not, is not worked out again: DESIGN.md §11.3). What it is made of
    // is the question, and how the tables and the values are shown (masked, with how many digits).
    // (`code`: between backticks. The value as it is, on one line, and a table is no value there.)
    Answer Quoted(string question, bool code = false)
    {
        lock (_units) { _asked = true; return Made(new LeafKey(code ? "quote as code" : "quote", question), new Green(question, AsShown, Decl.Times, Decl.Spans == null ? null : string.Join('\u001f', Decl.Spans)), () => QuotedNow(question, code)); }
    }

    // (Of a claim that does not hold, in place of why a quote was not answered.)
    const string NotSo = "\u0001not so";

    // What a quote comes to in its text; and, when it could not be answered, why (as it is said, not as Markdown writes it).
    // The rows a formula quoted in a page asks a table for by a condition written out: `count(T where C)`, `first(T
    // where C after 印)`, `min(T.時刻 where C)`, each as (T, C), C without the times it is asked about and as it is
    // written (its spaces apart). Not what asks by a name alone (`where 接続失敗`: named already), nor what reads the
    // row that asks. Of the rows of a pivot or a compare as of any table's: a `subset` is written under those too.
    // (They were left out, "no column of a condition is written under those", from before there were subsets: `count(日別
    // where 件数 > 1)` twice was not told, and of a table made from the pivot's rows it was. DESIGN.md §11.469.)
    // Of a question of rows a page quotes, `T where C`, `T show A, B where C`, the rows it
    // lists (a page counted the rows of a mark's condition and listed them by the condition written out again, and
    // nothing was said: Soro-Lab r60, DESIGN.md §11.294). None of what cannot be read.
    // (`under`: the table whose rows an aggregate that names none is of, `count(where C)` in a column of a table or
    // of a pivot of it; null where there is none, at the margin and in a page.)
    List<(string Table, string Where)> RowsAskedFor(string quoted, string? under = null)
    {
        var found = new List<(string, string)>();
        string text = Regex.Replace(Regex.Replace(quoted.Trim(), @"^check\s+", ""), @"\s+show(\s+(""[^""]*""|`(?:[^`]|``)*`))?\s*$", "");
        if (under == null && Question.AsRead(text).Rows is (var listed, _, { } keeps) && _tables.ContainsKey(listed))
        {
            if (ConditionWritten(keeps) is { } condition) found.Add((listed, condition));
            return found;
        }
        Formula f;
        try { f = ExprParser.Parse(text); }
        catch (SyntaxException) { return found; }
        void Walk(Expr? e)

        {
            switch (e)
            {
                case UnaryExpr u: Walk(u.Operand); break;
                case MemberExpr m: Walk(m.Of); break;
                case BinaryExpr b: Walk(b.Left); Walk(b.Right); break;
                case CallExpr c:
                    foreach (var a in c.Args) Walk(a);
                    Walk(c.Arg);
                    Walk(c.Where);
                    // (Not one that reads the row that asks: the same letters are other rows where another row asks.
                    // `this` within an aggregate inside the condition is the row looked at, and is no matter.)
                    static IEnumerable<Expr> Each(Expr e) => e is BinaryExpr { Op: "and" } both ? Each(both.Left).Concat(Each(both.Right)) : [e];
                    if (c is not { IsAggregate: true, Where: { } where }
                        || Each(where).Any(part => !ExprParser.OfTime(part) && SaysThis(part, 0))) break;
                    string? of = c.Arg is PathExpr { Segs: [NameSeg named, ..] } && _tables.ContainsKey(named.Name) ? named.Name : c.Arg is null or PathExpr { Segs: [NameSeg] } ? under : null;
                    if (of == null || !_tables.ContainsKey(of)) break;
                    // (As it is written, from where it begins to the bracket that closes it or the comma after it (`all(T
                    // where C, CONDITION)`), and no further than a time, `by` or `sort`: what is read of a condition is
                    // not always where it was written, `has all (…)` being two conditions of one place.)
                    if (ConditionWritten(ConditionIn(text, where.Start)) is { } said) found.Add((of, said));
                    break;
            }
        }
        Walk(f.Root);
        return found;
    }

    // Where the first word of time of a condition stands, with the blank before it; -1, none.
    static int InTimeAt(string said) => new[] { " after ", " before ", " during ", " around ", " at " }.Select(w => TopLevel(said + " ", w)).Where(at => at >= 0).DefaultIfEmpty(-1).Min();

    // A condition as it is written, to hold against another written elsewhere: without the times it is asked about
    // (and `by`, `sort`), its spaces made one. Null: a name alone (named already), nothing.
    string? ConditionWritten(string said)
    {
        int same = TopLevel(said + " ", " same ");
        if (same >= 0 && (InTimeAt(said) is not (>= 0 and var time) || same < time)) said = said[..same];
        foreach (var word in new[] { " by ", " sort ", " last " })
            if (TopLevel(said + " ", word) is >= 0 and var cut) said = said[..cut];
        // (A time that is the book's, a mark, a value, a day written out, is of the rows asked for: `在庫失敗 during 切断
        // to 再接続` four times in a book was not told, cut to `在庫失敗`, a column, Soro-Lab r63. One that reads the row
        // that asks, `after 時刻`, is other rows for each row: the condition is what stands before it.)
        int timed = InTimeAt(said);
        if (timed >= 0 && !Lexer.Texts().Replace(said[timed..], "").Split([' ', '(', ')', ',', '+', '-'], StringSplitOptions.RemoveEmptyEntries)
                .All(w => !char.IsLetter(w[0]) && w[0] != '_' || w is "after" or "before" or "during" or "around" or "at" or "to" or "next" or "within" or "rows" or "row"
                    || w.Split('.')[0] is var head && (_tables.ContainsKey(head) || Decl.Values.Any(v => v.Name == head))))
            said = said[..timed];
        said = Regex.Replace(said, @"\s+", " ").Trim();
        return said.Length == 0 || Regex.IsMatch(said, @"^(after|before|during|around|at)\b") || Regex.IsMatch(said, @"^(not\s+)?[\p{L}_][\p{L}\p{Nd}_]*$") ? null : said;
    }

    // The same rows asked for by the same condition written out again, anywhere in the book: in a page, in a mark, in a
    // check, in a column of a pivot of the table. One copy changed and the other not, and two numbers are of different
    // rows, each right; named once, they cannot. And a condition written out where the table has a column that is
    // that very condition: the column is its name. (A page wrote one out three times, Soro-Lab r55, DESIGN.md §11.281:
    // told then of a page alone. A mark and a pivot's column held one condition, a pivot's column wrote out what the
    // table had a column for, a page what a mark was found by, and nothing was said: r59, §11.291.) SR283.
    void SayConditionsAgain()
    {
        // (`Block`: the table whose lines it is among, of a column, a cell, a check of it; null at the margin and in a page.)
        var written = new Dictionary<(string Table, string Where), List<(Statement At, int Inner, TableDecl? Block)>>();
        void Add((string, string) rows, Statement at, int inner, TableDecl? block)
        {
            if (!written.TryGetValue(rows, out var places)) written[rows] = places = [];
            places.Add((at, inner, block));
        }
        void Look(Formula? f, Statement at, string? under, TableDecl? block)
        {
            if (f != null && f.Text.Contains("where", StringComparison.Ordinal)) foreach (var rows in RowsAskedFor(f.Text, under)) Add(rows, at, 0, block);
        }
        // The names a condition has already: a column of the table that is that condition, a mark or a table of the
        // rows it keeps.
        var columns = new Dictionary<(string Table, string Where), ColDecl>();
        var kept = new Dictionary<(string Table, string Where), TableDecl>();
        foreach (var v in Decl.Values) Look(v.Formula, v.At, null, null);
        foreach (var c in Decl.Checks) Look(c.Formula, c.At, null, null);
        foreach (var d in Decl.Tables)
        {
            // (What an aggregate that names no table is of: the table's own rows; in a pivot, its source's, where the
            // pivot keeps all of them.)
            string? own = d.IsPivot ? d.Where == null && d.Around == null ? d.SourceTable : null : d.Name;
            foreach (var c in d.Cols.Where(c => c.For == null && c.ByPart == null && c.Formula != null))
            {
                Look(c.Formula, c.At, own, d);
                columns.TryAdd((d.Name, Regex.Replace(c.Formula!.Text, @"\s+", " ").Trim()), c);
            }
            Look(d.Cell?.Formula, d.At, own, d);
            foreach (var c in d.Checks) Look(c.Formula, c.At, d.IsPivot ? null : own, d);
            foreach (var m in d.Marks) if (m.Condition is { } starred && !d.IsPivot && ConditionWritten(starred.Text) is { } condition) Add((d.Name, condition), m.At, 0, d);
            // (The rows of another table a condition keeps, as a table or a mark of them: `mark 切断 = robot where …`.)
            if (d is { Where: { } keeps, Around: null, SourceTable: { } from, IsPivot: false, IsPair: false, IsCompare: false, Joins.Count: 0 } && _tables.ContainsKey(from)
                && ConditionWritten(keeps.Text) is { } rows)
            {
                Add((from, rows), d.WhereAt ?? d.At, 0, null);
                kept.TryAdd((from, rows), d);
            }
            // (The rows a pivot is of: `pivot 稼働 from 全体` `where 元 = "robot" and 発信 = "…"` beside the same condition in
            // a mark and a check, and nothing was said of the pivot's line. Soro-Lab r68, DESIGN.md §11.312.)
            if (d is { IsPivot: true, Where: { } groups, Around: null, SourceTable: { } of } && _tables.ContainsKey(of)
                && ConditionWritten(groups.Text) is { } grouping)
                Add((of, grouping), d.WhereAt ?? d.At, 0, d);
        }
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
            {
                bool block = false;
                var lines = text.Text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].TrimStart().StartsWith("~~~", StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; continue; }
                    if (block || !lines[i].Contains(" where ", StringComparison.Ordinal)) continue;
                    foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                        foreach (var rows in RowsAskedFor(quote.Groups[1].Value)) Add(rows, text.At, 1 + i, null);
                }
            }
        SayPartsNamed(written.SelectMany(w => w.Value.Select(p => (w.Key.Table, w.Key.Where, p.At, p.Inner))));
        SayKindsUnnamed();
        // A copy written of the rows of a table made of another's (a pair, a table a condition keeps) and one of the
        // other's rows are one condition: the same columns, the same rows of the source. Told as one, of the table the
        // rows are of, where no column names it yet (one that does is said to each place by its name, below).
        // (`pivot サービス稼働 from 全体 where 元 = "robot" and 発信 = "…"` and `largest(沈黙 where 元 = "robot" and
        // 発信 = "…", 長さ)`, 沈黙 a pair of 全体: two copies, and nothing was said. Soro-Lab r68, DESIGN.md §11.312.)
        var alsoOf = new Dictionary<(string Table, string Where), SortedSet<string>>();
        foreach (var key in written.Keys.ToList())
        {
            (string Table, string Where)? into = null;
            if (columns.ContainsKey(key)) continue;
            // (Not through a table whose rows are groups, a pair of runs: its row is no row of its source, and has none of
            // its columns but what it is `by`. `count(回 where K = "a")`, the runs of a, beside `count(元 where K = "a")`,
            // its rows, were "written out 2 times", and "`回 where NAME`" of a subset under 元 is no name there. §11.468.)
            for (var made = _tables[key.Table]; made.Decl is { SourceTable: { } from, IsPivot: false, IsCompare: false, Joins.Count: 0 } && !RowsOf(made).Groups
                && !SaysOwn(made, key.Where) && _tables.TryGetValue(from, out var source) && !ReferenceEquals(source, made); made = source)
            {
                if (columns.ContainsKey((from, key.Where))) { into = null; break; }
                if (written.ContainsKey((from, key.Where))) into = (from, key.Where);
            }
            if (into is not { } to) continue;
            written[to].AddRange(written[key]);
            written.Remove(key);
            if (!alsoOf.TryGetValue(to, out var tables)) alsoOf[to] = tables = new(StringComparer.Ordinal);
            tables.Add(key.Table);
            if (alsoOf.Remove(key, out var before)) tables.UnionWith(before);
        }
        string Lines(IEnumerable<(Statement At, int Inner, TableDecl? Block)> of)
        {
            var at = of.Select(p => LineOf(p.At) + p.Inner).Distinct().Order().ToList();
            return $"{(at.Count == 1 ? "line" : "lines")} {string.Join(", ", at.Take(MostLinesSaid))}{(at.Count > MostLinesSaid ? $" and {at.Count - MostLinesSaid} more" : "")}";
        }
        int told = 0;
        foreach (var ((table, where), places) in written.OrderBy(w => w.Value.Min(p => LineOf(p.At) + p.Inner)))
        {
            Diagnostic said;
            (Statement At, int Inner, TableDecl? Block) first;
            // (A table made of the rows of another, a pair, a table kept by a condition, a mark of rows, has that one's
            // columns: a condition written of its rows that a column of the other is, is that column there as well.
            // `largest(沈黙 where 発信 = "…", 長さ)` beside `col サービス = 発信 = "…"` under the table the pair is of,
            // and nothing was said: Soro-Lab r61, DESIGN.md §11.295. A name of the other table's column is that column
            // here too: a made table is given no column of a name its source has, SR204.)
            var (column, whose) = (columns.GetValueOrDefault((table, where)), table);
            for (var made = _tables[table]; column == null && made.Decl is { SourceTable: { } from, IsPivot: false, IsCompare: false, Joins.Count: 0 } && !RowsOf(made).Groups
                && !SaysOwn(made, where) && _tables.TryGetValue(from, out var source) && !ReferenceEquals(source, made); made = source)
                if (columns.GetValueOrDefault((from, where)) is { } theirs && _tables[table].Find(theirs.Name) != null) (column, whose) = (theirs, from);
            if (column != null)
            {
                // (A column is that condition: each place that writes it out is told its name. The column's own line writes nothing again.)
                var again = places.Where(p => !ReferenceEquals(p.At, column.At)).ToList();
                if (again.Count == 0) continue;
                first = again.MinBy(p => LineOf(p.At) + p.Inner);
                said = new Diagnostic("SR283", Severity.Info, $"`{table} where {where}` is written out ({Lines(again)}), and "
                    + (whose == table ? $"'{table}' has" : $"'{whose}', whose rows those of '{table}' are, has")
                    + $" a column that is that very condition, '{column.Name}' ({WrittenAt(column.At)}): "
                    + $"say it by that name, `{table} where {column.Name}`"
                    // (A subset's rows by its name: all of them, and listed. §11.349.)
                    + (column.Subset && whose == table ? $", or the rows themselves, `count({column.Name})`, `first({column.Name})`, in a page `{{{{ {column.Name} show A, B }}}}`" : "")
                    + $"; in a pivot of '{table}', `count(where {column.Name})`", 0);
                // (Its fix: the condition, where it is written out, said by the name: `where status = "failed"` is
                // `where failed`, right of a table's rows and of a pivot's alike. On this line; and, written out on
                // more lines than one, on all of them. A line that writes it otherwise, by other blanks, is not found,
                // and then the fix of them all is not offered: QuickFixes.Locate.)
                int at = LineOf(first.At) + first.Inner;
                var lines = again.Select(p => LineOf(p.At) + p.Inner).Where(l => l > 0).Distinct().Order().ToList();
                var named = new Edit($"where {where}", $"where {column.Name}");
                var fixes = new List<Fix> { new($"Say it by its name: where {column.Name}", [named]) };
                if (lines.Count > 1) fixes.Add(new($"Say it by its name on all {lines.Count} lines: where {column.Name}", [.. lines.Select(l => named with { Below = l - at })]));
                said = said with { Fixes = fixes };
            }
            else
            {
                // (Not of copies that all stand among the lines of one table, two columns of a pivot over the same rows,
                // `count(where 版 = 対象)` and `median(時間 where 版 = 対象)`: those are read and changed together.)
                // (Nor of a condition that a cell is filled, or is not, `版 is not empty`: it holds no text and no number that
                // one copy could have otherwise, and a name for it says no more than it does. Unless a table is those rows,
                // whose name it has. Soro-Lab r103, DESIGN.md §11.395.)
                if (!kept.ContainsKey((table, where)) && Regex.IsMatch(where, @"^[\p{L}_][\p{L}\p{Nd}_.]* is (?:not )?empty$")) continue;
                if (places.Count < 2 || places[0].Block is { } one && places.All(p => ReferenceEquals(p.Block, one))) continue;
                // (Nor of lines of the book that stand one under another, `value p95 = percentile(… where C, 95%)` over
                // `value p50 = …`: the same. A page's lines are sentences, and two numbers of one are what this is said for.)
                if (places.All(p => p.Inner == 0 && p.Block == null) && places.Max(p => LineOf(p.At)) - places.Min(p => LineOf(p.At)) < places.Count) continue;
                // (Nor of a condition inside one written out again, `count(ジョブ at this.時刻 where 未完) = 0` within what
                // finds a mark's row and a page's count: the copies of the outer one are its copies, said once.)
                if (written.Any(outer => outer.Key.Where.Length > where.Length && outer.Key.Where.Contains(where, StringComparison.Ordinal)
                        && places.All(p => outer.Value.Any(o => ReferenceEquals(o.At, p.At) && o.Inner == p.Inner))) || told++ >= 6) continue;
                first = places.MinBy(p => LineOf(p.At) + p.Inner);
                // (With the `hide` line that keeps a column of true and false out of its lists: r69 added the column as told,
                // and then had to know to hide it.)
                string name = $"name the rows under '{table}', `subset NAME where {where}`, and say `{table} where NAME`, or the rows themselves, `count(NAME)`, `first(NAME)`"
                    + (alsoOf.GetValueOrDefault((table, where)) is { } made ? string.Concat(made.Select(m => $", `{m} where NAME` (its rows are of '{table}')")) : "")
                    + $"; in a pivot of '{table}', `where NAME` under it, `count(where NAME)`";
                said = new Diagnostic("SR283", Severity.Info, $"`{table} where {where}` is written out {places.Count} times ({Lines(places)}): a copy changed alone asks for other rows. "
                    + (kept.GetValueOrDefault((table, where)) is { } rows
                        ? $"'{rows.Name}' ({WrittenAt(rows.At)}) is those rows: where all of them are meant, say them by that name (`count({rows.Name})`, `all({rows.Name}, …)`, in a page `{{{{ {rows.Name} show A, B }}}}`); where a column of a pivot counts them, {name}"
                        : char.ToUpperInvariant(name[0]) + name[1..]), 0);
            }
            lock (_said) _said.Add((first.At, first.Inner, said));
        }
    }

    // A condition that is what a subset of the table says and more: `subset 残り where 重さ >= "Warn" and not (A or B)`
    // beside `subset 警告以上 where 重さ >= "Warn"`. The part is a copy of the subset's condition as a whole one is: were
    // the subset changed, what is left of it would be left of something else, and `count(残り) = 0` hold all the same.
    // Said once for each subset, wherever its condition is a part, with the lines. Soro-Lab r104, DESIGN.md §11.396. SR283.
    void SayPartsNamed(IEnumerable<(string Table, string Where, Statement At, int Inner)> written)
    {
        // (What stands between the `and`s at the top; one part where an `or` stands beside them.)
        static List<string> Parts(string condition)
        {
            condition = Regex.Replace(condition, @"\s+", " ").Trim();
            if (TopLevel(condition + " ", " or ") >= 0) return [condition];
            var parts = new List<string>();
            int from = 0;
            for (int at; (at = TopLevel(condition, " and ", from)) >= 0; from = at + " and ".Length) parts.Add(condition[from..at].Trim());
            parts.Add(condition[from..].Trim());
            return parts;
        }
        var places = written.ToLookup(w => w.Table);
        int told = 0;
        foreach (var d in Decl.Tables)
        {
            var subsets = d.Cols.Where(c => c.Subset && c.Formula != null).Select(c => (Column: c, Parts: Parts(c.Formula!.Text)))
                // (Not of one that is another's name: its rows are said by either.)
                .Where(s => s.Parts is not [var alone] || !Lexer.IsName(alone)).ToList();
            if (subsets.Count == 0) continue;
            var conditions = subsets.Select(s => (s.Column.At, Inner: 0, s.Parts)).Concat(places[d.Name].Select(p => (p.At, p.Inner, Parts: Parts(p.Where)))).ToList();
            // (Of a condition two of them are parts of, the one that says more of it. One that is a subset's, whole, is told
            // above, by that name.)
            foreach (var by in conditions.Where(c => !subsets.Any(s => !ReferenceEquals(s.Column.At, c.At) && s.Parts.Count == c.Parts.Count && s.Parts.All(c.Parts.Contains))).Select(c => (c.At, c.Inner, Of: subsets.Where(s => !ReferenceEquals(s.Column.At, c.At) && s.Parts.Count < c.Parts.Count && s.Parts.All(c.Parts.Contains)).OrderByDescending(s => s.Parts.Count).Select(s => s.Column).FirstOrDefault()))
                .Where(c => c.Of != null).GroupBy(c => c.Of!))
            {
                if (told++ >= 6) return;
                var lines = by.Select(c => LineOf(c.At) + c.Inner).Distinct().Order().ToList();
                var first = by.MinBy(c => LineOf(c.At) + c.Inner);
                string condition = Regex.Replace(by.Key.Formula!.Text, @"\s+", " ").Trim();
                var said = new Diagnostic("SR283", Severity.Info, $"`{condition}` is written out as a part of a condition ({(lines.Count == 1 ? "line" : "lines")} {string.Join(", ", lines.Take(MostLinesSaid))}{(lines.Count > MostLinesSaid ? $" and {lines.Count - MostLinesSaid} more" : "")}), "
                    + $"and '{by.Key.Name}' ({WrittenAt(by.Key.At)}) is a subset of '{d.Name}' by that very condition: say it by that name there, `{by.Key.Name} and …`; were one changed alone, the two would be of different rows", 0);
                lock (_said) _said.Add((first.At, first.Inner, said));
            }
        }
    }

    // An aggregate of a value, a mark, a check or a quote of a page that looks `after` (`before`) a row of a log, and
    // leaves out the rows of the condition written at that row's very time: said where it is written. SR289, DESIGN.md
    // §11.300 (Workbook.SameMoments).
    void SaySameMoments()
    {
        void Tell(Formula f, Statement at, int inner)
        {
            foreach (var note in SameMoments(f))
                lock (_said) _said.Add((at, inner, new Diagnostic("SR289", Severity.Info, note, 0)));
        }
        foreach (var v in Decl.Values) Tell(v.Formula, v.At, 0);
        foreach (var c in Decl.Checks) Tell(c.Formula, c.At, 0);
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
            {
                bool block = false;
                var lines = text.Text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].TrimStart().StartsWith("~~~", StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; continue; }
                    if (block || !lines[i].Contains("{{", StringComparison.Ordinal)) continue;
                    foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                    {
                        Formula f;
                        try { f = ExprParser.Parse(Regex.Replace(Regex.Replace(quote.Groups[1].Value.Trim(), @"^check\s+", ""), "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?$", "")); }
                        catch (SyntaxException) { continue; }
                        Tell(f, text.At, 1 + i);
                    }
                }
            }
    }

    // Whether a condition of a pair's rows names a column the pair calculates itself, of a name the row that begins has
    // too (`起動 where ドライバ is not empty`, the pair's `col ドライバ = first(… during this).ドライバ`): the letters are
    // the same as of the source's rows, the column is not, and it is no copy of them. (SR283 told it as one, and told
    // `起動 where ドライバ行`, the empty column of the row that began: Soro-Lab r77, DESIGN.md §11.328.)
    bool SaysOwn(TableData made, string where)
    {
        try { return Names(ExprParser.Parse(where).Root).Any(n => OwnOfPair(made, n)); }
        catch (SyntaxException) { return false; }
    }

    // The same row of a table by its keys, the keys a formula (`大量行の日[在庫失敗の最初.時刻.date, "inventory"]`), written
    // out again at the margin, in a check, in a page: as a condition written out again (SR283), a copy changed alone
    // reads another row. Named once (`mark 嵐 = 大量行の日[…]`), `嵐.件数`, `嵐.最初` cannot. Keys that are written values
    // alone (`予算["設計"]`) are the row's name already. Two copies on one line (`from … to …` of a sentence) are read
    // together, and not told. Soro-Lab r64, DESIGN.md §11.298. SR287.
    void SayRowsAgain()
    {
        var written = new Dictionary<string, List<(Statement At, int Inner, int Formula)>>(StringComparer.Ordinal);
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        int formulas = 0;
        void Walk(Expr? e, Formula f, Action<string> found)
        {
            switch (e)
            {
                // (A row an aggregate picks, `last(DL失敗 where 種類 = "Update")`, the same of every row that may read it (no
                // `this.`, no `by`): written twice, as `… = last(X).元 after last(X)`, a copy changed alone picks another
                // row and the mark is still ✓. Soro-Lab r93, DESIGN.md §11.356.)
                case CallExpr { IsAggregate: true, IsWindow: false, By.Count: 0, Arg: PathExpr { Segs: [NameSeg { Name: var of }] } } c
                        when c.Name is "first" or "last" or "largest" or "smallest" or "only" && _tables.ContainsKey(of) && !SaysThis(c)
                            // (`first(svc)`, `last(失敗)` alone are the row's name already, as keys that are written values are.)
                            && (c.Where != null || c.Args.Count > 0 || c.Sort != null):
                    found(Regex.Replace(f.Slice(c), @"\s+", " ").Trim());
                    foreach (var a in c.Args) Walk(a, f, found);
                    Walk(c.Where, f, found);
                    break;
                case PathExpr { Segs: [NameSeg { Name: var table }, IndexSeg { Keys: var keys }, ..] } when _tables.ContainsKey(table)
                        && keys.Any(k => k is not (NumberLit or TextLit or DateLit or DateTimeLit or MonthLit or BoolLit)):
                    found($"{table}[{string.Join(", ", keys.Select(k => Regex.Replace(f.Slice(k), @"\s+", " ").Trim()))}]");
                    foreach (var k in keys) Walk(k, f, found);
                    break;
                case PathExpr p: foreach (var seg in p.Segs) if (seg is IndexSeg ix) foreach (var k in ix.Keys) Walk(k, f, found); break;
                case UnaryExpr u: Walk(u.Operand, f, found); break;
                case MemberExpr m: Walk(m.Of, f, found); break;
                case BinaryExpr b: Walk(b.Left, f, found); Walk(b.Right, f, found); break;
                case CallExpr c: foreach (var a in c.Args) Walk(a, f, found); Walk(c.Arg, f, found); Walk(c.Where, f, found); break;
            }
        }
        void Add(string row, Statement at, int inner)
        {
            if (!written.TryGetValue(row, out var places)) written[row] = places = [];
            places.Add((at, inner, formulas));
        }
        foreach (var v in Decl.Values)
        {
            formulas++;
            // (A mark or a value that is that very row is its name: `mark 嵐 = 大量行の日[…]`, `mark 最初の失敗 = first(失敗)`.)
            if (v.Formula.Root is PathExpr { Segs: [NameSeg, IndexSeg] } or CallExpr { Name: "first" or "last" or "largest" or "smallest" or "only" })
            {
                bool whole = true;
                Walk(v.Formula.Root, v.Formula, row => { if (whole) named.TryAdd(row, v.Name); else Add(row, v.At, 0); whole = false; });
            }
            else Walk(v.Formula.Root, v.Formula, row => Add(row, v.At, 0));
        }
        foreach (var c in Decl.Checks) { formulas++; Walk(c.Formula.Root, c.Formula, row => Add(row, c.At, 0)); }
        foreach (var page in Decl.Pages)
            foreach (var text in page.Texts)
            {
                bool block = false;
                var lines = text.Text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    if (lines[i].TrimStart().StartsWith("~~~", StringComparison.Ordinal) || lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) { block = !block; continue; }
                    if (block) continue;
                    foreach (Match quote in Regex.Matches(lines[i], @"\{\{(.*?)\}\}"))
                    {
                        Formula f;
                        try { f = ExprParser.Parse(Regex.Replace(Regex.Replace(quote.Groups[1].Value.Trim(), @"^check\s+", ""), "\\s+show(\\s+(\"[^\"]*\"|`(?:[^`]|``)*`))?\\s*$", "")); }
                        catch (SyntaxException) { continue; }
                        formulas++;
                        Walk(f.Root, f, row => Add(row, text.At, 1 + i));
                    }
                }
            }
        int told = 0;
        foreach (var (row, places) in written.OrderBy(w => w.Value.Min(p => LineOf(p.At) + p.Inner)))
        {
            var at = places.Select(p => LineOf(p.At) + p.Inner).Distinct().Order().ToList();
            // (Once named, once more is a copy; twice in one formula is one too, whatever the lines.)
            bool inOne = places.GroupBy(p => p.Formula).Any(g => g.Count() > 1);
            int open = row.IndexOf('['), paren = row.IndexOf('(');
            bool keyed = open > 0 && (paren < 0 || open < paren);
            // (A row by its keys, twice on one line, is read together. A row picked is found anew by a condition each time:
            // two of them on a line are two conditions to change alike. Soro-Lab r111, DESIGN.md §11.405.)
            if (named.ContainsKey(row) ? places.Count < 1 : places.Count < 2 || keyed && places.Count < 3 && at.Count < 2 && !inOne) continue;
            if (told++ >= 6) continue;
            var first = places.MinBy(p => LineOf(p.At) + p.Inner);
            string where = $"{(at.Count == 1 ? "line" : "lines")} {string.Join(", ", at.Take(MostLinesSaid))}{(at.Count > MostLinesSaid ? $" and {at.Count - MostLinesSaid} more" : "")}";
            string table = keyed ? row[..row.IndexOf('[')] : row[(row.IndexOf('(') + 1)..].Split(' ', ')', ',')[0];
            string times = places.Count == 1 ? "once more" : $"{places.Count} times";
            var said = new Diagnostic("SR287", Severity.Info, $"`{row}` is written out {times} ({where}): a copy changed alone {(keyed ? "reads" : "picks")} another row. "
                + (named.TryGetValue(row, out var name) ? $"'{name}' is that row: say it by that name, `{name}.COLUMN`{(keyed ? "" : $", `after {name}`")}"
                    : $"Name the row once, `mark NAME = {row}` at the margin, and say `NAME.COLUMN`{(keyed ? "" : ", `after NAME`")} (the row of '{table}' is starred where it stands; `value NAME = …` names it and stars nothing)"), 0);
            lock (_said) _said.Add((first.At, first.Inner, said));
        }
    }

    // (`First`: of a claim that nothing is so,`count(TABLE where …) = 0`, which does not hold: where the first of the rows is.)
    // (`Vacuous`: of a claim that holds whatever the data are, why: Workbook.Vacuous.)
    // (`Weak`: of a claim that holds and may say less than its sentence, how: Workbook.AnyRowDoes.)
    /// <summary>The sign of a claim that holds of no rows because the files it is of are not there: neither ✓ nor ✗.</summary>
    internal const string NotTold = "–";
    /// <summary>The sign of a claim that holds and may say less than its sentence (SR282): it holds, and that is not all a ✓ would say.</summary>
    internal const string Doubted = "✓?";

    // What a claim came to, then its sign. (No space after a full-width mark that closes, `（残り 0 行）✓`: the mark holds
    // its own. Soro-Lab r110, DESIGN.md §11.404.)
    static string Signed(string said, string sign) => said.Length > 0 && "）」』】〕》〉］｝。、".Contains(said[^1]) ? said + sign : $"{said} {sign}";


    // A letter of a script that is written without blanks between its words: kana and kanji (not hangul, which has them).
    static bool Unspaced(char c) => c is (>= 'ぁ' and <= 'ヺ') or (>= 'ー' and <= 'ヿ') or (>= '一' and <= '鿿') or (>= '㐀' and <= '䶿') or '々';

    // (`NoLog`: of a claim that holds of tables whose files this folder has none of, which: Workbook.OfNoLog.)
    sealed record Answer(string Text, string? Unanswered, string? First = null, string? Vacuous = null, string? Weak = null, string? NoLog = null);

    Answer QuotedNow(string question, bool code)
    {
        string?[] unanswered = [null, null, null, null, null];
        return new Answer(QuotedText(question, code, unanswered), unanswered[0], unanswered[1], unanswered[2], unanswered[3], unanswered[4]);
    }

    // What went wrong in a quote of a page, as the page says it: what went wrong and how to write it, without the list
    // of the names there are to choose from (`(values: …; tables: …)`, `(columns: …)`), which the finding of the line,
    // SR257, gives.
    static readonly Regex NamesListed = new(@" \((?:values|columns|tables|names|marks|checks|pivots|charts):[^()]*\)", RegexOptions.CultureInvariant);
    internal static string Short(string why) => NamesListed.Replace(why, " (the finding of the line lists the names)");

    // A text as Markdown that shows it as it is: each sign that would mean something to Markdown after a `\`. (Not a `_`
    // between two letters or digits, `App_2026-12-09_1.log:4`, which marks nothing there: the names of files and columns
    // in an answer that is read as text were full of `\_`. Soro-Lab r103, DESIGN.md §11.395.)
    static string AsWritten(string text) => MeansToMarkdown().Replace(text, @"\$0");

    [GeneratedRegex(@"[\\`*\[\]<|]|(?<![\p{L}\p{Nd}])_|_(?![\p{L}\p{Nd}])")]
    private static partial Regex MeansToMarkdown();

    string QuotedText(string question, bool code, string?[] unanswered)
    {
        string written = question.Trim();
        var q = Question.Read(question);
        question = q.Text;
        string Plain(string text) => code ? text.Replace('\n', ' ').Replace("\r", "").Replace('`', '\'')
            : AsWritten(text.Replace('\n', ' ').Replace("\r", ""));
        // (What cannot be answered may be answered once the book names what it asks for: it is not taken again.)
        string Failed(string why)
        {
            why = Hidden(why);
            unanswered[0] = why;
            if (_making is { } making) making.Loose = true;
            // (In the sentence, what went wrong and no more: the whole of it, the names there are to choose from, is the
            // finding of the line, SR257. A list of every value and table inside a sentence of a page made it a paragraph
            // of hundreds of letters: Soro-Lab r77, DESIGN.md §11.328.)
            string said = Short(why);
            return code ? $"⚠ {{{{ {question.Replace('`', '\'')} }}}}: {Plain(said)}" : $"⚠ `{{{{ {question.Replace('`', '\'')} }}}}`: {Plain(said)}";
        }
        if (question.Length == 0) return Failed("nothing is asked: write a table, a table with its columns (`TABLE show A, B`) or with `where`, or an expression");
        // `{{ g ± gの誤差 }}`: a number with its uncertainty, each to the digits the uncertainty tells (DESIGN.md §11.202).
        // (Two `text(…, "0.000")` and the unit typed after them: the digits chosen by hand twice, and not again when the
        // uncertainty changed. Soro-Lab F0029.)
        if (TopLevel(written, "±") is > 0 and var pm && !Regex.IsMatch(written, @"^check\s"))
        {
            Formula valueSaid, errorSaid;
            try { (valueSaid, errorSaid) = (ExprParser.Parse(written[..pm]), ExprParser.Parse(written[(pm + 1)..])); }
            catch (SyntaxException ex) { return Failed(ex.Message); }
            var (measured, spread) = (Worked(valueSaid, new Ctx(null, 0, null, valueSaid, null)), Worked(errorSaid, new Ctx(null, 0, null, errorSaid, null)));
            if ((measured as ErrorValue ?? spread as ErrorValue) is { } bad) return Failed($"error {bad.Code}: {bad.Message}");
            var (both, notBoth) = PlusMinus(measured, spread);
            return both != null ? (code ? both : AsWritten(both)) : Failed(notBoth!);
        }
        // `{{ g in 外れ値も入れた場合 }}`: what it is in a scenario of the book, as a question asks with `in` (a page could
        // not say "without leaving it out, g is 9.87", and gave the number to no reader. Soro-Lab F0033). By the name of
        // a scenario; `長さ in m`, of a unit, is not one.
        if (InScenario(written) is var (quoted, scenario))
        {
            if (_making is { } other) other.Loose = true;
            var (book, wrong) = Variants.BookOf(this, scenario);
            return book == null ? Failed(wrong!) : book.QuotedText(quoted, code, unanswered);
        }
        // `{{ solve 配分 }}`: how a `solve` of the book stands with the values the book has, as a claim of the page: what
        // it makes large or small came to and a ✓ where its conditions all hold, a ✗ with the first that does not
        // where one does not (a finding then, SR264). Not that nothing better is to be found: the book does not solve
        // as it calculates, and says what stands written. (Every other thing with a name was quoted by it, a fit, a
        // chart, a check; of a solve the conditions were written again as checks, to be changed in two places.
        // Review of the grammar of 2026-12-27; DESIGN.md §11.496.)
        if (SolveNamed(written) is { } solved)
        {
            // (Which solves the book has, and what their lines say, is read off the book as it stands, as of a check by its name.)
            if (_making is { } standing) standing.Loose = true;
            if (Decl.Solves.FirstOrDefault(d => d.Name == solved) is not { } decl)
                return Failed($"the book has no solve named '{solved}'{Meant(solved, Decl.Solves.Select(d => d.Name))}");
            var state = Solver.State(this, decl);
            if (state.Wrong is { } unsolved) return Failed($"solve {solved}: {unsolved}");
            if (state.Conditions.Where(c => !c.Holds).ToList() is { Count: > 0 } unheld)
            {
                // (The two sides as they stand, with the sign that is so of them: `470万円 > 450万円` of `総費用 <= 450万円`.)
                string op = unheld[0].Condition.Op, against = op switch { "<=" => ">", ">=" => "<", _ => "!=" };
                int at = unheld[0].Says.IndexOf($" {op} ", StringComparison.Ordinal);
                string stands = at < 0 ? unheld[0].Says : $"{unheld[0].Says[..at]} {against} {unheld[0].Says[(at + op.Length + 2)..]}";
                unanswered[0] = NotSo;
                unanswered[1] = $"`{unheld[0].Condition.Text.Trim()}` is not so: {stands}{(unheld.Count > 1 ? $" (and {unheld.Count - 1} more of its {state.Conditions.Count} conditions)" : "")}";
                return $"✗ ({Plain(stands)})";
            }
            return state.Objective is { } came ? Signed(Plain(came.Trim()), "✓") : "✓";
        }
        // `{{ check EXPRESSION }}`, `{{ check NAME }}`: what a sentence claims, held against the data: ✓ where it
        // holds, ✗ where it does not (a finding then, SR264). The numbers of a page were quoted and its sentences were
        // not: "no line says it shut down" was asked once, and written. DESIGN.md §11.146.
        if (Regex.Match(written, @"^check\s+(.+)$", RegexOptions.Singleline) is { Success: true } claim)
        {
            string claimed = claim.Groups[1].Value.Trim();
            // (`show "件"`: what the number is of, between it and the sign, `0 件 ✓`. Written after the quote, `{{ … show }} 件`,
            // the sign stood between the number and its unit, `0 ✓ 件`. DESIGN.md §11.164.)
            // (`show` says what stands beside the sign, one of three: `show`, what its left came to, `0 ✓`; `show "件"`, that and
            // what it is of, `0 件 ✓`, DESIGN.md §11.164; `show label`, the label of a check by its name, "StandaloneUpdate の
            // どの回も… ✓", §11.343. A ✓ alone after a sentence, "…されている。✓。", read as nothing, and the label was
            // written again as the sentence. Written `label` after the name till r95 read `名前 label` as one name: the
            // three are one word now, `show`, as `sort` takes what it sorts by. Soro-Lab r95, DESIGN.md §11.358.)
            string? unit = null;
            bool labelIt = false;
            if (Regex.Match(claimed, "\\s+show\\s+\"([^\"]*)\"$") is { Success: true } withUnit) (unit, claimed) = (withUnit.Groups[1].Value, claimed[..withUnit.Index] + " show");
            else if (Regex.Match(claimed, @"\s+show\s+label$") is { Success: true } withLabel) (labelIt, claimed) = (true, claimed[..withLabel.Index]);
            else if (Regex.Match(claimed, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s+label$") is { Success: true } bare && Checks.Any(c => c.Decl.Name == bare.Groups[1].Value))
                return Failed($"what stands beside the sign is said by `show`: {{{{ check {bare.Groups[1].Value} show label }}}} (its label and its sign), {{{{ check {bare.Groups[1].Value} show }}}} (what its left came to and its sign)");
            bool showIt = Regex.IsMatch(claimed, @"\s+show$");
            if (showIt) claimed = claimed[..^4].TrimEnd();
            string? shownValue = null;
            bool holds;
            var tells = Telling.All;
            string fell = "";
            // (By its name, `{{ check omni無し }}` of `check omni無し "…" EXPRESSION`: §11.166. A name that is no check's
            // is an expression, as it was: a value that is true or false.)
            var byName = Lexer.IsName(claimed) ? Checks.Where(c => c.Decl.Name == claimed).ToList() : [];
            if (labelIt && byName.Count == 0)
                return Failed($"`show label` is of a check of the book by its name, `check NAME EXPRESSION` and {{{{ check NAME show label }}}}: '{claimed}' is no check's name{(Lexer.IsName(claimed) ? Meant(claimed, Checks.Select(c => c.Decl.Name)) : "")}");
            if (byName.Count > 0)
            {
                var named = byName;
                // (Which checks have the name, and how each came out, is read off the book as it stands, which no unit
                // read says: asked again in every version. It is no work: the checks are made already.)
                if (_making is { } claiming) claiming.Loose = true;
                holds = named.All(c => c.Passed);
                // (What the book says of how much it tells, where it holds: its sign here is the same.)
                if (holds) tells = named.Max(c => c.Tells);
                // (`show` of a check of the margin that compares: what its left came to, as of a claim written here. Of
                // any other there is nothing to show, and that is said, as of a claim written here.)
                if (showIt)
                {
                    if (named is not [{ Table: null, Decl.Formula: { } written1 }] || ShownOf(written1) is not { } left) return Failed(NothingToShow(claimed, true));
                    if (left is not ErrorValue) shownValue = Format(left).Trim();
                }
                if (holds && named is [var theOne]) unanswered[4] = OfNoLog(theOne.Decl.Formula, theOne.Table is { } itsTable ? FindTable(itsTable) : null);
                // (Beside the sentence, how many; where the first is, the finding: FailingOf.)
                if (!holds && named is [{ Table: null } alone] && FailingOf(alone.Decl.Formula) is var (notAll, briefly)) (fell, unanswered[1]) = ($" ({briefly})", notAll);
                else if (!holds && named is [{ Table: null } counted]) unanswered[1] = FirstOfCounted(counted.Decl.Formula);
            }
            else
            {
                Formula holding;
                // (A check of the book written whole in the page, `{{ check 失敗は一日 "…" EXPRESSION }}`: a name and a
                // label are of a line of the book, and the page says it by its name. Told "unexpected '…'" of the label,
                // one learned it only from the handbook. Soro-Lab r89, DESIGN.md §11.345.)
                if (Regex.Match(claimed, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s+(""[^""]*""|`[^`]*`)\s+(\S.*)$", RegexOptions.Singleline) is { Success: true } whole
                    && Lexer.IsName(whole.Groups[1].Value))
                {
                    // (Which checks the book has is read off the book as it stands, as of a check by its name.)
                    if (_making is { } told) told.Loose = true;
                    return Failed(Checks.Any(c => c.Decl.Name == whole.Groups[1].Value)
                        ? $"the book has the check '{whole.Groups[1].Value}' already, and the page says it by its name: {{{{ check {whole.Groups[1].Value} show label }}}} (its label and its sign) or {{{{ check {whole.Groups[1].Value} }}}} (its sign)"
                        : $"a check with a name and a label is a line of the book, at the margin: check {whole.Groups[1].Value} {whole.Groups[2].Value} {whole.Groups[3].Value.Trim()}; and the page says it by its name, {{{{ check {whole.Groups[1].Value} show label }}}} (its label and its sign) or {{{{ check {whole.Groups[1].Value} }}}} (its sign). What only this sentence claims needs no name: {{{{ check {whole.Groups[3].Value.Trim()} }}}}");
                }
                // (The same without a label, `{{ check 残り無し count(残り) = 0 }}`.)
                if (BookParser.NameAlone(claimed) is var (aName, itsFormula))
                    return Failed($"a check with a name is a line of the book, at the margin: check {aName} {itsFormula}; and the page says it by its name, {{{{ check {aName} }}}} (its sign). Without a name it is written here: {{{{ check {itsFormula} }}}}");
                try { holding = ExprParser.Parse(claimed); }
                catch (SyntaxException ex) { return Failed(ex.Message); }
                // (A name nothing is called by is said whatever rows come to read it, as of a check of the book: `any(NAME before
                // this within 3 rows)` of a row with none so near was false, and `not any(…)` of it a ✓. DESIGN.md §11.416.)
                var came = Worked(holding, new Ctx(null, 0, null, holding, null));
                if (came is ErrorValue wrong)
                {
                    // (The name of a check, a letter wrong: `{{ check Studio与起動 }}` of `check Studioと起動 "…" …` was
                    // told every value and table of the book, and no check.)
                    if (wrong.Code == "SR201" && Lexer.IsName(claimed) && Meant(claimed, Checks.Select(c => c.Decl.Name)) is { Length: > 0 } check)
                    {
                        if (_making is { } naming) naming.Loose = true;
                        return Failed($"the book has no check named '{claimed}'{check}");
                    }
                    return Failed($"error {wrong.Code}: {wrong.Message}");
                }
                // (`only(…)` is a claim already, quoted as it is: the one value, or no answer and a warning. "すべて同じ日
        // {{ check only(…) }}" was told only that a date is no claim. Soro-Lab r97, DESIGN.md §11.360.)
        if (came is not BoolValue && Regex.IsMatch(claimed, @"^\s*only\s*\(") && Balanced(claimed.Trim()) && claimed.Trim().EndsWith(')'))
            return Failed($"`{claimed}` is a claim as it is quoted, {{{{ {claimed.Trim()} }}}}: its one value, or no answer and the values it has (SR307). `check` is of what comes to true or false");
        if (came is not BoolValue { B: var so }) return Failed($"a claim comes to true or false, and `{claimed}` is {Kind(came)}: write what must hold, {{{{ check none(TABLE where …) }}}}, or the name of a check of the book, {{{{ check NAME }}}} (`check NAME EXPRESSION`)");
                // (`{{ check count(…) = 0 show }}`: what it came to, and whether that is so, `0 ✓`. The number and the claim
                // of it were written apart, the formula twice. DESIGN.md §11.160. Of a claim with nothing to show, two
                // comparisons with `and` between them, `not any(…)`, the `show` and its words were left out and nothing
                // said: Soro-Lab r149, DESIGN.md §11.536.)
                if (showIt)
                {
                    if (ShownOf(holding) is not { } beside1) return Failed(NothingToShow(claimed, false));
                    if (beside1 is not ErrorValue) shownValue = Format(beside1).Trim();
                }
                holds = so;
                // (What it came to, where it does not hold: `✗ (3)`. A ✗ alone said that a claim failed,
                // and not by how much. DESIGN.md §11.158.)
                // (Beside the sentence, what it came to as briefly as it is said, `✗ (5 rows)`, `✗ (3)`; the rest is the
                // finding's: which rows, and the first of them. "✗ (not so of 15 rows, the first at …)" in the middle of a
                // sentence left the sentence unread. Soro-Lab r99, DESIGN.md §11.363.)
                // (The finding says where the first of the rows is, which the page does not: a ✗ with "22" beside it was
                // read, and another question asked to see one of the 22. Soro-Lab r48.)
                if (!so && FailingOf(holding) is var (notAll, briefly)) (fell, unanswered[1]) = ($" ({briefly})", notAll);
                else if (!so)
                {
                    unanswered[1] = FirstOfCounted(holding);
                    if (holding.Root is BinaryExpr { Op: "=" or "!=" or "<" or ">" or "<=" or ">=" } compared
                        && Eval(compared.Left, new Ctx(null, 0, null, holding, null)) is var was and not ErrorValue)
                    {
                        fell = $" ({Format(was).Trim()})";
                        string isSo = $"{holding.Slice(compared.Left).Trim()} is {Format(was).Trim()}";
                        unanswered[1] = unanswered[1] is { } first ? $"{isSo}; {first}" : isSo;
                    }
                }
                else if ((unanswered[4] = OfNoLog(holding, null)) == null && (unanswered[2] = Vacuous(holding)) == null) unanswered[3] = PartlyOfNoLog(holding, null) ?? AnyRowDoes(holding, null) ?? AsManyNotTheSame(holding) ?? AsManyRowsApart(holding) ?? EveryOfNone(holding);
            }
            // (`show "15 本ずつ"`, the words beginning with a number typed: after the number shown, `3 15 本ずつ ✓`, two
            // numbers side by side, and nothing said of where the first came from. Soro-Lab r149, DESIGN.md §11.536.)
            if (shownValue != null && unit is { Length: > 0 } && !unit.Contains("{}", StringComparison.Ordinal) && char.IsDigit(unit.TrimStart().FirstOrDefault()) && unanswered.AsSpan() is var told1)
            {
                told1.Clear();
                return Failed($"`show \"{unit}\"` puts what the claim came to before its words, `{shownValue} {unit.TrimStart()}`: two numbers side by side. Where the number stands among the words is `{{}}`, `show \"{{}} …\"`; words that say no number of the claim go in the sentence, and a number of the data is quoted there, not typed");
            }
            if (!holds) unanswered[0] = NotSo;
            // (Of a log this folder has no file of: it holds of no rows, which is no ✓. A dash, and a finding that says so.)
            // (One that holds whatever the data are tells as little. One that may say less than its sentence holds, and
            // its sign says that this is in doubt, while the finding stands: beside a ✓ the finding was not read.)
            if (unanswered[4] != null || unanswered[2] != null) tells = Telling.Nothing;
            else if (unanswered[3] != null && tells == Telling.All) tells = Telling.Less;
            string held = tells == Telling.Nothing ? NotTold : tells == Telling.Less ? Doubted : "✓";
            if (labelIt)
            {
                var labels = byName.Select(c => c.Decl.Shown).Distinct().ToList();
                if (labels is not [{ Length: > 0 } label]) return Failed($"the checks named '{claimed}' have {labels.Count} labels: which one is said is not known");
                string labelSaid = code ? label : AsWritten(label);
                return Signed(labelSaid, holds ? held : "✗" + fell);
            }
            // (`show "失敗のまま {} 件"`: the number where `{}` stands, as `find` has it for what it reads. After it alone,
            // `0 件が失敗のまま ✓`, no sentence with the number within its words could be said. Soro-Lab r105, DESIGN.md §11.397.)
            string beside = unit is not { Length: > 0 } ? shownValue ?? ""
                : unit.Contains("{}", StringComparison.Ordinal) ? string.Join(shownValue, unit.Split("{}").Select(part => part.Length == 0 ? "" : Plain(part)))
                : $"{shownValue} {Plain(unit)}";
            return shownValue != null ? Signed(beside, holds ? held : "✗") : holds ? held : "✗" + fell;
        }
        // `{{ 日別の失敗 }}`, the name of a chart: the chart, where the text is shown (the preview draws it there); where it
        // is read, the numbers it draws, as a chart is read anywhere (no more of them than of a table quoted), under
        // a line that says it is a chart. A finding of when things happened stood in the page, and its picture on a
        // tab of its own: tables were quoted in a page, and a chart was "unknown name". DESIGN.md §11.162.
        if (Charts.FirstOrDefault(c => c.Name == written) is { } drawn)
        {
            // (The chart is a unit of its own: what quotes its numbers reads it.)
            Note(_drawn.GetValueOrDefault(written));
            if (code) return Failed($"a chart does not go between backticks: write {{{{ {written} }}}} outside them");
            var numbers = new StringBuilder("\n\n");
            numbers.Append($"**{ChartCaption}{Plain(drawn.Name)}** ({drawn.Kind}{(drawn.Unit.Length > 0 ? ", " + Plain(drawn.Unit) : "")})\n\n");
            numbers.Append("| ").Append(Plain(drawn.X)).Append(" | ").AppendJoin(" | ", drawn.Series.Select(s => Plain(s.Name))).Append(" |\n");
            numbers.Append("|---|").AppendJoin('|', drawn.Series.Select(_ => "---:")).Append("|\n");
            var (read, ofRest) = ChartLines(drawn, MaxQuotedRows, v => Format(new NumberValue(OfDouble(v), Unit.None)).Trim());
            foreach (var line in read) numbers.Append("| ").AppendJoin(" | ", line.Select(Plain)).Append(" |\n");
            if (ofRest != null) numbers.Append($"\n*… {Plain(ofRest)}*\n");
            return numbers.Append('\n').ToString();
        }
        // A question that groups, `{{ robot show 件数 = count() by 発信 having 件数 > 1000 }}`: its groups as a table, the
        // names first. (It was read as a list of rows, and its `by` as part of what `show` names. DESIGN.md §11.128.)
        var groups = new GroupsShown();
        if (Grouped(q, MaxQuotedRows, groups) is { } grouped)
        {
            if (groups.Rows is not { } grid) return Failed(grouped);
            if (code) return Failed($"groups are a table, which does not go between backticks: write {{{{ {question} }}}} outside them");
            var table = new StringBuilder("\n\n");
            table.Append("| ").AppendJoin(" | ", grid[0].Select(Plain)).Append(" |\n");
            table.Append('|').AppendJoin('|', groups.Right!.Select(r => r ? "---:" : "---")).Append("|\n");
            foreach (var row in grid.Skip(1)) table.Append("| ").AppendJoin(" | ", row.Select((cell, c) => Plain(TextReport.OneLine(cell, groups.Wide![c])))).Append(" |\n");
            if (grid.Count == 1) table.Append("\n*no groups*\n");
            if (groups.More > 0) table.Append($"\n*… {groups.More:N0} more groups*\n");
            return table.Append('\n').ToString();
        }
        // What adds up rows, alone: a table of one row. (DESIGN.md §11.124.)
        // (One thing alone, `{{ robot show median(next(時刻) - 時刻) where 接続失敗 }}`: the value, in the sentence it is
        // written in, as an expression's is. A table of one cell broke "about … apart" in two, and a column was added
        // to the book to say it as `median(robot.次の失敗まで)`. DESIGN.md §11.171.)
        string Once(TableData t, List<(Column Column, Formula Formula)> asked, Value[] values) => values is [var one]
            ? Plain(Told(t, asked[0].Formula.Text, one) is var alone && alone != Masked && Saying(one) is { } inWords ? inWords : alone.Trim())
            : new StringBuilder("\n\n").Append("| ").AppendJoin(" | ", asked.Select(m => Plain(m.Column.Name))).Append(" |\n")
                .Append('|').AppendJoin('|', values.Select(v => v is NumberValue or SpanValue ? "---:" : "---")).Append("|\n")
                .Append("| ").AppendJoin(" | ", values.Select((v, i) => Plain(TextReport.OneLine(Told(t, asked[i].Formula.Text, v) is var told && told != Masked && Saying(v) is { } said ? said : told, TextReport.MostWidth(asked[i].Formula))))).Append(" |\n\n").ToString();
        // Rows as a table of the page, so many of them. `marked`: those among them that are marked, a ★ before each
        // (where rows about them are shown too).
        void Rows(StringBuilder table, TableData t, IReadOnlyList<int> rows, int most, IReadOnlyList<Column> columns, HashSet<int>? marked)
        {
            foreach (var c in columns) Note(t, c);
            // Numbers stand at the right, as they do in the grid: told by the first cell of the column that holds something.
            bool Right(Column c) => rows.Take(most).Select(r => GetCell(t, r, c)).FirstOrDefault(v => v is not EmptyValue) is NumberValue;
            table.Append("| ").Append(marked != null ? " | " : "").AppendJoin(" | ", columns.Select(c => Plain(c.Name))).Append(" |\n");
            table.Append('|').Append(marked != null ? "---|" : "").AppendJoin('|', columns.Select(c => Right(c) ? "---:" : "---")).Append("|\n");
            foreach (int r in rows.Take(most))
                // (A cell of many lines as the grid shows it, its first line and how many more: a stack trace whole broke
                // the table of a page. DESIGN.md §11.110.)
                table.Append("| ").Append(marked == null ? "" : marked.Contains(r) ? "★ | " : " | ").AppendJoin(" | ", columns.Select(c => GetCell(t, r, c) is var v && v is ErrorValue e ? $"#{e.Code}" : TextReport.KeyShown(this, t, r, c) is { } none ? none : Plain(TextReport.OneLine(Shown(t, r, c) is var shown && shown != Masked && Saying(v) is { } said ? said : shown, TextReport.MostWidth(t, c))))).Append(" |\n");
            if (rows.Count > most) table.Append($"\n*… {rows.Count - most:N0} more rows of {rows.Count:N0}*\n");
        }
        // The rows about some moments, or about the marked rows: `{{ 全体 show 時刻, 内容 around 終わらないジョブ.開始 within
        // 30s }}`, `{{ robot marked within 3 rows }}`. Of a few moments, the rows of each under its time. (They were asked by
        // `soro_query` and typed into the page, or left out of it. DESIGN.md §11.137.)
        if (RowsAbout(q, out var aboutSaid) is { } about)
        {
            if (code && about.Once is not { Values.Length: 1 }) return Failed($"rows are a table, which does not go between backticks: write {{{{ {question} }}}} outside them");
            if (about.Once is var (askedOnce, valuesOnce)) return Once(about.Table, askedOnce, valuesOnce);
            if (about.Sections.Sum(s => s.Rows.Count) == 0) return $"\n\n*{Plain(about.Table.Name)}: no rows {Plain(about.Said)}*\n\n";
            var columns = about.Only ?? ShownOf(about.Table);
            int each = Math.Max(MinQuotedAMoment, MaxQuotedRows / about.Sections.Count);
            // (No ★ where every row shown is a marked one.)
            var marked = about.Marked != null && about.Sections.Any(s => s.Rows.Any(r => !about.Marked.Contains(r))) ? about.Marked : null;
            var table = new StringBuilder("\n\n");
            foreach (var (head, its) in about.Sections)
            {
                if (head != null) table.Append($"**{Plain(head)}**").Append(its.Count == 0 ? ": *no rows*\n\n" : "\n\n");
                if (its.Count == 0) continue;
                Rows(table, about.Table, its, each, columns, marked);
                table.Append('\n');
            }
            return table.ToString();
        }
        if (aboutSaid != null) return Failed(aboutSaid);
        if (RowsOf(q, MaxQuotedRows, out var said, out _, out _) is var (t, rows, only, once))
        {
            if (code && once is not (_, { Length: 1 })) return Failed($"rows are a table, which does not go between backticks: write {{{{ {question} }}}} outside them");
            if (once is var (asked, values)) return Once(t, asked, values);
            if (rows.Count == 0) return $"\n\n*{Plain(t.Name)}: no rows*\n\n";
            var table = new StringBuilder("\n\n");
            Rows(table, t, rows, MaxQuotedRows, only ?? ShownOf(t), null);
            return table.Append('\n').ToString();
        }
        if (said != null) return Failed(said);

        Formula formula;
        try { formula = ExprParser.Parse(question); }
        catch (SyntaxException ex) { return Failed(ex.Message); }
        var value = Worked(formula, new Ctx(null, 0, null, formula, null));
        if (value is ErrorValue error) return Failed($"error {error.Code}: {error.Message}");
        // (A length of time of less than a second, in a sentence: `41ms`, as it is written in a formula, not `0:00:00.041`.
        // In a table it stands among others, all written alike. DESIGN.md §11.130.)
        // (And a longer one by its two largest parts, the smaller rounded: `5min 24s`, `6d 14h`, for `0:05:24.075` and
        // `6d 13:56:10`; a time as the book says times are written, `times "MM-dd HH:mm:ss"`. A page of twenty quotes was
        // left with milliseconds in every sentence, or with numbers typed by hand instead. `text(…, "…")` says it exactly.)
        if (Saying(value) is { } saying && !ReadsMasked(question, value, null)) return Plain(saying);
        return Plain(Shown(value, question));
    }

    const int MinQuotedAMoment = 5;

    /// <summary>The rows a question asks about moments or about the marked rows, as a page quotes them: of a few moments, those of each under its time (<c>Head</c>).</summary>
    sealed record RowsAsked(TableData Table, List<Column>? Only, List<(string? Head, List<int> Rows)> Sections, HashSet<int>? Marked, (List<(Column Column, Formula Formula)> Asked, Value[] Values)? Once, string Said);

    // `ROWS around MOMENTS WINDOW`, `ROWS marked`, `ROWS marked WINDOW`, as `Around` and `Asked` read
    // them for an answer: the rows, for a table of a page. Null: no such question, or (`said`) what is wrong with it.
    RowsAsked? RowsAbout(Question q, out string? said)
    {
        said = null;
        List<(string? Head, List<int> Rows)> Apart(TableData t, List<int> rows, Column? time, List<DateTime> moments, (TimeSpan Before, TimeSpan After) window) =>
            time != null && moments.Count > 1 && Meeting(moments, window) is { Count: <= MostMomentsApart } met
                // (The time over each as the book says its times, `times "…"`: the sentences and the tables of the page
                // said theirs to the second, and these alone to the millisecond. Soro-Lab r58, DESIGN.md §11.290.)
                // (Moments whose windows meet under one head, their rows once: §11.337.)
                ? [.. met.Select(m => ((string?)(Said(m.First) + (m.Count > 1 ? $" to {Said(m.Last)} ({m.Count} moments)" : "")), rows.Where(r => GetCell(t, r, time) is DateTimeValue { T: var at } && at >= m.First - window.Before && at <= m.Last + window.After).ToList()))]
                : [(null, rows)];
        string Said(DateTime m) => Saying(new DateTimeValue(m)) ?? Format(new DateTimeValue(m));
        if (q.About is var (name, show, condition, momentsSaid, windowSaid) && FindTable(name) is { } t)
        {
            Note(t.Rows);
            RowsFound? found = null;
            List<int> about;
            (Column? Time, List<DateTime> Moments, (TimeSpan, TimeSpan) Window) by = (null, [], default);
            if (InRowsAbout(momentsSaid, windowSaid) is { } inRows)
            {
                if ((found = RowsFoundBy(t, inRows, out said)) == null) return null;
                about = found.Rows;
            }
            else if (About(t, momentsSaid, windowSaid, out said) is var (rows, time, moments, window)) (about, by) = (rows, (time, moments, window));
            else return null;
            if (condition != null) { if (Kept(t, condition, about, out said) is { } kept) about = kept; else return null; }
            var made = new List<(Column Column, Formula Formula)>();
            List<Column>? only = null;
            if (show != null)
            {
                if (!Showing(t, show, made, out var listed, out said)) return null;
                only = listed;
                if (Together(t, only, made))
                    return Once(new RowSet(t, InOrder(about)), made, out said) is { } once ? new RowsAsked(t, only, [], null, (made, once), "") : null;
                if ((said = Unsaid(t, condition, made)) != null) return null;
                if (!Made(t, about, made, about.Count, out said)) return null;
            }
            return new RowsAsked(t, only, Apart(t, about, by.Time, [.. by.Moments.Order()], by.Window), found?.From, null,
                $"{windowSaid.Trim()} of {(found != null ? found.Of == 1 ? "1 row" : $"{found.Of} rows" : by.Moments.Count == 1 ? Format(new DateTimeValue(by.Moments[0])) : $"{by.Moments.Count} moments")}");
        }
        if (q.Marked is var (markedOf, shown, narrow, windowAsked) && FindTable(markedOf) is { } marking)
        {
            Note(marking.Rows);
            if (!HasMarks(marking)) { said = NoMarks(marking, shown, narrow, windowAsked); return null; }
            List<int> about;
            (TimeSpan Before, TimeSpan After) window = default;
            Column? time = null;
            if (windowAsked != null && InRowsAbout(windowAsked) is { } inRows)
            {
                if (RowsMarked(marking, inRows, out said) is not { } found) return null;
                about = found.Rows;
                if (narrow != null) { if (Kept(marking, narrow, about, out said) is { } kept) about = kept; else return null; }
            }
            else if (windowAsked != null)
            {
                if (Window(windowAsked) is not { } windowSaid2) { said = MarkedHow(marking.Name, windowAsked); return null; }
                window = windowSaid2;
                if ((time = TimeOf(marking)) == null) { said = $"'{marking.Name}' has no column of times to look about the marked rows by: `{marking.Name} marked within 5 rows` shows so many rows before and after each"; return null; }
                AllCellsOf(marking, time);
                Note(marking, time);
                about = Within(marking, time, [.. MarkedRows(marking).Select(r => GetCell(marking, r, time)).OfType<DateTimeValue>().Select(v => v.T)], window);
                if (narrow != null) { if (Kept(marking, narrow, about, out said) is { } kept) about = kept; else return null; }
            }
            else if (narrow != null)
            {
                if (Kept(marking, narrow, Enumerable.Range(0, marking.RowCount), out said) is not { } kept) return null;
                about = About(marking, kept, 0);
            }
            else about = About(marking, [.. Enumerable.Range(0, marking.RowCount)], 0);
            var made = new List<(Column Column, Formula Formula)>();
            List<Column>? columns = null;
            if (shown != null)
            {
                if (!Showing(marking, shown, made, out var listed, out said)) return null;
                if (Together(marking, listed, made))
                    return Once(new RowSet(marking, InOrder(about)), made, out said) is { } once ? new RowsAsked(marking, listed, [], null, (made, once), "") : null;
                if ((said = Unsaid(marking, narrow, made)) != null) return null;
                if (!Made(marking, about, made, about.Count, out said)) return null;
                columns = listed;
            }
            var moments = time == null ? [] : MarkedRows(marking).Select(r => GetCell(marking, r, time)).OfType<DateTimeValue>().Select(v => v.T).Distinct().Order().ToList();
            return new RowsAsked(marking, columns, Apart(marking, about, time, moments, window), [.. MarkedRows(marking)], null, "marked");
        }
        return null;
    }

    // ---- a question that groups: `TABLE show count(), max(ms) where … by COLUMN, COLUMN top 5` ----

    /// <summary>What a question that groups came to, as a table: the names, then a row for each group shown; which columns stand at the right; how wide each may be; how many groups more there are.</summary>
    internal sealed class GroupsShown
    {
        public List<string[]>? Rows;
        public bool[]? Right;
        public int[]? Wide;
        public int More;
    }

    // A place as a question says it where a moment is asked, in quotes as a formula says it, `"Robot0.log:37245"`: a file and
    // its line, as the column `at` and an overview give it. Null: none (a time of day, `10:56:00`, is none: no letter
    // before its last colon). It was taken bare as well: a place two ways, and bare in a question but not in a formula
    // beside it in the same page. DESIGN.md §11.321.
    static string? PlaceAsked(string part)
    {
        part = part.Trim();
        if (!(part.Length > 2 && part[0] == '"' && part.IndexOf('"', 1) == part.Length - 1)) return null;
        string said = part[1..^1];
        if (!Regex.IsMatch(said, @"^[^:\s][^""]*:\d+$")) return null;
        return said[..said.LastIndexOf(':')].Any(char.IsLetter) && !TryDateTime(said, out _) ? said : null;
    }

    /// <summary>Whether the place <paramref name="at"/> of a question is said under a `not`: in the brackets after one
    /// (`not (A has any (…))`), or after one before the next `and`/`or` of its brackets (`not A has any (…)`).</summary>
    static bool UnderNot(string text, int at)
    {
        var outside = new Stack<(bool Under, bool Pending)>();   // of each open bracket, what stood outside it
        bool under = false, pending = false;   // under: this bracket is under a `not`; pending: a `not` said, until its `and`/`or`
        foreach (Match m in Regex.Matches(text[..at], @"""(?:[^""]|"""")*""|`(?:[^`]|``)*`|[\p{L}_][\p{L}\p{Nd}_]*|[()]"))
        {
            switch (m.Value)
            {
                case "(": outside.Push((under, pending)); (under, pending) = (under ^ pending, false); break;
                case ")": if (outside.Count > 0) (under, pending) = outside.Pop(); break;
                case "not": pending = !pending; break;
                case "and" or "or" or "where": pending = false; break;
            }
        }
        return under ^ pending;
    }

    // The words that go on to what they are said of: one of `after`, `before`, `during` after them is a name (a column
    // called `before`), not the clause.
    static readonly HashSet<string> BeforeAName = new(StringComparer.Ordinal) { "where", "show", "and", "or", "not", "by", "same", "has", "word", "starts", "ends", "in", "line", "any", "all", "after", "before", "during", "at", "within", "col", "distinct", "to" };
    static readonly HashSet<string> AfterAName = new(StringComparer.Ordinal) { "and", "or", "has", "starts", "ends", "in", "not", "line", "where", "show", "by", "same", "desc", "asc" };

    // `robot show 時刻, 内容 after 再起動 before 起動失敗`, `全体 where 重さ >= "Warn" during 途絶`, `robot after
    // "Robot0.log:37245" within 2min`: the rows after (before) a row or a time, or during a row of a pair, said of a
    // question's rows as an aggregate says them of its own (`count(robot where … after 再起動 before 起動失敗)`): each one
    // more condition, with `and`, in any order with `where`, before `around`, `sort`, `top` and `having`. Read as a
    // condition goes on with them (ExprParser.Parse): the question with them at the end of its `where`. (The rows between two rows were asked so, refused as "unexpected
    // 'after'", and the times copied from an answer into `時刻 > … and 時刻 < …`. DESIGN.md §11.170.)
    // A place stands for its row: `after "Robot0.log:37245"`.
    static string InTime(string text)
    {
        if (WholeRowAsked(text) != null || DottedLines.IsMatch(text.Trim())) return text;
        int end = text.Length;
        // (`around 印 within 2s same 元`: of each row beside its own, a condition as `after 印 same 元` is. DESIGN.md §11.407.)
        // (After so many rows it is what they are counted among, the window's own. DESIGN.md §11.409.)
        bool alike = TopLevel(text, " around ") is >= 0 and var about && TopLevel(text, " same ", about) is >= 0 and var same && !Regex.IsMatch(text[..same], @"\srows?$")
            && new[] { " by ", " sort ", " top ", " having ", " show " }.All(w => TopLevel(text, w, about) is not (>= 0 and var past) || past > same);
        foreach (var word in new[] { " around ", " marked ", " sort ", " top ", " having ", " overview " })
            if (!(alike && word == " around ") && TopLevel(text + " ", word) is >= 0 and var at && at < end) end = at;
        string[] words = [" where ", " show ", " by ", " after ", " before ", " during ", " at ", .. alike ? new[] { " around " } : []];
        var hits = new List<(int At, string Word)>();
        foreach (var word in words)
            for (int at = 0; (at = TopLevel(text, word, at)) >= 0 && at < end; at++)
            {
                if (word is " where " or " show " or " by ") { hits.Add((at, word)); continue; }
                // (A clause: after what a condition or a name ends with, and before what a row or a time begins with.)
                if (at + word.Length > end) continue;
                string before = text[..at].TrimEnd(), after = text[(at + word.Length)..end].TrimStart();
                if (before.Length == 0 || after.Length == 0) continue;
                var last = Regex.Match(before, @"[\p{L}\p{Nd}_]+$");
                // (`at` among the columns shown is the column of places, a name: `show 時刻, at during A to B`. The clause
                // after it was read as a name, and the question refused as "unexpected 'nvtopps.log:1'". DESIGN.md §11.329.)
                bool atShown = last.Success && last.Value == "at" && Regex.IsMatch(before[..^2], @"(?:,|\bshow)\s*$");
                if (!(before[^1] is ')' or ']' or '"' || last.Success && (!BeforeAName.Contains(last.Value) || atShown))) continue;
                var next = Regex.Match(after, @"^[\p{L}\p{Nd}_]+");
                if ("=!<>+*/,)-".Contains(after[0]) || next.Success && AfterAName.Contains(next.Value)) continue;
                hits.Add((at, word));
            }
        if (!hits.Any(h => h.Word is " after " or " before " or " during " or " at " or " around ")) return text;
        hits.Sort();
        var said = new List<string>();
        var parts = new List<(string Word, string Body)>();
        for (int i = 0; i < hits.Count; i++)
        {
            var (at, word) = hits[i];
            int from = Math.Min(at + word.Length, end);
            string body = text[from..Math.Max(from, i + 1 < hits.Count ? hits[i + 1].At : end)];
            if (word is " where " or " show " or " by ") { parts.Add((word, body)); continue; }
            said.Add($"{word.Trim()} {body.Trim()}");
        }
        // (After the condition, as a formula goes on with them: `where 重さ >= "Warn" during 途絶`.)
        string conditions = string.Join(" ", said);
        int where = parts.FindIndex(p => p.Word == " where ");
        if (where >= 0) parts[where] = (" where ", parts[where].Body.Trim().Length == 0 ? conditions : $"{parts[where].Body.Trim()} {conditions}");
        else parts.Insert(parts.FindIndex(p => p.Word == " by ") is >= 0 and var by ? by : parts.Count, (" where ", conditions));
        return text[..hits[0].At] + string.Concat(parts.Select(p => p.Word + p.Body)) + text[end..];
    }

    // `TABLE where COND show A, B …` as `TABLE show A, B where COND …`: before `by` (and `around`, `marked`, `sort`, `top`)
    // the columns and the condition are either way round, each read one way alone (DESIGN.md §11.113). A `where` after
    // `by` is not moved: it could be meant of the groups (SQL's HAVING, KQL's `where` after `summarize`), and is said.
    static string ShowFirst(string text)
    {
        text = InTime(text.Trim());
        int where = TopLevel(text, " where ");
        if (where < 0 || TopLevel(text, " show ", where + 7) is not (>= 0 and var show)) return text;
        if (TopLevel(text, " by ") is >= 0 and var by && by < show) return text;
        int end = text.Length;
        foreach (var word in new[] { " by ", " around ", " marked", " sort ", " top " })
            if (TopLevel(text, word, show + 6) is >= 0 and var at && at < end) end = at;
        return text[..where] + text[show..end] + text[where..show] + text[end..];
    }

    // Where a word stands in a question at the top (not in brackets or quotes): -1 when it does not.
    static int TopLevel(string text, string word, int from = 0)
    {
        int depth = 0;
        char quoted = '\0';
        for (int i = from; i < text.Length; i++)
        {
            char ch = text[i];
            if (Lexer.Step(ref quoted, ch)) continue;
            if (ch is '(' or '[') depth++;
            else if (ch is ')' or ']') depth--;
            else if (depth == 0 && string.CompareOrdinal(text, i, word, 0, word.Length) == 0) return i;
        }
        return -1;
    }

    static List<string> TopLevelParts(string text)
    {
        var parts = new List<string>();
        int start = 0;
        for (int at; (at = TopLevel(text, ",", start)) >= 0; start = at + 1) parts.Add(text[start..at].Trim());
        parts.Add(text[start..].Trim());
        return parts;
    }

    // The parts of a question that groups (DESIGN.md §11.90, §11.100): `TABLE show WHAT, … where CONDITION by KEY, … sort
    // NAME desc, … top N`, in the order an aggregate says them (`count(where … same … sort …)`) and SQL does (SELECT, WHERE,
    // GROUP BY, ORDER BY, LIMIT). Null: no `by`, so
    // no such question. `Wrong`: it is written otherwise (`show` after `where`), and how.
    // `Around`: `around MOMENTS WINDOW`, before `by` (after `where`, which it narrows further) or at the end: the rows
    // about those moments alone are grouped, `全体 show count() by 元 around 2026-11-13 10:55:37 before 2s after 5min`
    // (DESIGN.md §11.124).
    // `Having`: `having CONDITION` after the keys, before `sort` and `top`: the groups it holds of, said of what is shown
    // of each by its name, `robot show 件数 = count() by 発信 having 件数 > 1000` (SQL's HAVING, where SQL has it: a
    // `where` there could be of the rows, and is not read. DESIGN.md §11.127).
    internal static (string Table, List<string> Shown, string Condition, List<string> Keys, int? Top, string? Wrong, string? Sort, (string Moments, string Window)? Around, string? Having, string? Named)? GroupParts(string text)
    {
        text = text.Trim();
        int by = TopLevel(text, " by ");
        if (by < 0) return null;
        (string, string)? around = null;
        string? unread = null;
        // (Not one after `having`: said of the groups, `… by K having around M within 3d`, it is the condition's own. It
        // was taken for the rows' and `having` left with nothing, "write the condition of the groups". DESIGN.md §11.453.)
        if (TopLevel(text, " around ") is >= 0 and var at && !(TopLevel(text, " having ") is var chosen && chosen > by && chosen < at) && BookParser.BeforeAround(text[..at], text[at..]) is { } head0)
        {
            string said = at > by ? text[(at + 8)..] : text[(at + 8)..by];
            // (A `where` after the window, before the keys: of the rows, as one before `around`. DESIGN.md §11.360.)
            if (at < by && TopLevel(" " + said, " where ") is >= 0 and var past)
            {
                string more = (" " + said)[(past + 7)..].Trim();
                said = (" " + said)[..past];
                head0 = TopLevel(head0, " where ") is >= 0 and var w ? $"{head0[..(w + 7)]}({head0[(w + 7)..].Trim()}) and ({more})" : $"{head0} where {more}";
            }
            text = at > by ? head0 : head0 + text[by..];
            by = TopLevel(text, " by ");
            if (MomentsAndWindow(said) is { } told) around = told;
            else unread = $"after `around`, the moments and {WindowHow}: … around 2026-11-12 14:53:22 within 30s by …";
        }
        string head = text[..by].Trim(), tail = text[(by + 4)..].Trim();
        // (`… by 発信, 版 sort 最初 as 稼働`: the name the pivot is to have in the book, said last. The pivot the answer
        // ends with was named of its table and keys, `全体_by_発信_版_runs_時刻_gap_usual`, and named again by hand each
        // time it was copied. Soro-Lab r55, DESIGN.md §11.281.)
        string? named = null, badName = null;
        if (Regex.Match(tail, @"\s+as(?:\s+(\S+))?\s*$") is { Success: true } called)
        {
            named = called.Groups[1].Value;
            tail = tail[..called.Index].Trim();
            if (!Lexer.IsName(named)) badName = $"after `as`, the name the pivot is to have in the book (the answer ends with the pivot, to copy): … by writer sort earliest as active{(named.Length > 0 ? $"; '{named}' is no name" : "")}";
        }
        int? top = null;
        if (Regex.Match(tail, @"\s+top\s+([0-9]+)\s*$") is { Success: true } topped) { top = int.TryParse(topped.Groups[1].Value, out var most) ? most : int.MaxValue; tail = tail[..topped.Index].Trim(); }
        string? sort = null;
        if (TopLevel(tail, " sort ") is >= 0 and var sortAt) { sort = tail[(sortAt + 6)..].Trim(); tail = tail[..sortAt].Trim(); }
        string? having = null;
        if (TopLevel(tail + " ", " having ") is >= 0 and var havingAt) { having = tail[Math.Min(tail.Length, havingAt + 8)..].Trim(); tail = tail[..havingAt].Trim(); }
        // A `where` after the keys (before `having`): of the rows, as one before `by` is. It could have been of the
        // groups, and was not read (DESIGN.md §11.113); now the groups have a word of their own, `having`, it is the
        // rows' alone, and the answer says how it was read (§11.131).
        string? after = null;
        if (TopLevel(" " + tail + " ", " where ") is >= 0 and var afterAt) { after = (" " + tail + " ")[(afterAt + 7)..].Trim(); tail = (" " + tail)[..afterAt].Trim(); }
        int where = TopLevel(head, " where ");
        string front = (where < 0 ? head : head[..where]).Trim(), condition = where < 0 ? "" : head[(where + 7)..].Trim();
        if (after is { Length: > 0 }) condition = condition.Length > 0 ? $"({condition}) and ({after})" : after;
        int show = TopLevel(front, " show ");
        string table = (show < 0 ? front : front[..show]).Trim();
        var shown = show < 0 ? [] : TopLevelParts(front[(show + 6)..]).Where(a => a.Length > 0).ToList();
        var keys = TopLevelParts(tail).Where(k => k.Length > 0).ToList();
        string? wrong = null;
        // KQL's `T top 5 by ms` is the 5 rows with the largest ms (DESIGN.md §11.94): `by` here groups, so it is said how
        // the rows are listed so, and how groups are.
        if (Regex.Match(table, @"^(\S+)\s+top\s+(\d+)$") is { Success: true } kql)
        {
            table = kql.Groups[1].Value;
            string key = string.Join(", ", keys);
            wrong = $"`by` groups rows here (not KQL's `top N by`, which sorts): the {kql.Groups[2].Value} rows with the largest {key}: {table} sort {key} desc top {kql.Groups[2].Value}; the {kql.Groups[2].Value} groups with the most rows: {table} by {key} top {kql.Groups[2].Value}";
        }
        // (After `by`, a condition could be of the groups (SQL's HAVING, KQL's `where` after `summarize`) or of the rows:
        // not guessed. DESIGN.md §11.113.)
        // (But one that adds up rows, or names what is shown of a group, is SQL's HAVING written from habit: read as a
        // condition of the rows, `count() > 1` holds of every row, and the answer is of all of them without a word.)
        else if (after is { Length: > 0 } && OfGroups(after, shown, table) is { } how)
            wrong = $"`{after}` {how} is of the groups, and a `where` is of the rows: of the groups it is `having`, {table} show {(shown.Count > 0 ? string.Join(", ", shown) : "count()")} by {tail} having {after}";
        else if (after is { Length: 0 } || having != null && TopLevel(" " + having + " ", " where ") >= 0)
            wrong = $"a `where` is of the rows, and stands before `having`, which is of the groups: {table} show n = count() where … by … having n > 10";
        else if (sort != null && TopLevel(" " + sort + " ", " having ") >= 0)
            wrong = $"`having` comes before `sort`, as the groups are chosen before they are put in order: {table} show n = count() by … having n > 10 sort n desc";
        else if (having is { Length: 0 })
            wrong = $"write the condition of the groups after `having`, of what is shown by its name or of each group's rows: {table} show n = count() by … having n > 10, … having max(level) >= \"Error\"";
        else if (keys.Count == 0)
            wrong = $"write the columns to group by after `by`: `{table} show count() by COLUMN`";
        wrong ??= badName;
        return (table, shown, condition, keys, top, wrong ?? unread, sort, around, having, named);
    }

    // Why a condition written after `by` is of the groups, not of the rows: it adds up rows without naming a table
    // (`count() > 1`), or names what is shown of a group (`n > 2`, of `show n = count()`). Null: of the rows.
    static string? OfGroups(string condition, List<string> shown, string table)
    {
        Formula said;
        try { said = ExprParser.Parse(condition); }
        catch (SyntaxException) { return null; }
        // (Not what is said of each row by the rows beside it or of its own group: `runStart(時刻 gap usual by 元)`,
        // `changed(版)`, `prev(…)`, `count(where … same ID) > 1`. "The kinds of line each came up at", `… by 元, 型 where
        // runStart(…)`, was refused as a `having`. DESIGN.md §11.294.)
        // (Nor what holds each row against what rows add up to, `値 > avg(値)`, `during first(稼働)`: a pivot's `where` reads
        // those, and a question's before its `by`; after it they were refused. DESIGN.md §11.406.)
        if (AddsUp(said.Root, name => name == table) && !ReadsRow(said.Root, _ => true)) return "adds up rows, so it";
        var names = shown.Select(s => Regex.Match(s, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet();
        return Names(said.Root).FirstOrDefault(names.Contains) is { } name ? $"names '{name}', which is shown of each group, so it" : null;
    }

    // Whether a formula adds up rows without naming whose: of a group, that group's. `named`: whether a name is a table's.
    static bool AddsUp(Expr e, Func<string, bool> named) => e switch
    {
        CallExpr { IsAggregate: true } c => !c.IsWindow && !c.OfARun && c.By.Count == 0 && !(c.Arg is PathExpr { Segs: [NameSeg of, ..] } && named(of.Name)),
        CallExpr c => c.Args.Any(a => AddsUp(a, named)),
        UnaryExpr u => AddsUp(u.Operand, named),
        MemberExpr m => AddsUp(m.Of, named),
        BinaryExpr b => AddsUp(b.Left, named) || AddsUp(b.Right, named),
        _ => false,
    };

    // Whether a condition reads something of the row it is asked of: a column outside what it adds up, its time (`after …`),
    // where it is written, or the rows beside it or alike it (`prev(…)`, `… by 元`). `column`: whether a name is a column.
    static bool ReadsRow(Expr e, Func<string, bool> column) => e switch
    {
        CallExpr { IsAggregate: true } c => c.IsWindow || c.OfARun || c.By.Count > 0 || ReadsAsking(c),
        CallExpr c => InTimeWord(c) || PlaceFunctions.Contains(c.Name) || c.Args.Any(a => ReadsRow(a, column)),
        UnaryExpr u => ReadsRow(u.Operand, column),
        MemberExpr m => ReadsRow(m.Of, column),
        BinaryExpr b => ReadsRow(b.Left, column) || ReadsRow(b.Right, column),
        PathExpr p => p.Segs is [NameSeg first, ..] && column(first.Name) || p.Segs.OfType<IndexSeg>().Any(i => i.Keys.Any(k => ReadsRow(k, column))),
        _ => false,
    };

    // A condition of the rows a pivot or a question groups that reads nothing of a row and adds up rows (`where count() > 3`):
    // it is the same of every row, and all of them were grouped, or none, without a word. What is wrong; null, nothing.
    string? OfNoRow(TableData source, string condition)
    {
        // (Of rows that are groups, a pivot's or a run's, what adds up rows is of each row's own: it reads the row.)
        if (RowsAreGroups(source)) return null;
        Expr said;
        try { said = ExprParser.Parse(condition).Root; }
        catch (SyntaxException) { return null; }
        return AddsUp(said, name => source.Find(name) == null && _tables.ContainsKey(name)) && !ReadsRow(said, name => name is "at" or "this" || name == source.Name || source.Find(name) != null)
            ? $"`where {condition.Trim()}` adds up all the rows of '{source.Name}' and reads none of them, so it is the same for every row" : null;
    }

    // Whether a question that groups says a `where` after its `by` (and before a `having`).
    static bool WhereAfterBy(string text) =>
        TopLevel(text, " by ") is >= 0 and var by && TopLevel(text, " where ", by) is >= 0 and var where && (TopLevel(text, " having ", by) is var having && (having < 0 || where < having));

    /// <summary>
    /// A question that counts by some columns, without a pivot in the book: `errors show count() where status = 401 by
    /// file top 5`. The rows of TABLE (those `where` keeps) grouped by the columns after `by`; for each group what is
    /// written after `show` (`count()` when nothing is), the largest of the first first; `top N`: so many groups. It is a
    /// pivot made for the question and thrown away: the book is not changed. Null for a question that is not one.
    /// </summary>
    /// <para><paramref name="into"/>: what it came to as a table, for a text that quotes it (given only when it is answered).</para>
    // `show 日 = 時刻.date, 件数 = count() … by 日`: a key that is no column of the table and is a name `show` gives is
    // what `show` says it is, `by 日 = 時刻.date`, as `sort` and `having` read the names `show` gives (and as SQL groups
    // by a name its SELECT gives). It was refused: "no column '日' to group by". DESIGN.md §11.159.
    static void NamedInShow(List<string> shown, List<string> keys, Func<string, bool> isColumn)
    {
        for (int k = 0; k < keys.Count; k++)
        {
            var (key, every) = BookParser.EveryOf(keys[k].Trim());
            if (!Regex.IsMatch(key, @"^[\p{L}_][\p{L}\p{Nd}_]*$") || isColumn(key)) continue;
            int at = shown.FindIndex(s => Regex.IsMatch(s, $@"^\s*{Regex.Escape(key)}\s*=(?!=)"));
            if (at < 0) continue;
            keys[k] = shown[at].Trim() + (every != null ? $" every {every}" : "");
            shown.RemoveAt(at);
        }
    }

    // A key or a thing asked of a question that groups: `name = formula`, or a name made from the formula (count() is
    // `count`, max(ms) `max_ms`, 日時.date `日時_date`). A key may be any formula of a row: `日 = 日時.date`, `text(日時, "yyyy-MM-dd HH")`.
    static (string Name, Formula Formula)? GroupItem(string item, HashSet<string> taken, out string? wrong)
    {
        wrong = null;
        // (A heading in quotes is of rows listed: a group's is a name, which `sort` and `having` say, and the pivot
        // the answer gives is written with.)
        if (Regex.IsMatch(item, @"^\s*""[^""]*""\s*=(?!=)")) { wrong = $"`{item.Trim()}`: a heading in quotes is for rows listed, `TABLE show \"…\" = FORMULA`; of groups, write a name, `n = count()`"; return null; }
        var named = Regex.Match(item, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)\s*(.+)$");
        string formula = named.Success ? named.Groups[2].Value : item;
        string name = BookParser.NameOf(named.Success ? named.Groups[1].Value : item, taken);
        taken.Add(name);
        try { return (name, ExprParser.Parse(formula)); }
        catch (SyntaxException e) { wrong = $"cannot read `{item}`: {e.Message}"; return null; }
    }

    /// <summary>
    /// The groups an aggregate goes over, `max(T where … by K, count())`, as the question of groups they are (ExprParser.OfGroups
    /// writes it: `T show count() where … by K`), read into its parts: as the
    /// same question is read when it is asked alone. <paramref name="call"/>: the aggregate. Thrown: what is wrong with it.
    /// DESIGN.md §11.399.
    /// </summary>
    internal static GroupsAsked GroupsWithin(string call, string question, string? written = null)
    {
        string table = Regex.Match(question, @"^\S+").Value;
        if (Question.Read(question).Groups is not var (of, shown, condition, keys, top, wrong, sort, around, having, named))
            throw new SyntaxException($"within {call}(…), the groups of '{table}' are said with `by`: {call}({table} by COLUMN{(call is "count" or "any" or "none" ? "" : ", …")})");
        if (wrong != null) throw new SyntaxException(wrong);
        if (named != null) throw new SyntaxException($"within {call}(…) the groups have no name: `as {named}` is for a pivot to copy into the book");
        NamedInShow(shown, keys, _ => false);
        // (`by 日 = 時刻.date every day`: the steps its groups run by, as `rows` of a pivot says them. §11.405.)
        var steps = keys.Select(k => BookParser.EveryOf(k).Every).ToList();
        keys = [.. keys.Select(k => BookParser.EveryOf(k).Key)];
        // (`only(回 show 試行 by 試行)`: what an aggregate gathers is what `show` says, a key too. The keys were left out of what
        // is shown, as an answer has them at the front of each row, and with nothing left it was the rows of each group: 3
        // where the one value of 試行 is 4, on a page with nothing said. Soro-Lab r117, DESIGN.md §11.415.)
        var besides = shown.Where(a => !keys.Contains(a) && !keys.Any(k => Regex.IsMatch(k, $@"^{Regex.Escape(a)}\s*=(?!=)"))).ToList();
        if (TakesRows(call) || besides.Count > 0) shown = besides;
        if (shown.Count == 0) shown = ["count()"];
        // (`… by 日 = 時刻.date every day having count() > 3`, a question's own: what `having` asks of each group's rows is
        // a column of the pivot made, as that of an aggregate's groups is, and the groups are kept by it.)
        if (having != null && having.Trim() != GroupsKept && ExprParserOrNull(having) is { } held && Aggregate(held) != null)
        {
            shown = [.. shown, $"{GroupsKept} = {having.Trim()}"];
            having = GroupsKept;
        }
        // (One thing of each group, and beside it what the groups are kept by: GroupsKept.)
        if (!TakesRows(call) && shown.Count(s => !s.StartsWith(GroupsKept + " =", StringComparison.Ordinal)) > 1)
            throw new SyntaxException($"{call}(…) gathers one thing of each group: {call}({table} by {string.Join(", ", keys)}, {shown[0]})");
        // (`any(T show n = count() by K, n > 5)`, as `all` takes its condition: a key by what stands there, of a name the
        // rows have not.)
        var given = shown.Select(s => Regex.Match(s, @"^([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet();
        foreach (var key in keys)
        {
            bool asKey = Regex.Match(key, @"^\s*([\p{L}_][\p{L}\p{Nd}_]*)\s*=(?!=)") is { Success: true } m && given.Contains(m.Groups[1].Value);
            Formula? said = null;
            try { said = ExprParser.Parse(key); } catch (SyntaxException) { }
            if (asKey || said?.Root is BinaryExpr { Op: ">" or "<" or ">=" or "<=" or "!=" } && Names(said.Root).Any(given.Contains))
                throw new SyntaxException($"`{key.Trim()}` stands among the keys of `by`: a condition of the groups is `having`, {call}({table} by {string.Join(", ", keys.Where(k => k != key))} having {key.Trim()})");
        }
        // (`any(T by K, count() > 5)`, as `all` takes its condition: what `any`, `none` and `count` ask of the groups is
        // their `having`, as of rows it is their `where`.)
        if (call is "any" or "none" or "count" && keys.Count > 1 && ExprParserOrNull(keys[^1]) is { } last && Aggregate(last) != null)
            throw new SyntaxException($"`{keys[^1].Trim()}` stands among the keys of `by`: a condition of the groups is `having`, {call}({table} by {string.Join(", ", keys.Take(keys.Count - 1))} having {keys[^1].Trim()})");
        // (`first` and `last` of groups: of which order, said. Alone the question lists the largest first and a pivot goes
        // by its keys, and which of the two was meant could not be told.)
        if (call is "first" or "last" && sort == null)
            throw new SyntaxException($"groups have no order for {call}(…) to go by: the group with the most rows is largest({table} by {string.Join(", ", keys)}, count()), with the fewest smallest(…)");
        var taken = new HashSet<string>();
        // (`this`, but for one within an aggregate of the question's own, which is the question's row: the groups are the
        // same whatever row asks, and as each row's own it would be its own cell held against itself.)
        void NoRowAsks(Formula f)
        {
            if (AsksOutside(f.Root))
                throw new SyntaxException($"`{f.Text.Trim()}`: the groups within {call}(…) are those of the whole table, the same whatever row asks: no `this` there. Of each row that asks, a pivot whose keys name that row too (of a pair episodes, `rows episode = first(episodes at this.time).began.at, file`), and {(TakesRows(call) ? "count(PIVOT where episode = this.began.at)" : $"{call}(PIVOT.n where episode = this.began.at)")}");
        }
        List<(string, string)> Items(List<string> items)
        {
            var read = new List<(string, string)>();
            foreach (var item in items)
            {
                if (GroupItem(item, taken, out var bad) is not var (name, formula)) throw new SyntaxException(bad!);
                NoRowAsks(formula);
                read.Add((name, formula.Text.Trim()));
            }
            return read;
        }
        var (rows, columns) = (Items(keys), Items(shown));
        if (condition.Length > 0) NoRowAsks(ExprParser.Parse(condition));
        if (having != null) ExprParser.Parse(having);
        // (`top` without `sort`: the largest, as the question alone takes them.)
        if (top != null && sort == null) sort = columns[Math.Max(0, columns.FindIndex(c => c.Item2 == "count()"))].Item1 + " desc";
        string where = around is var (moments, window) ? $"{condition} around {moments.Trim()} {window.Trim()}".Trim() : condition;
        return new GroupsAsked(written ?? question, of, where, [.. rows.Select((r, i) => (r.Item1, r.Item2, steps[i]))], columns, having, sort, top);
    }

    /// <summary>The column of the groups an aggregate goes over that says which of them `having` keeps (ExprParser.OfGroups).</summary>
    internal const string GroupsKept = "keptOfGroups";

    static Expr? ExprParserOrNull(string text)
    {
        try { return ExprParser.Parse(text).Root; }
        catch (SyntaxException) { return null; }
    }

    /// <summary>
    /// A question of groups asked alone whose keys run by steps (`T show count() by 日 = 時刻.date every day`), or whose
    /// `having` asks of each group as a row among rows (<see cref="HavingOfRows"/>), as it is
    /// written within an aggregate: `show` said, no name for a pivot. Null: it is none.
    /// </summary>
    internal static string? StepsAsked(string question)
    {
        if (Question.Read(question).Groups is not var (of, shown, condition, keys, top, wrong, sort, around, having, _)) return null;
        if (wrong != null || !(keys.Any(k => BookParser.EveryOf(k).Every != null) || HavingOfRows(having))) return null;
        return $"{of} show {(shown.Count > 0 ? string.Join(", ", shown) : "count()")}{(condition.Length > 0 ? $" where {condition}" : "")}"
            + (around is var (moments, window) ? $" around {moments.Trim()} {window.Trim()}" : "")
            + $" by {string.Join(", ", keys)}{(having != null ? $" having {having}" : "")}{(sort != null ? $" sort {sort}" : "")}{(top is { } n ? $" top {n}" : "")}";
    }

    /// <summary>
    /// Whether the `having` of a question of groups asks of each group what is asked of a row among rows: when it was
    /// (`having after M`), or what goes along the groups (`having cumsum(n) > 4`). Not what an aggregate within it asks
    /// of the group's rows.
    /// </summary>
    internal static bool HavingOfRows(string? having)
    {
        return having != null && ExprParserOrNull(having) is { } held && held.Any(static x => x is CallExpr c && (c.IsWindow || ExprParser.OfTime(c)), Expr.OutsideAggregates);
    }

    /// <summary>Whether an aggregate of groups goes over the groups themselves (count, any, first, …), and not over the one thing shown of each (max, only, …).</summary>
    internal static bool TakesRows(string call) => call is "count" or "any" or "all" or "none" or "first" or "last" or "largest" or "smallest";

    // Whether a formula of a row says `this` of its own row: not within an aggregate, where it is the row that asks it.
    static bool AsksOutside(Expr? e) => e?.Any(static x => x is PathExpr { Segs: [NameSeg { Name: This }, ..] }, Expr.OutsideAggregates) == true;

    // Why a `find(TEXT, "words {} words")` came to nothing on every row: which of the words of its format the rows do
    // not hold. What is written beside `{}` is read as it is written, and a letter too many there finds nothing, with
    // nothing said. Null: no such `find`, a format of more than one `{}`, or the words are all there (the rows are
    // written another way between them). Of the first rows only, so many as are read at once.
    string? NoneFound(Formula made, TableData table, IEnumerable<int> rows)
    {
        if (made.Root is not CallExpr { Name: "find", Args: [var of, TextLit { Value: var format }] }) return null;
        if (Regex.Matches(format, @"\{[^{}]*\}") is not [var taken]) return null;
        static string Spaced(string s) => Regex.Replace(s, @"\s+", " ");
        string before = Spaced(format[..taken.Index]).TrimStart(), after = Spaced(format[(taken.Index + taken.Length)..]).TrimEnd();
        if (before.Length == 0 && after.Length == 0) return null;
        int read = 0, withBefore = 0, withBoth = 0;
        var text = made with { Root = of };
        foreach (int r in rows.Take(10_000))
        {
            if (Worked(text, RowCtx(table, r, text, null)) is not TextValue { S: var held }) continue;
            read++;
            held = Spaced(held);
            int at = before.Length == 0 ? 0 : held.IndexOf(before, StringComparison.Ordinal);
            if (at < 0) continue;
            withBefore++;
            if (after.Length == 0 || held.IndexOf(after, at + before.Length, StringComparison.Ordinal) >= 0) withBoth++;
        }
        if (read == 0 || withBoth > 0) return null;
        string It = $"It is `{made.Text.Trim()}`";
        if (withBefore == 0) return $"{It}: none of these rows holds `{before}` (what a format writes beside {{}} is read as it is written, large and small letters too)";
        return $"{It}: {withBefore:#,0} of these rows hold `{before}`, and none of them `{after}` after it. What a format writes beside {{}} is read as it is written: without it, `find({made.Slice(of)}, \"{format[..(taken.Index + taken.Length)]}\")` takes what stands up to the next blank";
    }

    string? Grouped(Question q, int maxRows, GroupsShown? into = null)
    {
        string text = q.Text;
        if (q.Groups is not var (tableName, what, condition, keys, top, wrong, sort, around, having, named)) return null;
        if (FindTable(tableName) is not { } table) return null;
        // (Which rows the table has is read, of a table of no rows too: a quote that grouped none was taken as it was once
        // the table had rows.)
        Note(table.Rows);
        if (wrong != null) return No(wrong);
        if (named != null && (FindTable(named) != null || Decl.Values.Any(v => v.Name == named))) return No($"`as {named}`: the book has a '{named}' already, and the pivot is to be copied into it: another name");
        // (The rows about some moments: those alone are grouped.)
        IReadOnlyList<int> listed = Listed(table);
        string? aboutSaid = null;
        if (around is var (momentsSaid, windowSaid))
        {
            string? badAbout;
            if ((InRowsAbout(momentsSaid, windowSaid) is { } inRows ? RowsFoundBy(table, inRows, out badAbout)?.Rows : About(table, momentsSaid, windowSaid, out badAbout)?.Rows) is not { } about) return No($"cannot group so: {badAbout}");
            listed = about;
            aboutSaid = $" around {momentsSaid.Trim()} {windowSaid.Trim()}";
        }
        NamedInShow(what, keys, name => table.Find(name) != null);
        // (Keys that run by steps, `by 日 = 時刻.date every day`: a day no row is of is a group of none, as in the pivot the
        // answer ends with, and is read of that pivot, made for the question. DESIGN.md §11.405.)
        var written = keys;
        TableData? stepped = null;
        int beforeHaving = 0;
        // (And groups whose `having` asks of each what is asked of a row among rows, when it was or what goes along them,
        // `having after M`, `having cumsum(n) > 4`: the rows of that pivot, as the same `having` within an aggregate is
        // read. A question told each group by the first column of times it showed, or had "no column of times", and
        // of what goes along the groups "here no row asks". DESIGN.md §11.453.)
        bool every = keys.Any(k => BookParser.EveryOf(k).Every != null);
        if (every || HavingOfRows(having))
        {
            if (Sampled.Count > 0) return No(every ? "the book was calculated on part of its files, and makes no table of groups that run by steps: ask it without `every`, or write the pivot in the book"
                : "the book was calculated on part of its files, and makes no table of groups to ask each of when it was, or what goes along them: write the pivot in the book");
            if (BookParser.GroupsIn(text) is not [var asSteps, ..] || (stepped = FindTable(asSteps.Text)) is not { Built: true })
                return No(every ? $"cannot group so: `every` makes rows of steps no row is of, and the pivot for it could not be made: `rows {string.Join(", ", keys)}` under a pivot from {table.Name}"
                    : $"cannot group so: `having {having}` asks of each group as a row among the groups, and the pivot for it could not be made: `rows {string.Join(", ", keys)}` under a pivot from {table.Name}, and a table from it with `where {having}`");
            Note(stepped.Rows);
            beforeHaving = FindTable(asSteps.Pivot) is { } whole ? Listed(whole).Count : 0;
            listed = [];
            keys = [.. keys.Select(k => BookParser.EveryOf(k).Key)];
        }
        // (A key named again among what is shown, as SQL writes it in its SELECT: the key stands first all the same.)
        var asked = what.Where(a => !keys.Contains(a) && !keys.Any(k => Regex.IsMatch(k, $@"^{Regex.Escape(a)}\s*=(?!=)"))).ToList();
        if (asked.Count == 0) asked = ["count()"];

        var taken = new HashSet<string>();
        (string Name, Formula Formula)? Named(string item, out string? wrong) => GroupItem(item, taken, out wrong);
        // (A plain name that is no column: said with the columns there are.)
        if (keys.FirstOrDefault(k => Regex.IsMatch(k, @"^[\p{L}_][\p{L}\p{Nd}_]*$") && table.Find(k) == null) is { } unknown)
            // (`by file`, of a table with no such column: the file of each row is `file()`, which groups as any formula
            // of a row does. It was told the columns there are and `day = moment.date`. Soro-Lab r130.)
            return No($"'{table.Name}' has no column '{unknown}' to group by (columns: {ColumnNames(table)}){OfSources(table, unknown)}{MadeHaving(table, unknown)}; "
                + (PlaceFunctions.Contains(unknown) ? $"`{unknown}()` says it of each row, and groups: `by {unknown} = {unknown}()`" : "a formula of a row also groups (`day = moment.date`)"));
        var keyed = new List<(string Name, Formula Formula)>();
        foreach (var k in keys) { if (Named(k, out var bad) is { } one) keyed.Add(one); else return No($"cannot group so: {bad}"); }
        // (A key reads the rows of the table as the same formula does anywhere: the condition chooses the rows grouped and
        // changes none it reads; where it could have been meant to, the key says which or is refused. The runs of Svc's rows
        // were once made so of `where 発信 = "Svc"` (§11.113), and the line before each in its file was meant of the same
        // writing (Soro-Lab r90, r96). DESIGN.md §11.359.)
        if (condition.Length > 0 && OfNoRow(table, condition) is { } same) return No($"cannot group so: {same}: of the groups it is `having`, {table.Name} show {string.Join(", ", asked)} by {string.Join(", ", keys)} having {(asked[0].Contains('=') ? condition : "n > 1")}");
        foreach (var k in keyed)
            if (condition.Length > 0 && Unsaid(k.Formula, table.Name, condition, n => FindTable(n) != null) is { } unsaid)
                return No($"cannot group so: {unsaid}");
        // (A window of a key beside other keys is of the rows of each of their groups, as an aggregate of a group is: of
        // `by 発信, 区間 = runs(時刻 gap 10min)`, the runs of each writer. DESIGN.md §11.114.)
        var plain = keyed.Where(k => !BookParser.HasWindow(k.Formula.Text)).ToList();
        if (keyed.Any(k => BookParser.HasWindow(k.Formula.Text)) && plain.FirstOrDefault(k => table.Find(k.Formula.Text.Trim()) == null) is { Name: var formed } && formed != null)
            return No($"cannot group so: a window beside `{formed}` is of the rows of each of its groups, and `{formed}` is no column to count them by: a column of it first (`col {formed} = …` in the book, or `rows {formed} = …` of a pivot, as the answer to the question without the window gives it), or the window's own `by`");
        var within = plain.Select(k => k.Formula.Text.Trim()).ToList();
        var counting = keyed.Select(k => BookParser.WindowsWithin(k.Formula.Text, [.. within.Where(w => w != k.Formula.Text.Trim())]) is var over && over != k.Formula.Text ? ExprParser.Parse(over) : k.Formula).ToList();
        var columns = new List<(string Name, Formula Formula)>();
        foreach (var a in asked) { if (Named(a, out var bad) is { } one) columns.Add(one); else return No($"cannot group so: {bad}"); }
        Formula? keep = null;
        if (condition.Length > 0)
        {
            try { keep = ExprParser.Parse(condition); }
            catch (SyntaxException e) { return No($"cannot group so: cannot read the condition: {e.Message}{OutOfOrder(e)}"); }
        }

        // The keys of a group, as the one row of a table: what an aggregate that asks as a row is asked by.
        TableData KeysOf(Value[] keys)
        {
            var one = new TableData(new TableDecl(table.Name, table.Decl.At)) { RowCount = 1 };
            for (int k = 0; k < keyed.Count; k++)
            {
                var cells = new CellStore(1);
                cells.Set(0, keys[k]);
                one.Columns.Add(new Column(keyed[k].Name, ColumnKind.Data) { Cells = cells, Calc = table.Rows });
            }
            return one;
        }
        static bool AsksAsARow(Expr? e) => e switch
        {
            CallExpr c => c.IsAggregate && !c.IsWindow && !c.OfARun && (c.By.Count > 0 || SaysThis(c.Where)) || AsksAsARow(c.Arg) || AsksAsARow(c.Where) || c.Args.Any(AsksAsARow),
            UnaryExpr u => AsksAsARow(u.Operand),
            BinaryExpr b => AsksAsARow(b.Left) || AsksAsARow(b.Right),
            MemberExpr m => AsksAsARow(m.Of),
            _ => false,
        };
        static bool SaysThis(Expr? e) => e?.Any(static x => x is PathExpr { Segs: [NameSeg { Name: This }, ..] }) == true;

        // The rows the condition keeps, each into the group of its keys; then what is asked, over each group's rows. (Of the
        // table as it is calculated: the book is not calculated again.)
        var groups = new Dictionary<string, (Value[] Keys, List<int> Rows)>();
        var order = new List<string>();
        foreach (int r in listed)
        {
            if (keep != null)
            {
                var v = Chooses(Worked(keep, RowCtx(table, r, keep, null)));
                if (v is ErrorValue e) return No($"cannot group so: row {Quote(RowLabel(table, r))}: error {e.Code}: {e.Message}");
                if (v is not BoolValue b) return No($"cannot group so: the condition must come to true or false, but it is {Kind(v)}");
                if (!b.B) continue;
            }
            var values = new Value[keyed.Count];
            for (int k = 0; k < keyed.Count; k++)
            {
                values[k] = Worked(counting[k], RowCtx(table, r, counting[k], null));
                if (values[k] is ErrorValue { Propagated: false } e) return No($"cannot group so: `{keyed[k].Formula.Text}` of the row {Quote(RowLabel(table, r))}: error {e.Code}: {e.Message}");
            }
            var key = Identity(values);
            if (!groups.TryGetValue(key, out var group)) { groups[key] = group = (values, []); order.Add(key); }
            group.Rows.Add(r);
        }
        var shownNames = columns.Select(c => c.Name).ToHashSet();
        // The columns in the order they read one another; those that go round, as written (each then an unknown name).
        var reading = new List<int>();
        for (bool more = true; more;)
        {
            more = false;
            for (int c = 0; c < columns.Count; c++)
                if (!reading.Contains(c) && !Names(columns[c].Formula.Root).Any(n => columns.FindIndex(o => o.Name == n) is >= 0 and var o && o != c && !reading.Contains(o))) { reading.Add(c); more = true; }
        }
        reading.AddRange(Enumerable.Range(0, columns.Count).Except(reading).ToList());
        // What a formula comes to of a group: over its rows, and, where it reads a key or what is shown by its name, as a
        // row that has them.
        Value OfGroup(Formula f, Value[] keys, Value?[] values, RowSet group)
        {
            TableData? row = null;
            if (AsksAsARow(f.Root) || Outside(f.Root).Any(n => keyed.Any(k => k.Name == n) || columns.FindIndex(c => c.Name == n) is >= 0 and var o && values[o] != null))
            {
                row = KeysOf(keys);
                for (int c = 0; c < values.Length; c++)
                    if (values[c] is { } known)
                    {
                        var cells = new CellStore(1);
                        cells.Set(0, known);
                        row.Columns.Add(new Column(columns[c].Name, ColumnKind.Data) { Cells = cells, Calc = table.Rows });
                    }
            }
            // (A name nothing is called by, whatever rows are read; not kept, as WrongName does, of a row made for the group.)
            var ctx = new Ctx(row, 0, null, f, null) { Group = group };
            bool untold = false;
            return NameWrong(f.Root, ctx, ref untold) is { } wrong && !untold ? wrong : Eval(f.Root, ctx);
        }
        // The names a formula reads of the row it is of: not those within an aggregate, which are of the rows gone over.
        static IEnumerable<string> Outside(Expr? e) => e switch
        {
            PathExpr { Segs: [NameSeg first, ..] } => [first.Name],
            CallExpr { IsAggregate: true } => [],
            CallExpr c => c.Args.SelectMany(Outside),
            UnaryExpr u => Outside(u.Operand),
            BinaryExpr b => Outside(b.Left).Concat(Outside(b.Right)),
            MemberExpr m => Outside(m.Of),
            _ => [],
        };
        var results = new List<(Value[] Keys, Value[] Values)>();
        var rowsOf = new Dictionary<Value[], RowSet>(ReferenceEqualityComparer.Instance);
        foreach (var key in order)
        {
            var (values, rows) = groups[key];
            // (Of the rows of the group: what is added up of them, and what a window reads on each of them, as a pivot of
            // the group alone would say it. DESIGN.md §11.124.)
            var group = new RowSet(table, InOrder(rows));
            // (One that goes over the rows of a table alike the group, `first(logs where … same 元 after max(時刻))`: the row that
            // asks is the group's, with its keys, as a pivot's row is. Refused here, while the pivot the answer gives read
            // it. Soro-Lab r107, DESIGN.md §11.399.)
            // (A name `show` gives read by another, `r = first(…), t = r.時刻`, as a column of a pivot reads the others: those
            // it reads first. DESIGN.md §11.405.)
            var asking = new Value?[columns.Count];
            foreach (int c in reading) asking[c] = OfGroup(columns[c].Formula, values, asking, group);
            results.Add((values, [.. asking.Select(v => v!)]));
            rowsOf[values] = group;
        }
        // (A column of the rows among what is shown, `show 時刻, at … by 型`: one in each row, and a group has many. Every
        // cell of it was "unknown name '時刻'" of a column the table has, and the answer gave a pivot to copy that could not
        // be read either. Said once, with what says one of a group's: first(時刻), and where it is written, first(at), as a
        // pivot's column says it (SR208). Soro-Lab r89, DESIGN.md §11.345.)
        for (int c = 0; c < columns.Count; c++)
            if (results.Select(r => r.Values[c]).FirstOrDefault(v => v is ErrorValue { Code: "SR201", Propagated: false }) is ErrorValue { Message: var said }
                && Regex.Match(said, @"^unknown name '([^']+)'") is { Success: true } unknownName
                && unknownName.Groups[1].Value is var ofRows && (table.Find(ofRows) != null || ofRows == "at"))
                return No($"cannot group so: '{ofRows}' is {(ofRows == "at" ? "where each row is written" : "a column of the rows")}, one in each, and each group has many: say which of a group's, "
                    + (ofRows == "at" ? "first(at) or last(at) (where its first or last row is written)" : $"first({ofRows}), last({ofRows}), min({ofRows}), max({ofRows})")
                    + $"; or list the rows, without `by`: {table.Name} show {string.Join(", ", what.Select(w => w.Trim()).Where(w => Lexer.IsName(w) && !keys.Contains(w)))}{(condition.Length > 0 ? $" where {condition}" : "")}");
        // (`失敗 show prev(内容 by 元), count() … by 種類`: the row before each row, and a group is no row. It was "here no
        // row asks", in every cell, and that it is the `by` which leaves none was not to be read from it: the question
        // without it, of the rows, is written out. Soro-Lab r108, DESIGN.md §11.400.)
        for (int c = 0; c < columns.Count; c++)
            if (results.Any(r => r.Values[c] is ErrorValue { Code: "SR212", Propagated: false }) && WindowIn(columns[c].Formula.Root) is { } along
                && Names(along.Arg ?? along).All(n => !shownNames.Contains(n)))
            {
                var ofEachRow = keyed.Select(k => k.Name == k.Formula.Text.Trim() ? k.Name : $"{k.Name} = {k.Formula.Text.Trim()}")
                    .Concat(asked.Where((_, i) => Aggregate(columns[i].Formula.Root) == null || WindowIn(columns[i].Formula.Root) != null));
                return No($"cannot group so: `{columns[c].Formula.Slice(along).Trim()}` is of each row, by the row beside it, and with `by {string.Join(", ", keys)}` what is asked is of each group, which has many rows. Of each row, without the `by`: "
                    + $"{table.Name} show {string.Join(", ", ofEachRow)}{(condition.Length > 0 ? $" where {condition}" : "")}{aboutSaid}");
            }
        static CallExpr? WindowIn(Expr? e) => e switch
        {
            CallExpr { IsWindow: true, Name: "prev" or "next" or "cumsum" or "rank" } c => c,
            CallExpr { IsAggregate: true } => null,
            CallExpr c => WindowIn(c.Arg) ?? c.Args.Select(WindowIn).FirstOrDefault(w => w != null),
            UnaryExpr u => WindowIn(u.Operand),
            BinaryExpr b => WindowIn(b.Left) ?? WindowIn(b.Right),
            MemberExpr m => WindowIn(m.Of),
            _ => null,
        };
        // In the order `sort` says, by the names of what is shown (a key or a thing asked; `desc`: the largest first), a
        // group without a value last; else the groups of the most rows first, when how many rows each has is shown
        // (`count()`), and the largest of the first thing asked when it is not.
        // (`show 最初 = min(時刻), 最後 = max(時刻), 件数 = count() … top 70` kept the 70 groups that began last, and a group
        // of many rows was among those left out: what `top` without a `sort` is read as is the largest groups. DESIGN.md §11.126.)
        int largest = Math.Max(0, columns.FindIndex(c => c.Formula.Root is CallExpr { Name: "count", Arg: null, Where: null, By.Count: 0 }));
        var names = keyed.Select(k => k.Name).Concat(columns.Select(c => c.Name)).ToList();
        // `having`: the groups it holds of, each a row of what is shown, read by its names (the keys, and what is asked).
        // (One that cannot be told for an empty value does not hold, as a `where` of rows.)
        int all = results.Count;
        if (having != null)
        {
            const string how = "`having` is said of each group: of what is shown of it, by its name, or of its rows, as `show` asks of them (having count() > 10)";
            Formula holds;
            try { holds = ExprParser.Parse(having); }
            catch (SyntaxException e) { return No($"cannot group so: cannot read the condition after `having`: {e.Message}"); }
            // (`having count() > 30`: asked of the group's rows, as what is shown is, and as `sort count() desc` is; with
            // the names of what is shown beside it, `having n > 10 and max(level) >= "Error"`. It took the names alone,
            // while the `having` of the groups an aggregate goes over, which have no names, took the formula alone: one
            // word, read two ways. DESIGN.md §11.438.)
            bool addsUp = Aggregate(holds.Root) != null;
            if (addsUp && stepped == null && Outside(holds.Root).FirstOrDefault(n => !names.Contains(n) && table.Find(n) != null) is { } ofRow)
                return No($"cannot group so: {how} ({string.Join(", ", names)}), and '{ofRow}' is a column of the rows: a condition of the rows is `where`, before `by`");
            var shownOf = new TableData(new TableDecl(table.Name, table.Decl.At)) { RowCount = results.Count };
            for (int c = 0; c < names.Count; c++)
            {
                var cells = new CellStore(results.Count);
                for (int r = 0; r < results.Count; r++) cells.Set(r, c < keyed.Count ? results[r].Keys[c] : results[r].Values[c - keyed.Count]);
                shownOf.Columns.Add(new Column(names[c], ColumnKind.Data) { Cells = cells, Calc = table.Rows });
            }
            var kept = new List<(Value[] Keys, Value[] Values)>();
            for (int r = 0; r < results.Count; r++)
            {
                var v = Chooses(addsUp && stepped == null ? OfGroup(holds, results[r].Keys, results[r].Values, rowsOf[results[r].Keys]) : Worked(holds, new Ctx(shownOf, r, null, holds, null)));
                if (v is ErrorValue { Code: "SR201" } && Names(holds.Root).FirstOrDefault(n => !names.Contains(n) && table.Find(n) != null) is { } ofRows)
                    return No($"cannot group so: {how} ({string.Join(", ", names)}), and '{ofRows}' is a column of the rows: a condition of the rows is `where`, before `by`");
                if (v is ErrorValue e) return No($"cannot group so: `having {having}` of the group {string.Join(", ", results[r].Keys.Select(k => Format(k)))}: error {e.Code}: {e.Message}");
                if (v is not BoolValue b) return No($"cannot group so: the condition after `having` must come to true or false, but it is {Kind(v)}");
                if (b.B) kept.Add(results[r]);
            }
            results = kept;
        }
        // (What `sort` says that is none of what is shown, `sort count() desc`, `sort max(時刻)`, `sort 最後 - 最初`: worked
        // out for each group, as `show` would, and sorted by; of the names shown alone, of what is shown of the group. As a
        // formula of `by` is; a name is the formula of what it shows, one way. DESIGN.md §11.341.)
        var sortedBy = new List<Dictionary<Value[], Value>>();
        var by = new List<(int At, bool Desc)>();
        bool inOrder = sort == null && top == null && keyed.Count > 0
            && (BookParser.HasWindow(keyed[0].Formula.Text) || results.Select(r => r.Keys[0]).FirstOrDefault(k => k is not (EmptyValue or ErrorValue)) is DateValue or DateTimeValue or MonthValue);
        if (sort != null)
            foreach (var part in TopLevelParts(sort).Where(p => p.Length > 0))
            {
                var m = Regex.Match(part, @"^(.*?)(?:\s+(asc|desc))?$");
                if (m.Groups[2].Value == "asc") return No(ExprParser.NoAsc);
                string sorted = m.Groups[1].Value.Trim();
                int at = names.IndexOf(sorted);
                // (What a name shows, written as its formula: that column, worked out once.)
                static string Bare(string s) => Regex.Replace(s, @"\s+", "");
                if (at < 0) at = keyed.Select(k => k.Formula.Text).Concat(columns.Select(c => c.Formula.Text)).ToList().FindIndex(f => Bare(f) == Bare(sorted));
                if (at < 0)
                {
                    Formula f;
                    try { f = ExprParser.Parse(sorted); }
                    catch (SyntaxException e) { return No($"cannot sort by `{part}`: {e.Message} (sort takes what is shown, by its name or its formula, or a formula of each group, as `show` does: sort count() desc; with desc for the largest first)"); }
                    var values = new Dictionary<Value[], Value>(ReferenceEqualityComparer.Instance);
                    if (Aggregate(f.Root) == null && Names(f.Root).All(names.Contains))
                    {
                        // (Of the names shown alone, `sort 最後 - 最初 desc`: of what is shown of each group, as `having` reads it.)
                        var shownOf = new TableData(new TableDecl(table.Name, table.Decl.At)) { RowCount = results.Count };
                        for (int c = 0; c < names.Count; c++)
                        {
                            var cells = new CellStore(results.Count);
                            for (int r = 0; r < results.Count; r++) cells.Set(r, c < keyed.Count ? results[r].Keys[c] : results[r].Values[c - keyed.Count]);
                            shownOf.Columns.Add(new Column(names[c], ColumnKind.Data) { Cells = cells, Calc = table.Rows });
                        }
                        for (int r = 0; r < results.Count; r++) values[results[r].Keys] = Eval(f.Root, new Ctx(shownOf, r, null, f, null));
                    }
                    else foreach (var r in results) values[r.Keys] = OfGroup(f, r.Keys, r.Values, rowsOf[r.Keys]);
                    // (A column of the rows, `sort ms`: one in each row, none of the group.)
                    if (Lexer.IsName(sorted) && table.Find(sorted) != null)
                        return No($"cannot sort by `{part}`: '{sorted}' is a column of the rows, one in each, and the groups are sorted by what is shown ({string.Join(", ", names)}) or by a formula of each group: sort max({sorted}) desc");
                    if (values.Values.FirstOrDefault(v => v is ErrorValue { Propagated: false }) is ErrorValue failed)
                        return No($"cannot sort by `{part}`: error {failed.Code}: {failed.Message} (sort takes what is shown ({string.Join(", ", names)}), by its name or its formula, or a formula of each group, as `show` does)");
                    sortedBy.Add(values);
                    at = names.Count + sortedBy.Count - 1;
                }
                by.Add((at, m.Groups[2].Value == "desc"));
            }
        // (Groups by a day, a time, a month or a run of rows, without a `sort` or a `top`: in the order of those, as a pivot
        // of `rows 日 = 時刻.date` lists them. By how many rows each had, the days of a page stood 11-10, 11-13, 11-11:
        // nobody wants the days of a log so. With `top`, the largest are asked for. DESIGN.md §11.133.)
        else if (inOrder) by.Add((0, false));
        else by.Add((keyed.Count + largest, true));
        Value Of((Value[] Keys, Value[] Values) r, int at) => at < keyed.Count ? r.Keys[at] : at < names.Count ? r.Values[at - keyed.Count] : sortedBy[at - names.Count][r.Keys];
        int Compare((Value[] Keys, Value[] Values) a, (Value[] Keys, Value[] Values) b)
        {
            foreach (var (at, desc) in by)
            {
                Value x = Of(a, at), y = Of(b, at);
                bool noX = x is EmptyValue or ErrorValue, noY = y is EmptyValue or ErrorValue;
                if (noX != noY) return noX ? 1 : -1;
                int c = noX ? 0 : Order(x, y) ?? 0;
                if (c != 0) return desc ? -c : c;
            }
            return 0;
        }
        results = [.. results.Order(Comparer<(Value[] Keys, Value[] Values)>.Create(Compare))];
        // (Of groups that run by steps: those of the pivot, chosen and put in order there.)
        if (stepped != null)
        {
            var from = names.Select(n => stepped.Find(n)!).ToList();
            foreach (var c in from) Note(stepped, c);
            results = [.. Listed(stepped).Select(r => from.Select(c => GetCell(stepped, r, c)).ToArray()).Select(cells => (cells[..keyed.Count], cells[keyed.Count..]))];
            all = beforeHaving;
            // (Without steps and without a `sort`: listed as any groups are, the largest first.)
            if (every) inOrder = sort == null && top == null;
            else if (sort == null) results = [.. results.Order(Comparer<(Value[] Keys, Value[] Values)>.Create(Compare))];
        }

        int shown = Math.Min(results.Count, top ?? maxRows);
        var (secrets, masked) = MaskOf(table);
        // (For a text that quotes it: a time and a length of time as the text says them. See Saying.)
        // (Under the name it is shown by, or the column its formula ends in: SecretNamed.)
        string Cell(Value v, string name, string formula) => v is ErrorValue e ? "#" + e.Code : into != null && Saying(v) is { } said ? said
            : secrets ? WithoutSecrets(Format(v), SecretName(name) != null ? name : NameSaid(formula)) : Format(v);
        var grid = new List<string[]>();
        grid.Add([.. keyed.Select(k => k.Name), .. columns.Select(c => c.Name)]);
        foreach (var (k, v) in results.Take(shown)) grid.Add([.. k.Select((x, i) => masked.Contains(keyed[i].Formula.Text) ? Masked : Cell(x, keyed[i].Name, keyed[i].Formula.Text)), .. v.Select((x, i) => ReadsMasked(columns[i].Formula.Text, x, table) ? Masked : Cell(x, columns[i].Name, columns[i].Formula.Text))]);
        var right = Enumerable.Range(0, grid[0].Length).Select(c => results.Take(shown).Select(r => c < keyed.Count ? r.Keys[c] : r.Values[c - keyed.Count]).FirstOrDefault(x => x is not EmptyValue) is NumberValue or SpanValue).ToArray();
        // (A column that says how long its cells are, `型 = left(shape(内容), 160)`, is shown so long.)
        var wide = keyed.Select(k => TextReport.MostWidth(k.Formula)).Concat(columns.Select(c => TextReport.MostWidth(c.Formula))).ToArray();
        var widths = Enumerable.Range(0, grid[0].Length).Select(c => grid.Max(row => TextReport.Width(TextReport.OneLine(row[c], wide[c])))).ToArray();
        if (into != null) (into.Rows, into.Right, into.Wide, into.More) = (grid, right, wide, results.Count - shown);
        var sb = new StringBuilder();
        // (The question said back as it is written, then what it came to.)
        sb.AppendLine($"{table.Name} show {string.Join(", ", asked)}{(condition.Length > 0 ? $" where {condition}" : "")}{aboutSaid} by {string.Join(", ", written)}{(having != null ? $" having {having}" : "")}{(sort != null ? $" sort {sort}" : "")}{(top is { } n ? $" top {n}" : "")}{(named != null ? $" as {named}" : "")} — {results.Count:#,0} groups{(having != null ? $" of {all:#,0}" : "")}"
            + (sort != null ? (shown < results.Count ? $", the first {shown:#,0} in this order" : "")
                : inOrder ? (shown < results.Count ? $", the first {shown:#,0} in the order of {keyed[0].Name}" : $", in the order of {keyed[0].Name}")
                : shown < results.Count ? $", the {shown:#,0} with the largest {columns[largest].Name}" : $", the largest {columns[largest].Name} first"));
        // (`by 月 = 時刻.month` of rows of more than one year: April of one year and of another are one group, and nothing
        // said so. Said, with what groups by the month of a year. Of `.day` over more than a month alike. §11.160.)
        foreach (var k in keyed)
        {
            if (Regex.Match(k.Formula.Text.Trim(), @"^([\p{L}_][\p{L}\p{Nd}_]*)\.(month|day)$") is not { Success: true } part || table.Find(part.Groups[1].Value) is not { } of) continue;
            DateTime? least = null, latest = null;
            foreach (int r in Listed(table))
            {
                DateTime? at = GetCell(table, r, of) switch { DateTimeValue t => t.T, DateValue d => d.D.ToDateTime(TimeOnly.MinValue), _ => null };
                if (at is not { } when) continue;
                if (least == null || when < least) least = when;
                if (latest == null || when > latest) latest = when;
            }
            if (least is not { } first || latest is not { } last) continue;
            if (part.Groups[2].Value == "month" && first.Year != last.Year)
                sb.AppendLine($"  (`{k.Formula.Text.Trim()}` is the month of any year: the rows of '{table.Name}' are of {first.Year} to {last.Year}, and the same month of each is one group. By the month of a year: `by {k.Name} = {part.Groups[1].Value}.yearMonth`)");
            else if (part.Groups[2].Value == "day" && (first.Year, first.Month) != (last.Year, last.Month))
                sb.AppendLine($"  (`{k.Formula.Text.Trim()}` is the day of any month: the rows of '{table.Name}' are of {first:yyyy-MM} to {last:yyyy-MM}, and the same day of each is one group. By the day itself: `by {k.Name} = {part.Groups[1].Value}.date`)");
        }
        // (A column grouped by that is empty on every row asked of: said. `by 時刻, 機器`, 機器 an `above(…)` whose pattern
        // no line over those 27 rows held, came back as groups of 時刻 with a blank beside each, and nothing said the
        // pattern had found nothing; another pattern filled it. As SR266 says of a column empty in a whole file. §11.165.)
        for (int i = 0; i < keyed.Count && results.Count > 0; i++)
            if (results.All(r => r.Keys[i] is EmptyValue))
            {
                var made = keyed[i].Formula.Text.Trim() == keyed[i].Name ? table.Find(keyed[i].Name)?.Decl?.Formula : keyed[i].Formula;
                // (A `find` that found nothing says which of the words of its format the rows do not hold: `find(first,
                // "source {}+")`, the `+` copied from a format of another text where a `+` is written, was empty on every
                // row, and nothing said the rows hold `source ` and no `+`. Soro-Lab r130, DESIGN.md §11.487.)
                string why = made == null ? "" : NoneFound(made, table, groups.Values.SelectMany(g => g.Rows)) is { } words ? $" {words}"
                    : Regex.IsMatch(made.Text, @"\b(?:above|match|bracket|rightOf|find)\(") ? $" It is `{made.Text.Trim()}`, which finds nothing on these rows: what they hold, or stand under, is written another way" : "";
                sb.AppendLine($"  (`{keyed[i].Name}` is empty on every row asked of here: it tells none of them apart.{why})");
            }
        if (NamedAsColumn(table, keyed.Concat(columns), condition.Length > 0) is { } shadowing) sb.AppendLine($"  ({shadowing})");
        if (shown == 0) return sb.ToString().TrimEnd();
        foreach (var row in grid)
            sb.AppendLine("  " + string.Join("  ", row.Select((cell, c) =>
            {
                var flat = TextReport.OneLine(cell, wide[c]);
                var pad = new string(' ', Math.Max(0, widths[c] - TextReport.Width(flat)));
                return right[c] ? pad + flat : flat + pad;
            })).TrimEnd());
        if (top == null && shown < results.Count) sb.AppendLine($"  … {results.Count - shown:#,0} more groups");
        Mistakes(sb, results.Take(shown).SelectMany(r => r.Values.Select((v, i) => (columns[i].Name, string.Join(", ", r.Keys.Select((k, at) => masked.Contains(keyed[at].Formula.Text) ? Masked : Cell(k, keyed[at].Name, keyed[at].Formula.Text))), v))));
        // (The same, as a pivot of the book: to keep what the question found, written as the book writes it. DESIGN.md §11.105.)
        // (Of the rows about moments: the pivot's `where` ends with the `around` as the question says it, as any `where`
        // may. It was a table of those rows with `around` a line under it, and a pivot of that table: a pivot's `where`
        // had no `around`. DESIGN.md §11.143, §11.298.)
        sb.AppendLine("In the book, as a pivot:");
        string pivot = named ?? $"{table.Name}_by_{string.Join("_", keyed.Select(k => k.Name))}";
        sb.AppendLine($"  pivot {pivot} from {table.Name}");
        if ($"{condition} {aboutSaid?.Trim()}".Trim() is { Length: > 0 } narrowing) sb.AppendLine($"    where {narrowing}");
        // (A key named other than it is written, `実行.jobId` as jobId: by its name, `rows jobId = 実行.jobId`.)
        // (Runs the question gave no name: none in the pivot either, where they tell the rows apart and are no column.)
        sb.AppendLine($"    rows {string.Join(", ", keyed.Select((k, i) => (k.Name == k.Formula.Text.Trim() ? k.Name
            : k.Formula.Text.TrimStart().StartsWith("runs(", StringComparison.Ordinal) && !Regex.IsMatch(keys[i], @"^\s*[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)") ? k.Formula.Text.Trim()
            : $"{k.Name} = {k.Formula.Text.Trim()}") + (BookParser.EveryOf(written[i]).Every is { } step ? $" every {step}" : "")))}");
        foreach (var (name, formula) in columns) sb.AppendLine($"    col {name} = {formula.Text}");
        // (The groups `having` keeps: a table of the pivot's rows, which chooses them, then puts them in order.)
        // (One that asks of the group's rows, `having count() > 30`: a column of the pivot, which the table chooses by.)
        if (having != null)
        {
            string by0 = having;
            if (ExprParserOrNull(having) is { } asks && Aggregate(asks) != null)
            {
                by0 = "kept";
                while (names.Contains(by0)) by0 += "_";
                sb.AppendLine($"    col {by0} = {having}");
            }
            sb.AppendLine($"  table {pivot}_having from {pivot}");
            sb.AppendLine($"    where {by0}");
        }
        sb.AppendLine($"    sort {sort ?? (inOrder ? keyed[0].Name : columns[largest].Name + " desc")}");
        if (top is { } most) sb.AppendLine($"    top {most}");
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// `order by` and `limit N` of SQL in a question, after its table, a condition or a `sort` (not among what `show`
    /// lists, where a column may be named so): how Soro writes them. Null: neither is written.
    /// </summary>
    static string? AsSqlOrders(string text) =>
        Regex.Match(Lexer.WithoutTexts(text), @"^\s*[\p{L}_][\p{L}\p{Nd}_]*\b.*?(?<!\bshow\s+|,\s*|\bby\s+)\b(?<w>order\s+by\b|limit\s+\d+\s*$)", RegexOptions.IgnoreCase | RegexOptions.Singleline) is not { Success: true } sql ? null
            : char.ToLowerInvariant(sql.Groups["w"].Value[0]) == 'o'
                ? $"cannot read '{text}': `order by` is not Soro: write `sort A desc` (and `top N` for so many): TABLE where … sort A desc top 10"
                : $"cannot read '{text}': `limit` is not Soro: write `top N`, after `sort`: TABLE sort A desc top 10";

    /// <summary>
    /// What is wrong with how a question is written, found without the book's files (none read): null when it reads.
    /// Names are not looked up here (the columns of a file are known only from the file).
    /// </summary>
    public static string? Unreadable(string text)
    {
        // (Several with a `;` between: refused here when none of them reads; else each is answered or told, by Query.)
        if (Several(text) is { } several) return several.Select(Unreadable).ToList() is var apart && apart.All(bad => bad != null) ? apart[0] : null;
        if (AsSqlOrders(text) is { } sql) return sql;
        // (A claim, `check NAME` or `check EXPRESSION`: read as a page reads it, which says what is wrong with it. Claimed.)
        if (ClaimAsked.IsMatch(text) || SolveAsked.IsMatch(text)) return null;
        // (Formulas, and a question of rows after them: each. Which names are tables is not known here.)
        // (A second question is refused once the tables are known: Query. What it says of the first alone would be wrong.)
        var q = Question.Read(text);
        if (q.With(_ => true) is var (formulas, question, second))
        {
            if (second != null) return null;
            // (Refused here when none of them reads; else each is answered or told what is wrong with it, by Query.)
            var each = formulas.Append(question).Select(Unreadable).ToList();
            return each.All(bad => bad != null) ? each[0] : null;
        }
        // (The columns of a question, each a formula; then the question that is left.)
        if (q.Columns is var (onTable, added, rest, badCols))
        {
            return badCols ?? ColumnsWrong(added) ?? Unreadable(onTable + rest);
        }
        // (Any name may be a table's, here: the book says which are.)
        return WrongWritten(q, Lexer.IsName);
    }

    /// <summary>
    /// What is wrong with how a question is written, told by its parts with no file read; null when it reads. The one
    /// verdict on its writing: the check before the files are read (<see cref="Unreadable"/>), what answers it (Asked)
    /// and what quotes it in a page (QuotedText) all ask it, so none of them says of the same words what another
    /// does not. (Each had its own: a way of writing it one of them was taught, the check before the files refused or
    /// let through, and what the book says of `top` before a condition, of a `sort … asc`, of `lines 3..5`, was never
    /// heard through the MCP server, where the check answered first with "unexpected 'top'". DESIGN.md §11.470.)
    /// <paramref name="isTable"/>: whether a name is a table's. A part whose table is none is not that part, and the
    /// question is read as what comes next, at last as a formula.
    /// </summary>
    static string? WrongWritten(Question q, Func<string, bool> isTable)
    {
        string text = q.Text;
        static string? Try(string what, string formula)
        {
            try { ExprParser.Parse(formula); return null; }
            catch (SyntaxException e) { return $"cannot read {what}: {e.Message}{(what == "the condition" ? OutOfOrder(e) : "")}"; }
        }
        // (The window as `Window` reads it: `within 30s`, `before 10s after 3min`, each length a formula.)
        static string? TryWindow(string said, string word, string table = "TABLE") =>
            WhereAfter(said) != null ? $"`where` comes before `{word}`, as it narrows the table looked in: TABLE where CONDITION {word} …"
            : word == "marked" && said.All(char.IsAsciiDigit) ? MarkedHow(table, said)
            : Regex.IsMatch(said, @"\srows?\b") ? InRowsAsked("this", said)
            : WindowSaid.Match(said.Trim()) is not { Success: true } m ? $"cannot read the window: {WindowHow}"
            : new[] { "both", "before", "after" }.Select(g => m.Groups[g]).Where(g => g.Success).Select(g => Try("the length", g.Value)).FirstOrDefault(bad => bad != null);
        static string? TryWhere(string? where) => where != null ? Try("the condition", where) : null;
        // (The moments and the window of `around`, as About reads them: as `around` in a formula (ExprParser.Around), with
        // `(ジョブ where 終了 is empty).開始` among the moments. This check did not know of those, and refused through the
        // MCP server what the guide wrote. The window first, for what it says of a `where` after it. DESIGN.md §11.143, §11.350.)
        static string? TryAround(string moments, string window)
        {
            if (window.Length == 0) return $"after the moments, {WindowHow}: TABLE around 2026-11-12 14:53:22 within 30s";
            if (TryWindow(window, "around") is { } badWindow) return badWindow;
            return InRowsAsked(moments, window);
        }
        static string? InRowsAsked(string moments, string window)
        {
            try { ExprParser.Around($"around {moments.Trim()} {window.Trim()}"); return null; }
            catch (SyntaxException e) { return e.Message; }
        }
        if (q.Dotted is { } dotted) return $"from one line to another is written with `to`: … lines {dotted.Groups[1].Value} to {dotted.Groups[2].Value}";
        if (q.Place is { } place && isTable(place.Groups[1].Value) || q.Overview is { } overview && isTable(overview.Groups[1].Value)) return null;
        // (In the order the question is read in: one that groups, of the rows about moments too, before those rows listed.)
        if (q.Groups is var (grouped, shown, condition, keys, _, wrong, _, about, having, _) && isTable(grouped))
        {
            if (wrong != null) return wrong;
            if (condition.Length > 0 && Try("the condition", condition) is { } badWhere) return badWhere;
            if (having != null && Try("the condition after `having`", having) is { } badHaving) return badHaving;
            foreach (var item in keys.Select(k => BookParser.EveryOf(k).Key).Concat(shown))
            {
                var formula = Regex.Match(item, @"^[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)\s*(.+)$") is { Success: true } named ? named.Groups[1].Value : item;
                if (Try($"`{item}`", formula) is { } bad) return bad;
            }
            return about is var (moments, window) ? TryAround(moments, window) : null;
        }
        if (q.About is var (aroundOf, aroundShow, aroundWhere, aroundMoments, aroundWindow) && isTable(aroundOf))
            return TryWhere(aroundWhere) ?? OrderAfter("around", aroundOf, aroundMoments, aroundWindow, Rows(aroundOf, aroundShow, aroundWhere))
                // (`… around X within 1s show 時刻, 内容`: what to show comes first, said with the question as it is written so.)
                ?? ShowFirst(aroundOf, $"around {aroundMoments.Trim()} {aroundWindow.Trim()}") ?? TryAround(aroundMoments, aroundWindow);
        if (q.Marked is var (markedOf, _, markedWhere, markedWindow) && isTable(markedOf))
            return TryWhere(markedWhere) ?? (markedWindow != null ? ShowFirst(markedOf, "marked " + markedWindow) ?? OrderAfter("marked", markedOf, null, markedWindow) ?? TryWindow(markedWindow, "marked", markedOf) : null);
        if (TopEarly(q, isTable) is { } early) return early;
        if (q.Rows is var (listed, show, where))
        {
            // (Of no table: what the book says of the name, or of the words as a formula.)
            if (!isTable(listed)) return null;
            // (What the table has for columns, the book knows: `show unit price` may name one. That one is missing, and
            // that the order is said upward, are told of the words alone.)
            if (show != null && TopLevelParts(show).Any(part => part.Trim().Length == 0)) return ShowMissing(listed);
            if (TryWhere(where) is { } badRows) return badRows;
            return q.Ordered.Sort is { } sort && TopLevelParts(sort).Any(part => Regex.IsMatch(part, @"\s+asc$")) ? ExprParser.NoAsc : null;
        }
        // (Several with commas between them, as Asked answers them: each read. One of them that cannot be read is said
        // by what is wrong with it: of the whole it was "unexpected ','", the comma after the first, and what the one
        // was told, how it is written, was lost. Soro-Lab r60, DESIGN.md §11.294.)
        if (Try($"'{text}'", text) is { } unread)
        {
            if (BookParser.SplitOutside(text, ',') is not { Count: > 1 } several || several.Any(p => p.Trim().Length == 0) || Regex.IsMatch(text, @"\d,\d")) return unread;
            // (A claim among them is read as a page reads it, by Asked.)
            var each = several.Select(p => ClaimAsked.IsMatch(p) ? null : Try($"'{p.Trim()}'", p.Trim())).ToList();
            // (Some of them read: those are answered, and each of the others is told under itself what is wrong with it,
            // by Asked. Refused whole for the first of them, three of nine badly written were three more calls.)
            return each.All(bad => bad != null) ? unread : null;
        }
        return null;
    }


    /// <summary>
    /// A name a question uses that its table does not have, found from the book alone (none of its files read): of a
    /// table read from a text by a pattern, and of tables made from such, every column is known from the book. Null when
    /// every name is known, or the table's columns are known only from its files.
    /// </summary>
    public static string? UnknownNames(string bookText, string query)
    {
        if (Several(query) is { } several) return several.Select(one => UnknownNames(bookText, one)).ToList() is var apart && apart.All(bad => bad != null) ? apart[0] : null;
        var asking = Question.AsRead(query);
        if (asking.With(_ => true) is var (before, question, _) && before.Count > 0) return UnknownNames(bookText, question);
        // (A question with columns of its own: its names are known once the book has those columns.)
        if (asking.Columns != null) return null;
        BookDecl decl;
        try { decl = BookParser.Parse(bookText, []); } catch (Exception) { return null; }
        query = query.Trim();
        var first = Regex.Match(query, @"^([\p{L}_][\p{L}\p{Nd}_]*)");
        if (!first.Success || decl.Tables.FirstOrDefault(t => t.Name == first.Value) is not { } table) return null;

        HashSet<string>? Known(TableDecl t, int depth)
        {
            if (depth > 8 || t.IsPivot || t.Parts.Count > 0 || t.Joins.Count > 0) return null;
            HashSet<string>? names;
            if (t.SourceFile != null) names = t.Pattern != null ? [.. PatternRows.Names(t.Pattern, t.Rest)] : null;
            else if (t.SourceTable != null && decl.Tables.FirstOrDefault(s => s.Name == t.SourceTable) is { } source) names = Known(source, depth + 1);
            else return null;
            // (Not what a pair or a pivot has a table calculate for it, by names nobody writes (`稼働_停止`); of a pair
            // itself, its two ends by the names it gives them (`開始`, `停止`), as the book reads them in a condition of
            // the pair. The question was refused for `稼働 where 停止 is empty`, which the book wrote, and listed the
            // hidden columns of every pair and pivot of the source. Soro-Lab r75.)
            names?.UnionWith(t.Cols.Where(c => c.For == null).Select(c => c.Name));
            if (names != null && t.IsPair)
                names.UnionWith(decl.Tables.SelectMany(s => s.Cols).Where(c => c.For == t.Name && c.As != null).Select(c => c.As!));
            return names;
        }
        if (Known(table, 0) is not { } columns) return null;
        // (`at`: where a row is written, in a condition as `show at` shows it.)
        var other = new HashSet<string>(decl.Values.Select(v => v.Name).Concat(decl.Tables.Select(t => t.Name)).Concat(decl.Fits.Select(f => f.Name))) { "empty", "true", "false", "at" };
        var known = new Dictionary<TableDecl, HashSet<string>?> { [table] = columns };
        bool Has(TableDecl? t, string name)
        {
            if (t == null || other.Contains(name) || BookParser.Worked(name)) return true;
            if (!known.TryGetValue(t, out var its)) known[t] = its = Known(t, 0);
            return its == null || its.Contains(name);
        }

        // The first name its rows do not have, and the table of those rows. Each name is held against the rows it is read
        // of: `of`, the rows gone over (those of the question; within an aggregate, those of the table it names), and after
        // `this.`, the row that asks (`asking`; null: none known). Every name of a question was held against the columns
        // of its own table: `this` alone, and a column of another table an aggregate of the condition goes over
        // (`logs where any(実行 where 拒否数 > 0)`), were refused before the book was asked, as no column. Soro-Lab r100,
        // DESIGN.md §11.390. (`here`: the row an aggregate written here is asked by.)
        (TableDecl Of, string Name)? Missing(Expr? e, TableDecl? of, TableDecl? asking, TableDecl? here)
        {
            switch (e)
            {
                case PathExpr { Segs: [NameSeg { Name: This }, ..] } own:
                    return own.Segs.Count > 1 && own.Segs[1] is NameSeg { Name: not This and var its } && !Has(asking, its) ? (asking!, its) : null;
                case PathExpr p:
                    if (p.Segs[0] is NameSeg { Name: var head } && !Has(of, head)) return (of!, head);
                    foreach (var key in p.Segs.OfType<IndexSeg>().SelectMany(i => i.Keys))
                        if (Missing(key, of, asking, here) is { } inKey) return inKey;
                    return null;
                case UnaryExpr u: return Missing(u.Operand, of, asking, here);
                case MemberExpr m: return Missing(m.Of, of, asking, here);
                case BinaryExpr b: return Missing(b.Left, of, asking, here) ?? Missing(b.Right, of, asking, here);
                case CallExpr c when c.IsAggregate || c.Name == ExprParser.RowsKept:
                    // (Of the rows of a table it names, `any(実行 where …)`, `max(実行.最初)`; else of those it stands among.)
                    string? named = c.OfTable ?? (c.Arg is PathExpr { Segs: [NameSeg first1, ..] } ? first1.Name : null);
                    // (The groups of a table, `T by K, count()`, named by their words, which no name of a table holds a blank
                    // as: read as they are, once the book is.)
                    if (named != null && named.Contains(' ')) return null;
                    var its1 = named == null ? null : decl.Tables.FirstOrDefault(t => t.Name == named);
                    var rows = its1 ?? of;
                    if (its1 == null && Missing(c.Arg, rows, here, rows) is { } inArg) return inArg;
                    if (Missing(c.Where, rows, here, rows) is { } inWhere) return inWhere;
                    foreach (var name in c.Sort == null ? c.By : [.. c.By, c.Sort])
                        if (!Has(rows, name)) return (rows!, name);
                    return null;
                case CallExpr c:
                    foreach (var a in c.Args)
                        if (Missing(a, of, asking, here) is { } inArgs) return inArgs;
                    return null;
                default: return null;
            }
        }

        // The formulas of the question: the condition, the keys and what is asked of a question that groups.
        // (`OfRow`: read of a row of the table, which an aggregate in it is asked by; what is shown of a group is not.)
        var formulas = new List<(string Text, bool OfRow)>();
        if (asking.Groups is var (_, what, condition, keys, _, _, _, _, _, _))
        {
            NamedInShow(what, keys, columns.Contains);
            if (condition.Length > 0) formulas.Add((condition, true));
            foreach (var item in keys.Select(k => BookParser.EveryOf(k).Key).Concat(what))
                formulas.Add((Regex.Match(item, @"^[\p{L}_][\p{L}\p{Nd}_]*\s*=(?!=)\s*(.+)$") is { Success: true } named ? named.Groups[1].Value : item, false));
        }
        else if (TopLevel(" " + asking.Ordered.Asked[first.Length..].Trim(), " where ") is >= 0 and var w)
            formulas.Add(((" " + asking.Ordered.Asked[first.Length..].Trim())[(w + 7)..], true));
        foreach (var (f, ofRow) in formulas)
        {
            Formula parsed;
            try { parsed = ExprParser.Parse(f); } catch (SyntaxException) { continue; }
            if (Missing(parsed.Root, table, null, ofRow ? table : null) is var (of, unknown))
            {
                // (A table made of this one that has it, as MadeOf says of the book calculated.)
                var having = decl.Tables.Where(t => t != of && (t.SourceTable == of.Name || t.Parts.Any(p => !p.IsFile && p.Source == of.Name)) && t.Cols.Any(c => c.Name == unknown)).Select(t => $"'{t.Name}'").ToList();
                return $"'{of.Name}' has no column '{unknown}' (columns: {string.Join(", ", known[of]!)})"
                    + (having.Count == 0 ? "" : $"; '{unknown}' is a column of {string.Join(", ", having)}, made of '{of.Name}': ask of {(having.Count == 1 ? "it" : "one of them")}");
            }
        }
        return null;
    }
}
