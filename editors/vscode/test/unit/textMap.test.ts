import { test } from 'node:test';
import assert from 'node:assert/strict';
import { inBook, inText, namesOn, textPlace } from '../../src/textPlace';
// eslint-disable-next-line @typescript-eslint/no-require-imports
const TextMap = require('../../media/textMap.js') as {
    mapOf(t: { text: string; shown?: string | null; shownLines?: number[] | null; spans?: number[][] | null }): { shown: string };
    shownRange(m: unknown, from: { line: number; ch: number }, to: { line: number; ch: number }): [number, number] | null;
    writtenAt(m: unknown, offset: number, end: boolean): { line: number; ch: number } | null;
    quoteAt(m: unknown, offset: number): { line: number; from: number; to: number; rows: boolean; place: string | null } | null;
    placeQuotes(m: unknown): { start: number; end: number }[];
    rowQuotes(m: unknown): { line: number; from: number; to: number; start: number; end: number; question: string }[];
    align(rendered: string, source: string): Int32Array;
};

// A text as the server sends it (Workbook.SpansOf, TextTests): two quotes and `\{{` on one line, rows on another.
const written = 'There are {{ count(items.id) }} of them, `{{ count(items.id) }}` and \\{{ so }}.\n\n{{ items show id }}\n\nThe end.';
const shown = 'There are 2 of them, `2` and {{ so }}.\n\n| id |\n|---|\n| a |\n| b |\n\nThe end.';
const text = {
    text: written, shown, shownLines: [0, 1, 2, 2, 2, 2, 2, 4],
    // (The last of each: 2 a number whose rows can be told, 1 any other quote, 0 `\{{`.)
    spans: [[0, 10, 31, 0, 10, 0, 11, 2],[0, 42, 63, 0, 22, 0, 23, 1], [0, 69, 72, 0, 29, 0, 31, 0], [2, 0, 19, 2, 0, 6, 0, 1]],
};
const m = TextMap.mapOf(text);
const cut = (range: [number, number] | null): string | null => range && shown.slice(range[0], range[1]);
const at = (line: number, ch: number) => ({ line, ch });

test('letters selected in the text as written are the same letters of the text shown', () => {
    assert.equal(cut(TextMap.shownRange(m, at(0, 0), at(0, 9))), 'There are');
    // After a quote the letters are further left by what the quote lost; between two quotes too.
    assert.equal(cut(TextMap.shownRange(m, at(0, 32), at(0, 39))), 'of them');
    assert.equal(cut(TextMap.shownRange(m, at(0, 65), at(0, 68))), 'and');
    assert.equal(cut(TextMap.shownRange(m, at(0, 73), at(0, 75))), 'so');
    // A line under rows that took several lines; a selection over lines, an empty line at its end.
    assert.equal(cut(TextMap.shownRange(m, at(4, 4), at(4, 7))), 'end');
    assert.equal(cut(TextMap.shownRange(m, at(0, 65), at(1, 0))), 'and {{ so }}.\n');
    assert.equal(cut(TextMap.shownRange(m, at(3, 0), at(4, 3))), 'The');
});

test('a quote, selected in part or with the cursor in it, is the whole of what it came to', () => {
    assert.equal(cut(TextMap.shownRange(m, at(0, 13), at(0, 13))), '2');
    assert.equal(cut(TextMap.shownRange(m, at(0, 6), at(0, 20))), 'are 2');
    assert.equal(cut(TextMap.shownRange(m, at(0, 20), at(0, 39))), '2 of them');
    assert.equal(cut(TextMap.shownRange(m, at(2, 5), at(2, 5))), '| id |\n|---|\n| a |\n| b |\n');
    // A cursor among letters selects nothing.
    assert.deepEqual(TextMap.shownRange(m, at(0, 3), at(0, 3)), [3, 3]);
});

test('letters selected in the text shown are the same letters of the text as written, a number its quote', () => {
    const back = (from: number, to: number): string => {
        const a = TextMap.writtenAt(m, from, false)!, b = TextMap.writtenAt(m, to, true)!;
        assert.equal(a.line, b.line);
        return written.split('\n')[a.line].slice(a.ch, b.ch);
    };
    assert.equal(back(0, 9), 'There are');
    assert.equal(back(12, 19), 'of them');
    assert.equal(back(10, 11), '{{ count(items.id) }}');
    assert.equal(back(6, 11), 'are {{ count(items.id) }}');
    assert.equal(back(25, 28), 'and');
    assert.equal(back(32, 34), 'so');
    assert.equal(back(shown.indexOf('| a |') + 2, shown.indexOf('| a |') + 3), '{{ items show id }}');
    assert.equal(back(shown.indexOf('end'), shown.indexOf('end') + 3), 'end');
    assert.deepEqual(TextMap.quoteAt(m, 10), { line: 0, from: 10, to: 31, rows: true, place: null });
    // (A number is pressed with the word after it, `2 of`: a letter alone is hard to hit. Not past it.)
    assert.deepEqual(TextMap.quoteAt(m, 13), { line: 0, from: 10, to: 31, rows: true, place: null });
    assert.equal(TextMap.quoteAt(m, 14), null);
    // (`{{` written of `\{{` is no quote.)
    assert.equal(TextMap.quoteAt(m, 29), null);
    assert.deepEqual(TextMap.quoteAt(m, shown.indexOf('| b |')), { line: 2, from: 0, to: 19, rows: false, place: null });
});

