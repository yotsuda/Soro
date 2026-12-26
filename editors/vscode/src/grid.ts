import * as vscode from 'vscode';
import { t } from './l10n';
import { SHAPES, shaped } from './pageMessages';

/** A block of cells: rows and columns from 0, both ends included. */
export interface Block {
    firstRow: number;
    firstColumn: number;
    lastRow: number;
    lastColumn: number;
}

/**
 * What the page asks of the extension. `table` is the table of a book the page shows; a CSV file
 * on its own has none.
 */
export interface GridHandlers {
    /** The grid has come to the front of its pane. */
    front?(): void;
    /** The shade of its stripes is written in what it shows (a book says it of each table): the grid keeps none of its own. */
    written?: boolean;
    /** What the grid shows (a file's or a book's URI): the widths given to its columns are kept under it. */
    key?(): string;
    /** The page has loaded: send it what it shows. */
    ready(): Promise<void>;
    rows(from: number, count: number, table?: string, level?: number): Promise<unknown>;
    /** Where Ctrl and ↑ or ↓ take the active cell, as in a spreadsheet (the row; null: to the first or the last row). Of a large file still being read it may be answered when all of it is. */
    edge?(row: number, column: number, step: number, table?: string, level?: number): Promise<{ row: number } | null>;
    /** Puts a block on the clipboard; with `cut`, empties it too. Answers with what to tell the reader, if anything. */
    copy(block: Block, cut: boolean, table?: string): Promise<Said | undefined>;
    /** Pastes the clipboard at a cell; `rows` and `columns` are the size of the selection. */
    paste(row: number, column: number, rows: number, columns: number, table?: string): Promise<Said | undefined>;
    clear(block: Block, table?: string): Promise<Said | undefined>;
    /** Gives a cell the value typed into it: only where the grid is the editor of the file. */
    /** `at`, of a row of a file a book's table reads: the row there, as the preview was given it (see soro/table/rows). */
    set?(row: number, column: number, value: string, table?: string, at?: { file: string; row: number; read: number | null }): Promise<Said | undefined>;
    /** Changes the table's shape: insertRows, deleteRows, insertColumn, deleteColumns or renameColumn, with what each needs. */
    shape?(what: string, more: Record<string, unknown>): Promise<Said | undefined>;
    /** Reads the file again in an encoding and with a sign between fields that the reader says (null: found from the file). */
    readAs?(encoding: string | null, delimiter: string | null): Promise<Said | undefined>;
    /** Shows only the rows whose columns hold what is asked (none: every row). */
    // (`row`: the selected row, as it is shown: the page is told where it is shown then, `lookedAt`. DESIGN.md §11.377.)
    filter?(filters: ColumnFilter[], table?: string, row?: number): Promise<Said | undefined>;
    /** Shows the rows in the order of a column (null: the file's order); the file itself is not changed. */
    sort?(column: number | null, descending: boolean, table?: string, all?: boolean, row?: number): Promise<Said | undefined>;
    /** Writes the order a table of the book is sorted in here into its sort line, first (the filters are not written). */
    sortToBook?(table?: string): Promise<Said | undefined>;
    /** What a column holds, each value with how many rows have it, for the list of the column's menu. */
    values?(column: number, table?: string): Promise<{ values: { value: string; count: number; shown?: string | null }[]; complete: boolean } | null>;
    /** Goes to the next cell that holds a text, after a cell or before it. */
    find?(text: string, row: number, column: number, backward: boolean, regex: boolean): Promise<Said | undefined>;
    /** Puts a text in place of another: in the cell at a place (then on to the next that holds it), or, with all, in every cell shown. */
    replace?(text: string, put: string, row: number, column: number, regex: boolean, all: boolean): Promise<Said | undefined>;
    /** Shows where a cell is written, in the editor, selected. */
    jump(row: number, column: number, table?: string): Promise<void>;
    /** How a calculated cell of a book came out. */
    explain(row: number, column: number, table: string): Promise<string>;
    /** Shows a line of the book (from 1). */
    reveal(line: number, quiet?: boolean): Promise<void>;
    /**
     * Letters of a text of the book were selected in the preview (or a number a quote came to was pressed): the same
     * letters are selected in the book's text, where it is in sight. `text`: the line of the text's `about` or `page`
     * (from 1); the places are of the text as written (textPlace.ts).
     */
    select?(text: number, from: { line: number; ch: number }, to: { line: number; ch: number }): void;
    /** What a pivot of the book is made of (the columns down, the one across, what is calculated), and the columns to choose from. */
    fields?(table: string): Promise<unknown>;
    /** Writes into the book's lines what a pivot is made of now. */
    setPivot?(table: string, rows: string[], cols: string | null, fn: string | null, column: string | null): Promise<Said | undefined>;
    /** Writes into the book's lines what kind a chart is (bars, a line). */
    setChart?(chart: string, kind: string): Promise<Said | undefined>;
    /** Solves a solve of the book: the values found are written into its lines. */
    solve?(name: string): void;
    /** A column added to a table of a book from its preview (a name, or NAME = FORMULA), and a table added by its name. */
    addColumn?(text: string, table: string): Promise<Said | undefined>;
    newTable?(name: string): Promise<Said | undefined>;
    /** The rows a table marks: shown alone or with rows about them, a row marked or unmarked, the next marked row. */
    /** (`row`: the selected row, as it is shown; answered with where it, or the row nearest to it, is shown then.) */
    marked?(around: number | null, table: string, row?: number): Promise<{ said?: Said; row?: number } | undefined>;
    /** `whole`: the row is of the table itself, not of it as the reader looks at it (a row under an opened row of a pivot). `name`: bookmarked with that name. */
    mark?(row: number, table: string, line?: number, whole?: boolean, name?: string): Promise<Said | undefined>;
    /** The marked row after (or before) a row: which it is of how many (row -1: none further that way). */
    nextMark?(row: number, back: boolean, table: string, named?: boolean): Promise<MarkGoneTo>;
    /** Where the marked rows of a table are, to be drawn beside its scroll bar (of very many, some of each stretch). */
    markedRows?(table: string): Promise<{ rows: number[]; count: number; total: number; named?: number[]; names?: string[][] }>;
    /** A column of a book's table renamed, given a type or hidden from the preview; rows of it deleted. */
    column?(what: string, column: number, text: string, table: string): Promise<Said | undefined>;
    deleteRows?(firstRow: number, lastRow: number, table: string): Promise<Said | undefined>;
    /** Writes into the book's lines the colors or the style of a chart (its own line, else the book's). */
    setLook?(chart: string, what: string, name: string | null, step: number): Promise<Said | undefined>;
    /** The rows of the source that stand behind a row of a pivot, to show under it: filtered and sorted as the reader did there. */
    detail?(row: number, table: string | undefined, look: DetailLook): Promise<unknown>;
    /** What a column under an opened row of a pivot holds among the rows behind it, for the list its filter chooses from. */
    detailValues?(row: number, column: number, filters: ColumnFilter[], table?: string): Promise<{ values: { value: string; count: number; shown?: string | null }[]; complete: boolean } | undefined>;
    /** The rows the number a quote of a page came to is of (`quote`: what stands between `{{` and `}}`), to show under it; null: it is of none. */
    quoteRows?(quote: string): Promise<unknown>;
    /** The rows a check is of (`check`: its place among the book's checks), to show under it in the list at the foot; null: it is of none. */
    checkRows?(check: number): Promise<unknown>;
    /** The reader has looked at what the data changed: nothing is marked as changed from here, until the data changes again. */
    seen?(): Promise<unknown>;
    /** A place a text or a row says (`db.csv:3`), pressed: the file of the book is opened at that line, beside the preview. */
    openPlace?(place: string): Promise<void>;
    /** Opens the CSV files the book reads, in another pane than the preview. */
    /** Opens the CSV files of a book (`file`: that one alone, chosen from what `dataFiles` lists). */
    openData?(file?: string): Promise<Said | undefined>;
    /** Opens, in the system's own file manager, the folder the files of a table of the book are in. */
    openFolder?(table: string): Promise<Said | undefined>;
    /** The files a book reads, by the table that reads them: each with its name from the book's folder. */
    dataFiles?(): Promise<{ table: string; files: { uri: string; name: string }[] }[]>;
    /** The page now shows this table of the book. */
    tab(table: string): void;
    closed(): void;
}

