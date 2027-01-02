using Soro.Syntax;

namespace Soro.Tests;

/// <summary>
/// The edits a book and its files meet, kind by kind: after each, the book made from the one before is the book opened
/// anew (what is shown, what is said, the report, each check, how a cell came to its value, what Excel is handed), and
/// after the edit is taken back, it is what it was. Each kind with the files open in an editor (an edit replaces a part
/// of a tree), on the disk (written by another program; and as a server keeps the book), and read in outline (as a file
/// of many megabytes is). <see cref="RandomEditTests"/> does the same with edits nobody thought of.
/// </summary>
public class EditsOfEachKindTests
{
    public static IEnumerable<object[]> Hows() => [["open"], ["disk"], ["outline"]];

    const string Items = """
        id,day,kind,price,qty,memo
        r1,2027-01-05,a,100,2,x
        r2,2027-01-20,b,250,1,y
        r3,2027-02-03,a,120,5,z
        r4,2027-02-14,b,300,3,
        r5,2027-03-01,a,90,4,w
        r6,2027-12-31,b,80,2,v
        r7,2028-01-01,a,70,1,u

        """;

    const string Book = """
        book "Items"

        about
          **{{ count(items.id) }}** items, **{{ sum(items.amount) }}** in all, the dearest {{ max(items.price) }}.

          {{ picked show id, price }}

          {{ items }}

          {{ check sum(byMonth.total) = sum(items.amount) }} and {{ check prices }}

        value rate = 10%
        value floor = 100

        table kinds
          key kind
          col label
          - a, Apples
          - b, Bread
          - c, Cheese

        table items from "items.csv"
          key id
          col kind : kinds
          col price : int
          col qty : int
          col amount = price * qty
          col taxed = amount * (1 + rate)
          col month = day.yearMonth
          col label = kind.label
          col dear = price >= floor
          col before = prev(price)
          col after = next(price by kind)
          col running = cumsum(qty)
          col share = amount / sum(amount) : %
          total qty, amount
          check prices "prices" price > 0
          warn qty < 5
          mark where price >= 250

        table picked from items
          where qty > 1
          sort price desc

        pivot byMonth from items
          rows month
          across kind
          cell sum(amount)
          col total = sum(amount)
          col n = count()
          col dearN = count(where dear)
          total cell, total, n

        pivot byKind from items
          rows kind
          col n = count()
          col total = sum(amount)

        table perKind from kinds
          col n = count(items.id same kind)
          col first = items["r1"].price

        table targets
          key month, kind
          col target : int
          col sold = sum(items.amount same month, kind)
          - 2027-01, a, 100
          - 2027-01, b, 200
          - 2027-02, a, 150

        view targetsAcross from targets
          across month
          show target, sold

        chart trend from byMonth
          kind line
          y total

        check sum(byMonth.total) = sum(items.amount)
        check count(picked.id) <= count(items.id)
        """;

    /// <summary>A book and its files, edited step by step: after each step the book made from the one before is the book opened anew.</summary>
    sealed class Edited
    {
        readonly RandomEditTests.Desk _desk;
        readonly string _bookAtFirst;
        readonly Dictionary<string, string> _filesAtFirst = [];
        int _step;

        public Edited(string how, string book, params (string Name, string Text)[] files)
        {
            _desk = new RandomEditTests.Desk(book, files, how);
            _bookAtFirst = book;
            foreach (var (name, text) in files) _filesAtFirst[name] = text;
            if (_desk.Compare(0, twice: true, together: true) is { } wrong) Assert.Fail("as it is: " + wrong);
        }

        public Workbook Now => _desk.Last;
        public RandomEditTests.Desk Desk => _desk;

        void Calculated(string what)
        {
            if (_desk.Next(true, ++_step) is { } wrong) Assert.Fail($"{what}: {wrong}");
        }

        /// <summary>The book's text changed: a part of it written otherwise (it must be there).</summary>
        public Edited Book(string was, string now)
        {
            Assert.True(_desk.Book.Contains(was), $"the book has no '{was}' to change");
            _desk.Book = _desk.Book.Replace(was, now);
            Calculated($"'{was}' → '{now}'");
            return this;
        }

        public Edited BookIs(string text, string what)
        {
            _desk.Book = text;
            Calculated(what);
            return this;
        }

        /// <summary>A file's text changed: a part of it written otherwise (it must be there).</summary>
        public Edited File(string name, string was, string now)
        {
            string text = _desk.Text(name);
            Assert.True(was.Length == 0 || text.Contains(was), $"{name} has no '{was}' to change");
            _desk.Put(name, was.Length == 0 ? text + now : text.Replace(was, now));
            Calculated($"{name}: '{was}' → '{now}'");
            return this;
        }

        public Edited FileIs(string name, string text)
        {
            _desk.Put(name, text);
            Calculated($"{name} written");
            return this;
        }

        public Edited Gone(string name)
        {
            _desk.Delete(name);
            Calculated($"{name} deleted");
            return this;
        }

        public Edited Do(Action<RandomEditTests.Desk> what, string said)
        {
            what(_desk);
            Calculated(said);
            return this;
        }

        /// <summary>The book says this (a finding of this code).</summary>
        // (By its code; or by words of what it says.)
        static bool Is(Diagnostic d, string code) => code.StartsWith("SR", StringComparison.Ordinal) ? d.Code == code : d.Message.Contains(code);

        public Edited Says(string code)
        {
            Assert.True(Variants.All(Now).Any(d => Is(d, code)), $"after step {_step}, {code} is not said; said: {string.Join(" | ", Variants.All(Now).Select(d => d.ToString()))}");
            return this;
        }

        public Edited SaysNo(string code)
        {
            Assert.False(Variants.All(Now).Any(d => Is(d, code)), $"after step {_step}, {code} is said: {string.Join(" | ", Variants.All(Now).Where(d => Is(d, code)).Select(d => d.ToString()))}");
            return this;
        }

        public Edited Clean()
        {
            Assert.False(Variants.All(Now).Any(d => d.Severity == Severity.Error), $"after step {_step}: {string.Join(" | ", Variants.All(Now).Where(d => d.Severity == Severity.Error).Select(d => d.ToString()))}");
            return this;
        }

        /// <summary>A cell as it is shown.</summary>
        public string Cell(string table, int row, string column)
        {
            var t = Now.FindTable(table)!;
            return Now.Format(Now.GetCell(t, row, t.Find(column)!)).Trim();
        }

        public Edited Is(string table, int row, string column, string shown)
        {
            Assert.Equal(shown, Cell(table, row, column));
            return this;
        }

        /// <summary>The book and its files as they were at first: what is shown is what was shown at first.</summary>
        public void Back()
        {
            _desk.Book = _bookAtFirst;
            foreach (var name in _desk.Names().Where(n => !_filesAtFirst.ContainsKey(n)).ToList()) _desk.Delete(name);
            foreach (var (name, text) in _filesAtFirst) if (!_desk.Has(name) || _desk.Text(name) != text) _desk.Put(name, text);
            Calculated("as at first");
        }
    }

    static Edited Start(string how) => new Edited(how, Book, ("items.csv", Items)).Clean();

    // ---- 1. the cells of a CSV file ----

    [Theory, MemberData(nameof(Hows))]
    public void A_cell_that_columns_totals_pivots_checks_charts_and_quotes_read(string how) =>
        Start(how).File("items.csv", "r3,2027-02-03,a,120,5", "r3,2027-02-03,a,500,5").Is("items", 2, "amount", "2,500").Is("byKind", 0, "total", "3,130").Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_cell_that_nothing_reads(string how) =>
        Start(how).File("items.csv", ",z\n", ",something else\n").Is("items", 2, "amount", "600").Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_cell_emptied_and_filled_again(string how) =>
        Start(how).File("items.csv", "a,120,5", "a,,5").Says("SR301")
            .File("items.csv", "a,,5", "a,120,5").SaysNo("SR301").Clean()
            // (And one that only an aggregate reads.)
            .File("items.csv", "b,300,3", "b,300,").File("items.csv", "b,300,", "b,300,3").Clean().Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_cell_that_changes_what_kind_its_column_holds(string how) =>
        Start(how)
            .File("items.csv", "a,120,5", "a,many,5")                    // a word where the book says a number
            .File("items.csv", "a,many,5", "a,120,5").Clean()
            .File("items.csv", "2027-02-03", "2027-02")                  // a month among dates: the column is text, .yearMonth fails
            .File("items.csv", "2027-02,a", "2027-02-03,a").Clean()
            .File("items.csv", ",z\n", ",7\n")                           // a number among words
            .File("items.csv", ",x\n", ",1\n").File("items.csv", ",y\n", ",2\n")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_key_changed_and_said_twice(string how) =>
        Start(how)
            .File("items.csv", "r1,", "r9,").Says("SR310")               // items["r1"] finds no row
            .File("items.csv", "r9,", "r1,").Clean()
            .File("items.csv", "r2,", "r3,").Says("SR210")               // a key twice
            .File("items.csv", "r3,2027-01-20", "r2,2027-01-20").Clean()
            .File("items.csv", "r1,2027-01-05,a,100,2,x\nr2,2027-01-20,b,250,1,y\n", "r2,2027-01-20,b,250,1,y\nr1,2027-01-05,a,100,2,x\n")   // the key's row elsewhere
            .Is("perKind", 0, "first", "100")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_cell_that_names_a_row_of_another_table_that_is_not_there(string how) =>
        Start(how).File("items.csv", "r2,2027-01-20,b", "r2,2027-01-20,zz").Says("SR310")
            .File("items.csv", "r2,2027-01-20,zz", "r2,2027-01-20,c").Clean()
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Rows_put_in_and_taken_out(string how) =>
        Start(how)
            .File("items.csv", "r1,", "r0,2027-01-01,b,10,9,new\nr1,")            // at the top
            .File("items.csv", "r4,", "r3b,2027-02-10,c,55,2,new\nr4,")          // in the middle: a kind that had no rows
            .File("items.csv", "", "r8,2028-02-01,a,60,6,new\n")                 // at the end
            .Is("items", 9, "running", "35")
            .File("items.csv", "r0,2027-01-01,b,10,9,new\n", "")
            .File("items.csv", "r5,2027-03-01,a,90,4,w\n", "")                   // the only row of its month
            .File("items.csv", "r8,2028-02-01,a,60,6,new\n", "")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_block_pasted_over_rows_and_columns(string how) =>
        Start(how).File("items.csv", "b,250,1,y\nr3,2027-02-03,a,120,5,z\nr4,2027-02-14,b,300,3,\n", "a,11,7,p\nr3,2027-02-03,c,22,8,q\nr4,2027-02-14,a,33,9,r\n").Clean().Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_column_of_the_file_put_in_taken_out_and_named_otherwise(string how) =>
        Start(how)
            .File("items.csv", "price", "cost").Says("SR201")                    // the book's `col price` names no column now
            .File("items.csv", "cost", "price").Clean()
            .Do(d => d.Put("items.csv", string.Join("\n", d.Text("items.csv").Split('\n').Select((l, i) => l.Length == 0 ? l : (i == 0 ? "extra," : i + ",") + l))), "a column put in before the first")
            .Clean().Is("items", 2, "amount", "600")
            .Do(d => d.Put("items.csv", string.Join("\n", d.Text("items.csv").Split('\n').Select(l => l.Length == 0 ? l : l[..l.LastIndexOf(',')]))), "the last column taken out")
            .Clean()
            .Do(d => d.Put("items.csv", string.Join("\n", d.Text("items.csv").Split('\n').Select(l => l.Length == 0 ? l : l[..l.LastIndexOf(',')]))), "the column of the quantities taken out")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_file_written_whole_emptied_and_deleted(string how) =>
        Start(how)
            .FileIs("items.csv", "id,day,kind,price,qty,memo\n")                 // no rows: what is added up of none
            .Is("perKind", 0, "n", "0")
            .FileIs("items.csv", "")
            .FileIs("items.csv", Items.Replace("\n", "\r\n"))
            .Gone("items.csv")
            .Do(d => d.Put("items.csv", Items), "there again").Clean()
            .Back();

