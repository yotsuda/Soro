import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import { load as loadWords, t } from './l10n';
import { LanguageClient, LanguageClientOptions, ServerOptions } from 'vscode-languageclient/node';
import { GridHandlers, GridPanel, MarkGoneTo, Said, STRIPES, stripes, words } from './grid';
import { SheetEditor } from './sheetEditor';
import { addMcpToClaudeCode, offerMcpToChat, offerMcpToClaudeCode, removeMcpFromClaudeCode } from './mcp';
import { addPivot, openBookOf } from './pivot';
import { openInPane, Pane, paneBesides, previewKeepsOff, textPane } from './panes';
import { askColumns, ColumnsSaid } from './fixedWidth';
import { exportAs, exportsHost, exportXlsx } from './exports';
import { serverPath } from './serverPath';
import { cliOnPath } from './cliPath';
import { bookNames, freeName, isUnsavedBook, openNew } from './newFile';
import { restricted } from './restricted';
import { inBook, inText, namesOn, Place, textPlace, TextPlace } from './textPlace';

/** A change to a document: the text from one position to another becomes `text`. */
interface Edit { startLine: number; startCharacter: number; endLine: number; endCharacter: number; text: string }

/** What the server says of a CSV file when it changes (soro/sheet/changed). */
interface SheetChanged { uri: string; version: number; rows: number; columns: number; header: string[] }

/** The calculated book as the server sends it (Soro.Core's BookModel, without rows: the grid asks for those). */
interface BookMessage { uri: string; version: number; book: unknown }

/** A text of a book as the server sends it, and as the page is given it: with the HTML made of its Markdown. */
interface BookText { text: string; line: number; shown?: string | null; html?: string; /** For each line of `shown`, the line of `text` it comes from (-1: of none). */ shownLines?: number[] | null; /** Where `shown` differs from `text`, by place (media/textMap.js). */ spans?: number[][] | null }

