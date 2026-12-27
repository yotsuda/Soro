using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // ---- the units of the book (DESIGN.md §11.489) ----
    //
    // A unit is a name of the book, as a table and a value are: said before it is written. Soro knows the SI's units
    // with their prefixes, the litre and the words of time (UnitKnown); any other is said at the margin, `unit 円`,
    // and with how many of another one of it is where that is so, `unit 人月 = 20人日`, which `in` then turns by.
    //
    // It was any name: `col 手数料 : 園` beside `: 円` was a second unit and said nothing until the two met in a sum,
    // and what was written for a type that is none (`: level`, `: integer`, `: string`) was a unit of that name, its
    // column numbers of it.
    //
    // Where one is written: after a number (`450万円`), after `in` (`工数 in 人日`), as a column's type (`: 円/人日`).
    // The first two are looked for with the names of a formula, before a row is read (WrongName): the formula comes
    // to that on every row. The units the book says are a fact a unit that read them notes, as the calendar is: a
    // `unit` line written or taken away makes what was worked out by them again.

    string? _unitsSaid;

    /// <summary>The units as the book says them: what a cell that read them was worked out by (a fact, noted as one).</summary>
    string UnitsSaid() => _unitsSaid ??= string.Join('\u001f', Decl.Units.Values.OrderBy(u => u.Name, StringComparer.Ordinal)
        .Select(u => u.Of == null ? u.Name : $"{u.Name}={u.Times!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}{u.Of}"));

    void NoteUnits()
    {
        if (_making is { } noting) noting.Read(Fact(FactKey.UnitsSaid, "", UnitsSaid()), false);
    }

    /// <summary>The first unit a unit is made of that neither Soro knows nor the book says, or null.</summary>
    public string? Unsaid(Unit unit)
    {
        foreach (var (name, _) in unit.Parts)
            if (!UnitKnown(name) && !Decl.Units.ContainsKey(name)) return name;
        return null;
    }

    static bool OfTheBook(Unit unit)
    {
        foreach (var (name, _) in unit.Parts)
            if (!UnitKnown(name)) return true;
        return false;
    }

    /// <summary>Said after a unit nobody has said: the line that says it, the one that may have been meant, and the units the book has.</summary>
    internal string UnitHow(string name, string? saying = null)
    {
        // (Not the unit whose own line writes it: `unit 人月 = 20人日` was asked whether 人月 was meant.)
        string meant = Meant(name, Decl.Units.Keys.Where(k => k != saying));
        string has = Decl.Units.Count == 0 ? "" : $" (the book's units: {string.Join(", ", Decl.Units.Keys.Take(12))}{(Decl.Units.Count > 12 ? ", …" : "")})";
        return $"{meant}{(meant.Length == 0 ? "." : "")} A unit of the book's own is said at the margin, `unit {name}`{has}; Soro knows the SI's units with their prefixes, the litre and s, ms, min, h, d";
    }

    // What is said of the `unit` lines themselves, when the tables are known: a name a table has, a unit made of one
    // nobody has said, units said by one another in a ring.
    void CheckUnits()
    {
        foreach (var u in Decl.Units.Values)
        {
            if (_tables.ContainsKey(u.Name))
                Error("SR202", $"'{u.Name}' is a table and a unit: after `:` it could be either (the rows of the table, a number of the unit). Give one of them another name", u.At);
            if (u.Of == null) continue;
            if (Unsaid(u.Of) is { } unsaid) Error("SR201", $"unknown unit '{unsaid}' in `{u.At.Text.Trim()}`{UnitHow(unsaid, u.Name)}", u.At);
            else
                try
                {
                    if (Based(Unit.Of(u.Name)) == null) Error("SR305", $"the unit '{u.Name}' is said by itself, through the units it is so many of: one of them is a unit of its own (`unit NAME`)", u.At);
                }
                catch (OverflowException) { Error("SR304", $"the unit '{u.Name}' is too many of the units it is said by for a number (`{u.At.Text.Trim()}`, and what {u.Of} is so many of)", u.At); }
        }
    }

    // The units a formula writes: after a number, and after `in`.
    static void UnitsWritten(Expr? e, ref List<(Unit Unit, Expr At)>? into)
    {
        if (e == null || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) return;
        switch (e)
        {
            case NumberLit { Unit: { IsNone: false, IsAny: false } unit } n: (into ??= []).Add((unit, n)); return;
            case UnaryExpr u: UnitsWritten(u.Operand, ref into); return;
            case MemberExpr m: UnitsWritten(m.Of, ref into); return;
            case BinaryExpr b: UnitsWritten(b.Left, ref into); UnitsWritten(b.Right, ref into); return;
            case PathExpr p:
                foreach (var seg in p.Segs)
                    if (seg is IndexSeg index)
                        foreach (var key in index.Keys) UnitsWritten(key, ref into);
                return;
            case CallExpr c:
                if (c is { Name: "in", Args: [_, TextLit to] } && to.Value != "%" && Unit.TryParse(to.Value, out var target)) (into ??= []).Add((target, to));
                foreach (var a in c.Args) UnitsWritten(a, ref into);
                UnitsWritten(c.Arg, ref into);
                UnitsWritten(c.Where, ref into);
                UnitsWritten(c.Last, ref into);
                if (c.ByOf != null)
                    foreach (var of in c.ByOf) UnitsWritten(of, ref into);
                return;
        }
    }

    /// <summary>The error of a formula that writes a unit nobody has said, whatever row it is worked out for; null when there is none.</summary>
    ErrorValue? UnitWrong(Expr root, Ctx ctx)
    {
        List<(Unit Unit, Expr At)>? written = null;
        UnitsWritten(root, ref written);
        if (written == null) return null;
        ErrorValue? wrong = null;
        bool own = false;
        foreach (var (unit, at) in written)
        {
            // (`id in 失敗`, a table where a unit is written: said where it is worked out, with how that is asked.)
            if (!OfTheBook(unit) || at is TextLit { Value: var name } && _tables.ContainsKey(name)) continue;
            own = true;
            // (After `in` the unit is all that is written there: it was "unknown unit 'ドル' in 'ドル'".)
            if (wrong == null && Unsaid(unit) is { } unsaid)
                wrong = Err("SR201", $"unknown unit '{unsaid}'{(ctx.Formula.Slice(at) is var where && where != unsaid ? $" in '{where}'" : "")}{UnitHow(unsaid)}");
        }
        if (own) NoteUnits();
        return wrong;
    }

    // Of a number of one unit asked for in another that is not of its kind: what to say at the margin, where one of the
    // two is the book's own (how many of the other it is can be said there), else that they are two kinds.
    string NotOfAKind(string said, Unit from, Unit to, string toWritten)
    {
        // (Of the units only one of the two is made of: what both have is not what keeps them apart. And the line said is
        // of the two units asked about: it was `unit 円 = 20人日` whatever they were. DESIGN.md §11.504.)
        var here = from.Parts.Select(p => p.Name).ToList();
        var there = to.Parts.Select(p => p.Name).ToList();
        string? own = here.Except(there).Concat(there.Except(here)).FirstOrDefault(n => Decl.Units.GetValueOrDefault(n) is { Of: null });
        if (own == null) return $"'{said}' is in {from}, which is not of the kind of {toWritten}";
        var others = (here.Contains(own) ? there.Except(here) : here.Except(there)).ToList();
        string other = others.Count == 1 ? others[0] : "<another unit>";
        return $"'{said}' is in {from}, and the book does not say how many {toWritten} that is: '{own}' is a unit of its own kind. Where one {own} is so many {other}, say so at the margin (unit {own} = <how many>{other}); else write the factor, {said} / 1{from} * <how many>{toWritten}";
    }
}