    [Fact]
    public void A_file_typed_in_and_closed_without_saving_saved_and_written_by_another()
    {
        var edited = new Edited("open", Book, ("items.csv", Items)).Clean();
        edited.File("items.csv", "a,120,5", "a,999,5").Is("items", 2, "amount", "4,995")
            .Do(d => d.Close("items.csv"), "closed, not saved").Is("items", 2, "amount", "600")       // what the disk holds
            .Do(d => d.Open("items.csv"), "opened again")
            .File("items.csv", "a,120,5", "a,200,5")
            .Do(d => d.Save("items.csv"), "saved")
            .Do(d => d.Close("items.csv"), "closed").Is("items", 2, "amount", "1,000")
            .Do(d => d.Put("items.csv", Items.Replace("a,120,5", "a,300,5")), "written by another program").Is("items", 2, "amount", "1,500")
            .Do(d => d.Open("items.csv"), "opened as written")
            .Back();
    }

    // ---- 2. what the book says ----

    [Theory, MemberData(nameof(Hows))]
    public void A_columns_formula_its_type_and_a_value(string how) =>
        Start(how)
            .Book("col amount = price * qty", "col amount = price * qty * 2").Is("items", 0, "amount", "400")
            .Book("col price : int", "col price : 円").Book("col price : 円", "col price : text")
            .Book("col price : text", "col price : int").Book("price * qty * 2", "price * qty").Clean()
            .Book("value rate = 10%", "value rate = 25%").Is("items", 0, "taxed", "250")
            .Book("value floor = 100", "value floor = 10000")                      // read by a column a pivot counts by
            .Book("value floor = 10000", "value floor = \"high\"")                // of another kind: what compares with it fails
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void The_rows_a_table_keeps_and_their_order(string how) =>
        Start(how)
            .Book("where qty > 1", "where qty > 3")
            .Book("where qty > 3", "where qty > 100")                              // none
            .Book("where qty > 100", "where qty > 1")
            .Book("sort price desc", "sort day")
            .Book("  sort day\n", "")
            .Book("  key id\n", "  key id\n  where kind = \"a\"\n")                // of the file's table itself: what counts, runs and groups follows
            .Book("  where kind = \"a\"\n", "  sort price\n")
            .Book("  sort price\n", "  top 3\n")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_join_put_in_changed_and_taken_out(string how) =>
        new Edited(how, """
            table orders from "orders.csv"
              key no
              col qty : int

            table customers from "customers.csv"
              key customer

            table lines from orders
              col double = qty * 2
              total qty

            pivot byTown from lines
              rows no
              col n = count()
            """, ("orders.csv", "no,customer,qty\n1,c1,3\n2,c2,5\n3,c9,1\n4,c1,2\n"), ("customers.csv", "customer,town\nc1,Kyoto\nc2,Osaka\nc3,Nara\n")).Clean()
            .Book("table lines from orders\n", "table lines from orders\n  join customers on customer\n").Clean()
            .Book("  rows no\n", "  rows town\n").Clean()
            .Book("  join customers on customer\n", "  left join customers on customer\n")      // c9 stays, its town empty
            .File("customers.csv", "c3,Nara", "c9,Nara")
            .File("orders.csv", "3,c9,1", "3,c2,1")
            .Book("  left join customers on customer\n", "  join customers on customer = town\n")   // pairs nothing
            .Book("  rows town\n", "  rows no\n")
            .Book("table customers from \"customers.csv\"", "table clients from \"customers.csv\"").Says("SR201")     // the table joined is not there
            .Book("table clients from \"customers.csv\"", "table customers from \"customers.csv\"").Clean()        // and is there again
            .Book("  join customers on customer = town\n", "  join customers on customer = nothing\n")       // nor the column joined on
            .File("customers.csv", "town", "nothing")
            .File("customers.csv", "nothing", "town")
            .Book("  join customers on customer = nothing\n", "")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Where_a_table_reads_from_and_the_files_a_pattern_finds(string how) =>
        new Edited(how, """
            table runs from "runs/*.csv"
              col ms : int
              col slow = ms > 100

            pivot bySubject from runs
              rows subject
              col n = count()
              col most = max(ms)

            table one from "a.csv"

            check count(runs.ms) > 0
            """, ("runs/1.csv", "subject,ms\nopen,90\nsave,120\n"), ("runs/2.csv", "subject,ms\nopen,95\nsave,140\n"), ("a.csv", "x,y\n1,2\n"), ("b.csv", "x,z\n5,6\n7,8\n")).Clean()
            .FileIs("runs/3.csv", "subject,ms\nopen,70\nclose,10\n").Is("bySubject", 0, "n", "3")
            .File("runs/1.csv", "open,90", "open,900")
            .Gone("runs/2.csv").Is("bySubject", 0, "n", "2")
            .Gone("runs/1.csv").Gone("runs/3.csv")                                  // the pattern finds nothing
            .FileIs("runs/9.csv", "subject,ms\nopen,1\n")
            .Book("from \"runs/*.csv\"", "from \"runs/9.csv\"")
            .Book("table one from \"a.csv\"", "table one from \"b.csv\"")
            .Book("table one from \"b.csv\"", "table one from \"nothing.csv\"").Says("SR222")
            .Book("table one from \"nothing.csv\"", "table one from \"a.csv\"")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Tables_pivots_charts_and_pages_put_in_taken_out_and_named_otherwise(string how) =>
        Start(how)
            .Book("pivot byKind from items", "pivot perSort from items")
            .Book("pivot perSort from items", "pivot byKind from items")
            .Book("table picked from items", "table chosen from items").Says("unknown name 'picked'")   // a quote and a check still name `picked`
            .Book("table chosen from items", "table picked from items").Clean()
            .Book("chart trend from byMonth\n  kind line\n  y total\n", "")
            .Book("check count(picked.id)", "page More\n  {{ byKind }}\n\n  {{ trend }}\n\ncheck count(picked.id)")
            .Book("\ncheck sum(byMonth.total)", "\nchart trend from byMonth\n  kind bar\n  y total\n\ncheck sum(byMonth.total)")
            .Book("table kinds\n", "table sorts\n").Book("table sorts\n", "table kinds\n").Clean()
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void What_a_pivot_groups_by_spreads_and_adds_up(string how) =>
        Start(how)
            .Book("  rows month\n", "  rows kind\n")
            .Book("  across kind\n", "  across month\n")
            .Book("  cell sum(amount)\n", "  cell count()\n")
            .Book("  rows kind\n  across month\n", "  rows month, kind\n")
            .Book("  total cell, total, n\n", "  total total\n")
            .Book("  rows month, kind\n", "  rows label\n  across dear\n")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Checks_put_in_changed_and_taken_out(string how) =>
        Start(how)
            .Book("check prices \"prices\" price > 0", "check prices \"prices\" price > 100").Says("SR401")
            .Book("check prices \"prices\" price > 100", "warn prices \"prices\" price > 100")
            .Book("warn prices \"prices\" price > 100", "check prices \"prices\" price > 0").SaysNo("SR401")
            .Book("check count(picked.id) <= count(items.id)", "check count(picked.id) > count(items.id)").Says("SR401")
            .Book("check count(picked.id) > count(items.id)", "")
            .File("items.csv", "a,120,5", "a,0,5").Says("SR401")                        // the data fails a check: the page's ✗ follows
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Nonsense_typed_and_taken_back(string how) =>
        Start(how)
            .Book("col amount = price * qty", "col amount = price * (")
            .Book("col amount = price * (", "col amount = price * qty").Clean()
            .Book("table picked from items", "tabel picked from items")
            .Book("tabel picked from items", "table picked from items").Clean()
            .Book("value rate = 10%", "about\n  value rate = 10%")                          // a line taken into a text: the value is gone
            .Book("about\n  value rate = 10%", "value rate = 10%").Clean()
            .Book("  rows month\n", "")                                                  // a pivot of no rows
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void What_calculates_nothing_makes_nothing_again(string how)
    {
        var edited = Start(how);
        foreach (var (was, now) in new[] { ("value rate = 10%", "// a comment\nvalue rate = 10%"), ("table items from \"items.csv\"", "\n\ntable items from \"items.csv\""),
            ("col amount = price * qty", "col amount = price * qty   "), ("col amount = price * qty   ", "col amount = price * qty // how much"), ("in all, the dearest", "altogether, the dearest") })
        {
            var before = edited.Now;
            edited.Book(was, now);
            // (But for what a text quotes, asked for when the preview is shown, and the looks of a reader: taken, not made.)
            // (And but for a claim of a check by its name, asked of the checks in every version.)
            Assert.Empty(Equivalence.Remade(before, edited.Now).Where(unit => !unit.Contains("look") && !unit.Contains("Of = check prices")));
        }
        edited.Back();
    }

