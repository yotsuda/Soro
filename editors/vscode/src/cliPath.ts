import * as fs from 'fs';
import * as path from 'path';
import * as vscode from 'vscode';
import { t } from './l10n';

/**
 * The command line (`soro new`, `soro check`, `soro export`) is carried in the extension beside the servers, and VS Code's
 * terminals find it: the folder is put first on their PATH. Someone who installed the extension types the commands of
 * docs/SUPPORT_LOGS.md as they are, with nothing more to install. Set again at every start, so that an update's folder
 * replaces the one before; VS Code keeps it for the terminals it restores.
 */
export function cliOnPath(context: vscode.ExtensionContext): void {
    const dir = path.join(context.extensionPath, 'server');
    const exe = process.platform === 'win32' ? 'soro.exe' : 'soro';
    const env = context.environmentVariableCollection;
    if (!fs.existsSync(path.join(dir, exe))) { env.clear(); return; }
    env.description = t('Soro: the soro command, in the terminals of VS Code');
    env.prepend('PATH', dir + path.delimiter);
}