// The HTML of each text that was made, by the text: a book is sent again at every key, and its texts are mostly the same.
// Only what the books shown now have is kept (forgetTexts): a text typed on leaves one behind at every key.
// A text as the book writes it in quotes (`book "…"`, `note "…"`): in backquotes where it holds a quote, a backquote in
// it written twice (as Lexer.Literal of the server). DESIGN.md §11.344.
function quoted(text: string): string {
    return text.includes('"') ? '`' + text.replace(/`/g, '``') + '`' : '"' + text + '"';
}


const textHtml = new Map<string, string>();

/** Each text of a book (its own, its tables', its charts', its pages'), as it is shown: with what it quotes put in. */
function* textsOf(book: unknown): Generator<BookText> {
    const whole = book as { texts?: BookText[] | null; tables?: unknown[]; charts?: unknown[]; pages?: unknown[] | null } | null;
    for (const holder of [whole, ...(whole?.tables ?? []), ...(whole?.charts ?? []), ...(whole?.pages ?? [])])
        yield* (holder as { texts?: BookText[] | null } | null)?.texts ?? [];
}
const written = (text: BookText): string => text.shown ?? text.text;

/** Puts the HTML that is known into the texts of a book; answers with the texts whose HTML is not known yet. */
function setTexts(book: unknown): string[] {
    const missing = new Set<string>();
    for (const text of textsOf(book)) {
        const html = textHtml.get(written(text));
        if (html === undefined) missing.add(written(text)); else text.html = html;
    }
    return [...missing];
}

/** Lets go of the HTML of texts no book shown now has (of a version typed over, of a book closed). */
function forgetTexts(): void {
    const used = new Set<string>();
    for (const message of latest.values()) for (const text of textsOf(message.book)) used.add(written(text));
    for (const text of textHtml.keys()) if (!used.has(text)) textHtml.delete(text);
}

let client: LanguageClient | undefined;

/** The text of a book, among the texts the server last sent of it, whose `about` or `page` line is `head` (from 1), where it is in the document now. */
function placeOf(document: vscode.TextDocument, head: number): TextPlace | undefined {
    for (const text of textsOf(latest.get(document.uri.toString())?.book))
        if (text.line === head) return textPlace(line => line >= 0 && line < document.lineCount ? document.lineAt(line).text : undefined, head, text.text.split('\n').length);
    return undefined;
}

// What the preview selected in an editor, and what each book's previews were last told is selected: the editor's
// telling of a selection the preview itself made is not told back to it (the preview shows what is selected there
// already), and the same thing is not told twice (a cursor moving outside every text).
let selectedByPage: { uri: string; selection: vscode.Selection } | undefined;
const selectedTold = new Map<string, string>();
let keptAsked = 0;

/**
 * Tells the previews of a book what is selected in its text, when that is in a text of it (Markdown under `about` or
 * `page`): the same letters are marked there, a quote the cursor is in by the number it came to (DESIGN.md §11.474).
 */
function tellSelected(editor: vscode.TextEditor): void {
    const document = editor.document, uri = document.uri.toString();
    const mine = [...previews].filter(one => one.uri === uri);
    if (mine.length === 0) return;
    // (The line the cursor is on: what that line says, a column, a check, a value, a tab, is marked wherever it is shown.)
    // (`head`: the line at the margin it is under, a table's, a chart's, a page's: the tab of that is marked.)
    let head = editor.selection.active.line;
    while (head > 0 && !/^\S/.test(document.lineAt(head).text)) head--;
    const line = editor.selection.active.line + 1;
    // (`names`: the names the line says, outside what it quotes: a line under a table that names a column of it, `key
    // id`, `sort seconds desc`, a `where`, marks that column's name. Not a row written in the book, `- a, b`.)
    const names = namesOn(document.lineAt(editor.selection.active.line).text);
    for (const one of mine) one.panel.post({ type: 'line', line, head: head + 1, names });
    // (A line whose condition keeps rows of the table in front, a `subset`, a `mark where`: the first such row, for the
    // preview to go to when none is in sight. Only the newest place counts.)
    const asked = ++keptAsked;
    for (const one of mine) {
        if (!one.table) continue;
        const table = one.table;
        void client?.sendRequest<{ row: number } | null>('soro/table/keptBy', { uri, table, line }).then(
            at => { if (at && at.row >= 0 && asked === keptAsked) one.panel.post({ type: 'keptRow', table, row: at.row, line }); }, () => undefined);
    }
    if (selectedByPage?.uri === uri && selectedByPage.selection.isEqual(editor.selection)) return;
    selectedByPage = undefined;
    const { start, end } = editor.selection;
    let told: { type: 'selected'; line?: number; from?: Place; to?: Place } = { type: 'selected' };
    for (const head of new Set([...textsOf(latest.get(uri)?.book)].map(text => text.line))) {
        const at = placeOf(document, head);
        const within = at && inText(at, { line: start.line, ch: start.character }, { line: end.line, ch: end.character });
        if (within) { told = { type: 'selected', line: head, ...within }; break; }
    }
    const said = JSON.stringify(told);
    if (selectedTold.get(uri) === said) return;
    selectedTold.set(uri, said);
    for (const one of mine) one.panel.post(told);
}

/** The grid of a CSV file on its own, and the file it shows. */
let sheet: { panel: GridPanel; uri: string } | undefined;

/**
 * A preview of a book: the grid of its tables, the book it shows and the table its page is on. A preview is an
 * editor of the book's file (a custom editor that only reads), so VS Code splits it, moves it and opens it again
 * with the window as it does any editor; a book can have several.
 */
interface Preview { panel: GridPanel; uri: string; table?: string; handlers: GridHandlers }
const previews = new Set<Preview>();
/** The preview last opened or brought to the front. */
let book: Preview | undefined;
/** The books whose preview the reader closed while the book stayed open: theirs is not opened by itself again (soro.preview.openOnOpen). */
const closedPreviews = new Set<string>();

/** The last calculated book per document, so a panel opened later starts from it. */
const latest = new Map<string, BookMessage>();

function isCsv(document: vscode.TextDocument): boolean {
    return document.uri.scheme === 'file' && document.fileName.toLowerCase().endsWith('.csv');
}

function name(uri: string): string {
    return decodeURIComponent(uri.slice(uri.lastIndexOf('/') + 1));
}

/** What the extension hands to whoever activates it: its tests (test/e2e) drive the grids through this, as a page would. */
export interface Api {
    /** What the page of each grid asks of the extension, once that grid has been opened. */
    handlers(): { sheet?: GridHandlers; book?: GridHandlers };
    /** The kinds of message each grid's page has sent so far: a page that sends them is a page whose script runs. */
    received(): { sheet: string[]; book: string[] };
    /** The books the line over a file's grid was last told read it. */
    books(uri: string): string[] | undefined;
    /** Puts another clipboard in place of the system's: a test on a locked screen, where the system's takes and gives nothing. */
    useClipboard(other: Clipboard): void;
    /** What the page of a CSV file's own editor (the grid it opens in) asks of the extension. */
    editor(uri: string): GridHandlers | undefined;
    /** A book as its previews were last given it (with the HTML of its texts, once that is made), by the book's URI. */
    shown(uri: string): unknown;
    /** The preview of a book that is open, by the book's URI. */
    preview(uri: string): GridHandlers | undefined;
    /** What the previews of a book were last told is selected in its text (the message, as JSON), by the book's URI. */
    selected(uri: string): string | undefined;
}

/** The part of a clipboard the grids use. */
interface Clipboard {
    readText(): Thenable<string>;
    writeText(value: string): Thenable<void>;
}

let clipboard: Clipboard = vscode.env.clipboard;
let sheetEditor: SheetEditor | undefined;

let sheetHandlers: GridHandlers | undefined;
let cursorAsked = 0;

// A chart's kind is its `kind` line, bars when it has none (DESIGN.md §11.96): of the chart the line is of, its first
// line or one under it.
type ChartEdit = { startLine: number; endLine: number; text: string };
function kindOf(doc: vscode.TextDocument, line: number): string | undefined {
    let head = line;
    while (head > 0 && /^(\s|$)/.test(doc.lineAt(head).text)) head--;
    if (!/^chart\s/.test(doc.lineAt(head).text)) return undefined;
    for (let i = head + 1; i < doc.lineCount && /^(\s|$)/.test(doc.lineAt(i).text); i++) {
        const said = /^\s+kind\s+(\p{L}*)/u.exec(doc.lineAt(i).text);
        if (said) return said[1];
    }
    return 'bar';
}
// The server's edit of a chart's kind put in: on the `kind` line, the kind alone is written over (the cursor stays).
async function putChartKind(doc: vscode.TextDocument, edits: ChartEdit[]): Promise<void> {
    const edit = new vscode.WorkspaceEdit();
    for (const e of edits) {
        const own = e.endLine === e.startLine + 1 ? /^(\s+kind\s+)(\p{L}*)/u.exec(doc.lineAt(e.startLine).text) : null;
        const to = /^\s+kind\s+(\p{L}*)/u.exec(e.text)?.[1];
        if (own && to !== undefined) edit.replace(doc.uri, new vscode.Range(e.startLine, own[1].length, e.startLine, own[1].length + own[2].length), to);
        else edit.replace(doc.uri, new vscode.Range(e.startLine, 0, e.endLine, 0), e.text);
    }
    if (edits.length > 0) await applied(edit);
}

// An edit of a book put in, and said when the editor does not take it (a file that may not be written, or changed
// meanwhile): some of them were put in with nothing looked at, and what was chosen seemed done.
async function applied(edit: vscode.WorkspaceEdit): Promise<boolean> {
    if (await vscode.workspace.applyEdit(edit)) return true;
    void vscode.window.showErrorMessage(t('Soro: the book could not be changed.'));
    return false;
}

// In a folder that is not trusted the extension is there and calculates nothing: see restricted.ts. Once the folder is
// trusted it starts as in any other, without the window being loaded again.
export async function activate(context: vscode.ExtensionContext): Promise<Api | undefined> {
    if (vscode.workspace.isTrusted) return start(context);
    loadWords(context);
    restricted(context, () => start(context));
    return undefined;
}

async function start(context: vscode.ExtensionContext): Promise<Api | undefined> {
    cliOnPath(context);
    const server = serverPath(context);
    if (!server) {
        void vscode.window.showErrorMessage(
            t('Soro: the language server (soro-lsp) was not found. Build Soro.Lsp, or set soro.server.path.'));
        return undefined;
    }

    // How the server collects its memory (soro.server.gc): chosen when it starts, so a change takes a reload.
    const gc = vscode.workspace.getConfiguration('soro').get<string>('server.gc') === 'workstation' ? '0' : '1';
    const serverOptions: ServerOptions = { command: server, args: [], options: { env: { ...process.env, DOTNET_gcServer: gc } } };
    context.subscriptions.push(vscode.workspace.onDidChangeConfiguration(async change => {
        if (!change.affectsConfiguration('soro.server.gc')) return;
        const reload = t('Reload Window');
        if (await vscode.window.showInformationMessage(t('Soro: the language server collects its memory as set once the window is reloaded.'), reload) === reload)
            void vscode.commands.executeCommand('workbench.action.reloadWindow');
    }));
    // The server is sent the CSV files open in the editor too, each change as the range it replaced:
    // it keeps them as trees that read again only what changed, and calculates the books from them
    // as they stand here, before anything is saved.
    // (`tellsFileChanges`: the folders the books' patterns list are watched here and each change told: see watchListed.)
    // F2 on a column's name is asked as a change of the preview is (`soro/rename`): a CSV file open in its own grid is
    // changed there, as from the preview (see change); the book and the other files by the edit answered.
    const clientOptions: LanguageClientOptions = {
        // (Of files on the disk, and books not saved yet: not the old versions a diff shows, `git:`, whose CSV files the server
        // would read as books and whose books it would calculate over the files as they are now.)
        documentSelector: [{ scheme: 'file', language: 'soro' }, { scheme: 'untitled', language: 'soro' }, { scheme: 'file', pattern: '**/*.csv' }], initializationOptions: { tellsFileChanges: true },
        middleware: { provideRenameEdits: (document, position, newName) => renameColumn(document, position, newName) },
    };
    client = new LanguageClient('soro', 'Soro', serverOptions, clientOptions);
    exportsHost({ client: () => client!, sheetEditor: () => sheetEditor, previews: () => previews, book: uri => latest.get(uri)?.book });

    // A text whose score Lily# was still drawing is set again, a few times, further and further apart; when the
    // picture has come (or Lily# says why it cannot), every preview that shows the text is given it.
    const drawnLater = (text: string, tried: number): void => {
        if (tried >= 8) return;
        setTimeout(async () => {
            let html: string;
            try { html = await vscode.commands.executeCommand<string>('markdown.api.render', text); } catch { return; }
            if (html.includes('lys-fence-pending')) { drawnLater(text, tried + 1); return; }
            textHtml.set(text, html);
            for (const [uri, message] of latest) {
                setTexts(message.book);
                for (const one of previews) if (one.uri === uri) one.panel.post({ type: 'book', book: message.book, words: words() });
            }
        }, 250 * (tried + 1));
    };

    // A book of many files takes a while to open: how its reading goes is shown in a notice with a bar, until it is done.
    const opening = new Map<string, { report: (value: { message?: string; increment?: number }) => void; done: () => void; at: number }>();
    client.onNotification('soro/progress', (p: { uri: string; done?: number; of?: number; what?: string; end?: boolean }) => {
        const now = opening.get(p.uri);
        if (p.end) { now?.done(); opening.delete(p.uri); return; }
        const part = p.of ? Math.round(100 * (p.done ?? 0) / p.of) : 0;
        if (now) { now.report({ message: p.what, increment: Math.max(0, part - now.at) }); now.at = Math.max(now.at, part); return; }
        void vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: 'Soro: ' + path.basename(vscode.Uri.parse(p.uri).fsPath) },
            progress => new Promise<void>(resolve => {
                opening.set(p.uri, { report: v => progress.report(v), done: resolve, at: part });
                progress.report({ message: p.what, increment: part });
            }));
    });

    client.onNotification('soro/preview', (message: BookMessage) => {
        latest.set(message.uri, message);
        const show = (): void => { for (const one of previews) if (one.uri === message.uri) one.panel.post({ type: 'book', book: message.book, words: words() }); };
        // The texts of the book (about) are Markdown: VS Code's own Markdown makes HTML of them. What was made before is
        // put in at once. A text that is new (one typed on) is waited for, a moment at most (Markdown makes it in a few
        // milliseconds): shown as it is written and then again as HTML, it changed twice at every key, and the text
        // flickered all over. Only a text slower to make than that is shown as written meanwhile.
        const fresh = setTexts(message.book);
        forgetTexts();
        if (fresh.length === 0) show();
        else {
            let shown = false;
            const meanwhile = setTimeout(() => { if (latest.get(message.uri) === message) { shown = true; show(); } }, 150);
            void Promise.all(fresh.map(async text => {
                try {
                    const html = await vscode.commands.executeCommand<string>('markdown.api.render', text);
                    textHtml.set(text, html);
                    // A score of Lily# (a ```lily# fence) is drawn by Lily#'s own server, a moment after the text is set:
                    // the text is set again until the picture is in it.
                    if (html.includes('lys-fence-pending')) drawnLater(text, 0);
                } catch { /* no Markdown here: it stays as written */ }
            })).then(() => {
                clearTimeout(meanwhile);
                if (latest.get(message.uri) === message && (!shown || setTexts(message.book).length < fresh.length)) { setTexts(message.book); show(); }
            });
        }
        void filesOf(message.uri);
    });

    // The files a book may read, by their endings, watched to calculate it again when they change: data, logs, books,
    // archives, workbooks, and databases with their logs (`-wal`), by the endings Databases.Endings has (DESIGN.md §11.317).
    const databases = ['db', 'db3', 's3db', 'sl3', 'sqlite', 'sqlite3', 'sqlitedb', 'vscdb'];
    const dataFiles = `*.{${['csv', 'tsv', 'tab', 'jsonl', 'ndjson', 'json', 'log', 'txt', 'dat', 'prn', 'soro', 'xlsx', 'zip', 'gz', 'evtx', ...databases, ...databases.map(d => d + '-wal')].join(',')}}`;

    // The CSV files a book reads that are not in a folder open here (`from ..\data\x.csv`, or a book opened
    // by itself) are not seen by the watcher of the folders: their own folders are watched, for as long as
    // a book that reads from them is open. (The folder and not the file: `from logs/*.csv` gains files.)
    const foldersOf = new Map<string, string[]>();          // by book
    const outside = new Map<string, vscode.Disposable>();   // by folder
    const watchOutside = (): void => {
        const wanted = new Set([...foldersOf.values()].flat());
        for (const [folder, watch] of outside) if (!wanted.has(folder)) { watch.dispose(); outside.delete(folder); }
        for (const folder of wanted) {
            if (outside.has(folder)) continue;
            const watch = vscode.workspace.createFileSystemWatcher(new vscode.RelativePattern(vscode.Uri.file(folder), dataFiles));
            outside.set(folder, vscode.Disposable.from(watch, watch.onDidChange(changedAt), watch.onDidCreate(changedAt), watch.onDidDelete(changedAt)));
        }
    };
    // The folders a book's patterns list, with the folders under them (`from logs/**/*.log`): watched whole, each file and
    // folder in them, for as long as a book that lists them is open. Each change is told to the server when the books are
    // asked for again, and until one is, the server keeps what the patterns found there (DESIGN.md §11.17). A folder
    // watched from now on is told as changed once: something may have changed there since the server listed it.
    const listedOf = new Map<string, string[]>();          // by book
    const listing = new Map<string, vscode.Disposable>();  // by folder
    const watchListed = (): void => {
        const wanted = new Set([...listedOf.values()].flat());
        for (const [folder, watch] of listing) if (!wanted.has(folder)) { watch.dispose(); listing.delete(folder); }
        for (const folder of wanted) {
            if (listing.has(folder)) continue;
            const watch = vscode.workspace.createFileSystemWatcher(new vscode.RelativePattern(vscode.Uri.file(folder), '**/*'));
            listing.set(folder, vscode.Disposable.from(watch, watch.onDidChange(changedAt), watch.onDidCreate(changedAt), watch.onDidDelete(changedAt)));
            changedAt(vscode.Uri.file(folder));
        }
    };
    const filesOf = async (uri: string): Promise<void> => {
        const answer = await client?.sendRequest<{ files: string[]; folders?: string[]; books?: string[] } | null>('soro/book/files', { uri }).then(a => a, () => null);
        if (!answer) return;
        // (The books it uses, `use "…"`, are watched as its files are: one changed on the disk calculates it again.)
        foldersOf.set(uri, [...new Set([...answer.files, ...(answer.books ?? [])].map(f => vscode.Uri.parse(f)).filter(f => !vscode.workspace.getWorkspaceFolder(f)).map(f => path.dirname(f.fsPath)))]);
        watchOutside();
        listedOf.set(uri, (answer.folders ?? []).map(f => vscode.Uri.parse(f).fsPath));
        watchListed();
    };
    // A large CSV file is shown from its start while the rest is read: how far that has come, and when it is done.
    client.onNotification('soro/store/reading', (m: { uri: string; read: number; length: number; rows: number }) => sheetEditor?.reading(m));
    client.onNotification('soro/store/read', (m: { uri: string; ok: boolean; message: string }) => { void sheetEditor?.read(m); });
    client.onNotification('soro/store/marks', (m: { uris: string[] }) => sheetEditor?.marks(m.uris));
    client.onNotification('soro/store/saving', (m: { uri: string; done: number; total: number }) => sheetEditor?.savingProgress(m));
    client.onNotification('soro/sheet/changed', (change: SheetChanged) => {
        if (sheet?.uri === change.uri) sheet.panel.post({ type: 'changed', rows: change.rows, columns: change.columns, header: change.header });
    });

    // A CSV file that is not open here may be changed by another program (Excel, git, a script):
    // when one changes, or the window comes back to the front, the open books are calculated again.
    // What changed is told with the asking (`changed`; `all` when the window comes back: anything may have changed).
    let pending: NodeJS.Timeout | undefined;
    const changed = new Set<string>();
    let changedAll = false;
    const recalculate = (all = false): void => {
        changedAll ||= all;
        clearTimeout(pending);
        pending = setTimeout(() => {
            const told = changedAll ? { all: true } : { changed: [...changed] };
            changed.clear();
            changedAll = false;
            for (const document of vscode.workspace.textDocuments)
                if (document.languageId === 'soro') void client?.sendRequest('soro/refreshPreview', { uri: document.uri.toString(), ...told });
        }, 200);
    };
    const changedAt = (uri: vscode.Uri): void => { changed.add(uri.toString()); recalculate(); };
    const watcher = vscode.workspace.createFileSystemWatcher('**/' + dataFiles);

    // The words: Japanese on a Japanese system, even while VS Code itself is in English (see l10n.ts).
    loadWords(context);
    context.subscriptions.push(vscode.workspace.onDidChangeConfiguration(change => { if (change.affectsConfiguration('soro.language')) loadWords(context); }));

    // Ctrl+Shift+Up and Down on the first line of a chart (`chart NAME from TABLE`) or on its `kind` line: the kind
    // before, the kind after, in the order the server has them; at the first and at the last it stays. On the `kind`
    // line only the kind is written over, so the cursor stays on the line and the key can be pressed again; on the first
    // line, the `kind` line under it is written, or put there.
    // (And on a `colors` or a `style` line: the set before, the set after.)
    const onChartHead = (editor?: vscode.TextEditor): boolean =>
        !!editor && editor.document.languageId === 'soro' && /^chart\s|^\s+kind(\s|$)|^\s*(colors|style)(\s|$)/u.test(editor.document.lineAt(editor.selection.active.line).text);
    const tellChartHead = (editor?: vscode.TextEditor): void => { void vscode.commands.executeCommand('setContext', 'soro.onChartHead', onChartHead(editor)); };
    context.subscriptions.push(vscode.window.onDidChangeTextEditorSelection(event => tellChartHead(event.textEditor)), vscode.window.onDidChangeActiveTextEditor(tellChartHead));
    tellChartHead(vscode.window.activeTextEditor);
    for (const [command, step] of [['soro.chartKindBefore', -1], ['soro.chartKindAfter', 1]] as const) {
        context.subscriptions.push(vscode.commands.registerCommand(command, async () => {
            const editor = vscode.window.activeTextEditor;
            if (!editor || !client || !onChartHead(editor)) return;
            const line = editor.selection.active.line;
            const look = /^(\s*(colors|style)\s+)(\p{L}*)/u.exec(editor.document.lineAt(line).text);
            if (look) {
                // A `colors` or a `style` line: the name alone is written over.
                const turned = await client.sendRequest<{ ok: boolean; edits: { text: string }[] } | null>(
                    'soro/chart/look', { uri: editor.document.uri.toString(), line, what: look[2], step });
                const next = turned?.ok && turned.edits.length > 0 ? /^\s*(?:colors|style)\s+(\p{L}*)/u.exec(turned.edits[0].text)?.[1] : undefined;
                if (next !== undefined && next !== look[3]) await editor.edit(edit => edit.replace(new vscode.Range(line, look[1].length, line, look[1].length + look[3].length), next));
                return;
            }
            const answer = await client.sendRequest<{ ok: boolean; message: string; edits: ChartEdit[] } | null>(
                'soro/chart/set', { uri: editor.document.uri.toString(), line, step });
            if (answer?.ok) await putChartKind(editor.document, answer.edits);
        }));
    }

    // "Solve", over a `solve` block (its CodeLens) or from the palette: the values found are written into their lines, as
    // one step Undo takes back, and what it came to is said (the best there is, found, none, no end…).
    // Ctrl+S in a book's preview, with a table in front: the CSV file of that table is saved (what the reader typed into
    // the table went into that file, which is open in a tab behind). Only that: the book is saved in its editor, and
    // the files of the other tables with their own tables in front. Anything else in front, and it is said what the key
    // does here.
    context.subscriptions.push(vscode.commands.registerCommand('soro.savePreview', async (given?: string) => {
        const preview = given ? [...previews].find(one => one.uri === given) : [...previews].find(one => one.panel.active);
        if (!preview || !client) return undefined;
        const shown = latest.get(preview.uri)?.book as { tables?: { name: string; pivot?: boolean; view?: boolean }[] } | undefined;
        const table = shown?.tables?.find(one => one.name === preview.table && !one.pivot && !one.view);
        if (!table) {
            preview.panel.post({ type: 'say', bad: false, message: t('Ctrl+S here saves the CSV file of a table: a table is to be in front. (The book is saved in its editor.)') });
            return [];
        }
        const answer = await client.sendRequest<{ files: string[]; unsaved: string[]; inBook: boolean } | null>('soro/book/files', { uri: preview.uri, table: table.name }).then(a => a, () => null);
        if (answer?.inBook) {
            preview.panel.post({ type: 'say', bad: false, message: t("The rows of '{0}' are written in the book: save the book in its editor.", table.name) });
            return [];
        }
        // Of the files the table reads (it may read several), only those that were changed: a file nothing was typed
        // into is not written again.
        const saved: string[] = [];
        for (const file of answer?.unsaved ?? []) {
            const done = await vscode.workspace.save(vscode.Uri.parse(file));
            if (done) saved.push(done.toString());
        }
        preview.panel.post({ type: 'say', bad: false, message: saved.length > 0 ? t('Saved: {0}', saved.map(one => name(one)).join(', ')) : t("'{0}' has no changes to save.", table.name) });
        return saved;
    }));
    context.subscriptions.push(vscode.commands.registerCommand('soro.solve', async (uri?: string, name?: string) => {
        const doc = uri ? vscode.workspace.textDocuments.find(one => one.uri.toString() === uri) : vscode.window.activeTextEditor?.document;
        if (!doc || doc.languageId !== 'soro' || !client) { void vscode.window.showWarningMessage(t('Soro: there is no book in front to solve.')); return undefined; }
        // (Every trial is a calculation of the book: a book that takes long to calculate takes long to solve. It can be
        // given up from the notice; nothing is written then. DESIGN.md §11.215.)
        const lsp = client;
        type Solved = { ok: boolean; status: string; message: string; report: string; edits: { startLine: number; endLine: number; text: string }[] } | null;
        let answer: Solved;
        try {
            answer = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: t('Soro: solving {0}…', path.basename(doc.uri.fsPath)), cancellable: true },
                (_progress, token) => lsp.sendRequest<Solved>('soro/solve', { uri: doc.uri.toString(), ...(name ? { name } : {}) }, token));
        } catch (e) {
            if (e instanceof vscode.CancellationError || (e as { code?: number })?.code === -32800) {
                void vscode.window.showInformationMessage(t('Soro: solving was stopped: nothing is written.'));
                return undefined;
            }
            throw e;
        }
        if (!answer) return undefined;
        if (answer.edits.length > 0) {
            const edit = new vscode.WorkspaceEdit();
            for (const e of answer.edits) edit.replace(doc.uri, new vscode.Range(e.startLine, 0, e.endLine, 0), e.text);
            if (!await vscode.workspace.applyEdit(edit)) { void vscode.window.showErrorMessage(t('Soro: the book could not be changed.')); return undefined; }
        }
        const said = `Soro: ${answer.status}: ${answer.message}`;
        if (answer.ok) void vscode.window.showInformationMessage(said); else void vscode.window.showWarningMessage(said);
        return answer.report;
    }));

    // The CodeLens over a chart's first line, and over a `colors` or a `style` line: a list to choose from (the kinds
    // of chart, the sets of colors, the styles), each with what it is; the one chosen is written over the one that was.
    const chooseFrom = async (names: { name: string; says: string }[], now: string | undefined, placeHolder: string): Promise<string | undefined> =>
        (await vscode.window.showQuickPick(names.map(one => ({ label: one.name, description: one.name === now ? '●' : '', detail: one.says })), { placeHolder, matchOnDetail: true }))?.label;
    context.subscriptions.push(vscode.commands.registerCommand('soro.chooseChartKind', async (uri: string, line: number, kinds: { name: string; says: string }[]) => {
        const doc = vscode.workspace.textDocuments.find(one => one.uri.toString() === uri);
        const picked = await chooseFrom(kinds, doc ? kindOf(doc, line) : undefined, t('Soro: the kind of the chart'));
        if (picked) await vscode.commands.executeCommand('soro.setChartKind', uri, line, picked);
    }));
    context.subscriptions.push(vscode.commands.registerCommand('soro.chooseLook', async (uri: string, line: number, what: string, names: { name: string; says: string }[]) => {
        const doc = vscode.workspace.textDocuments.find(one => one.uri.toString() === uri);
        const said = doc && line < doc.lineCount ? /^(\s*(?:colors|style)\s+)(\p{L}*)/u.exec(doc.lineAt(line).text) : undefined;
        if (!doc || !said) return;
        const picked = await chooseFrom(names, said[2], what === 'colors' ? t('Soro: the colors of the charts') : t('Soro: the style of the charts'));
        if (!picked || picked === said[2]) return;
        const edit = new vscode.WorkspaceEdit();
        edit.replace(doc.uri, new vscode.Range(line, said[1].length, line, said[1].length + said[2].length), picked);
        await applied(edit);
    }));

    // A kind pressed over a chart's first line (its CodeLens): the chart is of that kind.
    context.subscriptions.push(vscode.commands.registerCommand('soro.setChartKind', async (uri: string, line: number, kind: string) => {
        const doc = vscode.workspace.textDocuments.find(one => one.uri.toString() === uri);
        if (!doc || !client) return;
        const answer = await client.sendRequest<{ ok: boolean; message: string; edits: ChartEdit[] } | null>('soro/chart/set', { uri, line, kind });
        if (answer?.ok) await putChartKind(doc, answer.edits);
        else if (answer?.message) void vscode.window.showWarningMessage(`Soro: ${answer.message}`);
    }));

    // The MCP server the extension carries: for Claude Code by a command, for VS Code's own chat by itself.
    context.subscriptions.push(vscode.commands.registerCommand('soro.addMcpServer', () => addMcpToClaudeCode(context)));
    context.subscriptions.push(vscode.commands.registerCommand('soro.removeMcpServer', () => removeMcpFromClaudeCode(context)));
    // The shade of every other row: chosen from a list (the … menu of a grid), kept as a setting, and shown at once in every open grid.
    context.subscriptions.push(
        vscode.commands.registerCommand('soro.chooseStripes', async (given?: unknown) => {
            const names: Record<string, string> = {
                gray: t('Gray (as it comes)'), blue: t('Blue'), green: t('Green'), orange: t('Orange'), violet: t('Violet'), off: t('No stripes'),
            };
            // The grid the reader is in gets a shade of its own (each file's grid, each book's preview can have another);
            // 'default' takes it away again. With no grid in front, it is the setting that is chosen: the shade of the rest.
            // Which grid: the one whose button was pressed. VS Code hands over the file of that tab; the keys may be in
            // another pane (a press on a tab's button does not always move them), so the grid is found by the file:
            // the one with the keys if it is of that file, else the one of that file that is in view.
            const pressed = given instanceof vscode.Uri ? given.toString() : undefined;
            const ofFile = pressed ? [...[...previews].filter(one => one.uri === pressed).map(one => one.panel), ...(sheetEditor?.panelsOf(pressed) ?? [])] : [];
            const front = GridPanel.active();
            // With the keys in the text of a book (the reader writes at the left and looks at the right), the grid meant is
            // the preview of that book that is in view; and with one grid in view and the keys in none, that one. Only
            // with no grid in view is it the setting that is chosen: else the choice went to the setting unseen, and a
            // table that says its own stripes stayed as it was.
            const text = vscode.window.activeTextEditor?.document.uri.toString();
            const ofText = text ? [...previews].filter(one => one.uri === text).map(one => one.panel).filter(one => one.visible) : [];
            const inView = GridPanel.inView();
            const grid = ofFile.length > 0 ? (front && ofFile.includes(front) ? front : ofFile.find(one => one.visible) ?? ofFile[0])
                : front ?? ofText[0] ?? (inView.length === 1 ? inView[0] : undefined);
            // In a book's preview the shade is the table's, and the book says it: the choice is written into the table's `stripes` line.
            const mine = [...previews].find(one => one.panel === grid);
            const inBook = !!grid && !!mine;
            if (inBook && !mine!.table) {
                void vscode.window.showWarningMessage('Soro: ' + t('A table of the book is to be in front: its stripes are written into the book.'));
                return undefined;
            }
            const shown = inBook ? latest.get(mine!.uri)?.book as { tables?: { name: string; stripes?: string; pivot?: boolean }[] } | undefined : undefined;
            const inFront = shown?.tables?.find(one => one.name === mine!.table);
            // What cannot have stripes is said at the press, before a shade is chosen: a pivot (its bands are its groups),
            // and a chart (the table under it is the chart's numbers, not rows of its own).
            if (inBook && shown && (!inFront || inFront.pivot)) {
                void vscode.window.showWarningMessage('Soro: ' + (inFront
                    ? t("'{0}' is a pivot: it has no stripes (its bands are its groups).", mine!.table ?? '')
                    : t("'{0}' is a chart: it has no rows of its own to shade.", mine!.table ?? '')));
                return { grid: true, book: true, value: undefined };
            }
            const written = inFront?.stripes;
            const now = inBook ? { value: written ?? stripes(), own: !!written } : grid?.shade ?? { value: stripes(), own: false };
            const choices: { label: string; description: string; value: string }[] = STRIPES.map(value => ({ label: names[value], description: value === now.value && (now.own || !grid) ? '✓' : '', value }));
            if (grid) choices.push({ label: t('As the setting says ({0})', names[stripes()]), description: now.own ? '' : '✓', value: 'default' });
            // A test (or a key binding) says which; a reader chooses from the list.
            // (A name that is none of them is left at that: no list is opened that nobody asked for.)
            if (typeof given === 'string' && !choices.some(c => c.value === given)) return undefined;
            const chosen = typeof given === 'string' ? given
                : (await vscode.window.showQuickPick(choices, { placeHolder: inBook ? t("The shade of every other row of '{0}': written into the book", mine!.table ?? '') : grid ? t('The shade of every other row, in this grid') : t('The shade of every other row') }))?.value;
            if (!chosen) return undefined;
            if (inBook) {
                const answer = await client!.sendRequest<{ ok: boolean; message: string; edits: { startLine: number; endLine: number; text: string }[] } | null>(
                    'soro/table/stripes', { uri: mine!.uri, table: mine!.table, shade: chosen === 'default' ? null : chosen });
                if (!answer?.ok) {
                    if (answer) void vscode.window.showWarningMessage('Soro: ' + answer.message);
                    return undefined;
                }
                const edit = new vscode.WorkspaceEdit();
                for (const one of answer.edits) edit.replace(vscode.Uri.parse(mine!.uri), new vscode.Range(one.startLine, 0, one.endLine, 0), one.text);
                if (answer.edits.length > 0 && !await applied(edit)) return undefined;
                return { grid: true, book: true, value: chosen };
            }
            if (grid) await grid.shadeAs(chosen === 'default' ? undefined : chosen);
            else {
                await vscode.workspace.getConfiguration('soro').update('stripes', chosen, vscode.ConfigurationTarget.Global);
                GridPanel.restripe();
            }
            return { grid: !!grid, value: chosen };
        }),
        vscode.workspace.onDidChangeConfiguration(change => { if (change.affectsConfiguration('soro.stripes')) GridPanel.restripe(); }),
    );
    // On a CSV file's grid, the button where a preview's button is: the file's book, with its preview.
    // (`which`: the book named of those that read it, or a new one made: from the names over the file's grid, DESIGN.md §11.83.)
    context.subscriptions.push(vscode.commands.registerCommand('soro.openBook', async (given?: unknown, which?: { book?: string; make?: boolean }) => {
        const active = sheetEditor?.activeDocument();
        const uri = given instanceof vscode.Uri ? given : active ? vscode.Uri.parse(active.uri) : undefined;
        if (!uri || !client) return undefined;
        // The book beside the file that reads it is opened where the file is, with its preview; with none, one is made
        // (a pivot chosen from the file's columns). Pressed again, it opens the same book: the books do not pile up.
        const said = await openBookOf(client, uri, which);
        if (said?.bad) void vscode.window.showWarningMessage('Soro: ' + said.message);
        else if (said) vscode.window.setStatusBarMessage('Soro: ' + said.message, 6000);
        return said;
    }));
    // A column's name pressed with the right button in a CSV file's grid: a book made beside the file, with a pivot by
    // that column (or of it summed), opened with its preview (DESIGN.md §11.75). A new book each time, as Σ makes one.
    context.subscriptions.push(vscode.commands.registerCommand('soro.pivotBy', async (given?: unknown, by?: unknown) => {
        if (!(given instanceof vscode.Uri) || typeof by !== 'string' || !client) return undefined;
        const said = await addPivot(client, given, by);
        if (said?.bad) void vscode.window.showWarningMessage('Soro: ' + said.message);
        else if (said) vscode.window.setStatusBarMessage('Soro: ' + said.message, 6000);
        return said;
    }));
    // (The book, its preview and a CSV file of it laid out: DESIGN.md §11.76. For pivot.ts and the tests.)
    context.subscriptions.push(vscode.commands.registerCommand('soro.placeBook', (given?: unknown, data?: unknown) =>
        given instanceof vscode.Uri ? placeBook(given, data instanceof vscode.Uri ? data : undefined) : undefined));
    offerMcpToChat(context);
    // (A moment after the start, and never in its way: whether Claude Code is there is asked of the `claude` command.)
    setTimeout(() => { void offerMcpToClaudeCode(context); }, 5000);

    // The name of a file in a book (`table 取引 from "actual.csv"`) is a link to the file: Ctrl+click opens it, in the
    // grid, in the pane the files of the book are opened in (DESIGN.md §11.81, as from its preview: §11.77). A name with *
    // in it is a link too: to a list of the files it stands for, to choose one from. A file that is not there is nothing
    // to open (the book says so on that line): no link. Of several names, each is one.
    // (A link to the extension's command, not to the file: VS Code opens a file's link where it will, in the pane of the text.)
    context.subscriptions.push(vscode.languages.registerDocumentLinkProvider({ language: 'soro' }, {
        provideDocumentLinks(document) {
            const links: vscode.DocumentLink[] = [];
            const dir = path.dirname(document.uri.fsPath);
            const to = (args: Record<string, string>): vscode.Uri => vscode.Uri.parse('command:soro.openDataFile?' + encodeURIComponent(JSON.stringify([{ book: document.uri.toString(), ...args }])));
            for (let line = 0; line < document.lineCount; line++) {
                const text = document.lineAt(line).text;
                const found = /^table\s+(\S+)\s+from\s+(.*)$/.exec(text);
                if (!found) continue;
                // A file is what stands in quotes, first or after a comma (from "A.csv", "B.csv"): each is the link to its
                // file. (Not a path in a folder the book names, `from logs "A.log"`, nor what `except` leaves out.)
                const sources = found[2].replace(/\s+except\s.*$/, ''), base = text.length - found[2].length;
                for (const quote of sources.matchAll(/(?:^|,\s*)"([^"]+)"/g)) {
                    const name = quote[1], start = base + quote.index + quote[0].length - name.length - 1;
                    const range = new vscode.Range(line, start, line, start + name.length);
                    if (/[*?]/.test(name)) {
                        const link = new vscode.DocumentLink(range, to({ table: found[1], pattern: name }));
                        link.tooltip = t('Choose one of the files it stands for');
                        links.push(link);
                        continue;
                    }
                    const file = path.resolve(dir, name);
                    if (!fs.existsSync(file)) continue;
                    const link = new vscode.DocumentLink(range, to({ file: vscode.Uri.file(file).toString() }));
                    link.tooltip = t('Open the file');
                    links.push(link);
                }
            }
            return links;
        },
    }));
    // (`chosen`: the name of the one chosen from the list, without asking: for the tests.)
    context.subscriptions.push(vscode.commands.registerCommand('soro.openDataFile', (asked?: { book?: string; file?: string; table?: string; pattern?: string; chosen?: string }) =>
        asked?.book ? openDataFile(asked.book, asked) : undefined));

    // A CSV file opens in the grid, which is its editor.
    sheetEditor = new SheetEditor(context, () => client!, () => clipboard);
    context.subscriptions.push(vscode.window.registerCustomEditorProvider(SheetEditor.viewType, sheetEditor,
        { webviewOptions: { retainContextWhenHidden: true }, supportsMultipleEditorsPerDocument: true }));
    // Rows of JSON (a log, JSON Lines) open in the same grid, to be read: when asked for, since such a file is as
    // often read as text (`Open as a Grid`, or VS Code's `Open With…`).
    context.subscriptions.push(vscode.window.registerCustomEditorProvider(ROWS, sheetEditor,
        { webviewOptions: { retainContextWhenHidden: true }, supportsMultipleEditorsPerDocument: true }));

    // The preview of a book is an editor of its file that only reads it: a panel for each time VS Code opens one
    // (beside the text, split off another preview, with the window when it comes back).
    context.subscriptions.push(vscode.window.registerCustomEditorProvider(PREVIEW, {
        openCustomDocument: uri => ({ uri, dispose() { } }),
        resolveCustomEditor: (document, webviewPanel) => resolvePreview(context, document.uri.toString(), webviewPanel),
    }, { webviewOptions: { retainContextWhenHidden: true }, supportsMultipleEditorsPerDocument: true }));

    // A book opened opens its preview beside it (soro.preview.openOnOpen), the keys staying in its text: the first time
    // its text comes to the front in this session, so not when its tab comes back; not in a diff or a copy of git's; not
    // when a preview of it is there already (VS Code brings one back with the window before it is drawn: its tab is
    // asked); and not for a book whose preview was closed, which would come back each time the book is opened.
    unsavedContext = context;
    // (A book not saved yet is named over the grids of the files beside where it will be saved: told when it is opened,
    // a moment after, its text put in by then; and when it is closed, below.)
    context.subscriptions.push(vscode.workspace.onDidOpenTextDocument(document => {
        if (isUnsavedBook(document)) setTimeout(() => sheetEditor?.booksChanged(path.dirname(document.uri.fsPath)), 400);
    }));
    const shownBooks = new Set<string>();
    const previewOf = (uri: string): boolean => [...previews].some(p => p.uri === uri)
        || vscode.window.tabGroups.all.some(group => group.tabs.some(tab => tab.input instanceof vscode.TabInputCustom && tab.input.viewType === PREVIEW && tab.input.uri.toString() === uri));
    const bookShown = (editor: vscode.TextEditor | undefined): void => {
        if (!editor || editor.document.languageId !== 'soro' || editor.document.uri.scheme !== 'file' && !isUnsavedBook(editor.document)) return;
        const uri = editor.document.uri.toString();
        if (shownBooks.has(uri)) return;
        shownBooks.add(uri);
        if (vscode.window.tabGroups.activeTabGroup.activeTab?.input instanceof vscode.TabInputTextDiff) return;
        if (!vscode.workspace.getConfiguration('soro').get<boolean>('preview.openOnOpen', true) || closedPreviews.has(uri) || previewOf(uri)) return;
        void placeBook(editor.document.uri);
    };
    // A book whose last tab is closed is opened afresh next time: its preview comes again, though it was closed while the
    // book was open (as Lily# learnt: a score closed and opened again came without its preview). The tabs say it: the
    // document itself lingers for minutes after its last tab is closed.
    const forgetClosedBooks = (e: vscode.TabChangeEvent): void => {
        const open = new Set(vscode.window.tabGroups.all.flatMap(g => g.tabs).map(tab => tab.input instanceof vscode.TabInputText ? tab.input.uri.toString() : undefined));
        for (const tab of e.closed) {
            const uri = tab.input instanceof vscode.TabInputText ? tab.input.uri.toString() : undefined;
            if (uri && !open.has(uri)) { shownBooks.delete(uri); closedPreviews.delete(uri); }
            // (A preview closed is no more being opened: asked for again, at once, it is opened again.)
            if (tab.input instanceof vscode.TabInputCustom && tab.input.viewType === PREVIEW) previewOpening.delete(tab.input.uri.toString());
        }
    };
    // A book's text and its preview are never in one pane: the text opened where its preview is (or the two brought back
    // so with the window) sends the preview to another pane, the keys staying in the text.
    const apart = (editor: vscode.TextEditor | undefined): void => {
        if (!editor?.viewColumn || editor.document.languageId !== 'soro') return;
        const uri = editor.document.uri.toString();
        for (const one of previews) if (one.uri === uri && one.panel.column === editor.viewColumn) void moveOff(one, [editor.viewColumn]);
    };
    context.subscriptions.push(
        vscode.window.onDidChangeActiveTextEditor(editor => { apart(editor); bookShown(editor); }),
        vscode.window.tabGroups.onDidChangeTabs(forgetClosedBooks),
        vscode.workspace.onDidCloseTextDocument(d => shownBooks.delete(d.uri.toString())));
    apart(vscode.window.activeTextEditor);
    bookShown(vscode.window.activeTextEditor);

    context.subscriptions.push(
        vscode.commands.registerCommand('soro.openPreview', (given?: unknown, avoid?: vscode.ViewColumn[]) => {
            // Nothing that goes wrong here is to pass unseen: a press that does nothing tells nobody anything.
            try { openBook(context, given, Array.isArray(avoid) ? avoid : []); }
            catch (e) { void vscode.window.showErrorMessage(t('Soro: the preview could not be opened: {0}', e instanceof Error ? e.stack ?? e.message : String(e))); }
        }),
        vscode.commands.registerCommand('soro.openGrid', (given?: unknown) => openSheet(context, given)),
        // After a condition was made a subset under a name made up (the light bulb: DESIGN.md §11.484): the editor's own
        // rename is opened on that name, on its new line, for a better one to be typed.
        vscode.commands.registerCommand('soro.renameAt', async (uri: string, line: number, character: number) => {
            const editor = vscode.window.visibleTextEditors.find(e => e.document.uri.toString() === vscode.Uri.parse(uri).toString());
            if (!editor) return;
            await vscode.window.showTextDocument(editor.document, editor.viewColumn);
            editor.selection = new vscode.Selection(line, character, line, character);
            // (A moment: the book with the new line is calculated before a name of it can be renamed.)
            for (let i = 0; i < 20; i++) {
                await new Promise(r => setTimeout(r, 150));
                try { await vscode.commands.executeCommand('vscode.prepareRename', editor.document.uri, editor.selection.active); break; } catch { /* not yet */ }
            }
            await vscode.commands.executeCommand('editor.action.rename');
        }),
        // File > New File…: the file the book is to read is chosen, and a book is made beside it (it names the file by
        // where it lies, so it has to lie somewhere): a pivot chosen from the file's columns, or, where none can be
        // chosen, the table alone. It opens with its preview. A book that is there is never written over.
        vscode.commands.registerCommand('soro.newBook', async (given?: unknown, columns?: ColumnsSaid) => {
            const picked = given instanceof vscode.Uri ? given : (await vscode.window.showOpenDialog({
                title: t('Soro: the file the new book reads'),
                openLabel: t('Make the Book'),
                canSelectMany: false,
                defaultUri: vscode.window.activeTextEditor?.document.uri.scheme === 'file'
                    ? vscode.Uri.file(path.dirname(vscode.window.activeTextEditor.document.uri.fsPath)) : vscode.workspace.workspaceFolders?.[0]?.uri,
                filters: { [t('CSV files, logs and text in columns')]: ['csv', 'tsv', 'tab', 'jsonl', 'ndjson', 'json', 'log', 'txt', 'dat', 'prn'], [t('All files')]: ['*'] },
            }))?.[0];
            if (!picked || !client) return undefined;
            // A folder (of logs, as a customer sent them), or the zip they came in: the book to start from that reads all its
            // files, beside the folder or the zip, never in it, the same as `soro new` writes. With no AI. Soro-Lab roadmap E4,
            // DESIGN.md §11.233.
            const zip = /\.zip$/i.test(picked.fsPath);
            if (zip || fs.statSync(picked.fsPath, { throwIfNoEntry: false })?.isDirectory()) {
                const folder = picked.fsPath.replace(/[\\/]+$/, '');
                const dir = path.dirname(folder), base = (zip ? path.basename(folder, path.extname(folder)) : path.basename(folder)) || 'book';
                // (The name asked for first, as the book's paths are written from where it lies: the next free one where it is
                // taken when the book is written.)
                const target = freeName(bookNames(dir, base));
                const made = await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: t('Soro: reading {0}', base) },
                    () => client!.sendRequest<{ text: string | null; said: string } | null>('soro/folderBook', { uri: picked.toString(), book: target }).then(a => a, () => null));
                if (!made) return undefined;
                if (!made.text) {
                    void vscode.window.showWarningMessage(t('Soro: nothing in {0} was read as a table.', base), { modal: true, detail: made.said });
                    return { message: made.said, bad: true };
                }
                await placeBook((await openNew(target, made.text)).uri);
                return { message: made.said, bad: false };
            }
            // A file with no commas or tabs between its fields: its columns stand at fixed places, and the reader says where
            // (as a spreadsheet asks when it opens such a text). The book says the widths, and reads the file by them.
            if (!/\.(jsonl|ndjson|json)$/i.test(picked.fsPath)) {
                const look = await client.sendRequest<{ fixed: boolean; lines: string[]; widths: number[] } | null>('soro/columnsAt', { uri: picked.toString() }).then(a => a, () => null);
                if (look?.fixed) {
                    const chosen = columns ?? await askColumns(path.basename(picked.fsPath), look.lines, look.widths);
                    if (!chosen) return undefined;
                    const dir = path.dirname(picked.fsPath), base = path.basename(picked.fsPath, path.extname(picked.fsPath));
                    const name = /^[\p{L}_][\p{L}\p{Nd}_]*$/u.test(base) ? base : 'data';
                    const names = chosen.header ? '' : `  names ${chosen.widths.map((_, i) => 'c' + (i + 1)).join(', ')}\n`;
                    const made = await openNew(freeName(bookNames(dir, base)), `book ${quoted(base.replace(/\s+/g, ' '))}\n\ntable ${name} from ${quoted(path.basename(picked.fsPath))}\n  widths ${chosen.widths.join(', ')}\n${names}`);
                    await placeBook(made.uri, picked);
                    return { message: '', bad: false };
                }
            }
            const said = await addPivot(client, picked);
            if (!said?.bad) { if (said) vscode.window.setStatusBarMessage('Soro: ' + said.message, 6000); return said; }
            // No pivot to choose (no column to group by, a file that cannot be read as a table): the book of the table alone,
            // and what was said of the file.
            const dir = path.dirname(picked.fsPath), base = path.basename(picked.fsPath, path.extname(picked.fsPath));
            const name = /^[\p{L}_][\p{L}\p{Nd}_]*$/u.test(base) ? base : 'data';
            const alone = await openNew(freeName(bookNames(dir, base)), `book ${quoted(base.replace(/\s+/g, ' '))}\n\ntable ${name} from ${quoted(path.basename(picked.fsPath))}\n`);
            await placeBook(alone.uri, picked);
            void vscode.window.showWarningMessage('Soro: ' + said.message);
            return said;
        }),
        // On a folder or a zip in the explorer: its book (the same as New Book given the folder).
        vscode.commands.registerCommand('soro.newFolderBook', (given?: unknown) =>
            given instanceof vscode.Uri ? vscode.commands.executeCommand('soro.newBook', given) : undefined),
        // The button that opens rows of JSON in the grid is shown on a file that holds them: not on every log.
        vscode.window.onDidChangeActiveTextEditor(editor => {
            void vscode.commands.executeCommand('setContext', 'soro.rowsInView', !!editor && holdsRows(editor.document));
        }),
        (() => {
            const now = vscode.window.activeTextEditor;
            void vscode.commands.executeCommand('setContext', 'soro.rowsInView', !!now && holdsRows(now.document));
            return { dispose() { } };
        })(),
        vscode.commands.registerCommand('soro.openRows', (given?: unknown) => {
            const input = vscode.window.tabGroups.activeTabGroup.activeTab?.input;
            const uri = given instanceof vscode.Uri ? given
                : vscode.window.activeTextEditor?.document.uri ?? (input instanceof vscode.TabInputText ? input.uri : undefined);
            if (uri) void vscode.commands.executeCommand('vscode.openWith', uri, ROWS);
        }),
        vscode.commands.registerCommand('soro.exportXlsx', (given?: unknown) => exportXlsx(given)),
        vscode.commands.registerCommand('soro.resetZoom', () => GridPanel.resetZoom()),
        // The line over a table in a book's text: the table in the preview (opened beside the text when there is none).
        vscode.commands.registerCommand('soro.showTable', async (uri: string, table: string) => {
            let shown = [...previews].find(p => p.uri === uri);
            if (!shown) {
                await vscode.commands.executeCommand('soro.openPreview', vscode.Uri.parse(uri));
                for (let i = 0; i < 40 && !shown; i++) { await new Promise(r => setTimeout(r, 50)); shown = [...previews].find(p => p.uri === uri); }
                // (The page asks for the book when it is ready: the tab is asked for a moment after.)
                await new Promise(r => setTimeout(r, 400));
            }
            shown?.panel.post({ type: 'show', table });
        }),
        // The line over `widths`: where the columns are is said again, on the page that asked the first time.
        vscode.commands.registerCommand('soro.chooseWidths', async (uri: string, line: number, said?: ColumnsSaid) => {
            const document = await vscode.workspace.openTextDocument(vscode.Uri.parse(uri));
            const from = /^table\s+\S+\s+from\s+"([^"]+)"/.exec([...Array(line).keys()].reverse().map(i => document.lineAt(i).text).find(text => /^table\s/.test(text)) ?? '');
            const now = /^(\s*)widths\s+(.*)$/.exec(document.lineAt(line).text);
            if (!from || !now || !client) return;
            const file = vscode.Uri.file(path.resolve(path.dirname(document.uri.fsPath), from[1]));
            const look = await client.sendRequest<{ lines: string[]; widths: number[] } | null>('soro/columnsAt', { uri: file.toString() }).then(a => a, () => null);
            if (!look) return;
            const before = now[2].split(',').map(part => Number(part.trim())).filter(n => n > 0);
            const chosen = said ?? await askColumns(path.basename(file.fsPath), look.lines, before.length > 0 ? before : look.widths);
            if (!chosen) return;
            const edit = new vscode.WorkspaceEdit();
            edit.replace(document.uri, document.lineAt(line).range, `${now[1]}widths ${chosen.widths.join(', ')}`);
            await applied(edit);
        }),
        vscode.commands.registerCommand('soro.export', (given?: unknown, as?: 'xlsx' | 'csv' | 'md' | 'html' | 'pdf' | 'docx' | 'png' | 'svg', table?: string) => exportAs(given, as, table)),
        vscode.commands.registerCommand('soro.goToLine', goToLine),
        // Each grid follows the file of its kind being looked at.
        vscode.window.onDidChangeActiveTextEditor(editor => {
            if (!editor) {
                // No editor, as far as an extension sees: perhaps a CSV file too large for VS Code to hand over.
                const large = csvInView();
                if (large && sheet && sheet.uri !== large) void showSheet(large);
                return;
            }
            const uri = editor.document.uri.toString();
            if (isCsv(editor.document) && sheet && sheet.uri !== uri) void showSheet(uri);
        }),
        // The cell the cursor is in, in a CSV file, is marked in the grids: the editor is where a cell is typed, the grid where it is read.
        // The grid's own selection goes to that cell only when the reader moved the cursor (keys or mouse): not when an edit
        // the grid made moved it, which would take away the block that was just pasted or cut.
        vscode.window.onDidChangeTextEditorSelection(async event => {
            const document = event.textEditor.document;
            // What is selected in a text of a book is marked in its previews, letter for letter (tellSelected).
            if (document.languageId === 'soro') { tellSelected(event.textEditor); return; }
            if (!isCsv(document)) return;
            const { line, character } = event.selections[0].active;
            const follow = event.kind === vscode.TextEditorSelectionChangeKind.Keyboard || event.kind === vscode.TextEditorSelectionChangeKind.Mouse;
            const uri = document.uri.toString();
            // Only the newest place counts: an answer about an older one, coming late, is dropped.
            const asked = ++cursorAsked;
            if (sheet?.uri === uri) {
                const at = await client?.sendRequest<{ row: number; column: number } | null>('soro/sheet/cellAt', { uri, line, character });
                if (at && asked === cursorAsked) sheet?.panel.post({ type: 'cursor', row: at.row, column: follow ? at.column : -1 });
            }
            for (const one of [...previews]) {
                if (!one.table) continue;
                const at = await client?.sendRequest<{ table: string; row: number; column: number } | null>(
                    'soro/table/cellAt', { uri: one.uri, table: one.table, file: uri, line, character });
                if (at && asked === cursorAsked) one.panel.post({ type: 'cursor', table: at.table, row: at.row, column: follow ? at.column : -1 });
            }
        }),
        vscode.workspace.onDidCloseTextDocument(document => {
            const closed = document.uri.toString();
            // A book not saved yet (newFile.ts) that is closed: its preview, a panel of its own, is closed with it. Closed
            // because it was saved, it is a file now, and its preview is opened as a book's is, where the other was.
            if (isUnsavedBook(document)) {
                const its = [...previews].filter(one => one.uri === closed);
                for (const one of its) one.panel.close();
                latest.delete(closed);
                forgetTexts();
                if (its.length > 0 && fs.existsSync(document.uri.fsPath)) void placeBook(vscode.Uri.file(document.uri.fsPath));
                sheetEditor?.booksChanged(path.dirname(document.uri.fsPath));
                return;
            }
            // A book whose preview is still open stays open to the server (which calculates the books that are open): its text is opened again.
            if ([...previews].some(one => one.uri === closed)) { void vscode.workspace.openTextDocument(document.uri); return; }
            latest.delete(closed);
            forgetTexts();
            if (foldersOf.delete(closed)) watchOutside();
            // (The folders its patterns list too: they were watched, whole, for as long as the window was open.)
            if (listedOf.delete(closed)) watchListed();
        }),
        { dispose: () => { foldersOf.clear(); watchOutside(); listedOf.clear(); watchListed(); } },
        vscode.window.onDidChangeWindowState(state => { if (state.focused) recalculate(true); }),
        watcher, watcher.onDidChange(changedAt), watcher.onDidCreate(changedAt), watcher.onDidDelete(changedAt),
        { dispose: () => { for (const watch of listing.values()) watch.dispose(); listing.clear(); } },
    );

    // The extension starts with VS Code (to ask, once, about Claude Code: see offerMcpToClaudeCode), but its server is
    // started only when there is something for it to do: a book or a CSV file open now, or opened later, or in the
    // folders of the window (then at once, so that the first one opened opens without waiting for it: DESIGN.md §11.62).
    // A window of other things does not start it. (A grid, a preview and every command ask the server for something,
    // and asking starts it.)
    const ours = (document: vscode.TextDocument): boolean => document.languageId === 'soro' || isCsv(document);
    const shown = (): boolean => vscode.workspace.textDocuments.some(ours) || vscode.window.tabGroups.all.some(group => group.tabs.some(tab =>
        tab.input instanceof vscode.TabInputCustom && tab.input.viewType.startsWith('soro.') || tab.input instanceof vscode.TabInputWebview && tab.input.viewType.includes('soro')));
    // A server that does not start (a build that is broken, a runtime missing) is said, and the extension stays up: the
    // grid, the commands and the question about Claude Code are still there. (Thrown out of `activate`, it took all of
    // them with it: the review of 0.2.0.)
    const begin = (): Promise<void> => client!.start().catch((e: unknown) => {
        void vscode.window.showErrorMessage(t('Soro: the language server did not start: {0}', e instanceof Error ? e.message : String(e)));
    });
    if (shown()) await begin();
    else {
        let started = false;
        const start = (): void => {
            if (started) return;
            started = true;
            opened.dispose();
            void begin();
        };
        const opened = vscode.workspace.onDidOpenTextDocument(document => { if (ours(document)) start(); });
        context.subscriptions.push(opened);
        // (One file found is enough; what is under node_modules is not ours.)
        void vscode.workspace.findFiles('**/*.{soro,csv}', '**/node_modules/**', 1).then(found => { if (found.length > 0) start(); }, () => undefined);
    }
    return {
        handlers: () => ({ sheet: sheetHandlers, book: book?.handlers }),
        received: () => ({ sheet: sheet?.panel.received ?? [], book: book?.panel.received ?? [] }),
        useClipboard: other => { clipboard = other; },
        editor: uri => sheetEditor?.handlersOf(uri),
        books: uri => sheetEditor?.booksTold(uri),
        shown: uri => latest.get(uri)?.book,
        preview: uri => [...previews].find(one => one.uri === uri)?.handlers,
        selected: uri => selectedTold.get(uri),
    };
}