    [Theory, MemberData(nameof(Hows))]
    public void What_reads_itself_by_a_way_round_and_does_not_any_more(string how) =>
        Start(how)
            .Book("value floor = 100", "value floor = other + 1\nvalue other = floor + 1").Says("SR305")
            .Book("value floor = other + 1\nvalue other = floor + 1", "value floor = 100").Clean()
            .Book("col amount = price * qty", "col amount = taxed * qty").Says("SR305")
            .Book("col amount = taxed * qty", "col amount = price * qty").Clean()
            .Book("where qty > 1", "where qty > count(picked.id)")                       // a table whose rows read its own rows
            .Book("where qty > count(picked.id)", "where qty > 1").Clean()
            .Back();

    // A name the book does not know, and then does; a name that comes to mean another thing. (Which name a formula reads
    // is found each time it is read, among the columns about it, the values and the tables: what was found, or not
    // found, is part of what was read.)
    [Theory, MemberData(nameof(Hows))]
    public void A_name_nothing_has_and_then_something_has(string how) =>
        Start(how)
            .Book("col taxed = amount * (1 + rate)", "col taxed = amount * (1 + rate) + fee").Says("SR201")
            .Book("value floor = 100", "value floor = 100\nvalue fee = 7").Clean().Is("items", 0, "taxed", "227")        // a value of that name
            .Book("value fee = 7\n", "").Says("SR201")
            .Book("col qty : int\n", "col qty : int\n  col fee = qty * 2\n").Clean().Is("items", 0, "taxed", "224")      // a column of that name
            .Book("  col fee = qty * 2\n", "").Says("SR201")
            .File("items.csv", "memo", "fee").File("items.csv", ",x\n", ",3\n")                                          // a column of the file of that name
            .File("items.csv", "fee", "memo")
            .Book("check sum(byMonth.total)", "check sum(later.n) > 0\ncheck sum(byMonth.total)").Says("unknown name 'later'")
            .Book("check sum(later.n) > 0", "table later\n  col n\n  - 4\n\ncheck sum(later.n) > 0").SaysNo("unknown name 'later'")     // a table of that name
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_name_that_comes_to_mean_another_thing(string how) =>
        Start(how)
            // `rate` is a value; then a column of the row's table has the name, and the column is nearer.
            .Book("col qty : int\n", "col qty : int\n  col rate = 50%\n").Is("items", 0, "taxed", "300")
            .Book("  col rate = 50%\n", "").Is("items", 0, "taxed", "220")
            // In a pivot's column, a name of the source's columns; then a value has it no more.
            .Book("col dearN = count(where dear)", "col dearN = count(where price >= floor)")
            .File("items.csv", "memo", "floor").File("items.csv", ",x\n", ",1000\n")
            .File("items.csv", "floor", "memo")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void The_names_a_finding_lists_follow_the_book(string how) =>
        Start(how)
            .Book("col amount = price * qty", "col amount = price * qtty").Says("SR201")
            .Book("col qty : int\n", "col qty : int\n  col more = 1\n")                  // the columns the finding lists
            .Book("value floor = 100", "value floor = 100\nvalue another = 1")           // the values
            .Book("table kinds\n", "table sorts\n")                                      // the tables
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_name_said_twice_and_once_again(string how) =>
        Start(how)
            .Book("value floor = 100", "value floor = 100\nvalue items = 3").Says("SR203")
            .Book("value items = 3\n", "").Clean()
            .Book("col qty : int\n", "col qty : int\n  col qty = 3\n")
            .Book("  col qty = 3\n", "").Clean()
            .Book("pivot byKind from items", "pivot picked from items")
            .Book("pivot picked from items", "pivot byKind from items").Clean()
            .Back();

    // A table of no rows: what finds a column of it reads no cell, and so no unit of the column.
    [Theory, MemberData(nameof(Hows))]
    public void A_column_taken_out_of_a_table_of_no_rows_and_put_back(string how) =>
        new Edited(how, "table t from \"t.csv\"\n  col double = n * 2\n  total double\n  check double >= 0\n\npivot p from t\n  rows n\n  col most = max(double)\n  total most\n", ("t.csv", "n\n")).Clean()
            .Book("  col double = n * 2\n", "").Says("SR205")
            .Book("  total double\n", "  col double = n * 2\n  total double\n").Clean()
            .Book("  col most = max(double)\n", "").Says("SR205")
            .File("t.csv", "", "3\n")
            .Back();

    // An aggregate under a condition that reads nothing of the row that asks (the rows it goes over, a value of the
    // book): the same on every row, counted once (DESIGN.md §11.173). One whose condition reads a column of the row that
    // asks is counted for each row.
    [Theory, MemberData(nameof(Hows))]
    public void An_aggregate_under_a_condition_is_the_same_on_every_row_or_is_each_rows_own(string how) =>
        new Edited(how, """
            value floor = 100

            table items from "many.csv"
              col price : int
              col above = count(where price > floor)
              col ofX = sum(price where kind = "x")
              col dearer = count(where price > floor * 2)

            table limits
              col least : int
              col above = count(items.price where price > this.least)
              col aboveBoth = count(items.price where price > this.least and kind = "x")
              - 50
              - 190
            """, ("many.csv", "id,price,kind\n" + string.Concat(Enumerable.Range(1, 200).Select(i => $"r{i},{i},{(i % 2 == 0 ? "x" : "y")}\n")))).Clean()
            .Is("items", 0, "above", "100").Is("items", 199, "above", "100").Is("items", 7, "ofX", "10,100").Is("items", 3, "dearer", "0")
            .Is("limits", 0, "above", "150").Is("limits", 1, "above", "10").Is("limits", 0, "aboveBoth", "75").Is("limits", 1, "aboveBoth", "5")
            .Book("value floor = 100", "value floor = 40").Is("items", 0, "above", "160").Is("items", 3, "dearer", "120").Is("limits", 0, "above", "150")
            .File("many.csv", "r200,200,x", "r200,20,x").Is("items", 5, "above", "159").Is("items", 7, "ofX", "9,920").Is("limits", 1, "above", "9")
            .Book("col above = count(where price > floor)", "col above = count(where price > floor and kind = \"y\")").Is("items", 0, "above", "80")
            // (A column of the value's name comes to stand in the row that asks: which is meant is not told, and that is said.)
            .Book("  col price : int\n", "  col price : int\n  col floor = price - 1\n").Says("SR203")
            .Back();

    // `this.列` is the row that asks whatever columns the rows read come to have, and a name alone is theirs or nobody's
    // (it was the asking row's until those rows had a column of it, and theirs from then on, with nothing said. §11.257).
    [Theory, MemberData(nameof(Hows))]
    public void The_row_that_asks_is_this_whatever_columns_the_rows_read_have(string how) =>
        new Edited(how, """
            table items from "many.csv"
              col price : int

            table limits
              col least : int
              col above = count(items.price where price > this.least)
              col bare = count(items.price where price > least)
              - 50
              - 190
            """, ("many.csv", "id,price,kind\n" + string.Concat(Enumerable.Range(1, 200).Select(i => $"r{i},{i},{(i % 2 == 0 ? "x" : "y")}\n"))))
            .Is("limits", 0, "above", "150").Is("limits", 1, "above", "10").Says("SR201")
            .Book("  col price : int\n", "  col price : int\n  col least = 100\n").SaysNo("SR201")
            .Is("limits", 0, "above", "150").Is("limits", 1, "above", "10").Is("limits", 0, "bare", "100").Is("limits", 1, "bare", "100")
            .Book("  col least = 100\n", "").Says("SR201").Is("limits", 1, "above", "10")
            .Book("  col least : int\n", "  col floor : int\n").Says("SR201")
            .Back();

    // A table that comes to have no rows, and has rows again: what is asked of none (its keys, its groups in a text)
    // reads no cell, and is asked again once there are rows.
    [Theory, MemberData(nameof(Hows))]
    public void A_table_of_no_rows_that_has_rows_again(string how) =>
        new Edited(how, """
            about
              {{ kept show kind, count() by kind }}

              {{ kept show id, price around 2027-01-02 10:00:00 within 1d }}

            table kept from "few.csv"
              key id
              col price : int
              where price > 100

            pivot byKind from kept
              rows kind
              col n = count()
            """, ("few.csv", "id,at,kind,price\na,2027-01-02 09:00:00,x,150\nb,2027-01-02 11:00:00,y,200\nc,2027-01-05 09:00:00,x,90\n")).Clean()
            .Book("where price > 100", "where price > 1000")                           // no rows
            .File("few.csv", "c,2027-01-05 09:00:00,x,90", "a,2027-01-05 09:00:00,x,90") // a key twice, among the rows left out
            .Book("where price > 1000", "where price > 10").Says("SR210")              // rows again, and the key twice among them
            .File("few.csv", "a,2027-01-05 09:00:00,x,90", "c,2027-01-05 09:00:00,x,90").Clean()
            .FileIs("few.csv", "id,at,kind,price\n")                                    // no rows in the file
            .Back();

