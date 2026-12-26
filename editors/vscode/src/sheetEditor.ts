import * as path from 'path';
import * as vscode from 'vscode';
import { t } from './l10n';
import { LanguageClient } from 'vscode-languageclient/node';
import { GridHandlers, GridPanel, Said, words } from './grid';
import { booksOf } from './pivot';
import { openInPane, Pane } from './panes';

/** What the server says after something was done to a file: whether it was, and the file's size and header now. */
interface Answer { ok: boolean; message: string; rows: number; total: number; columns: number; header: string[]; changed: boolean; at?: number | null }

/** Reads and writes the clipboard (the tests put a stand-in here when the system's does not work). */
export interface Clipboard { readText(): Thenable<string>; writeText(value: string): Thenable<void> }

/** A CSV file open in the grid. Its text and its changes are the server's; this is the editor's handle on it. */
class SheetDocument implements vscode.CustomDocument {
    readonly panels = new Set<GridPanel>();
    handlers: GridHandlers | undefined;
    /** How many columns the grids were last told of. */
    columns: number | undefined;
    /** Whether what the server had to say of how the file was opened has been said. */
    noticed = false;
    /** The reader said to write over what another program wrote on at the end of the file: the next save does. */
    overwriteNext = false;
    /** Whether the file can be changed here, as its last layout said (for the line over the grid, told again without one). */
    editable = false;
    /** The books beside the file that read it, by their names, as the line over its grid was last told them. */
    books: string[] = [];
    /** Says that a large file is no longer being read: its grids were told of all of it, or it could not be read, or it was closed. */
    settled: () => void = () => undefined;
    /** Done when a large file, whose start is shown meanwhile, is no longer being read. */
    readonly whole = new Promise<void>(done => { this.settled = done; });

    constructor(readonly uri: vscode.Uri, private readonly closed: () => void) { }

    get key(): string { return this.uri.toString(); }

    watch: vscode.Disposable | undefined;

    dispose(): void { this.watch?.dispose(); this.settled(); this.closed(); }
}

/**
 * The grid as the editor of a CSV file: what opens when a CSV file is opened. Cells are typed
 * here, blocks pasted and cut; the file is read where it lies and only what was changed is held
 * (by the server), so a file of gigabytes opens and edits as a small one does. Undo, redo, save,
 * save as, revert and the mark of unsaved changes are VS Code's own: it asks for each here.
 */
export class SheetEditor implements vscode.CustomEditorProvider<SheetDocument> {
    static readonly viewType = 'soro.sheet';

    private readonly changed = new vscode.EventEmitter<vscode.CustomDocumentEditEvent<SheetDocument>>();
    readonly onDidChangeCustomDocument = this.changed.event;
    private readonly documents = new Map<string, SheetDocument>();

    constructor(
        private readonly context: vscode.ExtensionContext,
        private readonly client: () => LanguageClient,
        private readonly clipboard: () => Clipboard) { }

    /** What the page of a file's grid asks of the extension (for the tests, which drive it as the page would). */
    handlersOf(uri: string): GridHandlers | undefined {
        return this.documents.get(uri)?.handlers;
    }

    /**
     * The books beside the files of a folder changed otherwise than on the disk: one not saved yet was opened or closed.
     * The lines over the grids of the folder's files are told again (the disk is watched: see openCustomDocument).
     */
    booksChanged(dir: string): void {
        for (const document of this.documents.values())
            if (document.uri.scheme === 'file' && path.dirname(document.uri.fsPath).toLowerCase() === dir.toLowerCase())
                for (const panel of document.panels) panel.post({ type: 'where', where: this.where(document, null) });
    }

    /** The books the line over a file's grid was last told read it (for the tests). */
    booksTold(uri: string): string[] | undefined {
        return this.documents.get(uri)?.books;
    }

    /** The grid that has the keys, if it is one of these. */
    /** The grids that are open of a file. */
    panelsOf(uri: string): GridPanel[] {
        for (const document of this.documents.values()) if (document.key === uri) return [...document.panels];
        return [];
    }

    activeDocument(): { uri: string; panel: GridPanel } | undefined {
        for (const document of this.documents.values())
            for (const panel of document.panels) if (panel.active) return { uri: document.key, panel };
        return undefined;
    }

    private ask<T>(method: string, document: SheetDocument, more: Record<string, unknown> = {}): Promise<T> {
        return this.client().sendRequest<T>(`soro/store/${method}`, { uri: document.key, ...more });
    }