/**
 * A marked row gone to: which it is of how many (row -1: none further that way), and of it, for the status bar, the
 * names it is bookmarked by, where it is written and the conditions that mark it.
 */
export interface MarkGoneTo {
    row: number; index: number; count: number;
    names?: string[]; place?: string | null; by?: string[];
}

/** What a column must hold for a row to be shown: a condition as typed, and values chosen from the list (none: any). */
export interface ColumnFilter {
    column: number;
    text: string;
    values?: string[];
}

/** How the reader filtered and sorted the rows under the opened rows of a pivot (the page keeps it; columns by their places there). */
export interface DetailLook {
    filters?: ColumnFilter[];
    sort?: number | null;
    descending?: boolean;
}

/** The shades every other row can have, and the one chosen (the setting soro.stripes). */
export const STRIPES = ['gray', 'blue', 'green', 'orange', 'violet', 'off'] as const;
export function stripes(): string {
    const chosen = vscode.workspace.getConfiguration('soro').get<string>('stripes', 'gray');
    return (STRIPES as readonly string[]).includes(chosen) ? chosen : 'gray';
}

/** A line for the page's status bar; `bad` when what was asked was not done. */
export interface Said {
    message: string;
    bad: boolean;
}

type FromPage =
    | { type: 'ready' }
    | { type: 'widths'; table: string; widths: Record<string, number> }
    | { type: 'rows'; from: number; count: number; table?: string; level?: number }
    | { type: 'edge'; id: number; row: number; column: number; step: number; table?: string; level?: number }
    | { type: 'copy'; block: Block; cut: boolean; table?: string }
    | { type: 'paste'; row: number; column: number; rows: number; columns: number; table?: string }
    | { type: 'clear'; block: Block; table?: string }
    | { type: 'set'; row: number; column: number; value: string; table?: string; at?: { file: string; row: number; read: number | null } }
    | { type: 'filter'; filters: ColumnFilter[]; table?: string; row?: number }
    | { type: 'values'; id: number; column: number; table?: string }
    | { type: 'sort'; column: number | null; descending: boolean; table?: string; all?: boolean; row?: number }
    | { type: 'sortToBook'; table?: string }
    | { type: 'readAs'; encoding: string | null; delimiter: string | null }
    | ({ type: 'shape'; what: string } & Record<string, unknown>)
    | { type: 'find'; text: string; row: number; column: number; backward: boolean; regex: boolean }
    | { type: 'replace'; text: string; with: string; row: number; column: number; regex: boolean; all: boolean }
    | { type: 'jump'; row: number; column: number; table?: string }
    | { type: 'explain'; id: number; row: number; column: number; table: string }
    | { type: 'reveal'; line: number; quiet?: boolean }
    | { type: 'select'; line: number; fromLine: number; fromCh: number; toLine: number; toCh: number }
    | { type: 'tab'; table: string }
    | { type: 'zoomed'; zoom: number }
    | { type: 'openData'; file?: string }
    | { type: 'dataFiles' }
    | { type: 'openBook'; book?: string; make?: boolean }
    | { type: 'pivotBy'; column: string }
    | { type: 'openLink'; url: string }
    | { type: 'openFolder'; table: string }
    | { type: 'fields'; table: string }
    | { type: 'pivotSet'; table: string; rows: string[]; cols: string | null; fn: string | null; column: string | null }
    | { type: 'chartSet'; chart: string; kind: string }
    | { type: 'chartLook'; chart: string; what: string; name?: string; step?: number }
    | { type: 'chartImage'; id: number; data?: string }
    | { type: 'solve'; name: string }
    | { type: 'addColumn'; text: string; table: string }
    | { type: 'newTable'; name: string }
    | { type: 'marked'; around: number | null; table: string; row?: number }
    | { type: 'mark'; row: number; table: string; line?: number; whole?: boolean; name?: string }
    | { type: 'nextMark'; row: number; back: boolean; table: string; named?: boolean }
    | { type: 'markedRows'; table: string; asked: number }
    | { type: 'column'; what: string; column: number; text?: string; table: string }
    | { type: 'deleteRows'; firstRow: number; lastRow: number; table: string }
    | ({ type: 'detail'; row: number; table?: string } & DetailLook)
    | { type: 'detailValues'; id: number; row: number; column: number; filters: ColumnFilter[]; table?: string }
    | { type: 'quoteRows'; id: number; quote: string }
    | { type: 'checkRows'; id: number; check: number }
    | { type: 'seen' }
    | { type: 'openPlace'; place: string };

