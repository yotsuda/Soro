import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import type { LanguageClient } from 'vscode-languageclient/node';
import { t } from './l10n';
import type { GridPanel } from './grid';
import type { SheetEditor } from './sheetEditor';

// ---- to Excel, and to the other files a book or a grid is written out as ----
//
// What the extension holds that these need, handed over by extension.ts when it starts (exportsHost): the client of
// the language server, the grid of CSV files, the previews and the books they were last sent.

export interface ExportsHost {
    client(): LanguageClient;
    sheetEditor(): SheetEditor | undefined;
    /** The previews open, each of a book (and the table it shows). */
    previews(): Iterable<{ uri: string; table?: string; panel: GridPanel }>;
    /** The book a preview was last sent, as the server sent it. */
    book(uri: string): unknown;
}

let host: ExportsHost;

/** Hands over what the exports need: once, when the extension starts. */
export function exportsHost(given: ExportsHost): void { host = given; }

// ---- to Excel ----

/**
 * Writes the book of the active editor as an Excel workbook beside it: formulas, not results.
 * Answers with the path (for the tests), and tells the reader, with what had to be written as values.
 */
/**
 * Writes an Excel workbook beside what is in front: a book with its formulas, or a CSV file (the one in the grid,
 * or the one handed over) as one sheet. Says where it is, with a button to open it and one to show it in its folder.
 */
/**
 * Asks the server to write an export; when a file is there that Soro did not write as it is (made by hand, or changed
 * since in Excel), asks the reader whether to write over it, and asks the server again if so. Undefined: not written.
 */
async function exporting<T extends { exists?: string }>(ask: (overwrite: boolean) => Thenable<T>): Promise<T | undefined> {
    const answer = await ask(false);
    if (!answer.exists) return answer;
    const over = t('Overwrite');
    const picked = await vscode.window.showWarningMessage(
        t('{0} is there already, and is not as Soro wrote it (made otherwise, or changed since). Overwrite it?', path.basename(answer.exists)),
        { modal: true }, over);
    return picked === over ? ask(true) : undefined;
}

export async function exportXlsx(given?: unknown): Promise<string | undefined> {
    const editor = vscode.window.activeTextEditor;
    const csv = given instanceof vscode.Uri && /\.(csv|tsv|tab)$/i.test(given.path) ? given.toString()
        : editor?.document.languageId === 'soro' ? undefined : host.sheetEditor()?.activeDocument()?.uri;
    const shown = bookInFront();
    if (!csv && !shown) return undefined;
    const answer = await exporting(overwrite => host.client().sendRequest<{ path?: string; formulas?: number; notes?: string[]; error?: string; exists?: string }>(
        csv ? 'soro/exportCsv' : 'soro/export', { uri: csv ?? shown!.uri, overwrite }));
    if (!answer) return undefined;
    if (!answer.path) {
        void vscode.window.showErrorMessage(t('Soro: the workbook was not written. {0}', answer.error ?? ''));
        return undefined;
    }
    const open = t('Open');
    // As VS Code itself calls it on each system.
    const reveal = t(process.platform === 'win32' ? 'Reveal in File Explorer' : process.platform === 'darwin' ? 'Reveal in Finder' : 'Open Containing Folder');
    // (What was written otherwise than in the book: in the notice when it is short, else how many there are, and a button
    // that shows them. All of them in the notice hid what it is for, and its buttons. DESIGN.md §11.378.)
    const notes = answer.notes ?? [];
    const short = notes.join(' ').length <= 160;
    const details = t('Details');
    const said = (csv ? t('Soro: wrote {0}.', path.basename(answer.path)) : t('Soro: wrote {0} ({1} formulas).', path.basename(answer.path), answer.formulas ?? 0))
        + (notes.length === 0 ? '' : ' ' + (short ? notes.join(' ') : t('Notes on what Excel shows otherwise: {0}.', notes.length)));
    void vscode.window.showInformationMessage(said, open, reveal, ...(short ? [] : [details])).then(picked => {
        if (picked === open) void vscode.env.openExternal(vscode.Uri.file(answer.path!));
        else if (picked === reveal) void vscode.commands.executeCommand('revealFileInOS', vscode.Uri.file(answer.path!));
        else if (picked === details) showNotes(answer.path!, notes);
    });
    return answer.path;
}