    // A table read while the tables are made, before it is made (a join on a column that adds up another table): said,
    // and no more once the join is taken out. (Whether a table was made yet when it was read is of that moment.)
    [Theory, MemberData(nameof(Hows))]
    public void A_table_read_before_it_is_made_and_then_not(string how) =>
        new Edited(how, """
            table rows from "actual.csv"
              col amount : int

            table months from "budget.csv"
              key month
              col budget : int
              col spent = sum(rows.amount same month)
              check spent <= budget * 2
            """, ("actual.csv", "month,amount\n2027-01,280\n2027-01,260\n2027-02,450\n"), ("budget.csv", "month,budget\n2027-01,500\n2027-02,500\n")).Clean()
            .Book("  check spent <= budget * 2", "  check spent <= budget * 2\n\ntable twice from months\n  join months on budget = spent")
            .Book("\n\ntable twice from months\n  join months on budget = spent", "").Clean()
            .File("actual.csv", "2027-02,450", "2027-01,450")
            .Back();

    // ---- 3. in the preview ----

    [Theory, MemberData(nameof(Hows))]
    public void What_a_table_shows_hides_and_masks(string how) =>
        Start(how)
            .Book("  total qty, amount\n", "  total qty, amount\n  hide memo\n")                // the table quoted whole follows
            .Book("  hide memo\n", "  show id, price, amount\n")
            .Book("  show id, price, amount\n", "  mask price\n")                               // what reads it is calculated as before; what shows it does not show it
            .Is("items", 0, "amount", "200")
            .Book("  mask price\n", "  mask secrets\n")
            .File("items.csv", ",x\n", ",password=hunter2secret\n")
            .Book("  mask secrets\n", "")
            .Book("book \"Items\"\n", "book \"Items\"\n  mask secrets\n")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_chart_drawn_otherwise_draws_the_same_numbers(string how)
    {
        var edited = Start(how);
        static string Drawn(Workbook wb) => string.Join("; ", wb.Charts.Select(c => $"{string.Join(",", c.Categories)} | {string.Join(" / ", c.Series.Select(s => $"{s.Name}={string.Join(",", s.Values)}"))}"));
        string numbers = Drawn(edited.Now);
        foreach (var (was, now) in new[] { ("  kind line\n", "  kind bar\n"), ("  kind bar\n", "  kind bar\n  note \"what was sold\"\n"), ("  kind bar\n", "  kind area\n") })
        {
            edited.Book(was, now);
            Assert.Equal(numbers, Drawn(edited.Now));
        }
        edited.Back();
    }

    [Theory, MemberData(nameof(Hows))]
    public void Marks_put_in_changed_and_taken_out(string how) =>
        Start(how)
            .Book("mark where price >= 250", "mark where price >= 100")
            .Book("  mark where price >= 100\n", "")
            .Book("check sum(byMonth.total)", "mark at \"items.csv:3\"\n\ncheck sum(byMonth.total)")
            .File("items.csv", "r1,", "r0,2027-01-01,b,10,9,new\nr1,")                          // the marked line is another row's now
            .Book("mark at \"items.csv:3\"\n", "mark at \"items.csv:300\"\n")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Values_under_a_scenario_and_a_test(string how) =>
        Start(how)
            .Book("check sum(byMonth.total)", "scenario dear\n  given rate = 50%\n\ntest \"taxed\"\n  given rate = 100%\n  expect sum(items.taxed) = sum(items.amount) * 2\n\ncheck sum(byMonth.total)")
            .Is("items", 0, "taxed", "220")                                                     // the book itself as it was
            .Book("rate = 50%", "rate = 20%")
            .Book("value rate = 10%", "value rate = 30%")
            .File("items.csv", "a,120,5", "a,130,5")
            .Book("  expect sum(items.taxed) = sum(items.amount) * 2", "  expect sum(items.taxed) = sum(items.amount) * 3")
            .Book("scenario dear\n  given rate = 20%\n", "")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void A_solve_whose_conditions_the_data_comes_to_break(string how) =>
        new Edited(how, """
            value price = 12
            value sold = sum(sales.qty)
            value income = price * sold
            value cost = 100

            table sales from "sales.csv"
              col qty : int

            solve even
              vary price
              subject to income = cost
            """, ("sales.csv", "day,qty\n1,5\n2,5\n")).Clean()
            .Book("value price = 12", "value price = 10")                                       // as solved: 10 * 10 = 100
            .File("sales.csv", "2,5", "2,15")                                                   // the data moves: the condition holds no more
            .Book("value cost = 100", "value cost = 200")                                       // and holds again
            .Book("income = cost", "income >= cost")
            .Back();

    // ---- 4. at the edges ----

    [Theory, MemberData(nameof(Hows))]
    public void What_is_added_up_of_no_rows_and_of_some(string how) =>
        Start(how)
            .Is("perKind", 2, "n", "0")                                                         // no row of kind c
            .File("items.csv", "r5,2027-03-01,a", "r5,2027-03-01,c").Is("perKind", 2, "n", "1")
            .File("items.csv", "r5,2027-03-01,c", "r5,2027-03-01,a").Is("perKind", 2, "n", "0")
            .Book("where qty > 1", "where qty > 4").Book("where qty > 4", "where qty > 5").Book("where qty > 5", "where qty > 4")
            .Book("  - c, Cheese\n", "").Book("  - b, Bread\n", "  - b, Bread\n  - d, Dates\n  - c, Cheese\n")   // the rows of the table the pivots' rows are of
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void The_row_before_and_the_row_after_when_rows_come_go_and_change_places(string how) =>
        Start(how)
            .Is("items", 2, "before", "250")
            .File("items.csv", "r2,2027-01-20,b,250,1,y\n", "")                                 // the row before is another
            .Is("items", 1, "before", "100")
            .File("items.csv", "r3,2027-02-03,a,120,5,z\nr4,2027-02-14,b,300,3,\n", "r4,2027-02-14,b,300,3,\nr3,2027-02-03,a,120,5,z\n")
            .File("items.csv", "r1,2027-01-05,a", "r1,2027-01-05,b")                            // of another group: `next(price by kind)`
            .Book("  key id\n", "  key id\n  sort price\n")                                     // the order the book says
            .Book("  sort price\n", "  sort price desc\n")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Days_at_the_end_of_a_month_and_of_a_year(string how) =>
        Start(how)
            .File("items.csv", "r6,2027-12-31", "r6,2028-01-01")                                // over the year
            .File("items.csv", "r7,2028-01-01", "r7,2027-12-31")
            .File("items.csv", "r1,2027-01-05", "r1,2027-01-31").File("items.csv", "r1,2027-01-31", "r1,2027-02-01")
            .File("items.csv", "r3,2027-02-03", "r3,2028-02-29").File("items.csv", "r3,2028-02-29", "r3,2027-02-29")     // no such day
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void Rows_of_JSON_and_a_log_that_grow_and_are_written_anew(string how) =>
        new Edited(how, """
            about
              {{ count(web.status) }} requests, {{ count(app.level where level = "ERROR") }} errors; the slowest {{ max(web.ms) }}.

              {{ app where level = "ERROR" }}

            table web from "web.jsonl"
              col slow = ms > 100
              col gap = ts - prev(ts)

            table app from "app.log"
              format "{time:datetime} [{level}] {message}"
              col n = line()
              mark where level = "ERROR"

            table all from app as app, web as web
              col time
                of app = time
                of web = ts
              col what
                of app = message
                of web = path
              sort time

            pivot byStatus from web
              rows status
              col n = count()
              col most = max(ms)
            """,
            ("web.jsonl", "{\"ts\":\"2027-03-14T09:58:01\",\"path\":\"/a\",\"status\":200,\"ms\":12}\n{\"ts\":\"2027-03-14T09:58:05\",\"path\":\"/b\",\"status\":500,\"ms\":480}\n"),
            ("app.log", "2027-03-14 09:58:00 [INFO] started\n2027-03-14 09:58:04 [ERROR] failed to pay\n  at Pay()\n2027-03-14 09:58:06 [INFO] done\n")).Clean()
            .File("web.jsonl", "", "{\"ts\":\"2027-03-14T09:58:09\",\"path\":\"/c\",\"status\":200,\"ms\":30}\n")                 // grows
            .File("app.log", "", "2027-03-14 09:58:10 [ERROR] failed again\n")
            .File("web.jsonl", "", "{\"ts\":\"2027-03-14T09:58:11\",\"path\":\"/d\",\"status\":404,\"ms\":3,\"agent\":\"curl\"}\n")   // a column more
            .File("app.log", "[INFO] started", "[WARN] started slowly")                                                           // written anew, a line changed
            .File("web.jsonl", "\"ms\":480", "\"ms\":\"slow\"")                                                                    // a number that is a word now
            .FileIs("app.log", "2027-03-15 00:00:00 [INFO] a new day\n")                                                          // turned over: shorter
            .FileIs("web.jsonl", "")
            .Back();

    [Theory, MemberData(nameof(Hows))]
    public void The_same_file_read_by_two_tables_and_a_table_read_by_many(string how) =>
        new Edited(how, """
            table a from "data.csv"
              col double = n * 2
            table b from "data.csv"
              where n > 1
              col half = n / 2
            table both from a as a, b as b
              col n
                of a = n
                of b = n
            check sum(a.n) >= sum(b.n)
            """, ("data.csv", "n,word\n1,x\n2,y\n3,z\n")).Clean()
            .File("data.csv", "2,y", "20,y").File("data.csv", "1,x\n", "").File("data.csv", "", "4,w\n").Back();

