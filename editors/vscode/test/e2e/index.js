// The extension in a real VS Code: run by tools/Test-Extension.ps1, which starts the installed
// VS Code on a profile of its own (nothing of the user's is read or changed) with this extension
// loaded from the repository. It drives the grids as their pages would, through what the extension
// hands out on activation, and looks at what the editor then holds.
//
// What the automatic tests of the server cannot see is seen here: the client starts the server, a
// paste reads the clipboard and becomes one edit of the CSV file's document that Undo takes back,
// a cell leads to its field in the editor, an unsaved change of a CSV file reaches the book.
// What is drawn in the page is not seen here (test/grid-harness.html is for that).

const vscode = require('vscode');
const assert = require('assert');
const fs = require('fs');
const os = require('os');
const path = require('path');

const log = [];
const resultFile = process.env.SORO_E2E_RESULT || path.join(os.tmpdir(), 'soro-e2e-result.txt');
// Every folder the tests make is made in the one folder tools/Test-Extension.ps1 made for the run, which it deletes when VS Code has closed.
const scratch = process.env.SORO_E2E_RESULT ? path.dirname(process.env.SORO_E2E_RESULT) : os.tmpdir();

function note(text) {
    log.push(text);
    fs.writeFileSync(resultFile, log.join('\n') + '\n');
}

// Waits until something holds; the server calculates a moment after a change.
async function until(what, check, seconds = 15) {
    const end = Date.now() + seconds * 1000;
    let last;
    while (Date.now() < end) {
        try {
            last = await check();
            if (last) return last;
        } catch (e) { last = e; }
        await new Promise(r => setTimeout(r, 100));
    }
    throw new Error(`timed out waiting for: ${what} (last: ${last instanceof Error ? last.message : JSON.stringify(last)})`);
}

async function step(name, body) {
    try {
        await body();
        note(`ok    ${name}`);
    } catch (e) {
        note(`FAIL  ${name}\n      ${String(e && e.stack || e).split('\n').join('\n      ')}`);
        throw e;
    }
}

exports.run = async function () {
    fs.writeFileSync(resultFile, '');
    const clipboardBefore = await vscode.env.clipboard.readText();
    try {
        // The tests need a clipboard that gives back what is put on it; say so plainly when it does not.
        await vscode.env.clipboard.writeText('soro e2e');
        const works = await vscode.env.clipboard.readText() === 'soro e2e';
        note(works ? 'clipboard: the system clipboard is used'
            : 'clipboard: the system clipboard takes and gives nothing (a locked screen does that), so a stand-in is used: reading and writing the real one is NOT tested in this run');
        await run(works);
        note('ALL PASSED');
    } finally {
        // The clipboard is the user's: put back the text that was on it (when there was none, leave what is there).
        if (clipboardBefore) await vscode.env.clipboard.writeText(clipboardBefore);
    }
};

// What stands in for the system clipboard when it does not work.
const standIn = { text: '', readText: async () => standIn.text, writeText: async value => { standIn.text = value; } };
let clip = vscode.env.clipboard;

