import * as vscode from 'vscode';
import { t } from './l10n';

/** What the reader said of a file of columns at fixed places: how wide each column is, and whether its first line names them. */
export interface ColumnsSaid { widths: number[]; header: boolean }

/**
 * Asks where the columns of a file are, as a spreadsheet does when it opens a text of columns at fixed places: the
 * first lines of the file in a font of one width, a line down them where each column starts (Soro's guess to begin
 * with), a click to put a line in or take one away. Answers with the widths, or undefined when the reader gave up.
 */
export function askColumns(name: string, lines: string[], widths: number[]): Promise<ColumnsSaid | undefined> {
    return new Promise(resolve => {
        const panel = vscode.window.createWebviewPanel('soro.columns', t('Soro: the columns of {0}', name), vscode.ViewColumn.Active, { enableScripts: true });
        let said: ColumnsSaid | undefined;
        panel.onDidDispose(() => resolve(said));
        panel.webview.onDidReceiveMessage((m: { type: string; widths?: number[]; header?: boolean }) => {
            if (m.type === 'done' && m.widths && m.widths.length > 0) said = { widths: m.widths, header: m.header !== false };
            if (m.type === 'done' || m.type === 'cancel') panel.dispose();
        });
        const nonce = [...Array(24)].map(() => 'abcdefghijklmnopqrstuvwxyz0123456789'[Math.floor(Math.random() * 36)]).join('');
        const words = {
            how: t('Click where a column starts. Click a line again to take it away.'),
            header: t('The first line names the columns'),
            make: t('Make the Book'),
            cancel: t('Cancel'),
            columns: t('{0} columns'),
        };
        panel.webview.html = page(nonce, panel.webview.cspSource, { lines, widths, words });
    });
}

function page(nonce: string, source: string, data: object): string {
    return `<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src ${source} 'unsafe-inline'; script-src 'nonce-${nonce}';">
<style>
    body { font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); color: var(--vscode-foreground); padding: 12px 16px; }
    #how { margin: 0 0 8px; }
    #bar { display: flex; gap: 16px; align-items: center; margin: 0 0 10px; }
    #bar label { display: flex; gap: 6px; align-items: center; }
    #count { color: var(--vscode-descriptionForeground); }
    button { font: inherit; padding: 4px 14px; border: 1px solid var(--vscode-button-border, transparent); border-radius: 2px; cursor: pointer;
        color: var(--vscode-button-foreground); background: var(--vscode-button-background); }
    button.second { color: var(--vscode-button-secondaryForeground); background: var(--vscode-button-secondaryBackground); }
    button:focus-visible, input:focus-visible { outline: 1px solid var(--vscode-focusBorder); outline-offset: 2px; }
    #frame { overflow: auto; border: 1px solid var(--vscode-editorWidget-border, #8884); max-height: calc(100vh - 120px); }
    #sheet { position: relative; display: inline-block; padding: 4px 8px 8px; cursor: col-resize;
        font-family: var(--vscode-editor-font-family, monospace); font-size: var(--vscode-editor-font-size, 13px); line-height: 1.5; }
    .line { white-space: pre; height: 1.5em; }
    .line.names { font-weight: 600; }
    .line span { display: inline-block; text-align: center; }
    .break { position: absolute; top: 0; bottom: 0; width: 0; margin-left: -1px; border-left: 2px solid var(--vscode-focusBorder, #0af); pointer-events: none; }
    #probe { position: absolute; visibility: hidden; white-space: pre; }
</style>
</head>
<body>
<p id="how"></p>
<div id="bar">
    <button id="make"></button>
    <button id="cancel" class="second"></button>
    <label><input type="checkbox" id="header" checked><span id="headerText"></span></label>
    <span id="count"></span>
</div>
<div id="frame"><div id="sheet"><span id="probe">0000000000</span></div></div>
<script nonce="${nonce}">
    const vscode = acquireVsCodeApi();
    const data = ${JSON.stringify(data).replace(/</g, '\\u003c')};
    const sheet = document.getElementById('sheet');
    const wide = c => { const n = c.charCodeAt(0); return (n >= 0x1100 && n <= 0x115F) || (n >= 0x2E80 && n <= 0xA4CF) || (n >= 0xAC00 && n <= 0xD7A3) || (n >= 0xF900 && n <= 0xFAFF) || (n >= 0xFE30 && n <= 0xFE4F) || (n >= 0xFF00 && n <= 0xFF60) || (n >= 0xFFE0 && n <= 0xFFE6); };
    document.getElementById('how').textContent = data.words.how;
    document.getElementById('headerText').textContent = data.words.header;
    document.getElementById('make').textContent = data.words.make;
    document.getElementById('cancel').textContent = data.words.cancel;

    // One place of the line, in pixels: a letter of the editor's font. Every letter is set in a box of one place or two,
    // so that the lines down the sheet stand where the columns are whatever the font makes of a kanji.
    const place = document.getElementById('probe').getBoundingClientRect().width / 10;
    let most = 0;
    data.lines.forEach((text, i) => {
        const line = document.createElement('div');
        line.className = 'line' + (i === 0 ? ' names' : '');
        let places = 0;
        for (const c of text) {
            const box = document.createElement('span');
            const n = wide(c) ? 2 : 1;
            box.style.width = (n * place) + 'px';
            box.textContent = c;
            line.append(box);
            places += n;
        }
        most = Math.max(most, places);
        sheet.append(line);
    });
    sheet.style.minWidth = ((most + 2) * place) + 'px';

    // Where the columns start (but the first, which starts at 0), in places of the line.
    let starts = [];
    for (let i = 0, at = 0; i < data.widths.length - 1; i++) { at += data.widths[i]; starts.push(at); }
    const left = parseFloat(getComputedStyle(sheet).paddingLeft);
    function draw() {
        for (const old of sheet.querySelectorAll('.break')) old.remove();
        for (const at of starts) {
            const mark = document.createElement('div');
            mark.className = 'break';
            mark.style.left = (left + at * place) + 'px';
            sheet.append(mark);
        }
        document.getElementById('count').textContent = data.words.columns.replace('{0}', String(starts.length + 1));
        document.getElementById('make').disabled = starts.length === 0;
    }
    sheet.addEventListener('click', e => {
        const at = Math.round((e.clientX - sheet.getBoundingClientRect().left - left) / place);
        if (at < 1 || at >= most) return;
        starts = starts.includes(at) ? starts.filter(s => s !== at) : [...starts, at].sort((a, b) => a - b);
        draw();
    });
    document.getElementById('header').addEventListener('change', e => sheet.firstElementChild.nextElementSibling.classList.toggle('names', e.target.checked));
    const widths = () => [...starts, most].map((s, i, all) => s - (i === 0 ? 0 : all[i - 1]));
    document.getElementById('make').addEventListener('click', () => vscode.postMessage({ type: 'done', widths: widths(), header: document.getElementById('header').checked }));
    document.getElementById('cancel').addEventListener('click', () => vscode.postMessage({ type: 'cancel' }));
    window.addEventListener('keydown', e => { if (e.key === 'Escape') vscode.postMessage({ type: 'cancel' }); });
    // (For the tests: what would be said, and a click at a place of the line.)
    window.addEventListener('message', e => {
        if (e.data.type === 'toggle') { const at = e.data.at; starts = starts.includes(at) ? starts.filter(s => s !== at) : [...starts, at].sort((a, b) => a - b); draw(); }
        if (e.data.type === 'make') document.getElementById('make').click();
    });
    draw();
</script>
</body>
</html>`;
}
