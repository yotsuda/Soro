import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import { LanguageClient } from 'vscode-languageclient/node';
import { t } from './l10n';
import { Said } from './grid';
import { freeName, isUnsavedBook, openNew } from './newFile';

/**
 * "Add a Pivot": a book (.soro) made for a CSV file, to be saved beside it, with one pivot chosen from what the
 * file's columns hold, opened with its preview. The book is a new one each time, not saved until it is asked for: one
 * that is there is never written over.
 */
export async function addPivot(client: LanguageClient, csv: vscode.Uri, by?: string): Promise<Said | undefined> {
    if (csv.scheme !== 'file') return { message: t('A pivot is made for a file on the disk.'), bad: true };
    const advice = await client.sendRequest<{ book: string | null; message: string } | null>('soro/advisePivot', { uri: csv.toString(), by });
    if (!advice) return { message: t('The file could not be read.'), bad: true };
    if (!advice.book) return { message: advice.message, bad: true };

    const dir = path.dirname(csv.fsPath), base = path.basename(csv.fsPath, path.extname(csv.fsPath));
    // (Not written: opened unsaved, to be saved to the first name that is free, `base.soro`, then `base-pivot.soro`,
    // `base-pivot2.soro`, …. See newFile.ts.)
    const target = freeName(n => path.join(dir, n === 1 ? `${base}.soro` : `${base}-pivot${n > 2 ? n - 1 : ''}.soro`));

    await showBook(await openNew(target, advice.book), csv);
    return { message: advice.message, bad: false };
}

// The book on the left, its preview at the top right, and the CSV file it was come to from below it (DESIGN.md §11.76).
async function showBook(document: vscode.TextDocument, csv: vscode.Uri): Promise<void> {
    await vscode.commands.executeCommand('soro.placeBook', document.uri, csv);
}

/** The books (.soro) beside a CSV file that read it: a `table NAME from FILE` line that names the file (`*` stands for any letters). */
export function booksOf(csv: vscode.Uri): string[] {
    const dir = path.dirname(csv.fsPath), name = path.basename(csv.fsPath).toLowerCase();
    const found: string[] = [];
    // (And the books made for it that are not saved yet: open, to be saved in this folder. As their editors have them.)
    const open = new Map(vscode.workspace.textDocuments.filter(d => isUnsavedBook(d) && path.dirname(d.uri.fsPath).toLowerCase() === dir.toLowerCase()).map(d => [path.basename(d.uri.fsPath), d.getText()] as const));
    const onDisk = fs.readdirSync(dir).filter(f => f.toLowerCase().endsWith('.soro'));
    for (const file of [...new Set([...onDisk, ...open.keys()])].sort()) {
        let text: string;
        try { text = open.get(file) ?? fs.readFileSync(path.join(dir, file), 'utf8'); } catch { continue; }
        for (const line of text.split(/\r?\n/)) {
            const from = /^table\s+\S+\s+from\s+(.*)$/.exec(line);
            if (!from) continue;
            // Only a file of this folder is looked for: a path that leads elsewhere names another file.
            // (A file is what stands in quotes, first or after a comma: any of them.)
            const reads = (one: string): boolean => {
                const said = one.trim().replace(/^\.[\\/]/, '').toLowerCase();
                return new RegExp('^' + said.split('*').map(part => part.replace(/[.+?^${}()|[\]\\]/g, '\\$&')).join('.*') + '$').test(name);
            };
            if ([...from[1].replace(/\s+except\s.*$/, '').matchAll(/(?:^|,\s*)"([^"]+)"/g)].some(quote => reads(quote[1]))) { found.push(path.join(dir, file)); break; }
        }
    }
    return found;
}

/**
 * From a CSV file's grid to its book: the book beside it that reads it is opened, with its preview, each in a pane of
 * its own beside the file's. With several, one is chosen; with none, one is made (a pivot chosen from the file's columns).
 */
// (`which`: a book named, of those that read it, opened without asking; or a new one made: DESIGN.md §11.83.)
export async function openBookOf(client: LanguageClient, csv: vscode.Uri, which?: { book?: string; make?: boolean }): Promise<Said | undefined> {
    if (csv.scheme !== 'file') return { message: t('A pivot is made for a file on the disk.'), bad: true };
    const books = booksOf(csv);
    if (books.length === 0 || which?.make) return addPivot(client, csv);
    const named = which?.book ? books.find(b => path.basename(b) === which.book) : undefined;
    let book = named ?? books[0];
    // (Of those not named over the grid, when there are too many to name: the list leaves out none, as it is short.)
    if (!named && books.length > 1) {
        const another = t('Make another book, with a pivot chosen from the columns');
        const picked = await vscode.window.showQuickPick([...books.map(b => path.basename(b)), another], { placeHolder: t('Which book of {0}?', path.basename(csv.fsPath)) });
        if (!picked) return undefined;
        if (picked === another) return addPivot(client, csv);
        book = books[books.map(b => path.basename(b)).indexOf(picked)];
    }
    // (One not saved yet is the document that is open, not a file.)
    const unsavedOne = vscode.workspace.textDocuments.find(d => isUnsavedBook(d) && d.uri.fsPath.toLowerCase() === book.toLowerCase() && !fs.existsSync(book));
    await showBook(unsavedOne ?? await vscode.workspace.openTextDocument(book), csv);
    return undefined;
}
