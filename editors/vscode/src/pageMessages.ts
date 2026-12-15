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
    filter: { filters: 'a', table: 'sz?' },
    values: { id: 'n', column: 'n', table: 'sz?' },
    sort: { column: 'nz', descending: 'b', table: 'sz?', all: 'b?' },
    sortToBook: { table: 'sz?' },
    readAs: { encoding: 'sz', delimiter: 'sz' },
    shape: { what: 's' },
    find: { text: 's', row: 'n', column: 'n', backward: 'b', regex: 'b' },
    replace: { text: 's', with: 's', row: 'n', column: 'n', regex: 'b', all: 'b' },
    jump: { row: 'n', column: 'n', table: 'sz?' },
    explain: { id: 'n', row: 'n', column: 'n', table: 'sz?' },
    reveal: { line: 'n', quiet: 'b?' },
    tab: { table: 's' },
    zoomed: { zoom: 'n' },
    openData: { file: 's?' },
    dataFiles: {},
    openBook: { book: 's?', make: 'b?' },
    pivotBy: { column: 's' },
    openLink: { url: 's' },
    fields: { table: 's' },
    pivotSet: { table: 's', rows: 'a', cols: 'sz', fn: 'sz', column: 'sz' },
    chartSet: { chart: 's', kind: 's' },
    chartLook: { chart: 's', what: 's', name: 's?', step: 'n?' },
    chartImage: { id: 'n', data: 's?' },
    solve: { name: 's' },
    addColumn: { text: 's', table: 'sz?' },
    newTable: { name: 's' },
    marked: { around: 'nz?', table: 'sz?' },
    mark: { row: 'n', table: 'sz?', line: 'n?', whole: 'b?', name: 's?' },
    nextMark: { row: 'n', back: 'b', table: 'sz?', named: 'b?' },
    markedRows: { table: 's', asked: 'n' },
    column: { what: 's', column: 'n', text: 's?', table: 'sz?' },
    deleteRows: { firstRow: 'n', lastRow: 'n', table: 'sz?' },
    detail: { row: 'n', table: 'sz?' },
    detailValues: { id: 'n', row: 'n', column: 'n', filters: 'a', table: 'sz?' },
} as const satisfies Record<string, Record<string, string>>;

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
    }
    return message as Record<string, unknown> & { type: PageMessageType };
}