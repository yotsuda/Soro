// Where a text of a book (the Markdown under `about` or `page NAME`) is among the lines of the book, and a place of
// one as a place of the other: the editor speaks of lines of the book, the preview of lines of the text (as the server
// sends it: without its indent and the empty lines over it). Apart from extension.ts, which needs VS Code, so that it
// is tested by itself (test/unit). DESIGN.md §11.474.

/** A place: a line (from 0) and a letter of it (from 0). */
export interface Place { line: number; ch: number }

/** A text among the lines of its book: the line its first line is on (from 0), and how far its lines are set in. */
export interface TextPlace { first: number; indent: number; lines: number }

/**
 * Where the text is whose `about` or `page` line is the line `head` of the book (from 1, as the server counts), and
 * which has so many lines; undefined when that line opens no text (the book was typed on since, or the text is of a
 * book taken in with `use`, whose line here is the `use`).
 */
export function textPlace(lineAt: (line: number) => string | undefined, head: number, lines: number): TextPlace | undefined {
    const opening = lineAt(head - 1);
    if (opening === undefined || !/^ *(about\b|page\s)/.test(opening)) return undefined;
    const indent = opening.length - opening.trimStart().length + 2;
    // (The empty lines over the text are none of it: BookParser.Text.)
    let first = head;
    for (let line = lineAt(first); line !== undefined && line.trim() === ''; line = lineAt(first)) first++;
    return { first, indent, lines };
}

/**
 * What is selected in the book, as places of the text: the part of it that is in the text; undefined when none is.
 * (A cursor, nothing selected, is a place in the text when it is on a line of it.)
 */
export function inText(at: TextPlace, from: Place, to: Place): { from: Place; to: Place } | undefined {
    const last = at.first + at.lines - 1;
    if (to.line < at.first || from.line > last) return undefined;
    const within = (p: Place, clipped: Place): Place => p.line < at.first || p.line > last ? clipped : { line: p.line - at.first, ch: Math.max(p.ch - at.indent, 0) };
    return { from: within(from, { line: 0, ch: 0 }), to: within(to, { line: at.lines - 1, ch: Number.MAX_SAFE_INTEGER }) };
}

/** A place of the text as a place of the book. */
export function inBook(at: TextPlace, p: Place): Place {
    return { line: at.first + p.line, ch: p.ch + at.indent };
}

/**
 * The names a line of a book says, outside what it quotes ("…"): each word that could name a column, and a name
 * written between backticks whole. None of a row written in the book (`- a, b`): its fields are data. (The words of
 * the language are among them, `key`, `where`: what reads the names holds them against the columns it has.)
 */
export function namesOn(line: string): string[] {
    if (/^\s*-(\s|$)/.test(line)) return [];
    return [...line.replace(/"(?:[^"]|"")*"/g, ' ').matchAll(/`((?:[^`]|``)+)`|[\p{L}_][\p{L}\p{N}_]*/gu)].map(m => m[1] ?? m[0]);
}
