// Where a letter of a text of a book is in the text as it is shown, and the other way: what is selected in the editor
// is found in the preview, and what is selected in the preview in the editor (DESIGN.md §11.474).
//
// A text is written in Markdown (`text`). It is shown with what it quotes put in (`shown`): the server says where the
// two differ, by place (`spans`, Workbook.SpansOf: each [line, from, to, shownLine, shownFrom, shownEndLine, shownTo,
// quote]) and which line written each line shown comes from (`shownLines`). Everything else is the same letter for
// letter, so a place on one side is a place on the other by counting; a place within what differs (a quote, the
// number it came to) is the whole of it. The Markdown shown is then drawn as HTML by VS Code, which says only which
// line each block begins on: within a block the letters drawn are found among the letters written in their order
// (`align`), the marks of Markdown between them being passed over.
//
// No part of this touches the page: it is loaded by the page before grid.js (as SoroTextMap) and by the unit tests.
(function (root) {
    'use strict';

    /** What is needed to go between a text as written and as shown, made once of a text as the server sends it. */
    function mapOf(t) {
        const quoting = t.shown !== null && t.shown !== undefined;
        const shown = quoting ? t.shown : t.text;
        const starts = [0];
        for (let i = shown.indexOf('\n'); i >= 0; i = shown.indexOf('\n', i + 1)) starts.push(i + 1);
        const lines = quoting && t.shownLines ? t.shownLines : null;
        // (The first line shown of each line written.)
        const first = new Map();
        for (let k = 0; k < starts.length; k++) {
            const line = lines ? lines[k] : k;
            if (line >= 0 && !first.has(line)) first.set(line, k);
        }
        const spans = new Map();
        for (const s of (quoting && t.spans) || []) {
            if (!(s[3] < starts.length && s[5] < starts.length)) continue;
            if (!spans.has(s[0])) spans.set(s[0], []);
            spans.get(s[0]).push({ line: s[0], from: s[1], to: s[2], start: starts[s[3]] + s[4], end: starts[s[5]] + s[6], quote: s[7] >= 1, rows: s[7] === 2, place: s[7] === 3 });
        }
        // How far what a quote came to reaches when it is pointed at (`reach`): a short one on one line, a number,
        // with the word after it (`9 jobs`, `52 seconds`, `9 件`), as far as the next quote at most. A number alone is
        // a letter or two wide, and hard to press.
        const all = [...spans.values()].flat().sort((a, b) => a.start - b.start);
        all.forEach((s, i) => {
            s.reach = s.end;
            // (A place is pressed as far as it is written: the word after it is none of it.)
            if (!s.quote || s.place || s.end - s.start > 16 || shown.slice(s.start, s.end).includes('\n')) return;
            const word = WORD.exec(shown.slice(s.end, Math.min(s.end + 20, i + 1 < all.length ? all[i + 1].start : shown.length)));
            if (word) s.reach = s.end + word[0].length;
        });
        return { shown, starts, lines, first, spans, written: t.text.split('\n') };
    }

    // The word after a number: letters of one word (at most 16), after a blank or none; where no blanks part the
    // words (Japanese, Chinese), the ideographs and katakana that stand first, four at most (件, 行, 秒, ジョブ).
    const WORD = /^ ?(?:[\p{Script=Han}\p{Script=Katakana}ー]{1,4}|(?![\p{Script=Han}\p{Script=Katakana}\p{Script=Hiragana}])\p{L}[\p{L}\p{M}]{0,15})/u;

    /** The line shown a place of the text shown is on. */
    function lineOf(m, offset) {
        let low = 0, high = m.starts.length - 1;
        while (low < high) {
            const middle = (low + high + 1) >> 1;
            if (m.starts[middle] <= offset) low = middle; else high = middle - 1;
        }
        return low;
    }

    const endOf = (m, k) => k + 1 < m.starts.length ? m.starts[k + 1] - 1 : m.shown.length;

    /**
     * Where the letter `ch` of the line `line` of the text as written is in the text shown; -1 of a line that is not
     * shown (an empty one that was taken away). Within what differs: where that begins, or (`end`: the place is the end
     * of what is selected) where it ends.
     */
    function shownAt(m, line, ch, end) {
        let before = null;
        for (const s of m.spans.get(line) || []) {
            if (ch <= s.from) {
                const at = before ? before.end + (ch - before.to) : s.start - (s.from - ch);
                return Math.max(at, m.starts[lineOf(m, s.start)]);
            }
            if (ch < s.to) return end ? s.end : s.start;
            before = s;
        }
        if (before) return Math.min(before.end + (ch - before.to), endOf(m, lineOf(m, before.end)));
        const k = m.first.get(line);
        return k === undefined ? -1 : Math.min(m.starts[k] + ch, endOf(m, k));
    }

    /**
     * What is selected in the text as written, `from` and `to` each { line, ch }, as places of the text shown:
     * [start, end], or null when none of it is shown. A cursor within a quote (nothing selected) is the whole of what
     * the quote came to.
     */
    function shownRange(m, from, to) {
        let start = -1, end = -1;
        for (let line = from.line; line <= to.line && start < 0; line++) start = shownAt(m, line, line === from.line ? from.ch : 0, false);
        for (let line = to.line; line >= from.line && end < 0; line--) end = shownAt(m, line, line === to.line ? to.ch : Infinity, true);
        return start >= 0 && end >= start ? [start, end] : null;
    }

    /**
     * Where a place of the text shown is in the text as written: { line, ch }, or null of a line no line wrote. Within
     * what differs: where that begins as written, or (`end`) where it ends.
     */
    function writtenAt(m, offset, end) {
        const k = lineOf(m, offset), line = m.lines ? m.lines[k] : k;
        if (line < 0 || line >= m.written.length) return null;
        const spans = m.spans.get(line) || [];
        let before = null, ch = offset - m.starts[k];
        for (const s of spans) {
            if (end ? offset > s.start && offset <= s.end : offset >= s.start && offset < s.end) return { line, ch: end ? s.to : s.from };
            if (s.end <= offset) before = s; else break;
        }
        if (before) ch = before.to + (offset - before.end);
        else if (spans.length > 0) ch = spans[0].from - (spans[0].start - offset);
        return { line, ch: Math.min(Math.max(ch, 0), m.written[line].length) };
    }

    /**
     * The quote whose answer the letter at a place of the text shown is of: { line, from, to } as written (`rows`: it
     * came to a number whose rows the server can tell; `place`: it came to a place, a line of a file of the book, and
     * this is the place as it is shown); or null.
     */
    function quoteAt(m, offset) {
        const k = lineOf(m, offset), line = m.lines ? m.lines[k] : k;
        // (With the word after it: see `reach`.)
        for (const s of m.spans.get(line) || [])
            if (s.quote && offset >= s.start && offset < s.reach) return { line, from: s.from, to: s.to, rows: s.rows, place: s.place ? m.shown.slice(s.start, s.end).trim() : null };
        return null;
    }

    /** The quotes of a text that came to a place, a line of a file of the book: where each is in the text shown (start, end). */
    function placeQuotes(m) {
        return [...m.spans.values()].flat().filter(s => s.place).map(s => ({ start: s.start, end: s.end })).sort((a, b) => a.start - b.start);
    }

    /**
     * The quotes of a text that came to a number whose rows can be told, in the order they are written: each with
     * what it asks (what stands between `{{` and `}}`) and where what it came to is in the text shown (start, end;
     * `reach`: with the word after it, as far as it is pressed and underlined).
     */
    function rowQuotes(m) {
        const found = [];
        for (const line of [...m.spans.keys()].sort((a, b) => a - b))
            for (const s of m.spans.get(line)) {
                const inner = s.rows ? /\{\{([\s\S]*?)\}\}/.exec((m.written[line] || '').slice(s.from, s.to)) : null;
                if (inner) found.push({ line, from: s.from, to: s.to, start: s.start, end: s.end, reach: s.reach, question: inner[1].trim() });
            }
        return found;
    }

    const ENTITIES = { '&lt;': '<', '&gt;': '>', '&amp;': '&', '&quot;': '"', '&nbsp;': ' ' };
    const blank = c => c === ' ' || c === '\n' || c === '\t' || c === '\r' || c === ' ';

    /**
     * For each letter drawn (`rendered`: the letters of a block of the HTML, in their order), where it is in the
     * Markdown the block was made of (`source`); -1 of one that is not found there. The letters drawn are those
     * written without the marks of Markdown, in the same order: each is the next such letter written, where a link
     * goes (`](…)`) passed over whole, and `&lt;` taken for the `<` it draws. A blank is found only where one is
     * written next (the breaks between blocks are none of the text).
     */
    function align(rendered, source) {
        const at = new Int32Array(rendered.length).fill(-1);
        let p = 0;
        for (let i = 0; i < rendered.length; i++) {
            const c = rendered[i];
            if (blank(c)) { if (p < source.length && blank(source[p])) at[i] = p++; continue; }
            for (let j = p; j < source.length; j++) {
                if (source[j] === ']' && source[j + 1] === '(') {
                    const close = source.indexOf(')', j + 2), line = source.indexOf('\n', j + 2);
                    if (close >= 0 && (line < 0 || close < line)) { j = close; continue; }
                }
                if (source[j] === c) { at[i] = j; p = j + 1; break; }
                if (source[j] === '&') {
                    const entity = /^&[a-z]+;/.exec(source.slice(j, j + 8));
                    if (entity && ENTITIES[entity[0]] === c) { at[i] = j; p = j + entity[0].length; break; }
                }
            }
        }
        return at;
    }

    const api = { mapOf, shownAt, shownRange, writtenAt, quoteAt, rowQuotes, placeQuotes, align };
    if (typeof module === 'object' && module.exports) module.exports = api;
    else root.SoroTextMap = api;
})(typeof self !== 'undefined' ? self : this);