let notesChannel: vscode.OutputChannel | undefined;

/** The notes of an export, a line to each, in the Output panel: to be read and copied. */
function showNotes(written: string, notes: string[]): void {
    notesChannel ??= vscode.window.createOutputChannel('Soro Export');
    notesChannel.clear();
    notesChannel.appendLine(written);
    for (const note of notes) notesChannel.appendLine('- ' + note);
    notesChannel.show(true);
}

/** The book in front: the one whose preview is the active tab (with the table shown there), else the one whose text is. */
function bookInFront(): { uri: string; table?: string; panel?: GridPanel } | undefined {
    const preview = [...host.previews()].find(p => p.panel.active);
    if (preview) return { uri: preview.uri, table: preview.table, panel: preview.panel };
    const editor = vscode.window.activeTextEditor;
    return editor?.document.languageId === 'soro' ? { uri: editor.document.uri.toString() } : undefined;
}

/** Writes the chart a preview shows as a picture beside the book (`BOOK.CHART.png`), and answers with its path. */
async function writePicture(panel: GridPanel, uri: string, chart: string, as: 'png' | 'svg'): Promise<string | undefined> {
    const data = await panel.picture(as);
    if (!data) { void vscode.window.showErrorMessage(t('Soro: the picture was not made: the chart is not shown, or the preview did not answer.')); return undefined; }
    const book = vscode.Uri.parse(uri).fsPath;
    // (What cannot be in a file's name is left out of the chart's.)
    const target = book.replace(/\.[^.\\/]+$/, '') + '.' + chart.replace(/[\\/:*?"<>|\s]+/g, '-') + '.' + as;
    // (Written by the server, as the other exports are: beside itself, then in its place; asked before a file not Soro's.)
    const answer = await exporting(overwrite => host.client().sendRequest<{ path?: string; error?: string; exists?: string }>('soro/writePicture', { path: target, data, overwrite }));
    if (!answer) return undefined;
    if (!answer.path) { void vscode.window.showErrorMessage(t('Soro: the file was not written. {0}', answer.error ?? '')); return undefined; }
    return answer.path;
}

/**
 * The Export button. Of a book's preview: the tab it shows (a chart as a picture, a page as Markdown, a table or a view
 * as a CSV file of values), or the whole book, every tab of it, as an Excel workbook (DESIGN.md §11.116). The button is
 * not on the book's text; the command, from there, has a tab chosen. Of a grid of rows of JSON: an Excel workbook, or
 * a CSV file of the rows. Of a CSV file's grid: an Excel workbook, without asking. `as` and `table` say it without
 * asking (for the tests). Answers with the path of what was written.
 */
export async function exportAs(given?: unknown, as?: 'xlsx' | 'csv' | 'md' | 'html' | 'pdf' | 'docx' | 'png' | 'svg', table?: string): Promise<string | undefined> {
    const said = (written: string, rows?: number): string => {
        const open = t('Open');
        const reveal = t(process.platform === 'win32' ? 'Reveal in File Explorer' : process.platform === 'darwin' ? 'Reveal in Finder' : 'Open Containing Folder');
        void vscode.window.showInformationMessage(rows === undefined ? t('Soro: wrote {0}.', path.basename(written)) : t('Soro: wrote {0} ({1} rows).', path.basename(written), rows.toLocaleString()), open, reveal).then(picked => {
            if (picked === open) void vscode.commands.executeCommand('vscode.open', vscode.Uri.file(written));
            else if (picked === reveal) void vscode.commands.executeCommand('revealFileInOS', vscode.Uri.file(written));
        });
        return written;
    };
    const choose = async (csvLabel: string, csvDetail: string): Promise<'xlsx' | 'csv' | undefined> => {
        if (as === 'xlsx' || as === 'csv') return as;
        const xlsx = { label: '$(soro-export) ' + t('Excel workbook (.xlsx)'), detail: t('The whole of it, calculated in Excel as it is here.'), id: 'xlsx' as const };
        const csv = { label: '$(table) ' + csvLabel, detail: csvDetail, id: 'csv' as const };
        return (await vscode.window.showQuickPick([xlsx, csv], { placeHolder: t('Soro: export as') }))?.id;
    };

    const front = given instanceof vscode.Uri ? undefined : bookInFront();
    // (Asked for a picture with the book's text in front: the chart its preview shows.)
    const beside = front && !front.panel && (as === 'png' || as === 'svg') ? [...host.previews()].find(p => p.uri === front.uri) : undefined;
    const shown = beside ? { uri: beside.uri, table: beside.table, panel: beside.panel } : front;
    // A chart in front, in the preview: its picture first (what a chart is exported for), then the book as ever.
    const charts = (shown ? host.book(shown.uri) as { charts?: { name: string }[] } | undefined : undefined)?.charts ?? [];
    if (shown?.panel && shown.table && charts.some(c => c.name === shown.table) && as !== 'xlsx' && as !== 'csv' && as !== 'md' && as !== 'html' && as !== 'pdf' && as !== 'docx') {
        const pictures = [
            { label: '$(file-media) ' + t('PNG image of the chart {0}', shown.table), detail: t('As it is drawn here, twice as fine: to paste into a slide or a document.'), id: 'png' as const },
            { label: '$(file-media) ' + t('SVG image of the chart {0}', shown.table), detail: t('As it is drawn here, in lines and letters: sharp at any size, and to be edited.'), id: 'svg' as const },
            { label: '$(soro-export) ' + t('Excel workbook (.xlsx)'), detail: t('Every tab of the book; its tables calculated in Excel as they are here.'), id: 'xlsx' as const },
        ];
        const picked = as ?? (await vscode.window.showQuickPick(pictures, { placeHolder: t('Soro: export as') }))?.id;
        if (!picked) return undefined;
        if (picked === 'xlsx') return exportXlsx();
        const written = await writePicture(shown.panel, shown.uri, shown.table, picked);
        return written ? said(written) : undefined;
    }
    // (A picture is of a chart: asked for with none shown, nothing is written, and it is said.)
    if (as === 'png' || as === 'svg') { void vscode.window.showWarningMessage(t('Soro: a picture is of a chart: show the chart in the preview first.')); return undefined; }
    if (shown) {
        // The tab the preview shows, first: a page as Markdown, what it quotes put in; a table or a view as a CSV file.
        // Then the whole book, every tab of it, as an Excel workbook. (With the book's text in front: a tab is chosen.)
        const pages = (host.book(shown.uri) as { pages?: { name: string }[] | null } | undefined)?.pages ?? [];
        const tab = table ?? (shown.panel ? shown.table : undefined);
        const page = tab !== undefined && pages.some(p => p.name === tab);
        const ofTab = tab === undefined
            ? { label: '$(table) ' + t('One tab: a table as CSV, a page as Markdown…'), detail: t('A table or a view as its values in a CSV file; a page as Markdown, what it quotes put in.'), id: 'tab' as const }
            : page
                ? { label: '$(markdown) ' + t('Markdown of the page {0}', tab), detail: t('Its text, what it quotes put in as it is shown here; each chart it quotes as a picture beside it.'), id: 'tab' as const }
                : { label: '$(table) ' + t('CSV file of the table {0}', tab), detail: t('Its rows as values: what a calculated column came to, a log or a text of columns as plain CSV.'), id: 'tab' as const };
        // (A page also as a PDF to hand in, and as one HTML file to open in any browser. DESIGN.md §11.204.)
        const printed = page ? [
            { label: '$(file-pdf) ' + t('PDF of the page {0}', tab), detail: t('Printed as it reads, its charts drawn in it, by Edge or Chrome of this machine: to hand in.'), id: 'pdf' as const },
            { label: '$(file-text) ' + t('Word document of the page {0}', tab), detail: t('Its headings, tables and lists as Word has them, its charts pictures in it: to go on with in Word.'), id: 'docx' as const },
            { label: '$(globe) ' + t('HTML of the page {0}', tab), detail: t('One file with its charts drawn in it, to open in any browser and print.'), id: 'html' as const },
        ] : [];
        const whole = { label: '$(soro-export) ' + t('Excel workbook (.xlsx)'), detail: t('Every tab of the book; its tables calculated in Excel as they are here.'), id: 'xlsx' as const };
        const kind = as === 'xlsx' ? 'xlsx' : as === 'csv' || as === 'md' ? 'tab' : as === 'html' || as === 'pdf' || as === 'docx' ? as
            : (await vscode.window.showQuickPick([ofTab, ...printed, whole], { placeHolder: t('Soro: export as') }))?.id;
        if (!kind) return undefined;
        if (kind === 'xlsx') return exportXlsx();
        const made = kind === 'html' || kind === 'pdf' || kind === 'docx' ? kind : undefined;
        let name = tab;
        if (name === undefined) {
            const answer = await host.client().sendRequest<{ tabs?: string[] }>('soro/exportTab', { uri: shown.uri });
            name = (answer.tabs?.length ?? 0) <= 1 ? answer.tabs?.[0] : await vscode.window.showQuickPick(answer.tabs!, { placeHolder: t('Soro: which tab?') });
            if (!name) return undefined;
        }
        const guardFormulas = vscode.workspace.getConfiguration('soro').get<boolean>('export.csvGuardFormulas', false);
        const sources = vscode.workspace.getConfiguration('soro').get<boolean>('export.pageSources', false);
        const evidence = vscode.workspace.getConfiguration('soro').get<boolean>('export.pageEvidence', false);
        const answer = await exporting(overwrite => host.client().sendRequest<{ path?: string; rows?: number; error?: string; exists?: string }>('soro/exportTab', { uri: shown.uri, tab: name, overwrite, guardFormulas, sources, evidence, as: made }));
        if (!answer) return undefined;
        if (!answer.path) { void vscode.window.showErrorMessage(t('Soro: the file was not written. {0}', answer.error ?? '')); return undefined; }
        return said(answer.path, answer.rows);
    }

    // A grid of a file. Rows of JSON can be written as CSV too (a CSV file is one already).
    const sheet = host.sheetEditor()?.activeDocument();
    const file = given instanceof vscode.Uri ? given : sheet ? vscode.Uri.parse(sheet.uri) : undefined;
    if (!file) return undefined;
    if (!/\.(jsonl|ndjson|json|log)$/i.test(file.fsPath)) return exportXlsx(given);
    const kind = await choose(t('CSV file'), t('The rows as a plain CSV file, the keys as its first line.'));
    if (!kind) return undefined;
    if (kind === 'xlsx') return exportXlsx(given);
    let target = file.fsPath.replace(/\.[^.\\/]+$/, '') + '.csv';
    for (let n = 2; fs.existsSync(target); n++) target = file.fsPath.replace(/\.[^.\\/]+$/, '') + `-${n}.csv`;
    const answer = await host.client().sendRequest<{ ok: boolean; message: string } | null>('soro/store/save', { uri: file.toString(), path: target, copy: true });
    if (!answer?.ok) { void vscode.window.showErrorMessage(t('Soro: the file was not written. {0}', answer?.message ?? '')); return undefined; }
    return said(target);
}
