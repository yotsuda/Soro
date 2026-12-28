# Soro for a security review

This page is for whoever decides whether Soro may be installed: an IT department, a lab's
administrator, a customer's security team. It says what Soro sends over the network, which files it
reads and writes, which programs it runs, and what reaches an AI when Soro is used with one. Each
claim says how it was checked. To report a vulnerability: [SECURITY.md](../SECURITY.md) (privately, through GitHub).

## In one paragraph

Soro itself sends nothing over the network: no telemetry, no update check, no account, no license
check, no crash reports. It reads the files a book names and writes only where it is asked to, plus a
cache of its own. Used alone (the VS Code extension, the `soro` command line), nothing leaves the
machine. **Used with an AI** (the MCP server `soro-mcp`), what Soro's tools answer becomes part of the
AI conversation, and the AI's provider receives it as it receives everything else in that
conversation. Soro's tools answer with what was asked (a few rows, totals, findings), so an AI that
uses them reads less of the data than one that opens the files itself; but whatever they answer does
leave the machine with the conversation.

## What Soro is made of

| Part | What it is | How it talks |
|---|---|---|
| VS Code extension | the grid, the preview, the editor's support | starts the language server; talks to it over stdin/stdout |
| `soro-lsp` | the language server (.NET) | stdin/stdout of VS Code's extension host. Opens no port |
| `soro` | the command line (.NET) | arguments, files, stdout. Opens no port |
| `soro-mcp` | the MCP server (.NET) for an AI client such as Claude Code | stdin/stdout of the client that starts it. Opens no port |

## Network

**Claim**: none of Soro's programs opens a connection, resolves a name, or listens on a port.

How it was checked (2026-12-15, Windows 11, the code of `main` at that date):

- **The code**: the .NET projects (`Soro.Core`, `Soro.Cli`, `Soro.Lsp`, `Soro.Mcp`, `Soro.Charts`) use
  no network API (`HttpClient`, `WebRequest`, sockets, `Dns`). The extension's TypeScript has no
  `http`, `https`, `fetch` or `net`. Its webviews (the grid, the preview) run under a
  Content-Security-Policy of `default-src 'none'` with images only from `data:`: they load nothing
  from outside the extension.
- **A recording**: each program was run under `dotnet-trace` with the providers `System.Net.Sockets`,
  `System.Net.NameResolution`, `System.Net.Http` and `System.Net.Security`, which record every
  connection, name lookup, HTTP request and TLS handshake that .NET code makes. A control (a process
  that looks up `localhost` and connects to a local port) showed both events, so the recording sees
  them. Recorded, with **no event at all**:
  - `soro check` of a book of logs and of a book with a page, `soro inspect` of a folder of logs,
    `soro export` to Excel, to Markdown and to PDF, `soro solve`;
  - `soro-mcp` started by a client and asked `soro_readBook`, `soro_query`, `soro_inspectFile`,
    `soro_export` (to PDF) and `soro_readGuide`;
  - `soro-lsp` sent a book to open, a hover and a completion.

**The two ways something can reach the network through Soro**, both on the user's action:

1. **A link in a page's text**, clicked in the preview, is opened by VS Code in the default browser
   (only `http:` and `https:` links). Nothing is opened without a click.
2. **A page exported to PDF** is printed by a browser of the machine (Edge, Chrome or Chromium,
   or the one `SORO_BROWSER` names), run headless with a profile of its own in a temporary folder,
   deleted afterwards. The browser is given flags that turn off its own background traffic
   (`--disable-background-networking`, `--disable-component-update`, `--disable-sync`,
   `--no-pings`, and others), and the page carries a Content-Security-Policy that forbids loading
   anything: a picture written in the page as `![](https://…)` is not fetched. A test
   (`PageAsPdfTests`) writes such a picture at a local port that listens, prints the page, and checks
   that nothing connected; without the policy, the browser does connect. The browser is a program of
   its own: what it does beyond what its flags turn off is the browser's, not Soro's. Exporting to
   Markdown or HTML runs no browser.

What Soro does not cover: VS Code itself (its updates, its telemetry, the Marketplace that installs
and updates the extension) and the AI client are programs of their own, with their own settings.

## Files Soro reads

- **What a book names**: its `from "…"` paths, folders and patterns, with `%VARIABLES%` and `~`
  expanded. A book can name **any file the user can read**. A book received from someone else should
  be read before it is opened, as a script would be. In VS Code, in a folder that is not trusted
  (Restricted Mode), the extension calculates nothing and starts no server: a book is shown as
  its text, with its colors, and a preview or a grid asked for is a page that says so, with the
  button that opens VS Code's page of trust. Once the folder is trusted, the extension starts as
  in any other.
- **Archives**: a `.zip` or `.gz` that a book reads is unpacked into Soro's cache (below). Entries
  whose names lead out of that folder (`../`, absolute paths) are not unpacked.
- **Databases** (SQLite, LiteDB 5): a database a book reads is never opened where it is. It is copied
  into Soro's cache with its log (`-wal`, `-log`), the copy opened, the tables the book names written
  out of it as CSV or rows of JSON (below), and the copy deleted. A program that has the database
  open goes on as it was; the database and its log are not written.
