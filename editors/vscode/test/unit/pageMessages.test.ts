import { test } from 'node:test';
import assert from 'node:assert/strict';
import * as fs from 'fs';
import * as path from 'path';
import { SHAPES, shaped } from '../../src/pageMessages';

// The kinds of message the page's script sends, as it is written: `send('KIND', …)` and `postMessage({ type: 'KIND' …`.
function kindsSent(): Set<string> {
    const script = fs.readFileSync(path.join(__dirname, '..', '..', 'media', 'grid.js'), 'utf8');
    const kinds = new Set<string>();
    for (const m of script.matchAll(/\bsend\('(\w+)'/g)) kinds.add(m[1]);
    for (const m of script.matchAll(/postMessage\((?:Object\.assign\()?\{ type: '(\w+)'/g)) kinds.add(m[1]);
    return kinds;
}

test('every kind of message the page sends has its shape, and every shape is of a kind it sends', () => {
    const sent = kindsSent();
    assert.ok(sent.size > 30, `found ${sent.size} kinds: the patterns no longer find the page's messages`);
    assert.deepEqual([...sent].filter(kind => !Object.hasOwn(SHAPES, kind)).sort(), []);
    assert.deepEqual(Object.keys(SHAPES).filter(kind => !sent.has(kind)).sort(), []);
});

test('the grid of a CSV file sends no table, and the rows of a pivot level a table of null: both are taken', () => {
    assert.ok(shaped({ type: 'mark', row: 3 }));
    assert.ok(shaped({ type: 'column', what: 'hide', column: 2 }));
    assert.ok(shaped({ type: 'deleteRows', firstRow: 1, lastRow: 4 }));
    assert.ok(shaped({ type: 'explain', id: 1, row: 0, column: 0 }));
    assert.ok(shaped({ type: 'marked', around: null }));
    assert.ok(shaped({ type: 'rows', table: null, level: 1, from: 0, count: 200 }));
    assert.ok(shaped({ type: 'sort', column: null, descending: false, all: true }));
    assert.ok(shaped({ type: 'readAs', encoding: null, delimiter: ';' }));
    assert.ok(shaped({ type: 'set', row: 0, column: 1, value: 'x', at: undefined }));
    // (Fields a kind does not name pass as they are: the shape says what must be there, and of what kind.)
    assert.ok(shaped({ type: 'detail', row: 2, table: 't', filters: [], sort: null, descending: false }));
    assert.ok(shaped({ type: 'quoteRows', id: 3, quote: 'count(lost)' }));
    assert.equal(shaped({ type: 'quoteRows', id: 3 }), undefined);
    assert.ok(shaped({ type: 'checkRows', id: 4, check: 0 }));
    assert.equal(shaped({ type: 'checkRows', id: 4, check: 'amount > 0' }), undefined);
    assert.ok(shaped({ type: 'openPlace', place: 'db.csv:3' }));
    assert.ok(shaped({ type: 'seen' }));
});

test('a message of no kind, or with a field of another kind, is dropped', () => {
    for (const bad of [null, 'rows', [], {}, { type: 'nothing' }, { type: 'toString' }, { type: 'rows', from: '0', count: 200 },
        { type: 'rows', from: 0 }, { type: 'reveal', line: Infinity }, { type: 'reveal', line: NaN }, { type: 'openLink', url: null },
        { type: 'copy', block: null, cut: false }, { type: 'filter', filters: {} }, { type: 'tab' }, { type: 'set', row: 0, column: 0, value: 5 }])
        assert.equal(shaped(bad), undefined, JSON.stringify(bad));
});

test('what a field holds within is looked at where it is kept or handed on', () => {
    assert.ok(shaped({ type: 'widths', table: 't', widths: { 名前: 120, 金額: 80.5 } }));
    assert.ok(shaped({ type: 'filter', filters: [{ column: 1, text: '>5' }] }));
    assert.ok(shaped({ type: 'detailValues', id: 1, row: 0, column: 0, filters: [] }));
    assert.ok(shaped({ type: 'pivotSet', table: 't', rows: ['月'], cols: null, fn: 'sum', column: '金額' }));
    for (const bad of [{ type: 'widths', table: 't', widths: { a: '120' } }, { type: 'widths', table: 't', widths: { a: { deep: 1 } } },
        { type: 'widths', table: 't', widths: [120] }, { type: 'widths', table: 't', widths: { a: -1 } },
        { type: 'widths', table: 't', widths: Object.fromEntries(Array.from({ length: 5000 }, (_, i) => ['c' + i, 10])) },
        { type: 'filter', filters: ['x'] }, { type: 'filter', filters: [null] }, { type: 'filter', filters: [[1]] },
        { type: 'detailValues', id: 1, row: 0, column: 0, filters: [3] }, { type: 'pivotSet', table: 't', rows: [1], cols: null, fn: null, column: null }])
        assert.equal(shaped(bad), undefined, JSON.stringify(bad).slice(0, 80));
});

test('a pivot with nothing across, or counting its rows, is set: the page sends null where the server left a field out', () => {
    // The language server leaves a null out of what it answers (WhenWritingNull): the page reads those fields as undefined,
    // and an undefined is no message. A pivot's rows chosen in the preview were never written, when it had no `across`.
    assert.ok(shaped({ type: 'pivotSet', table: 'p', rows: ['a', 'b'], cols: null, fn: null, column: null }));
    assert.equal(shaped({ type: 'pivotSet', table: 'p', rows: ['a', 'b'], cols: undefined, fn: 'sum', column: 'x' }), undefined);
    const script = fs.readFileSync(path.join(__dirname, '..', '..', 'media', 'grid.js'), 'utf8');
    assert.match(script, /let cols = f\.cols \?\? null, fn = f\.function \?\? null, column = f\.column \?\? null;/);
});