// Every kind of message the page sends has its shape in SHAPES, and no other kind does (checked here, by the types).
const _sameKinds: [Exclude<FromPage['type'], keyof typeof SHAPES>, Exclude<keyof typeof SHAPES, FromPage['type']>] extends [never, never] ? true : never = true;
void _sameKinds;

/** The message as the page sent it, when it is one of its kinds (see pageMessages.ts); else undefined. */
function fromPage(m: unknown): FromPage | undefined {
    const message = shaped(m) as FromPage | undefined;
    // (Said where a developer looks: a message the page sends in a shape it should not is a fault of the page, and a
    // press that did nothing hid one for days: a pivot's rows chosen in the preview, never written.)
    if (!message) console.warn('Soro: a message of the page was not taken:', JSON.stringify(m)?.slice(0, 300));
    return message;
}


/**
 * The grid beside the editor: a CSV file on its own, or the tables of a book, one page for both.
 * The text is the file; the grid is a way to see it and to work on blocks of it. Only the rows in
 * view are fetched, so the size of a table does not matter. Nothing is typed into a cell here: a
 * double click shows the cell in the editor, selected. What the editor cannot do is done here:
 * select a block across rows and columns, copy it, cut it, and paste one copied from a spreadsheet.
 */
export class GridPanel {
    private readonly panel: vscode.WebviewPanel;

    /**
     * `target`: the kind of panel to open beside the editor, or a panel that is there already
     * (VS Code makes the panel of a custom editor itself).
     */
    constructor(private readonly context: vscode.ExtensionContext, target: string | vscode.WebviewPanel, private readonly handlers: GridHandlers) {
        const media = vscode.Uri.joinPath(context.extensionUri, 'media');
        // Lily#, where it is installed, draws a score for a ```lily# fence in a text of a book (it does so for any
        // Markdown VS Code sets). The picture takes its music fonts from Lily#'s own stylesheet for Markdown, which is
        // loaded into this page with them: the one thing of another extension that is.
        const scores = scoreStyles();
        const roots = [media, ...scores.map(style => vscode.Uri.joinPath(style, '..'))];
        if (typeof target === 'string') {
            this.panel = vscode.window.createWebviewPanel(target, 'Soro',
                { viewColumn: vscode.ViewColumn.Beside, preserveFocus: true },
                { enableScripts: true, retainContextWhenHidden: true, localResourceRoots: roots });
        } else {
            this.panel = target;
            this.panel.webview.options = { enableScripts: true, localResourceRoots: roots };
        }

        const view = this.panel.webview;
        const css = view.asWebviewUri(vscode.Uri.joinPath(media, 'grid.css'));
        const js = view.asWebviewUri(vscode.Uri.joinPath(media, 'grid.js'));
        view.html = `<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src ${view.cspSource} 'unsafe-inline'; script-src ${view.cspSource}; font-src ${view.cspSource}; img-src data:;">
<link rel="stylesheet" href="${css}">${scores.map(style => `\n<link rel="stylesheet" href="${view.asWebviewUri(style)}">`).join('')}
</head>
<body data-stripes="${stripes()}">
<div id="summary" hidden></div>
<div id="tabs" hidden></div>
<div id="stage"><div id="view" tabindex="0"><div id="head"></div><div id="room"><div id="pane"><div id="body"></div></div></div><div id="foot" hidden></div></div></div>
<div id="tip" hidden></div>
<div id="status"><span id="size"></span><span id="selection"></span><span id="message"></span></div>
<script src="${view.asWebviewUri(vscode.Uri.joinPath(media, 'textMap.js'))}"></script>
<script src="${js}"></script>
</body>
</html>`;

        view.onDidReceiveMessage((message: unknown) => {
            const known = fromPage(message);
            if (known) void this.receive(known);
            else console.warn('Soro: a message of the grid that is none of its kinds was dropped', message);
        });
        GridPanel.open.add(this);
        this.panel.onDidChangeViewState(change => { if (change.webviewPanel.active) handlers.front?.(); GridPanel.tellZoomed(); });
        this.panel.onDidDispose(() => { GridPanel.open.delete(this); handlers.closed(); });
    }

