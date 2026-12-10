import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import { LanguageClient } from 'vscode-languageclient/node';
import { isJapanese, t } from './l10n';
import { Said } from './grid';
import { openInPane, paneBesides, previewKeepsOff, textPane } from './panes';

/**
 * "Add a Pivot": a book (.soro) made beside a CSV file, with one pivot chosen from what the file's columns
 * hold, opened with its preview. The book is a new file each time: one that is there is never written over.
 */
export async function addPivot(client: LanguageClient, csv: vscode.Uri, column?: vscode.ViewColumn, by?: string): Promise<Said | undefined> {
    if (csv.scheme !== 'file') return { message: t('A pivot is made for a file on the disk.'), bad: true };
    const advice = await client.sendRequest<{ book: string | null; message: string } | null>('soro/advisePivot', { uri: csv.toString(), japanese: isJapanese(), by });
    if (!advice) return { message: t('The file could not be read.'), bad: true };
    if (!advice.book) return { message: advice.message, bad: true };

    const dir = path.dirname(csv.fsPath), base = path.basename(csv.fsPath, path.extname(csv.fsPath));
    let target = path.join(dir, base + '.soro');
    for (let n = 1; fs.existsSync(target); n++) target = path.join(dir, `${base}-pivot${n > 1 ? n : ''}.soro`);
    fs.writeFileSync(target, advice.book, 'utf8');

    await showBook(await vscode.workspace.openTextDocument(target), column);
    return { message: advice.message, bad: false };
}

// The book, its preview and the CSV file each in a pane of their own: the file stays where it is, the book's text is
// where it is open already (when that is not the file's pane), else in another pane, and the preview in a third.
async function showBook(document: vscode.TextDocument, column: vscode.ViewColumn | undefined): Promise<void> {
    const csv = column ?? vscode.window.tabGroups.activeTabGroup.viewColumn;
    const open = textPane(document.uri.toString());
    previewKeepsOff.set(document.uri.toString(), [csv]);
    await openInPane(open !== undefined && open !== csv ? open : paneBesides([csv]), pane => vscode.window.showTextDocument(document, { viewColumn: pane, preview: false }));
    await vscode.commands.executeCommand('soro.openPreview', document.uri, [csv]);
}

/** The books (.soro) beside a CSV file that read it: a `table NAME from FILE` line that names the file (`*` stands for any letters). */
export function booksOf(csv: vscode.Uri): string[] {
    const dir = path.dirname(csv.fsPath), name = path.basename(csv.fsPath).toLowerCase();
    const found: string[] = [];
    for (const file of fs.readdirSync(dir).filter(f => f.toLowerCase().endsWith('.soro')).sort()) {
        let text: string;
        try { text = fs.readFileSync(path.join(dir, file), 'utf8'); } catch { continue; }
        for (const line of text.split(/\r?\n/)) {
            const from = /^table\s+\S+\s+from\s+(\S.*?\.(?:csv|tsv|tab|jsonl|ndjson|json|log|txt|dat|prn))\s*(?:\/\/.*)?$/i.exec(line);
            if (!from) continue;
            // Only a file of this folder is looked for: a path that leads elsewhere names another file.
            // (Several files with commas between: any of them.)
            const reads = (one: string): boolean => {
                const said = one.trim().replace(/^\.[\\/]/, '').toLowerCase();
                return new RegExp('^' + said.split('*').map(part => part.replace(/[.+?^${}()|[\]\\]/g, '\\$&')).join('.*') + '$').test(name);
            };
            if (reads(from[1]) || from[1].split(',').some(reads)) { found.push(path.join(dir, file)); break; }
        }
    }
    return found;
}

/**
 * From a CSV file's grid to its book: the book beside it that reads it is opened, with its preview, each in a pane of
 * its own beside the file's. With several, one is chosen; with none, one is made (a pivot chosen from the file's columns).
 */
export async function openBookOf(client: LanguageClient, csv: vscode.Uri, column?: vscode.ViewColumn): Promise<Said | undefined> {
    if (csv.scheme !== 'file') return { message: t('A pivot is made for a file on the disk.'), bad: true };
    const books = booksOf(csv);
    if (books.length === 0) return addPivot(client, csv, column);
    let book = books[0];
    if (books.length > 1) {
        const another = t('Make another book, with a pivot chosen from the columns');
        const picked = await vscode.window.showQuickPick([...books.map(b => path.basename(b)), another], { placeHolder: t('Which book of {0}?', path.basename(csv.fsPath)) });
        if (!picked) return undefined;
        if (picked === another) return addPivot(client, csv, column);
        book = books[books.map(b => path.basename(b)).indexOf(picked)];
    }
    await showBook(await vscode.workspace.openTextDocument(book), column);
    return undefined;
}
