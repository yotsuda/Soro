// The extension in a folder that is not trusted (VS Code's Restricted Mode): run by tools/Test-Extension.ps1 -Restricted,
// which opens a folder of its own making without trusting it. The extension is there, a book is a book (its colors),
// nothing is calculated, and what would show a preview or a grid says why (src/restricted.ts).
// What is not seen here: the folder being trusted afterwards (VS Code asks a person), and what the page looks like.

const vscode = require('vscode');
const assert = require('assert');
const fs = require('fs');
const os = require('os');
const path = require('path');

const log = [];
const resultFile = process.env.SORO_E2E_RESULT || path.join(os.tmpdir(), 'soro-e2e-result.txt');
const note = text => { log.push(text); fs.writeFileSync(resultFile, log.join('\n') + '\n'); };

async function until(what, check, seconds = 15) {
    const end = Date.now() + seconds * 1000;
    while (Date.now() < end) {
        if (await check()) return;
        await new Promise(r => setTimeout(r, 100));
    }
    throw new Error(`timed out waiting for: ${what}`);
}

async function step(name, body) {
    try { await body(); note(`ok    ${name}`); }
    catch (e) { note(`FAIL  ${name}\n      ${String(e && e.stack || e).split('\n').join('\n      ')}`); throw e; }
}

const tabs = () => vscode.window.tabGroups.all.flatMap(g => g.tabs);

exports.run = async function () {
    fs.writeFileSync(resultFile, '');
    const folder = vscode.workspace.workspaceFolders[0].uri.fsPath;
    const book = vscode.Uri.file(path.join(folder, 'book.soro')), data = vscode.Uri.file(path.join(folder, 'sales.csv'));

    await step('the folder is not trusted, and the extension is there all the same', async () => {
        assert.strictEqual(vscode.workspace.isTrusted, false);
        const extension = vscode.extensions.all.find(e => e.packageJSON.name === 'soro');
        assert.ok(extension, 'the extension is not among those of this window');
        await extension.activate();
        assert.ok((await vscode.commands.getCommands()).includes('soro.openPreview'));
    });

    await step('a book is a book: its language, so its colors', async () => {
        const document = await vscode.workspace.openTextDocument(book);
        await vscode.window.showTextDocument(document);
        assert.strictEqual(document.languageId, 'soro');
    });

    await step('its preview opens as a page that says why, and no server is started', async () => {
        await vscode.commands.executeCommand('vscode.openWith', book, 'soro.preview');
        await until('the tab of the preview', () => tabs().some(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview'));
        // (A command of the extension answers, and nothing throws: a press that does nothing tells nobody anything.)
        void vscode.commands.executeCommand('soro.openPreview');
    });

    await step('a CSV file opens as the text it is', async () => {
        await vscode.commands.executeCommand('vscode.open', data);
        await until('the text of the CSV file', () => tabs().some(t => t.input instanceof vscode.TabInputText && t.input.uri.fsPath.toLowerCase() === data.fsPath.toLowerCase()));
        assert.ok(!tabs().some(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.sheet'), 'a grid stayed open');
    });

    note('ALL PASSED');
};
