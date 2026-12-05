import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';

// The words of the grids and of what Soro says.
//
// VS Code gives an extension its words in VS Code's own display language, which is English until a
// language pack is installed. A reader on a Japanese system then gets an English spreadsheet, and
// a spreadsheet's words (its menus, its filters) are read all day. So, unless the setting says
// otherwise: Japanese when the system is Japanese, whatever VS Code itself speaks.

let japanese: Record<string, string> | undefined;

/** The language of the system, as VS Code was told it, or as the runtime has it. */
function systemLanguage(): string {
    try {
        const told = JSON.parse(process.env.VSCODE_NLS_CONFIG ?? '{}') as { osLocale?: string; userLocale?: string };
        if (told.osLocale || told.userLocale) return (told.osLocale ?? told.userLocale)!.toLowerCase();
    } catch { /* not told */ }
    return Intl.DateTimeFormat().resolvedOptions().locale.toLowerCase();
}

/** Reads which language to speak (the setting soro.language) and, for Japanese, the words. */
export function load(context: vscode.ExtensionContext): void {
    const wanted = vscode.workspace.getConfiguration('soro').get<string>('language', 'auto');
    const use = wanted === 'ja' || wanted === 'auto' && (vscode.env.language.toLowerCase().startsWith('ja') || systemLanguage().startsWith('ja'));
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
