import * as vscode from 'vscode';

// Where a book, its preview and the CSV file it reads are put: each in a pane of its own (DESIGN §11.46).

/** The pane a file's text is in: where it is in view, else where its tab is (the one in front of its pane first). */
export function textPane(uri: string): vscode.ViewColumn | undefined {
    const shown = vscode.window.visibleTextEditors.find(e => e.document.uri.toString() === uri)?.viewColumn;
    if (shown) return shown;
    const tabs = vscode.window.tabGroups.all.flatMap(g => g.tabs).filter(t => t.input instanceof vscode.TabInputText && t.input.uri.toString() === uri);
    return (tabs.find(t => t.isActive) ?? tabs[0])?.group.viewColumn;
}

/**
 * The panes the preview of a book, about to be opened, is to keep off besides its text's: told before the book's text is
 * shown (by the button of a CSV file's grid), since showing it opens its preview by itself (soro.preview.openOnOpen).
 */
export const previewKeepsOff = new Map<string, vscode.ViewColumn[]>();

/**
 * Opens something in a pane (`paneBesides` names one after the last for a new one). A new pane is made first, empty, at
 * the end of the panes: VS Code, asked to open in a pane that is not there, makes it as it will (seen in the tests: a
 * copy of the preview in front of the pane it was made from was put into it, over what was opened, or what was opened
 * went into that other pane).
 */
export async function openInPane(pane: Pane, open: (pane: vscode.ViewColumn) => Thenable<unknown>): Promise<void> {
    if (typeof pane === 'object') pane = await newPaneUnder(pane.under);
    else if (pane > 0 && !vscode.window.tabGroups.all.some(group => group.viewColumn === pane)) pane = await newPane();
    await open(pane);
}

/** A pane, or one to be made under a pane when something is opened in it (DESIGN.md §11.77). */
export type Pane = vscode.ViewColumn | { under: vscode.ViewColumn };

// A pane made under another (the lower half of it), the keys left where they were. (The panes after it are numbered
// one more: the pane the keys were in is kept as itself, not by its number.)
async function newPaneUnder(over: vscode.ViewColumn): Promise<vscode.ViewColumn> {
    const keys = vscode.window.tabGroups.activeTabGroup;
    const ordinals = ['First', 'Second', 'Third', 'Fourth', 'Fifth', 'Sixth', 'Seventh', 'Eighth'];
    if (keys.viewColumn !== over && ordinals[over - 1]) await vscode.commands.executeCommand(`workbench.action.focus${ordinals[over - 1]}EditorGroup`);
    await vscode.commands.executeCommand('workbench.action.newGroupBelow');
    const made = vscode.window.tabGroups.activeTabGroup.viewColumn;
    const back = ordinals[keys.viewColumn - 1];
    if (made !== keys.viewColumn && back) await vscode.commands.executeCommand(`workbench.action.focus${back}EditorGroup`);
    return made;
}

// A pane added after the last, the others left as they are (of a layout split both ways, at its outermost level). The
// keys stay where they were: VS Code gives them to the pane it makes.
async function newPane(): Promise<vscode.ViewColumn> {
    type Layout = { orientation: number; groups: unknown[] };
    const keys = vscode.window.tabGroups.activeTabGroup.viewColumn;
    const layout = await vscode.commands.executeCommand<Layout>('vscode.getEditorLayout');
    await vscode.commands.executeCommand('vscode.setEditorLayout', { ...layout, groups: [...layout.groups, {}] });
    const ordinal = ['First', 'Second', 'Third', 'Fourth', 'Fifth', 'Sixth', 'Seventh', 'Eighth'][keys - 1];
    if (vscode.window.tabGroups.activeTabGroup.viewColumn !== keys && ordinal) await vscode.commands.executeCommand(`workbench.action.focus${ordinal}EditorGroup`);
    return Math.max(...vscode.window.tabGroups.all.map(group => group.viewColumn));
}

/** A pane that is none of these: the first other there is, else a new one after the last. */
export function paneBesides(taken: (vscode.ViewColumn | undefined)[]): vscode.ViewColumn {
    const panes = vscode.window.tabGroups.all.map(g => g.viewColumn);
    return panes.find(pane => !taken.includes(pane)) ?? Math.max(0, ...panes) + 1;
}
