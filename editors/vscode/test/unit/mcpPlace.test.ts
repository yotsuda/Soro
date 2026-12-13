import { test } from 'node:test';
import assert from 'node:assert/strict';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { spawn } from 'child_process';
import { cleanUpAfterUninstall, COPIED_FROM, EXE_NAME, mcpPlace, placeServer, registeredCommand, removePlace, Run, samePath } from '../../src/mcpPlace';

// Each test has a LOCALAPPDATA of its own (the place is %LOCALAPPDATA%\Soro\mcp) and a server folder to copy from.
function scene(): { source: string; target: string; exe: string } {
    const root = fs.mkdtempSync(path.join(os.tmpdir(), 'soro-unit-'));
    process.env.LOCALAPPDATA = path.join(root, 'local');
    const source = path.join(root, 'extension', 'server');
    fs.mkdirSync(source, { recursive: true });
    fs.writeFileSync(path.join(source, EXE_NAME), 'server 1');
    fs.writeFileSync(path.join(source, 'Soro.Core.dll'), 'core');
    return { source, ...mcpPlace() };
}

// What `claude mcp get soro` prints when the server is registered.
const listed = (exe: string): string =>
    `soro:\n  Scope: User config (available in all your projects)\n  Status: ✓ Connected\n  Type: stdio\n  Command: ${exe}\n\nTo remove this server, run: claude mcp remove soro -s user\n`;

/** A stand-in for Claude Code's command: what `claude mcp get` says, and the commands it was given. */
function claude(get: { ok: boolean; out: string }): { runs: Run; ran: string[] } {
    const ran: string[] = [];
    const runs: Run = async command => { ran.push(command); return command.startsWith('claude mcp get') ? get : { ok: true, out: '' }; };
    return { runs, ran };
}

test('reads the program a server is registered with, and compares paths as Windows does', () => {
    assert.equal(registeredCommand(listed('C:\\Users\\a\\AppData\\Local\\Soro\\mcp\\soro-mcp.exe')), 'C:\\Users\\a\\AppData\\Local\\Soro\\mcp\\soro-mcp.exe');
    assert.equal(registeredCommand('No MCP server found with name: soro\n'), undefined);
    assert.ok(samePath('C:\\Users\\A\\Soro\\mcp\\soro-mcp.exe', 'c:/users/a/soro/mcp/SORO-MCP.EXE'));
    assert.ok(samePath('"C:\\x\\soro-mcp.exe"', 'C:\\x\\soro-mcp.exe'));
    assert.ok(!samePath('C:\\MyProj\\Soro\\bin\\soro-mcp.exe', 'C:\\x\\soro-mcp.exe'));
});

test('copies the server into its place once, and again only when it was copied from another server', () => {
    const { source, target, exe } = scene();
    placeServer(source);
    assert.equal(fs.readFileSync(exe, 'utf8'), 'server 1');
    assert.ok(fs.existsSync(path.join(target, COPIED_FROM)));

    // The same server: not copied again (a file of one's own build put there stays).
    fs.writeFileSync(exe, 'a build of my own');
    placeServer(source);
    assert.equal(fs.readFileSync(exe, 'utf8'), 'a build of my own');

    // Another version of the extension, its program older than the copy: copied all the same.
    fs.writeFileSync(path.join(source, EXE_NAME), 'server 2, bigger');
    fs.utimesSync(path.join(source, EXE_NAME), new Date(2020, 0, 1), new Date(2020, 0, 1));
    placeServer(source);
    assert.equal(fs.readFileSync(exe, 'utf8'), 'server 2, bigger');
});

test('takes away what the server does not hold, but its mark', () => {
    const { source, target } = scene();
    placeServer(source);
    fs.writeFileSync(path.join(target, 'hostfxr.dll'), 'of an earlier build');
    placeServer(source);
    assert.ok(!fs.existsSync(path.join(target, 'hostfxr.dll')));
    assert.ok(fs.existsSync(path.join(target, COPIED_FROM)));
});

test('after uninstalling, takes the registration off when it points at the place, and deletes the place', async () => {
    const { source, target, exe } = scene();
    placeServer(source);
    const { runs, ran } = claude({ ok: true, out: listed(exe.toUpperCase()) });
    assert.equal(await cleanUpAfterUninstall(runs), true);
    assert.deepEqual(ran, ['claude mcp get soro', 'claude mcp remove --scope user soro']);
    assert.ok(!fs.existsSync(target));
});

// (Deleted as one folder, the first file that was held ended the deleting, and the files after it stayed too.)
test('deleting the place, leaves only the files that are held', { skip: process.platform !== 'win32' }, async () => {
    const { source, target } = scene();
    placeServer(source);
    fs.mkdirSync(path.join(target, 'runtimes'));
    for (const name of ['a.dll', 'm-held.dll', 'z.dll', 'runtimes/x.dll']) fs.writeFileSync(path.join(target, name), name);
    // Another program holds one of them open, sharing nothing, as Windows holds a program that runs.
    const held = path.join(target, 'm-held.dll');
    const holder = spawn('powershell', ['-NoProfile', '-Command', `$f = [IO.File]::Open('${held}', 'Open', 'Read', 'None'); 'held'; [Console]::In.ReadLine() | Out-Null; $f.Close()`], { windowsHide: true });
    try {
        await new Promise<void>((resolve, reject) => {
            holder.stdout.on('data', (said: Buffer) => { if (String(said).includes('held')) resolve(); });
            holder.on('exit', () => reject(new Error('the file was not held')));
        });
        removePlace();
        assert.deepEqual(fs.readdirSync(target), ['m-held.dll']);
    } finally {
        holder.removeAllListeners('exit');
        const gone = new Promise(resolve => holder.on('exit', resolve));
        holder.stdin.end('\n');
        await gone;
    }
    // Let go, it goes with the next removal, and the place with it.
    removePlace();
    assert.ok(!fs.existsSync(target));
});

test('after uninstalling, leaves a registration of anything else as it is, and still deletes the place', async () => {
    const { source, target } = scene();
    placeServer(source);
    const { runs, ran } = claude({ ok: true, out: listed('C:\\MyProj\\Soro\\Soro.Mcp\\bin\\Debug\\soro-mcp.exe') });
    assert.equal(await cleanUpAfterUninstall(runs), false);
    assert.deepEqual(ran, ['claude mcp get soro']);
    assert.ok(!fs.existsSync(target));
});

test('after uninstalling, deletes the place when Claude Code is not found or the server is not on its list', async () => {
    for (const get of [{ ok: false, out: '' }, { ok: false, out: 'No MCP server found with name: soro\n' }]) {
        const { source, target } = scene();
        placeServer(source);
        const { runs, ran } = claude(get);
        assert.equal(await cleanUpAfterUninstall(runs), false);
        assert.deepEqual(ran, ['claude mcp get soro']);
        assert.ok(!fs.existsSync(target));
    }
});