async function run(clipboardWorks) {
    // The sample book and its data, in a folder of their own: the test edits them.
    const samples = path.join(__dirname, '..', '..', '..', '..', 'samples', 'pl');
    const dir = fs.mkdtempSync(path.join(scratch, 'soro-e2e-'));
    for (const file of fs.readdirSync(samples)) fs.copyFileSync(path.join(samples, file), path.join(dir, file));
    const csvPath = path.join(dir, 'entries.csv');
    const original = fs.readFileSync(csvPath, 'utf8');

    let api, csv, sheet, book, bookDoc;

    await step('the extension activates and its server starts', async () => {
        const extension = vscode.extensions.all.find(e => e.id.toLowerCase().endsWith('.soro'));
        assert.ok(extension, 'the extension is not loaded');
        csv = await vscode.workspace.openTextDocument(csvPath);
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        api = await extension.activate();
        assert.ok(api, 'activate() gave nothing: the language server was not found');
        if (!clipboardWorks) { clip = standIn; api.useClipboard(standIn); }
    });

    await step('the first preview of a window: of a book made by a press on a CSV file in the grid', async () => {
        const first = fs.mkdtempSync(path.join(scratch, 'soro-e2e-first-'));
        fs.copyFileSync(path.join(__dirname, '..', '..', '..', '..', 'samples', 'budget', 'actual.csv'), path.join(first, 'actual.csv'));
        const uri = vscode.Uri.file(path.join(first, 'actual.csv'));
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid that is the editor of the file', () => api.editor(uri.toString()));
        const said = await vscode.commands.executeCommand('soro.openBook', uri);
        assert.ok(said && !said.bad, JSON.stringify(said));
        const previewTab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview');
        // The book is not written: it is open unsaved, to be saved beside the file, and its preview is a panel of its own
        // (DESIGN.md §11.482).
        const unsavedTab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputWebview && t.input.viewType.endsWith('soro.previewUnsaved'));
        await until('the preview of the new book, not saved yet', unsavedTab);
        assert.strictEqual(fs.existsSync(path.join(first, 'actual.soro')), false);
        const unsavedDoc = vscode.workspace.textDocuments.find(d => d.uri.scheme === 'untitled' && d.uri.fsPath.toLowerCase() === path.join(first, 'actual.soro').toLowerCase());
        assert.ok(unsavedDoc && unsavedDoc.getText().includes('actual.csv'), 'the book is open, with its text');
        // (Calculated on the files beside where it will be saved: its table has the file's rows, and nothing is found wrong.)
        await until('the new book calculated in its preview', () => { const b = api.shown(unsavedDoc.uri.toString()); return b && b.tables.length > 0 && b.findings.length === 0; });
        const rowsOfNew = await api.preview(unsavedDoc.uri.toString()).rows(0, 5, 'data');
        assert.ok(rowsOfNew && rowsOfNew.total > 0, JSON.stringify(rowsOfNew).slice(0, 200));
        // Saved: it is a file beside the one it reads, and its preview is an editor of it, as any book's.
        await vscode.window.showTextDocument(unsavedDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the book written', () => fs.existsSync(path.join(first, 'actual.soro')));
        await until('the preview of the saved book, and the panel of the unsaved one closed', () => previewTab() && !unsavedTab());
        await new Promise(r => setTimeout(r, 1500));
        assert.ok(previewTab(), 'no preview was opened');
        // And from the book's own editor, with the preview closed: the button of the title bar.
        await vscode.window.tabGroups.close(previewTab());
        await new Promise(r => setTimeout(r, 500));
        await vscode.commands.executeCommand('soro.openPreview');
        await until('the preview opened from the book', previewTab);
        // With the keys in the grid of the CSV file (no text editor is the active one), the button of the book's
        // title bar still opens it: VS Code hands the book over, and the book is in view.
        await vscode.window.tabGroups.close(previewTab());
        // (In its own pane, at the bottom right: the book is on the left, and stays in view. DESIGN.md §11.76.)
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.Three });
        // (Whether the grid has the keys by now depends on the window being in front: the press is to work either way.)
        await new Promise(r => setTimeout(r, 400));
        await vscode.commands.executeCommand('soro.openPreview', vscode.Uri.file(path.join(first, 'actual.soro')));
        await until('the preview opened with the keys in a grid', previewTab);
        // (Laid out, the file moved under the preview: a moment for it to end. DESIGN.md §11.79.)
        await new Promise(r => setTimeout(r, 1500));
        await vscode.window.tabGroups.close(previewTab());
        await vscode.commands.executeCommand('soro.openPreview');
        await until('the preview opened of the book in view', previewTab);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
    });

    // ---- a CSV file on its own ----

    await step('a CSV file opens as a grid and gives the rows asked for', async () => {
        await vscode.commands.executeCommand('soro.openGrid');
        sheet = await until('the grid of the CSV file', () => api.handlers().sheet);
        await sheet.ready();
        const answer = await until('rows from the server', () => sheet.rows(0, 50));
        assert.strictEqual(answer.total, 5);
        assert.deepStrictEqual(answer.rows[1].cells, ['2027-01-06', '売上', '1200000']);
        assert.strictEqual(answer.rows[1].line, 3);
    });

    await step('Ctrl+↓ in a large file goes to its last row, asked while only its start is shown', async () => {
        // Over 64 MB: its start is shown while the rest is read (DESIGN.md §11.382).
        const rows = 1500000, large = path.join(dir, 'large.csv'), out = fs.openSync(large, 'w');
        fs.writeSync(out, 'id,note\n');
        for (let from = 0; from < rows; from += 50000)
            fs.writeSync(out, Array.from({ length: 50000 }, (_, i) => `${from + i},${'a note that takes some room '.repeat(2)}\n`).join(''));
        fs.closeSync(out);
        assert.ok(fs.statSync(large).size > 64 * 1024 * 1024);
        const uri = vscode.Uri.file(large);
        await vscode.commands.executeCommand('vscode.openWith', uri, 'soro.sheet', { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid of the large file', () => api.editor(uri.toString()));
        assert.strictEqual((await grid.edge(0, 0, 1)).row, rows - 1);
        assert.strictEqual((await grid.edge(rows - 1, 0, -1)).row, 0);
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
    });

    await step('a block copied from a spreadsheet is pasted as one edit of the document, unsaved, and Undo takes it back', async () => {
        const before = csv.getText();
        await clip.writeText('¥1,300,000\r\n¥900,000\r\n');
        const said = await sheet.paste(1, 2, 1, 1);
        assert.strictEqual(said.bad, false, said.message);
        assert.match(said.message, /2 cells written/);
        const lines = csv.getText().split(/\r?\n/);
        assert.strictEqual(lines[2], '2027-01-06,売上,1300000');
        assert.strictEqual(lines[3], '2027-01-20,原価,900000');
        assert.strictEqual(csv.isDirty, true, 'the file was saved, or the edit was not made in the document');
        assert.strictEqual(fs.readFileSync(csvPath, 'utf8'), original, 'the file on the disk was written');

        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');
        assert.strictEqual(csv.getText(), before, 'one Undo did not take the whole paste back');
    });

    await step('a paste past the last row adds rows, and the grid has them', async () => {
        await clip.writeText('2027/3/1\t売上\t10\r\n2027/3/2\t原価\t20\r\n');
        const said = await sheet.paste(5, 0, 1, 1);
        assert.match(said.message, /2 rows added/);
        const answer = await until('the new rows', async () => { const a = await sheet.rows(0, 50); return a.total === 7 && a; });
        assert.deepStrictEqual(answer.rows[5].cells, ['2027-03-01', '売上', '10']);
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');
        await until('the rows gone again', async () => (await sheet.rows(0, 50)).total === 5);
    });

    await step('a block is copied to the clipboard as a spreadsheet takes it, and a cut empties it', async () => {
        await sheet.copy({ firstRow: 0, firstColumn: 1, lastRow: 1, lastColumn: 2 }, false);
        assert.strictEqual(await clip.readText(), '売上\t1500000\r\n売上\t1200000\r\n');

        await sheet.copy({ firstRow: 0, firstColumn: 2, lastRow: 1, lastColumn: 2 }, true);
        assert.strictEqual(await clip.readText(), '1500000\r\n1200000\r\n');
        const lines = csv.getText().split(/\r?\n/);
        assert.strictEqual(lines[1], '2027-02-03,売上,');
        assert.strictEqual(lines[2], '2027-01-06,売上,');
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');
    });

    await step('a cell of the grid leads to its field in the editor, selected', async () => {
        await sheet.jump(2, 1);
        const editor = vscode.window.activeTextEditor;
        assert.strictEqual(editor.document.uri.toString(), csv.uri.toString());
        assert.strictEqual(editor.document.getText(editor.selection), '原価');
        assert.strictEqual(editor.selection.start.line, 3);
    });

    // ---- a book ----

    await step('a book opens as tabs of tables, with what it calculates', async () => {
        bookDoc = await vscode.workspace.openTextDocument(path.join(dir, 'pl.soro'));
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        book = await until('the grid of the book', () => api.preview(bookDoc.uri.toString()));
        await book.ready();
        const answer = await until('rows of the pivot', async () => { const a = await book.rows(0, 50, '損益'); return a && a.rows.length === 2 && a; });
        assert.deepStrictEqual(answer.rows[0].cells, ['2027-01', '1,200,000 円', '700,000 円', '300,000 円', '500,000 円', '200,000 円', '41.7%']);
        assert.deepStrictEqual(vscode.languages.getDiagnostics(bookDoc.uri).filter(d => d.severity === vscode.DiagnosticSeverity.Error), []);
    });

    await step('the command that adds the MCP server to Claude Code is there, and the server is in the extension', async () => {
        // Not run here: it would change the settings of the Claude Code of whoever runs the tests.
        assert.ok((await vscode.commands.getCommands(true)).includes('soro.addMcpServer'));
        const server = path.join(__dirname, '..', '..', 'server');
        if (fs.existsSync(server)) assert.ok(fs.readdirSync(server).some(f => /^soro-mcp(\.exe)?$/.test(f)), 'server/ has no soro-mcp');
    });

    await step('the name of a CSV file in the book is a link to the file', async () => {
        const links = await vscode.commands.executeCommand('vscode.executeLinkProvider', bookDoc.uri);
        const names = links.map(l => bookDoc.getText(l.range));
        assert.ok(names.includes('entries.csv'), `the links of the book: ${JSON.stringify(names)}`);
        // (A link to the command that opens it where the book's files are opened: DESIGN.md §11.81.)
        const argsOf = l => { const a = JSON.parse(l.target.query); return Array.isArray(a) ? a[0] : a; };
        const link = links[names.indexOf('entries.csv')];
        assert.strictEqual(`${link.target.scheme}:${link.target.path}`, 'command:soro.openDataFile');
        assert.strictEqual(vscode.Uri.parse(argsOf(link).file).fsPath.toLowerCase(), csvPath.toLowerCase());
        // Every link to a file is to one that is there: a line that names none has none.
        for (const l of links) if (argsOf(l).file) assert.ok(fs.existsSync(vscode.Uri.parse(argsOf(l).file).fsPath), argsOf(l).file);
    });

    await step('the data of the book is opened from the preview, in another pane than the preview', async () => {
        assert.strictEqual(await book.openData(), undefined);
        const tabOf = uri => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.uri.toString() === uri.toString());
        const opened = await until('the CSV file of the book to be open in the grid', () => tabOf(csv.uri));
        const preview = vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview');
        assert.ok(preview, 'the preview of the book is open');
        assert.notStrictEqual(opened.group.viewColumn, preview.group.viewColumn, 'the data must not open in the pane of the preview');
        // The book stays where the keys are; the data is closed again for the steps that follow.
        await vscode.window.tabGroups.close(opened);
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('typing in the CSV file changes the book before anything is saved', async () => {
        const edit = new vscode.WorkspaceEdit();
        const at = csv.getText().indexOf('1200000');
        edit.replace(csv.uri, new vscode.Range(csv.positionAt(at), csv.positionAt(at + 7)), '2200000');
        await vscode.workspace.applyEdit(edit);
        await until('the pivot to follow', async () => (await book.rows(0, 50, '損益')).rows[0].cells[1] === '2,200,000 円');
        assert.strictEqual(fs.readFileSync(csvPath, 'utf8'), original, 'the file on the disk was written');
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');
        await until('the pivot to follow back', async () => (await book.rows(0, 50, '損益')).rows[0].cells[1] === '1,200,000 円');
    });

    await step('a cell typed in the grid that is the editor of the CSV file changes the book before anything is saved', async () => {
        // The same file, in the grid that is its editor (it is open as text too: what has changes comes first).
        await vscode.commands.executeCommand('vscode.openWith', csv.uri, 'soro.sheet', vscode.ViewColumn.One);
        const grid = await until('the grid that is the editor of the data', () => api.editor(csv.uri.toString()));
        const shown = (await grid.rows(0, 50)).rows;
        const row = shown.findIndex(r => r.cells.includes('1200000')), column = shown[row].cells.indexOf('1200000');
        await grid.set(row, column, '3200000');
        await until('the pivot to follow the grid', async () => (await book.rows(0, 50, '損益')).rows[0].cells[1] === '3,200,000 円');
        assert.strictEqual(fs.readFileSync(csvPath, 'utf8'), original, 'the file on the disk was written');
        await vscode.commands.executeCommand('undo');
        await until('the pivot to follow back', async () => (await book.rows(0, 50, '損益')).rows[0].cells[1] === '1,200,000 円');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
    });

    await step('a paste over a calculated column of the book writes the data and compares the rest', async () => {
        // 取引: 日付, 科目, 金額, 月 (calculated). The second pasted month is wrong.
        await clip.writeText('2027/2/3\t売上\t1,600,000\t2027-02\r\n2027/1/6\t売上\t1,200,000\t2027-12\r\n');
        const said = await book.paste(0, 0, 1, 1, '取引');
        assert.strictEqual(said.bad, false, said.message);
        assert.match(said.message, /'月' is calculated, so it was not written: 1 of 2 pasted values agree/);
        assert.strictEqual(csv.getText().split(/\r?\n/)[1], '2027-02-03,売上,1600000');
        await until('the pivot to follow', async () => (await book.rows(0, 50, '損益')).rows[1].cells[1] === '1,600,000 円');
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');

        const refused = await book.paste(0, 1, 1, 1, '損益');
        assert.strictEqual(refused.bad, true);
        assert.match(refused.message, /is a pivot/);
    });

    await step('a cell of the book leads to its formula or its field, and is explained', async () => {
        await book.jump(0, 4, '損益');                                   // 粗利 of 2027-01
        let editor = vscode.window.activeTextEditor;
        assert.strictEqual(editor.document.uri.toString(), bookDoc.uri.toString());
        assert.match(editor.document.lineAt(editor.selection.start.line).text, /col 粗利 = 売上 - 原価/);

        await book.jump(1, 2, '取引');                                   // 金額 of the second row
        editor = vscode.window.activeTextEditor;
        assert.strictEqual(editor.document.uri.toString(), csv.uri.toString());
        assert.strictEqual(editor.document.getText(editor.selection), '1200000');

        assert.match(await book.explain(0, 4, '損益'), /粗利 = 売上 - 原価[\s\S]*=> 500,000 円/);
    });

    await step('a cell the book cannot read shows on that cell in the CSV file', async () => {
        const at = csv.getText().indexOf('700000');
        const edit = new vscode.WorkspaceEdit();
        edit.replace(csv.uri, new vscode.Range(csv.positionAt(at), csv.positionAt(at + 6)), 'lots');
        await vscode.workspace.applyEdit(edit);
        const found = await until('the finding on the cell', () => vscode.languages.getDiagnostics(csv.uri).find(d => d.code === 'SR320'));
        assert.strictEqual(csv.getText(found.range), 'lots');
        assert.match(found.message, /'lots' is not a number.*pl\.soro: 取引\.金額/);
        await vscode.window.showTextDocument(csv, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');
        await until('the finding gone', () => !vscode.languages.getDiagnostics(csv.uri).some(d => d.code === 'SR320'));
    });

    await step('the book is written as an Excel workbook beside it', async () => {
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        const written = await vscode.commands.executeCommand('soro.exportXlsx');
        assert.strictEqual(path.basename(written), 'pl.xlsx');
        assert.strictEqual(path.dirname(written).toLowerCase(), dir.toLowerCase());
        // A workbook is a zip: it starts with PK.
        assert.strictEqual(fs.readFileSync(written).subarray(0, 2).toString('latin1'), 'PK');
        // The Export button asks what to write (here it is said): the workbook, or one table as a CSV file of its values.
        assert.strictEqual(path.basename(await vscode.commands.executeCommand('soro.export', undefined, 'xlsx')), 'pl.xlsx');
        const first = /^table (\S+)/m.exec(bookDoc.getText())[1];
        const table = await vscode.commands.executeCommand('soro.export', undefined, 'csv', first);
        assert.strictEqual(path.basename(table), `pl-${first}.csv`);
        const text = fs.readFileSync(table, 'utf8');
        assert.strictEqual(text.charCodeAt(0), 0xFEFF, 'the CSV file starts with the mark Excel reads UTF-8 by');
        assert.ok(text.split('\r\n').length > 2 && text.split('\r\n')[0].includes(','), 'a line of names and the rows');
    });

    await step('over the lines of a book it is said what they come to: a table\'s rows, a value, whether a check holds', async () => {
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        const lenses = await until('the lines over the book', async () => {
            const found = await vscode.commands.executeCommand('vscode.executeCodeLensProvider', bookDoc.uri);
            return found && found.length > 0 ? found : null;
        });
        const titles = lenses.map(l => `${l.range.start.line + 1}: ${l.command.title}`);
        console.log('LENSES ' + titles.join(' | '));
        const text = bookDoc.getText().split(/\r?\n/);
        // Over each table and pivot: how many rows and columns, and a press shows it in the preview.
        const tables = lenses.filter(l => l.command.command === 'soro.showTable');
        assert.ok(tables.length > 0 && tables.every(l => /^(table|pivot) /.test(text[l.range.start.line]) && /^[\d,]+ rows? × [\d,]+ columns?$/.test(l.command.title)), titles.join(' | '));
        // Over a total what its columns come to; over a check whether it holds. (A value: in the server's own tests.)
        assert.ok(lenses.some(l => /^\s*total /.test(text[l.range.start.line]) && / = /.test(l.command.title)), titles.join(' | '));
        assert.ok(lenses.some(l => /^\s*check /.test(text[l.range.start.line]) && /^[✓✗] /.test(l.command.title)), titles.join(' | '));
        await vscode.commands.executeCommand(tables[tables.length - 1].command.command, ...tables[tables.length - 1].command.arguments);
    });

    await step('a mistake in the book shows on its line in the editor', async () => {
        const edit = new vscode.WorkspaceEdit();
        edit.insert(bookDoc.uri, new vscode.Position(bookDoc.lineCount, 0), '\ncheck sum(取引.金額) < 0円\n');
        await vscode.workspace.applyEdit(edit);
        const found = await until('the finding', () => vscode.languages.getDiagnostics(bookDoc.uri).find(d => d.code === 'SR401'));
        assert.match(bookDoc.lineAt(found.range.start.line).text, /^check sum/);
    });

    await step('the pages of both grids ran their script and asked for what they show', async () => {
        // The page is not seen from here, but what it sends is: `ready` when its script starts (under
        // the page's content security policy), `rows` once it has laid itself out, `tab` for a book's table.
        const seen = await until('messages from both pages', () => {
            const r = api.received();
            return r.sheet.includes('rows') && r.book.includes('rows') && r;
        });
        assert.ok(seen.sheet.includes('ready') && seen.book.includes('ready'));
        assert.ok(seen.book.includes('tab'));
    });

    // A CSV file opens in the grid, which is its editor: cells are typed there, and undo, save and revert are VS Code's own.
    await step('a CSV file opens in the grid; cells are typed, and VS Code undoes, saves and reverts', async () => {
        const typedPath = path.join(dir, 'typed.csv');
        fs.writeFileSync(typedPath, 'id,name,amount\n1,apple,100\n2,orange,200\n');
        const uri = vscode.Uri.file(typedPath);
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid that is the editor of the file', () => api.editor(uri.toString()));
        const tab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs)
            .find(t => t.input instanceof vscode.TabInputCustom && t.input.uri.toString() === uri.toString());
        assert.strictEqual(tab().input.viewType, 'soro.sheet', 'a CSV file must open in the grid without being asked to');
        const cells = async () => (await grid.rows(0, 10)).rows.map(r => r.cells.join('|'));
        assert.deepStrictEqual(await cells(), ['1|apple|100', '2|orange|200']);

        // Go to a line: the row on it; line 1, the header, is the top; a line past the end is said to have no row.
        assert.strictEqual(await vscode.commands.executeCommand('soro.goToLine', 3), 1);
        assert.strictEqual(await vscode.commands.executeCommand('soro.goToLine', 1), 0);
        assert.strictEqual(await vscode.commands.executeCommand('soro.goToLine', 99), -1);

        // The shape of the table: rows and columns put in and taken out, a column named; each is one step back for VS Code.
        await grid.shape('insertRows', { row: 1, count: 1 });
        assert.deepStrictEqual(await cells(), ['1|apple|100', '||', '2|orange|200']);
        await grid.shape('deleteRows', { firstRow: 1, lastRow: 1 });
        await grid.shape('insertColumn', { column: 1, name: 'kind' });
        assert.deepStrictEqual(await cells(), ['1||apple|100', '2||orange|200']);
        await grid.shape('renameColumn', { column: 1, name: 'sort' });
        await grid.set(0, 1, 'fruit');
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the file with its new column', () => fs.readFileSync(typedPath, 'utf8') === 'id,sort,name,amount\n1,fruit,apple,100\n2,,orange,200\n');
        await grid.shape('deleteColumns', { firstColumn: 1, lastColumn: 1 });
        assert.deepStrictEqual(await cells(), ['1|apple|100', '2|orange|200']);
        await vscode.commands.executeCommand('undo');
        await until('the column to come back', async () => (await cells())[0] === '1|fruit|apple|100');
        await vscode.commands.executeCommand('redo');
        await until('the column to be taken out again', async () => (await cells())[0] === '1|apple|100');
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the file as it was', () => fs.readFileSync(typedPath, 'utf8') === 'id,name,amount\n1,apple,100\n2,orange,200\n');

        // A text is put in place of another: in every cell (one step back), or in one cell and on to the next.
        const every = await grid.replace('0', '5', 0, -1, false, true);
        assert.ok(every && !every.bad, `how many cells were changed is said: ${JSON.stringify(every)}`);
        assert.deepStrictEqual(await cells(), ['1|apple|155', '2|orange|255']);
        await vscode.commands.executeCommand('undo');
        await until('every replaced cell to come back at once', async () => (await cells()).join() === '1|apple|100,2|orange|200');
        const last = await grid.replace('(a)(p+)', '$2$1', 0, 1, true, false);       // the cell, by a pattern; no other cell holds it, which is said
        assert.ok(last && !last.bad, JSON.stringify(last));
        assert.deepStrictEqual(await cells(), ['1|ppale|100', '2|orange|200']);
        const none = await grid.replace('nowhere', 'x', 0, 0, false, false);
        assert.ok(none && none.bad);
        await vscode.commands.executeCommand('undo');
        await until('the replaced cell to come back', async () => (await cells())[0] === '1|apple|100');
        await until('no unsaved changes after taking everything back', () => !tab().isDirty);

        await grid.set(0, 1, 'りんご, 赤');
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100', '2|orange|200']);
        assert.strictEqual(fs.readFileSync(typedPath, 'utf8'), 'id,name,amount\n1,apple,100\n2,orange,200\n', 'typing must not write the file');
        await until('the tab to show unsaved changes', () => tab().isDirty);

        await clip.writeText('mikan\t¥1,250\r\nbudou\t¥900\r\n');
        await grid.paste(1, 1, 1, 1);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100', '2|mikan|1250', '|budou|900']);
        await vscode.commands.executeCommand('undo');
        await until('the paste to be taken back', async () => (await cells()).length === 2);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100', '2|orange|200']);
        await vscode.commands.executeCommand('redo');
        await until('the paste to be made again', async () => (await cells()).length === 3);
        await vscode.commands.executeCommand('undo');
        await until('the paste to be taken back again', async () => (await cells()).length === 2);

        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the file to be saved', () => fs.readFileSync(typedPath, 'utf8') === 'id,name,amount\n1,"りんご, 赤",100\n2,orange,200\n');
        await until('the tab to show no unsaved changes', () => !tab().isDirty);

        await grid.set(1, 2, '999');
        await until('the tab to show unsaved changes again', () => tab().isDirty);
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await until('the change to be let go', async () => (await cells())[1] === '2|orange|200');
        assert.ok(!tab().isDirty);

        // A filter shows the rows whose column holds what is asked; a cell typed into then is that row's.
        const told = await grid.filter([{ column: 1, text: 'ora' }]);
        assert.ok(told && !told.bad, 'the filter says how many rows it shows');
        // Soro speaks the language VS Code speaks: English here, where VS Code has no language pack.
        note(`      what the filter says, in the language Soro speaks here (VS Code itself: ${vscode.env.language}): ${told.message}`);
        if (vscode.env.language.toLowerCase().startsWith('en')) assert.ok(/^[\x20-\x7e]+$/.test(told.message), 'in an English VS Code Soro speaks English: ' + told.message);
        assert.deepStrictEqual(await cells(), ['2|orange|200']);
        await grid.set(0, 2, '250');
        await grid.filter([]);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100', '2|orange|250']);
        await vscode.commands.executeCommand('undo');
        await until('the cell typed under the filter to be taken back', async () => (await cells())[1] === '2|orange|200');
        // A search goes to the cell (the page is told where); a text that is nowhere is said to be nowhere.
        assert.strictEqual(await grid.find('ORANGE', 0, -1, false), undefined);
        const nowhere = await grid.find('nowhere', 0, -1, false);
        assert.ok(nowhere && nowhere.bad);
        // As a regular expression: found when a cell matches; a pattern that cannot be read is said to be so.
        assert.strictEqual(await grid.find('^or.*e$', 0, -1, false, true), undefined);
        const unread = await grid.find('(unclosed', 0, -1, false, true);
        assert.ok(unread && unread.bad, `a pattern that cannot be read must be said: ${JSON.stringify(unread)}`);
        await grid.filter([{ column: 1, text: '/^(apple|orange)$/' }]);
        assert.deepStrictEqual(await cells(), ['2|orange|200']);
        // The menu of a column lists what the column holds, with counts; rows are then chosen by value.
        await grid.filter([]);
        const held = await grid.values(1);
        assert.deepStrictEqual(held, { values: [{ value: 'orange', count: 1 }, { value: 'りんご, 赤', count: 1 }], complete: true });
        await grid.filter([{ column: 1, text: '', values: ['りんご, 赤'] }]);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100']);
        await grid.filter([{ column: 1, text: '', values: ['orange', 'りんご, 赤'] }, { column: 2, text: '>150' }]);
        assert.deepStrictEqual(await cells(), ['2|orange|200']);
        // The rows shown are put in the order of a column; the file keeps its own order, and gets it back.
        await grid.filter([]);
        await grid.sort(2, true);
        assert.deepStrictEqual(await cells(), ['2|orange|200', '1|りんご, 赤|100']);
        assert.deepStrictEqual((await grid.rows(0, 10)).rows.map(r => r.line), [3, 2], 'a row keeps the line number it has in the file');
        await grid.sort(null, false);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100', '2|orange|200']);
        assert.strictEqual(fs.readFileSync(typedPath, 'utf8'), 'id,name,amount\n1,"りんご, 赤",100\n2,orange,200\n', 'putting rows in order must not change the file');
        assert.ok(!tab().isDirty);

        // What the number filters of the menu come to: two conditions on a column, the largest, the average.
        await grid.filter([{ column: 2, text: '>=100 & <150' }]);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100']);
        await grid.filter([{ column: 2, text: 'top 1' }]);
        assert.deepStrictEqual(await cells(), ['2|orange|200']);
        await grid.filter([{ column: 2, text: '<avg' }]);
        assert.deepStrictEqual(await cells(), ['1|りんご, 赤|100']);
        await grid.filter([{ column: 1, text: '', values: ['orange', 'りんご, 赤'] }, { column: 2, text: '>150' }]);
        const refused = await grid.filter([{ column: 1, text: '/(unclosed/' }]);
        assert.ok(refused && refused.bad);
        assert.deepStrictEqual(await cells(), ['2|orange|200'], 'a filter that cannot be read leaves the rows as they were shown');
        await grid.filter([]);

        // Written by something else while open and unchanged here: the grid has the file as it now is.
        fs.appendFileSync(typedPath, '3,grape,300\n');
        await until('the row written by something else', async () => (await cells()).length === 3, 20);
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });

    // What stands between the fields is found from the file: tabs here, in a .tsv file, which opens in the grid too.
    await step('a tab-separated file opens in the grid, and is saved with its tabs', async () => {
        const tsvPath = path.join(dir, 'tabs.tsv');
        fs.writeFileSync(tsvPath, 'id\tname\tamount\n1\tapple, red\t100\n2\torange\t200\n');
        const uri = vscode.Uri.file(tsvPath);
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid that is the editor of the file', () => api.editor(uri.toString()));
        const cells = async () => (await grid.rows(0, 10)).rows.map(r => r.cells.join('|'));
        assert.deepStrictEqual(await cells(), ['1|apple, red|100', '2|orange|200']);
        // The reader says otherwise: read with commas, each line is… two fields where the comma is; said back to be found, it is tabs again.
        assert.strictEqual(await grid.readAs(null, ','), undefined);
        assert.deepStrictEqual(await cells(), ['1\tapple| red\t100', '2\torange\t200']);
        const unread = await grid.readAs('iso-2022-jp', null);
        assert.ok(unread && unread.bad, 'an encoding that is not read must be said to be so');
        assert.strictEqual(await grid.readAs(null, null), undefined);
        assert.deepStrictEqual(await cells(), ['1|apple, red|100', '2|orange|200']);
        await grid.set(1, 1, 'mikan\tbig');
        const held = await grid.readAs('utf-8', null);
        assert.ok(held && held.bad, 'with changes that are not saved the file is not read again');
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the file to be saved with tabs between its fields', () => fs.readFileSync(tsvPath, 'utf8') === 'id\tname\tamount\n1\tapple, red\t100\n2\t"mikan\tbig"\t200\n');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });

    await step('a log of rows of JSON opens in the grid when asked to: read, filtered, and not typed into', async () => {
        const logPath = path.join(dir, '2026-11-07_Execution.log');
        const text = '10:24:19.0937 Info {"message":"started","level":"Information","jobId":"a1"}\n'
            + '10:24:21.0004 Error {"message":"no button, \\"Save\\"","level":"Error","jobId":"a1","activityInfo":{"name":"Click"}}\n';
        fs.writeFileSync(logPath, text);
        const uri = vscode.Uri.file(logPath);
        await vscode.commands.executeCommand('soro.openRows', uri);
        const grid = await until('the grid of the log', () => api.editor(uri.toString()));
        const tab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs)
            .find(t => t.input instanceof vscode.TabInputCustom && t.input.uri.toString() === uri.toString());
        assert.strictEqual(tab().input.viewType, 'soro.rows');
        const cells = async () => (await grid.rows(0, 10)).rows.map(r => r.cells.join('|'));
        assert.deepStrictEqual(await cells(), ['started|Information|a1|', 'no button, "Save"|Error|a1|Click']);
        const shown = await grid.filter([{ column: 1, text: 'Error' }]);
        assert.ok(shown && !shown.bad, 'the rows of a log must be filtered as those of a CSV file');
        assert.deepStrictEqual(await cells(), ['no button, "Save"|Error|a1|Click']);
        await grid.filter([]);
        // Nothing is typed into it: said, the file is as it was, and the editor has nothing to save.
        const typed = await grid.set(0, 0, 'changed');
        assert.ok(typed && typed.bad, 'a cell of a log must not be typed into');
        assert.ok(!tab().isDirty, 'a log that was not changed has nothing to save');
        assert.strictEqual(fs.readFileSync(logPath, 'utf8'), text);
        // Written on by the robot, it is read again.
        fs.appendFileSync(logPath, '10:25:00.0000 Info {"message":"done","level":"Information","jobId":"a1","seconds":41.5}\n');
        await until('the new line of the log in the grid', async () => (await cells()).length === 3);
        assert.strictEqual((await cells())[2], 'done|Information|a1||41.5');
        // The Export button of such a grid: the rows as a plain CSV file beside the log.
        const plain = await vscode.commands.executeCommand('soro.export', undefined, 'csv');
        assert.strictEqual(path.basename(plain), '2026-11-07_Execution.csv');
        assert.strictEqual(fs.readFileSync(plain, 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/)[3], 'done,Information,a1,,41.5');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });

    // A file of 64 MB or more is shown from its start while the rest is read. Typed into and saved once it is read, it
    // is the same file but for the cell: byte for byte, with its own line breaks. (A reader typed a name into the first
    // row of a file of 1.6 GB, and the saved file was not as long as it should have been: this is that, in small.)
    await step('a large file, shown from its start, is typed into once it is read, and saved it differs by the cell alone', async () => {
        const longPath = path.join(dir, 'long.csv');
        const out = fs.openSync(longPath, 'w');
        const total = 760000;
        const notes = ['', 'repeat customer', '"至急, 午前指定"', '通常配送'];
        fs.writeSync(out, 'id,datetime,customer,prefecture,category,product_code,quantity,unit_price,amount,active,note\r\n');
        for (let i = 1; i <= total; i += 10000) {
            let part = '';
            for (let r = i; r < i + 10000; r++) part += `${r},2025-05-08 20:19:59,渡辺,福岡県,文具,P-${10000 + r % 89999},${r % 90},3508.90,24562.30,${r % 2 === 0},${notes[r % 4]}\r\n`;
            fs.writeSync(out, part);
        }
        fs.closeSync(out);
        const before = fs.readFileSync(longPath);
        assert.ok(before.length >= 64 * 1024 * 1024, `the file must be 64 MB or more to be shown from its start: ${before.length}`);

        const longUri = vscode.Uri.file(longPath);
        await vscode.commands.executeCommand('vscode.open', longUri, { viewColumn: vscode.ViewColumn.One });
        const editor = await until('the editor of the file', () => api.editor(longUri.toString()), 60);
        await until('all of the file to be read', async () => (await editor.rows(0, 1)).total === total, 60);
        assert.deepStrictEqual((await editor.rows(total - 1, 1)).rows[0].cells.slice(0, 3), [String(total), '2025-05-08 20:19:59', '渡辺']);
        const said = await editor.set(0, 2, '津田義史');
        assert.ok(!said || !said.bad, `the cell must be typed: ${JSON.stringify(said)}`);
        await vscode.commands.executeCommand('workbench.action.files.save');
        const grown = Buffer.byteLength('津田義史') - Buffer.byteLength('渡辺');
        await until('the file to be saved', () => fs.statSync(longPath).size !== before.length && fs.statSync(longPath).size > 0, 60);
        const after = fs.readFileSync(longPath);
        assert.strictEqual(after.length - before.length, grown, 'the file grows by what the name is longer, and by nothing else');
        // The header and everything after the first row are the bytes the file had.
        const rowEnd = buffer => buffer.indexOf('\r\n', buffer.indexOf('\r\n') + 2) + 2;
        assert.ok(after.subarray(rowEnd(after)).equals(before.subarray(rowEnd(before))), 'the rows after the first are byte for byte what they were');
        assert.strictEqual(after.subarray(0, rowEnd(after)).toString(),
            'id,datetime,customer,prefecture,category,product_code,quantity,unit_price,amount,active,note\r\n1,2025-05-08 20:19:59,津田義史,福岡県,文具,P-10001,1,3508.90,24562.30,false,repeat customer\r\n');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });

    // VS Code gives no text of a file over 50 MB to an extension: the grid then reads the file where it lies.
    await step('a CSV file over 50 MB, which VS Code keeps to itself, is shown from the disk to be read', async () => {
        const bigPath = path.join(dir, 'big.csv');
        const out = fs.openSync(bigPath, 'w');
        const total = 600000;
        fs.writeSync(out, 'id,日付,メモ,金額\n');
        for (let i = 0; i < total; i += 10000) {
            let part = '';
            for (let r = i; r < i + 10000; r++) part += `${r},2027-01-01,${'x'.repeat(80)} 行${r},${r * 2}\n`;
            fs.writeSync(out, part);
        }
        fs.closeSync(out);
        assert.ok(fs.statSync(bigPath).size > 50 * 1024 * 1024, 'the file must be over 50 MB');
        const bigUri = vscode.Uri.file(bigPath);

        await vscode.commands.executeCommand('vscode.open', bigUri, { viewColumn: vscode.ViewColumn.One });
        assert.ok(!vscode.window.activeTextEditor || vscode.window.activeTextEditor.document.uri.toString() !== bigUri.toString(),
            'VS Code handed the file over after all: this step tests nothing');
        // As the button in the editor's title does: the command gets the file it was pressed on.
        await vscode.commands.executeCommand('soro.openGrid', bigUri);
        const last = await until('the rows of the large file', async () => {
            const answer = await sheet.rows(total - 2, 2);
            return answer && answer.total === total ? answer : undefined;
        }, 60);
        assert.deepStrictEqual(last.rows[1].cells, [String(total - 1), '2027-01-01', `${'x'.repeat(80)} 行${total - 1}`, String((total - 1) * 2)]);
        assert.strictEqual(last.rows[1].line, total + 1);

        await sheet.copy({ firstRow: total - 1, firstColumn: 0, lastRow: total - 1, lastColumn: 0 }, false);
        assert.strictEqual(await clip.readText(), `${total - 1}\r\n`);
        const said = await sheet.paste(0, 0, 1, 1);
        assert.ok(said && said.bad && /to be read/.test(said.message), `a paste must be refused: ${JSON.stringify(said)}`);
        await sheet.jump(total - 1, 3);       // VS Code itself shows the place; what it selected cannot be seen from here
        // The editor's cursor is not told for this file: a line is given to the grid by hand instead.
        assert.strictEqual(await vscode.commands.executeCommand('soro.goToLine', 180000), 179998);
        assert.strictEqual(await vscode.commands.executeCommand('soro.goToLine', 1), 0, 'line 1 is the header: the top of the grid');
        assert.strictEqual(await vscode.commands.executeCommand('soro.goToLine', total + 5), -1);

        // Opened as any CSV file is, the large file is in the grid that is its editor: typed into and saved, whatever its size.
        const editor = await until('the editor of the large file', () => api.editor(bigUri.toString()), 60);
        assert.strictEqual((await editor.rows(0, 1)).total, total);
        // A search to the far end and a filter over every row, timed (the times are in the result, to be read).
        let started = Date.now();
        assert.strictEqual(await editor.find(`行${total - 1}`, 0, -1, false), undefined);
        note(`      find a text in the last of ${total} rows (60 MB): ${Date.now() - started} ms`);
        started = Date.now();
        await editor.filter([{ column: 3, text: '>=1199990' }]);
        note(`      filter a column of ${total} rows: ${Date.now() - started} ms`);
        assert.deepStrictEqual((await editor.rows(0, 10)).rows.map(r => r.cells[0]), ['599995', '599996', '599997', '599998', '599999']);
        await editor.filter([]);
        assert.strictEqual((await editor.rows(0, 1)).total, total);

        await editor.set(total - 1, 0, 'last');
        assert.strictEqual((await editor.rows(total - 1, 1)).rows[0].cells[0], 'last');
        await vscode.commands.executeCommand('vscode.open', bigUri, { viewColumn: vscode.ViewColumn.One });
        await vscode.commands.executeCommand('workbench.action.files.save');
        const tail = () => {
            const file = fs.openSync(bigPath, 'r');
            const end = Buffer.alloc(300);
            fs.readSync(file, end, 0, 300, fs.fstatSync(file).size - 300);
            fs.closeSync(file);
            return end.toString('utf8');
        };
        await until('the large file to be saved with the cell typed into it', () => tail().includes(`\nlast,2027-01-01,`), 60);

        // What is typed in the editor does not reach the grid, but a save does: the file changes on the disk.
        // The page, told of the change, asks again for the rows it shows.
        const asks = () => api.received().sheet.filter(type => type === 'rows').length;
        const before = asks();
        fs.appendFileSync(bigPath, 'saved,2027-12-31,後から足した行,1\n');
        await until('the page to ask for its rows again after the save', () => asks() > before, 30);
        const added = await sheet.rows(total, 1);
        assert.deepStrictEqual(added.rows[0].cells, ['saved', '2027-12-31', '後から足した行', '1']);
        await until('the editor to have the row written by something else', async () => (await editor.rows(total, 1)).rows[0]?.cells[0] === 'saved', 30);

        await vscode.commands.executeCommand('vscode.open', bigUri, { viewColumn: vscode.ViewColumn.One });
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        try { fs.unlinkSync(bigPath); } catch { /* still held: it is in %TEMP%, in a folder removed below */ }
    });

    // Nothing is left unsaved for the window to ask about when it closes.
    await step('a pivot is added to a CSV file with one press: a book beside it, chosen from its columns, open with its preview', async () => {
        const shop = fs.mkdtempSync(path.join(scratch, 'soro-e2e-pivot-'));
        const salesPath = path.join(shop, 'sales.csv');
        const kinds = ['server', 'tool', 'travel'];
        let text = 'date,kind,amount\n';
        for (let i = 0; i < 60; i++) text += `2027-0${i % 3 + 1}-${String(i % 28 + 1).padStart(2, '0')},${kinds[i % 3 === 0 ? 0 : i % 2 + 1]},${i * 100}\n`;
        fs.writeFileSync(salesPath, text);
        const uri = vscode.Uri.file(salesPath);
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid that is the editor of the file', () => api.editor(uri.toString()));
        // The preview that is open (of the book before) lies under another tab of its pane: it must come to the front.
        const previewTab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview');
        await vscode.window.showTextDocument(csv, { viewColumn: previewTab().group.viewColumn, preview: false, preserveFocus: true });
        assert.strictEqual(previewTab().isActive, false, 'the preview is to be under another tab before the press');
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const said = await vscode.commands.executeCommand('soro.openBook', uri);
        assert.ok(said && !said.bad, JSON.stringify(said));
        // The book is beside the file, and is the active editor; it calculates without a mistake.
        const bookPath = path.join(shop, 'sales.soro');
        const madeDoc = await until('the book to be the active editor', () => vscode.window.activeTextEditor?.document.uri.fsPath.toLowerCase() === bookPath.toLowerCase() && vscode.window.activeTextEditor.document);
        // (Not written: a book not saved yet, that will be saved beside the file. DESIGN.md §11.482.)
        assert.deepStrictEqual([madeDoc.uri.scheme, madeDoc.isDirty, fs.existsSync(bookPath)], ['untitled', true, false]);
        const made = madeDoc.getText();
        assert.ok(/rows kind\r?\n\s+across \S+\r?\n\s+cell sum\(amount\)/.test(made), made);
        await new Promise(r => setTimeout(r, 1500));
        assert.deepStrictEqual(vscode.languages.getDiagnostics(madeDoc.uri).filter(d => d.severity === vscode.DiagnosticSeverity.Error).map(d => d.message), []);
        // Its preview shows the pivot: a row for each kind.
        const shown = await until('the preview of the new book', () => api.preview(madeDoc.uri.toString()));
        const answer = await until('the rows of the pivot', async () => { const a = await shown.rows(0, 50, 'summary') ?? await shown.rows(0, 50, '集計'); return a && a.rows.length === 3 && a; });
        assert.deepStrictEqual(answer.rows.map(r => r.cells[0]).sort(), ['server', 'tool', 'travel']);
        // The new book has a preview of its own (each book has), and it is in front of its pane.
        // (Of a book not saved yet, a panel of its own: there is no file for it to be an editor of.)
        const mine = vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputWebview && t.input.viewType.endsWith('soro.previewUnsaved') && t.label === 'sales.soro');
        assert.ok(mine && mine.isActive, 'the preview of the new book is to be in front');
        assert.strictEqual(madeDoc.isClosed, false, 'the book is still open, unsaved');
        // A row of the pivot opens: the rows of the file behind it, with the file's columns.
        const pivotName = (await shown.rows(0, 1, 'summary')) ? 'summary' : '集計';
        const behind = await shown.detail(0, pivotName);
        assert.ok(behind && behind.rows.length > 0 && behind.rows.length === behind.total, JSON.stringify(behind).slice(0, 300));
        // (Without the column the pivot's rows are made of: every row under a row holds what the row says.)
        assert.deepStrictEqual(behind.header.slice(0, 2), ['date', 'amount']);
        assert.ok(!behind.header.includes('kind'), JSON.stringify(behind.header));
        assert.deepStrictEqual(behind.columns.slice(0, 2), [0, 2], 'each column tells which of the file\'s it is');
        // Pressed again while it is not saved: the same book, no other made.
        await vscode.commands.executeCommand('soro.openBook', uri);
        assert.deepStrictEqual(vscode.workspace.textDocuments.filter(d => d.uri.scheme === 'untitled' && !d.isClosed).map(d => path.basename(d.uri.fsPath)), ['sales.soro']);
        // Saved: written beside the file, and its preview is the saved book's, one of them, in front.
        await vscode.window.showTextDocument(madeDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the book to be written beside the file', () => fs.existsSync(bookPath));
        const previewsOf = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview' && t.input.uri.fsPath.toLowerCase() === bookPath.toLowerCase());
        await until('the preview to be the saved book\'s alone', () => { const p = previewsOf(); return p.length === 1 && p[0].input.uri.scheme === 'file' && p[0].isActive; }).catch(e => { throw new Error('PROBE ' + e.message + ' ' + JSON.stringify(previewsOf().map(t => [t.input.uri.scheme, t.isActive])) + ' active ' + vscode.window.activeTextEditor?.document.uri.toString()); });
        const savedShown = await until('the preview of the saved book', () => api.preview(vscode.Uri.file(bookPath).toString()));
        await until('the rows of the pivot of the saved book', async () => { const a = await savedShown.rows(0, 50, pivotName); return a && a.rows.length === 3; });
        // Pressed again: the book that is there is opened, as it is. No other is made: the books do not pile up.
        fs.writeFileSync(bookPath, made + '// mine\n');
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        await until('the grid again', () => api.editor(uri.toString()));
        const again = await vscode.commands.executeCommand('soro.openBook', uri);
        assert.ok(!again || !again.bad, JSON.stringify(again));
        await until('the book that is there to be the active editor', () => vscode.window.activeTextEditor?.document.uri.fsPath.toLowerCase() === bookPath.toLowerCase());
        assert.deepStrictEqual(fs.readdirSync(shop).filter(f => f.endsWith('.soro')), ['sales.soro']);
        assert.ok(fs.readFileSync(bookPath, 'utf8').endsWith('// mine\n'));
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('the name of a column of a CSV file\'s grid makes a book with a pivot by that column', async () => {
        // (DESIGN.md §11.75: the right button on the name, "sum up by it". The menu sends the name; the command is what it runs.)
        const shop = fs.mkdtempSync(path.join(scratch, 'soro-e2e-pivotby-'));
        const salesPath = path.join(shop, 'sales.csv');
        let text = 'date,kind,payee,amount\n';
        for (let i = 0; i < 60; i++) text += `2027-0${i % 3 + 1}-${String(i % 28 + 1).padStart(2, '0')},k${i % 3},p${i % 20},${i * 100}\n`;
        fs.writeFileSync(salesPath, text);
        const uri = vscode.Uri.file(salesPath);
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        await until('the grid that is the editor of the file', () => api.editor(uri.toString()));
        // Soro would group by payee (more names); the reader asked for kind.
        const said = await vscode.commands.executeCommand('soro.pivotBy', uri, 'kind');
        assert.ok(said && !said.bad, JSON.stringify(said));
        const madeDoc = await until('the book to be the active editor', () => vscode.window.activeTextEditor?.document.uri.fsPath.toLowerCase() === path.join(shop, 'sales.soro').toLowerCase() && vscode.window.activeTextEditor.document);
        const made = madeDoc.getText();
        assert.ok(/rows kind\r?\n\s+across \S+\r?\n\s+cell sum\(amount\)/.test(made), made);
        const shown = await until('the preview of the new book', () => api.preview(madeDoc.uri.toString()));
        const answer = await until('the rows of the pivot', async () => { const a = await shown.rows(0, 50, 'summary') ?? await shown.rows(0, 50, '集計'); return a && a.rows.length === 3 && a; });
        assert.deepStrictEqual(answer.rows.map(r => r.cells[0]).sort(), ['k0', 'k1', 'k2']);
        // Its preview closed, the button of the book's title bar opens it again: a panel of its own, the book still unsaved.
        const unsavedTab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputWebview && t.input.viewType.endsWith('soro.previewUnsaved'));
        await vscode.window.tabGroups.close(unsavedTab());
        await until('the preview of the unsaved book to be closed', () => !unsavedTab() && !api.preview(madeDoc.uri.toString()));
        await vscode.window.showTextDocument(madeDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        await until('the preview of the unsaved book opened again', () => unsavedTab() && api.preview(madeDoc.uri.toString()));
        assert.deepStrictEqual([madeDoc.isClosed, madeDoc.getText() === made], [false, true]);
        // The book was not saved: closed, nothing of it is left, in the folder or among the tabs (its preview goes with it).
        await vscode.window.showTextDocument(madeDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');
        await until('the preview of the book closed unsaved to be closed', () => !vscode.window.tabGroups.all.flatMap(g => g.tabs).some(t => t.input instanceof vscode.TabInputWebview && t.input.viewType.endsWith('soro.previewUnsaved')));
        assert.deepStrictEqual(fs.readdirSync(shop), ['sales.csv']);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('a pivot of two columns of rows is an outline: the rows over the others are what it comes to for all under them', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-outline-'));
        const sample = path.join(__dirname, '..', '..', '..', '..', 'samples', 'outline');
        for (const file of fs.readdirSync(sample)) fs.copyFileSync(path.join(sample, file), path.join(place, file));
        const outlineDoc = await vscode.workspace.openTextDocument(path.join(place, 'outline.soro'));
        await vscode.window.showTextDocument(outlineDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        const shown = await until('the preview of the book', () => api.preview(outlineDoc.uri.toString()));
        const rows = await until('the rows of the pivot', async () => { const a = await shown.rows(0, 50, '地域別'); return a && a.rows.length === 8 && a; });
        assert.deepStrictEqual(rows.rows[0].cells.slice(0, 2), ['東京', '田中']);
        // Over them, by 地域 alone: 東京 is all of 田中 and 鈴木 (2,000,000 + 1,250,000), in the pivot's own columns.
        const over = await shown.rows(0, 50, '地域別', 1);
        assert.strictEqual(over.rows.length, 2);
        assert.deepStrictEqual([over.rows[0].cells[0], over.rows[0].cells[1], over.rows[0].cells[4]], ['東京', '', '3,250,000 円']);
        assert.strictEqual(over.rows[1].cells[4], '1,700,000 円');
        // Filtered by the second of its `rows` columns it is an outline still: the rows it does not hold for are left out,
        // and 東京 is then 田中 alone.
        await shown.filter([{ column: 1, text: '=田中' }], '地域別');
        const looked = await until('the outline as it is filtered', () => {
            const t = (api.shown(outlineDoc.uri.toString()) || { tables: [] }).tables.find(one => one.name === '地域別');
            return t && t.filter && t.filter.filters.length === 1 ? t : null;
        });
        assert.ok(looked.pivot && looked.levels && looked.levels.length === 2, 'a filtered outline is an outline still');
        assert.strictEqual(looked.rowCount, 8);
        assert.ok(looked.hollow.length >= 7 - 1 && looked.hollow.length < 8, `the rows left out: ${looked.hollow}`);
        const part = await shown.rows(0, 50, '地域別', 1);
        assert.deepStrictEqual([part.rows[0].cells[0], part.rows[0].cells[4]], ['東京', '2,000,000 円']);
        await shown.filter([], '地域別');
        await until('the outline whole again', () => { const t = api.shown(outlineDoc.uri.toString()).tables.find(one => one.name === '地域別'); return !t.filter; });
        assert.deepStrictEqual(vscode.languages.getDiagnostics(outlineDoc.uri).filter(d => d.severity === vscode.DiagnosticSeverity.Error), []);
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('the button of a CSV file\'s grid leads to its book: the one beside it that reads it, or a new one', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-book-'));
        fs.writeFileSync(path.join(place, 'orders.csv'), 'shop,amount\n' + Array.from({ length: 30 }, (_, i) => `s${i % 5},${i * 10}`).join('\n') + '\n');
        fs.writeFileSync(path.join(place, 'other.csv'), 'a,b\n1,2\n');
        // A book of another file, and one that reads this file by a pattern: only the second is this file's.
        fs.writeFileSync(path.join(place, 'a-other.soro'), 'table o from "other.csv"\n');
        const uri = vscode.Uri.file(path.join(place, 'orders.csv'));
        const active = () => vscode.window.activeTextEditor?.document.uri.fsPath.toLowerCase();
        // No book reads it yet: one is made, with a pivot.
        await vscode.commands.executeCommand('soro.openBook', uri);
        await until('the new book to be the active editor', () => active() === path.join(place, 'orders.soro').toLowerCase());
        // (Not saved yet: the line over the file's grid names it all the same, and the button opens it, making no other.)
        const first = vscode.window.activeTextEditor.document;
        assert.deepStrictEqual([first.uri.scheme, fs.existsSync(path.join(place, 'orders.soro')), first.getText().includes('rows shop')], ['untitled', false, true]);
        await until('the book not saved yet to be named over the grid', () => (api.books(uri.toString()) || []).includes('orders.soro'));
        await vscode.commands.executeCommand('soro.openBook', uri);
        assert.deepStrictEqual(vscode.workspace.textDocuments.filter(d => d.uri.scheme === 'untitled' && !d.isClosed).map(d => path.basename(d.uri.fsPath)), ['orders.soro']);
        await vscode.window.showTextDocument(first, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the book written beside the file', () => fs.existsSync(path.join(place, 'orders.soro')));
        assert.ok(fs.readFileSync(path.join(place, 'orders.soro'), 'utf8').includes('rows shop'));
        await until('the book that is saved to be the active editor', () => vscode.window.activeTextEditor?.document.uri.scheme === 'file' && active() === path.join(place, 'orders.soro').toLowerCase());
        // Now one does: it is opened, and no other is made.
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.commands.executeCommand('soro.openBook', uri);
        await until('the book that is there to be the active editor', () => active() === path.join(place, 'orders.soro').toLowerCase());
        assert.deepStrictEqual(fs.readdirSync(place).filter(f => f.endsWith('.soro')).sort(), ['a-other.soro', 'orders.soro']);
        await until('the preview of the book to be open and in front', () => {
            const preview = vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview'
                && t.input.uri.fsPath.toLowerCase() === path.join(place, 'orders.soro').toLowerCase());
            return preview && preview.isActive;
        });
        // From the names over the grid (DESIGN.md §11.83): "+ New book of this file" makes another, though one is there; and with
        // two, the one named is opened, without asking which.
        await vscode.commands.executeCommand('soro.openBook', uri, { make: true });
        const another = await until('another book made, not saved', () => vscode.workspace.textDocuments.find(d => d.uri.scheme === 'untitled' && !d.isClosed && d.uri.fsPath.toLowerCase().startsWith(place.toLowerCase())));
        const made = path.basename(another.uri.fsPath);
        assert.notStrictEqual(made, 'orders.soro');
        await until('the new book in front', () => active() === path.join(place, made).toLowerCase());
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the other book written', () => fs.existsSync(path.join(place, made)));
        await vscode.commands.executeCommand('soro.openBook', uri, { book: 'orders.soro' });
        await until('the book named in front', () => active() === path.join(place, 'orders.soro').toLowerCase());
        // The line over the file's grid names the books that read it, and follows them: one renamed is named by its new
        // name, one deleted is named no more, without the grid being opened again. (Not the book of another file.)
        await vscode.commands.executeCommand('vscode.openWith', uri, 'soro.sheet');
        const told = () => api.books(uri.toString()) || [];
        await until('the books of the file to be told to its grid', () => told().includes('orders.soro') && told().includes(made) && !told().includes('a-other.soro'));
        fs.renameSync(path.join(place, made), path.join(place, 'renamed.soro'));
        await until('the book renamed to be told by its new name', () => told().includes('renamed.soro') && !told().includes(made));
        fs.unlinkSync(path.join(place, 'renamed.soro'));
        await until('the book deleted to be told no more', () => !told().includes('renamed.soro') && told().includes('orders.soro'));
        // (And one written so that it reads the file no longer.)
        fs.writeFileSync(path.join(place, 'orders.soro'), 'table o from "other.csv"\n');
        await until('the book that reads another file now to be told no more', () => told().length === 0);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        // (The book laid out as it opens: a moment for it to end before the next step closes everything.)
        await until('the preview of the book', () => api.preview(bookDoc.uri.toString()));
        await new Promise(r => setTimeout(r, 1500));
    });

    await step('a book, its preview and its CSV files are each in a pane of their own; the files changed from the preview open together in one', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-panes-'));
        fs.writeFileSync(path.join(place, 'orders.csv'), 'shop,amount\ns1,10\ns2,20\n');
        fs.writeFileSync(path.join(place, 'shops.csv'), 'shop,city\ns1,Tokyo\ns2,Osaka\n');
        const bookPath = path.join(place, 'orders.soro');
        fs.writeFileSync(bookPath, 'table orders from "orders.csv"\n  col amount : int\ntable shops from "shops.csv"\n');
        const orders = vscode.Uri.file(path.join(place, 'orders.csv')), shops = vscode.Uri.file(path.join(place, 'shops.csv'));
        const all = () => vscode.window.tabGroups.all.flatMap(g => g.tabs);
        const same = (a, b) => a.toLowerCase() === b.toLowerCase();
        const gridTab = uri => all().find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.sheet' && same(t.input.uri.fsPath, uri.fsPath));
        const previewTab = () => all().find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview' && same(t.input.uri.fsPath, bookPath));
        const textTab = () => all().find(t => t.input instanceof vscode.TabInputText && same(t.input.uri.fsPath, bookPath));
        // (What each pane holds, for a failure to say: the one in front marked *.)
        const panes = () => vscode.window.tabGroups.all.map(g => `${g.viewColumn}: ${g.tabs.map(t => (t.isActive ? '*' : '') + t.label + (t.input instanceof vscode.TabInputCustom ? `[${t.input.viewType}]` : '[text]')).join(', ')}`).join(' | ');
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');

        // From the button of the CSV file's grid: the file, the book and its preview, in three panes.
        await vscode.commands.executeCommand('vscode.open', orders, { viewColumn: vscode.ViewColumn.One });
        await until('the grid of the file', () => api.editor(orders.toString()));
        await vscode.commands.executeCommand('soro.openBook', orders);
        await until('the book and its preview', () => textTab() && previewTab());
        await new Promise(r => setTimeout(r, 1000));
        const three = [gridTab(orders), textTab(), previewTab()].map(t => t.group.viewColumn);
        assert.strictEqual(new Set(three).size, 3, `the panes of the file, the book and the preview (${panes()})`);
        assert.ok(gridTab(orders).isActive && textTab().isActive && previewTab().isActive, `each is in front of its pane (${panes()})`);

        // A CSV file changed from the preview, not open: opened in front of a pane that is not the preview's nor the
        // book's: the one of the grid open already, both together there.
        await vscode.window.tabGroups.close(gridTab(orders));
        const preview = await until('the preview', () => api.preview(vscode.Uri.file(bookPath).toString()));
        await preview.ready();
        await until('the rows of the book', async () => { const a = await preview.rows(0, 10, 'shops'); return a && a.total === 2; });
        // Made from the pane of the preview in front: VS Code may put a copy of the preview into the pane it makes (see panes.openInPane).
        await vscode.commands.executeCommand(`workbench.action.focus${['First', 'Second', 'Third'][previewTab().group.viewColumn - 1]}EditorGroup`);
        let said = await preview.set(0, 1, 'Nagoya', 'shops');
        assert.ok(!said || !said.bad, JSON.stringify(said));
        const first = await until('the file opened to be changed', () => gridTab(shops));
        // (A moment for a copy VS Code puts there to show.)
        await new Promise(r => setTimeout(r, 1000));
        assert.ok(gridTab(shops).isActive, `the file opened to be changed is in front of its pane, where it is seen (${panes()})`);
        assert.strictEqual(all().filter(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview' && same(t.input.uri.fsPath, bookPath)).length, 1, `one preview of the book (${panes()})`);
        assert.ok(![textTab().group.viewColumn, previewTab().group.viewColumn].includes(first.group.viewColumn), 'not in the pane of the book, nor of the preview');
        said = await preview.set(0, 1, '15', 'orders');
        assert.ok(!said || !said.bad, JSON.stringify(said));
        const second = await until('the other file opened to be changed', () => gridTab(orders));
        assert.strictEqual(second.group.viewColumn, gridTab(shops).group.viewColumn, `the grids of the files are opened together in one pane (${panes()})`);
        // The preview says the files are not saved yet.
        await until('the preview to name the files not saved', () => { const b = api.shown(vscode.Uri.file(bookPath).toString()); return b && b.unsaved && b.unsaved.length === 2; });

        // The book's text opened in the pane of its preview: the preview goes to another pane.
        const previewPane = previewTab().group.viewColumn;
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(bookPath), { viewColumn: previewPane, preview: false });
        await until('the preview to be moved off the pane of the text', () => previewTab() && previewTab().group.viewColumn !== previewPane);
        await vscode.commands.executeCommand('workbench.action.files.saveAll');
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('the texts of a book (about) reach its preview as HTML, made by VS Code\'s own Markdown', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-text-'));
        fs.writeFileSync(path.join(place, 'data.csv'), 'id,kind,amount\na,tool,300\nb,server,1200\n');
        fs.writeFileSync(path.join(place, 'costs.soro'),
            'book "Costs"\n\nabout\n  # Costs of the month\n  What was *spent*. <script>no</script>\n\ntable items from "data.csv"\n  about\n    One row a purchase: see [the rules](https://example.com/rules).\n  key id\n');
        const textDoc = await vscode.workspace.openTextDocument(path.join(place, 'costs.soro'));
        await vscode.window.showTextDocument(textDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        await until('the preview of the book', () => api.preview(textDoc.uri.toString()));
        // The book as the page is given it: each text as written, with its line, and the HTML made of it.
        const sent = await until('the book with its texts as HTML', () => {
            const book = api.shown(textDoc.uri.toString());
            return book && book.texts && book.texts[0].html && book.tables[0].texts[0].html && book;
        });
        assert.strictEqual(sent.texts[0].text, '# Costs of the month\nWhat was *spent*. <script>no</script>');
        assert.strictEqual(sent.texts[0].line, 3);
        assert.match(sent.texts[0].html, /<h1[^>]*>Costs of the month<\/h1>/);
        assert.match(sent.texts[0].html, /<em>spent<\/em>/);
        const ofTable = sent.tables.find(t => t.name === 'items').texts[0];
        assert.strictEqual(ofTable.line, 8);
        assert.match(ofTable.html, /<a [^>]*href="https:\/\/example\.com\/rules"/);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
    });

    await step('what is selected in a text of a book is told to its preview, and what the preview selects is selected in the text', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-select-'));
        fs.writeFileSync(path.join(place, 'data.csv'), 'id,kind,amount\na,tool,300\nb,server,1200\n');
        fs.writeFileSync(path.join(place, 'costs.soro'),
            'table items from "data.csv"\n  key id\n\npage Report\n\n  # Costs\n\n  There are {{ count(items) }} purchases.\n\ncheck count(items where amount > 1000) = 0\n');
        const doc = await vscode.workspace.openTextDocument(path.join(place, 'costs.soro'));
        const editor = await vscode.window.showTextDocument(doc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        const uri = doc.uri.toString();
        const preview = await until('the preview of the book', () => api.preview(uri));
        const sent = await until('the page with its text as shown', () => { const b = api.shown(uri); return b && b.pages && b.pages[0].texts[0].html && b; });
        // (The text as the page is given it: without its indent and the empty line over it; where it differs as shown.)
        assert.strictEqual(sent.pages[0].texts[0].text, '# Costs\n\nThere are {{ count(items) }} purchases.');
        // (The last: 2, a number whose rows can be told. Pressed, they are asked for, to open under it.)
        assert.deepStrictEqual(sent.pages[0].texts[0].spans, [[2, 10, 28, 2, 10, 2, 11, 2]]);
        const told = await preview.quoteRows('count(items)');
        assert.strictEqual(told.source, 'items');
        assert.strictEqual(told.total, 2);
        assert.deepStrictEqual(told.rows.map(r => r.place), ['data.csv:2', 'data.csv:3']);
        assert.strictEqual(await preview.quoteRows('1 + 2'), null);
        // What the numbers stand on, said at the foot: the file read with when it was written, and the check, whose
        // rows (those its claim counted) are asked for when it is pressed in the list.
        assert.strictEqual(sent.read.files, 1);
        assert.strictEqual(sent.read.list[0].name, 'data.csv');
        assert.strictEqual(new Date(sent.read.latest).getTime(), Math.floor(fs.statSync(path.join(place, 'data.csv')).mtimeMs / 1000) * 1000);
        assert.deepStrictEqual(sent.checks.map(c => [c.failed, c.opens]), [[1, true]]);
        assert.deepStrictEqual((await preview.checkRows(0)).rows.map(r => r.place), ['data.csv:3']);
        assert.strictEqual(await preview.checkRows(1), null);
        // Letters selected in the editor, on the text's third line (the book's line 8): told as places of the text.
        editor.selection = new vscode.Selection(7, 2, 7, 11);
        await until('the preview to be told what is selected', () => api.selected(uri) === JSON.stringify({ type: 'selected', line: 4, from: { line: 2, ch: 0 }, to: { line: 2, ch: 9 } }));
        // Outside every text, nothing is.
        editor.selection = new vscode.Selection(0, 3, 0, 3);
        await until('the preview to be told nothing is selected', () => api.selected(uri) === JSON.stringify({ type: 'selected' }));
        // The number pressed in the preview: its quote is selected in the text, where it is in sight.
        preview.select(4, { line: 2, ch: 10 }, { line: 2, ch: 28 });
        await until('the quote to be selected in the text', () => doc.getText(editor.selection) === '{{ count(items) }}');
        assert.strictEqual(editor.selection.start.line, 7);
        // The file grows on the disk: the number it changed is told with what it was (and how many rows the table
        // had), until the reader says they have looked (DESIGN.md §11.478).
        assert.strictEqual(sent.changed ?? null, null);
        fs.appendFileSync(path.join(place, 'data.csv'), 'c,tool,40\n');
        const grown = await until('what the data changed to be told', () => { const b = api.shown(uri); return b && b.changed && b; });
        assert.deepStrictEqual(grown.changed.list.map(c => [c.kind, c.name, c.was, c.now]), [['table', 'items', '2', '3'], ['quote', '{{ count(items) }}', '2', '3']]);
        await preview.seen();
        await until('the marks to be taken away', () => { const b = api.shown(uri); return b && !b.changed; });
        // The place of one of those rows, pressed: the file is shown at that line.
        await preview.openPlace('data.csv:3');
        await until('the file to be shown at the line of the place', () => {
            const shownAt = vscode.window.visibleTextEditors.find(e => e.document.uri.fsPath.endsWith('data.csv'));
            return shownAt && shownAt.selection.start.line === 2;
        });
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
    });


    await step('a table of a book is filtered and sorted in its preview, and the book is not changed', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-look-'));
        const sample = path.join(__dirname, '..', '..', '..', '..', 'samples', 'outline');
        for (const file of fs.readdirSync(sample)) fs.copyFileSync(path.join(sample, file), path.join(place, file));
        const lookDoc = await vscode.workspace.openTextDocument(path.join(place, 'outline.soro'));
        const text = lookDoc.getText();
        await vscode.window.showTextDocument(lookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        const shown = await until('the preview of the book', () => api.preview(lookDoc.uri.toString()));
        const cells = async table => (await shown.rows(0, 50, table)).rows.map(r => r.cells.join('|'));
        await until('the rows of the table', async () => (await cells('売上')).length === 8);
        // 売上 shows 日付, 地域, 担当, 商品, 金額: the filter is of the third of them, the sort of the fifth.
        assert.strictEqual(await shown.filter([{ column: 2, text: '田中' }], '売上'), undefined);
        assert.strictEqual(await shown.sort(4, true, '売上'), undefined);
        await until('the rows of 田中, the largest first', async () => JSON.stringify((await cells('売上')).map(r => r.split('|')[4])) === JSON.stringify(['1,200,000 円', '400,000 円', '400,000 円']));
        const values = await shown.values(1, '売上');
        assert.deepStrictEqual(values.values.map(v => `${v.value} ${v.count}`), ['東京 3']);
        // A condition that cannot be read is said, and the rows stay.
        const refused = await shown.filter([{ column: 2, text: '/(unclosed/' }], '売上');
        assert.ok(refused && refused.bad);
        assert.strictEqual((await cells('売上')).length, 3);
        // The pivot made from the table is of all its rows, and the book's text is as it was.
        assert.strictEqual((await shown.rows(0, 50, '地域別', 1)).rows[0].cells[4], '3,250,000 円');
        assert.strictEqual(lookDoc.getText(), text);
        assert.strictEqual(lookDoc.isDirty, false);
        await shown.filter([], '売上');
        await shown.sort(null, false, '売上');
        await until('every row again', async () => (await cells('売上')).length === 8);
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('★ shows the marked rows alone, those of the marks as they are now, in a table and in an outline (DESIGN.md §11.376)', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-marks-'));
        const file = path.join(place, 'marks.soro');
        fs.writeFileSync(file, 'table m\n  key k\n  col a : text\n  col b : text\n  col v : int\n  - 1, x, p, 1\n  - 2, x, q, 5\n  - 3, y, p, 2\n  - 4, y, q, 7\n  mark where v > 4\n\n'
            + 'pivot g from m\n  rows a, b\n  col 計 = sum(v)\n\nmark 最大 = first(g where 計 = 7)\n');
        const doc = await vscode.workspace.openTextDocument(file);
        await vscode.window.showTextDocument(doc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        const shown = await until('the preview of the book', () => api.preview(doc.uri.toString()));
        const keys = async () => (await shown.rows(0, 50, 'm')).rows.map(r => r.cells[0]).join();
        await until('the rows of the table', async () => await keys() === '1,2,3,4');
        // As the page asks: where the marks are, beside the scroll bar, and then ★ is pressed.
        assert.deepStrictEqual((await shown.markedRows('m')).rows, [1, 3]);
        const answer = await shown.marked(0, 'm', 3);
        assert.ok(answer && answer.said && !answer.said.bad, JSON.stringify(answer));
        assert.strictEqual(answer.row, 1, 'the row selected, the fourth, is the second of the marked ones');
        assert.strictEqual(await keys(), '2,4');
        // The mark changed in the text: the rows shown follow it.
        const at = doc.getText().indexOf('v > 4');
        const edit = new vscode.WorkspaceEdit();
        edit.replace(doc.uri, new vscode.Range(doc.positionAt(at), doc.positionAt(at + 5)), 'v < 3');
        assert.ok(await vscode.workspace.applyEdit(edit));
        await until('the marked rows of the mark as it is now', async () => await keys() === '1,3');
        await shown.marked(null, 'm');
        assert.strictEqual(await keys(), '1,2,3,4');
        await shown.marked(0, 'g');
        await until('the outline with its marked row alone', () => {
            const t = (api.shown(doc.uri.toString()) || { tables: [] }).tables.find(one => one.name === 'g');
            return t && t.filter && t.hollow && t.hollow.join() === '0,1,2';
        });
        await vscode.window.showTextDocument(doc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('what a book masks is not shown by its preview, in the rows or in what a filter chooses from; and the sign is not typed into the file', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-mask-'));
        const csvText = 'id,note\na,password=hunter2hunter2\nb,plain\n';
        fs.writeFileSync(path.join(place, 'items.csv'), csvText);
        fs.writeFileSync(path.join(place, 'items.soro'), 'book\n  mask secrets\ntable items from "items.csv"\n  key id\n');
        const maskDoc = await vscode.workspace.openTextDocument(path.join(place, 'items.soro'));
        await vscode.window.showTextDocument(maskDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        const shown = await until('the preview of the book', () => api.preview(maskDoc.uri.toString()));
        const cells = async () => (await shown.rows(0, 50, 'items')).rows.map(r => r.cells.join('|'));
        await until('the rows of the table', async () => JSON.stringify(await cells()) === JSON.stringify(['a|password= ‹secret›', 'b|plain']));
        assert.ok(!JSON.stringify(api.shown(maskDoc.uri.toString())).includes('hunter2'), 'the book the page was given shows the secret');
        const values = (await shown.values(1, 'items')).values;
        assert.deepStrictEqual(values.map(v => v.shown || v.value).sort(), ['password= ‹secret›', 'plain']);
        // Chosen, the value itself is what is asked for.
        const secret = values.find(v => v.shown).value;
        assert.strictEqual(await shown.filter([{ column: 1, text: '', values: [secret] }], 'items'), undefined);
        assert.deepStrictEqual(await cells(), ['a|password= ‹secret›']);
        await shown.filter([], 'items');
        const refused = await shown.set(0, 1, 'password= ‹secret›', 'items');
        assert.ok(refused && refused.bad, `the sign was written: ${JSON.stringify(refused)}`);
        assert.strictEqual(fs.readFileSync(path.join(place, 'items.csv'), 'utf8'), csvText);
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('a pivot is put together otherwise from its preview: the lines of the book are written anew, as a step Undo takes back', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-fields-'));
        const sample = path.join(__dirname, '..', '..', '..', '..', 'samples', 'outline');
        for (const file of fs.readdirSync(sample)) fs.copyFileSync(path.join(sample, file), path.join(place, file));
        const fieldsDoc = await vscode.workspace.openTextDocument(path.join(place, 'outline.soro'));
        const before = fieldsDoc.getText();
        await vscode.window.showTextDocument(fieldsDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        const shown = await until('the preview of the book', () => api.preview(fieldsDoc.uri.toString()));
        // What the pivot is made of, and the columns to choose from: all of the table's, also those it does not show.
        const fields = await until('what the pivot is made of', async () => { const f = await shown.fields('地域別'); return f && f.rows.length === 2 && f; });
        assert.deepStrictEqual([fields.rows, fields.cols, fields.function, fields.column], [['地域', '担当'], '月', 'sum', '金額']);
        assert.ok(fields.columns.some(c => c.name === '原価' && c.number), 'a column the table does not show can be chosen');
        // By 商品 alone, 担当 across, the largest 原価: written into the pivot's lines, and the preview follows.
        // (The book's check that the pivot's total is the table's was of a sum: it is taken out, and that is said.)
        const said = await shown.setPivot('地域別', ['商品'], '担当', 'max', '原価');
        assert.ok(said && !said.bad && said.message.includes('taken out'), JSON.stringify(said));
        const text = await until('the lines of the book to be written', () => fieldsDoc.getText() !== before && fieldsDoc.getText());
        assert.ok(!text.includes('check sum(地域別.計)'), text);
        assert.ok(/pivot 地域別 from 売上\r?\n  rows 商品\r?\n  across 担当\r?\n  cell max\(原価\)\r?\n  col 計 = max\(原価\)/.test(text), text);
        const rows = await until('the pivot as it is now', async () => { const a = await shown.rows(0, 50, '地域別'); return a && a.rows.length === 2 && a.rows[0].cells[0] === '保守' && a; });
        assert.strictEqual(rows.rows[0].cells.length, 7);        // 商品, a column for each of the four 担当, 計, 粗利
        // What cannot be made is said, and the book is as it was.
        const refused = await shown.setPivot('地域別', ['商品'], '商品', null, null);
        assert.ok(refused && refused.bad);
        assert.strictEqual(fieldsDoc.getText(), text);
        // Undo in the book's editor takes the change back, in one step.
        await vscode.window.showTextDocument(fieldsDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('undo');
        await until('the book as it was', () => fieldsDoc.getText() === before);
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('a solve is solved from the editor: the values found are written into their lines, and Undo takes them back', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-solve-'));
        const text = 'value price = 100\nvalue sold = 50\nvalue profit = price * sold - 8000\n\nsolve even\n  vary price\n  subject to profit = 0\n';
        fs.writeFileSync(path.join(place, 'plan.soro'), text);
        const doc = await vscode.workspace.openTextDocument(path.join(place, 'plan.soro'));
        await vscode.window.showTextDocument(doc, vscode.ViewColumn.One);
        await new Promise(resolve => setTimeout(resolve, 600));
        const report = await vscode.commands.executeCommand('soro.solve', doc.uri.toString(), 'even');
        assert.ok(/solve even: found/.test(report) && /price = 160 {3}\(was 100\)/.test(report), report);
        assert.strictEqual(doc.getText().replace(/\r\n/g, '\n'), text.replace('value price = 100', 'value price = 160'));
        await vscode.commands.executeCommand('undo');
        assert.strictEqual(doc.getText().replace(/\r\n/g, '\n'), text);
        await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');
    });


    await step('a chart in front is exported as a picture beside its book: PNG and SVG, standing by themselves', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-picture-'));
        fs.writeFileSync(path.join(place, 'items.csv'), 'id,price,cost\na,100,60\nb,200,150\nc,150,90\n');
        fs.writeFileSync(path.join(place, 'shown.soro'), 'table items from "items.csv"\n  key id\nchart prices from items\n  kind bar\n  y price, cost\n  colors ocean\nchart shares from items\n  kind pie\n  y price\n');
        const uri = vscode.Uri.file(path.join(place, 'shown.soro'));
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(uri), vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview', uri);
        // (Laid out as the book opens, its preview comes a moment after: it is waited for. DESIGN.md §11.76.)
        await (await until('the preview of the book', () => api.preview(uri.toString()))).ready();
        await new Promise(resolve => setTimeout(resolve, 1500));
        for (const [chart, mustHave] of [['prices', ['prices', 'price', 'cost']], ['shares', ['shares', '33.3%', 'Σ']]]) {
            await vscode.commands.executeCommand('soro.showTable', uri.toString(), chart);
            await new Promise(resolve => setTimeout(resolve, 900));
            const svg = await vscode.commands.executeCommand('soro.export', undefined, 'svg');
            assert.strictEqual(svg.toLowerCase(), path.join(place, `shown.${chart}.svg`).toLowerCase());
            const text = fs.readFileSync(svg, 'utf8');
            assert.ok(text.startsWith('<?xml') && text.includes('<svg') && !text.includes('class='), 'a picture that needs no style sheet');
            assert.ok(!text.includes('var(--'), 'every color written out');
            for (const word of mustHave) assert.ok(text.includes(word), `the picture says "${word}"`);
            const png = await vscode.commands.executeCommand('soro.export', undefined, 'png');
            const bytes = fs.readFileSync(png);
            assert.deepStrictEqual([...bytes.subarray(0, 8)], [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], 'a PNG file');
            assert.ok(bytes.length > 3000, `a picture with something in it (${bytes.length} bytes)`);
            // (To look at what was made: SORO_E2E_KEEP names a folder the pictures are copied to.)
            if (process.env.SORO_E2E_KEEP) for (const made of [svg, png]) fs.copyFileSync(made, path.join(process.env.SORO_E2E_KEEP, path.basename(made)));
            // (Its ground is the set's own, whatever the editor's: ocean's is light.)
            if (chart === 'prices') assert.ok(/fill="rgb\(241, 245, 248\)"/.test(text), 'on the ground of its colors');
        }
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });

    await step('a page that quotes a chart is exported as Markdown with the chart as a picture beside it', async () => {
        // (Drawn by the server, as soro-mcp draws it, not by the preview: the same picture whichever way the page is
        // written. Here it is seen that the server as the extension runs it has what draws. DESIGN.md §11.179.)
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-page-'));
        fs.writeFileSync(path.join(place, 'items.csv'), 'id,price\na,100\nb,200\nc,150\n');
        fs.writeFileSync(path.join(place, 'told.soro'), 'table items from "items.csv"\n  key id\nchart prices from items\n  kind bar\n  y price\npage report\n  Sum: {{ sum(items.price) }}\n\n  {{ prices }}\n');
        const uri = vscode.Uri.file(path.join(place, 'told.soro'));
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(uri), vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview', uri);
        await (await until('the preview of the book', () => api.preview(uri.toString()))).ready();
        await new Promise(resolve => setTimeout(resolve, 1500));
        const written = await vscode.commands.executeCommand('soro.export', undefined, 'md', 'report');
        assert.strictEqual(written.toLowerCase(), path.join(place, 'told-report.md').toLowerCase());
        const text = fs.readFileSync(written, 'utf8');
        assert.ok(text.includes('Sum: 450'), 'what the page quotes is put in');
        assert.ok(text.includes('![prices](told-report.files/prices.png)'), `the page shows the picture: ${text}`);
        assert.ok(text.includes('| id | price |') && !text.includes('**chart: prices**'), 'and its numbers stay under it, without the line that says it is a chart');
        const png = fs.readFileSync(path.join(place, 'told-report.files', 'prices.png'));
        assert.deepStrictEqual([...png.subarray(0, 8)], [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], 'a PNG file');
        assert.ok(png.length > 3000, `a picture with something in it (${png.length} bytes)`);
        const svg = fs.readFileSync(path.join(place, 'told-report.files', 'prices.svg'), 'utf8');
        assert.ok(svg.includes('<svg') && svg.includes('prices'), 'and an SVG of it');
        if (process.env.SORO_E2E_KEEP) fs.copyFileSync(path.join(place, 'told-report.files', 'prices.png'), path.join(process.env.SORO_E2E_KEEP, 'told-report.prices.png'));
        // The same page as one HTML file, its chart drawn in it, and as a PDF printed by a browser of the machine
        // (DESIGN.md §11.204).
        const html = await vscode.commands.executeCommand('soro.export', undefined, 'html', 'report');
        assert.strictEqual(html.toLowerCase(), path.join(place, 'told-report.html').toLowerCase());
        const page = fs.readFileSync(html, 'utf8');
        assert.ok(page.includes('Sum: 450') && page.includes('<figure role="img" aria-label="prices"><svg'), `the page with its chart in it: ${page.slice(0, 400)}`);
        const pdf = await vscode.commands.executeCommand('soro.export', undefined, 'pdf', 'report');
        assert.strictEqual(pdf.toLowerCase(), path.join(place, 'told-report.pdf').toLowerCase());
        assert.strictEqual(fs.readFileSync(pdf).subarray(0, 4).toString('ascii'), '%PDF', 'a PDF file');
        // (And a Word document, made by the server itself: a zip, its chart a picture in it. DESIGN.md §11.251.)
        const docx = await vscode.commands.executeCommand('soro.export', undefined, 'docx', 'report');
        assert.strictEqual(docx.toLowerCase(), path.join(place, 'told-report.docx').toLowerCase());
        const word = fs.readFileSync(docx);
        assert.strictEqual(word.subarray(0, 2).toString('ascii'), 'PK', 'a zip');
        assert.ok(word.includes('word/document.xml') && word.includes('word/media/chart1.png'), 'the document and the picture of its chart');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });


    await step('typed in a book: on the first line of a chart or its kind line, the kind is turned to the one before and the one after, and stays at the ends', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-kind-'));
        fs.writeFileSync(path.join(place, 'items.csv'), 'id,price\na,100\nb,200\n');
        // (A chart that says no kind: bars. DESIGN.md §11.96.)
        fs.writeFileSync(path.join(place, 'kinds.soro'), 'table items from "items.csv"\n  key id\nchart prices from items\n  y price\n');
        const doc = await vscode.workspace.openTextDocument(path.join(place, 'kinds.soro'));
        const editor = await vscode.window.showTextDocument(doc, vscode.ViewColumn.One);
        const kindLine = () => doc.lineAt(3).text;
        const press = async (command, line = 3) => {
            editor.selection = new vscode.Selection(line, 4, line, 4);
            await vscode.commands.executeCommand(command);
            await new Promise(resolve => setTimeout(resolve, 300));
        };
        // On the first line: its `kind` line is put under it. The kinds in their order: bar, barh, stack, hist, line, area, scatter, pie.
        await press('soro.chartKindAfter', 2);
        assert.strictEqual(kindLine(), '  kind barh');
        assert.strictEqual(editor.selection.active.line, 2, 'the cursor stays on the line, to press again');
        // On the `kind` line: the kind alone is written over.
        for (const kind of ['stack', 'hist', 'line', 'area', 'scatter', 'pie']) {
            await press('soro.chartKindAfter');
            assert.strictEqual(kindLine(), `  kind ${kind}`);
            assert.strictEqual(editor.selection.active.line, 3);
        }
        // The last kind: it stays. And back; the first stays too.
        await press('soro.chartKindAfter');
        assert.strictEqual(kindLine(), '  kind pie');
        for (const kind of ['scatter', 'area', 'line', 'hist', 'stack', 'barh', 'bar', 'bar']) {
            await press('soro.chartKindBefore');
            assert.strictEqual(kindLine(), `  kind ${kind}`);
        }
        // On a `colors` line: the set after, the name alone written over; on a `style` line its own sets.
        await editor.edit(edit => edit.insert(new vscode.Position(5, 0), '  colors standard\n  style soft\n'));
        await new Promise(resolve => setTimeout(resolve, 400));
        await press('soro.chartKindAfter', 5);
        assert.strictEqual(doc.lineAt(5).text, '  colors paper');
        await press('soro.chartKindBefore', 5);
        await press('soro.chartKindBefore', 5);
        assert.strictEqual(doc.lineAt(5).text, '  colors standard');
        await press('soro.chartKindAfter', 6);
        assert.strictEqual(doc.lineAt(6).text, '  style sharp');
        await editor.edit(edit => edit.delete(new vscode.Range(5, 0, 7, 0)));
        // On another line nothing is turned.
        await press('soro.chartKindAfter', 4);
        assert.strictEqual(doc.getText().replace(/\r\n/g, '\n'), 'table items from "items.csv"\n  key id\nchart prices from items\n  kind bar\n  y price\n');
        await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');
    });


    await step('typed in a book: Enter after a table and after a column starts the next line indented, and the words and the columns are offered', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-type-'));
        fs.writeFileSync(path.join(place, 'items.csv'), 'id,price,note\na,100,x\nb,200,y\n');
        fs.writeFileSync(path.join(place, 'typed.soro'), 'table items from "items.csv"');
        const typedDoc = await vscode.workspace.openTextDocument(path.join(place, 'typed.soro'));
        const editor = await vscode.window.showTextDocument(typedDoc, vscode.ViewColumn.One);
        const end = () => { const last = typedDoc.lineAt(typedDoc.lineCount - 1); editor.selection = new vscode.Selection(last.range.end, last.range.end); };
        const type = async text => { end(); await vscode.commands.executeCommand('type', { text }); };
        // Enter after the table's line: the next line starts indented. After a column's line: indented as it is.
        await type('\n');
        assert.strictEqual(typedDoc.getText().replace(/\r\n/g, '\n'), 'table items from "items.csv"\n  ');
        await type('col price : int');
        await type('\n');
        assert.strictEqual(typedDoc.getText().replace(/\r\n/g, '\n'), 'table items from "items.csv"\n  col price : int\n  ');
        // At the start of the line: the words a line of a table starts with, in the order of the alphabet.
        // (Ours: not the words VS Code offers of itself from the text, which are of the kind Text.)
        const label = i => typeof i.label === 'string' ? i.label : i.label.label;
        const offered = async () => {
            end();
            const list = await vscode.commands.executeCommand('vscode.executeCompletionItemProvider', typedDoc.uri, editor.selection.active);
            return list.items.filter(i => i.kind !== vscode.CompletionItemKind.Text && i.sortText === label(i).toLowerCase()).sort((a, b) => a.sortText < b.sortText ? -1 : a.sortText > b.sortText ? 1 : 0);
        };
        const words = await until('the words of a table to be offered', async () => { const w = await offered(); return w.length >= 9 && w; });
        assert.deepStrictEqual(words.slice(0, 4).map(label), ['about', 'check', 'col', 'day']);
        assert.ok(words.some(w => label(w) === 'key'));
        // `col` is put in with a blank, and asks for the list again: the columns that have no line of their own yet.
        const col = words.find(w => label(w) === 'col');
        assert.strictEqual(col.insertText, 'col ');
        assert.strictEqual(col.command && col.command.command, 'editor.action.triggerSuggest');
        await type('col ');
        const columns = await until('the columns to be offered after `col `', async () => { const c = await offered(); return c.length > 0 && c; });
        assert.deepStrictEqual(columns.map(label), ['id', 'name = …', 'note']);
        // A text (`about`) is offered with the words: taken, its text begun under it, two spaces further in.
        await type('id\n');
        const text = words.find(w => label(w) === 'about');
        assert.ok(text, 'a text is offered among the words of a table');
        // (Its text begun: a line that quotes the book. No heading under a table: its name stands over its text already.)
        assert.match(text.insertText.value, /^about\n  [^#\n]*\{\{ \$\{2:[^}]+\} \}\}\$0$/);
        // After the comma of a `from`: the other file beside the book, put in with a blank and its quotes; the folder
        // to go into, and the one above. (Through VS Code's own client: a list it cannot read is "No suggestions".)
        const whole = text => editor.edit(e => e.replace(new vscode.Range(0, 0, typedDoc.lineCount, 0), text));
        // (In the list VS Code itself shows, typed as a hand types it: the comma, and the one thing offered taken. With
        // no other file beside the book, that is the folder above. The user saw "No suggestions" there, 2026-12-26:
        // every item said `textEdit: null`, which VS Code's client fails on.)
        await whole('table items from "items.csv"');
        await type(',');
        await new Promise(r => setTimeout(r, 3000));
        await vscode.commands.executeCommand('acceptSelectedSuggestion');
        await new Promise(r => setTimeout(r, 500));
        assert.strictEqual(typedDoc.getText(), 'table items from "items.csv", "../');
        fs.writeFileSync(path.join(place, 'more.csv'), 'id\n1\n');
        fs.mkdirSync(path.join(place, 'sub'));
        await whole('table items from "items.csv",');
        const files = await until('the files to be offered after the comma of a `from`', async () => { const f = await offered(); return f.length > 0 && f; });
        assert.deepStrictEqual(files.map(label), ['../', 'more.csv', 'sub/']);
        assert.strictEqual(files.find(f => label(f) === 'more.csv').insertText, ' "more.csv"');
        // Within a folder gone into, the folder above takes the folder away: `"sub/` is `"` again, not `"sub/../`.
        await whole('table items from "sub/');
        const up = await until('the folder above to be offered within a folder', async () => (await offered()).find(i => label(i) === '../'));
        const taken = up.range && (up.range.replacing || up.range);
        assert.ok(taken, 'the folder above says what it takes the place of');
        assert.strictEqual(typedDoc.getText(taken), 'sub/');
        assert.strictEqual(typeof up.insertText === 'string' ? up.insertText : up.insertText.value, '');
        // And the book's own folder, chosen after `"../`, takes the `../` away: the path is empty again, not `"../NAME/`.
        await whole('table items from "../');
        const back = await until('the folder of the book to be offered above it', async () => (await offered()).find(i => label(i) === path.basename(place) + '/'));
        assert.strictEqual(typedDoc.getText(back.range && (back.range.replacing || back.range)), '../');
        assert.strictEqual(typeof back.insertText === 'string' ? back.insertText : back.insertText.value, '');
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('the shade of every other row is chosen, kept as a setting, and told to the grids that are open', async () => {
        // With no grid in view (a text editor alone): it is the setting that is chosen, the shade of every grid without its own.
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        // (The book opened opens its preview, in a pane of its own, a moment after: it is closed, for the text to be alone.)
        const previewOfBook = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview' && t.input.uri.toString() === bookDoc.uri.toString());
        // (It is laid out as it was opened a step before, perhaps still: a moment, and then what is there is closed.)
        await new Promise(r => setTimeout(r, 2000));
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await until('the preview the book opens', previewOfBook);
        // (And the grid of its CSV file below it, a moment after: DESIGN.md §11.76.)
        // (Closed until none comes again: what is laid out may come after the first is closed.)
        const grids = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => t.input instanceof vscode.TabInputCustom);
        for (let round = 0; round < 10; round++) {
            await new Promise(r => setTimeout(r, 1000));
            if (grids().length === 0) break;
            for (const tab of grids()) await vscode.window.tabGroups.close(tab);
        }
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        assert.deepStrictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'violet'), { grid: false, value: 'violet' });
        assert.strictEqual(vscode.workspace.getConfiguration('soro').get('stripes'), 'violet');
        assert.strictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'nothing there is'), undefined);      // not one of them: as it was
        assert.strictEqual(vscode.workspace.getConfiguration('soro').get('stripes'), 'violet');
        assert.deepStrictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'gray'), { grid: false, value: 'gray' });
        // With a grid in front: that grid gets a shade of its own, and the setting stays; taken away, the setting's again.
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-shade-'));
        fs.writeFileSync(path.join(place, 'one.csv'), 'a,b\n1,2\n3,4\n');
        const uri = vscode.Uri.file(path.join(place, 'one.csv'));
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        await until('the grid of the file', () => api.editor(uri.toString()));
        await until('the grid to be the tab in front', () => { const tab = vscode.window.tabGroups.activeTabGroup.activeTab; return tab && tab.input instanceof vscode.TabInputCustom && tab.input.uri.toString() === uri.toString(); });
        await new Promise(r => setTimeout(r, 300));
        assert.deepStrictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'blue'), { grid: true, value: 'blue' });
        assert.strictEqual(vscode.workspace.getConfiguration('soro').get('stripes'), 'gray');
        assert.deepStrictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'default'), { grid: true, value: 'default' });
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.workspace.getConfiguration('soro').update('stripes', undefined, vscode.ConfigurationTarget.Global);
        // In a book's preview the shade is the table's, and is written into the book: a `stripes` line of the table in front.
        await vscode.commands.executeCommand('soro.openPreview');
        const preview = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.preview'
            && t.input.uri.toString() === bookDoc.uri.toString());
        const group = (await until('the preview of the book, in front of its pane', () => { const tab = preview(); return tab && tab.isActive && tab; })).group.viewColumn;
        await vscode.commands.executeCommand(['workbench.action.focusFirstEditorGroup', 'workbench.action.focusSecondEditorGroup', 'workbench.action.focusThirdEditorGroup'][group - 1]);
        await until('the preview to be the tab in front', () => { const tab = vscode.window.tabGroups.activeTabGroup.activeTab; return tab && tab.input instanceof vscode.TabInputCustom && tab.input.viewType === 'soro.preview' && tab.input.uri.toString() === bookDoc.uri.toString(); });
        // (Opened afresh, it has a table in front once it has drawn the book.)
        await (await until('the preview of the book', () => api.preview(bookDoc.uri.toString()))).ready();
        await until('a table of the book in front', () => { const b = api.shown(bookDoc.uri.toString()); return b && b.tables && b.tables.length > 0; });
        await new Promise(r => setTimeout(r, 600));
        const before = bookDoc.getText();
        assert.deepStrictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'green'), { grid: true, book: true, value: 'green' });
        await until('the line of the book to be written', () => /\n  stripes green\r?\n/.test(bookDoc.getText()));
        assert.strictEqual(vscode.workspace.getConfiguration('soro').get('stripes'), 'gray');
        await until('the preview to have the table with its shade', async () => { const said = await vscode.commands.executeCommand('soro.chooseStripes', 'default'); return said && said.book; });
        await until('the line to be gone', () => bookDoc.getText() === before);
        // With the keys in the text of the book and its preview in view beside it (a reader writes at the left and looks at
        // the right): it is the table in front of that preview, not the setting, that the shade is chosen for.
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await new Promise(r => setTimeout(r, 300));
        assert.deepStrictEqual(await vscode.commands.executeCommand('soro.chooseStripes', 'orange'), { grid: true, book: true, value: 'orange' });
        await until('the line of the book to be written from its text', () => /\n  stripes orange\r?\n/.test(bookDoc.getText()));
        assert.strictEqual(vscode.workspace.getConfiguration('soro').get('stripes'), 'gray');
        await until('the preview to have the table with its shade', async () => { const said = await vscode.commands.executeCommand('soro.chooseStripes', 'default'); return said && said.book; });
        await until('the line to be gone again', () => bookDoc.getText() === before);
        await vscode.commands.executeCommand(['workbench.action.focusFirstEditorGroup', 'workbench.action.focusSecondEditorGroup', 'workbench.action.focusThirdEditorGroup'][group - 1]);
        await new Promise(r => setTimeout(r, 300));
        // As a reader does it: the button of the tab hands the file over, and the shade is chosen from the list that opens (the second: blue).
        const pressed = vscode.commands.executeCommand('soro.chooseStripes', bookDoc.uri);
        await new Promise(r => setTimeout(r, 700));
        await vscode.commands.executeCommand('workbench.action.quickOpenSelectNext');
        await vscode.commands.executeCommand('workbench.action.acceptSelectedQuickOpenItem');
        assert.deepStrictEqual(await pressed, { grid: true, book: true, value: 'blue' });
        await until('the line of the book to say blue', () => /\n  stripes blue\r?\n/.test(bookDoc.getText()));
        await vscode.commands.executeCommand('soro.chooseStripes', 'default');
        await until('the line to be gone once more', () => bookDoc.getText() === before);
        // With the keys in another pane (the book's text): the button of the preview's tab still means the preview, by the file it hands over.
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        const elsewhere = vscode.commands.executeCommand('soro.chooseStripes', bookDoc.uri);
        await new Promise(r => setTimeout(r, 700));
        await vscode.commands.executeCommand('workbench.action.quickOpenSelectNext');
        await vscode.commands.executeCommand('workbench.action.acceptSelectedQuickOpenItem');
        assert.deepStrictEqual(await elsewhere, { grid: true, book: true, value: 'blue' });
        await until('the line of the book to say blue, chosen with the keys elsewhere', () => /\n  stripes blue\r?\n/.test(bookDoc.getText()));
        assert.strictEqual(vscode.workspace.getConfiguration('soro').get('stripes'), 'gray', 'the setting is not what was chosen');
        await vscode.commands.executeCommand('undo');
        await until('the line taken back', () => bookDoc.getText() === before);
        // On a pivot's tab, and on a chart's: what cannot have stripes is said at the press, and no list opens to choose from.
        const tabs = api.preview(bookDoc.uri.toString());
        for (const name of ['損益', 'a chart that is not a table']) {
            tabs.tab(name);
            const said = await Promise.race([vscode.commands.executeCommand('soro.chooseStripes', bookDoc.uri), new Promise(r => setTimeout(() => r('a list opened and waits'), 3000))]);
            assert.deepStrictEqual(said, { grid: true, book: true, value: undefined }, name);
        }
        assert.strictEqual(bookDoc.getText(), before);
        tabs.tab('科目表');
        await until('the line to be gone again', () => bookDoc.getText() === before);
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('a CSV file is written as an Excel workbook beside it, as it stands in its grid', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-xlsx-'));
        fs.writeFileSync(path.join(place, 'orders.csv'), 'shop,amount\na,100\nb,200\n');
        const uri = vscode.Uri.file(path.join(place, 'orders.csv'));
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid of the file', () => api.editor(uri.toString()));
        // A cell typed and not saved is in the workbook: it is the file as the grid has it.
        await grid.set(0, 1, '777');
        const written = await vscode.commands.executeCommand('soro.exportXlsx', uri);
        assert.strictEqual(written.toLowerCase(), path.join(place, 'orders.xlsx').toLowerCase());
        const bytes = fs.readFileSync(written);
        assert.ok(bytes.length > 1000 && bytes[0] === 0x50 && bytes[1] === 0x4b, 'the workbook is a zip file');
        assert.strictEqual(fs.readFileSync(uri.fsPath, 'utf8'), 'shop,amount\na,100\nb,200\n', 'the file itself is not saved by the export');
        await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('a grid and a preview are split as any editor: two panes on the same file, each asking for its own rows', async () => {
        const tabsOf = (uri, viewType) => vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === viewType && t.input.uri.toString() === uri.toString());
        const inFront = async (uri, viewType) => {
            const tab = await until('the tab to be there', () => tabsOf(uri, viewType)[0]);
            await vscode.commands.executeCommand(['workbench.action.focusFirstEditorGroup', 'workbench.action.focusSecondEditorGroup', 'workbench.action.focusThirdEditorGroup', 'workbench.action.focusFourthEditorGroup'][tab.group.viewColumn - 1]);
            await until('the tab to be in front', () => { const now = vscode.window.tabGroups.activeTabGroup.activeTab; return now && now.input instanceof vscode.TabInputCustom && now.input.uri.toString() === uri.toString(); });
        };
        // A CSV file's grid.
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-split-'));
        fs.writeFileSync(path.join(place, 'two.csv'), 'a,b\n1,2\n3,4\n');
        const uri = vscode.Uri.file(path.join(place, 'two.csv'));
        await vscode.commands.executeCommand('vscode.open', uri, { viewColumn: vscode.ViewColumn.One });
        const grid = await until('the grid of the file', () => api.editor(uri.toString()));
        await inFront(uri, 'soro.sheet');
        await vscode.commands.executeCommand('workbench.action.splitEditor');
        await until('two grids of the file', () => tabsOf(uri, 'soro.sheet').length === 2);
        // A cell typed in one is in the file both show.
        await grid.set(0, 0, '9');
        assert.deepStrictEqual((await grid.rows(0, 5)).rows.map(r => r.cells.join('|')), ['9|2', '3|4']);
        await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor');
        await until('one grid closed, with its changes let go', () => tabsOf(uri, 'soro.sheet').length <= 1);
        for (const tab of tabsOf(uri, 'soro.sheet')) await vscode.window.tabGroups.close(tab);

        // A book's preview.
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        // To open the preview of a book that has one shows that one: it is not opened once more.
        await new Promise(r => setTimeout(r, 500));
        assert.strictEqual(tabsOf(bookDoc.uri, 'soro.preview').length, 1, 'the book has one preview');
        await inFront(bookDoc.uri, 'soro.preview');
        await vscode.commands.executeCommand('workbench.action.splitEditor');
        await until('two previews of the book', () => tabsOf(bookDoc.uri, 'soro.preview').length === 2);
        // Both show the book: the one made last answers for its rows.
        const second = await until('the second preview', () => api.handlers().book);
        const rows = await until('the rows of the pivot in the second preview', async () => { const a = await second.rows(0, 50, '損益'); return a && a.rows.length === 2 && a; });
        assert.strictEqual(rows.rows[0].cells[0], '2027-01');
        const twice = tabsOf(bookDoc.uri, 'soro.preview');
        await vscode.window.tabGroups.close(twice[1]);
        await until('one preview again', () => tabsOf(bookDoc.uri, 'soro.preview').length === 1);
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
    });

    await step('a CSV file of a book, in no folder that is open, is followed when another program writes it', async () => {
        // A book and its data in a folder of their own; the CSV file is open in no editor.
        const far = fs.mkdtempSync(path.join(scratch, 'soro-e2e-far-'));
        fs.writeFileSync(path.join(far, 'n.csv'), 'id,n\na,1\nb,2\n');
        fs.writeFileSync(path.join(far, 'far.soro'), 'book "far"\n\ntable t from "n.csv"\n  key id\n  col n : int\n\ncheck sum(t.n) = 3\n');
        const farDoc = await vscode.workspace.openTextDocument(path.join(far, 'far.soro'));
        await vscode.window.showTextDocument(farDoc, vscode.ViewColumn.One);
        const errors = () => vscode.languages.getDiagnostics(farDoc.uri).filter(d => d.severity === vscode.DiagnosticSeverity.Error);
        await new Promise(r => setTimeout(r, 1500));            // the book is calculated, and its folder is watched
        assert.deepStrictEqual(errors().map(d => d.message), []);
        // Another program writes on at the end of the file: the check of the book no longer holds.
        fs.appendFileSync(path.join(far, 'n.csv'), 'c,4\n');
        await until('the check of the book to fail after the file was written by another program', () => errors().length > 0);
        // And a file that is written whole again is read again.
        fs.writeFileSync(path.join(far, 'n.csv'), 'id,n\na,3\n');
        await until('the check of the book to hold again', () => errors().length === 0);
        await vscode.commands.executeCommand('workbench.action.closeActiveEditor');
    });

    await step('File > New File… has a book of Soro: made beside the file that is chosen for it, a CSV file or a log', async () => {
        const manifest = vscode.extensions.getExtension('yotsuda.soro').packageJSON;
        assert.deepStrictEqual(manifest.contributes.menus['file/newFile'], [{ command: 'soro.newBook', group: 'file' }]);
        // (The file is chosen in a dialog; here it is handed over.) A CSV file: a pivot chosen from its columns.
        const csvPath = path.join(dir, 'newbook.csv');
        fs.writeFileSync(csvPath, 'id,kind,amount\n1,tool,300\n2,server,1200\n3,tool,150\n4,server,800\n');
        const said = await vscode.commands.executeCommand('soro.newBook', vscode.Uri.file(csvPath));
        assert.ok(said && !said.bad, 'a book with a pivot must be made for a file with a column to group by');
        // (Made, not written: open unsaved, to be saved beside the file. Closed unsaved, nothing is left. DESIGN.md §11.482.)
        const unsavedAt = file => vscode.workspace.textDocuments.find(d => d.uri.scheme === 'untitled' && !d.isClosed && d.uri.fsPath.toLowerCase() === file.toLowerCase());
        const discard = async doc => { await vscode.window.showTextDocument(doc, vscode.ViewColumn.One); await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor'); };
        const made = path.join(dir, 'newbook.soro');
        const madeDoc = await until('the new book, to be saved beside the CSV file', () => unsavedAt(made));
        assert.match(madeDoc.getText().replace(/\r\n/g, '\n'), /\ntable \S+ from "newbook\.csv"\n[\s\S]*\npivot /);
        assert.strictEqual(vscode.window.activeTextEditor.document.uri.fsPath.toLowerCase(), made.toLowerCase());
        assert.strictEqual(fs.existsSync(made), false);
        await discard(madeDoc);
        // A log of rows of JSON with nothing to group by: the book of the table alone, and it is said why there is no pivot.
        const logPath = path.join(dir, 'newbook_Execution.log');
        fs.writeFileSync(logPath, '10:00:00.0000 Info {"message":"one"}\n10:00:01.0000 Info {"message":"two"}\n');
        const plain = await vscode.commands.executeCommand('soro.newBook', vscode.Uri.file(logPath));
        assert.ok(plain && !plain.bad && /no pivot/.test(plain.message), JSON.stringify(plain));
        const plainDoc = await until('the book of the log', () => unsavedAt(path.join(dir, 'newbook_Execution.soro')));
        assert.match(plainDoc.getText().replace(/\r\n/g, '\n'), /^book "newbook_Execution"\n\nabout\n  [^\n]*No pivot[^\n]*\n\n  [^\n]*\n\ntable newbook_Execution from "newbook_Execution\.log"\n$/);
        await discard(plainDoc);
        // A text of columns at fixed places (no commas, no tabs): the reader says where the columns are (here it is handed
        // over, as the page that asks would say it), and the book says the widths and reads the file by them.
        const fixedPath = path.join(dir, 'stock.txt');
        fs.writeFileSync(fixedPath, '品番    品名            数量\n------  --------------  ----\nA-1001  ボールペン 黒   1200\nB-2001  コピー用紙 A4     85\n');
        const cut = await vscode.commands.executeCommand('soro.newBook', vscode.Uri.file(fixedPath), { widths: [8, 16, 4], header: true });
        assert.ok(cut && !cut.bad);
        const stockDoc = await until('the book of the text', () => unsavedAt(path.join(dir, 'stock.soro')));
        assert.strictEqual(stockDoc.getText().replace(/\r\n/g, '\n'), 'book "stock"\n\ntable stock from "stock.txt"\n  widths 8, 16, 4\n');
        const stockUri = stockDoc.uri.toString();
        const shown = await until('the preview of the book of the text', () => api.preview(stockUri));
        const rows = await until('the rows of the text', async () => { const answer = await shown.rows(0, 10, 'stock'); return answer && answer.rows.length === 2 ? answer.rows : null; });
        assert.deepStrictEqual(rows.map(r => r.cells.join('|')), ['A-1001|ボールペン 黒|1,200', 'B-2001|コピー用紙 A4|85']);
        await discard(stockDoc);
        assert.deepStrictEqual(fs.readdirSync(dir).filter(f => /^(newbook|newbook_Execution|stock)\.soro$/.test(f)), [], 'none of the three was written');
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
    });

    await step('A folder of logs, right-clicked in the explorer, is a book beside it that reads them all (DESIGN.md §11.233)', async () => {
        const manifest = vscode.extensions.getExtension('yotsuda.soro').packageJSON;
        assert.ok(manifest.contributes.menus['explorer/context'].some(m => m.command === 'soro.newFolderBook' && m.when === 'explorerResourceIsFolder || resourceExtname == .zip'));
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-folder-'));
        const logs = path.join(place, 'case-1');
        fs.mkdirSync(logs);
        fs.writeFileSync(path.join(logs, 'app.log'), '2027-03-14 09:58:02.114 [INFO] [t1] start\n2027-03-14 09:58:03.020 [WARN] [t2] slow\n2027-03-14 09:58:04.100 [ERROR] [t1] failed\n');
        fs.writeFileSync(path.join(logs, 'db.csv'), 'at,took\n2027-03-14 09:58:03.100,3.7s\n');
        const said = await vscode.commands.executeCommand('soro.newFolderBook', vscode.Uri.file(logs));
        assert.ok(said && !said.bad, JSON.stringify(said));
        // (Made, not written: open unsaved, to be saved beside the folder. DESIGN.md §11.482.)
        const unsavedAt = file => vscode.workspace.textDocuments.find(d => d.uri.scheme === 'untitled' && !d.isClosed && d.uri.fsPath.toLowerCase() === file.toLowerCase());
        const discard = async doc => { await vscode.window.showTextDocument(doc, vscode.ViewColumn.One); await vscode.commands.executeCommand('workbench.action.revertAndCloseActiveEditor'); };
        const made = path.join(place, 'case-1.soro');
        const madeDoc = await until('the new book, to be saved beside the folder', () => unsavedAt(made));
        const text = madeDoc.getText().replace(/\r\n/g, '\n');
        assert.match(text, /^book "case-1"\n\nfolder "case-1"\n/);
        assert.match(text, /\ntable all from app, db\n/);
        assert.deepStrictEqual(fs.readdirSync(logs).sort(), ['app.log', 'db.csv'], 'nothing is written in the folder');
        assert.strictEqual(vscode.window.activeTextEditor.document.uri.fsPath.toLowerCase(), made.toLowerCase());
        const shown = await until('the preview of the folder\'s book', () => api.preview(madeDoc.uri.toString()));
        await until('the rows of all the logs', async () => { const answer = await shown.rows(0, 10, 'all'); return answer && answer.rows.length === 4 ? answer.rows : null; });
        // Saved: beside the folder, never in it.
        await vscode.window.showTextDocument(madeDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.files.save');
        await until('the book written beside the folder', () => fs.existsSync(made));
        assert.deepStrictEqual(fs.readdirSync(logs).sort(), ['app.log', 'db.csv'], 'nothing is written in the folder');
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        // The zip they came in, right-clicked: the same book, beside the zip, named as the zip is without its extension.
        const zip = path.join(place, 'case-2.zip');
        const { execFileSync } = require('child_process');
        if (process.platform === 'win32') execFileSync('powershell.exe', ['-NoProfile', '-Command', `Compress-Archive -Path '${logs}\\*' -DestinationPath '${zip}'`]);
        else execFileSync('zip', ['-qj', zip, path.join(logs, 'app.log'), path.join(logs, 'db.csv')]);
        const zipped = await vscode.commands.executeCommand('soro.newFolderBook', vscode.Uri.file(zip));
        assert.ok(zipped && !zipped.bad, JSON.stringify(zipped));
        const ofZip = await until('the new book, to be saved beside the zip', () => unsavedAt(path.join(place, 'case-2.soro')));
        assert.match(ofZip.getText().replace(/\r\n/g, '\n'), /^book "case-2"\n\nfolder "case-2\.zip"\n/);
        await discard(ofZip);
        assert.strictEqual(fs.existsSync(path.join(place, 'case-2.soro')), false);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
    });

    await step('The soro command the extension carries is on the PATH of its terminals', async () => {
        const ext = vscode.extensions.getExtension('yotsuda.soro');
        const exe = path.join(ext.extensionPath, 'server', process.platform === 'win32' ? 'soro.exe' : 'soro');
        if (!fs.existsSync(exe)) { console.log('    (skipped: no soro in server/; tools/Package-And-Install.ps1 -NoInstall puts one there)'); return; }
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-cli-'));
        fs.writeFileSync(path.join(place, 'n.csv'), 'id,n\na,1\nb,2\n');
        const out = path.join(place, 'out.txt');
        // A terminal of its own shell, given the command: no prompt to wait for. VS Code puts the extension's PATH on it.
        const terminal = process.platform === 'win32'
            ? vscode.window.createTerminal({ name: 'soro e2e', cwd: place, shellPath: process.env.ComSpec || 'cmd.exe', shellArgs: ['/d', '/c', 'soro inspect n.csv > out.txt 2>&1'] })
            : vscode.window.createTerminal({ name: 'soro e2e', cwd: place, shellPath: '/bin/sh', shellArgs: ['-c', 'soro inspect n.csv > out.txt 2>&1'] });
        const said = await until('soro to answer in the terminal', () => fs.existsSync(out) && /\bid\b/.test(fs.readFileSync(out, 'utf8')) ? fs.readFileSync(out, 'utf8') : null);
        assert.match(said, /\bn\b/);
        terminal.dispose();
    });

    await step('F2 on a column renames it in the book, wherever it is named, and in the first line of its CSV file, unsaved', async () => {
        const place = fs.mkdtempSync(path.join(scratch, 'soro-e2e-rename-'));
        const sample = path.join(__dirname, '..', '..', '..', '..', 'samples', 'outline');
        for (const file of fs.readdirSync(sample)) fs.copyFileSync(path.join(sample, file), path.join(place, file));
        const renameDoc = await vscode.workspace.openTextDocument(path.join(place, 'outline.soro'));
        const text = renameDoc.getText(), csvText = fs.readFileSync(path.join(place, 'sales.csv'), 'utf8');
        await vscode.window.showTextDocument(renameDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('soro.openPreview');
        await until('the preview of the book', () => api.shown(renameDoc.uri.toString()));
        await vscode.window.showTextDocument(renameDoc, vscode.ViewColumn.One);
        // On 金額 in `cell sum(金額)` of the pivot: the column of the table the pivot is made from.
        const line = text.split(/\r?\n/).findIndex(l => l.includes('cell sum(金額)'));
        const at = new vscode.Position(line, text.split(/\r?\n/)[line].indexOf('金額') + 1);
        const ready = await until('the name can be renamed', async () => { try { return await vscode.commands.executeCommand('vscode.prepareRename', renameDoc.uri, at); } catch { return null; } });
        assert.ok(ready, 'prepareRename answered nothing');
        const edit = await vscode.commands.executeCommand('vscode.executeDocumentRenameProvider', renameDoc.uri, at, '売上額');
        assert.ok(edit && await vscode.workspace.applyEdit(edit), 'the rename was not made');
        assert.strictEqual(renameDoc.getText(), text.replace(/金額/g, '売上額'));
        // The CSV file, not open, is changed as from the preview: opened in its own grid, its first line changed there,
        // unsaved. The book reads it from there: 売上額 is a column of it, and nothing is said wrong of the book.
        const salesUri = vscode.Uri.file(path.join(place, 'sales.csv'));
        const salesTab = () => vscode.window.tabGroups.all.flatMap(g => g.tabs).find(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.sheet' && t.input.uri.fsPath.toLowerCase() === salesUri.fsPath.toLowerCase());
        await until('the CSV file changed in its grid', () => salesTab() && salesTab().isDirty);
        await until('the book reads 売上額 of the grid', () => {
            const said = JSON.stringify(api.shown(renameDoc.uri.toString()) || {});
            return said.includes('"売上額"') && vscode.languages.getDiagnostics(renameDoc.uri).every(d => d.severity !== vscode.DiagnosticSeverity.Error);
        });
        assert.strictEqual(fs.readFileSync(salesUri.fsPath, 'utf8'), csvText, 'the CSV file was saved');
        // A value: F2 on its name renames it on its line and wherever the book names it.
        fs.writeFileSync(path.join(place, 'values.soro'), 'value total = 3\nvalue twice = total * 2\n\npage p\n  The total is {{ total }}.\n');
        const valuesDoc = await vscode.workspace.openTextDocument(path.join(place, 'values.soro'));
        await vscode.window.showTextDocument(valuesDoc, vscode.ViewColumn.One);
        const onValue = new vscode.Position(0, 8);
        const offered = await until('the value can be renamed', async () => { try { return await vscode.commands.executeCommand('vscode.prepareRename', valuesDoc.uri, onValue); } catch { return null; } });
        assert.strictEqual(offered.placeholder, 'total');
        const valueEdit = await vscode.commands.executeCommand('vscode.executeDocumentRenameProvider', valuesDoc.uri, onValue, 'howMany');
        assert.ok(valueEdit && await vscode.workspace.applyEdit(valueEdit), 'the value was not renamed');
        assert.strictEqual(valuesDoc.getText(), 'value howMany = 3\nvalue twice = howMany * 2\n\npage p\n  The total is {{ howMany }}.\n');
        await vscode.commands.executeCommand('workbench.action.files.revert');
        // Where a name is said (Shift+F12), and the same places marked under the cursor: what F2 would change.
        await until('the book as it was', () => valuesDoc.getText().startsWith('value total = 3'));
        const places = await until('the places the value is said', async () => { const p = await vscode.commands.executeCommand('vscode.executeReferenceProvider', valuesDoc.uri, onValue); return p && p.length === 3 && p; });
        assert.deepStrictEqual(places.map(p => [p.range.start.line, p.range.start.character]).sort((a, b) => a[0] - b[0]), [[0, 6], [1, 14], [4, 18]]);
        const marked = await vscode.commands.executeCommand('vscode.executeDocumentHighlights', valuesDoc.uri, onValue);
        assert.strictEqual(marked.length, 3);
        // A statement written over several lines (a bracket open at the end of a line): the name is renamed where it
        // stands, on the lines the statement goes on over too, and the lines and their comments stay (DESIGN.md §11.503).
        fs.writeFileSync(path.join(place, 'over.soro'), 'value total = 3\nvalue twice = max(   // the larger\n    total * 2,\n    total + 1)\n');
        const overDoc = await vscode.workspace.openTextDocument(path.join(place, 'over.soro'));
        await vscode.window.showTextDocument(overDoc, vscode.ViewColumn.One);
        await until('the value of the book over lines can be renamed', async () => { try { return await vscode.commands.executeCommand('vscode.prepareRename', overDoc.uri, onValue); } catch { return null; } });
        // (Where it is said, asked on a line the statement goes on over: on that line and the others.)
        const overPlaces = await until('the places the value is said over lines', async () => { const p = await vscode.commands.executeCommand('vscode.executeReferenceProvider', overDoc.uri, new vscode.Position(2, 5)); return p && p.length === 3 && p; });
        assert.deepStrictEqual(overPlaces.map(p => [p.range.start.line, p.range.start.character]).sort((a, b) => a[0] - b[0]), [[0, 6], [2, 4], [3, 4]]);
        const overEdit = await vscode.commands.executeCommand('vscode.executeDocumentRenameProvider', overDoc.uri, onValue, 'howMany');
        assert.ok(overEdit && await vscode.workspace.applyEdit(overEdit), 'the value was not renamed in the statement over lines');
        assert.strictEqual(overDoc.getText(), 'value howMany = 3\nvalue twice = max(   // the larger\n    howMany * 2,\n    howMany + 1)\n');
        await vscode.commands.executeCommand('workbench.action.files.revert');
        // The light bulb on the condition of an aggregate: made a subset of its table, and said by its name wherever
        // the book writes the same condition (DESIGN.md §11.484).
        fs.writeFileSync(path.join(place, 'r.csv'), 'id,kind\n1,a\n2,b\n3,a\n');
        fs.writeFileSync(path.join(place, 'subset.soro'), 'table r from "r.csv"\n\nvalue n = count(r where kind = "a")\nvalue m = count(r where kind = "a") + 1\n');
        const subsetDoc = await vscode.workspace.openTextDocument(path.join(place, 'subset.soro'));
        await vscode.window.showTextDocument(subsetDoc, vscode.ViewColumn.One);
        const onCondition = new vscode.Range(2, 26, 2, 26);
        const bulb = await until('the subset to be offered', async () => { const a = await vscode.commands.executeCommand('vscode.executeCodeActionProvider', subsetDoc.uri, onCondition); return a && a.find(one => /subset a where/.test(one.title)); });
        assert.strictEqual(bulb.kind.value, 'refactor.extract');
        assert.ok(await vscode.workspace.applyEdit(bulb.edit), 'the subset was not made');
        assert.strictEqual(subsetDoc.getText(), 'table r from "r.csv"\n  subset a where kind = "a"\n\nvalue n = count(a)\nvalue m = count(a) + 1\n');
        await until('the book calculated with the subset, nothing wrong', () => vscode.languages.getDiagnostics(subsetDoc.uri).length === 0);
        await vscode.commands.executeCommand('workbench.action.files.revert');
        // A condition written out that a subset says already (SR283): its fix says it by the subset's name.
        fs.writeFileSync(path.join(place, 'named.soro'), 'table r from "r.csv"\n  subset a where kind = "a"\n\npivot p from r\n  rows kind\n  col n = count(where kind = "a")\n');
        const namedDoc = await vscode.workspace.openTextDocument(path.join(place, 'named.soro'));
        await vscode.window.showTextDocument(namedDoc, vscode.ViewColumn.One);
        const writtenOut = await until('SR283 on the pivot\'s column', () => vscode.languages.getDiagnostics(namedDoc.uri).find(d => String(d.code && d.code.value || d.code) === 'SR283'));
        assert.strictEqual(writtenOut.range.start.line, 5);
        const fixes = await vscode.commands.executeCommand('vscode.executeCodeActionProvider', namedDoc.uri, writtenOut.range);
        const byName = fixes.find(one => one.title === 'Say it by its name: where a');
        assert.ok(byName && byName.kind.value === 'quickfix', JSON.stringify(fixes.map(one => one.title)));
        assert.ok(await vscode.workspace.applyEdit(byName.edit));
        assert.strictEqual(namedDoc.getText(), 'table r from "r.csv"\n  subset a where kind = "a"\n\npivot p from r\n  rows kind\n  col n = count(where a)\n');
        await until('SR283 said no more', () => !vscode.languages.getDiagnostics(namedDoc.uri).some(d => String(d.code && d.code.value || d.code) === 'SR283'));
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await vscode.window.showTextDocument(renameDoc, vscode.ViewColumn.One);
        // Not a column: refused, and why.
        let said = '';
        try { await vscode.commands.executeCommand('vscode.prepareRename', renameDoc.uri, new vscode.Position(text.split(/\r?\n/).findIndex(l => l.startsWith('table 売上')), 2)); } catch (e) { said = String(e && e.message || e); }
        assert.match(said, /can be renamed here/);
        await vscode.window.showTextDocument(renameDoc, vscode.ViewColumn.One);
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await vscode.commands.executeCommand('vscode.openWith', salesUri, 'soro.sheet', { viewColumn: salesTab().group.viewColumn });
        await vscode.commands.executeCommand('workbench.action.files.revert');
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
    });

    await step('a book opened is laid out: its text on the left, its preview on the right, no file; from a CSV file, that file under the preview', async () => {
        // (DESIGN.md §11.76.)
        const shop = fs.mkdtempSync(path.join(scratch, 'soro-e2e-layout-'));
        fs.writeFileSync(path.join(shop, 'a.csv'), 'k,v\nx,1\ny,2\n');
        fs.writeFileSync(path.join(shop, 'b.csv'), 'k,w\nx,3\n');
        fs.writeFileSync(path.join(shop, 'c-1.csv'), 'k,u\nx,5\n');
        fs.writeFileSync(path.join(shop, 'c-2.csv'), 'k,u\ny,6\n');
        fs.writeFileSync(path.join(shop, 'two.soro'), 'book "two"\n\ntable a from "a.csv"\n\ntable b from "b.csv"\n\ntable c from "c-*.csv"\n');
        const two = vscode.Uri.file(path.join(shop, 'two.soro')), a = vscode.Uri.file(path.join(shop, 'a.csv')), b = vscode.Uri.file(path.join(shop, 'b.csv'));
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.commands.executeCommand('vscode.setEditorLayout', { orientation: 0, groups: [{}] });
        const is = (tab, uri, type) => type ? tab.input instanceof vscode.TabInputCustom && tab.input.viewType === type && tab.input.uri.fsPath.toLowerCase() === uri.fsPath.toLowerCase()
            : tab.input instanceof vscode.TabInputText && tab.input.uri.fsPath.toLowerCase() === uri.fsPath.toLowerCase();
        const laidOut = async (book, file) => {
            const layout = await vscode.commands.executeCommand('vscode.getEditorLayout');
            const groups = vscode.window.tabGroups.all;
            return {
                shape: layout.orientation === 0 && layout.groups.length === 2 && !layout.groups[0].groups && layout.groups[1].groups?.length === 2,
                left: groups[0]?.tabs.some(t => is(t, book) && t.isActive),
                topRight: groups[1]?.tabs.some(t => is(t, book, 'soro.preview') && t.isActive),
                bottomRight: groups[2]?.tabs.some(t => is(t, file, 'soro.sheet') && t.isActive),
                keys: vscode.window.activeTextEditor?.document.uri.fsPath.toLowerCase() === book.fsPath.toLowerCase(),
            };
        };
        const all = { shape: true, left: true, topRight: true, bottomRight: true, keys: true };
        // A book opened: its text and its preview side by side, and no file (the first it reads is no choice of the reader's,
        // and a log is no grid without the book).
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(two), { preview: false });
        const alone = async () => {
            const layout = await vscode.commands.executeCommand('vscode.getEditorLayout'), groups = vscode.window.tabGroups.all;
            return layout.orientation === 0 && layout.groups.length === 2 && !layout.groups[1].groups && groups.length === 2
                && groups[0].tabs.some(t => is(t, two) && t.isActive) && groups[1].tabs.some(t => is(t, two, 'soro.preview') && t.isActive)
                && vscode.window.activeTextEditor?.document.uri.fsPath.toLowerCase() === two.fsPath.toLowerCase() || undefined;
        };
        await until('the book laid out', alone, 20);
        assert.ok(!vscode.window.tabGroups.all.flatMap(g => g.tabs).some(t => t.input instanceof vscode.TabInputCustom && t.input.viewType === 'soro.sheet'), 'no file is opened');
        // From a CSV file in a pane of its own: the same, the file below the preview.
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.commands.executeCommand('vscode.setEditorLayout', { orientation: 0, groups: [{}] });
        await vscode.commands.executeCommand('vscode.open', b, { viewColumn: vscode.ViewColumn.One });
        await until('the grid of b.csv', () => api.editor(b.toString()));
        await vscode.commands.executeCommand('soro.openBook', b);
        await until('the book laid out from b.csv', async () => JSON.stringify(await laidOut(two, b)) === JSON.stringify(all) || undefined, 20);
        assert.strictEqual(vscode.window.tabGroups.all.length, 3);
        // The panes so already, sized by the reader: left as they are. (No pane at its least width: in the small window of
        // the CI's runner, 714 pixels, 0.3 was held at 220, and VS Code itself moved that least width to the other side
        // once editors were opened in them. Soro does not size panes that are so already: shapePanes.)
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.commands.executeCommand('vscode.setEditorLayout', { orientation: 0, groups: [{ size: 0.4 }, { size: 0.6, groups: [{ size: 0.6 }, { size: 0.4 }] }] });
        const sized = JSON.stringify(await vscode.commands.executeCommand('vscode.getEditorLayout'));
        await vscode.commands.executeCommand('soro.placeBook', two, a);
        await until('the book laid out in the panes there', async () => JSON.stringify(await laidOut(two, a)) === JSON.stringify(all) || undefined, 20);
        assert.strictEqual(JSON.stringify(await vscode.commands.executeCommand('vscode.getEditorLayout')), sized);
        // Come to from a file the grid does not open (a book made beside a log): no file opened with it.
        const log = vscode.Uri.file(path.join(shop, 'app.log'));
        fs.writeFileSync(log.fsPath, '2026-12-01 10:00:00 [INFO] up\n');
        await vscode.commands.executeCommand('soro.placeBook', two, log);
        assert.ok(!vscode.window.tabGroups.all.flatMap(g => g.tabs).some(t => t.input instanceof vscode.TabInputCustom && t.input.uri.fsPath.toLowerCase() === log.fsPath.toLowerCase()), 'the log is not opened');
        // The book on the left and a CSV file on the right, its preview closed: the preview's button puts the preview at the
        // top right and the file under it, not over the file (DESIGN.md §11.79).
        await vscode.window.tabGroups.close(vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => t.input instanceof vscode.TabInputCustom));
        await until('the book alone', () => vscode.window.tabGroups.all.length === 1 || undefined);
        await vscode.commands.executeCommand('vscode.open', a, { viewColumn: vscode.ViewColumn.Two, preserveFocus: true });
        await until('the file on the right', () => vscode.window.tabGroups.all.length === 2 && vscode.window.tabGroups.all[1].tabs.some(t => is(t, a, 'soro.sheet')) || undefined);
        await vscode.window.showTextDocument(await vscode.workspace.openTextDocument(two), { viewColumn: vscode.ViewColumn.One, preview: false });
        await vscode.commands.executeCommand('soro.openPreview', two);
        await until('the preview at the top right, the file under it', async () => JSON.stringify(await laidOut(two, a)) === JSON.stringify(all) || undefined, 20)
            .catch(async e => { throw new Error(e.message + ' ' + JSON.stringify(await laidOut(two, a)) + ' ' + vscode.window.tabGroups.all.map(g => g.viewColumn + ':' + g.tabs.map(t => t.label).join(',')).join(' | ')); });
        // (The copy of the file that was on the right is closed once all three are in their panes.)
        await until('the file not left behind the preview', () => vscode.window.tabGroups.all[1].tabs.every(t => !is(t, a, 'soro.sheet')) || undefined);
        // The book on the left, its preview on the right, nothing else: the preview's button opens the data in a pane
        // made under the preview, not beside it (DESIGN.md §11.77).
        await vscode.window.tabGroups.close(vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => is(t, a, 'soro.sheet')));
        await until('two panes', async () => { const l = await vscode.commands.executeCommand('vscode.getEditorLayout'); return vscode.window.tabGroups.all.length === 2 && l.groups.length === 2 && !l.groups[1].groups || undefined; });
        const panel = await until('the preview', () => api.preview(two.toString()));
        assert.strictEqual(await panel.openData(), undefined);
        const under = async () => {
            const layout = await vscode.commands.executeCommand('vscode.getEditorLayout'), groups = vscode.window.tabGroups.all;
            return layout.groups.length === 2 && layout.groups[1].groups?.length === 2 && groups.length === 3
                && groups[1].tabs.some(t => is(t, two, 'soro.preview')) && [a, b].every(f => groups[2].tabs.some(t => is(t, f, 'soro.sheet'))) || undefined;
        };
        // (What the panes hold, for a failure to say.)
        await until('the data under the preview', under, 20).catch(async e => { throw new Error(e.message + ' ' + JSON.stringify(await vscode.commands.executeCommand('vscode.getEditorLayout')) + ' ' + vscode.window.tabGroups.all.map(g => g.viewColumn + ':' + g.tabs.map(t => t.label).join(',')).join(' | ')); });
        // The files the preview's button lists, by the table that reads them, named from the book's folder; one chosen is
        // opened alone, under the preview (DESIGN.md §11.80).
        assert.deepStrictEqual((await panel.dataFiles()).map(g => [g.table, g.files.map(f => f.name)]), [['a', ['a.csv']], ['b', ['b.csv']], ['c', ['c-1.csv', 'c-2.csv']]]);
        await vscode.window.tabGroups.close(vscode.window.tabGroups.all[2].tabs.filter(t => is(t, a, 'soro.sheet')));
        await until('a.csv closed', () => !vscode.window.tabGroups.all.flatMap(g => g.tabs).some(t => is(t, a, 'soro.sheet')) || undefined);
        assert.strictEqual(await panel.openData((await panel.dataFiles())[0].files[0].uri), undefined);
        await until('a.csv chosen, opened under the preview', () => vscode.window.tabGroups.all[2]?.tabs.some(t => is(t, a, 'soro.sheet')) || undefined);
        // A name of a file in the book's text, Ctrl+clicked: opened by the same rule, under the preview (DESIGN.md §11.81).
        await vscode.window.tabGroups.close(vscode.window.tabGroups.all[2].tabs);
        await until('two panes again', () => vscode.window.tabGroups.all.length === 2 || undefined);
        const links = await vscode.commands.executeCommand('vscode.executeLinkProvider', two);
        const twoText = (await vscode.workspace.openTextDocument(two));
        const linkOf = name => links.find(l => twoText.getText(l.range) === name);
        const argsOf = l => { const v = JSON.parse(l.target.query); return Array.isArray(v) ? v[0] : v; };
        assert.ok(linkOf('b.csv') && linkOf('c-*.csv'), `the links: ${links.map(l => twoText.getText(l.range))}`);
        await vscode.commands.executeCommand(linkOf('b.csv').target.path, argsOf(linkOf('b.csv')));
        await until('b.csv under the preview', () => vscode.window.tabGroups.all.length === 3 && vscode.window.tabGroups.all[2].tabs.some(t => is(t, b, 'soro.sheet')) && vscode.window.tabGroups.all[1].tabs.some(t => is(t, two, 'soro.preview')) || undefined);
        // A name with * in it: one of the files it stands for, chosen, opened with the others.
        assert.deepStrictEqual(argsOf(linkOf('c-*.csv')), { book: two.toString(), table: 'c', pattern: 'c-*.csv' });
        await vscode.commands.executeCommand(linkOf('c-*.csv').target.path, { ...argsOf(linkOf('c-*.csv')), chosen: 'c-2.csv' });
        const c2 = vscode.Uri.file(path.join(shop, 'c-2.csv'));
        await until('c-2.csv with b.csv', () => vscode.window.tabGroups.all[2]?.tabs.some(t => is(t, c2, 'soro.sheet')) || undefined);
        await vscode.commands.executeCommand('workbench.action.closeAllEditors');
        await vscode.commands.executeCommand('vscode.setEditorLayout', { orientation: 0, groups: [{}] });
        await vscode.window.showTextDocument(bookDoc, vscode.ViewColumn.One);
    });

    await step('what the tests changed is put back, unsaved', async () => {
        for (const document of [csv, bookDoc]) {
            await vscode.window.showTextDocument(document, vscode.ViewColumn.One);
            await vscode.commands.executeCommand('workbench.action.files.revert');
        }
        assert.strictEqual(fs.readFileSync(csvPath, 'utf8'), original, 'the file on the disk was written at some point');
    });
    try { fs.rmSync(dir, { recursive: true, force: true }); } catch { /* the window may still hold the folder; it is in %TEMP% */ }
}
