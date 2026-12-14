import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';

/**
 * Where the language server is: soro.server.path, the one the extension carries, or in development the repository's
 * own build. A server built on this machine is run from a copy, so that a build or a reinstall can overwrite it.
 */
export function serverPath(context: vscode.ExtensionContext): string | undefined {
    const exe = process.platform === 'win32' ? 'soro-lsp.exe' : 'soro-lsp';
    const configured = vscode.workspace.getConfiguration('soro').get<string>('server.path');
    if (configured && fs.existsSync(configured)) return configured;

    // The server shipped in the extension, or in development the repository's own build (two folders up
    // from editors/vscode). Either runs from a copy, so that a build or a reinstall can overwrite the
    // original while open windows keep using the server.
    const shipped = path.join(context.extensionPath, 'server');
    const build = path.join(context.extensionPath, '..', '..', 'Soro.Lsp', 'bin', 'Debug', 'net10.0');
    const source = [shipped, build].find(dir => fs.existsSync(path.join(dir, exe)));
    if (!source) return undefined;
    // (In the extension's own folder of the user's, not the system's temporary folder: on Linux that is shared by every
    // user, and another could put a program of theirs in the copy's place before it starts.)
    const shadowRoot = path.join(context.globalStorageUri.fsPath, 'lsp-shadow');
    // The copies of windows that are no more are deleted. Not those of a window that lives: one that started at the
    // same moment has made its copy and not yet started its server from it, and would find it gone (two windows opened
    // together: the server of one did not start, and no CSV file opened in it).
    const alive = (pid: number): boolean => {
        try { process.kill(pid, 0); return true; } catch (e) { return (e as NodeJS.ErrnoException).code === 'EPERM'; }
    };
    for (const old of fs.existsSync(shadowRoot) ? fs.readdirSync(shadowRoot) : []) {
        const owner = Number(old.split('-')[0]);
        if (Number.isInteger(owner) && owner > 0 && owner !== process.pid && alive(owner)) continue;
        try { fs.rmSync(path.join(shadowRoot, old), { recursive: true, force: true }); } catch { /* still held: the next start deletes it */ }
    }
    // A released extension runs its server where it is: it carries its own .NET (some 90 MB, not to be copied at every
    // start), and a new version is installed into a folder of its own, so nothing is written over while it runs.
    // Only a server built on this machine (tools/Package-And-Install.ps1, or the repository's build) is run from a copy.
    const carriesRuntime = ['coreclr.dll', 'libcoreclr.so', 'libcoreclr.dylib'].some(name => fs.existsSync(path.join(source, name)));
    if (carriesRuntime) return path.join(source, exe);
    const shadow = path.join(shadowRoot, `${process.pid}-${Date.now()}`);
    fs.mkdirSync(shadowRoot, { recursive: true, mode: 0o700 });
    fs.cpSync(source, shadow, { recursive: true });
    return path.join(shadow, exe);
}
