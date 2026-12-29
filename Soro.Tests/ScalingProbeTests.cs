using System.Diagnostics;
using System.Text;

namespace Soro.Tests;

/// <summary>
/// How the time of each way of writing grows with the rows: every kind of column, table, pivot, pair and question, over
/// 4,000 rows and over 16,000. Four times the rows should take about four times as long; sixteen times is a way of
/// writing worked out for every row over every row (DESIGN.md §11.173, §11.174 were found so). Not run with the
/// tests (times are no test): SORO_PROBE_LOG names a file, and each line of it is a way of writing, how many times
/// longer the larger took, and the two times.
/// </summary>
public class ScalingProbeTests
{
    static string Csv(int rows)
    {
        // (`odd`: a number, but for one cell near the end, which is none. Read as `: int` by the ways that say so, it
        // is a cell that failed, late enough that every row asked in turn before it would be.)
        var sb = new StringBuilder("id,at,kind,who,gid,price,qty,msg,odd,tag,tenth\n");
        var start = new DateTime(2027, 1, 1);
        string[] words = ["started", "failed to connect", "timed out after 30s", "done", "retry 3 of 5"];
        for (int i = 0; i < rows; i++)
            sb.Append('r').Append(i).Append(',').Append(start.AddSeconds(i * 7).ToString("yyyy-MM-dd HH:mm:ss")).Append(',').Append("abcde"[i * 7 % 5]).Append(",w").Append(i * 13 % 50)
              .Append(",g").Append(i / 10).Append(',').Append(1 + i * 37 % 997).Append(',').Append(i % 9).Append(',').Append(words[i * 3 % 5]).Append(' ').Append(i % 100)
              .Append(',').Append(i == rows - 7 ? "x" : (i * 11 % 600).ToString()).Append(',').Append(i % 3 == 0 ? "t" + i % 7 : "")
              .Append(',').Append(i % 10 == 4 ? "x" : (i * 7 % 500).ToString()).Append('\n');
        return sb.ToString();
    }

    const string Head = """
        value floor = 500
        table kinds
          key kind
          col label
          col weight : int
          - a, Apples, 1
          - b, Bread, 2
          - c, Cheese, 3
          - d, Dates, 4
          - e, Eggs, 5

        table t from "big.csv"
          key id
          col price : int
          col qty : int

        """;

