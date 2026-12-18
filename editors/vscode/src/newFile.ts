import * as fs from 'fs';
import * as path from 'path';

/**
 * Writes a new file, never over one that is there: the first of the names `named(1)`, `named(2)`, … that is free when it
 * is written (not when it was looked at: another program, or another window that chose the same name, may have put one
 * there meanwhile). Answers with the path written. 2026-12-18 code review, B; DESIGN.md §11.309.
 */
export function writeNew(named: (n: number) => string, text: string): string {
    for (let n = 1; ; n++) {
        const file = named(n);
        try {
            fs.writeFileSync(file, text, { encoding: 'utf8', flag: 'wx' });
            return file;
        } catch (e) {
            // (Taken: a file, or a folder of that name.)
            const code = (e as NodeJS.ErrnoException).code;
            if (code !== 'EEXIST' && code !== 'EISDIR' && !(code === 'EPERM' && fs.existsSync(file))) throw e;
        }
    }
}

/** The names of a new book beside others: `base.soro`, then `base-2.soro`, `base-3.soro`, … */
export const bookNames = (dir: string, base: string) => (n: number): string => path.join(dir, n === 1 ? `${base}.soro` : `${base}-${n}.soro`);
