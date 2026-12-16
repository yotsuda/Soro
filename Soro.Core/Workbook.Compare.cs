using Soro.Syntax;

namespace Soro;

// What a `compare` says of itself: how its rows agree, and what was held against what (DESIGN.md §11.248). The rows are
// paired where the table between it and its two tables is made (Workbook.Join), and its two columns are calculated
// there (`compared()`, `differing()` in Workbook.Eval).
public sealed partial class Workbook
{
    /// <summary>Of a compare, or a table made from one: what its two tables are held against each other by. Null: of no compare, or of one whose tables could not be put beside each other.</summary>
    public Compared? ComparedOf(TableData t)
    {
        for (var at = t; at != null; at = at.Source)
            if (at.Compares) return at.Compared;
        return null;
    }

    /// <summary>Of a compare, or a table made from one: the table between it and its two tables, which has every row of the two as they are paired, whatever a `where` keeps of them.</summary>
    internal static TableData? BetweenOf(TableData t)
    {
        for (var at = t; at != null; at = at.Source)
            if (at.Compares) return at;
        return null;
    }

    /// <summary>
    /// How the rows of a compare agree, in words: `2 the same, 2 differ (金額 1, 顧客 1, 日付 1), 3 only in 請求, 1 only in
    /// 入金`. Of every row of the two tables as they are paired: a `where` under the compare says which of them it lists,
    /// not which are held against each other. Empty: it has not the two columns.
    /// </summary>
    public string Agreement(TableData compare)
    {
        if (BetweenOf(compare) is not { } t || t.Find(BookParser.CompareState) is not { } state || t.Find(BookParser.CompareDiffers) is not { } differs) return "";
        var held = t.Compared;
        int same = 0, differ = 0, undecided = 0;
        var only = new List<(string Said, int Rows)>();
        var inColumn = new int[held?.Held.Count ?? 0];
        for (int r = 0; r < t.RowCount; r++)
        {
            switch (Read(t, r, state))
            {
                case TextValue { S: "same" }: same++; break;
                case TextValue { S: "differs" }:
                    differ++;
                    if (held != null && Read(t, r, differs) is TextValue { S: var names } && $", {names}, " is var among)
                        for (int i = 0; i < inColumn.Length; i++)
                            if (among.Contains($", {held.Held[i].Name}, ", StringComparison.Ordinal)) inColumn[i]++;
                    break;
                case TextValue { S: var alone } when alone.StartsWith("only in ", StringComparison.Ordinal):
                    int at = only.FindIndex(o => o.Said == alone);
                    if (at < 0) only.Add((alone, 1)); else only[at] = (alone, only[at].Rows + 1);
                    break;
                default: undecided++; break;
            }
        }
        var parts = new List<string> { $"{same:#,0} the same" };
        if (differ > 0)
        {
            var where = Enumerable.Range(0, inColumn.Length).Where(i => inColumn[i] > 0).Select(i => $"{held!.Held[i].Name} {inColumn[i]:#,0}").ToList();
            parts.Add($"{differ:#,0} differ{(where.Count > 0 ? $" ({string.Join(", ", where)})" : "")}");
        }
        // (The first table's first, as they are named on the line.)
        if (held != null) only = [.. only.OrderBy(o => o.Said == $"only in {held.LeftName}" ? 0 : 1)];
        parts.AddRange(only.Select(o => $"{o.Rows:#,0} {o.Said}"));
        if (undecided > 0) parts.Add($"{undecided:#,0} that could not be compared");
        return string.Join(", ", parts);
    }

    // `agree(COMPARE)`: whether every row of a compare is the same in its two tables. What the check a compare is asks
    // (BookParser.Finish): of every row as they are paired, not of those a `where` under it lists.
    Value Agree(CallExpr c)
    {
        if (c.Args is not [PathExpr { Segs: [NameSeg named] }] || !_tables.TryGetValue(named.Name, out var compare) || !compare.Decl.IsCompare)
            return Err("SR216", "agree(COMPARE): whether every row of a `compare` is the same in its two tables. A compare is a check of the book that says so itself");
        if (!compare.Built) return Unmade(compare);
        if (BetweenOf(compare) is not { } between || between.Find(BookParser.CompareState) is not { } state)
            return new ErrorValue("SR201", "the two tables could not be held against each other", Propagated: true);
        Note(between.Rows);
        bool all = true;
        for (int r = 0; r < between.RowCount; r++)
        {
            var v = Read(between, r, state);
            if (v is ErrorValue) return v;
            all &= v is TextValue { S: "same" };
        }
        return BoolValue.Of(all);
    }

    /// <summary>
    /// What a compare holds against what, and what it does not: `paired by 請求番号 = 番号; held against each other: 顧客,
    /// 金額 = 入金額 within 1円; not: 備考 (except); of 請求 alone: 担当`. Empty: of no compare.
    /// </summary>
    public string HeldSaid(TableData t)
    {
        if (ComparedOf(t) is not { } held) return "";
        TableDecl? decl = null;
        for (var at = t; at != null && decl == null; at = at.Source)
            if (at.Decl.IsCompare) decl = at.Decl;
        string Said((string Name, Column Left, Column Right, Formula? Near) h) =>
            (h.Left.Name == h.Right.Name ? h.Name : $"{h.Name} = {h.Right.Name}")
            + (h.Near != null && decl?.CompareSame.FirstOrDefault(s => ReferenceEquals(s.Near, h.Near))?.Within is { } within ? $" within {within}" : "");
        var parts = new List<string>();
        if (decl?.Joins is [{ } pairing]) parts.Add("paired by " + string.Join(", ", pairing.On.Select(o => o.Same ? o.Left : $"{o.Left} = {o.Right}")));
        parts.Add(held.Held.Count > 0 ? "held against each other: " + string.Join(", ", held.Held.Select(Said)) : "no column held against another: the two have none of one name (`same COLUMN = COLUMN_OF_THE_OTHER` names two)");
        if (held.Except.Count > 0) parts.Add($"not: {string.Join(", ", held.Except)} (`except`)");
        if (held.LeftOnly.Count > 0) parts.Add($"of {held.LeftName} alone: {string.Join(", ", held.LeftOnly)}");
        if (held.RightOnly.Count > 0) parts.Add($"of {held.RightName} alone: {string.Join(", ", held.RightOnly)}");
        return string.Join("; ", parts);
    }
}
