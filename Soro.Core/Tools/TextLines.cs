using System.Buffers;
using System.Text;

namespace Soro;

/// <summary>
/// The lines of a part of a text file, from one place in it (in bytes) to another, each as the characters it is made
/// of, without a string for each: a log is mostly lines nobody keeps. A line ends where a line feed, a carriage
/// return, or both stand (as <see cref="StreamReader.ReadLine"/> reads them), and the last may end with the file. A line
/// handed out is good until the next is asked for.
/// </summary>
sealed class TextLines : IDisposable
{
    const int Most = 1 << 20;     // the most bytes read at once

    readonly FileStream _stream;
    readonly Encoding _encoding;
    readonly Decoder _decoder;
    byte[] _bytes;
    char[] _chars;
    int _at, _end;
    long _left;
    bool _done, _afterReturn;

    /// <summary>The bytes read so far.</summary>
    public long Read { get; private set; }

    /// <param name="from">Where the part starts: the start of a line, or of the file after its mark.</param>
    /// <param name="to">Where it ends: the start of a line (long.MaxValue: wherever the file then ends).</param>
    public TextLines(string path, Encoding encoding, long from, long to = long.MaxValue)
    {
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
        _stream.Position = from;
        _encoding = encoding;
        _decoder = encoding.GetDecoder();
        _left = to == long.MaxValue ? long.MaxValue : to - from;
        // (No more room than the part needs: a small part of a file is read with little. A part without an end, read to
        // where something is found, starts with little and takes more as it goes on.)
        int room = (int)Math.Clamp(to == long.MaxValue ? 0 : Math.Min(_left, _stream.Length - from), 4096, Most);
        // (Lent by the shared pool and given back when done: a part is read with as much as a MB, and a table of many
        // files reads many parts. DESIGN.md §11.59.)
        _bytes = ArrayPool<byte>.Shared.Rent(room);
        _chars = ArrayPool<char>.Shared.Rent(encoding.GetMaxCharCount(_bytes.Length));
    }

    public bool Next(out ReadOnlySpan<char> line)
    {
        while (true)
        {
            if (_afterReturn)
            {
                // (A line feed straight after a carriage return ends the same line.)
                if (_at == _end && !_done) { Fill(); continue; }
                if (_at < _end && _chars[_at] == '\n') _at++;
                _afterReturn = false;
            }
            int i = _chars.AsSpan(_at, _end - _at).IndexOfAny('\r', '\n');
            if (i >= 0)
            {
                line = _chars.AsSpan(_at, i);
                _afterReturn = _chars[_at + i] == '\r';
                _at += i + 1;
                return true;
            }
            if (_done)
            {
                line = _chars.AsSpan(_at, _end - _at);
                bool any = _at < _end;
                _at = _end;
                return any;
            }
            Fill();
        }
    }

    void Fill()
    {
        int rest = _end - _at;
        if (rest > 0 && _at > 0) Array.Copy(_chars, _at, _chars, 0, rest);
        _at = 0;
        _end = rest;
        if (Read > 0 && _bytes.Length < Most && _left > _bytes.Length) Lend(ref _bytes, Math.Min(_bytes.Length * 2, Most), 0);
        int n = _left == 0 ? 0 : _stream.Read(_bytes, 0, (int)Math.Min(_bytes.Length, _left));
        if (_left != long.MaxValue) _left -= n;
        Read += n;
        // (A line longer than what is held: more room.)
        int most = _encoding.GetMaxCharCount(n);
        if (_end + most > _chars.Length) Lend(ref _chars, Math.Max(_chars.Length * 2, _end + most), _end);
        _end += _decoder.GetChars(_bytes, 0, n, _chars, _end, flush: n == 0);
        if (n == 0) _done = true;
    }

    // More room, lent by the pool, with what was held of it kept; the room before given back.
    static void Lend<T>(ref T[] held, int room, int keep)
    {
        var more = ArrayPool<T>.Shared.Rent(room);
        Array.Copy(held, more, keep);
        ArrayPool<T>.Shared.Return(held);
        held = more;
    }

    public void Dispose()
    {
        _stream.Dispose();
        if (_bytes.Length == 0) return;
        ArrayPool<byte>.Shared.Return(_bytes);
        ArrayPool<char>.Shared.Return(_chars);
        (_bytes, _chars) = ([], []);
    }
}