test('the quotes whose rows can be told are listed with what each asks and where its number is', () => {
    // (Not the one written as code, nor the rows quoted: the server says which, DESIGN.md §11.475.)
    assert.deepEqual(TextMap.rowQuotes(m), [{ line: 0, from: 10, to: 31, start: 10, end: 11, reach: 14, question: 'count(items.id)' }]);
    assert.deepEqual(TextMap.rowQuotes(TextMap.mapOf({ text: 'no quote' })), []);
    // The word after a number: one word where blanks part them, the ideographs and katakana first where none do; a
    // mark of Markdown or a stop after the number, and it is the number alone.
    const reach = (text: string, from: number, to: number): string => {
        const one = TextMap.mapOf({ text: 'x', shown: text, shownLines: [0], spans: [[0, 0, 1, 0, from, 0, to, 2]] }) as unknown as { spans: Map<number, { start: number; reach: number }[]> };
        const s = one.spans.get(0)![0];
        return text.slice(s.start, s.reach);
    };
    assert.equal(reach('There are 9 jobs, of which', 10, 11), '9 jobs');
    assert.equal(reach('took 52 seconds; all', 5, 7), '52 seconds');
    assert.equal(reach('together 182.', 9, 12), '182');
    assert.equal(reach('全部で 9 件のジョブ', 4, 5), '9 件');
    assert.equal(reach('失敗は 3件あり', 4, 5), '3件');
    assert.equal(reach('合わせて 9 あります', 5, 6), '9');
    assert.equal(reach('are **9** jobs', 6, 7), '9');
});

test('a quote that came to a place is told with the place, and reaches no word after it', () => {
    // (3: the server found it a line of a file the book reads. Pressed, the file is opened there.)
    const shown = 'First at db.csv:3 today, of 9 rows';
    const placed = TextMap.mapOf({ text: 'First at {{ first(lost).at }} today, of {{ count(lost) }} rows', shown, shownLines: [0], spans: [[0, 9, 29, 0, 9, 0, 17, 3], [0, 40, 57, 0, 28, 0, 29, 2]] });
    assert.deepEqual(TextMap.placeQuotes(placed), [{ start: 9, end: 17 }]);
    assert.deepEqual(TextMap.quoteAt(placed, 12), { line: 0, from: 9, to: 29, rows: false, place: 'db.csv:3' });
    assert.equal(TextMap.quoteAt(placed, 18), null);
    assert.deepEqual(TextMap.rowQuotes(placed).map(q => q.question), ['count(lost)']);
});

test('a text that quotes nothing is shown as it is written', () => {
    const plain = TextMap.mapOf({ text: '# Title\n\nwords here' });
    assert.deepEqual(TextMap.shownRange(plain, at(2, 6), at(2, 10)), [15, 19]);
    assert.deepEqual(TextMap.writtenAt(plain, 15, false), at(2, 6));
});

test('the letters drawn are found among the letters written, the marks of Markdown passed over', () => {
    const where = (rendered: string, source: string): string => [...TextMap.align(rendered, source)].map(i => i < 0 ? '·' : source[i]).join('');
    assert.equal(where('Title here', '## Title *here*'), 'Title here');
    assert.deepEqual([...TextMap.align('bold', '**bold**')], [2, 3, 4, 5]);
    // A link's address is none of what is drawn: the letter after it is not looked for in it.
    assert.deepEqual([...TextMap.align('b c', '[b](http://abc) c')], [1, -1, 16]);
    assert.deepEqual([...TextMap.align('a < b', 'a &lt; b')], [0, 1, 2, 6, 7]);
    // The cells of a table, in their order; a letter that is not written is not found, and the next ones are.
    assert.equal(where('idab', '| id |\n|---|\n| a |\n| b |'), 'idab');
    assert.deepEqual([...TextMap.align('a—b', 'a b')], [0, -1, 2]);
});

test('a text is found among the lines of its book, and a place of one is a place of the other', () => {
    const book = ['table t from "a.csv"', '  about', '', '    Words of {{ count(t) }}.', '', '    More.', 'page report', '  # Title'];
    const line = (i: number): string | undefined => book[i];
    assert.deepEqual(textPlace(line, 2, 3), { first: 3, indent: 4, lines: 3 });
    assert.deepEqual(textPlace(line, 7, 1), { first: 7, indent: 2, lines: 1 });
    // A line that opens no text (the book was typed on since).
    assert.equal(textPlace(line, 1, 1), undefined);
    assert.equal(textPlace(line, 9, 1), undefined);
    const place = textPlace(line, 2, 3)!;
    assert.deepEqual(inText(place, at(3, 4), at(3, 9)), { from: at(0, 0), to: at(0, 5) });
    assert.deepEqual(inBook(place, at(2, 1)), at(5, 5));
    // What is selected beyond the text is cut to it; none of it in the text, nothing.
    assert.deepEqual(inText(place, at(0, 0), at(3, 9)), { from: at(0, 0), to: at(0, 5) });
    assert.deepEqual(inText(place, at(5, 6), at(7, 2)), { from: at(2, 2), to: at(2, Number.MAX_SAFE_INTEGER) });
    assert.equal(inText(place, at(6, 0), at(7, 2)), undefined);
    assert.equal(inText(place, at(0, 0), at(1, 3)), undefined);
});

test('the names a line of a book says are its words outside what it quotes, and none of a row', () => {
    // (A line under a table that names a column of it marks that column's name in the preview: DESIGN.md §11.474.)
    assert.deepEqual(namesOn('  key id'), ['key', 'id']);
    assert.deepEqual(namesOn('  subset failed where status = "failed, or lost"'), ['subset', 'failed', 'where', 'status']);
    assert.deepEqual(namesOn('  sort `job id` desc, 秒数'), ['sort', 'job id', 'desc', '秒数']);
    assert.deepEqual(namesOn('  check seconds <= 60'), ['check', 'seconds']);
    assert.deepEqual(namesOn('  - J001, invoices, done, 12'), []);
});
