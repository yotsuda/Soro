// What each message the page of a grid sends the extension holds, by its type, checked as it comes (the review of
// 0.2.0): the page is this extension's own script, but it shows what books and files say, and what comes from it is
// not taken on its word. Apart from grid.ts, which needs VS Code, so that it is tested by itself (test/unit).
// `n` a number (finite), `s` a text, `b` true or false, `o` an object, `a` an array, `z` null too; `?` may be left out.
// The grid of a CSV file on its own sends no `table` (its page's `send` leaves it out), and what is asked of the rows
// of a pivot's level sends `table: null`: `table` is `sz?` wherever the page sends it through `send`.
// When a message is added or changed in media/grid.js, it is changed here too (DESIGN.md §11.220).
export const SHAPES = {
    ready: {},
    widths: { table: 's', widths: 'o' },
    rows: { from: 'n', count: 'n', table: 'sz?', level: 'n?' },
    edge: { id: 'n', row: 'n', column: 'n', step: 'n', table: 'sz?', level: 'n?' },
    copy: { block: 'o', cut: 'b', table: 'sz?' },
    paste: { row: 'n', column: 'n', rows: 'n', columns: 'n', table: 'sz?' },
    clear: { block: 'o', table: 'sz?' },
    set: { row: 'n', column: 'n', value: 's', table: 'sz?', at: 'o?' },
    filter: { filters: 'a', table: 'sz?', row: 'n?' },
    values: { id: 'n', column: 'n', table: 'sz?' },
    sort: { column: 'nz', descending: 'b', table: 'sz?', all: 'b?', row: 'n?' },
    sortToBook: { table: 'sz?' },
    readAs: { encoding: 'sz', delimiter: 'sz' },
    shape: { what: 's' },
    find: { text: 's', row: 'n', column: 'n', backward: 'b', regex: 'b' },
    replace: { text: 's', with: 's', row: 'n', column: 'n', regex: 'b', all: 'b' },
    jump: { row: 'n', column: 'n', table: 'sz?' },
    explain: { id: 'n', row: 'n', column: 'n', table: 'sz?' },
    reveal: { line: 'n', quiet: 'b?' },
    select: { line: 'n', fromLine: 'n', fromCh: 'n', toLine: 'n', toCh: 'n' },
    tab: { table: 's' },
    zoomed: { zoom: 'n' },
    openData: { file: 's?' },
    dataFiles: {},
    openBook: { book: 's?', make: 'b?' },
    pivotBy: { column: 's' },
    openLink: { url: 's' },
    openFolder: { table: 's' },
    fields: { table: 's' },
    pivotSet: { table: 's', rows: 'a', cols: 'sz', fn: 'sz', column: 'sz' },
    chartSet: { chart: 's', kind: 's' },
    chartLook: { chart: 's', what: 's', name: 's?', step: 'n?' },
    chartImage: { id: 'n', data: 's?' },
    solve: { name: 's' },
    addColumn: { text: 's', table: 'sz?' },
    newTable: { name: 's' },
    marked: { around: 'nz?', table: 'sz?', row: 'n?' },
    mark: { row: 'n', table: 'sz?', line: 'n?', whole: 'b?', name: 's?' },
    nextMark: { row: 'n', back: 'b', table: 'sz?', named: 'b?' },
    markedRows: { table: 's', asked: 'n' },
    column: { what: 's', column: 'n', text: 's?', table: 'sz?' },
    deleteRows: { firstRow: 'n', lastRow: 'n', table: 'sz?' },
    detail: { row: 'n', table: 'sz?' },
    detailValues: { id: 'n', row: 'n', column: 'n', filters: 'a', table: 'sz?' },
    quoteRows: { id: 'n', quote: 's' },
    checkRows: { id: 'n', check: 'n' },
    seen: {},
    openPlace: { place: 's' },
} as const satisfies Record<string, Record<string, string>>;

// What some of them hold within, where the kind alone says too little: the widths of columns, which are kept from one
// session to the next (a number to each name, and no more of them than a table has columns), and the lists handed on
// to the language server (a filter an object each, a pivot's rows a name each). (The kind of the field alone was
// looked at: code review of 2026-12-17.)
const plain = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v);
const filters = (v: unknown) => Array.isArray(v) && v.length <= 4096 && v.every(plain);
const WITHIN: Partial<Record<PageMessageType, Record<string, (v: unknown) => boolean>>> = {
    widths: { widths: v => plain(v) && Object.keys(v).length <= 4096 && Object.values(v).every(n => typeof n === 'number' && Number.isFinite(n) && n >= 0 && n <= 100_000) },
    filter: { filters },
    detailValues: { filters },
    pivotSet: { rows: v => Array.isArray(v) && v.length <= 64 && v.every(name => typeof name === 'string') },
};

export type PageMessageType = keyof typeof SHAPES;

/** The message as the page sent it, when it is one of its kinds and holds what that kind holds; else undefined. */
export function shaped(m: unknown): (Record<string, unknown> & { type: PageMessageType }) | undefined {
    if (typeof m !== 'object' || m === null || Array.isArray(m)) return undefined;
    const message = m as Record<string, unknown>;
    if (typeof message.type !== 'string' || !Object.hasOwn(SHAPES, message.type)) return undefined;
    for (const [field, kinds] of Object.entries(SHAPES[message.type as PageMessageType] as Record<string, string>)) {
        const value = message[field];
        if (value === undefined && kinds.includes('?')) continue;
        if (value === null && kinds.includes('z')) continue;
        const kind = typeof value === 'number' && Number.isFinite(value) ? 'n' : typeof value === 'string' ? 's' : typeof value === 'boolean' ? 'b'
            : Array.isArray(value) ? 'a' : typeof value === 'object' && value !== null ? 'o' : '-';
        if (!kinds.includes(kind)) return undefined;
        if (WITHIN[message.type as PageMessageType]?.[field]?.(value) === false) return undefined;
    }
    return message as Record<string, unknown> & { type: PageMessageType };
}