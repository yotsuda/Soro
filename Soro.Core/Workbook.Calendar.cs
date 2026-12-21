using Soro.Syntax;

namespace Soro;

public sealed partial class Workbook
{
    // ---- working days (DESIGN.md §11.247) ----
    //
    // One calendar a book: the days of the week that are off (`weekend Sat, Sun`, Saturday and Sunday when it is not said)
    // and the dates of a table (`holidays 祝日`). No holiday is guessed: without `holidays`, every day but the weekend works.
    // `workday(日付, 3)` is the third working day after the date (before it, of -3), the date itself not counted, as
    // Excel's WORKDAY; `workdays(開始, 終了)` how many working days there are from the one to the other, both counted, as
    // NETWORKDAYS (less than nought when the end is before the start); `isWorkday(時刻)` whether it is one.

    /// <summary>The calendar as the book says it: what a cell that reads it was worked out by (a fact, noted as one).</summary>
    string CalendarSaid() => $"{Decl.Holidays}\u001f{Decl.Weekend ?? "Sat, Sun"}";

    // The days off, by day of the week, and the dates of the holidays that fall on a working day of the week, in order.
    sealed record Calendar(bool[] Off, DateOnly[] Holidays, int WorkingDays);

    Calc? _calendar;

    (Calendar? Made, ErrorValue? Wrong) CalendarOf()
    {
        // (A cell worked out by the calendar is made again when the book says another: the margin is no cell it reads.)
        if (_making is { } noting) noting.Read(Fact(FactKey.Calendar, "", CalendarSaid()), false);
        // (Read while the tables are made, before the table of the holidays is: said of the cell that read it then,
        // and not kept as the calendar. Kept, every cell that read the calendar after, the table long made, said the
        // same, where a book made from the one before took those cells as they were: `pivot p from 工程` written above
        // the table of `holidays`, which has a `where`. Random edits, number 226; DESIGN.md §11.267.)
        if (Decl.Holidays is { } named && _tables.TryGetValue(named, out var of) && !of.Built) return (null, (ErrorValue)Unmade(of));
        Calc? known;
        lock (this) known = _calendar;
        if (known != null) Recall(known);
        else
        {
            known = Remember(MakeCalendar);
            lock (this) _calendar ??= known;
        }
        return known.Made is Calendar made ? (made, null) : (null, (ErrorValue)known.Made!);
    }

    object MakeCalendar()
    {
        var off = new bool[7];
        string weekend = Decl.Weekend ?? "Sat, Sun";
        if (weekend != "none")
            foreach (var day in weekend.Split(", "))
                off[(Array.IndexOf(Weekdays, day) + 1) % 7] = true;   // (Monday first; DayOfWeek has Sunday 0)
        var holidays = new SortedSet<DateOnly>();
        if (Decl.Holidays is { } name)
        {
            if (!_tables.TryGetValue(name, out var t)) return Err("SR201", $"unknown table '{name}' of `holidays` (tables: {TableNames()})");
            if (!t.Built) return Unmade(t);
            Note(t.Rows);
            if (HolidayDates(t) is not { } dates) return Err("SR303", $"'{name}' of `holidays` has no column of dates (its columns: {ColumnNames(t)})");
            for (int r = 0; r < t.RowCount; r++)
            {
                var v = Read(t, r, dates);
                if (DayOf(v) is { } day && !off[(int)day.DayOfWeek]) holidays.Add(day);
            }
        }
        return new Calendar(off, [.. holidays], off.Count(o => !o));
    }

    // The column of the dates of the table of `holidays`: of its keys first, then the others, the first whose cells are all
    // dates (or times), some of them. Null: none.
    // (Found as the column of times is, what is so only while it is looked for not kept: see t_findingDates.)
    internal Column? HolidayDates(TableData t)
    {
        t_findingDates++;
        try { return DatesAmong(t); }
        finally { t_findingDates--; }
    }

