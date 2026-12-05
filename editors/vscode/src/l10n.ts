import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';

// The words of the grids and of what Soro says.
//
// Soro speaks the language VS Code speaks: the names of its commands and the hints of its buttons are drawn
// by VS Code in VS Code's display language, and a list or a notice in another language beside them reads as
// two programs. (It spoke the system's language once, whatever VS Code spoke: a button in English then opened
// a list in Japanese.) A reader who wants Japanese grids in an English VS Code says so in the setting soro.language.

let japanese: Record<string, string> | undefined;

/** Reads which language to speak (the setting soro.language) and, for Japanese, the words. */
export function load(context: vscode.ExtensionContext): void {
    const wanted = vscode.workspace.getConfiguration('soro').get<string>('language', 'auto');
    const use = wanted === 'ja' || wanted === 'auto' && vscode.env.language.toLowerCase().startsWith('ja');
    japanese = undefined;
    if (!use) return;
    try {
        japanese = JSON.parse(fs.readFileSync(path.join(context.extensionPath, 'l10n', 'bundle.l10n.ja.json'), 'utf8')) as Record<string, string>;
    } catch { /* without the file: English */ }
}

/** Whether Soro speaks Japanese here. */
export function isJapanese(): boolean {
    return japanese !== undefined;
}

/** A message in the language Soro speaks; {0}, {1}… are filled in. */
export function t(message: string, ...args: (string | number)[]): string {
    return (japanese?.[message] ?? message).replace(/\{(\d+)\}/g, (whole, i: string) => +i < args.length ? String(args[+i]) : whole);
}