    // The first line of a table of several sources, with the lines of its columns as they were: a source more, the
    // sources the other way round, one alone. (A column made for the sources there were was kept for those there are.)
    [Theory, MemberData(nameof(Hows))]
    public void The_sources_of_a_table_of_several_one_more_another_order_one_less(string how) =>
        new Edited(how, """
            table a from "a.csv"
            table b from "b.csv"
            table c from "c.csv"
            table all from a as a, b as b
              col n = n * 2
              col word
                of b = upper(word)
              col side
                of a = "A"
                of b = "B"
            pivot bySide from all
              rows side
              col sum = sum(n)
            """, ("a.csv", "n,word\n1,x\n2,y\n"), ("b.csv", "n,word\n10,p\n20,q\n"), ("c.csv", "n,word\n100,s\n")).Clean()
            .Book("from a as a, b as b\n", "from a as a, b as b, c as c\n")
            .Book("from a as a, b as b, c as c\n", "from b as b, a as a\n")
            .Book("from b as b, a as a\n", "from c as b, b as a\n")
            .Book("from c as b, b as a\n", "from a as a\n")
            .Back();

    // A row named by a key that cannot be worked out, of a table whose key column is then taken out of its file.
    [Theory, MemberData(nameof(Hows))]
    public void The_key_of_a_table_gone_where_a_row_was_named_by_a_key_that_is_a_mistake(string how) =>
        new Edited(how, """
            table orders from "orders.csv"
            table targets from "targets.csv"
              key region
            pivot byProduct from orders
              rows product
              col target = targets[region].target
            """, ("orders.csv", "region,product,qty\nEast,Pen,1\nWest,Pen,2\nEast,Desk,3\n"), ("targets.csv", "region,target\nEast,10\nWest,20\n")).Says("SR208")
            .FileIs("targets.csv", "target\n10\n20\n").Says("SR211")
            .Back();

    // The lines that say where a section of a text begins and ends, the others as they were.
    [Theory, MemberData(nameof(Hows))]
    public void The_line_a_section_begins_with_and_the_line_it_ends_with(string how) =>
        new Edited(how, """
            table 節 from "setup.log"
              start ">>>  [{題}]"
              end "<<<  [Exit"
              col 行数 = lineCount()
            value 節の数 = count(節)
            """, ("setup.log", ">>>  [A]\none\n###  [B]\ntwo\n<<<  [Exit status: 0]\nbetween\n===  [Done]\n>>>  [C]\nthree\n<<<  [Exit status: 1]\n")).Clean()
            .Book("start \">>>  [{題}]\"", "start \"###  [{題}]\"")
            .Book("end \"<<<  [Exit\"", "end \"===  [Done\"")
            .Book("  end \"===  [Done\"\n", "")
            .Back();

    // What the margin of the book says of every table and every text: how a time and a length of time are said where a
    // text quotes them, the zone of the times, the folder the files are in. And a `pair`, whose rows are of two rows of
    // its source each: one that closes as the log grows, and opens again.
    [Theory, MemberData(nameof(Hows))]
    public void What_the_margin_says_of_times_lengths_zones_and_folders_and_a_pair(string how) =>
        new Edited(how, """
            book
              times "MM-dd HH:mm"

            about
              From {{ min(app.time) }}, for {{ max(app.time) - min(app.time) }}; the longest job took {{ max(jobs.took) }}.

              {{ app show time, message where level = "ERROR" }}

              {{ jobs }}

            table app from "app.log"
              format "{time:datetime} [{level}] {job} {message}"

            pair jobs from app
              by job
              time time
              start began = message = "start"
              end ended = message = "end"
              col took = ended - began

            table data from "data.csv"
            """,
            ("app.log", "2027-03-14 09:58:00 [INFO] j1 start\n2027-03-14 09:59:30 [ERROR] j1 failed\n2027-03-14 10:03:00 [INFO] j1 end\n2027-03-14 10:04:00 [INFO] j2 start\n"),
            ("data.csv", "n\n1\n"), ("sub/data.csv", "n\n2\n3\n")).Clean()
            .Book("times \"MM-dd HH:mm\"", "times \"HH:mm:ss\"")
            .Book("times \"HH:mm:ss\"\n", "spans \"d日h時間m分s秒\"\n")
            .Book("spans \"d日h時間m分s秒\"\n", "zone +09:00\n")
            .Book("zone +09:00\n", "zone -05:00\n")
            .Book("book\n  zone -05:00\n", "folder \"sub\"\n")                             // the log is not there, and the data is another file
            .Book("folder \"sub\"\n", "")
            .File("app.log", "", "2027-03-14 10:09:00 [INFO] j2 end\n")           // the pair that was open closes
            .File("app.log", "j1 end", "j1 done")                                  // and one that was closed is open
            .Book("  end ended = message = \"end\"\n", "  end ended = message = \"done\"\n")
            .Book("  by job\n", "  by level\n")
            .Back();

    // A time kept as a count from 1970 is told by the zone of the margin as well: a zone said there, changed and taken
    // out moves the times of such a column (the type the column is read by holds the zone). Of the 2026-12-19 session
    // that read a log and its database with Soro itself: the times of the database stayed UTC after `zone local`.
    [Theory, MemberData(nameof(Hows))]
    public void A_zone_at_the_margin_moves_the_times_counted_from_1970(string how) =>
        new Edited(how, """
            table events from "events.csv"
              col ts : datetime unixms
              col said : datetime "yyyy/MM/dd HH:mm zzz"
              col day = ts.date
            value first = min(events.ts)
            value firstSaid = min(events.said)
            """,
            ("events.csv", "ts,said,what\n1797292800000,2026/12/15 09:00 +01:00,boot\n1797310800000,2026/12/15 14:00 +01:00,assert\n")).Clean()
            .Book("table events", "book\n  zone +09:00\n\ntable events")
            .Book("zone +09:00\n", "zone -05:00\n")
            .Book("book\n  zone -05:00\n", "")
            .Back();

    // A time a formula makes of a text, or of a count from 1970, is told by the clocks the book says, `zone` under `book`
    // and `written` under the table: lines that are no cell it reads, noted as a fact (FactKey.Clock). Soro-Lab r150,
    // DESIGN.md §11.537.
    [Theory, MemberData(nameof(Hows))]
    public void The_clocks_the_book_says_move_the_times_a_formula_makes_of_a_text(string how) =>
        new Edited(how, """
            table events from "events.csv"
              col said : text
              col at = datetime(said)
              col counted = datetime(ts, "unixms")
              col late = at + 1h
            value first = min(events.at)
            value typed = datetime("2026-12-15T09:00:00Z")
            value firstCounted = min(datetime(events.ts, "unixms"))
            """,
            ("events.csv", "ts,said,what\n1797292800000,2026-12-15 09:00:00,boot\n1797310800000,2026-12-15 14:00:00+01:00,assert\n")).Clean()
            .Book("table events", "book\n  zone +09:00\n\ntable events")
            .Book("  col said : text\n", "  written +00:00\n  col said : text\n")
            .Book("written +00:00", "written -03:00")
            .Book("zone +09:00\n", "zone -05:00\n")
            .Book("book\n  zone -05:00\n", "")
            .Back();

    // ---- as the tools change a book and its files ----

    [Fact]
    public void Rows_edited_by_their_keys_and_cells_set_in_the_grid_leave_the_book_opened_anew()
    {
        // soro_editRows (RowEditor) and the grid of the preview (GridEditor) write the files; the book calculated after
        // is made from the one before.
        var dir = TestDirs.New();
        string path = Path.Combine(dir, "book.soro");
        File.WriteAllText(path, Book);
        File.WriteAllText(Path.Combine(dir, "items.csv"), Items);
        static string Seen(string path) { var wb = BookCache.Get(path).Book; lock (wb) return Equivalence.Seen(wb); }
        string Anew() => Equivalence.Seen(new Workbook(File.ReadAllText(path), dir));
        Assert.Equal(Anew(), Seen(path));

        var (written, said) = RowEditor.Apply(path, "items", [new RowOp("set", "r3", "price", "777"), new RowOp("delete", "r5"), new RowOp("add", Values: new() { ["id"] = "r9", ["day"] = "2027-04-01", ["kind"] = "c", ["price"] = "5", ["qty"] = "2" })]);
        Assert.True(written, said);
        Assert.Equal(Anew(), Seen(path));

        var wb = new Workbook(File.ReadAllText(path), dir);
        var before = wb;
        var items = wb.FindTable("items")!;
        var change = GridEditor.Set(wb, path, wb.Text, items, 0, "qty", "40");
        Assert.True(change.Ok, change.Message);
        var after = wb.With(wb.Text, GridEditor.Apply(wb, change.Edits));
        foreach (var (file, text) in GridEditor.Apply(wb, change.Edits)) File.WriteAllText(file, text);
        Assert.Equal(Anew(), Equivalence.Seen(after));
        Assert.Equal(Anew(), Seen(path));
        // (And the book before the change is what it was: nothing of it was written over.)
        Assert.Equal("2", before.Format(before.GetCell(items, 0, items.Find("qty")!)).Trim());
    }

    // (A key twice in a file's table with a `where`: the file's rows and the rows kept each say it, at the one line of the
    // table, in the order their keys were looked at, which a version made from the one before changed. Said in the order
    // of the units that say them. Random edits, number 1003; DESIGN.md §11.371.)
    [Theory, MemberData(nameof(Hows))]
    public void A_key_twice_in_a_file_table_with_a_where_is_said_in_one_order(string how) =>
        new Edited(how, """
            table shops from "shops.csv"
              key shop

            table items from "items.csv"
              key id
              col shop : shops
              col town = shop.town

            table withShop from items
              join shops on shop
              col weighted = size * 2
            """,
            ("shops.csv", "shop,town,size\ns0,Kyoto,1\ns1,Osaka,2\ns2,Nara,3\n"),
            ("items.csv", "id,shop\nr1,s0\nr2,s1\nr3,s2\nr4,s9\n"))
            .File("shops.csv", "s0,Kyoto,1", "s0,Kyoto,2")
            .Book("  key shop\n", "  key shop\n  where size = 2\n")
            .File("shops.csv", "", "s9,Osaka,2\ns2,Nara,3\n")
            .File("shops.csv", "", "s9,Osaka,2\ns1,Osaka,2\n");

