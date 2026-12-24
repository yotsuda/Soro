import * as vscode from 'vscode';
import { t } from './l10n';

// In a folder that is not trusted (VS Code's Restricted Mode) Soro calculates nothing: a book reads the files it names,
// anywhere on this machine and on the network (`from "\\server\share\x.csv"`), and a book that came with a folder from
// someone else is opened before it is read. But the extension is there all the same: a book has its colors, and whatever
// would have shown a preview or a grid says why it does not and how to put that right. (The extension declared nothing
// of such folders, and VS Code then does not start it at all: a book was plain text with no colors, no preview and no
// word of why, which reads as an extension that does not work. DESIGN.md §11.420.)

const PREVIEW = 'soro.preview', SHEET = 'soro.sheet', ROWS = 'soro.rows';

const why = (): string => t('Soro: this folder is not trusted (Restricted Mode), so Soro calculates nothing here: a book reads the files it names, anywhere on this machine. A book has its colors; its preview and the grids open once the folder is trusted.');

/** The words of the page a preview or a grid shows in its place. */
function page(webview: vscode.Webview): string {
    const esc = (s: string): string => s.replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!);
    return `<!DOCTYPE html><html><head><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src ${webview.cspSource} 'unsafe-inline';">
<style>body{font-family:var(--vscode-font-family);color:var(--vscode-foreground);padding:2em;line-height:1.6;max-width:44em}
a{display:inline-block;margin-top:1em;padding:.4em 1em;background:var(--vscode-button-background);color:var(--vscode-button-foreground);text-decoration:none;border-radius:2px}
a:hover{background:var(--vscode-button-hoverBackground)}</style></head><body>
<h2>${esc(t('This folder is not trusted'))}</h2>
<p>${esc(why())}</p>
<a href="command:workbench.trust.manage">${esc(t('Manage Workspace Trust'))}</a>
</body></html>`;
}

/**
 * What Soro is in a folder that is not trusted: its commands and editors say why nothing is calculated, with the button
 * that opens VS Code's own page of trust. When the folder is trusted, all of it is taken away, `start` is called (the
 * extension as it is in a trusted folder), and what stood open as such a page is opened again as what it is.
 */
export function restricted(context: vscode.ExtensionContext, start: () => Promise<unknown>): void {
    const here: vscode.Disposable[] = [];
    const open = new Set<{ uri: vscode.Uri; view: string; panel: vscode.WebviewPanel }>();
    let told = false;
    const tell = async (always = false): Promise<void> => {
        if (told && !always) return;
        told = true;
        const manage = t('Manage Workspace Trust');
        if (await vscode.window.showInformationMessage(why(), manage) === manage) void vscode.commands.executeCommand('workbench.trust.manage');
    };

    // Every command the extension has: pressed, it says why it does nothing here.
    const commands = ((context.extension.packageJSON as { contributes?: { commands?: { command: string }[] } }).contributes?.commands ?? []).map(c => c.command);
    for (const command of commands) here.push(vscode.commands.registerCommand(command, () => tell(true)));

    const provider = (view: string): vscode.CustomReadonlyEditorProvider => ({
        openCustomDocument: uri => ({ uri, dispose() { } }),
        resolveCustomEditor: async (document, panel) => {
            // The grid is how a CSV file opens by itself: here it opens as the text it is, as it did without the extension.
            if (view === SHEET) {
                const column = panel.viewColumn;
                panel.dispose();
                await vscode.commands.executeCommand('vscode.openWith', document.uri, 'default', column);
                void tell();
                return;
            }
            panel.webview.options = { enableScripts: false, enableCommandUris: ['workbench.trust.manage'] };
            panel.webview.html = page(panel.webview);
            const one = { uri: document.uri, view, panel };
            open.add(one);
            panel.onDidDispose(() => open.delete(one));
        },
    });
    for (const view of [PREVIEW, SHEET, ROWS]) here.push(vscode.window.registerCustomEditorProvider(view, provider(view), { supportsMultipleEditorsPerDocument: true }));

    // A book opened: said once, so that its text without a preview beside it is no puzzle.
    const book = (document: vscode.TextDocument | undefined): void => { if (document?.languageId === 'soro' && document.uri.scheme === 'file') void tell(); };
    here.push(vscode.workspace.onDidOpenTextDocument(book));
    book(vscode.window.activeTextEditor?.document);

    here.push(vscode.workspace.onDidGrantWorkspaceTrust(async () => {
        const again = [...open];
        for (const one of here) one.dispose();
        here.length = 0;
        for (const one of again) one.panel.dispose();
        await start();
        for (const one of again) void vscode.commands.executeCommand('vscode.openWith', one.uri, one.view);
    }));
    context.subscriptions.push({ dispose: () => { for (const one of here) one.dispose(); } });
}
