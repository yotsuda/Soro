using Soro.Syntax;

namespace Soro;

// `rows 日 = 時刻.date` in a pivot of a table that has a column `日` of its own (the day in the name of each file): the
// two are of one name and not the same. Out of an aggregate of the pivot, `日` (and `this.日`) is the row's day of
// `時刻.date`; within one, it is the column of each row gone over, the day of its file. `count(where 日 = this.日)` was
// 0 on every day but the day of the file, with nothing said (Soro-Lab r87, DESIGN.md §11.343). Not where the rows are
// the column itself (`rows 日`). SR297.
public sealed partial class Workbook
{
    void SayRowsNamedAsColumns()
    {
        foreach (var d in Decl.Tables.Where(d => d.IsPivot && d.PivotRowsMade.Count > 0))
        {
            if (d.SourceTable is not { } from || !_tables.TryGetValue(from, out var source)) continue;
            foreach (var made in d.PivotRowsMade)
            {
                // (Its name as written, `日`: the column it makes in the source is `日別_日`, ColDecl.As.)
                string named = made.As ?? made.Name;
                if (named.StartsWith('_') || made.Formula is not { } formula) continue;
                var column = source.Columns.FirstOrDefault(c => c.Name == named && c.Decl?.For == null);
                if (column == null) continue;
                // (Made of that very column, `rows 内容 = firstLine(内容)`, `rows 時刻 = floor(時刻, 5min)`: the same thing put
                // another way, as a pivot may name it. LogReadingTests.)
                if (column.Decl?.Formula is { } own && own.Text.Trim() == formula.Text.Trim() || Names(formula.Root).Contains(named)) continue;
                lock (_said) _said.Add((made.At, 0, new Diagnostic("SR297", Severity.Warning,
                    $"`rows {named} = {formula.Text.Trim()}` names the rows of '{d.Name}' as '{from}' names a column of its own, and the two are not the same: "
                    + $"within an aggregate of '{d.Name}' (`count(where {named} = …)`, `min({named})`), '{named}' is that column of each row of '{from}', and out of one (`{named}`, `this.{named}`) the value of `{formula.Text.Trim()}` the row of '{d.Name}' is. "
                    + $"Name the rows otherwise (`rows {named}2 = {formula.Text.Trim()}`), or by the column, `rows {named}`", 0)));
            }
        }
    }
}