    // Each: a name, lines under `table t`, and blocks after it.
    static readonly (string Name, string Under, string After)[] Cases =
    [
        ("(the table alone)", "", ""),
        ("own row", "  col a = price * qty\n  col b = if(price > floor, \"dear\", \"cheap\")\n", ""),
        ("prev next cumsum", "  col a = prev(price)\n  col b = next(price)\n  col c = cumsum(qty)\n", ""),
        ("prev next cumsum by kind", "  col a = prev(price by kind)\n  col b = next(at by kind)\n  col c = cumsum(qty by kind)\n", ""),
        ("prev next cumsum by gid (many groups)", "  col a = prev(price by gid)\n  col b = next(at by gid)\n  col c = cumsum(qty by gid)\n", ""),
        // (A cell of `by` that failed is a mistake of the rows whose answer it may stand in: one of them, and one in ten
        // rows over many groups, where each group's order takes in all those rows. And a `where` that fails so. Code
        // review of 2026-12-21, low; DESIGN.md §11.355.)
        ("windows by a column with a cell that failed", "  col odd : int\n  col a = prev(price by odd)\n  col b = next(at by odd)\n  col c = cumsum(qty by odd)\n", ""),
        ("windows by gid, one row in ten of no group", "  col tenth : int\n  col grp = if(tenth >= 0, gid, gid)\n  col a = prev(price by grp)\n  col b = next(at by grp)\n", ""),
        ("next where that fails on one row in ten", "  col tenth : int\n  col a = next(at where tenth > 100)\n  col b = prev(price where tenth > 100 by kind)\n", ""),
        ("pair to next by a column with cells that failed", "  col tenth : int\n  col grp = if(tenth >= 0, gid, gid)\n", "pair runs from t\n  by grp\n  time at\n  start began = qty = 0\n  end ended = next\n  col took = ended - began\n  col n = count(t during this)\n"),
        ("pair by a column with cells that failed", "  col tenth : int\n  col grp = if(tenth >= 0, gid, gid)\n", "pair jobs from t\n  by grp\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col took = ended - began\n  col n = count(t during this)\n"),
        // (Of a table that chooses its rows, where what the pair goes along is calculated of the rows chosen: Workbook.OverRows.)
        ("pair of a table with a where", "  where qty != 3\n", "pair jobs from t\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col took = ended - began\n"),
        ("pair of a sorted table", "  sort at\n", "pair jobs from t\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col took = ended - began\n"),
        ("pair of gaps of a table with a where", "  where qty != 3\n", "pair quiet from t\n  time at\n  gap since to until over 1h\n"),
        ("pair of runs by gid of a sorted table with a where", "  where qty != 3\n  sort at\n", "pair close from t\n  by gid\n  time at\n  run began to ended gap 1h\n  col n = count()\n"),
        ("cumsum by kind sort price", "  col c = cumsum(qty by kind sort price)\n", ""),
        ("prev sort price", "  col c = prev(id sort price)\n", ""),
        ("rank", "  col a = rank(sort price desc)\n  col b = rank(by gid sort qty)\n  col c = rank(where kind = \"a\" by kind sort at)\n", ""),
        ("last N", "  col a = avg(price last 3)\n  col b = max(qty by gid sort at last 5)\n  col c = sum(qty where kind = \"a\" by kind last 10)\n", ""),
        ("next where", "  col a = next(at where kind = \"a\")\n  col b = prev(price where qty > 4)\n", ""),
        ("next where by who", "  col a = next(at where kind = \"a\" by who)\n", ""),
        ("next minus own", "  col a = next(at) - at\n  col b = at - prev(at by who)\n", ""),
        // (A condition the same whatever row asks: found once, not once a row. A part of a column, a column of a mark, of
        // the row a column names, and what is found or added up of another table. Soro-Lab r110, DESIGN.md §11.404.)
        ("same for every row: a part of a column", "  col a = count(where id = first(t where at.date = 2027-01-01 and qty = 3).id)\n  col b = count(where price > avg(price where at.date = 2027-01-01))\n", ""),
        ("same for every row: a column of a mark", "  col a = first(t where price = one.price and at > one.at).id\n  col b = count(where at > one.at and qty != one.qty)\n  col c = count(where kind = \"b\" after one.at)\n", "value one = first(t where kind = \"b\")\n"),
        ("same for every row: a column of the row a column names", "  col kind : kinds\n  col a = first(t where kind.weight = 3 and qty = 4).id\n  col b = count(where kind.weight > 3)\n", ""),
        ("same for every row: a row found in a condition", "  col a = first(t where kind != first(kinds where weight = 1).kind and price != first(t where qty = 5).price).id\n  col b = count(where qty != first(kinds where weight = 3).weight)\n", ""),
        ("same for every row: another table added up in a condition", "  col a = last(t where qty != max(kinds.weight) and price != count(kinds)).id\n  col b = count(where qty != sum(kinds.weight where label has \"r\") and price != 3)\n", ""),
        ("a pivot sorted by a column of the row it holds", "", "pivot p from t\n  rows gid\n  col r = first(t same gid)\n  sort r.at desc\nvalue w = largest(t by gid, first(t same gid).price).gid\n"),
        ("groups that run by steps", "", "value w = count(t by d = floor(at, 1h) every 1h having count() = 0)\ntable s from t\n  sort at.date desc, id\n"),
        ("whole column aggregates", "  col a = price / sum(price)\n  col b = avg(price)\n  col c = median(price)\n  col d = max(at)\n", ""),
        ("countDistinct percentile", "  col a = countDistinct(who)\n  col b = percentile(price, 95%)\n", ""),
        ("aggregates by kind", "  col a = sum(price same kind)\n  col b = avg(price same kind)\n  col c = median(price same kind)\n", ""),
        ("aggregates by gid (many groups)", "  col a = sum(price same gid)\n  col b = max(same gid at)\n  col c = count(id same gid)\n", ""),
        // (A weighted average and the values listed, of the rows the same as the one that asks; over the whole column;
        // and a number turned into a unit the book declares, row by row. DESIGN.md §11.495, §11.499, §11.489.)
        ("weighted average and list by a column", "  col a = avg(price weight qty same kind)\n  col b = avg(price weight qty same gid)\n  col c = listDistinct(kind same gid)\n  col d = listDistinct(who same kind)\n", "value w = avg(t.price weight t.qty)\nvalue l = listDistinct(t.who)\n"),
        ("a unit turned into another, row by row", "  col a = price * 1個 in ダース\n  col b = sum(price * 1個 in ダース same kind)\n", "unit 個\nunit ダース = 12個\n"),
        ("aggregates by two columns", "  col a = sum(price same kind, who)\n  col b = count(id same who, gid)\n", ""),
        ("aggregate where", "  col a = sum(price where kind = \"a\")\n  col b = count(where price > floor)\n", ""),
        ("aggregate where by kind", "  col a = count(where price > floor same kind)\n  col b = sum(price where qty > 4 same who)\n", ""),
        ("aggregate of a formula", "  col a = sum(price * qty)\n  col b = max(price * qty same kind)\n", ""),
        ("aggregate of a formula by gid", "  col a = sum(price * qty same gid)\n", ""),
        ("lookup by type", "  col kind : kinds\n  col a = kind.label\n  col b = price * kind.weight\n", ""),
        ("lookup by key", "  col a = kinds[kind].label\n  col b = t[id].price\n", ""),
        ("first of a table", "  col a = first(t where kind = \"a\").price\n  col b = last(t where price > floor).id\n", ""),
        ("first by", "  col a = first(t where kind = \"a\" same who).price\n  col b = last(t same gid).id\n", ""),
        ("same as a row named", "  col up = price > 990\n", "table s from t\n  where up\n  sort at\n  col a = prev(t.price by kind)\n\nmark m = last(t where up)\nvalue a = count(t before m same kind, who)\nvalue b = sum(t.price before last(t where up) same gid)\nvalue c = first(t after m same kind).at\n"),
        ("the same as the row that asks, by time", "  col a = first(t where qty > 4 after this same gid).id\n  col b = count(t before this.at within 10min same kind)\n  subset big where price > 500\n    subset bigger where price > 900 and prev(qty by kind) > 2\n    others rest\n", "check all(t where price > 0 by gid, any(where qty >= 0))\n"),
        ("the same as the row an end or a time is of", "  col a = first(t where qty > 4 after this.at same gid).id\n", "pair ran from t\n  by who\n  time at\n  run came to left gap 10min\n  col a = first(t after this.left same gid).id\n  col b = count(t after this.left.at within 1h same kind)\n  col c = count(t during this)\n"),
        ("a key empty where it asks", "  col k = match(msg, \"failed (\\d)\")\n", "check all(t where price > 0, any(t where qty > 4 same k))\n"),
        ("first after", "  col a = first(t where kind = \"b\" after this.at).at\n", ""),
        ("first after within", "  col a = first(t where kind = \"b\" after this.at within 1min).at\n", ""),
        ("count before", "  col a = count(t before this.at)\n", ""),
        ("count after within", "  col a = count(t after this.at within 1min)\n", ""),
        ("around within", "  col a = count(t around this.at within 1min)\n  col b = any(t where kind = \"b\" around this.at within 1s)\n  col c = sum(t.qty where kind = \"a\" around this.at within 1min)\n", ""),
        ("claims of so many rows, not so", "", "check all(t where kind = \"a\", any(t where msg has \"failed\" after this within 1 rows same gid))\ncheck all(t, any(t where kind = \"b\" before this within 1 rows))\ncheck all(t where kind = \"a\", any(t where price < 0 after this within 2 rows))\n"),
        ("around within, in rows", "  col a = count(t around this within 3 rows)\n  col b = any(t where kind = \"b\" after this within 5 rows same gid)\n  col c = first(t where msg has \"failed\" before this within 9 rows).id\n  subset failed where msg has \"failed\"\n  col d = count(failed after this within 4 rows)\n  col e = count(where around failed within 1 rows)\n", ""),
        ("around before and after", "  col a = count(t around this.at before 10s after 1min)\n  col b = any(t where kind = \"b\" around this.at after 1s)\n  col c = sum(t.qty where kind = this.kind around this.at before 1min)\n", ""),
        ("around within, and the asker's text", "  col a = count(t where msg starts left(this.msg, 3) around this.at within 1min)\n  col b = first(t where kind != this.kind2 around this.at within 1min).id\n  col kind2 = if(qty > 2, \"a\", \"b\")\n", ""),
        ("any all", "  col a = any(t where price > 990)\n", "check all(t where price > 0, qty >= 0)\n"),
        ("text", "  col a = msg has \"failed\"\n  col b = len(msg)\n  col c = match(msg, \"(\\d+)$\")\n  col d = shape(msg)\n  col e = leftOf(msg, \" \")\n", ""),
        ("count distinct shapes", "  col s = shape(msg)\n  col n = count(id same s)\n", ""),
        ("date parts", "  col d = at.date\n  col h = at.hour\n  col n = count(id same d)\n", ""),
        ("check warn mark total", "  col a = price * qty\n  total a, qty\n  check price > 0\n  warn qty < 9\n  mark where price > 990\n", ""),
        ("where sort top", "", "table u from t\n  where price > floor\n  sort price desc, id\n  col n = cumsum(qty)\n\ntable v from t\n  sort at desc\n  top 100\n"),
        ("where on a computed column", "  col big = price * qty > 2000\n", "table u from t\n  where big\n  col r = prev(price)\n"),
        ("join small", "", "table j from t\n  join kinds on kind\n  col w = price * weight\n"),
        ("join groups", "", "pivot g from t\n  rows gid\n  col n = count()\n\ntable j from t\n  join g on gid\n  col share = 1 / n\n"),
        ("join same size", "", "table other from \"big2.csv\"\n  key id\n\ntable j from t\n  join other on id\n"),
        ("left join same size", "", "table other from \"big2.csv\"\n  key id\n\ntable j from t\n  left join other on id\n"),
        ("compare same size", "", "table other from \"big2.csv\"\n  key id\n\ncompare c from t with other on id\n  col more = other.price - price\n"),
        ("compare by a column of few values", "", "table other from \"big2.csv\"\n\ncompare c from t with other on kind\n  except id\n"),
        ("another table added up by a column", "", "table per from kinds\n  col n = count(t.id same kind)\n  col s = sum(t.price same kind)\n  col m = max(t.at same kind)\n"),
        ("another table: a condition of the row asking", "", "table per from kinds\n  col n = count(t.id where qty > this.weight)\n"),
        ("big asks big by a column", "", "table other from \"big2.csv\"\n  col n = count(t.id same gid)\n  col s = sum(t.price same who)\n"),
        ("big asks big: first by", "", "table other from \"big2.csv\"\n  col p = first(t where kind = \"a\" same gid).price\n"),
        ("pivot few", "", "pivot p from t\n  rows kind\n  across who\n  cell sum(price)\n  col n = count()\n  col med = median(price)\n  col d = countDistinct(gid)\n  total cell, n\n"),
        ("pivot many groups", "", "pivot p from t\n  rows gid\n  col n = count()\n  col s = sum(price)\n  col m = max(at)\n  col med = median(price)\n  col f = first(id)\n"),
        ("pivot two keys", "", "pivot p from t\n  rows who, kind\n  col n = count()\n  col s = sum(price)\n"),
        ("pivot conditions", "", "pivot p from t\n  rows who\n  col n = count(where price > floor)\n  col s = sum(price where kind = \"a\")\n  col w = max(next(at) - at)\n"),
        ("pivot many groups conditions", "", "pivot p from t\n  rows gid\n  col n = count(where price > floor)\n  col w = max(next(at) - at)\n  col above = count(where price > avg(price))\n"),
        ("pivot by a formula every day", "", "pivot p from t\n  rows day = at.date every day\n  across kind\n  cell count()\n"),
        ("pivot of a pivot", "", "pivot p from t\n  rows gid\n  col n = count()\n  col s = sum(price)\n\npivot q from p\n  rows n\n  col groups = count()\n  col most = max(s)\n"),
        ("pivot sort top", "", "pivot p from t\n  rows gid\n  col s = sum(price)\n  sort s desc\n  top 20\n"),
        ("table from a pivot's rows", "", "pivot p from t\n  rows gid\n  col s = sum(price)\n\ntable big from p\n  where s > 4000\n  col r = cumsum(s)\n"),
        ("pair", "", "pair jobs from t\n  by gid\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col took = ended - began\n"),
        ("run of a pair", "", "pair ran from t\n  by who\n  time at\n  run came to left gap 10min\n  col n = count(t during this same who)\n  col lastId = left.id\n  col away = came - prev(left by who)\n"),
        ("run of a pair by the usual gap", "", "pair ran from t\n  by who\n  time at\n  run came to left gap usual\n"),
        ("gap", "", "pair quiet from t\n  by who\n  time at\n  gap before to after over 10min\n"),
        ("the row that ends a pair", "  col endOf = first(jobs at this.at).ended.price\n", "pair jobs from t\n  by gid\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col endId = ended.id\n"),
        ("held against a column of a pair", "", "pair jobs from t\n  by gid\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col e = ended.price\n  col more = count(t where price > this.e)\n"),
        ("held against the row that ends a pair", "", "pair jobs from t\n  by gid\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col more = count(t where price > this.ended.price)\n"),
        ("several sources", "", "table other from \"big2.csv\"\n\ntable all from t as a, other as b\n  col when\n    of a = at\n    of b = at\n  col n\n    of a = price\n    of b = price\n  sort when\n  col gap = when - prev(when)\n"),
        ("quotes", "", "about\n  {{ count(t.id) }} {{ sum(t.price where kind = \"a\") }}\n\n  {{ t show id, price where price > 990 }}\n\n  {{ t show who, count() by who }}\n\n  {{ t show gid, count() by gid }}\n\n  {{ t show id, msg around 2027-01-01 01:00:00 within 1min }}\n"),
        ("view and chart", "", "pivot p from t\n  rows who\n  across kind\n  cell sum(price)\n  col s = sum(price)\n\nchart c from p\n  kind bar\n  y s\n"),
        ("big asks big: where a column equals the asking row's", "", "table other from \"big2.csv\"\n  col mine = gid\n  col n = count(t.id where gid = this.mine)\n"),
        ("big asks big: where a column is over the asking row's", "", "table other from \"big2.csv\"\n  col least = price\n  col n = count(t.id where price > this.least)\n"),
        ("same table: where a column equals a formula of the row", "  col half = qty\n  col n = count(where qty = this.half)\n", ""),
        ("first sort", "  col a = smallest(t where kind = \"a\", price).id\n  col b = largest(t same who, price).id\n", ""),
        ("has any, in", "  col a = msg has any (\"failed\", \"timed\")\n  col b = kind in (\"a\", \"b\")\n  col n = count(where kind in (\"a\", \"b\"))\n", ""),
        ("only, countDistinct by", "  col a = countDistinct(who same kind)\n  col b = only(kind same gid)\n", ""),
        ("during a pair's row", "", "pair jobs from t\n  by gid\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col n = count(t during this)\n  col bad = count(t where msg has \"failed\" during this)\n"),
        ("during a pivot's row", "", "pivot p from t\n  rows gid\n  col n = count(t during this)\n  col bad = count(t where msg has \"failed\" during this)\n"),
        ("subset: counted and the last before", "  subset failed where msg has \"failed\"\n  col n = count(where failed and who = this.who)\n  col last = last(failed before this.at).id\n", "value all = count(t where failed)\n"),
        ("around the rows of a subset", "  subset failed where msg has \"failed\"\n  col near = count(where kind = \"a\" around failed within 1min)\n  col two = count(where kind = \"b\" around failed, 2027-01-01 03:00:00 within 30s)\n", ""),
        ("during to next", "", "pair jobs from t\n  by who\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col n = count(t during this to next)\n"),
        ("at: the row of a pair a row is in", "  col job = first(jobs at this.at).began\n  col mine = count(jobs where gid = this.gid at this.at)\n  col done = count(jobs where ended is not empty at this.at)\n", "pair jobs from t\n  by who\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n"),
        ("at: the run of a pivot a row is in", "  col run = first(p at this.at).from\n", "pivot p from t\n  where kind = \"a\"\n  rows run = runs(at gap 30s)\n  col from = min(at)\n"),
        ("at: the rows of a time", "  col same = count(t at this.at)\n", ""),
        ("pair end column, after the start", "", "pair jobs from t\n  by gid\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col firstFail = first(t where msg has \"failed\" after this.began).at\n  col before = count(t before this.began within 1min)\n"),
        ("runs", "", "pivot p from t\n  rows who, run = runs(at gap 5min)\n  col n = count()\n  col from = min(at)\n"),
        ("runs by the usual gap", "  col run = runs(at gap usual by who)\n", "pivot p from t\n  where kind = \"a\"\n  rows runs(at gap usual)\n  col n = count()\n  col from = min(at)\n"),
        ("the first and the last row of a run", "  col up = runStart(at gap 5min by who)\n  col down = runEnd(at gap usual by who)\n  col since = last(t where runStart(at gap usual by who) and who = this.who before this.at).at\n", ""),
        ("pivot row asks the log", "", "pivot p from t\n  rows gid\n  col began = min(at)\n  col before = count(t before this.began)\n  col soon = any(t where msg has \"failed\" after this.began within 1min)\n"),
        ("marks named", "", "mark worst = first(t where price > 990)\nvalue since = count(t after worst)\nabout\n  {{ t show id, msg around worst within 1min }}\n\n  {{ first(t where msg has \"failed\" after worst).at - worst.at }}\n"),
        ("questions", "  mark where price > 990\n", string.Concat(new[] { "t overview", "t show who, count(), median(price) by who", "t show gid, n = count() by gid having n > 9", "t show id, msg around 2027-01-01 03:00:00 within 5min", "t show id, price where msg has \"failed\" sort price desc top 20", "t show count() by shape(msg)", "t show day = at.date, count() by day", "t marked within 3 rows", "t show id around (t where price > 990) within 2 rows same gid" }.Select(q => "// ask: " + q + "\n"))),
        ("a condition with an aggregate in it", "  col a = count(where price > avg(price))\n  col b = sum(qty where price >= median(price))\n", ""),
        ("a condition with an aggregate by a column in it", "  col a = count(where price > avg(price same kind))\n", ""),
        ("a condition with a window in it", "  col a = count(where price > prev(price))\n", ""),
        ("big asks big: an aggregate in the condition", "", "table other from \"big2.csv\"\n  col n = count(t.id where price > avg(price))\n"),
        ("big asks big: two columns of the row asking", "", "table other from \"big2.csv\"\n  col least = price\n  col mine = kind\n  col n = count(t.id where price > this.least and kind = this.mine)\n  col f = first(t where gid = this.gid2 and qty >= this.few).id\n  col gid2 = gid\n  col few = qty\n"),
        ("big asks big: equal on two columns", "", "table other from \"big2.csv\"\n  col k2 = kind\n  col w2 = who\n  col n = count(t.id where kind = this.k2 and who = this.w2)\n"),
        ("sum after", "  col a = sum(qty after this.at)\n  col b = avg(price before this.at)\n", ""),
        ("sum after within", "  col a = sum(qty after this.at within 1h)\n  col b = max(price before this.at within 1h)\n", ""),
        ("a formula added up after", "  col a = sum(price * qty after this.at)\n  col b = max(price * qty before this.at within 1h)\n  col c = avg(price - qty after this.at)\n", ""),
        ("min max after", "  col a = max(price after this.at)\n  col b = min(price before this.at)\n", ""),
        ("big asks big: sum over", "", "table other from \"big2.csv\"\n  col least = price\n  col s = sum(t.qty where price > this.least)\n  col m = max(t.qty where price <= this.least)\n"),
        ("pair: sum during", "", "pair jobs from t\n  by who\n  time at\n  start began = qty = 0\n  end ended = qty = 5\n  col s = sum(t.price during this to next)\n"),
        ("first after, a table not in time order", "", "table u from t\n  sort price\n  col a = first(u where kind = \"b\" after this.at).id\n  col b = last(u before this.at).id\n"),
        ("same table: this row's column, over and equal", "  col run = sum(qty where at <= this.at)\n  col dearer = count(where kind = this.kind and price > this.price)\n  col same = count(where who = this.who)\n", ""),
        ("same table: this row's column in a formula", "  col near = count(where price > this.price - 10 and price < this.price + 10)\n", ""),
        ("a failed cell: in the column over the asking row's", "  col odd : int\n  col over = count(where odd > this.qty and kind = \"a\")\n  col f = first(t where odd > this.price).id\n", ""),
        ("a failed cell: in the column that equals the asking row's", "  col odd : int\n  col same = count(where odd = this.qty)\n  col some = count(where odd = this.qty and msg has \"done\")\n", ""),
        ("a failed cell: in one of two columns held against the asking row", "  col odd : int\n  col same = count(where odd = this.qty and kind = this.kind)\n  col over = count(where kind = this.kind and odd >= this.price)\n  col soon = count(where odd >= this.qty after this.at within 1min)\n  col f = first(t where odd > this.price and kind = this.kind).id\n", ""),
        ("a failed cell: in what is asked of the rows found", "  col odd : int\n  col near = count(where odd + this.qty > 500 around this.at within 1min)\n  col held = count(where odd + this.qty > 500 at this.at)\n", ""),
        ("a row that holds nothing asks for the rows equal to it", "  col n = count(where tag = this.tag)\n  col dearer = count(where tag = this.tag and price > this.price)\n  col next = first(t where tag = this.tag after this.at).id\n  col some = count(where tag = this.tag and msg has \"done\")\n", ""),
        ("what the asking row holds against a column failed", "  col none = price / (qty - qty)\n  col a = count(where kind = this.kind and price > this.none)\n  col b = count(where price = this.none and msg has \"nothing\")\n  col c = first(t where qty = this.none and kind = this.kind).id\n  col d = count(where qty >= this.none after this.at within 1min)\n", ""),
        ("a tenth of the cells of the column held against the asking row failed", "  col tenth : int\n  col a = count(where tenth > this.price and gid = this.gid2)\n  col gid2 = \"g\" + text(qty * 3 + 1)\n  col b = first(t where tenth >= this.qty and who = this.who after this.at within 5min).id\n  col c = count(where tenth = this.qty and gid = this.gid2 and kind = \"a\")\n", ""),
        ("what is held against a column is of another sort than its cells", "  col a = sum(qty where qty >= this.at and price = this.kind)\n  col b = count(where price = this.msg and kind = this.kind)\n  col c = first(t where qty > this.who and msg has \"nothing\").id\n", ""),
        ("a time that is none", "  col a = count(where kind = this.kind after this.msg)\n  col b = first(t where kind = \"b\" during this.at).id\n  col c = count(where who = this.who before this.at within this.msg)\n", ""),
        ("value over the table","","value a = sum(t.price where kind = \"a\")\nvalue b = count(t.id where price > floor)\nvalue c = max(t.at) - min(t.at)\nvalue d = countDistinct(t.who)\n"),
        ("an aggregate over the groups of a table, on every row", "  col a = max(t by gid, count())\n  col b = count(t by gid, kind having count() > 2)\n  col c = largest(t by who, count()).who\n", "value v = only(t by k = id, count())\n"),
    ];