    // (The key column of a table made of that table itself: its cells find their rows by the index being made of it. Made
    // from the version before, the column was worked out from within the index, which was made there and then again, and a
    // key twice was said twice. Random edits, number 1045; DESIGN.md §11.373.)
    [Theory, MemberData(nameof(Hows))]
    public void A_key_column_that_comes_to_be_of_its_own_table_says_a_key_twice_once(string how) =>
        new Edited(how, """
            table shops from "shops.csv"
              key shop
              col bigger = size * 2

            table items from "items.csv"
              key id
              col shop : shops
              col town = shop.town
            """,
            ("shops.csv", "shop,town,size\ns0,Kyoto,1\n,Osaka,2\n,Nara,3\n"),
            ("items.csv", "id,shop\nr1,s0\nr2,s0\n"))
            .Book("  key shop\n", "  key shop\n  col shop : shops\n")
            .File("shops.csv", "s0,Kyoto,1", "s0,Kyoto,2")
            .Book("  col shop : shops\n  col bigger", "  col bigger")
            .Book("  key shop\n", "  key shop\n  col shop : shops\n");

    // (A name of no row of 売上 is told to be a column of the pivot made of its rows, by what the book writes under the
    // pivot. The pivot has no `rows`, and so no columns, with the line under it or without: what was noted of it did not
    // change, and the message was taken from the version before. Random edits, number 866; DESIGN.md §11.370.)
    [Theory, MemberData(nameof(Hows))]
    public void A_column_written_under_a_pivot_of_no_rows_is_told_of_a_name_of_its_source(string how) =>
        new Edited(how, """
            table 売上
              key 番号
              col 番号
              col 金額
              - 1, 100
              - 2, 200
              col f = count(where 原価 = 1)

            pivot 地域別 from 売上
              cell sum(金額)
            """)
            .Book("  cell sum(金額)", "  cell sum(金額)\n  col 原価 : int")
            .Book("\n  col 原価 : int", "");

    // (`total f_9` of a column there is none of: SR205. Then `col f_9 = …` written so that it cannot be read: its own line
    // says so, and what follows from it is not said (§11.111). What the totals said was said again, with the unit taken
    // from the version before. Random edits, number 818; DESIGN.md §11.369.)
    [Theory, MemberData(nameof(Hows))]
    public void A_column_written_unreadable_under_what_said_it_was_not_there(string how) =>
        new Edited(how, """
            table 休み
              key 日付
              col 日付 : date
              col 名前
              - 2026-12-29, 年末休暇
              - 2027-01-01, 元日
              col n = 1
              total f_9
            """)
            .Book("  total f_9", "  total f_9\n  col f_9 = if(n = 1, sort: text(日付), empty)")
            .Book("  col f_9 = if(n = 1, sort: text(日付), empty)", "  col f_9 = n + 1")
            .Book("\n  col f_9 = n + 1", "");

    // (A pair that ends at the next to begin, `by shop` taken out: which row ends each, and how long each lasts, read the
    // cells of `shop` and nothing of `by` itself. The book made from the one before kept the ends of each shop's next,
    // and the rows each lasted over, where the book opened anew ended each at the next of any. Random edits, number
    // 812; DESIGN.md §11.368.)
    [Theory, MemberData(nameof(Hows))]
    public void The_by_of_a_pair_that_ends_at_the_next_taken_out_and_put_back(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key id
              col openAt = count(opens where shop = this.shop at this.at)
              col heldAt = count(opens at this.at)

            pair opens from items
              by shop
              time at
              start opened = qty = 1
              end 終了 = next
              col endId = 終了.id
            """, ("items.csv", "id,shop,at,qty\nr1,s1,2027-01-01 01:00,1\nr2,s2,2027-01-01 02:00,1\nr3,s1,2027-01-01 03:00,0\nr4,s1,2027-01-01 04:00,1\nr5,s2,2027-01-01 05:00,0\n"))
            .Book("  by shop\n", "")
            .Book("  time at\n", "  by shop\n  time at\n");

    // (A pair that ends at the next to begin, of a table that reads a file and chooses of its rows: the column of when
    // each ends is calculated where the file is read, of every row of the file in the file's order, and asked there
    // which row ends each: of a table no pair is made from. Under a `sort` no row of the pair ended, opened anew, and
    // the book made from the one before told the ends it had; under a `where` the same. Asked of the rows the pair is
    // made from: the next of those the `where` keeps, in whatever order they are put. Random edits, number 1823;
    // DESIGN.md §11.458.)
    [Theory, MemberData(nameof(Hows))]
    public void A_sort_and_a_where_under_the_table_a_pair_that_ends_at_the_next_is_made_from(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key id
              col day = at.date

            pair opens from items
              by shop
              time at
              start opened = qty = 1
              end 終了 = next
              col endId = 終了.id

            table later from opens
              col 次 = count(opens after this within 3 rows)

            check count(opens where 終了 is empty) = 2
            """, ("items.csv", "id,shop,qty,at\nr1,s1,1,2027-01-01 10:00\nr2,s2,1,2027-01-01 11:00\nr3,s1,0,2027-01-01 12:00\nr4,s1,1,2027-01-02 10:00\nr5,s2,1,2027-01-02 11:00\nr6,s1,1,2027-01-03 10:00\n"))
            .Is("opens", 0, "endId", "r4")
            .Is("opens", 0, "終了", "2027-01-02 10:00:00")
            .Book("  col day = at.date\n", "  col day = at.date\n  sort day desc\n")
            .Is("opens", 0, "id", "r6")
            .Is("opens", 0, "endId", "")
            .Is("opens", 3, "endId", "r4")
            .Is("opens", 3, "終了", "2027-01-02 10:00:00")
            .Is("opens", 4, "endId", "r5")
            .Book("  sort day desc\n", "  sort day desc\n  where id != \"r4\"\n")
            .Is("opens", 2, "id", "r1")
            .Is("opens", 2, "endId", "r6")
            .Is("opens", 2, "終了", "2027-01-03 10:00:00")
            .Book("  sort day desc\n", "")
            .Is("opens", 0, "endId", "r6")
            .Book("  where id != \"r4\"\n", "")
            .Is("opens", 0, "endId", "r4");

    // (A pair of a `start` and an `end`, of such a table: which row ends each was gone along in the order of the table,
    // and under `sort at desc` the row that "ended" one was a row before it began: the rows after a row of the pair
    // were counted from there, beside a column of its end that was right. Gone along in the order of time, whatever
    // order the table shows (DESIGN.md §11.458); and of the rows the table keeps: a row its `where` leaves out ends
    // nothing, as of a pair made of a subset of the table (it ended one, read by its columns, and was no row of the
    // table to count from: two answers of one thing. Soro-Lab r148, DESIGN.md §11.535).)
    [Theory, MemberData(nameof(Hows))]
    public void A_sort_and_a_where_under_the_table_a_pair_of_a_start_and_an_end_is_made_from(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key id

            pair p from items
              by shop
              time at
              start began = qty = 1
              end ended = qty = 0
              col endId = ended.id

            table later from p
              col n = count(items after this within 2 rows)
            """, ("items.csv", "id,shop,qty,at\nr1,s1,1,2027-01-01 10:00\nr2,s1,0,2027-01-01 11:00\nr3,s1,5,2027-01-01 12:00\nr4,s1,1,2027-01-02 10:00\nr5,s1,5,2027-01-02 11:00\nr6,s1,0,2027-01-03 10:00\n"))
            .Is("later", 0, "n", "2")
            .Is("later", 1, "n", "0")
            .Book("  key id\n\npair p", "  key id\n  sort at desc\n\npair p")
            .Is("later", 0, "id", "r4")
            .Is("later", 0, "endId", "r6")
            .Is("later", 0, "n", "2")
            .Is("later", 1, "endId", "r2")
            .Is("later", 1, "n", "1")
            .Book("  sort at desc\n", "  where id != \"r2\"\n")
            .Is("p", 0, "endId", "")
            .Is("p", 1, "endId", "r6")
            .Is("later", 1, "n", "0")
            .Book("  where id != \"r2\"\n", "")
            .Is("later", 0, "n", "2");

    // (A row of a pair of runs is the rows of its run: what it counts of them follows a row that joins a run or leaves
    // it, a run cut in two by its gap, and the `by` taken out and put back. DESIGN.md §11.435.)
    [Theory, MemberData(nameof(Hows))]
    public void The_rows_of_a_run_as_its_rows_and_its_gap_and_its_by_change(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key id
              col inRuns = count(visits at this.at)

            pair visits from items
              by shop
              time at
              run began to ended gap 90min
              col n = count()
              col most = max(qty)
              col ones = count(where qty = 1)
              col firstId = began.id
              subset long where n > 1
            """, ("items.csv", "id,shop,at,qty\nr1,s1,2027-01-01 01:00,1\nr2,s2,2027-01-01 02:00,1\nr3,s1,2027-01-01 02:10,5\nr4,s1,2027-01-01 04:00,1\nr5,s2,2027-01-01 05:00,3\n"))
            .Is("visits", 0, "n", "2")
            .File("items.csv", "r4,s1,2027-01-01 04:00,1", "r4,s1,2027-01-01 03:00,7")
            .Is("visits", 0, "n", "3")
            .Is("visits", 0, "most", "7")
            .Book("gap 90min", "gap 30min")
            .Book("  by shop\n", "")
            .Book("  time at\n", "  by shop\n  time at\n")
            .File("items.csv", "r3,s1,2027-01-01 02:10,5", "r3,s2,2027-01-01 02:10,5")
            .Book("gap 30min", "gap 90min")
            .Book("  col n = count()\n", "  col n = count(where qty > 1)\n");