    Column? DatesAmong(TableData t)
    {
        foreach (var col in t.Keys.Concat(t.Columns.Where(c => !t.Keys.Contains(c))))
        {
            bool any = false, all = true;
            for (int r = 0; r < t.RowCount && all; r++)
            {
                var v = Read(t, r, col);
                if (v is DateValue or DateTimeValue) any = true;
                else if (v is not EmptyValue) all = false;
            }
            if (any && all) return col;
        }
        return null;
    }

    static DateOnly? DayOf(Value v) => v switch
    {
        DateValue d => d.D,
        DateTimeValue t => DateOnly.FromDateTime(t.T),
        _ => null,
    };

    static bool Works(Calendar cal, DateOnly day) => !cal.Off[(int)day.DayOfWeek] && Array.BinarySearch(cal.Holidays, day) < 0;

    // How many working days from one day to another, both counted (from <= to): the whole weeks by the week, the days
    // left one by one, less the holidays among them. (Not day by day: a column of a million rows over years.)
    static int WorkingBetween(Calendar cal, DateOnly from, DateOnly to)
    {
        int days = to.DayNumber - from.DayNumber + 1;
        int count = days / 7 * cal.WorkingDays;
        for (var d = from.AddDays(days / 7 * 7); d <= to; d = d.AddDays(1))
            if (!cal.Off[(int)d.DayOfWeek]) count++;
        int lo = Array.BinarySearch(cal.Holidays, from), hi = Array.BinarySearch(cal.Holidays, to);
        int below = lo >= 0 ? lo : ~lo, upTo = hi >= 0 ? hi + 1 : ~hi;
        return count - Math.Max(0, upTo - below);
    }

    Value Workday(CallExpr c, Ctx ctx)
    {
        string Text(int i) => ctx.Formula.Slice(c.Args[i]);
        int wanted = c.Name switch { "workday" or "workdays" => 2, _ => 1 };
        if (c.Args.Count != wanted)
            return Err("SR216", "write " + c.Name switch
            {
                "workday" => "workday(DATE, DAYS): the working day so many after the date (before it, less than nought), as Excel's WORKDAY",
                "workdays" => "workdays(START, END): how many working days from the one to the other, both counted, as Excel's NETWORKDAYS",
                _ => "isWorkday(DATE): whether it is a working day",
            });
        var args = new Value[wanted];
        for (int i = 0; i < wanted; i++)
        {
            args[i] = Eval(c.Args[i], ctx);
            if (args[i] is ErrorValue) return args[i];
            if (args[i] is EmptyValue) return args[i] == EmptyValue.NoStep ? args[i] : EmptyOperand(c.Args[i], ctx);
        }
        if (DayOf(args[0]) is not { } day) return Err("SR303", $"{c.Name} needs a date, but '{Text(0)}' is {Kind(args[0])}");
        var (cal, wrong) = CalendarOf();
        if (cal == null) return wrong!;
        switch (c.Name)
        {
            case "isWorkday":
                return BoolValue.Of(Works(cal, day));
            case "workdays":
            {
                if (DayOf(args[1]) is not { } end) return Err("SR303", $"workdays needs a date, but '{Text(1)}' is {Kind(args[1])}");
                return new NumberValue(end >= day ? WorkingBetween(cal, day, end) : -WorkingBetween(cal, end, day), Unit.None);
            }
            default:
            {
                if (args[1] is not NumberValue { Percent: false } n || !(n.Unit.IsNone || n.Unit.IsAny) || n.N != decimal.Truncate(n.N) || Math.Abs(n.N) > 100_000)
                    return Err("SR303", $"workday counts whole working days, but '{Text(1)}' is {Kind(args[1])}");
                if (cal.WorkingDays == 0) return Err("SR303", "the book's weekend leaves no working day");
                int left = (int)Math.Abs(n.N), step = n.N < 0 ? -1 : 1;
                var at = day;
                while (left > 0)
                {
                    at = at.AddDays(step);
                    if (Works(cal, at)) left--;
                }
                return new DateValue(at);
            }
        }
    }
}