    async openCustomDocument(uri: vscode.Uri, context: vscode.CustomDocumentOpenContext): Promise<SheetDocument> {
        const document = new SheetDocument(uri, () => {
            this.documents.delete(uri.toString());
            void this.client().sendRequest('soro/store/close', { uri: uri.toString() });
        });
        const backup = context.backupId ? vscode.Uri.parse(context.backupId).fsPath : undefined;
        const opened = await this.ask<{ error?: string }>('open', document, { backup });
        if (opened.error) throw new Error(opened.error);
        this.documents.set(document.key, document);

        // Written by something else while it is open here and not changed here: the grid shows the file as it now is.
        const watcher = vscode.workspace.createFileSystemWatcher(new vscode.RelativePattern(vscode.Uri.file(path.dirname(uri.fsPath)), path.basename(uri.fsPath)));
        let timer: NodeJS.Timeout | undefined;
        const written = (): void => {
            if (timer) clearTimeout(timer);
            timer = setTimeout(async () => {
                const answer = await this.ask<(Answer & { stale?: undefined }) | { ok: false; stale: true; grew: boolean; typed?: string | null } | null>('reload', document);
                if (answer?.stale && !answer.grew) {
                    // Written over otherwise: what was not changed here is no longer where it was in the file, and what was
                    // changed here cannot be saved, over it or under another name. What is left of it: the rows written
                    // here, to copy, revert, and paste again (DESIGN.md §11.211).
                    const message = t('{0} was changed on the disk by another program. What you changed here cannot be saved, over it or under another name: copy the rows you changed, revert the file to read it as it now is, and paste them again.', path.basename(uri.fsPath));
                    for (const panel of document.panels) panel.post({ type: 'say', bad: true, message });
                    const copy = t('Copy Changed Rows'), revert = t('Revert');
                    const typed = answer.typed;
                    const picked = await vscode.window.showWarningMessage(message, ...(typed ? [copy, revert] : [revert]));
                    if (picked === copy && typed) {
                        await vscode.env.clipboard.writeText(typed);
                        const rows = typed.split('\n').length - 1;
                        const next = await vscode.window.showInformationMessage(t('{0} rows changed here were copied. Revert the file now?', rows), revert);
                        if (next !== revert) return;
                    }
                    else if (picked !== revert) return;
                    await vscode.commands.executeCommand('vscode.openWith', uri, SheetEditor.viewType);
                    await vscode.commands.executeCommand('workbench.action.files.revert');
                }
                else if (answer?.stale) {
                    // Changed here too: a save would write pieces of the two files, and is refused; the reader decides. As
                    // VS Code asks of a text: read the file as it now is (what was changed here is lost), or save under
                    // another name; and, of a file only written on at its end (a log), write over it (what was written on
                    // is lost). Each through VS Code's own command, so that it knows whether the file is changed.
                    const message = t('{0} was changed on the disk by another program. What you changed here cannot be saved over it: save it under another name, or revert the file to read it as it now is.', path.basename(uri.fsPath));
                    for (const panel of document.panels) panel.post({ type: 'say', bad: true, message });
                    const revert = t('Revert'), saveAs = t('Save As…'), over = t('Overwrite');
                    const picked = await vscode.window.showWarningMessage(message, ...[revert, saveAs, ...(answer.grew ? [over] : [])]);
                    if (!picked) return;
                    await vscode.commands.executeCommand('vscode.openWith', uri, SheetEditor.viewType);
                    if (picked === revert) await vscode.commands.executeCommand('workbench.action.files.revert');
                    else if (picked === saveAs) await vscode.commands.executeCommand('workbench.action.files.saveAs');
                    else { document.overwriteNext = true; await vscode.commands.executeCommand('workbench.action.files.save'); }
                }
                else if (answer?.ok) this.tell(document, answer);
            }, 400);
        };
        // The books beside it: one made, deleted, renamed, or written (its `from` may name the file now, or no longer).
        // The line over the grid names the books that read the file, each a link: it is told again, a moment after the
        // last of them changed. (It named a book that was deleted, and one renamed by its old name, until the grid was
        // opened again.)
        const books = vscode.workspace.createFileSystemWatcher(new vscode.RelativePattern(vscode.Uri.file(path.dirname(uri.fsPath)), '*.soro'));
        let again: NodeJS.Timeout | undefined;
        const besides = (): void => {
            if (again) clearTimeout(again);
            again = setTimeout(() => { for (const panel of document.panels) panel.post({ type: 'where', where: this.where(document, null) }); }, 300);
        };
        document.watch = vscode.Disposable.from(watcher, watcher.onDidChange(written), watcher.onDidCreate(written), { dispose: () => { if (timer) clearTimeout(timer); } },
            books, books.onDidCreate(besides), books.onDidDelete(besides), books.onDidChange(besides), { dispose: () => { if (again) clearTimeout(again); } });
        return document;
    }

