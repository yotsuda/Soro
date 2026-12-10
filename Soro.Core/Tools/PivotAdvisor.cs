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
/// be changed: the book says in a comment what was chosen and why.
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
            plain.Append("// ").AppendLine(Say($"The book of {name}. Soro made no pivot: {why}.", $"{name} の本。ピボットは作りませんでした: {whyJapanese}。"));
            plain.Append("// ").AppendLine(Say("Write calculated columns (col NAME = FORMULA) and checks under the table, and a pivot once there is a column to group the rows by.",
                "表の下に、計算する列（col 名前 = 式）や検算を書き足せます。行をまとめる列ができたら、ピボットも書けます。"));
            plain.AppendLine($"book {System.IO.Path.GetFileNameWithoutExtension(path).Replace('\n', ' ')}");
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
        bool askedDate = asked != null && asked.Kind is "date" or "month" or "datetime";
        var measure = asked != null && Numbers(asked) ? asked : measures.FirstOrDefault(s => Says(s.Name, Amounts)) ?? measures.LastOrDefault();

        // What names the rows: a column of text, or of whole numbers that number something, with few different values that come again.
        bool Names(Seen s) => s != measure && (s.Kind is "text" or "true/false" || s.Kind == "number" && s.Whole && !Numbers(s))
            && s.Distinct >= 2 && s.Distinct <= 50 && s.Distinct * 2 <= s.Filled;
        var names = seen.Where(Names).OrderByDescending(s => s.Distinct).ToList();
        var date = askedDate ? asked : seen.FirstOrDefault(s => s.Kind == "date") ?? seen.FirstOrDefault(s => s.Kind == "month") ?? seen.FirstOrDefault(s => s.Kind == "datetime");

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
        string? month = date == null ? null : date.Kind == "month" ? date.Name : date.Kind == "datetime" ? Fresh(Say("day", "日")) : Fresh(Say("month", "月"));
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
        var sb = new StringBuilder();
        sb.Append("// ").AppendLine(Say($"A pivot of {csv}, chosen by Soro from what its columns hold ({chosen}).", $"{csv} のピボット。Soro が列の中身から選んだもの（{chosen}）。"));
        sb.Append("// ").AppendLine(Say("It is a start: change `rows`, `cols` and `cell` to ask something else. The preview follows as you type.", "ここから変えていく: `rows`・`cols`・`cell` を書き換えると、別の集計になる。プレビューは打つそばから変わる。"));
        sb.AppendLine($"book {System.IO.Path.GetFileNameWithoutExtension(path).Replace('\n', ' ')}");
        sb.AppendLine();
        sb.AppendLine($"table {table} from {csv}");
        if (date != null && date.Kind != "month") sb.AppendLine($"  col {month} = {date.Name}.{(date.Kind == "datetime" ? "date" : "yearMonth")}");
        sb.AppendLine();
        sb.AppendLine($"pivot {pivot} from {table}");
        sb.AppendLine($"  rows {rowsBy}");
        if (across != null)
        {
            sb.AppendLine($"  cols {across}");
            sb.AppendLine($"  cell {what}");
            sb.AppendLine($"  col {total} = {what}");
            sb.AppendLine($"  total cell, {total}");
        }
        else
        {
            sb.AppendLine($"  col {total} = {what}");
            sb.AppendLine($"  total {total}");
        }
        // The pivot loses nothing: its total is the file's.
        sb.AppendLine();
        // (Rows are counted by a column that every row has a value in; with none such, the check is left out.)
        var every = seen.FirstOrDefault(s => s.Empty == 0);
        if (measure != null) sb.AppendLine($"check sum({pivot}.{total}) = sum({table}.{(measure.Empty > 0 ? $"{measure.Name} ?? 0" : measure.Name)})");
        else if (every != null) sb.AppendLine($"check sum({pivot}.{total}) = count({table}.{every.Name})");
        return new PivotAdvice(sb.ToString(), Say($"A pivot was made ({chosen}).", $"ピボットを作りました（{chosen}）。"));
    }
}
