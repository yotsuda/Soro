using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Soro;

/// <summary>
/// A file of a database read as a folder of its tables (DESIGN.md §11.317): SQLite (`from "History/urls"`, `from
/// "cases/*/state.sqlite/jobs"`) and LiteDB 5 (`from "execution_log_data/*.v5.db/LogMessage"`, a collection). Which it is,
/// its first bytes say (<see cref="Workbook.Database"/>), not its name: Chrome's `History` has none. It is for reading.
///
/// A table is written once into the folder its database is unpacked into (<see cref="Packed"/>): of SQLite as a CSV file,
/// with its rows' places beside it (their `rowid`: `History/urls:1234`, which does not change as other rows are deleted);
/// of LiteDB as rows of JSON, one document a line, read as any rows of JSON are (a row's place is its line). Everything that
/// reads a file reads that.
///
/// The database itself is never opened: a program that has it open (a browser, a robot) may hold it, and SQLite writes
/// beside a database it reads (`-shm`) and may fold its log (`-wal`) into it. It is copied, with its log, and the copy read.
/// </summary>
public static class Databases
{
    /// <summary>What is said when something would write to a table of a database.</summary>
    public const string ReadOnly = "A table of a database is read as a table: Soro does not write to it. Nothing was changed.";

    /// <summary>
    /// The endings a database is written with, by which a name in a book without quotes is a file (`from app.db/events`)
    /// and VS Code watches it (editors/vscode/src/extension.ts says them again). Which a file is, its bytes say: a
    /// database of any other name, or of none, is read all the same, its name in quotes.
    /// </summary>
    public static readonly string[] Endings = [".db", ".db3", ".s3db", ".sl3", ".sqlite", ".sqlite3", ".sqlitedb", ".vscdb"];

    /// <summary>Whether a file is a database read as a folder of its tables (by its first bytes).</summary>
    public static bool Is(FileInfo file) => Workbook.Database(file) != null;

    /// <summary>
    /// What is written beside a database while a program writes it, which holds rows not yet in it: SQLite's log (`-wal`),
    /// LiteDB 5's (`-log` before its ending, `x-log.db`). Of the folder it is unpacked into: a new log is another folder.
    /// </summary>
    public static FileInfo[] Logs(FileInfo database)
    {
        var log = new FileInfo(Workbook.Database(database) == "SQLite" ? database.FullName + "-wal"
            : Path.Combine(database.DirectoryName ?? ".", Path.GetFileNameWithoutExtension(database.Name) + "-log" + database.Extension));
        return log.Exists ? [log] : [];
    }

    /// <summary>Whether a file is a table of a database, as it was written out of it.</summary>
    public static bool Holds(string file) =>
        Packed.IsUnpacked(file) && Path.GetDirectoryName(Packed.Shown(file)) is { } of && Is(new FileInfo(of));

