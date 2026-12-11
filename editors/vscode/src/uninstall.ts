// What VS Code runs once when the extension is uninstalled (package.json's `vscode:uninstall`): under Node, with no
// `vscode`, after VS Code has let the extension go (the next time VS Code starts). The user's decision, 2026-12-08, the
// same in Lily#, Shosa and Kakiwari: the MCP server's place is not left behind, working on unseen in every Claude Code.
// What it does is cleanUpAfterUninstall (mcpPlace.ts), where it is tested.

import { cleanUpAfterUninstall } from './mcpPlace';

void cleanUpAfterUninstall();