    /**
     * What a table of a book changes in the file it reads, from the book's preview: made in the file's own grid, which
     * is what holds the file here (the change shows there, the file is marked as changed, Undo and Save are its own).
     * A file that is not open is opened for it, in front of the pane it is given (where it is seen: what is changed
     * stays in it, unsaved, until it is saved there), without taking the keys.
     */
    async table(uri: vscode.Uri, ops: unknown[], column: Pane | undefined): Promise<Said | undefined> {
        const key = uri.toString();
        let document = this.documents.get(key);
        if (!document) {
            await openInPane(column ?? vscode.ViewColumn.Active, pane => vscode.commands.executeCommand('vscode.openWith', uri, SheetEditor.viewType, { viewColumn: pane, preserveFocus: true, preview: false }));
            for (let i = 0; i < 60 && !(document = this.documents.get(key)); i++) await new Promise(r => setTimeout(r, 100));
            if (!document) return { message: t('{0} could not be opened to change it.', path.basename(uri.fsPath)), bad: true };
        }
        const file = document;
        const answer = await this.ask<Answer | null>('table', file, { ops });
        if (!answer) return undefined;
        if (!answer.ok) return { message: answer.message, bad: true };
        this.tell(file, answer);
        this.changed.fire({
            document: file, label: t('Type'),
            undo: async () => this.tell(file, await this.ask<Answer>('undo', file)),
            redo: async () => this.tell(file, await this.ask<Answer>('redo', file)),
        });
        return answer.message ? { message: answer.message, bad: false } : undefined;
    }

    // The book a file's bookmarks are written into, when several that are open read it: chosen once for a file, in this window.
    private readonly bookOf = new Map<string, string>();

    /**
     * A row of the file bookmarked from its grid, or its bookmark taken away. A bookmark is a line of a book
     * (`mark at FILE:LINE` at its margin): of the one book that is open and reads the file, or of the one chosen
     * among several (asked once for the file).
     */
    private async markRow(document: SheetDocument, line: number): Promise<Said | undefined> {
        type Marked = { ok: boolean; message: string; files?: { uri: string; edits: { startLine: number; startCharacter: number; endLine: number; endCharacter: number; text: string }[] }[]; choose?: { uri: string; name: string }[] };
        let answer = await this.client().sendRequest<Marked | null>('soro/store/mark', { uri: document.key, line, book: this.bookOf.get(document.key) });
        if (answer?.choose) {
            const picked = await vscode.window.showQuickPick(answer.choose.map(one => ({ label: one.name, description: vscode.Uri.parse(one.uri).fsPath, uri: one.uri })),
                { placeHolder: t('The book the bookmarks of {0} are written into', path.basename(document.uri.fsPath)) });
            if (!picked) return undefined;
            this.bookOf.set(document.key, picked.uri);
            answer = await this.client().sendRequest<Marked | null>('soro/store/mark', { uri: document.key, line, book: picked.uri });
        }
        if (!answer) return undefined;
        if (!answer.ok) return { message: answer.message, bad: true };
        const edit = new vscode.WorkspaceEdit();
        for (const file of answer.files ?? [])
            for (const e of file.edits) edit.replace(vscode.Uri.parse(file.uri), new vscode.Range(e.startLine, e.startCharacter, e.endLine, e.endCharacter), e.text);
        if (edit.size > 0 && !await vscode.workspace.applyEdit(edit)) return { message: t('The book could not be changed.'), bad: true };
        return undefined;
    }

    /** The rows a book bookmarks in a file were found anew: its grids ask for their rows again, to mark them. */
    marks(uris: string[]): void {
        for (const uri of uris) {
            const key = vscode.Uri.parse(uri).toString();
            for (const document of this.documents.values())
                if (document.key === key) for (const panel of document.panels) panel.post({ type: 'marks' });
        }
    }