    /// <summary>A table's name as the file it was written to is named (`urls` of `urls.csv`, `LogMessage` of `LogMessage.jsonl`).</summary>
    internal static string Unescape(string file) =>
        Sheets.Unescape(file.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) ? file[..^6] + ".csv" : file);

    /// <summary>
    /// The tables of a database a path into it names, each written into <paramref name="folder"/> when first named.
    /// <paramref name="rest"/>: what follows the database in the path, a table's name or a pattern of names (`log_*`);
    /// none names its one table. InvalidDataException: it cannot be read, or names no table it has.
    /// </summary>
    internal static FileInfo[] Files(FileInfo database, string[] rest, string folder)
    {
        if (rest.Length > 1) return [];
        var kind = Workbook.Database(database);
        bool lite = kind != "SQLite";
        if (kind == "LiteDB 4")
            throw new InvalidDataException($"{database.Name} is a database of LiteDB 4: Soro reads those of LiteDB 5 (LiteDB 5 would write the file over to read it)");
        string ending = lite ? ".jsonl" : ".csv";
        // (Which tables, by their names alone: those not yet written are written of one copy.)
        string[] names = Names(database, folder);
        string[] named;
        if (rest.Length == 0)
        {
            if (names.Length != 1)
                throw new InvalidDataException(names.Length == 0 ? $"{database.Name} holds no table"
                    : $"{database.Name} has {names.Length} {(lite ? "collections" : "tables")} ({Listed(names)}): name the one to read, \"{database.Name}/{names[0]}\"");
            named = names;
        }
        else
        {
            var expression = System.IO.Enumeration.FileSystemName.TranslateWin32Expression(rest[0]);
            named = [.. names.Where(n => System.IO.Enumeration.FileSystemName.MatchesWin32Expression(expression, n, ignoreCase: true))];
            if (named.Length == 0 && rest[0].IndexOfAny(['*', '?']) < 0)
                throw new InvalidDataException($"{database.Name} has no {(lite ? "collection" : "table")} '{rest[0]}': its {(lite ? "collections" : "tables")} are {Listed(names)}");
        }
        return Written(database, folder, named, ending, lite);
    }

    /// <summary>The tables (or collections) of a database and how many rows each has, in the order of their names.</summary>
    public static (string Name, long Rows)[] Tables(FileInfo database)
    {
        var kind = Workbook.Database(database);
        if (kind == "LiteDB 4") throw new InvalidDataException($"{database.Name} is a database of LiteDB 4: Soro reads those of LiteDB 5");
        if (kind != "SQLite") return Copied(database, (LiteDB.LiteDatabase copy) => LiteTables(copy));
        return Copied(database, (SqliteConnection copy) => SqliteTables(copy).Select(t => (t, Count(copy, t))).ToArray());

        static long Count(SqliteConnection db, string table)
        {
            using var count = db.CreateCommand();
            count.CommandText = $"SELECT COUNT(*) FROM {Quoted(table)}";
            return Convert.ToInt64(count.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    static string Listed(IEnumerable<string> names) => string.Join(", ", names.Take(12)) + (names.Count() > 12 ? ", …" : "");

    // The names of the tables, kept beside the folder's files once read (the database is copied to read them).
    static string[] Names(FileInfo database, string folder)
    {
        var kept = Path.Combine(folder, "tables" + MadeFiles.Beside);
        try { if (File.Exists(kept)) return File.ReadAllLines(kept); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var names = Tables(database).Select(t => t.Name).ToArray();
        Packed.Unpack(kept, -1, temp => File.WriteAllLines(temp, names));
        return names;
    }

    // The files the tables named are written to: those not there yet written now, of one copy of the database.
    static FileInfo[] Written(FileInfo database, string folder, string[] named, string ending, bool lite)
    {
        var targets = named.Select(n => (Name: n, Target: Path.Combine(folder, Sheets.Escape(n) + ending))).ToList();
        var missing = targets.Where(t => !File.Exists(t.Target)).ToList();
        if (missing.Count > 0)
            Copied<object?>(database, copy =>
            {
                foreach (var (name, target) in missing)
                    Packed.Unpack(target, -1, temp => { if (lite) WriteCollection((LiteDB.LiteDatabase)copy, name, temp); else WriteTable((SqliteConnection)copy, name, temp); });
                return null;
            }, lite);
        return [.. targets.Select(t => new FileInfo(t.Target))];
    }

    // ---- a copy to read ----

    static T Copied<T>(FileInfo database, Func<SqliteConnection, T> read) => Copied(database, db => read((SqliteConnection)db), lite: false);
    static T Copied<T>(FileInfo database, Func<LiteDB.LiteDatabase, T> read) => Copied(database, db => read((LiteDB.LiteDatabase)db), lite: true);

    // The database and its log copied beside the made files, opened, read, and let go of. (Read as a program that has it open
    // lets others read it: FileShare.ReadWrite and Delete.)
    static T Copied<T>(FileInfo database, Func<IDisposable, T> read, bool lite)
    {
        var copy = MadeFiles.Temp(Path.Combine(MadeFiles.Root, "database"));
        string[] written = lite ? [copy + ".db", copy + "-log.db"] : [copy, copy + "-wal", copy + "-shm", copy + "-journal"];
        try
        {
            Directory.CreateDirectory(MadeFiles.Root);
            CopyOf(database.FullName, written[0]);
            foreach (var log in Logs(database))
                CopyOf(log.FullName, written[1]);
            if (lite)
            {
                try
                {
                    using var db = new LiteDB.LiteDatabase(new LiteDB.ConnectionString { Filename = written[0], Connection = LiteDB.ConnectionType.Direct });
                    return read(db);
                }
                catch (LiteDB.LiteException e) { throw new InvalidDataException($"{database.Name} cannot be read as a database of LiteDB: {e.Message}", e); }
            }
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = written[0], Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
                db.Open();
                return read(db);
            }
            catch (SqliteException e) { throw new InvalidDataException($"{database.Name} cannot be read as a database of SQLite: {e.Message}", e); }
        }
        finally
        {
            foreach (var file in written)
                try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }

        static void CopyOf(string from, string to)
        {
            using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
            using var target = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
            source.CopyTo(target);
        }
    }

    // ---- SQLite ----

    static string Quoted(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    // The tables and views a person reads (not SQLite's own, `sqlite_sequence`).
    static string[] SqliteTables(SqliteConnection db)
    {
        using var list = db.CreateCommand();
        list.CommandText = "SELECT name FROM sqlite_master WHERE type IN ('table', 'view') AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name";
        var names = new List<string>();
        using var rows = list.ExecuteReader();
        while (rows.Read()) names.Add(rows.GetString(0));
        return [.. names];
    }

    // A table as a CSV file, and beside it how it was laid out (Sheets.Laid): its rows' places, and the lines each starts on
    // when a cell holds a break of a line. A row's place is its `rowid`; of a table that has none (a view, WITHOUT ROWID), or
    // whose rowids are no place (larger than a place can be, or not one to a row), its count from 1.
    static void WriteTable(SqliteConnection db, string table, string csv)
    {
        bool byRowid = true;
        SqliteDataReader rows;
        var read = db.CreateCommand();
        try
        {
            read.CommandText = $"SELECT rowid, * FROM {Quoted(table)} ORDER BY rowid";
            rows = read.ExecuteReader();
        }
        catch (SqliteException)
        {
            byRowid = false;
            read.CommandText = $"SELECT * FROM {Quoted(table)}";
            rows = read.ExecuteReader();
        }
        using (read)
        using (rows)
        {
            int first = byRowid ? 1 : 0;
            var names = Enumerable.Range(first, rows.FieldCount - first).Select(i => rows.GetName(i) is { Length: > 0 } n ? n : $"column{i - first + 1}").ToArray();
            var places = new List<int>();
            var starts = new List<int> { 0 };
            bool broken = false, placed = byRowid;
            int line = 1;
            using (var stream = new FileStream(csv, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16) { NewLine = "\n" })
            {
                for (int c = 0; c < names.Length; c++)
                {
                    if (c > 0) writer.Write(',');
                    Sheets.Field(writer, OneLine(names[c]));
                }
                writer.Write('\n');
                while (rows.Read())
                {
                    if (placed)
                    {
                        long id = rows.GetInt64(0);
                        if (id is < 1 or > int.MaxValue || places.Count > 0 && id <= places[^1]) placed = false;
                        else places.Add((int)id);
                    }
                    starts.Add(line);
                    for (int c = first; c < rows.FieldCount; c++)
                    {
                        if (c > first) writer.Write(',');
                        if (Cell(rows.GetValue(c)) is { Length: > 0 } text)
                        {
                            Sheets.Field(writer, text);
                            foreach (char ch in text) if (ch == '\n') { line++; broken = true; }
                        }
                    }
                    writer.Write('\n');
                    line++;
                }
            }
            // (Laid as a sheet is, of no row of a sheet: its line of names is place 0, its first row 1, when counted.)
            var beside = new StringBuilder("table 0 1 0 0 - -\n");
            beside.Append(broken ? string.Join(",", starts) : "").Append('\n');
            beside.Append(string.Join('\t', names.Select(OneLine))).Append('\n');
            beside.Append(placed ? string.Join(",", places) : "").Append('\n');
            File.WriteAllText(csv + MadeFiles.Beside, beside.ToString());
        }

        static string OneLine(string text) => text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
    }

    /// <summary>
    /// What a cell of a database holds, as a CSV holds it: nothing of NULL; a number as it is (a real one to the 15 digits
    /// Excel keeps); a text as it is; bytes that are a text in UTF-8 as that text, other bytes by their first 32 in hex.
    /// </summary>
    internal static string Cell(object? value) => value switch
    {
        null or DBNull => "",
        long n => n.ToString(CultureInfo.InvariantCulture),
        int n => n.ToString(CultureInfo.InvariantCulture),
        double d => Real(d),
        decimal m => m.ToString(CultureInfo.InvariantCulture),
        string s => Text(s),
        byte[] bytes => Bytes(bytes),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    // A text as a cell holds it: without the NULs a program in C wrote after it (the end of its string, kept with it), and
    // any other control character but a tab and a break of a line as U+FFFD. Kept as they were, one cell of `whQE…AA==\0`
    // made the whole table "a binary file", unread: nvtopps.db3's GPU errors (Soro-Lab r73, DESIGN.md §11.318).
    static string Text(string s)
    {
        s = s.TrimEnd('\0');
        static bool Odd(char c) => c < ' ' && c is not ('\t' or '\n' or '\r');
        return !s.Any(Odd) ? s : string.Concat(s.Select(c => Odd(c) ? '�' : c));
    }

    static string Real(double d)
    {
        try { return Workbook.OfDouble(d).ToString(CultureInfo.InvariantCulture); }
        catch (OverflowException) { return d.ToString("R", CultureInfo.InvariantCulture); }
    }

    static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    static string Bytes(byte[] bytes)
    {
        if (bytes.Length == 0) return "";
        try
        {
            var text = Strict.GetString(bytes);
            if (!text.Any(c => char.IsControl(c) && c is not ('\t' or '\r' or '\n'))) return text;
        }
        catch (DecoderFallbackException) { }
        const int most = 32;
        var hex = "0x" + Convert.ToHexString(bytes, 0, Math.Min(most, bytes.Length));
        return bytes.Length > most ? $"{hex}… ({bytes.Length:#,0} bytes)" : hex;
    }

    // ---- LiteDB ----

    static (string Name, long Rows)[] LiteTables(LiteDB.LiteDatabase db) =>
        [.. db.GetCollectionNames().Where(n => !n.StartsWith('$')).Order(StringComparer.OrdinalIgnoreCase).Select(n => (n, (long)db.GetCollection(n).LongCount()))];

    // A collection as rows of JSON, one document a line, in the order of their `_id`.
    static void WriteCollection(LiteDB.LiteDatabase db, string name, string jsonl)
    {
        using var stream = new FileStream(jsonl, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete, 1 << 20);
        var options = new JsonWriterOptions { Indented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        foreach (var document in db.GetCollection(name).FindAll())
        {
            using (var json = new Utf8JsonWriter(stream, options)) Json(json, document);
            stream.WriteByte((byte)'\n');
        }
    }

    // A value of LiteDB as JSON: an id (ObjectId, Guid) as its text, a time in ISO 8601 (UTC, `Z`), bytes as a cell of
    // SQLite's are, the least and the most values as null.
    static void Json(Utf8JsonWriter json, LiteDB.BsonValue value)
    {
        switch (value.Type)
        {
            case LiteDB.BsonType.Document:
                json.WriteStartObject();
                foreach (var (key, item) in value.AsDocument) { json.WritePropertyName(key); Json(json, item); }
                json.WriteEndObject();
                break;
            case LiteDB.BsonType.Array:
                json.WriteStartArray();
                foreach (var item in value.AsArray) Json(json, item);
                json.WriteEndArray();
                break;
            case LiteDB.BsonType.Int32: json.WriteNumberValue(value.AsInt32); break;
            case LiteDB.BsonType.Int64: json.WriteNumberValue(value.AsInt64); break;
            case LiteDB.BsonType.Double: if (double.IsFinite(value.AsDouble)) json.WriteRawValue(Real(value.AsDouble)); else json.WriteStringValue(value.AsDouble.ToString("R", CultureInfo.InvariantCulture)); break;
            case LiteDB.BsonType.Decimal: json.WriteNumberValue(value.AsDecimal); break;
            case LiteDB.BsonType.String: json.WriteStringValue(value.AsString); break;
            case LiteDB.BsonType.Boolean: json.WriteBooleanValue(value.AsBoolean); break;
            case LiteDB.BsonType.DateTime: json.WriteStringValue(value.AsDateTime.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture)); break;
            case LiteDB.BsonType.ObjectId: json.WriteStringValue(value.AsObjectId.ToString()); break;
            case LiteDB.BsonType.Guid: json.WriteStringValue(value.AsGuid.ToString()); break;
            case LiteDB.BsonType.Binary: json.WriteStringValue(Bytes(value.AsBinary)); break;
            default: json.WriteNullValue(); break;
        }
    }
}
