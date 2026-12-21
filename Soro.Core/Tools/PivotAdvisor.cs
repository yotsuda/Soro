using System.Text;
using Soro.Syntax;

namespace Soro;

/// <summary>
/// A book to start from for a CSV file: one pivot, chosen from what the file's columns hold.
/// <paramref name="Book"/> is null when the file has nothing to make one of; <paramref name="Message"/>
/// then says why, and else what was chosen.
/// </summary>
public sealed record PivotAdvice(string? Book, string Message);

/// <summary>
/// Chooses a pivot for a CSV file, as a person would at first sight of it: the rows are a column
/// of few names (a kind, a place, a person), the columns across are the months of a date (or a
/// second column of fewer names), and what is summed is a column of amounts. It is a start, to
/// be changed. With it, what else is plain to see at once: the months as a line, and the rows by another column of
/// names. The book says what it holds in its text (`about`), not in comments: it is shown in the preview (DESIGN.md §11.84).
/// </summary>
public static class PivotAdvisor
{
    /// <summary>The rows looked at: the first of the file. What a column holds is told by these.</summary>
    public const int Sample = 5000;

    // Counted: whole numbers that are every one of a run (1, 2, 3, …): they number the rows.
    sealed record Seen(string Name, string Kind, int Filled, int Distinct, bool Whole, int Empty, bool Counted);

    // Names that say "this is what is added up", and names that say "this numbers the rows".
    static readonly string[] Amounts = ["金額", "売上", "合計", "数量", "個数", "価格", "単価", "費用", "原価", "利益", "時間", "工数",
        "amount", "total", "sales", "revenue", "price", "cost", "profit", "qty", "quantity", "count", "value", "hours", "fee", "pay", "balance", "sum"];
    static readonly string[] Numbering = ["id", "no", "code", "番号", "コード", "年", "year", "zip", "郵便", "電話", "phone", "tel", "行"];

    // A text of the book under its `about` line: each line two spaces in (the empty ones empty).
    static string Indented(StringBuilder text) =>
        string.Concat(text.ToString().Replace("\r\n", "\n").Split('\n').SkipLast(1).Select(line => (line.Length == 0 ? "" : "  " + line) + "\n"));