    /** A large file is still being read: how far it has come is said in its grids. */
    reading(m: { uri: string; read: number; length: number; rows: number }): void {
        const document = this.documents.get(m.uri);
        if (!document) return;
        const percent = Math.min(Math.floor(m.read * 100 / Math.max(m.length, 1)), 99);
        for (const panel of document.panels)
            panel.post({ type: 'say', bad: false, message: t('Reading the file ({0}%): its first {1} rows are shown, the rest follow.', percent, m.rows.toLocaleString()) });
    }

    /** A large file has been read to its end: its grids, which showed its start, show all of it (where they are, as they are). */
    async read(m: { uri: string; ok: boolean; message: string }): Promise<void> {
        const document = this.documents.get(m.uri);
        if (!document) return;
        if (!m.ok) {
            for (const panel of document.panels) panel.post({ type: 'say', bad: true, message: m.message });
            document.settled();
            return;
        }
        const layout = await this.ask<{ rows: number; total: number; columns: number; header: string[] } | null>('layout', document);
        if (!layout) { document.settled(); return; }
        this.tell(document, { ok: true, message: '', rows: layout.rows, total: layout.total, columns: layout.columns, header: layout.header, changed: false });
        for (const panel of document.panels) panel.post({ type: 'say', bad: false, message: t('All of the file is read: {0} rows.', layout.total.toLocaleString()) });
        document.settled();
    }

    // The page is told that the file changed: its size and header now, and to ask again for the rows in view.
    private tell(document: SheetDocument, answer: Answer, reset = false): void {
        // Columns came or went (or come back with an undo): their widths, and the filters by their places, are
        // of the columns before. The page starts over from a layout of the file as it now is.
        if (document.columns !== undefined && document.columns !== answer.columns) {
            document.columns = answer.columns;
            void this.ask<object | null>('layout', document).then(layout => {
                if (layout) for (const panel of document.panels) panel.post({ type: 'layout', layout, words: words(), where: this.where(document, layout) });
            });
            return;
        }
        document.columns = answer.columns;
        for (const panel of document.panels)
            panel.post({ type: 'changed', rows: answer.rows, total: answer.total, columns: answer.columns, header: answer.header, reset });
    }

    // What the line over the grid says of the file: the books beside it that read it, and whether it is only read.
    private where(document: SheetDocument, layout: object | null): { books: string[]; readOnly: boolean } {
        let books: string[] = [];
        try { if (document.uri.scheme === 'file') books = booksOf(document.uri).map(b => path.basename(b)); } catch { /* a folder that cannot be read: no books */ }
        // (`layout` null: told again for the books alone, the file as it was last laid out.)
        if (layout) document.editable = !!(layout as { editable?: boolean }).editable;
        document.books = books;
        return { books, readOnly: !document.editable };
    }