export async function deactivate(): Promise<void> {
    await client?.stop();
}

// ---- a CSV file on its own ----

/**
 * The CSV file being looked at. A file over 50 MB has no text editor as far as an extension can
 * see (VS Code keeps it to itself), so the file is taken from what the button was pressed on, or
 * from the tab, before the editor.
 */
/**
 * Whether a file open as text looks like rows of JSON, by its name and its first line that is not blank: an object
 * on it (after a time and a level, in a log), or for a .json file the start of an array of objects.
 */
function holdsRows(document: vscode.TextDocument): boolean {
    const name = document.fileName.toLowerCase();
    if (document.uri.scheme !== 'file' || !/\.(jsonl|ndjson|json|log)$/.test(name)) return false;
    for (let line = 0; line < Math.min(document.lineCount, 50); line++) {
        const text = document.lineAt(line).text;
        if (text.trim() === '') continue;
        if (name.endsWith('.json') && /^﻿?\s*\[\s*(\{|$)/.test(text)) return true;
        const open = text.indexOf('{');
        if (open < 0) return false;
        try { return typeof JSON.parse(text.slice(open)) === 'object'; } catch { return false; }
    }
    return false;
}

function csvInView(given?: unknown): string | undefined {
    const input = vscode.window.tabGroups.activeTabGroup.activeTab?.input;
    const uri = given instanceof vscode.Uri ? given
        : vscode.window.activeTextEditor?.document.uri ?? (input instanceof vscode.TabInputText ? input.uri : undefined);
    return uri && uri.scheme === 'file' && uri.fsPath.toLowerCase().endsWith('.csv') ? uri.toString() : undefined;
}

function openSheet(context: vscode.ExtensionContext, given?: unknown): void {
    const uri = csvInView(given);
    if (!uri) return;
    if (sheet) { void showSheet(uri); return; }

    const of = (): string => sheet!.uri;
    const handlers: GridHandlers = {
        key: of,
        ready: () => showSheet(of()),
        rows: (from, count) => client!.sendRequest('soro/sheet/rows', { uri: of(), from, count }),
        edge: (row, column, step) => client!.sendRequest('soro/sheet/edge', { uri: of(), row, column, step }),
        copy: async (block, cut) => {
            const answer = await client!.sendRequest<{ text: string | null; error: string | null } | null>('soro/sheet/copy', { uri: of(), ...block });
            if (!answer) return undefined;
            if (answer.text === null) return { message: answer.error ?? '', bad: true };
            await clipboard.writeText(answer.text);
            return cut ? change('soro/sheet/clear', { uri: of(), ...block }) : undefined;
        },
        paste: async (row, column, rows, columns) =>
            change('soro/sheet/paste', { uri: of(), row, column, text: await clipboard.readText(), rows, columns }),
        clear: block => change('soro/sheet/clear', { uri: of(), ...block }),
        jump: async (row, column) => {
            const place = await client!.sendRequest<Edit | null>('soro/sheet/locate', { uri: of(), row, column });
            if (!place) return;
            const range = new vscode.Range(place.startLine, place.startCharacter, place.endLine, place.endCharacter);
            await showPlace(of(), range, false);
        },
        explain: async () => '',
        reveal: async () => undefined,
        tab: () => undefined,
        closed: () => { sheet = undefined; sheetHandlers = undefined; watchDisk(undefined); void vscode.commands.executeCommand('setContext', 'soro.sheetFromDisk', false); },
    };
    sheetHandlers = handlers;
    sheet = { panel: new GridPanel(context, 'soro.grid', handlers), uri };
}

async function showSheet(uri: string): Promise<void> {
    if (!sheet) return;
    sheet.uri = uri;
    sheet.panel.title = name(uri);
    const layout = await client!.sendRequest<{ readOnly?: boolean } | null>('soro/sheet/open', { uri });
    if (!layout) return;
    sheet.panel.post({ type: 'layout', layout, words: words() });
    // For a file read from the disk the editor's own "go to line" is ours (package.json): VS Code would tell nothing of where it went.
    void vscode.commands.executeCommand('setContext', 'soro.sheetFromDisk', !!layout.readOnly);
    watchDisk(layout.readOnly ? uri : undefined);
    if (layout.readOnly) {
        sheet.panel.post({ type: 'say', bad: false, message: t(
            'Shown from the disk, to be read: select, copy and jump work; paste and cut do not, and the grid cannot follow the cursor of the editor (Ctrl+G, here or in the editor, takes both to a line). VS Code keeps a file over 50 MB to itself.') });
    }
}

/**
 * Brings the row on a line of the file into the grid and selects its first cell. For a file over
 * 50 MB this is the way from the editor to the grid: VS Code tells an extension nothing of where
 * the cursor is in such a file, so the grid cannot follow it; the line is read off the editor and
 * given here. Answers with the row (for the tests), -1 when the line has none.
 */
async function goToLine(given?: unknown): Promise<number | undefined> {
    // In the grid a CSV file is edited in, only the grid goes there: there is no text beside it.
    if (sheetEditor?.activeDocument()) {
        const line = typeof given === 'number' ? given : Number(await vscode.window.showInputBox({
            prompt: t('The line of the file to go to'),
            validateInput: text => /^\s*[1-9]\d*\s*$/.test(text) ? undefined : t('A line number: 1 or more'),
        }));
        return line ? sheetEditor.goToLine(line) : undefined;
    }
    if (!sheet) return undefined;
    const typed = typeof given === 'number' ? String(given) : await vscode.window.showInputBox({
        prompt: t('The line of the file to show in the grid (as the editor numbers it)'),
        validateInput: text => /^\s*[1-9]\d*\s*$/.test(text) ? undefined : t('A line number: 1 or more'),
    });
    if (!typed) return undefined;
    const at = await client!.sendRequest<{ row: number; column: number } | null>('soro/sheet/cellAt', { uri: sheet.uri, line: +typed - 1, character: 0 });
    // The header's line (a field of it is told, but no row): the top of the grid, and of the file.
    const top = !!at && at.row < 0 && at.column >= 0;
    if (!at || at.row < 0 && !top) {
        sheet.panel.post({ type: 'say', bad: true, message: t('Line {0} has no row.', typed.trim()) });
        return -1;
    }
    if (top) at.row = 0;
    sheet.panel.post({ type: 'cursor', row: at.row, column: 0 });
    // The editor goes to the line too, so the two show the same place; the keys stay where they were pressed.
    const line = +typed - 1;
    await showPlace(sheet.uri, new vscode.Range(line, 0, line, 0), true);
    return at.row;
}

let diskWatch: vscode.Disposable | undefined;

/**
 * A file the grid reads from the disk is watched there: what is typed in its editor does not
 * reach an extension (VS Code keeps a file over 50 MB to itself), but a save does, as a change of
 * the file. The grid then shows the file as saved, at the place it was at. Without a file: stops.
 */
function watchDisk(uri: string | undefined): void {
    diskWatch?.dispose();
    diskWatch = undefined;
    if (!uri) return;
    const file = vscode.Uri.parse(uri).fsPath;
    const watcher = vscode.workspace.createFileSystemWatcher(new vscode.RelativePattern(vscode.Uri.file(path.dirname(file)), path.basename(file)));
    let timer: NodeJS.Timeout | undefined;
    const changed = (): void => {
        // A large file is written for a while: wait until the writing pauses.
        if (timer) clearTimeout(timer);
        timer = setTimeout(async () => {
            if (sheet?.uri !== uri) return;
            const now = await client?.sendRequest<{ rows: number; columns: number; header: string[] } | null>('soro/sheet/open', { uri });
            if (now && sheet?.uri === uri) sheet.panel.post({ type: 'changed', rows: now.rows, columns: now.columns, header: now.header });
        }, 400);
    };
    diskWatch = vscode.Disposable.from(watcher, watcher.onDidChange(changed), watcher.onDidCreate(changed), { dispose: () => { if (timer) clearTimeout(timer); } });
}

// ---- the tables of a book ----

function openBook(context: vscode.ExtensionContext, given?: unknown, avoid: vscode.ViewColumn[] = []): void {
    // Which book: the one whose button was pressed (VS Code hands the file over), else the one the keys are in,
    // else the one in view. With the keys in a grid (a page, not a text editor) there is no "active text editor".
    const isBook = (document: vscode.TextDocument): boolean => document.languageId === 'soro' || document.uri.path.toLowerCase().endsWith('.soro');
    const active = vscode.window.activeTextEditor;
    const uri = given instanceof vscode.Uri && given.path.toLowerCase().endsWith('.soro') ? given.toString()
        : active && isBook(active.document) ? active.document.uri.toString()
        : vscode.window.visibleTextEditors.find(e => isBook(e.document))?.document.uri.toString();
    if (!uri) {
        void vscode.window.showWarningMessage(t('Soro: open a book (.soro) first: its preview is opened from its editor.'));
        return;
    }
    // A preview of the book that is open is brought to the front, where another tab may lie over it; else one is opened
    // beside the text: an editor of the book's file, which VS Code hands to resolvePreview below.
    // The preview is never in the pane of the book's text, nor in those it is told to keep off (the CSV file's grid, from
    // its button): it is in another pane, made when there is none.
    // (The book being laid out, as it was just opened: its preview is being put at the top right. Asked meanwhile, it is
    // asked again once that is done: then the preview is there, and is brought to the front, or it was closed meanwhile,
    // and is opened. Opened at once, a second preview stood beside the first. DESIGN.md §11.76.)
    const laying = placing.get(uri);
    if (laying) { void laying.then(() => openBook(context, vscode.Uri.parse(uri), avoid)); return; }
    const keepOff = [textPane(uri), ...avoid, ...previewKeepsOff.get(uri) ?? []];
    previewKeepsOff.delete(uri);
    const open = [...previews].find(one => one.uri === uri);
    if (open) {
        book = open;
        if (open.panel.column !== undefined && keepOff.includes(open.panel.column)) void moveOff(open, keepOff);
        else open.panel.reveal();
        void showBook(open);
        return;
    }
    // (Asked twice while it is being opened, by itself as the book opens and by a command after: it is opened once.
    // Opened beside a preview not drawn yet, a second one stood beside the first.)
    // The panes a second asking keeps it off are kept (the button of a CSV file's grid asks after the book, opening, has
    // asked by itself): once it is open, it is moved off them.
    // (A preview closed while it was being opened is asked for afresh: its tab closed, it is no more being opened.)
    // (Of a book not saved yet: a panel of its own, beside the text. See unsavedPreview.)
    if (vscode.Uri.parse(uri).scheme === 'untitled') { void openInPane(paneBesides(keepOff), async pane => unsavedPreview(vscode.Uri.parse(uri), pane)); return; }
    const asked = previewOpening.get(uri);
    if (asked !== undefined && Date.now() - asked.at < 3000) { asked.keepOff.push(...avoid); return; }
    // The pane it would go to shows a CSV file's grid in front (the book on the left, the file on the right): not over the
    // file, but laid out as a book is opened, the preview at the top right and the file moved under it (DESIGN.md §11.79).
    const front = vscode.window.tabGroups.all.find(g => g.viewColumn === paneBesides(keepOff))?.activeTab?.input;
    if (front instanceof vscode.TabInputCustom && front.viewType === SheetEditor.viewType) { void placeBook(vscode.Uri.parse(uri), front.uri); return; }
    const opening = { at: Date.now(), keepOff };
    previewOpening.set(uri, opening);
    void openInPane(paneBesides(keepOff), pane => vscode.commands.executeCommand('vscode.openWith', vscode.Uri.parse(uri), PREVIEW, { viewColumn: pane, preserveFocus: true }))
        .then(() => undefined, () => undefined)
        .finally(() => {
            if (previewOpening.get(uri) === opening) previewOpening.delete(uri);
            const shown = [...previews].find(one => one.uri === uri);
            if (shown?.panel.column !== undefined && opening.keepOff.includes(shown.panel.column)) void moveOff(shown, opening.keepOff);
        });
}
/**
 * The book laid out (DESIGN.md §11.76): its text in the left half and its preview on the right; come to from a CSV file
 * (`data`: its grid, a pivot added to it), that file's grid under the preview. A book opened alone opens no file: the
 * first it reads was a file that happened to come first (`*.log` by name), a log is no grid without the book's `format`,
 * and its tables are tabs of the preview. The panes are made so when they are not; when they are, they stay as the
 * reader sized them. Each is moved to its pane, or
 * opened there; the keys end in the text. (Asked again while it is being laid out, as showing the book asks by itself:
 * the one laying out.)
 */
const placing = new Map<string, Promise<void>>();

/**
 * The preview of a book not saved yet (newFile.ts): a panel of its own, where the preview of a book is an editor of its
 * file. There is no file; and an editor of the document itself, opened as VS Code opens a preview, closes the
 * document, its text lost. One at most for a book: asked for again, it is brought to the front. It is closed when the
 * book is (saved, the book is a file, and its preview is opened as any book's: see activate).
 */
let unsavedContext: vscode.ExtensionContext | undefined;
function unsavedPreview(bookUri: vscode.Uri, pane: vscode.ViewColumn): void {
    const open = [...previews].find(one => one.uri === bookUri.toString());
    if (open) { open.panel.reveal(); return; }
    if (!unsavedContext) return;
    const panel = vscode.window.createWebviewPanel('soro.previewUnsaved', path.basename(bookUri.fsPath), { viewColumn: pane, preserveFocus: true }, { enableScripts: true, retainContextWhenHidden: true });
    resolvePreview(unsavedContext, bookUri.toString(), panel);
}

function placeBook(bookUri: vscode.Uri, data?: vscode.Uri): Promise<void> {
    const key = bookUri.toString();
    const was = placing.get(key);
    if (was) return was;
    const run = (async () => {
        const document = await vscode.workspace.openTextDocument(bookUri);
        // (Only a file the grid opens: a book made beside a log or rows of JSON is come to from no grid.)
        const file = data && /\.(csv|tsv|tab)$/i.test(data.fsPath) ? data : undefined;
        await shapePanes(!!file);
        // Each opened in its pane (brought to the front there when it is there already). A copy of it in another pane is
        // closed once all three are in theirs: closed before, the pane it leaves empty would close, and the panes after it
        // would be numbered anew. (Moving a tab is closing it in one pane: the same.)
        const same = (a: vscode.Uri, b: vscode.Uri): boolean => a.fsPath.toLowerCase() === b.fsPath.toLowerCase();
        const of = (uri: vscode.Uri, type?: string) => (tab: vscode.Tab): boolean => type === undefined
            ? tab.input instanceof vscode.TabInputText && same(tab.input.uri, uri)
            : tab.input instanceof vscode.TabInputCustom && tab.input.viewType === type && same(tab.input.uri, uri);
        const placed: [vscode.ViewColumn, (tab: vscode.Tab) => boolean][] = [[vscode.ViewColumn.One, of(bookUri)]];
        await vscode.window.showTextDocument(document, { viewColumn: vscode.ViewColumn.One, preview: false });
        // The preview at the top right.
        previewKeepsOff.delete(key);
        const opening = { at: Date.now(), keepOff: [vscode.ViewColumn.One, vscode.ViewColumn.Three] as (vscode.ViewColumn | undefined)[] };
        previewOpening.set(key, opening);
        try {
            // (Of a book not saved yet: a panel of its own. See unsavedPreview.)
            if (bookUri.scheme === 'untitled') unsavedPreview(bookUri, vscode.ViewColumn.Two);
            else { await vscode.commands.executeCommand('vscode.openWith', bookUri, PREVIEW, { viewColumn: vscode.ViewColumn.Two, preserveFocus: true }); placed.push([vscode.ViewColumn.Two, of(bookUri, PREVIEW)]); }
        }
        catch { /* (the book cannot be shown: its text is) */ }
        finally { if (previewOpening.get(key) === opening) previewOpening.delete(key); }
        // The file at the bottom right.
        if (file) {
            await vscode.commands.executeCommand('vscode.openWith', file, SheetEditor.viewType, { viewColumn: vscode.ViewColumn.Three, preserveFocus: true, preview: false });
            placed.push([vscode.ViewColumn.Three, of(file, SheetEditor.viewType)]);
        }
        const strays = vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(tab => placed.some(([pane, is]) => is(tab) && tab.group.viewColumn !== pane));
        if (strays.length > 0) await vscode.window.tabGroups.close(strays, true);
        await vscode.window.showTextDocument(document, { viewColumn: vscode.ViewColumn.One, preview: false });
    })().finally(() => placing.delete(key));
    placing.set(key, run);
    return run;
}

// The panes as a book is laid out in: one on the left and two above each other on the right (with a file), or two side
// by side. Left as they are when they are so already (sized as the reader sized them); without a file, three as well
// (the preview at the top right, what was under it staying there).
async function shapePanes(withFile: boolean): Promise<void> {
    type Group = { size?: number; groups?: Group[] };
    const now = await vscode.commands.executeCommand<{ orientation: number; groups: Group[] }>('vscode.getEditorLayout');
    const plain = (g: Group) => !g.groups || g.groups.length === 0;
    const already = now.orientation === 0 && now.groups.length === 2 && plain(now.groups[0])
        && (plain(now.groups[1]) ? !withFile : now.groups[1].groups?.length === 2 && now.groups[1].groups.every(plain));
    if (already) return;
    await vscode.commands.executeCommand('vscode.setEditorLayout', {
        orientation: 0,
        groups: [{ size: 0.5 }, withFile ? { size: 0.5, groups: [{ size: 0.5 }, { size: 0.5 }] } : { size: 0.5 }],
    });
}

/**
 * The pane the files of a book are opened in (DESIGN.md §11.77, §11.81): never its preview's (`preview`, else the pane of
 * one of its previews) nor its text's; one with a CSV file's grid in it already (they are opened together there); else
 * another there is; else one made under its preview; with no preview, one made after the last.
 */
function dataPane(book: string, preview: vscode.ViewColumn | undefined = [...previews].find(p => p.uri === book && p.panel.column !== undefined)?.panel.column): Pane {
    const keepOff = [preview, textPane(book)];
    const grids = vscode.window.tabGroups.all.find(g => !keepOff.includes(g.viewColumn)
        && g.tabs.some(tab => tab.input instanceof vscode.TabInputCustom && tab.input.viewType === SheetEditor.viewType));
    const other = vscode.window.tabGroups.all.map(g => g.viewColumn).find(pane => !keepOff.includes(pane));
    return grids?.viewColumn ?? other ?? (preview !== undefined ? { under: preview } : paneBesides(keepOff));
}

/**
 * A file the book names, opened from its name in the book's text (Ctrl+click), where the book's files are opened. A
 * name with * in it: one of the files it stands for, chosen from a list (as the server read them for the table).
 */
async function openDataFile(book: string, asked: { file?: string; table?: string; pattern?: string; chosen?: string }): Promise<void> {
    let file = asked.file;
    if (!file && asked.table && asked.pattern) {
        const answer = await client?.sendRequest<{ groups?: { table: string; files: string[] }[] } | null>('soro/book/files', { uri: book });
        const folder = path.dirname(vscode.Uri.parse(book).fsPath);
        const named = (answer?.groups?.find(g => g.table === asked.table)?.files ?? [])
            .map(uri => ({ uri, name: path.relative(folder, vscode.Uri.parse(uri).fsPath).replace(/\\/g, '/') }));
        // Those the name stands for (of a table that reads others too); its * is any letters, its ? one.
        const like = new RegExp('^' + asked.pattern.replace(/\\/g, '/').replace(/^\.\//, '').split('').map(c => c === '*' ? '.*' : c === '?' ? '.' : c.replace(/[.+^${}()|[\]\\]/g, '\\$&')).join('') + '$', 'i');
        const files = named.filter(f => like.test(f.name)).length > 0 ? named.filter(f => like.test(f.name)) : named;
        if (files.length === 0) { void vscode.window.showInformationMessage(t('Soro: no file is there that {0} stands for.', asked.pattern)); return; }
        const picked = asked.chosen !== undefined ? files.find(f => f.name === asked.chosen)
            : files.length === 1 ? files[0]
            : (await vscode.window.showQuickPick(files.map(f => ({ label: f.name, file: f })), { placeHolder: t('Soro: which of the files of {0}?', asked.pattern), matchOnDescription: true }))?.file;
        file = picked?.uri;
    }
    if (!file) return;
    const uri = vscode.Uri.parse(file);
    await openInPane(dataPane(book), pane => vscode.commands.executeCommand('vscode.open', uri, { viewColumn: pane, preserveFocus: true, preview: false }));
}

/** A preview moved to a pane that is none of these. */
function moveOff(preview: Preview, keepOff: (vscode.ViewColumn | undefined)[]): Promise<void> {
    return openInPane(paneBesides(keepOff), async pane => preview.panel.reveal(pane));
}

const PREVIEW = 'soro.preview';
const ROWS = 'soro.rows';
/** The books whose preview is being opened: since when, and the panes it is to keep off. */
const previewOpening = new Map<string, { at: number; keepOff: (vscode.ViewColumn | undefined)[] }>();

/** A preview of a book in a panel VS Code made for it (opened, split off another, or brought back with the window). */
function resolvePreview(context: vscode.ExtensionContext, uri: string, webviewPanel: vscode.WebviewPanel): void {
    const self = { uri } as Preview;
    const of = (): string => self.uri;
    // Where a CSV file of the book is opened to be changed, in front, where it is seen: in a pane of the grids of CSV files
    // (one that holds one already: they are opened together there), never in the preview's pane nor in the book's text's;
    // with none, in another pane there is; with none, in one made under the preview (the lower half of its pane: as a book
    // is laid out, DESIGN.md §11.76 and §11.77).
    const beside = (): Pane => dataPane(of(), self.panel.column);
    const handlers: GridHandlers = {
        key: of,
        written: true,
        ready: () => showBook(self),
        front: () => { book = self; },
        rows: (from, count, table, level) => client!.sendRequest('soro/table/rows', { uri: of(), table, from, count, level }),
        edge: (row, column, step, table, level) => client!.sendRequest('soro/table/edge', { uri: of(), table, row, column, step, level }),
        copy: async (block, cut, table) => {
            const answer = await client!.sendRequest<{ text: string } | null>('soro/table/copy', { uri: of(), table, ...block });
            if (!answer) return undefined;
            await clipboard.writeText(answer.text);
            return cut ? change('soro/table/clear', { uri: of(), table, ...block }, beside()) : undefined;
        },
        paste: async (row, column, rows, columns, table) =>
            change('soro/table/paste', { uri: of(), table, row, column, text: await clipboard.readText(), rows, columns }, beside()),
        clear: (block, table) => change('soro/table/clear', { uri: of(), table, ...block }, beside()),
        // A cell of a table's data typed in the preview: written into its CSV file (or its line of the book).
        set: (row, column, value, table, at) => change('soro/table/set', { uri: of(), table, row, column, value, at }, beside()),
        addColumn: (text, table) => change('soro/table/addColumn', { uri: of(), table, text }, beside()),
        column: (what, column, text, table) => change('soro/table/column', { uri: of(), table, what, column, text }, beside()),
        deleteRows: (firstRow, lastRow, table) => change('soro/table/deleteRows', { uri: of(), table, firstRow, lastRow }, beside()),
        // A table begun from the preview: its CSV file is made (empty) beside the book, the book's line is written, and its tab comes to the front.
        newTable: async name => {
            const answer = await client!.sendRequest<(Change & { create?: string | null }) | null>('soro/table/new', { uri: of(), name });
            if (!answer) return undefined;
            if (!answer.ok) return answer.message ? { message: answer.message, bad: true } : undefined;
            const edit = new vscode.WorkspaceEdit();
            if (answer.create) edit.createFile(vscode.Uri.parse(answer.create), { ignoreIfExists: true });
            for (const file of answer.files ?? []) for (const e of file.edits) edit.replace(vscode.Uri.parse(file.uri), new vscode.Range(e.startLine, e.startCharacter, e.endLine, e.endCharacter), e.text);
            if (!await vscode.workspace.applyEdit(edit)) return { message: t('The book could not be changed.'), bad: true };
            void vscode.commands.executeCommand('soro.showTable', of(), name.trim());
            return undefined;
        },
        detail: (row, table, look) => client!.sendRequest('soro/table/detail', { uri: of(), table, row, ...look }),
        quoteRows: quote => client!.sendRequest('soro/quote/rows', { uri: of(), quote }),
        checkRows: check => client!.sendRequest('soro/check/rows', { uri: of(), check }),
        seen: () => client!.sendRequest('soro/seen', { uri: of() }),
        detailValues: (row, column, filters, table) => client!.sendRequest('soro/table/detailValues', { uri: of(), table, row, column, filters }),
        // A pivot put together otherwise from the preview: the book's lines are written anew, as one step Undo takes back.
        fields: table => client!.sendRequest('soro/pivot/fields', { uri: of(), table }),
        setPivot: async (table, rows, cols, fn, column) => {
            const answer = await client!.sendRequest<{ ok: boolean; message: string; edits: { startLine: number; endLine: number; text: string }[] } | null>(
                'soro/pivot/set', { uri: of(), table, rows, cols, fn, column });
            if (!answer) return undefined;
            if (!answer.ok) return { message: answer.message, bad: true };
            const edit = new vscode.WorkspaceEdit();
            const target = vscode.Uri.parse(of());
            for (const e of answer.edits) edit.replace(target, new vscode.Range(e.startLine, 0, e.endLine, 0), e.text);
            if (!await vscode.workspace.applyEdit(edit)) return { message: t('The book could not be changed.'), bad: true };
            return answer.message ? { message: answer.message, bad: false } : undefined;
        },
        // A chart turned to another kind from the preview: the word of its line is written anew, as one step Undo takes back.
        setChart: async (chart, kind) => {
            const answer = await client!.sendRequest<{ ok: boolean; message: string; edits: { startLine: number; endLine: number; text: string }[] } | null>(
                'soro/chart/set', { uri: of(), chart, kind });
            if (!answer) return undefined;
            if (!answer.ok) return { message: answer.message, bad: true };
            const edit = new vscode.WorkspaceEdit();
            const target = vscode.Uri.parse(of());
            for (const e of answer.edits) edit.replace(target, new vscode.Range(e.startLine, 0, e.endLine, 0), e.text);
            if (!await vscode.workspace.applyEdit(edit)) return { message: t('The book could not be changed.'), bad: true };
            return undefined;
        },
        solve: name => { void vscode.commands.executeCommand('soro.solve', of(), name); },
        // The colors or the style of a chart chosen in the preview: its line (the chart's own, else the book's) is written, or one is put at the head of the book.
        setLook: async (chart, what, name, step) => {
            const answer = await client!.sendRequest<{ ok: boolean; message: string; edits: { startLine: number; endLine: number; text: string }[] } | null>(
                'soro/chart/look', { uri: of(), chart, what, ...(name === null ? { step } : { name }) });
            if (!answer) return undefined;
            if (!answer.ok) return { message: answer.message, bad: true };
            const edit = new vscode.WorkspaceEdit();
            const target = vscode.Uri.parse(of());
            for (const e of answer.edits) edit.replace(target, new vscode.Range(e.startLine, 0, e.endLine, 0), e.text);
            if (!await vscode.workspace.applyEdit(edit)) return { message: t('The book could not be changed.'), bad: true };
            return undefined;
        },
        // A table of the book filtered and sorted by hand: a way of looking at it, kept by the server; the book is not changed.
        filter: async (filters, table, row) => {
            const answer = await client!.sendRequest<{ ok: boolean; message: string; at?: number | null } | null>('soro/table/filter', { uri: of(), table, filters, row });
            if (!answer) return undefined;
            if (!answer.ok) {
                self.panel.post({ type: 'filterRefused' });
                return { message: answer.message, bad: true };
            }
            self.panel.post({ type: 'filtered', columns: filters.map(f => f.column) });
            if (typeof answer.at === 'number') self.panel.post({ type: 'lookedAt', table, row: answer.at });
            return undefined;
        },
        sort: async (column, descending, table, all, row) => {
            const answer = await client!.sendRequest<{ at?: number | null } | null>('soro/table/sort', { uri: of(), table, column, descending, all: !!all, row });
            if (typeof answer?.at === 'number') self.panel.post({ type: 'lookedAt', table, row: answer.at });
            return undefined;
        },
        // The order sorted in here made the book's own: its sort line written, as one step Undo takes back.
        sortToBook: async table => {
            const answer = await client!.sendRequest<{ ok: boolean; message: string; edits: { startLine: number; endLine: number; text: string }[] } | null>(
                'soro/table/sortToBook', { uri: of(), table });
            if (!answer) return undefined;
            if (!answer.ok) return { message: answer.message, bad: true };
            const edit = new vscode.WorkspaceEdit();
            const target = vscode.Uri.parse(of());
            for (const e of answer.edits) edit.replace(target, new vscode.Range(e.startLine, 0, e.endLine, 0), e.text);
            if (!await vscode.workspace.applyEdit(edit)) return { message: t('The book could not be changed.'), bad: true };
            return undefined;
        },
        values: (column, table) => client!.sendRequest('soro/table/values', { uri: of(), table, column }),
        marked: async (around, table, row) => {
            const answer = await client!.sendRequest<{ ok: boolean; message: string; at?: number | null } | null>('soro/table/marked', { uri: of(), table, around, row });
            return answer ? { said: answer.message ? { message: answer.message, bad: !answer.ok } : undefined, row: answer.at ?? undefined } : undefined;
        },
        mark: (row, table, _line, whole, name) => change('soro/table/mark', { uri: of(), table, row, whole: whole === true, ...(name === undefined ? {} : { name }) }, beside()),
        markedRows: async table => (await client!.sendRequest<{ rows: number[]; count: number; total: number; named?: number[]; names?: string[][] } | null>('soro/table/markedRows', { uri: of(), table })) ?? { rows: [], count: 0, total: 0 },
        nextMark: async (row, back, table, named) => (await client!.sendRequest<MarkGoneTo | null>('soro/table/nextMark', { uri: of(), table, row, back, named: !!named })) ?? { row: -1, index: 0, count: 0 },
        jump: async (row, column, table) => {
            const place = await client!.sendRequest<{ uri: string; line: number; start: number; end: number } | null>('soro/locate', { uri: of(), table, row, column });
            if (place) await show(place.uri, new vscode.Range(place.line, place.start, place.line, place.end));
        },
        // A place a text or a row says, `db.csv:3`: the file of the book, shown at that line.
        openPlace: async place => {
            const at = await client!.sendRequest<{ uri: string; line: number } | null>('soro/place', { uri: of(), place });
            if (at) await show(at.uri, new vscode.Range(at.line, 0, at.line, 0));
        },
        explain: async (row, column, table) =>
            (await client!.sendRequest<{ text: string }>('soro/explain', { uri: of(), table, row, column })).text,
        reveal: async (line, quiet) => {
            if (quiet) {
                // A click in the preview: the text follows where it is in sight, and nothing is opened or brought to the front.
                for (const editor of vscode.window.visibleTextEditors.filter(e => e.document.uri.toString() === of())) {
                    const start = editor.document.lineAt(Math.min(Math.max(line - 1, 0), editor.document.lineCount - 1)).range;
                    const from = new vscode.Position(start.start.line, editor.document.lineAt(start.start.line).firstNonWhitespaceCharacterIndex);
                    editor.selection = new vscode.Selection(from, from);
                    editor.revealRange(start, vscode.TextEditorRevealType.InCenterIfOutsideViewport);
                }
                return;
            }
            const document = await vscode.workspace.openTextDocument(vscode.Uri.parse(of()));
            const at = document.lineAt(Math.min(Math.max(line - 1, 0), document.lineCount - 1)).range.start;
            await show(of(), new vscode.Range(at, at));
        },
        select: (text, from, to) => {
            // (As a click in the preview: the text follows where it is in sight, and nothing is opened or brought to the front.)
            for (const editor of vscode.window.visibleTextEditors.filter(e => e.document.uri.toString() === of())) {
                const at = placeOf(editor.document, text);
                if (!at) continue;
                const place = (p: Place): vscode.Position => { const b = inBook(at, p); return editor.document.validatePosition(new vscode.Position(b.line, b.ch)); };
                const selection = new vscode.Selection(place(from), place(to));
                selectedByPage = { uri: of(), selection };
                selectedTold.delete(of());
                editor.selection = selection;
                editor.revealRange(selection, vscode.TextEditorRevealType.InCenterIfOutsideViewport);
            }
        },
        tab: table => { self.table = table; },
        // The files of each table that reads files, for the preview to choose one from (DESIGN.md §11.80): named from the
        // book's folder, as the book names them.
        dataFiles: async () => {
            const answer = await client!.sendRequest<{ groups?: { table: string; files: string[] }[] } | null>('soro/book/files', { uri: of() });
            const folder = path.dirname(vscode.Uri.parse(of()).fsPath);
            return (answer?.groups ?? []).map(g => ({ table: g.table, files: g.files.map(uri => ({ uri, name: path.relative(folder, vscode.Uri.parse(uri).fsPath).replace(/\\/g, '/') })) }));
        },
        openData: async (file?: string) => {
            // One chosen: it alone, where the files of the book are opened.
            if (file) {
                await openInPane(beside(), pane => vscode.commands.executeCommand('vscode.open', vscode.Uri.parse(file), { viewColumn: pane, preserveFocus: true, preview: false }));
                return undefined;
            }
            const answer = await client!.sendRequest<{ files: string[] } | null>('soro/book/files', { uri: of() });
            if (!answer || answer.files.length === 0) return { message: t('This book reads no CSV file.'), bad: false };
            // More than a handful would bury the book under tabs: they are named, not opened.
            const most = 8;
            if (answer.files.length > most)
                return { message: t('The book reads {0} files: too many to open at once (the most is {1}). Ctrl+click a file name in the book to open one.', answer.files.length, most), bad: true };
            // (In one pane: made for the first, when it is to be a new one, and the others put there with it.)
            let column: Pane = beside();
            for (const file of answer.files)
                await openInPane(column, pane => { column = pane; return vscode.commands.executeCommand('vscode.open', vscode.Uri.parse(file), { viewColumn: pane, preserveFocus: true, preview: false }); });
            return undefined;
        },
        // The folder the files of a table are in, as the book last calculated says it (the page names the table alone:
        // no path is taken on its word). Within an archive there is no such folder: the nearest that is one, the archive's.
        openFolder: async (table: string) => {
            const tables = (latest.get(of())?.book as { tables?: { name: string; folder?: string | null }[] } | null | undefined)?.tables;
            const said = tables?.find(x => x.name === table)?.folder;
            if (!said) return undefined;
            let folder = said;
            while (!(fs.existsSync(folder) && fs.statSync(folder).isDirectory()) && path.dirname(folder) !== folder) folder = path.dirname(folder);
            if (!fs.existsSync(folder)) return { message: t('There is no folder {0} here.', said), bad: true };
            await vscode.env.openExternal(vscode.Uri.file(folder));
            return undefined;
        },
        closed: () => {
            previews.delete(self);
            if (book === self) book = [...previews].pop();
            // (Closed by the reader: not opened again by itself while the book stays open.)
            // (Only while its text is open: closed together with it, as all the tabs are, the panel goes after the tabs have
            // gone, and the book would be kept from its preview the next time it is opened.)
            const textOpen = vscode.window.tabGroups.all.some(g => g.tabs.some(tab => tab.input instanceof vscode.TabInputText && tab.input.uri.toString() === self.uri));
            if (textOpen && ![...previews].some(p => p.uri === self.uri)) closedPreviews.add(self.uri);
        },
    };
    self.handlers = handlers;
    self.panel = new GridPanel(context, webviewPanel, handlers);
    previews.add(self);
    book = self;
    // The server calculates the books that are open as text: the book's is opened (not shown) if it is not.
    void vscode.workspace.openTextDocument(vscode.Uri.parse(uri));
}

async function showBook(preview: Preview): Promise<void> {
    preview.panel.stripe();
    const known = latest.get(preview.uri);
    preview.panel.post({ type: 'book', book: known?.book ?? null, words: words() });
    // The book is asked for, and asked for again while the server does not have it yet or is not up yet (a preview
    // that VS Code brought back with the window asks before the book's text is open there): a preview is never left
    // saying there is no book when there is one.
    const ask = async (tried: number): Promise<void> => {
        if (!previews.has(preview)) return;
        const answer = client ? await client.sendRequest<{ known?: boolean } | null>('soro/refreshPreview', { uri: preview.uri }).then(a => a, () => undefined) : undefined;
        if (answer?.known !== false && answer !== undefined) return;
        if (tried < 40) setTimeout(() => { void ask(tried + 1); }, 250);
    };
    void ask(0);
}

// ---- changes ----

/** The edits of a change, for one file (a CSV file on its own) or by file (a table of a book may read several). */
interface Change { ok: boolean; message: string; edits?: Edit[]; files?: { uri: string; edits: Edit[] }[]; stores?: { uri: string; ops: unknown[] }[] }

/**
 * Asks the server what a paste or a cut comes to and makes those edits in the CSV files'
 * documents, as one step that Undo takes back in their editors. The files are not saved: they are
 * the editor's, and show there as changed.
 */
async function change(method: string, params: { uri: string } & Record<string, unknown>, beside?: Pane): Promise<Said | undefined> {
    const answer = await client!.sendRequest<Change | null>(method, params);
    if (!answer) return undefined;
    if (answer.ok) {
        // A CSV file is changed in its own grid (opened beside, when it is not open): see SheetEditor.table.
        // (What was changed before a part that could not be is said, not taken back from here: each is a step of its
        // own file's Undo, which a take-back from here would leave behind.)
        const made: string[] = [];
        const partly = (why: string): Said => ({
            bad: true,
            message: made.length === 0 ? why : why + ' ' + t('{0} changed all the same: Ctrl+Z there takes it back.', made.join(', ')),
        });
        for (const store of answer.stores ?? []) {
            const said = await sheetEditor?.table(vscode.Uri.parse(store.uri), store.ops, beside);
            if (said?.bad) return partly(said.message);
            made.push(path.basename(vscode.Uri.parse(store.uri).fsPath));
        }
        const edit = new vscode.WorkspaceEdit();
        for (const file of answer.files ?? [{ uri: params.uri, edits: answer.edits ?? [] }]) {
            const target = vscode.Uri.parse(file.uri);
            for (const e of file.edits) edit.replace(target, new vscode.Range(e.startLine, e.startCharacter, e.endLine, e.endCharacter), e.text);
        }
        // (The editor may refuse it: a file read-only, or changed meanwhile. The change was said to be made all the same.)
        if (edit.size > 0 && !await vscode.workspace.applyEdit(edit))
            return partly(t('The editor did not make the change in {0}.', [...new Set(edit.entries().map(([u]) => path.basename(u.fsPath)))].join(', ')));
    }
    return answer.message ? { message: answer.message, bad: !answer.ok } : undefined;
}

/**
 * A column renamed from the book (F2): the files held in their own grids changed there first, then the edits of the book
 * and of the other files handed back to the editor (which makes them, and shows them in its preview when asked to).
 */
async function renameColumn(document: vscode.TextDocument, position: vscode.Position, newName: string): Promise<vscode.WorkspaceEdit | undefined> {
    const answer = await client!.sendRequest<Change | null>('soro/rename', { textDocument: { uri: document.uri.toString() }, position: { line: position.line, character: position.character }, newName });
    if (!answer) return undefined;
    if (!answer.ok) throw new Error(answer.message || t('Nothing is renamed.'));
    for (const store of answer.stores ?? []) {
        const said = await sheetEditor?.table(vscode.Uri.parse(store.uri), store.ops, undefined);
        if (said?.bad) throw new Error(said.message);
    }
    const edit = new vscode.WorkspaceEdit();
    for (const file of answer.files ?? [])
        for (const e of file.edits) edit.replace(vscode.Uri.parse(file.uri), new vscode.Range(e.startLine, e.startCharacter, e.endLine, e.endCharacter), e.text);
    return edit;
}

/**
 * Shows a range of a book or a CSV file in an editor, selected, in the group where the files are
 * edited, not over a grid.
 */
/**
 * Shows a place of a file in its editor. A file VS Code does not give to extensions (over 50 MB)
 * cannot be opened from here: VS Code itself is asked to show the place.
 */
async function showPlace(uri: string, range: vscode.Range, preserveFocus: boolean): Promise<void> {
    try {
        await show(uri, range, preserveFocus);
    } catch {
        const target = vscode.Uri.parse(uri);
        const tab = vscode.window.tabGroups.all.flatMap(g => g.tabs)
            .find(t => t.input instanceof vscode.TabInputText && t.input.uri.toString() === target.toString());
        await vscode.commands.executeCommand('vscode.open', target, { selection: range, preserveFocus, viewColumn: tab?.group.viewColumn ?? vscode.ViewColumn.One });
    }
}

async function show(uri: string, range: vscode.Range, preserveFocus = false): Promise<void> {
    const document = await vscode.workspace.openTextDocument(vscode.Uri.parse(uri));
    const shown = vscode.window.visibleTextEditors.find(e => e.document.uri.toString() === document.uri.toString());
    const files = vscode.window.visibleTextEditors.find(e => e.document.languageId === 'soro' || isCsv(e.document));
    const editor = await vscode.window.showTextDocument(document, { viewColumn: shown?.viewColumn ?? files?.viewColumn ?? vscode.ViewColumn.One, preserveFocus });
    const end = document.lineAt(Math.min(range.end.line, document.lineCount - 1)).range.end;
    const clipped = new vscode.Range(range.start, range.end.isAfter(end) ? end : range.end);
    editor.selection = new vscode.Selection(clipped.start, clipped.end);
    editor.revealRange(clipped, vscode.TextEditorRevealType.InCenterIfOutsideViewport);
}
