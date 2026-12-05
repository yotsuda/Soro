import { exec } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import * as vscode from 'vscode';
import { t } from './l10n';

// Soro's MCP server (soro-mcp: the tools an AI reads and writes books and CSV files with) is carried in the
// extension, beside the language server. It runs from a place of its own that outlives the extension's updates
// (%LOCALAPPDATA%\Soro\mcp, the place tools/Deploy-Mcp.ps1 uses): an AI's client is pointed at it once.

function place(context: vscode.ExtensionContext): { source: string; target: string; exe: string; exeName: string } {
    const exeName = process.platform === 'win32' ? 'soro-mcp.exe' : 'soro-mcp';
    const home = process.env.LOCALAPPDATA ?? path.join(os.homedir(), process.platform === 'darwin' ? 'Library/Application Support' : '.local/share');
    const target = path.join(home, 'Soro', 'mcp');
    return { source: path.join(context.extensionPath, 'server'), target, exe: path.join(target, exeName), exeName };
}

/** Copies a folder's files over another's; a file in use there is renamed `*.old-<stamp>` first (Windows will not write over it). Old ones nothing holds are deleted. */
function copyAside(from: string, to: string, stamp: string): void {
    fs.mkdirSync(to, { recursive: true });
    for (const entry of fs.readdirSync(to, { withFileTypes: true })) {
        if (entry.isFile() && /\.old-\d+$/.test(entry.name)) {
            try { fs.unlinkSync(path.join(to, entry.name)); } catch { /* still held: next time */ }
        }
    }
    for (const entry of fs.readdirSync(from, { withFileTypes: true })) {
        const source = path.join(from, entry.name);
        const target = path.join(to, entry.name);
        if (entry.isDirectory()) { copyAside(source, target, stamp); continue; }
        try {
            fs.copyFileSync(source, target);
        } catch {
            fs.renameSync(target, `${target}.old-${stamp}`);
            fs.copyFileSync(source, target);
        }
    }
}

const stamp = (): string => new Date().toISOString().replace(/\D/g, '').slice(0, 14);

/** The MCP server in its place, copied there when the extension's is newer or none is there. Undefined if there is none at all. */
function deployed(context: vscode.ExtensionContext): string | undefined {
    const { source, target, exe, exeName } = place(context);
    const inside = path.join(source, exeName);
    if (!fs.existsSync(inside)) return fs.existsSync(exe) ? exe : undefined;
    try {
        if (!fs.existsSync(exe) || fs.statSync(inside).mtimeMs > fs.statSync(exe).mtimeMs + 1000) copyAside(source, target, stamp());
    } catch { /* the one there serves */ }
    return fs.existsSync(exe) ? exe : undefined;
}

/** Soro's MCP server offered to VS Code's own chat (its agent). Only where VS Code knows MCP server definitions (1.101 and later). */
export function offerMcpToChat(context: vscode.ExtensionContext): void {
    const lm = vscode.lm as typeof vscode.lm | undefined;
    if (!lm || typeof lm.registerMcpServerDefinitionProvider !== 'function') return;
    context.subscriptions.push(lm.registerMcpServerDefinitionProvider('soro.mcp', {
        provideMcpServerDefinitions: () => {
            const exe = deployed(context);
            return exe ? [new vscode.McpStdioServerDefinition('Soro', exe, [])] : [];
        },
    }));
}

/** "Add the MCP Server to Claude Code": the server put in its place, and registered with Claude Code for the user. */
export async function addMcpToClaudeCode(context: vscode.ExtensionContext): Promise<void> {
    const { source, target, exe, exeName } = place(context);
    if (!fs.existsSync(path.join(source, exeName))) {
        void vscode.window.showErrorMessage(t('Soro: this extension has no MCP server inside it (build it with tools/Package-And-Install.ps1).'));
        return;
    }
    try {
        await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: t('Soro: adding the MCP server…') }, async () => {
            copyAside(source, target, stamp());
        });
    } catch (e) {
        void vscode.window.showErrorMessage(t('Soro: could not add the MCP server: {0}', String(e)));
        return;
    }
    const add = `claude mcp add --scope user soro -- "${exe}"`;
    const run = (command: string): Promise<boolean> => new Promise(resolve => exec(command, { windowsHide: true }, error => resolve(!error)));
    // Registered before (another place): taken off first, so the add does not fail on the name.
    await run('claude mcp remove --scope user soro');
    if (await run(add)) {
        void vscode.window.showInformationMessage(t('Soro: the MCP server is in {0} and registered with Claude Code. A Claude Code started from now on uses it (in one already open: /mcp, then Reconnect).', target));
        return;
    }
    const copy = t('Copy the command');
    const picked = await vscode.window.showWarningMessage(
        t('Soro: the MCP server is in {0}, but the claude command was not found. Register it by running this:', target) + `\n${add}`, copy);
    if (picked === copy) await vscode.env.clipboard.writeText(add);
}