- **Logs of Windows events** (`.evtx`): read by Soro itself, of their bytes (no Windows API, no message
  files of the machine), and written out as CSV into Soro's cache (below). The log is not written.
- **The CSV files opened in the grid**, and the files `soro inspect` / `soro_inspectFile` is pointed at.

## Files Soro writes

| What | Where | When |
|---|---|---|
| The book (`.soro`) | where it is | when the user saves it, or an AI writes it with `soro_proposeBook` or `soro_solve` |
| CSV files | where they are | when the user edits them in the grid and saves, or an AI changes rows with `soro_editRows` |
| Exports (`.xlsx`, `.md`, `.html`, `.pdf`, `.csv`, a chart's `.png` and `.svg`) | where asked, or beside the book | when asked. A file there that Soro did not write is not written over unless the user says so (`--force`, `overwrite`) |
| A cache of what is made of files (logs read as tables, archives unpacked) | `%LOCALAPPDATA%\Soro\made` (`~/.local/share/Soro/made`, macOS: `~/Library/Application Support/Soro/made`) | when a book reads such a file. Swept after 30 days unused, and past 4 GB in all. With it a file `key`, eight bytes made by chance once: the mark of a log's cell that was cut ends with a number that tells what the cell leaves out (`rest 3fa9c21b77e0`), told with that key, so that the number, written out in a page or a CSV, says nothing of the text to one who has not the key |
| The MCP server's copy | `%LOCALAPPDATA%\Soro\mcp` | when the user agrees to add it to Claude Code. Removed when the extension is uninstalled |
| The record of what the MCP server returned to an AI (`soro-mcp-YYYY-MM-DD.jsonl`) | the folder `SORO_MCP_RECORD` names | only when that variable is set: each call of a tool, a line ([below](#a-record-of-what-reached-an-ai)). Never removed by Soro |
| Temporary files: changes not yet saved (`soro-restored-*`), a page printed to PDF (`soro-pdf-*`), a sample of a file inspected (`soro-sample-*`) | the system's temporary folder | while they are used, then removed. Copies of unsaved changes left by a process that ended are swept by the next |

What the MCP server may write turns on whose a file is, not on where it is: an AI talked into a path
(by text it read) is not to spoil, unseen, what was there.

- A file that is not there is made, anywhere; the answer says where.
- A file Soro wrote, unchanged since, is written over, anywhere.
- A file in the folder of the book the call is about is written as that tool's own rules have it (an
  export over a file Soro did not write, not without `overwrite`).
- A book that is there and that this session has not read (or that changed since) is another's
  wherever it is: a whole new text takes its place only when the user says so, asked as below.
- Any other file that is there (data a book names from another folder, another's file where an
  export is sent) is changed only when the user says so. The server asks the user itself, through
  the client (MCP elicitation), not through the AI: an argument the AI sets is no consent. A folder
  the user said yes to is written to without asking until the server is started again. With a
  client that cannot ask, the file is not written, and the answer says which file, why, and what
  makes it writable (the file in the book's folder, or another path for what is written).

Where a file is, is told on the disk: a link in the path (a junction, a symbolic link) is followed to
where it leads; of a page exported, each picture beside it too. The folders a client declares as the
user's (MCP "roots", deprecated in the protocol) count as the user's word while clients still declare
them: within them nothing is asked. Nothing else rests on them.

What this does not keep from: new files made in number, anywhere; a book in a folder of others'
data, where everything is "in the book's folder"; and a user who says yes without reading. No
argument of a tool stands for the user's word outside the book's folder, nor for replacing a book.

What the MCP server **reads** is not limited to those folders: `soro_inspectFile`, `soro_readBook`,
`soro_query` and `soro_explain` read any file the user's account can read, by its absolute path. This
is on purpose: the logs and data Soro is asked about are wherever a support case or a machine put
them (another drive, a share, a folder handed over), seldom in the folder the client works in. The
risk that leaves: an AI talked into it by text it read (a prompt injected into a log) can read a file
the user did not point it at and quote it in the conversation. Soro itself sends nothing anywhere
(above); what the AI does with the answer is its client's to govern. `mask` keeps a column's values
out of every answer, and `SORO_MCP_RECORD` keeps a record of every answer ([below](#a-record-of-what-reached-an-ai)).

When `soro_proposeBook` makes a new book, the MCP server opens it in VS Code (`code --reuse-window
FILE`, on Windows through `cmd.exe`, as `code` is a `.cmd` there; not for a path holding `%`, which
`cmd.exe` would read as a variable: the answer says the line to open it by instead).

## Programs Soro runs

- The extension starts `soro-lsp` (its own server, shipped in the extension).
- When the user agrees to add the MCP server to Claude Code, the extension copies `soro-mcp` to its
  place (above), starts it once to see that it answers, and runs `claude mcp get`, `claude mcp add`
  and, on uninstalling, `claude mcp remove`. Before asking, each time the extension starts, it runs
  `claude --version` and `claude mcp get soro` to see whether Claude Code is there and whether the
  server is on its list (they change nothing). Where it is, the extension brings the copy up to its
  own version without asking.
- Where VS Code offers MCP servers to its own chat (1.101 and later), the extension offers `soro-mcp`
  there too, copying it to the same place when the chat first asks for it.
- The MCP server opens a book it made in VS Code (above).
- A page exported to PDF runs a browser of the machine, headless (above).

Nothing else is run. Soro does not run code written in a book: a book is formulas over tables, read
by Soro; it has no way to start a program or open a connection.

## What reaches an AI

Only when an AI client is connected to `soro-mcp`. Each tool returns text into the conversation:

- `soro_readBook` and `soro_proposeBook`: the book's text, the first rows of each table (10 by
  default), totals, checks and findings, which quote values of cells.
- `soro_query`: the rows or values asked for (50 rows by default).
- `soro_inspectFile`: what a file's columns hold, with sample values, and a book to start from.
- `soro_explain`, `soro_solve`, `soro_export`, `soro_editRows`: what they did, with the values
  involved.

To keep values out of all of these, a book says `mask COLUMN` (that column's values are shown as
`‹masked›`) or `mask secrets` (what looks like a secret, such as a JWT, `Bearer …`, `password=…` or an
AWS key, is shown as `‹secret›`; and the whole of a cell whose column is named as one, `password`,
`api_key`, `token`, `sessionId`, by the last words of the name). Masked is what is shown: the report,
every tool's answer, findings, the preview; and what is written out, a table as CSV or a workbook,
which then holds values and no formulas. What is calculated reads the data as it is.
`soro_inspectFile`, which is asked before any book says `mask`, shows no value of a column named as a
secret.

### A record of what reached an AI

When the environment of the MCP server sets `SORO_MCP_RECORD` to a folder, every call of a tool is
written there as one line of JSON, in a file of its day (`soro-mcp-2026-12-15.jsonl`), before the
answer is returned:

- `time`, `ms`, `tool`, `client` (the name and version the AI client gave), `server` and `process`
  (to tell apart servers writing the same day), and `arguments`: what the AI asked, as it asked it.
- `answer`: the answer **word for word, as the AI received it** (after `mask`), with `chars` and
  `sha256`; `error` when the call did not do what it was asked. (`soro_readGuide` returns Soro's own
  guide, which holds no data: only its `chars` and `sha256` are kept.)
- `read`: the tables of the books the call calculated or answered from that read files, each with its
  rows and its files (a file in a zip or a sheet of a workbook named as such: `case.zip/logs/app.log`).
  These are what the call had before it, not only what its answer quotes: a question of one table
  lists every table of its book. What the answer quotes is in `answer`. `soro_inspectFile` reads the
  file or folder its `path` argument names.

An answer that cannot be written to the record (a folder that cannot be made, a disk that is full)
is **not returned**: the call answers with an error that says so, and that what the call writes (a
book, a CSV file, an export) is written all the same, as the call was carried out before its record
was written. So is a call that failed with an exception: what it failed with is withheld as well.
Several servers may write to one folder at once; each line is written whole. Soro never removes or
rotates the record.

For example, in Claude Code: `claude mcp add --scope user soro -e SORO_MCP_RECORD=D:\records -- "…\soro-mcp.exe"`;
or set the variable for the user or the machine, so that every client's server writes there.

The record holds what the AI's provider received, so it is as sensitive as those conversations:
keep it where they would be kept. It holds what the AI sent as well, whole and as it was: the text of
a book it proposed, the values it wrote into a CSV file (`arguments`). Give the folder the access the
data itself has, and no wider. Without the variable, nothing is recorded (the default).

## How a release is made

The release is built by GitHub Actions from a tag (`.github/workflows/release.yml`), not on a
developer's machine. Every action it uses is pinned to a commit. Every NuGet package, those the named
ones bring with them too, is the version `packages.lock.json` names, restored in locked mode; the npm
packages of the extension are those `package-lock.json` names (`npm ci`). Beside the files, a release
has:

- `SHA256SUMS`: the SHA-256 of every file attached.
- A provenance attestation of each of those files, signed by GitHub (Sigstore): `gh attestation
  verify FILE --repo yotsuda/soro` tells that the release workflow of this repository made it, from
  which commit.
- `soro-vVERSION.spdx.json`: the SBOM, the packages Soro is built of (SPDX). It lists the packages the
  lock files name; not the .NET runtime that each self-contained program carries (its version is that
  of the .NET 10 SDK the workflow installs).

The programs are not signed with a code-signing certificate (Authenticode): Windows' SmartScreen may
warn the first time one is run.

## Not checked

- The recording above was made on Windows only; macOS and Linux have the same code, not recorded.
- The sums, the attestations and the SBOM were added on 2026-12-21: the release workflow makes them from
  the next tag on, and has not made them yet. The locked restore was checked by hand, for each of the
  eight platforms the release publishes.
- The extension (TypeScript, run by VS Code) was checked by reading its code, not by a recording.
- The browser that prints a PDF was checked for loading the page's content (the test above), not
  for everything it does on its own.
