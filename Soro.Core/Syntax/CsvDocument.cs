using System.Text;

namespace Soro.Syntax;

/// <summary>
/// A CSV file that can be changed a row at a time. A row nobody touched is written back exactly as
/// it was read, with the file's line ending and BOM, so a change shows in a diff as that change only.
/// </summary>
public sealed class CsvDocument
{
    public sealed class Row
    {
        internal string Raw = "";
        internal string[] Fields = [];
        internal bool Changed;
    }

    readonly List<Row> _lines = [];   // every line of the file; a blank one has no fields
    readonly Row? _header;
    readonly bool _bom;
    readonly bool _finalNewline;
    readonly string _newline;

    public string Path { get; }
    public string[] Header { get; }

    public CsvDocument(string path)
    {
        Path = path;
        var bytes = File.ReadAllBytes(path);
        _bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = new UTF8Encoding(false).GetString(bytes, _bom ? 3 : 0, bytes.Length - (_bom ? 3 : 0));
        _newline = text.Contains("\r\n") ? "\r\n" : "\n";
        _finalNewline = text.Length == 0 || text.EndsWith('\n');

        int start = 0;
        bool quoted = false;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] == '"') quoted = !quoted;
            if (i < text.Length && (text[i] != '\n' || quoted)) continue;
            if (i == text.Length && start == i) break;
            var raw = text[start..i].TrimEnd('\r');
            var parsed = Csv.Parse(raw);
            _lines.Add(new Row { Raw = raw, Fields = parsed.Count > 0 ? parsed[0] : [] });
            start = i + 1;
        }

        _header = _lines.FirstOrDefault(l => l.Fields.Length > 0);
        Header = _header == null ? [] : [.. _header.Fields.Select(f => f.Trim())];
    }

    IEnumerable<Row> Data => _lines.Where(l => l.Fields.Length > 0 && l != _header);

    /// <summary>The data row at a position, counted from 0 below the header, skipping blank lines.</summary>
    public Row RowAt(int index) => Data.ElementAt(index);

    public void Set(Row row, int column, string value)
    {
        if (row.Fields.Length < Header.Length)
        {
            var wider = new string[Header.Length];
            for (int i = 0; i < wider.Length; i++) wider[i] = i < row.Fields.Length ? row.Fields[i] : "";
            row.Fields = wider;
        }
        row.Fields[column] = value;
        row.Changed = true;
    }

    public void Remove(Row row) => _lines.Remove(row);

    public void Add(string[] fields) => _lines.Add(new Row { Fields = fields, Changed = true });

    public void Save()
    {
        var text = string.Join(_newline, _lines.Select(l => l.Changed ? string.Join(",", l.Fields.Select(Quote)) : l.Raw));
        if (_finalNewline && _lines.Count > 0) text += _newline;
        File.WriteAllText(Path, text, new UTF8Encoding(_bom));
    }

    static string Quote(string field) =>
        field.IndexOfAny([',', '"', '\n', '\r']) >= 0 || field != field.Trim() ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
}