    static bool Says(string name, string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <para><paramref name="by"/>: the column the reader chose (from its name in the file's grid, DESIGN.md §11.75): the
    /// rows grouped by it, or, of a column of amounts, it summed; a date's months down the rows. The rest is chosen as
    /// before. A column that cannot be written in a formula is not chosen: the pivot is chosen as if none were.</para>
    public static PivotAdvice For(string path, bool japanese = false, string? by = null)
    {
        var file = CsvFile.Open(JsonRows.Data(path));
        var (sheet, _) = file.Rows(0, Sample);
        var header = sheet.Header.Select(h => h.Trim()).ToList();
        var rows = sheet.Window(0, Sample).Select(r => r.Cells).ToList();
        string Say(string english, string japaneseText) => japanese ? japaneseText : english;
        // With nothing to recommend a pivot by, the book is made all the same: the table, and no pivot. The reader asked
        // for the book of the file; that there is no pivot to make is said in it, not put in the way of it.
        PivotAdvice Plain(string why, string whyJapanese, IReadOnlyList<string> added)
        {
            var name = System.IO.Path.GetFileName(path);
            // The table has the file's name when that is one a formula can write (as a table made in the preview has);
            // else it is "data".
            string own = System.IO.Path.GetFileNameWithoutExtension(path);
            string data = Lexer.IsName(own) && !header.Contains(own) ? own : Say("data", "データ");
            for (int n = 2; header.Contains(data); n++) data = Say("data", "データ") + n;
            var plain = new StringBuilder();
            plain.AppendLine($"book {Lexer.Literal(System.IO.Path.GetFileNameWithoutExtension(path).Replace('\n', ' '))}");
            plain.AppendLine();
            plain.AppendLine("about");
            var text = new StringBuilder();
            text.AppendLine(Say($"The table of **{name}**. No pivot was made: {why}.", $"**{name}** の表です。ピボットは作りませんでした: {whyJapanese}。"));
            text.AppendLine();
            text.AppendLine(Say("Under the table you can add a calculated column (`col NAME = FORMULA`) and a check (`check FORMULA`); once a column groups the rows, a pivot (`pivot NAME from " + data + "`).",
                "表の下に、計算する列（`col 名前 = 式`）や確かめ（`check 式`）を書き足せます。行をまとめる列ができたら、ピボット（`pivot 名前 from " + data + "`）も書けます。"));
            plain.Append(Indented(text));
            plain.AppendLine();
            plain.AppendLine($"table {data} from {name}");
            if (added.Count > 0) plain.AppendLine($"  total {string.Join(", ", added)}");
            return new PivotAdvice(plain.ToString(), Say($"A book was made with the table and no pivot: {why}.", $"表だけの本を作りました。ピボットはありません: {whyJapanese}。"));
        }
        if (rows.Count == 0) return Plain("the file has no rows yet", "行がまだありません", []);

        // What each column holds. Only a column whose name can be written in a formula, and is its own, can be used.
        var seen = new List<Seen>();
        for (int c = 0; c < header.Count; c++)
        {
            if (!Lexer.IsName(header[c]) || header.Count(h => h == header[c]) > 1) continue;
            var filled = rows.Select(r => c < r.Length ? r[c].Trim() : "").Where(t => t.Length > 0).ToList();
            if (filled.Count == 0) continue;
            var kinds = filled.GroupBy(Inspector.KindOf).OrderByDescending(g => g.Count()).ToList();
            // A column is of a kind when every cell of it is: a pivot over a column with a cell of another kind would not calculate.
            var kind = kinds.Count == 1 ? kinds[0].Key : "text";
            bool whole = kind == "number" && filled.All(t => Workbook.TryNumber(t, out var n) && n == decimal.Truncate(n));
            int distinct = filled.Distinct(StringComparer.Ordinal).Count();
            bool counted = false;
            if (whole && distinct == filled.Count && filled.Count > 2)
            {
                var numbers = filled.Select(t => { Workbook.TryNumber(t, out var n); return n; }).ToList();
                counted = numbers.Max() - numbers.Min() + 1 == filled.Count;
            }
            seen.Add(new Seen(header[c], kind, filled.Count, distinct, whole, rows.Count - filled.Count, counted));
        }
        var usable = header.Count(Lexer.IsName);
        if (seen.Count == 0)
            return usable == 0
                ? Plain("no column's name can be written in a formula (letters, digits and _ only): rename the columns first", "式に書ける名前の列がありません（文字・数字・_ だけ）。先に列の名前を直してください", [])
                : Plain("the file's columns are empty", "列が空です", []);

        // What is added up: a column of numbers that does not number the rows. One whose name says "amount" first; else the last.
        bool Numbers(Seen s) => s.Kind == "number" && !Says(s.Name, Numbering) && !s.Counted;
        var measures = seen.Where(Numbers).ToList();
        var asked = by == null ? null : seen.FirstOrDefault(s => s.Name == by.Trim());
        bool askedDate = asked != null && asked.Kind is "date" or "yearMonth" or "datetime";
        var measure = asked != null && Numbers(asked) ? asked : measures.FirstOrDefault(s => Says(s.Name, Amounts)) ?? measures.LastOrDefault();

        // What names the rows: a column of text, or of whole numbers that number something, with few different values that come again.
        bool Names(Seen s) => s != measure && (s.Kind is "text" or "true/false" || s.Kind == "number" && s.Whole && !Numbers(s))
            && s.Distinct >= 2 && s.Distinct <= 50 && s.Distinct * 2 <= s.Filled;
        var names = seen.Where(Names).OrderByDescending(s => s.Distinct).ToList();
        var date = askedDate ? asked : seen.FirstOrDefault(s => s.Kind == "date") ?? seen.FirstOrDefault(s => s.Kind == "yearMonth") ?? seen.FirstOrDefault(s => s.Kind == "datetime");

        var taken = new HashSet<string>(header, StringComparer.Ordinal);
        string Fresh(string name)
        {
            var free = name;
            for (int n = 2; !taken.Add(free); n++) free = name + n;
            return free;
        }
        string table = Fresh(Say("data", "データ")), pivot = Fresh(Say("summary", "集計")), total = Fresh(Say("total", "計"));

        // The months of a date go across (a date itself would make a column for every day); a column of months is used as it is.
        // (Of a day and a time, as a log has: its days.)
        string? month = date == null ? null : date.Kind == "yearMonth" ? date.Name : date.Kind == "datetime" ? Fresh(Say("day", "日")) : Fresh(Say("month", "月"));
        // (Asked for by the reader: down the rows, whatever it holds; a date chosen: its months down the rows.)
        var down = asked != null && asked != measure && !askedDate ? asked : askedDate ? null : names.FirstOrDefault();
        // Across: the months, when there is a date; else a second column of names, of few enough values to be columns.
        string? across = down != null && month != null ? month : down != null ? names.Where(s => s != down).LastOrDefault(s => s.Distinct <= 12)?.Name : null;
        string? rowsBy = down?.Name ?? month;
        if (rowsBy == null)
        {
            // Nothing to group the rows by (a file of a few rows, or one where no value comes again).
            return Plain("no column has few names that come again (a kind, a place, a person), and none is a date", "同じ値が繰り返し出る列（種類、場所、担当など）も、日付の列も無いためです", [.. measures.Where(s => s.Empty == 0).Select(s => s.Name)]);
        }

        // An empty cell of the column summed is nothing to add: said in the formula, so that the sum does not stop at it.
        string what = measure == null ? "count()" : $"sum({(measure.Empty > 0 ? $"{measure.Name} ?? 0" : measure.Name)})";
        string whatSaid = measure == null ? Say("the number of rows", "行の数") : Say($"the sum of {measure.Name}", $"{measure.Name} の合計");

        var csv = System.IO.Path.GetFileName(path);
        var chosen = across == null
            ? Say($"rows: {rowsBy}; in each: {whatSaid}", $"行: {rowsBy}、値: {whatSaid}")
            : Say($"rows: {rowsBy}; across: {across}; where they meet: {whatSaid}", $"行: {rowsBy}、列: {across}、値: {whatSaid}");
        // What else is plain to see at once (DESIGN.md §11.84): the pivot drawn; the months as a line, when the pivot's rows
        // are not they; the rows by another column of names, the one of fewest names left. Each a few lines, to be deleted.
        string Cap(string s) => s.Length > 0 && char.IsLower(s[0]) ? char.ToUpperInvariant(s[0]) + s[1..] : s;
        bool monthsDown = rowsBy == month;
        string chart = Fresh(monthsDown ? Say("trend", "推移") : Say(pivot + "Chart", pivot + "グラフ"));
        string? byMonth = month != null && !monthsDown ? Fresh(Say("by" + Cap(month), month + "別")) : null;
        string? trend = byMonth != null ? Fresh(Say("trend", "推移")) : null;
        var other = names.LastOrDefault(s => s != down && s.Name != across && s != asked);
        string? byOther = other != null ? Fresh(Say("by" + Cap(other.Name), other.Name + "別")) : null;
        var every = seen.FirstOrDefault(s => s.Empty == 0);
        string summed = measure == null ? "" : measure.Empty > 0 ? $"{measure.Name} ?? 0" : measure.Name;

        var sb = new StringBuilder();
        sb.AppendLine($"book {Lexer.Literal(System.IO.Path.GetFileNameWithoutExtension(path).Replace('\n', ' '))}");
        sb.AppendLine();
        // What the book holds, said where it is read (the preview shows the text first): what each part is, the figure the
        // file comes to, and how to change it. Short: it is read once, and then deleted or written over.
        sb.AppendLine("about");
        var md = new StringBuilder();
        md.AppendLine(Say($"Made by Soro from the columns of **{csv}**: a start, to be changed as you like. The preview follows as you type.",
            $"**{csv}** の列の中身から Soro が作った本です。ここから自由に変えてください。プレビューは打つそばから変わります。"));
        md.AppendLine();
        var said = new List<string>();
        if (measure != null || every != null)
            said.Add(measure != null
                ? Say($"{measure.Name} comes to **{{{{ sum({table}.{summed}) }}}}**" + (every != null ? $" in {{{{ count({table}.{every.Name}) }}}} rows." : "."),
                    $"{measure.Name} の合計は **{{{{ sum({table}.{summed}) }}}}**" + (every != null ? $"（{{{{ count({table}.{every.Name}) }}}} 行）。" : "。"))
                : Say($"**{{{{ count({table}.{every!.Name}) }}}}** rows.", $"**{{{{ count({table}.{every!.Name}) }}}}** 行あります。"));
        md.AppendLine(string.Join("\n", said));
        if (said.Count > 0) md.AppendLine();
        md.AppendLine(Say($"- **{pivot}**: {chosen}. Change `rows`, `across` and `cell` to ask something else; **{chart}** draws it.",
            $"- **{pivot}**: {chosen}。`rows`・`across`・`cell` を書き換えると別の集計になります。**{chart}** はその図です。"));
        if (byMonth != null) md.AppendLine(Say($"- **{byMonth}**: {whatSaid} for each {month}; **{trend}** draws it as a line.", $"- **{byMonth}**: {month}ごとの {whatSaid}。**{trend}** はその折れ線です。"));
        if (byOther != null) md.AppendLine(Say($"- **{byOther}**: {whatSaid} for each {other!.Name}.", $"- **{byOther}**: {other!.Name}ごとの {whatSaid}。"));
        md.AppendLine();
        md.AppendLine(Say("To add a calculated column, write `col NAME = FORMULA` under the table.", "計算する列は、表の下に `col 名前 = 式` と書き足します。"));
        sb.Append(Indented(md));
        sb.AppendLine();
        sb.AppendLine($"table {table} from {csv}");
        if (date != null && date.Kind != "yearMonth") sb.AppendLine($"  col {month} = {date.Name}.{(date.Kind == "datetime" ? "date" : "yearMonth")}");
        sb.AppendLine();
        sb.AppendLine($"pivot {pivot} from {table}");
        sb.AppendLine($"  rows {rowsBy}");
        if (across != null)
        {
            sb.AppendLine($"  across {across}");
            sb.AppendLine($"  cell {what}");
            sb.AppendLine($"  col {total} = {what}");
            sb.AppendLine($"  total cell, {total}");
        }
        else
        {
            sb.AppendLine($"  col {total} = {what}");
            sb.AppendLine($"  total {total}");
        }
        sb.AppendLine();
        // The pivot drawn: its rows along the bottom, its total up (a line, when the rows are months or days).
        sb.AppendLine($"chart {chart} from {pivot}");
        sb.AppendLine($"  kind {(monthsDown ? "line" : "bar")}");
        sb.AppendLine($"  y {total}");
        if (byMonth != null)
        {
            sb.AppendLine();
            sb.AppendLine($"pivot {byMonth} from {table}");
            sb.AppendLine($"  rows {month}");
            sb.AppendLine($"  col {total} = {what}");
            sb.AppendLine();
            sb.AppendLine($"chart {trend} from {byMonth}");
            sb.AppendLine("  kind line");
            sb.AppendLine($"  y {total}");
        }
        if (byOther != null)
        {
            sb.AppendLine();
            sb.AppendLine($"pivot {byOther} from {table}");
            sb.AppendLine($"  rows {other!.Name}");
            sb.AppendLine($"  col {total} = {what}");
            sb.AppendLine($"  total {total}");
        }
        // The pivot loses nothing: its total is the file's.
        // (Rows are counted by a column that every row has a value in; with none such, the check is left out.)
        sb.AppendLine();
        // (Called by what it says, where it is shown: DESIGN.md §11.88.)
        var holds = Say("the pivot's total is the file's", "ピボットの合計がファイルの合計と合う");
        if (measure != null) sb.AppendLine($"check \"{holds}\" sum({pivot}.{total}) = sum({table}.{summed})");
        else if (every != null) sb.AppendLine($"check \"{holds}\" sum({pivot}.{total}) = count({table}.{every.Name})");
        var more = new[] { chart, byMonth, trend, byOther }.OfType<string>();
        return new PivotAdvice(sb.ToString(), Say($"A pivot was made ({chosen}), with {string.Join(", ", more)}.", $"ピボットを作りました（{chosen}）。ほかに {string.Join("、", more)} も。"));
    }
}