    resolveCustomEditor(document: SheetDocument, webviewPanel: vscode.WebviewPanel): void {
        const tell = (answer: Answer): void => this.tell(document, answer);
        // A change that was made: VS Code is given the way back and the way forward again, and marks the file as changed.
        const done = (answer: Answer | null, label: string): Said | undefined => {
            if (!answer) return undefined;
            if (!answer.ok) return { message: answer.message, bad: true };
            tell(answer);
            this.changed.fire({
                document, label,
                undo: async () => tell(await this.ask<Answer>('undo', document)),
                redo: async () => tell(await this.ask<Answer>('redo', document)),
            });
            return answer.message ? { message: answer.message, bad: false } : undefined;
        };

        let panel: GridPanel | undefined;
        const handlers: GridHandlers = {
            key: () => document.uri.toString(),
            ready: async () => {
                const layout = await this.ask<{ columns: number; rows: number; reading?: boolean; notice?: string | null } | null>('layout', document);
                if (layout) {
                    document.columns = layout.columns;
                    panel?.post({ type: 'layout', layout, words: words(), where: this.where(document, layout) });
                    // A large file: its start is shown at once, and the rest is still being read.
                    if (layout.reading) panel?.post({ type: 'say', bad: false, message: t('Reading the file: its first {0} rows are shown, the rest follow.', layout.rows.toLocaleString()) });
                    // Said once, in a notice that stays: unsaved changes that could not be put back are not to be missed.
                    if (layout.notice && !document.noticed) {
                        document.noticed = true;
                        void vscode.window.showWarningMessage(`${path.basename(document.uri.fsPath)}: ${layout.notice}`);
                    }
                }
            },
            rows: (from, count) => this.ask('rows', document, { from, count }),
            edge: async (row, column, step) => {
                const ask = (): Promise<{ row: number; reading?: boolean } | null> => this.ask('edge', document, { row, column, step });
                const answer = await ask();
                if (!answer?.reading) return answer;
                // Down to the end of the start of a large file, which is all there is yet: gone on from when all of it is
                // read and the grids have its rows. (The page takes the answer if its cell is still where it was asked from.)
                await document.whole;
                return ask();
            },
            copy: async (block, cut) => {
                const answer = await this.ask<{ text: string | null; error: string | null } | null>('copy', document, { ...block });
                if (!answer) return undefined;
                if (answer.text === null) return { message: answer.error ?? '', bad: true };
                await this.clipboard().writeText(answer.text);
                return cut ? done(await this.ask<Answer | null>('clear', document, { ...block }), t('Cut')) : undefined;
            },
            paste: async (row, column, rows, columns) =>
                done(await this.ask<Answer | null>('paste', document, { row, column, rows, columns, text: await this.clipboard().readText() }), t('Paste')),
            clear: async block => done(await this.ask<Answer | null>('clear', document, { ...block }), t('Clear')),
            set: async (row, column, value) => done(await this.ask<Answer | null>('set', document, { row, column, value }), t('Type')),
            mark: async (_row, _table, line) => line === undefined ? undefined : this.markRow(document, line),
            filter: async (filters, _table, row) => {
                const answer = await this.ask<Answer | null>('filter', document, { filters, row });
                if (!answer) return undefined;
                if (!answer.ok) {
                    // A condition that cannot be read: the rows stay as they were filtered, and the page puts its conditions back.
                    for (const one of document.panels) one.post({ type: 'filterRefused' });
                    return { message: answer.message, bad: true };
                }
                // Other rows are shown: the page starts from the top of them, and marks the columns that are filtered now.
                this.tell(document, answer, true);
                for (const one of document.panels) one.post({ type: 'filtered', columns: filters.map(f => f.column) });
                // (But the row selected in the grid that asked is gone to, when it is among them.)
                if (typeof answer.at === 'number') panel?.post({ type: 'lookedAt', row: answer.at });
                return filters.length === 0 ? undefined
                    : { message: t('{0} of {1} rows are shown.', answer.rows.toLocaleString(), answer.total.toLocaleString()), bad: false };
            },
            sort: async (column, descending) => {
                const answer = await this.ask<Answer | null>('sort', document, { column, descending });
                // (Refused while a large file is still being read: said, and the rows stay as they are.)
                if (answer && !answer.ok) return { message: answer.message, bad: true };
                if (answer) this.tell(document, answer, true);
                return undefined;
            },
            values: column => this.ask('values', document, { column }),
            shape: async (what, more) => done(await this.ask<Answer | null>('shape', document, { what, ...more }),
                what.startsWith('insert') ? t('Insert') : what.startsWith('delete') ? t('Delete') : t('Rename')),
            readAs: async (encoding, delimiter) => {
                const answer = await this.ask<{ ok: boolean; message: string; layout: object | null } | null>('readAs', document, { encoding, delimiter });
                if (!answer) return undefined;
                if (!answer.ok || !answer.layout) return { message: answer.message, bad: true };
                // Read anew, it may have other columns: every grid of the file starts over.
                document.columns = (answer.layout as { columns: number }).columns;
                for (const one of document.panels) one.post({ type: 'layout', layout: answer.layout, words: words(), where: this.where(document, answer.layout) });
                return undefined;
            },
            find: async (text, row, column, backward, regex) => {
                const at = await this.ask<{ found: boolean; row: number; column: number; error: string | null } | null>('find', document, { text, row, column, backward, regex });
                if (!at) return undefined;
                if (at.error) return { message: at.error, bad: true };
                if (!at.found) return { message: t('"{0}" is in no cell.', text), bad: true };
                panel?.post({ type: 'goto', row: at.row, column: at.column });
                return undefined;
            },
            replace: async (text, put, row, column, regex, all) => {
                const answer = await this.ask<{ changed: Answer; cells: number; row: number; column: number } | null>(
                    'replace', document, { text, with: put, row, column, regex, all });
                if (!answer) return undefined;
                if (!answer.changed.ok) return { message: answer.changed.message, bad: true };
                // Nothing replaced is no step to take back.
                if (answer.cells > 0) done(answer.changed, t('Replace'));
                if (all) return { message: t('{0} cells changed.', answer.cells.toLocaleString()), bad: false };
                // The last one replaced is not a failure: it is said that there is no other. Nothing found at all is.
                if (answer.row < 0)
                    return answer.cells > 0 ? { message: t('Replaced. No other cell holds "{0}".', text), bad: false } : { message: t('"{0}" is in no cell.', text), bad: true };
                panel?.post({ type: 'goto', row: answer.row, column: answer.column });
                return undefined;
            },
            jump: async () => undefined,
            explain: async () => '',
            reveal: async () => undefined,
            tab: () => undefined,
            closed: () => { if (panel) document.panels.delete(panel); },
        };
        panel = new GridPanel(this.context, webviewPanel, handlers);
        document.panels.add(panel);
        document.handlers = handlers;
    }