    static readonly string[] Asked = ["t overview", "t show who, count(), median(price) by who", "t show gid, n = count() by gid having n > 9", "t show id, msg around 2027-01-01 03:00:00 within 5min", "t show id, price where msg has \"failed\" sort price desc top 20", "t show count() by shape(msg)", "t show day = at.date, count() by day", "t marked within 3 rows", "t show id around (t where price > 990) within 2 rows same gid"];

    static (double Ms, string Wrong) Timed(string book, string dir)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var watch = Stopwatch.StartNew();
        try
        {
            var wb = new Workbook(book, dir, stop: stop.Token);
            foreach (var t in wb.Tables)
                foreach (var c in t.Columns)
                    for (int r = 0; r < t.RowCount; r++) { if (watch.Elapsed.TotalSeconds > 40) return (-1, "over 40 s reading cells"); wb.GetCell(t, r, c); }
            BookModel.Build(wb);
            foreach (var t in wb.Tables) wb.MarkedRows(t);
            foreach (var q in Asked) if (book.Contains("// ask: " + q)) { var said = wb.Query(q); if (said.Contains("error") || said.Contains("unknown") || said.Contains("cannot")) return (watch.Elapsed.TotalMilliseconds, "query: " + said.Replace("\n", " ")[..Math.Min(160, said.Length)]); }
            var wrong = Variants.All(wb).FirstOrDefault(d => d.Severity == Severity.Error);
            return (watch.Elapsed.TotalMilliseconds, wrong == null ? "" : wrong.ToString()[..Math.Min(150, wrong.ToString().Length)]);
        }
        catch (OperationCanceledException) { return (-1, "given up after 25 s"); }
    }

    // With the tests, every time: no way of writing takes the rows times the rows. Each over 4,000 rows, once; the
    // slowest of them takes a quarter of a second where the tests are built to be stepped through, and one worked out
    // for every row over every row took from two seconds to more than twenty-five (DESIGN.md §11.174, §11.175). So
    // one that takes over two seconds is looked at again, over 1,000 rows and over 4,000, and is the mistake where
    // four times the rows still take over two seconds and more than nine times as long: a machine that is slow, or
    // busy with the other tests, is slow for both. (The times themselves are no test, and are not written: the probe
    // below does that, when asked. What was found by it had to be looked for by hand after every change to the ways
    // rows are found: code review of 0.3.1, J.)
    [Fact]
    public void No_way_of_writing_takes_the_rows_times_the_rows()
    {
        const double Slow = 2000;
        var (small, large) = (TestDirs.New(), TestDirs.New());
        foreach (var (dir, rows) in new[] { (small, 1000), (large, 4000) })
        {
            File.WriteAllText(Path.Combine(dir, "big.csv"), Csv(rows));
            File.WriteAllText(Path.Combine(dir, "big2.csv"), Csv(rows));
        }
        Timed(Head + Cases[1].Under, small);      // (warm)
        var slow = new List<string>();
        foreach (var (name, under, after) in Cases)
        {
            string book = Head + under + "\n" + after;
            var once = Timed(book, large);
            if (once.Ms >= 0 && once.Ms < Slow) continue;
            var (few, many) = (Timed(book, small), Timed(book, large));
            if (many.Ms >= 0 && (many.Ms < Slow || few.Ms > 0 && many.Ms / few.Ms < 9)) continue;
            // (And once more, before it is said: the other tests run beside this one, and took the machine for the
            // 4,000 rows and not for the 1,000, twice in some ten runs of all the tests in a Debug build, where this
            // test alone passes in 12 s. What is worked out for every row over every row is so both times.)
            (few, many) = (Timed(book, small), Timed(book, large));
            if (many.Ms >= 0 && (many.Ms < Slow || few.Ms > 0 && many.Ms / few.Ms < 9)) continue;
            slow.Add($"{name}: {(few.Ms < 0 ? few.Wrong : $"{few.Ms:F0} ms")} over 1,000 rows, {(many.Ms < 0 ? many.Wrong : $"{many.Ms:F0} ms")} over 4,000");
        }
        Assert.True(slow.Count == 0, "Worked out for every row over every row, by how long four times the rows take:\n" + string.Join("\n", slow));
    }

    [Fact]
    public void How_the_time_of_each_way_of_writing_grows_with_the_rows()
    {
        string log = Environment.GetEnvironmentVariable("SORO_PROBE_LOG") ?? "";
        if (log.Length == 0) return;
        // (SORO_PROBE_ROWS=16000,64000: other sizes; SORO_PROBE_ONLY=first after;date parts: the ways whose names hold
        // one of those, to look again at what came out far from four times, where small times leave the ratio loose.)
        int[] sizes = Environment.GetEnvironmentVariable("SORO_PROBE_ROWS") is { Length: > 0 } rows ? [.. rows.Split(',').Select(int.Parse)] : [4000, 16000];
        string[] only = Environment.GetEnvironmentVariable("SORO_PROBE_ONLY") is { Length: > 0 } names ? names.Split(';') : [];
        var dirs = sizes.Select(n =>
        {
            var dir = TestDirs.New();
            File.WriteAllText(Path.Combine(dir, "big.csv"), Csv(n));
            File.WriteAllText(Path.Combine(dir, "big2.csv"), Csv(n));
            return dir;
        }).ToArray();
        Timed(Head + Cases[1].Under, dirs[0]);      // (warm)
        foreach (var (name, under, after) in Cases)
        {
            if (only.Length > 0 && !only.Any(o => name.Contains(o, StringComparison.Ordinal))) continue;
            string book = Head + under + "\n" + after;
            var small = Timed(book, dirs[0]);
            small = Timed(book, dirs[0]) is var again && again.Ms >= 0 && (small.Ms < 0 || again.Ms < small.Ms) ? again : small;
            var large = small.Ms < 0 || small.Ms > 8000 ? (-1, "not run") : Timed(book, dirs[1]);
            large = large.Item1 > 0 && Timed(book, dirs[1]) is var twice && twice.Ms > 0 && twice.Ms < large.Item1 ? twice : large;
            string ratio = small.Ms > 0 && large.Item1 > 0 ? (large.Item1 / small.Ms).ToString("F1") : "?";
            File.AppendAllText(log, $"{ratio,6}x  {small.Ms,9:F0} ms  {large.Item1,9:F0} ms  {name}{(small.Wrong.Length > 0 ? "   !! " + small.Wrong : "")}{(large.Item2.Length > 0 && large.Item2 != small.Wrong ? "   !! " + large.Item2 : "")}\n");
        }
    }
}