    // (A pair with a `where` is the pair with every row and the rows of it the condition keeps: the condition put in,
    // changed and taken out, a row that joins a run, the column it reads. DESIGN.md §11.439.)
    [Theory, MemberData(nameof(Hows))]
    public void The_rows_a_pairs_where_keeps_as_the_condition_and_its_rows_change(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key id

            pair visits from items
              by shop
              time at
              run began to ended gap 90min
              col n = count()
              col later = count(items after this same shop)
              subset long where n > 1

            pair stays from items
              by shop
              time at
              start began = qty = 1
              end ended = qty = 0
              col inside = count(items during this same shop)

            value kept = count(visits) + count(stays)
            check all(visits, n > 0)
            """, ("items.csv", "id,shop,at,qty\nr1,s1,2027-01-01 01:00,1\nr2,s2,2027-01-01 02:00,1\nr3,s1,2027-01-01 02:10,5\nr4,s1,2027-01-01 04:00,0\nr5,s2,2027-01-01 05:00,0\nr6,s1,2027-01-01 08:00,1\n"))
            .Book("  subset long where n > 1\n", "  where n > 1\n  subset long where later > 0\n")
            .Is("visits", 0, "n", "2")
            .File("items.csv", "r4,s1,2027-01-01 04:00,0", "r4,s1,2027-01-01 03:00,0")
            .Is("visits", 0, "n", "3")
            .Book("  where n > 1\n", "  where later > 0 and count() > 0\n")
            .Book("  col inside = count(items during this same shop)\n", "  col inside = count(items during this same shop)\n  where inside > 2\n")
            .Book("gap 90min", "gap 30min")
            .Book("  where later > 0 and count() > 0\n", "  sort n desc\n")
            .File("items.csv", "r6,s1,2027-01-01 08:00,1", "r6,s2,2027-01-01 05:10,1")
            .Book("  where inside > 2\n", "")
            .Book("  sort n desc\n", "  where none(items after this same shop)\n");

    // (Which row ends each of a pair of `end … = next` is told of the column of when each begins, read whole: where no
    // row began one, nothing else of the source was read, and it was taken from the version before when the column
    // came to fail on every row. Random edits, number 1686.)
    [Theory, MemberData(nameof(Hows))]
    public void The_next_of_a_pair_as_the_time_no_row_had_comes_to_fail(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key id
              col at : datetime
              col when = at

            pair p from items
              time when
              start began = qty is not empty
              end ended = next

            value open = count(p where ended is empty)
            """, ("items.csv", "id,at,qty\nr1,,1\nr2,,1\n"))
            .Book("  col when = at\n", "  col when = nope\n")
            .Book("  col when = nope\n", "  col when = at\n")
            .File("items.csv", "r1,,1", "r1,2027-01-01 01:00,1")
            .Book("  col when = at\n", "  col when = at + nope\n");

    // (A check that does not hold says the first row it counted by its place and its words: the words are a cell read,
    // and noted. Of a column that says them from another table, they stayed when that table's words changed. Random
    // edits, number 1702.)
    [Theory, MemberData(nameof(Hows))]
    public void The_words_of_the_row_a_check_names_as_they_change(string how) =>
        new Edited(how, """
            table codes from "codes.csv"
              key code

            table logs from "logs.log"
              format "{id} {code}"
              col code : codes
              col meaning = code.meaning

            check count(logs where id != "none") = 0
            """, ("codes.csv", "code,meaning\nE1,the card was declined\nE2,no answer came\n"), ("logs.log", "l1 E1\nl2 E2\n"))
            .Says("SR401")
            .File("codes.csv", "the card was declined", "refused by the bank")
            .File("codes.csv", "refused by the bank", "2027-03-01")
            .Book("  col meaning = code.meaning\n", "  col meaning = code.code\n");

    // (The rows about a moment are told by the cells of the table's column of times: read, and noted. A table of the
    // rows `around` a time, and a page that quotes them, or the marked rows with those about them, stayed as they were
    // when the formula of the times changed. Found by counting the cells read with no note, DESIGN.md §11.449.)
    [Theory, MemberData(nameof(Hows))]
    public void The_rows_about_a_moment_as_the_times_they_are_told_by_change(string how) =>
        new Edited(how, """
            value late = 0s

            table logs from "logs.csv"
              col at : datetime
              col when = at + late
              time when
              mark where id = "b"

            table near from logs
              where around 2026-01-01T10:00:10 within 15s

            value n = count(near)

            page About
              {{ logs show id around 2026-01-01T10:00:10 within 15s }}

              {{ logs show id marked within 15s }}

              {{ logs show n = count() by id where around 2026-01-01T10:00:10 within 15s }}
            """, ("logs.csv", "id,at\na,2026-01-01 10:00:00\nb,2026-01-01 10:00:10\nc,2026-01-01 10:00:20\nd,2026-01-01 11:00:10\n"))
            // (By a value the times read: nothing of the table's own lines changes, and none of its rows.)
            .Book("value late = 0s\n", "value late = 1h\n")
            .Book("value late = 1h\n", "value late = -1h\n")
            .Book("value late = -1h\n", "value late = nope\n")
            .Book("value late = nope\n", "value late = 10s\n")
            .Book("  col when = at + late\n", "  col when = at + late + 1h\n");

    // (A pair's line written twice, the first with nothing under it: the column of the second asks which row ends each
    // by the name they share, of a pair that says neither what begins nor what ends one. The book fell over as it was
    // opened. Random edits, number 1698.)
    [Fact]
    public void A_pair_whose_line_is_written_twice_is_a_book_that_opens()
    {
        var dir = TestDirs.New();
        File.WriteAllText(Path.Combine(dir, "items.csv"), "id,at,qty\nr1,2027-01-01 01:00,1\nr2,2027-01-01 02:00,0\nr3,2027-01-01 03:00,1\n");
        var wb = new Workbook("table items from \"items.csv\"\n  key id\n  col at : datetime\n\npair p from items\npair p from items\n  time at\n  start began = qty = 1\n  end ended = next\n  col took = ended - began\n\nvalue open = count(p where ended is empty)\n", dir);
        Assert.Contains(wb.Diagnostics, d => d.Severity == Severity.Error);
    }

    // (The times of a table's rows as the moments of `around`, read whole of a column: as the column changes.)
    [Theory, MemberData(nameof(Hows))]
    public void The_moments_of_around_as_the_column_of_their_times_changes(string how) =>
        new Edited(how, """
            table logs from "logs.csv"
              key id
              col at : datetime

            table falls from "falls.csv"
              key id
              col at : datetime
              col when = at

            value near = count(logs around falls.when within 30min)
            """, ("logs.csv", "id,at\nl1,2027-01-01 01:00\nl2,2027-01-01 03:00\n"), ("falls.csv", "id,at\nf1,2027-01-01 01:10\n"))
            .Book("  col when = at\n", "  col when = at + 2h\n")
            .Book("  col when = at + 2h\n", "  col when = nope\n")
            .Book("  col when = nope\n", "  col when = at\n");

    // (The column of the dates of `holidays` is found by reading the cells of its columns, and a column there that reads a
    // table worked out by the calendar, `col f_1 = count(工程.余裕 where …)`, met a cell being worked out. What was so only
    // while the column was looked for was kept: the book made from the one before said "'工程.終了' depends on itself" of
    // 余裕, the book opened anew did not. Random edits, number 675; DESIGN.md §11.366.)
    [Theory, MemberData(nameof(Hows))]
    public void A_column_of_the_holidays_that_reads_the_calendar_in_turn(string how) =>
        new Edited(how, """
            book
              holidays 休み

            table 休み
              key 日付
              col 日付 : date
              col 名前
              - 2026-12-29, 年末休暇
              - 2026-12-31, 年末休暇
              - 2027-01-01, 元日

            table 工程 from "tasks.csv"
              key 作業
              col 開始 : date
              col 日数 : int
              col 約束 : date
              col 終了 = workday(開始, 日数 - 1)
              col 余裕 = workdays(終了, 約束) - 1
            """, ("tasks.csv", "作業,開始,日数,約束\n要件,2026-12-21,4,2026-12-25\n設計,2026-12-28,5,2027-01-08\n"))
            .Book("  - 2027-01-01, 元日\n", "  - 2027-01-01, 元日\n  col f_1 = count(工程.余裕 where 余裕 > this.名前)\n")
            .Book("2026-12-31", "2026-12-91")
            .Book("  col f_1 = count(工程.余裕 where 余裕 > this.名前)\n", "  col f_1 = count(工程.余裕 where 余裕 > this.名前)\n  col f_2 = cumsum(日付)\n");

    // (A window over a column whose formula looks for the times of its table, which has none: the cells looked at to find
    // them were the window's too. Random edits, number 1459; DESIGN.md §11.404.)
    [Theory, MemberData(nameof(Hows))]
    public void A_window_over_a_column_that_looks_for_the_times_of_a_table_of_none(string how) =>
        new Edited(how, """
            table t from "app.csv" as app, "db.csv" as db
              col what
              col file = file()
              col f_1 = count(t where what is not empty during this.what to this.file)
              col f_2 = cumsum(f_1)
            """, ("app.csv", "what\none\ntwo\n"), ("db.csv", "what\nthree\nfour\n"))
            .Book("  col f_2 = cumsum(f_1)", "  col f_2 = cumsum(f_1)\n\npivot p from t\n  rows f_2\n  across f_1\n  cell count()\n  col n = count()\n  total cell, n");


    // (A cell of the file that is no number, left out: the column took its cells from the version before, where it was
    // read, and its error was said still. Random edits, number 1150; DESIGN.md §11.374.)
    [Theory, MemberData(nameof(Hows))]
    public void A_cell_that_cannot_be_read_and_is_then_left_out_is_said_no_more(string how) =>
        new Edited(how, """
            table 点 from "points.csv"
              key id
              col v : int
              col 倍 = (v ?? 0) * 2

            value 計 = sum(点.v)
            """, ("points.csv", "id,v,班\na,1,x\nb,n9,y\nc,3,y\n"))
            .Says("SR320")
            .Book("  col v : int\n", "  col v : int\n  exclude v where 班 = \"y\" \"no number\"\n").SaysNo("SR320").Is("点", 1, "倍", "0")
            .Book("  exclude v where 班 = \"y\" \"no number\"\n", "").Says("SR320");

