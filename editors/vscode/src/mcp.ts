import { spawn } from 'child_process';
import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import { t } from './l10n';
import { claudeCodeStep } from './mcpOffer';
import { EXE_NAME, mcpPlace, NAME, placeServer, removePlace, run } from './mcpPlace';

// Soro's MCP server (soro-mcp: the tools an AI reads and writes books and CSV files with) is carried in the
// extension, beside the language server. It runs from a place of its own that outlives the extension's updates
// (%LOCALAPPDATA%\Soro\mcp, the place tools/Deploy-Mcp.ps1 uses): an AI's client is pointed at it once.
// When the extension is uninstalled, uninstall.ts takes the place and its registration away.

/** The folder of the server the extension carries. */
const carried = (context: vscode.ExtensionContext): string => path.join(context.extensionPath, 'server');

/**
 * The MCP server in its place, copied there when it was copied from another server or none is there. Undefined if there
 * is none at all. Not copied while the extension is being developed or tested: the place is the installed extension's,
 * or tools/Deploy-Mcp.ps1's (a run of the tests would put an older package's server there, over the user's).
 */
function deployed(context: vscode.ExtensionContext): string | undefined {
    const { exe } = mcpPlace();
    const source = carried(context);
    if (context.extensionMode !== vscode.ExtensionMode.Production || !fs.existsSync(path.join(source, EXE_NAME))) return fs.existsSync(exe) ? exe : undefined;
    try { placeServer(source); } catch { /* the one there serves */ }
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

const succeeds = async (command: string): Promise<boolean> => (await run(command)).ok;

// What is remembered of Claude Code, for this user on this machine: whether the server is registered there (then it is
// kept current when the extension is updated), and whether the question was answered ("never", or the version it was put off in).
const REGISTERED = 'mcp.claudeCode.registered', ASKED = 'mcp.claudeCode.asked';

/** Whether the server starts and answers: true, or what it said instead (the first lines of it). */
function starts(exe: string): Promise<true | string> {
    return new Promise(resolve => {
        let said = '', over = false;
        const done = (result: true | string): void => { if (over) return; over = true; clearTimeout(timer); try { child.kill(); } catch { /* gone */ } resolve(result); };
        const child = spawn(exe, [], { windowsHide: true });
        const timer = setTimeout(() => done(said.trim().split(/\r?\n/).slice(0, 4).join(' ') || 'no answer in 10 seconds'), 10000);
        child.stderr.on('data', (chunk: Buffer) => { said += chunk.toString(); });
        child.stdout.on('data', (chunk: Buffer) => { if (chunk.toString().includes('"result"')) done(true); });
        child.on('error', error => done(String(error)));
        child.on('exit', code => done(said.trim().split(/\r?\n/).filter(line => line.trim()).slice(0, 4).join(' ') || `it ended with ${code}`));
        child.stdin.on('error', () => { /* it ended before it was written to */ });
        child.stdin.write(JSON.stringify({ jsonrpc: '2.0', id: 1, method: 'initialize', params: { protocolVersion: '2024-11-05', capabilities: {}, clientInfo: { name: 'soro-vscode', version: '1' } } }) + '\n');
    });
}

/** "Add the MCP Server to Claude Code": the server put in its place, and registered with Claude Code for the user. */
export async function addMcpToClaudeCode(context: vscode.ExtensionContext): Promise<void> {
    const { target, exe } = mcpPlace();
    const source = carried(context);
    if (!fs.existsSync(path.join(source, EXE_NAME))) {
        void vscode.window.showErrorMessage(t('Soro: this extension has no MCP server inside it (build it with tools/Package-And-Install.ps1).'));
        return;
    }
    try {
        await vscode.window.withProgress({ location: vscode.ProgressLocation.Notification, title: t('Soro: adding the MCP server…') }, async () => {
            placeServer(source, true);
        });
    } catch (e) {
        void vscode.window.showErrorMessage(t('Soro: could not add the MCP server: {0}', String(e)));
        return;
    }
    // It is started once before it is registered: a server that does not start is registered for nothing, and Claude
    // Code says of it only that the connection was closed.
    const started = await starts(exe);
    if (started !== true) {
        void vscode.window.showErrorMessage(t('Soro: the MCP server is in {0}, but it does not start, so it was not registered with Claude Code: {1}', target, started));
        return;
    }
    const add = `claude mcp add --scope user ${NAME} -- "${exe}"`;
    // The command goes through a shell (claude may be claude.cmd, which runs in none other), and the path of the program
    // is all in it that is not ours: one with a character a shell reads ($, %, `, !, a quote…) is not run but shown,
    // for the reader to look at and run.
    const plain = !/["%$`!^&|<>\r\n]/.test(exe);
    // Registered before (another place): taken off first, so the add does not fail on the name.
    if (plain) await run(`claude mcp remove --scope user ${NAME}`);
    if (plain && await succeeds(add)) {
        await context.globalState.update(REGISTERED, true);
        void vscode.window.showInformationMessage(t('Soro: the MCP server is in {0} and registered with Claude Code. A Claude Code started from now on uses it. Start one that is already open again.', target));
        return;
    }
    const copy = t('Copy the command');
    const picked = await vscode.window.showWarningMessage(
        (plain ? t('Soro: the MCP server is in {0}, but the claude command was not found. Register it by running this:', target)
            : t('Soro: the MCP server is in {0}, whose path has a character a shell reads: it was not run. Look at this command, and run it to register the server:', target))
        + `\n${add}`, copy);
    if (picked === copy) await vscode.env.clipboard.writeText(add);
}

/** "Remove the MCP Server from Claude Code": taken off Claude Code's list, and its files deleted from their place. It is not asked about again. */
export async function removeMcpFromClaudeCode(context: vscode.ExtensionContext): Promise<void> {
    const remove = `claude mcp remove --scope user ${NAME}`;
    const removed = await succeeds(remove);
    // (A file a running Claude Code still holds stays: the rest goes, and it goes with the next removal.)
    removePlace();
    await context.globalState.update(REGISTERED, false);
    await context.globalState.update(ASKED, 'never');
    if (removed) {
        void vscode.window.showInformationMessage(t('Soro: the MCP server is removed from Claude Code. (A Claude Code that is open keeps it until it is started again.)'));
        return;
    }
    const copy = t('Copy the command');
    const picked = await vscode.window.showWarningMessage(
        t('Soro: the MCP server\'s files are deleted, but Claude Code did not take it off its list (it was not on it, or the claude command was not found). To take it off, run this:') + `\n${remove}`, copy);
    if (picked === copy) await vscode.env.clipboard.writeText(remove);
}

/**
 * When the extension starts: for a user who has Claude Code and has not said, the question whether to add the server to
 * it, once (put off, it is asked again after the next update of the extension; "Don't Ask Again" is kept). Where the
 * server is registered already, its files are brought up to those of this version, without a word: Claude Code points
 * at the same place. Nothing is ever added without the user saying so: it would be there in every Claude Code they start.
 */
export async function offerMcpToClaudeCode(context: vscode.ExtensionContext): Promise<void> {
    // Not while the extension is being developed or tested: the question is for who installed it.
    if (context.extensionMode !== vscode.ExtensionMode.Production) return;
    if (!fs.existsSync(path.join(carried(context), EXE_NAME))) return;
    const version = String(context.extension.packageJSON.version ?? '');
    // Remembered as registered or not, what Claude Code's own list says is looked at each time (a server taken off it
    // by hand stayed "registered" here, and was never asked about again: see mcpOffer).
    const step = await claudeCodeStep(
        { registered: context.globalState.get<boolean>(REGISTERED) === true, asked: context.globalState.get<string>(ASKED), version },
        () => succeeds('claude --version'), () => succeeds(`claude mcp get ${NAME}`));
    if (step === 'nothing') return;
    if (step === 'keep') { deployed(context); return; }
    if (step === 'remember') { await context.globalState.update(REGISTERED, true); deployed(context); return; }
    if (step === 'forget' || step === 'forgetAndAsk') await context.globalState.update(REGISTERED, false);
    if (step === 'forget') return;

    const add = t('Add'), later = t('Not Now'), never = t('Don\'t Ask Again');
    const picked = await vscode.window.showInformationMessage(
        t('Soro: add its MCP server to Claude Code? Claude Code can then read CSV files and write books with Soro\'s tools.'), add, later, never);
    if (picked === add) await addMcpToClaudeCode(context);
    else await context.globalState.update(ASKED, picked === never ? 'never' : version);
}
