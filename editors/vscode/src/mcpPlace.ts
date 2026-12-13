import { exec } from 'child_process';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';

// The MCP server's own place (%LOCALAPPDATA%\Soro\mcp, the place tools/Deploy-Mcp.ps1 uses) and Claude Code's command,
// without `vscode`: the extension uses them, and so does the program VS Code runs when the extension is uninstalled
// (uninstall.ts), where there is no `vscode`. Tested by themselves (test/unit, `npm run unit`).

export const NAME = 'soro';
export const EXE_NAME = process.platform === 'win32' ? 'soro-mcp.exe' : 'soro-mcp';

/** The place the server runs from: it outlives the extension's updates, and an AI's client is pointed at it once. */
export function mcpPlace(): { target: string; exe: string } {
    const home = process.env.LOCALAPPDATA ?? path.join(os.homedir(), process.platform === 'darwin' ? 'Library/Application Support' : '.local/share');
    const target = path.join(home, 'Soro', 'mcp');
    return { target, exe: path.join(target, EXE_NAME) };
}

/** The file in the place that says which server it was copied from: copied again whenever that changes. */
export const COPIED_FROM = '.copied-from';
const isAside = (name: string): boolean => /\.old-\d+$/.test(name);
const stamp = (): string => new Date().toISOString().replace(/\D/g, '').slice(0, 14);

/**
 * What tells one server apart from another: its folder and its program's size and time. (Comparing the program's time
 * with the copy's missed an update whose program carries an older time than the copy, which is when it was copied.)
 */
function mark(source: string): string {
    const s = fs.statSync(path.join(source, EXE_NAME));
    return `${source}|${s.size}|${Math.round(s.mtimeMs)}`;
}

/**
 * Makes a folder hold what another holds: its files copied over; a file in use there is renamed `*.old-<stamp>` first
 * (Windows will not write over it), and old ones nothing holds are deleted. What the other does not hold is taken away
 * (see `left`): the place is the server's alone.
 */
function copyAside(from: string, to: string, when: string): void {
    fs.mkdirSync(to, { recursive: true });
    for (const entry of fs.readdirSync(to, { withFileTypes: true })) {
        if (entry.isFile() && isAside(entry.name)) {
            try { fs.unlinkSync(path.join(to, entry.name)); } catch { /* still held: next time */ }
        }
    }
    for (const entry of fs.readdirSync(from, { withFileTypes: true })) {
        const source = path.join(from, entry.name);
        const target = path.join(to, entry.name);
        if (entry.isDirectory()) { copyAside(source, target, when); continue; }
        try {
            fs.copyFileSync(source, target);
        } catch {
            fs.renameSync(target, `${target}.old-${when}`);
            fs.copyFileSync(source, target);
        }
    }
    for (const name of left(from, to)) {
        const gone = path.join(to, name);
        try {
            fs.rmSync(gone, { recursive: true, force: true });
        } catch {
            try { fs.renameSync(gone, `${gone}.old-${when}`); } catch { /* held, and not to be renamed: next time */ }
        }
    }
}

/**
 * What a folder holds that the one it is copied from does not (but what was renamed aside, and the mark): to be taken
 * away. (A server of an earlier build left its files in the place: one that carried .NET itself left `hostfxr.dll`, and
 * the server of today, which runs on the .NET that is installed, took the place for that .NET, found none of it there,
 * and did not start: "You must install or update .NET". Claude Code said only that the connection was closed.)
 */
function left(from: string, to: string): string[] {
    if (!fs.existsSync(to)) return [];
    const kept = new Set(fs.readdirSync(from));
    return fs.readdirSync(to).filter(name => !kept.has(name) && !isAside(name) && name !== COPIED_FROM);
}

/**
 * The server copied from `source` into its place, if it is not there, was copied from another server (another version
 * of the extension), or the place holds what the server does not. `always`: copied in any case. (tools/Deploy-Mcp.ps1
 * leaves the mark as it is: a build of one's own put there is not written over until the extension's server changes.)
 */
export function placeServer(source: string, always = false): void {
    const { target, exe } = mcpPlace();
    const now = mark(source);
    const markFile = path.join(target, COPIED_FROM);
    const before = fs.existsSync(markFile) ? fs.readFileSync(markFile, 'utf8') : undefined;
    if (always || !fs.existsSync(exe) || before !== now || left(source, target).length > 0) {
        copyAside(source, target, stamp());
        fs.writeFileSync(markFile, now);
    }
}

/**
 * The place deleted. A file a running Claude Code still holds stays (Windows), and goes with the next removal: file by
 * file, so that it alone stays. (Deleted as one, `rmSync` of the folder, the first file that was held ended it, and
 * whatever came after that file stayed too, held by no one. Found in Lily#, which has the same place.)
 */
export function removePlace(target: string = mcpPlace().target): void {
    let entries: fs.Dirent[];
    try { entries = fs.readdirSync(target, { withFileTypes: true }); } catch { return; }
    for (const entry of entries) {
        const p = path.join(target, entry.name);
        if (entry.isDirectory()) { removePlace(p); continue; }
        try { fs.unlinkSync(p); } catch { /* held by a Claude Code that runs it */ }
    }
    try { fs.rmdirSync(target); } catch { /* not empty: something in it is held */ }
}

/** What running a command line came to: whether it succeeded, and what it printed. */
export type Ran = { ok: boolean; out: string };
export type Run = (command: string) => Promise<Ran>;

/** Runs a command line. */
export const run: Run = command =>
    new Promise(resolve => exec(command, { windowsHide: true, timeout: 30000 }, (error, stdout) => resolve({ ok: !error, out: String(stdout) })));

/** The program a server is registered with, from what `claude mcp get` prints (its `Command:` line). */
export function registeredCommand(got: string): string | undefined {
    const line = got.split(/\r?\n/).map(l => l.trim()).find(l => l.startsWith('Command:'));
    return line?.slice('Command:'.length).trim() || undefined;
}

/** Two paths of one file: case, / against \ and quotes aside. */
export const samePath = (a: string, b: string): boolean => {
    const plain = (p: string): string => path.normalize(p.trim().replace(/^"(.*)"$/, '$1')).replace(/\\/g, '/').toLowerCase();
    return plain(a) === plain(b);
};

/**
 * After the extension is uninstalled (uninstall.ts): its registration with Claude Code taken off if it points at the
 * place (one of anything else, a build of one's own, is left as it is), and the place deleted. Whether it was taken off.
 */
export async function cleanUpAfterUninstall(runs: Run = run): Promise<boolean> {
    const got = await runs(`claude mcp get ${NAME}`);
    const registered = got.ok ? registeredCommand(got.out) : undefined;
    const ours = registered !== undefined && samePath(registered, mcpPlace().exe);
    if (ours) await runs(`claude mcp remove --scope user ${NAME}`);
    removePlace();
    return ours;
}