    // (Which cells are left out is told by a value of the book, which changes and nothing else does.)
    [Theory, MemberData(nameof(Hows))]
    public void The_cells_left_out_by_a_value_that_changes(string how) =>
        new Edited(how, """
            value 上限 = 9

            table 点 from "points.csv"
              key id
              col v : int
              exclude v where n > 上限 "too many"
              col 倍 = (v ?? 0) * 2
              col 計 = countNumbers(v)

            table 写し from 点
              where v is not empty

            value 和 = sum(点.v)
            """, ("points.csv", "id,v,n\na,1,1\nb,n9,5\nc,3,3\nd,4,2\n"))
            .Says("SR320")
            .Book("value 上限 = 9", "value 上限 = 4").SaysNo("SR320").Is("点", 1, "倍", "0")
            .Book("value 上限 = 4", "value 上限 = 2").Is("点", 2, "倍", "0")
            .Book("value 上限 = 2", "value 上限 = 9").Says("SR320").Is("点", 2, "倍", "6")
            // (Left out at first, and not any more: the cells never read before are read, and what is wrong with them said.)
            .Book("value 上限 = 9", "value 上限 = 0").SaysNo("SR320")
            .Book("value 上限 = 0", "value 上限 = 8").Says("SR320").Is("点", 2, "倍", "6")
            .File("points.csv", "c,3,3", "c,3,30").Is("点", 2, "倍", "0");

    // (A column of a pair named as the key of what it is made from: the key's column is not among the pair's, and the
    // pair's key was a column that is not there, which every book of it fell over. Random edits, number 1152; DESIGN.md §11.374.)
    [Theory, MemberData(nameof(Hows))]
    public void A_column_of_a_pair_named_as_the_key_of_its_source(string how) =>
        new Edited(how, """
            table items from "items.csv"
              key 長さ
              col at : datetime

            pair 沈黙 from items
              time at
              gap 前 to 後 over 2h
              col 幅 = 後 - 前
            """, ("items.csv", "長さ,at\n1,2027-01-01 10:00\n2,2027-01-01 11:00\n3,2027-01-01 18:00\n"))
            .Book("col 幅 =", "col 長さ =").Clean().Is("沈黙", 0, "長さ", "7:00:00")
            .File("items.csv", "18:00", "19:00")
            .Book("  gap 前 to 後 over 2h\n", "  start 前 = 長さ = 1\n  end 後 = 長さ = 3\n").Clean();

    // (How many digits a column or a value is shown with, said or changed: a view of the table, a sentence and a chart
    // stood as they were shown before. Random edits, number 1243; DESIGN.md §11.375.)
    [Theory, MemberData(nameof(Hows))]
    public void How_many_digits_a_column_is_shown_with(string how) =>
        new Edited(how, """
            value 率 = 1 / 3

            about
              {{ 率 }}, {{ sum(点.v) }}, {{ first(点).v }}

              {{ 点 }}

            table 点 from "points.csv"
              key 組, 月
              col v : number
              check v < 3

            view 並び from 点
              across 月
              show v

            chart 図 from 点
              kind bar
              x 組
              y v
            """, ("points.csv", "組,月,v\na,1,1.23456\na,2,2.5\nb,1,3.14159\n"))
            .Book("  col v : number\n", "  col v : number\n  places v 1\n")
            .Book("places v 1", "places v 3")
            .Book("places v 3", "sig v 2")
            .Book("value 率 = 1 / 3\n", "value 率 = 1 / 3\nplaces 率 2\n")
            .Book("places 率 2", "places 率 4")
            .Book("  sig v 2\n", "")
            .Book("places 率 4\n", "");

    // (The column of a source of the table a `full join` is made from, of a row that came of the table joined alone: it
    // has no row there, and is empty. The aggregate made the book fall over, and the row said the source was not known.
    // Random edits, number 1350; DESIGN.md §11.379.)
    [Theory, MemberData(nameof(Hows))]
    public void Of_a_row_a_full_join_added_the_column_of_a_source_is_empty(string how) =>
        new Edited(how, """
            table 全体 from "a.csv" as 甲, "b.csv" as 乙
              col 番
                of 甲 = k
                of 乙 = k

            table 突合 from 全体
              full join 相手 on 番 = 相手番
              col 品 = 甲.m

            table 相手 from "c.csv"
              col 相手番 from "k"

            value 数 = count(突合.甲.m)
            value 乙の数 = count(突合.乙.n)
            """, ("a.csv", "k,m\n1,x\n2,y\n"), ("b.csv", "k,n\n3,z\n"), ("c.csv", "k,w\n1,p\n9,q\n"))
            .Clean().Is("突合", 0, "品", "x").Is("突合", 3, "品", "")
            .File("c.csv", "9,q", "2,q").Clean()
            .File("a.csv", "1,x", "4,x").Clean().Is("突合", 3, "品", "");

    // (A formula that reads a name nothing is called by, in an aggregate over a pivot: the pivot can be made no more
    // (the table it is made from is gone), and of its formulas nothing is told before the rows are read. The column
    // went on saying the name, where the book opened anew counted no rows. Random edits, number 1590.)
    [Theory, MemberData(nameof(Hows))]
    public void A_pivot_an_aggregate_goes_over_that_can_be_made_no_more(string how) =>
        new Edited(how, """
            table 受注 from "items.csv"
              col 数量 : int

            pivot 担当別 from 受注
              rows 担当
              col 件数 = count()

            table 商品表
              col 名

            table t from 商品表
              col f = count(担当別.件数 where 件数 = this.無い)
            """, ("items.csv", "担当,数量\n田中,1\n鈴木,2\n"))
            .Book("pivot 担当別 from 受注\n", "pivot 担当別 from 受注の\n")
            .Book("pivot 担当別 from 受注の\n", "pivot 担当別 from 受注\n");

    // (The sums of a cumsum added up while a column of times was being found, of a column that asked for it: only so
    // meanwhile, and a cell that takes one of them is not kept, whether the sum was there or is added now. The times of a
    // table made from this one were looked for after, and the fourth row of the cumsum kept "depends on itself".
    // Random edits, number 1556.)
    [Theory, MemberData(nameof(Hows))]
    public void A_cumsum_of_a_column_that_asks_for_the_times_its_table_has_not(string how) =>
        new Edited(how, """
            table 請求 from "items.csv"
              key 請求番号
              col 請求日 : date

            """, ("items.csv", "請求番号,顧客,金額,請求日,担当\nINV-1001,山田商店,120000,2026-11-02,佐々木\nINV-1002,鈴木工業,358000,2026-11-04,佐々木\nINV-1003,佐藤物産,49800,2026-11-05,森\nINV-1004,高橋電機,275000,2026-11-09,森\nINV-1005,山田商店,88000,2026-11-12,佐々木\n"))
            .Book("  col 請求日 : date\n", "  col 請求日 : date\n  subset s_1 where 顧客 is not empty during first(請求) to last(請求 where 担当 is not empty)\n  col f_2 = count(s_1 before this)\n")
            .Book("  col f_2 = count(s_1 before this)\n", "  col f_2 = count(s_1 before this)\n  col f_3 = cumsum(s_1)\n")
            .Book("  col f_3 = cumsum(s_1)\n", "  col f_3 = cumsum(s_1)\n\ntable t_9 from 請求\n  col 同じ = first(請求 where f_3 = 1).請求日\n")
            .File("items.csv", "49800", "49900");

    // (A table that keeps no row reads no cell of the column it is put in order by, and works the column out all the
    // same, as the tables are made: the column is noted as read. Not noted, the table was taken from the version before
    // while the column, which reads a subset before it is made, was made again, after the tables: it said another thing
    // than in the book opened anew. Random edits, number 1555.)
    [Theory, MemberData(nameof(Hows))]
    public void A_table_that_keeps_no_row_and_the_column_it_is_put_in_order_by(string how) =>
        new Edited(how, """
            table t_5 from 標準液
              where s_1 is not empty
              sort f_2 desc
              top 2

            table 標準液 from "items.csv"
              key 濃度
              subset s_1 where 濃度 is not empty during first(標準液) to last(標準液 where 吸光度 is not empty)
              col f_2 = count(s_1 before this)
              col f_6 = largest(t_5, len(text(濃度))).濃度

            table 他 from "other.csv"
            """, ("items.csv", "濃度,吸光度\n0.0,0.002\n0.5,0.103\n1.0,0.201\n"), ("other.csv", "a,b\n1,2\n"))
            .File("other.csv", "1,2", "1,3")
            .File("other.csv", "1,3", "1,4");

    // (Which row ends each row of a pair, asked for while it is being told: the key of the pair's source counts the
    // rows of the pair at a moment, and a row whose `by` failed is named by that key in what the pair says of it. It was
    // told again within itself for every such row, as deep as the stack went, and the rows it ran out on said their
    // formulas were too deep: more or fewer of them by how deep the book was asked from. Random edits, number 1553.)
    [Theory, MemberData(nameof(Hows))]
    public void A_key_that_counts_the_rows_of_a_pair_that_names_rows_by_it(string how)
    {
        var rows = new System.Text.StringBuilder("id,shop,qty,at\n");
        for (int i = 0; i < 300; i++) rows.Append($"r{i},{(i % 2 == 0 ? "s0" : "s9")},1,{new DateTime(2027, 1, 1).AddMinutes(i):yyyy-MM-dd HH:mm:ss}\n");
        var edited = new Edited(how, """
            table shops from "shops.csv"
              key shop

            table items from "items.csv"
              key openAt
              col shop : shops
              col qty : int
              col openAt = count(opens where shop = this.shop at this.at)

            pair opens from items
              by shop
              time at
              start opened = qty = 1
              end 終了 = next
            """, ("shops.csv", "shop,town\ns0,Kyoto\n"), ("items.csv", rows.ToString()));
        Assert.DoesNotContain(edited.Now.Diagnostics, d => d.Message.Contains("too deep"));
        edited.File("shops.csv", "s0,Kyoto", "s8,Kyoto");
        Assert.DoesNotContain(edited.Now.Diagnostics, d => d.Message.Contains("too deep"));
    }
}
