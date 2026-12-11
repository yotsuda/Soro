// What to do about Claude Code when the extension starts, decided apart from VS Code (so that it is tested by itself).
//
// What is remembered ("registered") and what Claude Code's own list says may differ: the server can be taken off the
// list by hand (`claude mcp remove`), or Claude Code set up anew. The list is looked at each time, and wins (owner's
// decision 2026-12-08, the same in Lily#, Shosa and Kakiwari):
//   no Claude Code to be found  -> nothing: nothing remembered, nothing forgotten (it may be found next time);
//   on the list                 -> kept current ("keep"), or remembered when it was registered by hand ("remember");
//   remembered, but not on it   -> forgotten, and asked once more like one who never answered ("forgetAndAsk"),
//                                  unless the answer was "never" or put off in this version ("forget");
//   neither                     -> asked, unless the answer was "never" or put off in this version.
// Taken off by the extension's own Remove command, the answer is "never": not asked about again.

export type ClaudeCodeStep = 'nothing' | 'keep' | 'remember' | 'forget' | 'forgetAndAsk' | 'ask';

export interface ClaudeCodeSeen {
    /** Whether the server is remembered as registered with Claude Code. */
    registered: boolean;
    /** The answer to the question: 'never', the version it was put off in, or nothing yet. */
    asked: string | undefined;
    /** This extension's version. */
    version: string;
}

/** Whether the question may be asked: not after "Don't Ask Again", nor again in the version it was put off in. */
export function mayAsk(asked: string | undefined, version: string): boolean {
    return asked !== 'never' && asked !== version;
}

export async function claudeCodeStep(seen: ClaudeCodeSeen, claudeIsThere: () => Promise<boolean>, onTheList: () => Promise<boolean>): Promise<ClaudeCodeStep> {
    if (!seen.registered && !mayAsk(seen.asked, seen.version)) return 'nothing';
    if (!await claudeIsThere()) return 'nothing';
    if (await onTheList()) return seen.registered ? 'keep' : 'remember';
    if (seen.registered) return mayAsk(seen.asked, seen.version) ? 'forgetAndAsk' : 'forget';
    return 'ask';
}
