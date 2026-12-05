import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import { LanguageClient } from 'vscode-languageclient/node';
import { isJapanese, t } from './l10n';
import { Said } from './grid';

/**
 * "Add a Pivot": a book (.soro) made beside a CSV file, with one pivot chosen from what the file's columns
 * hold, opened with its preview. The book is a new file each time: one that is there is never written over.
 */
export async function addPivot(client: LanguageClient, csv: vscode.Uri, column?: vscode.ViewColumn): Promise<Said | undefined> {
    if (csv.scheme !== 'file') return { message: t('A pivot is made for a file on the disk.'), bad: true };
    const advice = await client.sendRequest<{ book: string | null; message: string } | null>('soro/advisePivot', { uri: csv.toString(), japanese: isJapanese() });
    if (!advice) return { message: t('The file could not be read.'), bad: true };
    if (!advice.book) return { message: advice.message, bad: true };

    const dir = path.dirname(csv.fsPath), base = path.basename(csv.fsPath, path.extname(csv.fsPath));
    let target = path.join(dir, base + '.soro');
    for (let n = 1; fs.existsSync(target); n++) target = path.join(dir, `${base}-pivot${n > 1 ? n : ''}.soro`);
    fs.writeFileSync(target, advice.book, 'utf8');

    // The book where the CSV file is, and its preview beside it.
    const document = await vscode.workspace.openTextDocument(target);
    await vscode.window.showTextDocument(document, { viewColumn: column ?? vscode.ViewColumn.Active, preview: false });
    await vscode.commands.executeCommand('soro.openPreview');
    return { message: advice.message, bad: false };
}