    // Every grid that is open: what is chosen for all of them (the shade of every other row) is told to each.
    private static readonly open = new Set<GridPanel>();

    /** Shades every other row of every open grid as is chosen now. */
    static restripe(): void {
        for (const one of GridPanel.open) one.stripe();
    }

    /** The grids that are in view (each in front of its pane). */
    static inView(): GridPanel[] {
        return [...GridPanel.open].filter(one => one.panel.visible);
    }

    /** The grid the reader is in, if it is one of these. */
    static active(): GridPanel | undefined {
        return [...GridPanel.open].find(one => one.panel.active);
    }

    // The shade a grid has of its own (a file's grid, a book's preview), by what it shows; without one, the setting's.
    private own(): Record<string, string> {
        return { ...this.context.globalState.get<Record<string, string>>('soro.stripesOf', {}) };
    }

    /** The shade of this grid: its own, or the one of the setting. */
    get shade(): { value: string; own: boolean } {
        const mine = this.handlers.written ? undefined : this.own()[this.handlers.key?.() ?? ''];
        return mine && (STRIPES as readonly string[]).includes(mine) ? { value: mine, own: true } : { value: stripes(), own: false };
    }

    /** Gives this grid a shade of its own (kept for what it shows), or with undefined takes it away: the setting's again. */
    async shadeAs(value: string | undefined): Promise<void> {
        const key = this.handlers.key?.();
        if (!key) return;
        const all = this.own();
        delete all[key];
        if (value) all[key] = value;
        const names = Object.keys(all);
        for (const old of names.slice(0, Math.max(names.length - 200, 0))) delete all[old];
        await this.context.globalState.update('soro.stripesOf', all);
        this.stripe();
    }

    /** Tells the page its shade. */
    stripe(): void {
        this.post({ type: 'stripes', value: this.shade.value });
    }

    /** Whether the grid is in view (in front of its pane). */
    get visible(): boolean {
        return this.panel.visible;
    }

    /** Brings the grid to the front of its pane; the keys stay where they are. */
    /** Brought to the front: of the pane it is in, or of another it is moved to (`to`). */
    reveal(to?: vscode.ViewColumn): void {
        // In the pane it is in, said by name: without one, an editor of a file is opened once more in the pane in front
        // (a second preview of a book over its CSV file: one just opened has no pane yet, a moment after it is made).
        const pane = to ?? this.panel.viewColumn;
        if (pane !== undefined) this.panel.reveal(pane, true);
    }

    /** Closes the panel. */
    close(): void {
        this.panel.dispose();
    }

    /** The pane the grid is in. */
    get column(): vscode.ViewColumn | undefined {
        return this.panel.viewColumn;
    }

    private zoomed = false;

    // Ctrl+0 is VS Code's own key (it goes to the side bar), so the grid takes it only while it is not at its own size:
    // whether the grid in front is, is told to the key's condition.
    static tellZoomed(): void {
        void vscode.commands.executeCommand('setContext', 'soro.gridZoomed', [...GridPanel.open].some(one => one.panel.active && one.zoomed));
    }

    /** The grid in front as large as it is by itself. */
    static resetZoom(): void {
        for (const one of GridPanel.open) if (one.panel.active) one.post({ type: 'zoom', zoom: 1 });
    }

    get active(): boolean {
        return this.panel.active;
    }

    set title(text: string) {
        this.panel.title = text;
    }

    /** The chart the page shows, as a picture: SVG (its text), or PNG (base64). Undefined when it shows none, or does not answer. */
    picture(as: 'svg' | 'png'): Promise<string | undefined> {
        return new Promise(resolve => {
            const id = ++this.pictureAsked;
            const late = setTimeout(() => { this.pictures.delete(id); resolve(undefined); }, 8000);
            this.pictures.set(id, data => { clearTimeout(late); resolve(data); });
            this.post({ type: 'chartImage', id, as });
        });
    }
    private pictures = new Map<number, (data?: string) => void>();
    private pictureAsked = 0;

    post(message: unknown): void {
        void this.panel.webview.postMessage(message);
    }

    /** The kinds of message the page has sent, in order: that there are any says its script runs. */
    readonly received: string[] = [];

    // The widths given to columns by hand, by file or book, then by table ('' for a file), then by the column's name.
    private kept(): Record<string, Record<string, Record<string, number>>> {
        return { ...this.context.globalState.get<Record<string, Record<string, Record<string, number>>>>('soro.widths', {}) };
    }