    private readonly saving = new Map<string, (m: { done: number; total: number }) => void>();

    /** A file is being saved: how far the writing has come (told by the server for a save that takes a while). */
    savingProgress(m: { uri: string; done: number; total: number }): void {
        this.saving.get(m.uri)?.(m);
    }

    async saveCustomDocument(document: SheetDocument): Promise<void> {
        // A large file takes a while to write, minutes on a slow disk: once it has taken more than a moment, a notice
        // says that it is being saved and how far it has come, so that it is not taken for stuck.
        // (Once, when the reader said to write over what another program wrote on at the end of the file.)
        const save = this.ask<Answer>('save', document, document.overwriteNext ? { overwrite: true } : undefined);
        document.overwriteNext = false;
        let last: { done: number; total: number } | undefined;
        let tell: ((m: { done: number; total: number }) => void) | undefined;
        this.saving.set(document.key, m => { last = m; tell?.(m); });
        const notice = setTimeout(() => {
            void vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: t('Saving {0}', path.basename(document.uri.fsPath)) }, progress => {
                let shown = 0;
                tell = m => {
                    const percent = Math.min(Math.floor(m.done * 100 / Math.max(m.total, 1)), 99);
                    progress.report({ increment: percent - shown, message: `${percent}%` });
                    shown = percent;
                };
                if (last) tell(last);
                return save.then(() => undefined, () => undefined);
            });
        }, 1500);
        try {
            const answer = await save;
            if (!answer.ok) throw new Error(answer.message);
            // (Saved after a change of much of the file: what came before the last changes cannot be taken back any more.)
            if (answer.message) {
                const message = t('Saved. Changes before the last ones cannot be taken back any more: what they would put back is more of the file than is kept.');
                for (const panel of document.panels) panel.post({ type: 'say', bad: false, message });
            }
        } finally {
            clearTimeout(notice);
            this.saving.delete(document.key);
        }
    }

    /** VS Code then opens the new file in place of this one: this one stays what it is. */
    async saveCustomDocumentAs(document: SheetDocument, destination: vscode.Uri): Promise<void> {
        const answer = await this.ask<Answer>('save', document, { path: destination.fsPath, copy: true });
        if (!answer.ok) throw new Error(answer.message);
    }

    async revertCustomDocument(document: SheetDocument): Promise<void> {
        const answer = await this.ask<Answer>('revert', document);
        if (!answer.ok) throw new Error(answer.message);
        this.tell(document, answer);
    }

    /** What is not saved is written where VS Code says, so it is there again after the window was closed. */
    async backupCustomDocument(document: SheetDocument, context: vscode.CustomDocumentBackupContext): Promise<vscode.CustomDocumentBackup> {
        await vscode.workspace.fs.createDirectory(vscode.Uri.joinPath(context.destination, '..'));
        const answer = await this.ask<Answer>('save', document, { path: context.destination.fsPath, copy: true, backup: true });
        if (!answer.ok) throw new Error(answer.message);
        return {
            id: context.destination.toString(),
            delete: () => { void vscode.workspace.fs.delete(context.destination).then(undefined, () => undefined); },
        };
    }

    /** Brings the row on a line of the file (from 1) into the grid that has the keys. Answers with the row, -1 for none. */
    async goToLine(line: number): Promise<number | undefined> {
        const active = this.activeDocument();
        if (!active) return undefined;
        const at = await this.client().sendRequest<{ row: number; header: boolean } | null>('soro/store/rowAt', { uri: active.uri, line: line - 1 });
        // The header's line (line 1) is the top of the grid: the names stay in view there, over the first row.
        if (at?.header) {
            active.panel.post({ type: 'goto', row: 0, column: 0 });
            return 0;
        }
        if (!at || at.row < 0) {
            active.panel.post({ type: 'say', bad: true, message: t('Line {0} has no row.', line) });
            return -1;
        }
        active.panel.post({ type: 'goto', row: at.row, column: 0 });
        return at.row;
    }
}
