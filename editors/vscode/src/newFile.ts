import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';

// A book that is made is not written: it is opened as a document that is not on the disk yet, with the place it will
// be saved to (beside the file it reads: its paths are written from there). Saved, it is written there; closed
// unsaved, nothing is left. (It was written at once, and a book made to look at and not wanted stayed in the folder.
// The user, 2026-12-26; DESIGN.md §11.482.)

/** A book not saved yet that will be saved to `file`. */
export const unsaved = (file: string): vscode.Uri => vscode.Uri.file(file).with({ scheme: 'untitled' });

/** Whether a document is a book not saved yet that has a place to be saved to. */
export const isUnsavedBook = (document: vscode.TextDocument): boolean =>
    document.uri.scheme === 'untitled' && document.uri.path.toLowerCase().endsWith('.soro') && path.isAbsolute(document.uri.fsPath);

/**
 * The first of the names `named(1)`, `named(2)`, … that is free: no file is there, and no book not saved yet is open
 * under it. (Never over a file that is there: when the book is saved VS Code asks before it writes over one that came
 * meanwhile.)
 */
export function freeName(named: (n: number) => string): string {
    for (let n = 1; ; n++) {
        const file = named(n);
        if (!fs.existsSync(file) && !vscode.workspace.textDocuments.some(d => d.uri.toString() === unsaved(file).toString())) return file;
    }
}

/** A new book with this text, not saved, that will be saved to `file` (a name that is free: see freeName). */
export async function openNew(file: string, text: string): Promise<vscode.TextDocument> {
    const document = await vscode.workspace.openTextDocument(unsaved(file));
    // (Not shown here: what lays the book out shows it, with its preview and the file it was made for.)
    const edit = new vscode.WorkspaceEdit();
    edit.insert(document.uri, new vscode.Position(0, 0), text);
    await vscode.workspace.applyEdit(edit);
    return document;
}

/** The names of a new book beside others: `base.soro`, then `base-2.soro`, `base-3.soro`, … */
export const bookNames = (dir: string, base: string) => (n: number): string => path.join(dir, n === 1 ? `${base}.soro` : `${base}-${n}.soro`);