    private async receive(m: FromPage): Promise<void> {
        this.received.push(m.type);
        const say = (said: Said | undefined): void => { if (said) this.post({ type: 'say', ...said }); };
        switch (m.type) {
            case 'ready':
                // The widths the reader gave the columns when this was last open: before the columns come.
                this.post({ type: 'kept', widths: this.kept()[this.handlers.key?.() ?? ''] ?? {} });
                this.stripe();
                await this.handlers.ready();
                break;
            case 'widths': {
                const key = this.handlers.key?.();
                if (!key) break;
                // Of the hundred files and books looked at last: the one touched now goes to the end.
                const all = this.kept();
                const mine = { ...all[key], [m.table]: m.widths };
                delete all[key];
                all[key] = mine;
                const names = Object.keys(all);
                for (const old of names.slice(0, Math.max(names.length - 100, 0))) delete all[old];
                await this.context.globalState.update('soro.widths', all);
                break;
            }
            case 'rows': this.post({ type: 'rows', table: m.table, answer: await this.handlers.rows(m.from, m.count, m.table, m.level) }); break;
            case 'edge': this.post({ type: 'edge', id: m.id, answer: (await this.handlers.edge?.(m.row, m.column, m.step, m.table, m.level)) ?? null }); break;
            case 'copy': say(await this.handlers.copy(m.block, m.cut, m.table)); break;
            case 'paste': say(await this.handlers.paste(m.row, m.column, m.rows, m.columns, m.table)); break;
            case 'clear': say(await this.handlers.clear(m.block, m.table)); break;
            case 'set': say(await this.handlers.set?.(m.row, m.column, m.value, m.table, m.at)); break;
            case 'readAs': say(await this.handlers.readAs?.(m.encoding, m.delimiter)); break;
            case 'shape': { const { type: _, what, ...more } = m; say(await this.handlers.shape?.(what, more)); break; }
            // (The page is told that the answer came, whatever became of it: until then it does not say which row is selected.)
            case 'filter': try { say(await this.handlers.filter?.(m.filters, m.table, m.row)); } finally { this.post({ type: 'lookedDone' }); } break;
            case 'sort': try { say(await this.handlers.sort?.(m.column, m.descending, m.table, !!m.all, m.row)); } finally { this.post({ type: 'lookedDone' }); } break;
            case 'sortToBook': say(await this.handlers.sortToBook?.(m.table)); break;
            case 'values': this.post({ type: 'values', id: m.id, ...(await this.handlers.values?.(m.column, m.table) ?? { values: [], complete: true }) }); break;
            case 'find': say(await this.handlers.find?.(m.text, m.row, m.column, m.backward, m.regex)); break;
            case 'replace': say(await this.handlers.replace?.(m.text, m.with, m.row, m.column, m.regex, m.all)); break;
            case 'jump': await this.handlers.jump(m.row, m.column, m.table); break;
            case 'explain': this.post({ type: 'explained', id: m.id, text: await this.handlers.explain(m.row, m.column, m.table) }); break;
            case 'reveal': await this.handlers.reveal(m.line, m.quiet); break;
            case 'select': this.handlers.select?.(m.line, { line: m.fromLine, ch: m.fromCh }, { line: m.toLine, ch: m.toCh }); break;
            case 'tab': this.handlers.tab(m.table); break;
            // Made larger or smaller (Ctrl and the wheel): while it is, Ctrl+0 is the grid's (see resetZoom).
            case 'zoomed': this.zoomed = m.zoom !== 1; GridPanel.tellZoomed(); break;
            case 'chartImage': this.pictures.get(m.id)?.(m.data); this.pictures.delete(m.id); break;
            case 'solve': this.handlers.solve?.(m.name); break;
            case 'addColumn': say(await this.handlers.addColumn?.(m.text, m.table)); break;
            case 'newTable': say(await this.handlers.newTable?.(m.name)); break;
            // (The grid runs a bar until it is told the answer came: told whatever became of the question.)
            case 'marked': {
                let row: number | undefined;
                try {
                    const answer = await this.handlers.marked?.(m.around, m.table, m.row);
                    say(answer?.said);
                    row = answer?.row;
                } finally { this.post({ type: 'markedDone', table: m.table, row }); }
                break;
            }
            case 'mark': say(await this.handlers.mark?.(m.row, m.table, m.line, m.whole === true, m.name)); break;
            case 'nextMark': { const at = await this.handlers.nextMark?.(m.row, m.back, m.table, m.named); if (at) this.post({ type: 'markAt', ...at, back: m.back, named: !!m.named }); break; }
            case 'markedRows': { const where = await this.handlers.markedRows?.(m.table); if (where) this.post({ type: 'markedRows', table: m.table, asked: m.asked, ...where }); break; }
            case 'column': say(await this.handlers.column?.(m.what, m.column, m.text ?? '', m.table)); break;
            case 'deleteRows': say(await this.handlers.deleteRows?.(m.firstRow, m.lastRow, m.table)); break;
            case 'openData': say(await this.handlers.openData?.(m.file)); break;
            case 'dataFiles': this.post({ type: 'dataFiles', groups: (await this.handlers.dataFiles?.()) ?? [] }); break;
            // A link in a text of the book: opened by VS Code, and only one that leads to the web.
            case 'openBook': { const key = this.handlers.key?.(); if (key) void vscode.commands.executeCommand('soro.openBook', vscode.Uri.parse(key), { book: m.book, make: m.make }); break; }
            case 'pivotBy': { const key = this.handlers.key?.(); if (key) void vscode.commands.executeCommand('soro.pivotBy', vscode.Uri.parse(key), m.column); break; }
            case 'openFolder': say(await this.handlers.openFolder?.(m.table)); break;
            case 'openLink': if (/^https?:\/\//i.test(m.url)) void vscode.env.openExternal(vscode.Uri.parse(m.url)); break;
            case 'fields': this.post({ type: 'fields', table: m.table, fields: await this.handlers.fields?.(m.table) ?? null }); break;
            case 'pivotSet': say(await this.handlers.setPivot?.(m.table, m.rows, m.cols, m.fn, m.column)); break;
            case 'chartSet': say(await this.handlers.setChart?.(m.chart, m.kind)); break;
            case 'chartLook': say(await this.handlers.setLook?.(m.chart, m.what, m.name ?? null, m.step ?? 0)); break;
            case 'detail': this.post({ type: 'detail', table: m.table, row: m.row, detail: await this.handlers.detail?.(m.row, m.table, { filters: m.filters, sort: m.sort, descending: m.descending }) ?? null }); break;
            case 'detailValues': this.post({ type: 'values', id: m.id, ...(await this.handlers.detailValues?.(m.row, m.column, m.filters, m.table) ?? { values: [], complete: true }) }); break;
            case 'openPlace': await this.handlers.openPlace?.(m.place); break;
            case 'quoteRows': this.post({ type: 'quoteRows', id: m.id, rows: await this.handlers.quoteRows?.(m.quote) ?? null }); break;
            case 'checkRows': this.post({ type: 'checkRows', id: m.id, rows: await this.handlers.checkRows?.(m.check) ?? null }); break;
            case 'seen': await this.handlers.seen?.(); break;
        }
    }
}

/** The page's words, in the editor's display language. */
export function words(): Record<string, string> {
    return {
        size: t('{0} rows × {1} columns'),
        shown: t('{0} of {1} rows × {2} columns'),
        find: t('Find'),
        openOne: t('Open {0}'),
        openMany: t('Open {0} CSV files'),
        openPick: t('Open a CSV file…'),
        openPickWhy: t('Choose one of the CSV files this book reads: it is opened under this preview, in a grid of its own to edit.'),
        filesFilter: t('Type to find a file'),
        tabsAll: t('Every tab of the book ({0}): choose one, or type to find it'),
        tabsFilter: t('Type to find a tab'),
        tabsNone: t('No tab has that in its name.'),
        tabsPages: t('Pages'),
        tabsTables: t('Tables'),
        tabsPivots: t('Pivots'),
        tabsCharts: t('Charts'),
        filesNone: t('No file has that in its name.'),
        whereTable: t('A table of this book · rows from {0}'),
        whereTableShort: t('from {0}'),
        whereTableIn: t('A table of this book · rows from {0} · in {1}'),
        whereTableUnder: t('A table of this book · rows from {0} · in {2} folders under {1}'),
        whereFilesShort: t('Files in {0} · a row each, not what they hold'),
        whereFilesUnderShort: t('Files in {1} folders under {0} · a row each, not what they hold'),
        whereFilesNowhereShort: t('Files · a row each, not what they hold'),
        whereFiles: t('A table of the files themselves: their names, sizes and when they were written. Nothing of what they hold is read.'),
        whereFolderGo: t('Press to open the folder'),
        wherePivotShort: t('Pivot of {0}'),
        whereFileShort: t('Editable'),
        whereFileReadShort: t('Read only'),
        aboutData: t('from {0}'),
        aboutGroup: t('What the rows are grouped by'),
        aboutNumbers: t('A column of numbers'),
        aboutText: t('A column of text'),
        aboutGo: t('Press to scroll to it'),
        wherePivot: t('A pivot of this book · made from {0}'),
        whereColumns: t('Columns:'),
        whereUnsaved: t('● not saved yet: {0} (what is typed here is in its grid until it is saved there)'),
        whereLooked: t("Shown here only: {0} (not the book's sort or where; the book is not changed)"),
        lookedSorted: t('sorted by {0} {1}'),
        lookedFiltered: t('filtered by {0}'),
        lookedMarked: t('only the marked rows'),
        lookedClear: t('Show it as the book has it'),
        sortToBook: t('Write this sort into the book'),
        whereFile: t('The file itself · what is typed here is saved to it'),
        whereFileRead: t('The file itself · to be read'),
        whereReadBy: t('Read by {0}'),
        whereReadByLabel: t('Books that read this file:'),
        whereOpenThisBook: t('Open {0} and its preview'),
        whereMoreBooks: t('{0} more…'),
        whereMoreBooksWhy: t('Choose one of the other books that read this file'),
        whereMakeAnother: t('+ New book of this file'),
        whereOpenBook: t('Open the book and its preview'),
        whereMakeBook: t('Σ Sum it up, chart it, check it: make a book of this file'),
        whereMakeBookWhy: t('A book (.soro) is made beside the file and reads it: a pivot chosen from its columns, which you change as you like; charts, calculated columns and checks are written in it too. The file itself is not changed.'),
        pivotByColumn: t('Sum up by {0} (make a book with a pivot)'),
        pivotSumColumn: t('Add up {0} (make a book with a pivot)'),
        openDataWhy: t('The CSV files this book reads, each opened as a tab beside this preview, in a grid of its own to edit:'),
        fieldRows: t('Rows'),
        fieldCols: t('Columns'),
        fieldValue: t('Values'),
        fieldNone: t('(none)'),
        fieldAdd: t('+ add'),
        fieldRemove: t('(remove)'),
        fieldFormula: t('This is a formula of its own: change it in the book'),
        fieldOwn: t('This pivot calculates these columns of its own: change them in the book'),
        fieldAllRows: t('(rows)'),
        fn_sum: t('Sum'),
        fn_count: t('Count'),
        fn_avg: t('Average'),
        fn_max: t('Max'),
        fn_min: t('Min'),
        fn_product: t('Product'),
        fn_countNumbers: t('Count Numbers'),
        fn_stdev: t('StdDev'),
        fn_stdevp: t('StdDevp'),
        fn_var: t('Var'),
        fn_varp: t('Varp'),
        expand: t('Show the rows behind this row'),
        collapse: t('Hide the rows'),
        expandRows: t('Show the rows under this row'),
        collapseRows: t('Hide the rows under this row'),
        moreRows: t('… and {0} more rows'),
        rowsBehind: t('{0} rows of {1}'),
        quoteRowsWhy: t('Press to show the rows this number is of'),
        quoteRowsGo: t('Double-click to go to where the row is written'),
        placeGo: process.platform === 'darwin' ? t('⌘+click to open the file at this line') : t('Ctrl+click to open the file at this line'),
        replaceWith: t('Replace with'),
        replaceOne: t('Replace'),
        replaceAll: t('Replace All'),
        showReplace: t('Replace (Ctrl+H)'),
        cut: t('Cut'),
        copy: t('Copy'),
        paste: t('Paste'),
        insertRowAbove: t('Insert Rows Above'),
        insertRowBelow: t('Insert Rows Below'),
        deleteRows: t('Delete Rows ({0})'),
        insertColumnLeft: t('Insert Column Left'),
        insertColumnRight: t('Insert Column Right'),
        deleteColumns: t('Delete Columns ({0})'),
        renameColumn: t('Rename Column...'),
        columnName: t('The name of the column:'),
        sortAscending: t('Sort Smallest to Largest (A to Z)'),
        sortDescending: t('Sort Largest to Smallest (Z to A)'),
        clearSort: t('Clear Sort (the order of the file)'),
        encoding: t('Encoding'),
        separator: t('Separator'),
        auto: t('Auto-detect'),
        chooseFormat: t('Click to say how the file is written, when the text is garbled or the columns are not split.'),
        foldTexts: t('Fold away what is over the tabs: the grid takes the room'),
        unfoldTexts: t('Show what is over the tabs again'),
        kind_bar: t('Bars'),
        kind_line: t('A line'),
        kind_barh: t('Bars, lying'),
        kind_stack: t('Bars, stacked'),
        kind_hist: t('A histogram'),
        kind_area: t('An area'),
        kind_scatter: t('Points'),
        kind_pie: t('A pie'),
        pieOther: t('other ({0})'),
        pieLeftOut: t('{0} rows of nothing or less are not drawn.'),
        kindTurn: t('{0} (Ctrl+Shift+Up and Down: the kind before, the kind after)'),
        pieOfOne: t('A pie is of one column, a slice for each row: this chart draws {0} ({1}). Leave one in `y`, or stack them'),
        lookColors: t('Colors: what the charts of the book are drawn in (Ctrl+Shift+Left and Right: the set before, the set after)'),
        lookStyle: t('Style: the shapes the charts of the book are drawn with'),
        solve: t('Solve'),
        columnType: t('Type…'),
        columnTypeAbout: t('What the cells of the column are: a unit (USD, EUR, kg), int, number, text, date, %, or the name of a table. Empty: no type.'),
        hideColumn: t('Hide the column'),
        showColumn: t('Show {0}'),
        moveLeft: t('Move left'),
        moveRight: t('Move right'),
        deleteColumn: t('Delete the column'),
        unsaved: t('Not saved: its file has changes. Ctrl+S saves it.'),
        marks: t('Marks'),
        marksWhy: t('Show only the rows the table marks (`mark` under it), each with the rows about it. Alt+Down and Alt+Up go to the next and the last marked row; Alt+PageDown and Alt+PageUp, to those bookmarked by their line (`mark at`).'),        nextMark: t('Alt+↓: the next marked row\nAlt+PgDn: the next row bookmarked by its line\nAlt+End: the last marked row'),
        lastMark: t('Alt+↑: the marked row before\nAlt+PgUp: the row bookmarked by its line before\nAlt+Home: the first marked row'),
        markRulerWhy: t('Where the {0} marked rows are: press a line to go to its row'),
        noMarkAfter: t('No marked row after this one ({0} marked)'),
        noMarkBefore: t('No marked row before this one ({0} marked)'),
        noNamedAfter: t('No row bookmarked by its line after this one ({0} in all)'),
        noNamedBefore: t('No row bookmarked by its line before this one ({0} in all)'),
        markCondition: t('condition: {0}'),
        aroundWhy: t('How many rows before and after each marked row are shown with it'),
        markRow: t('Bookmark the row'),
        unmarkRow: t('Remove the bookmark'),
        markNamed: t('Bookmark the row with a name...'),
        markRenamed: t('Rename the bookmark...'),
        markNamedAbout: t('A text quotes the row by its name: {{ NAME.COLUMN }}'),
        markedBy: t('Marked by: mark {0} (go to it in the book)'),
        newTable: t('New table'),
        newTableAbout: t('Its name. A CSV file of that name is made beside the book, and the book reads it: then name its columns.'),
        addColumn: t('New column'),
        addColumnAbout: t('Its name; or NAME = FORMULA for a calculated column, written into the book.'),
        newRow: t('A new row: type into it'),
        solveWhy: t('Find the values: they are written into the book (Undo takes them back).'),
        asChart: t('Chart'),
        asNumbers: t('Numbers'),
        asChartWhy: t('The chart, over the whole of the preview.'),
        asNumbersWhy: t('The numbers the chart draws, as a table.'),
        readOnly: t('JSON · read only'),
        readOnlyWhy: t('The rows of a file of JSON are shown as a table, to be read: filtered, sorted and searched, with nothing typed into them.'),
        comma: t('comma-separated'),
        tab: t('tab-separated'),
        semicolon: t('semicolon-separated'),
        bar: t('bar-separated'),
        numberFilters: t('Number Filters'),
        equals: t('Equals...'),
        notEquals: t('Does Not Equal...'),
        greater: t('Greater Than...'),
        greaterOrEqual: t('Greater Than Or Equal To...'),
        less: t('Less Than...'),
        lessOrEqual: t('Less Than Or Equal To...'),
        between: t('Between...'),
        top10: t('Top 10...'),
        aboveAverage: t('Above Average'),
        belowAverage: t('Below Average'),
        custom: t('Custom Filter...'),
        customTitle: t('Custom Filter'),
        topTitle: t('Top 10 Filter'),
        showRows: t('Show rows where {0}:'),
        and: t('And'),
        or: t('Or'),
        cancel: t('Cancel'),
        opEquals: t('equals'),
        opNotEquals: t('does not equal'),
        opGreater: t('is greater than'),
        opGreaterOrEqual: t('is greater than or equal to'),
        opLess: t('is less than'),
        opLessOrEqual: t('is less than or equal to'),
        opContains: t('contains'),
        top: t('Top'),
        bottom: t('Bottom'),
        items: t('Items'),
        percent: t('Percent'),
        condition: t('Condition: text, =x, >x, /regex/ …'),
        searchValues: t('Search the values'),
        selectAll: t('(Select all)'),
        emptyValue: t('(Empty)'),
        ok: t('OK'),
        clearColumn: t('Clear'),
        loading: t('Reading the column…'),
        tooMany: t('The column holds more values than the {0} listed. Use the condition for the others.'),
        regex: t('Regular expression (Alt+R)'),
        filter: t('Filter'),
        clearFilters: t('Show every row again'),
        filterHint: t('Text: rows that contain it. =x, !=x, >x, >=x, <x, <=x compare; = alone: empty cells; /…/: a regular expression.'),
        selected: t('{0} × {1} selected'),
        sum: t('Sum {0}'),
        average: t('Average {0}'),
        count: t('Count {0}'),
        column: t('Column {0}'),
        open: t('Open a book (.soro) to see its tables.'),
        trustChecks: t('checks {0}/{1}'),
        trustNoChecks: t('no checks'),
        trustNoChecksWhy: t('The book has no check: nothing in it says what its numbers must come to.'),
        trustErrors: t('errors {0}'),
        trustWarnings: t('warnings {0}'),
        trustNoFindings: t('findings 0'),
        trustRead: t('data as of {0}'),
        trustWhy: t('What the numbers stand on: the checks, the findings, and when the files read were written last. Press for the list.'),
        trustHeadChecks: t('Checks'),
        trustHeadFindings: t('Findings'),
        trustHeadRead: t('Files read'),
        trustMoreFiles: t('… and {0} more files'),
        checkRowsWhy: t('Press to show the rows this check is of'),
        trustChanged: t('changed {0}'),
        trustHeadChanged: t('Changed with the data since {0}'),
        trustSeen: t('Seen'),
        trustSeenWhy: t('Take these marks away: what the data changes from here on is marked against the book as it is shown now.'),
        was: t('was {0}'),
        wasAt: t('was {0} ({1})'),
        changedSince: t('changed since {0}'),
        newSince: t('new since {0}'),
        rowsNow: t('{0} rows'),
        total: t('total'),
        line: t('line {0}'),
    };
}

/**
 * The stylesheets Lily# gives VS Code's Markdown for its scores (the music fonts, and how a score stands), when Lily#
 * is installed: the files its package names under `markdown.previewStyles`. None when it is not.
 */
function scoreStyles(): vscode.Uri[] {
    const lily = vscode.extensions.getExtension('yotsuda.lilysharp');
    const named = (lily?.packageJSON as { contributes?: Record<string, unknown> } | undefined)?.contributes?.['markdown.previewStyles'];
    if (!lily || !Array.isArray(named)) return [];
    return named.filter((file): file is string => typeof file === 'string' && file.endsWith('.css') && !file.includes('..'))
        .map(file => vscode.Uri.joinPath(lily.extensionUri, file));
}
