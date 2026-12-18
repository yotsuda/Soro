# Third-party notices

Soro is Apache-2.0. The works below are used by it. Each entry says how, because the
obligations differ: a library referenced as a package keeps its own license in the package; a
library bundled into the VS Code extension's script keeps its notice here.

## .NET packages (referenced)

The language server and the MCP server reference these NuGet packages and the packages they
depend on (56 in all, each with its license in the package). The core (`Soro.Core`) references
four, UTF.Unknown, Markdig, Microsoft.Data.Sqlite and LiteDB.

| Package | License | Used for |
|---|---|---|
| UTF.Unknown 2.8.0 | MPL-1.1 (alternatively GPL-2.0-or-later or LGPL-2.1-or-later). Used unchanged, as its own file beside the programs (`UtfUnknown.dll`). Its source: https://github.com/CharsetDetector/UTF-unknown | Telling the encoding of a file that is neither UTF-8 nor UTF-16 (`Soro.Core`, so it is beside every program of Soro) |
| Markdig 1.6.0 | BSD-2-Clause (Copyright (c) Alexandre Mutel). Used unchanged, as its own file beside the programs (`Markdig.dll`). https://github.com/xoofx/markdig | A page written out as HTML, or printed to PDF (`Soro.Core`) |
| Microsoft.Data.Sqlite 11.0.1 (Microsoft.Data.Sqlite.Core), with SQLitePCLRaw 3.0.5 (bundle_e_sqlite3, config, core, provider) and the native library of SQLite 3.53.4 (the `SQLite` package: `e_sqlite3`) | MIT (Microsoft.Data.Sqlite: © Microsoft Corporation); Apache-2.0 (SQLitePCLRaw: Copyright 2014-2025 SourceGear, LLC, https://github.com/ericsink/SQLitePCL.raw); SQLite itself is in the public domain (https://sqlite.org/copyright.html). Used unchanged, as their own files beside the programs | Reading a table of a SQLite database (`Soro.Core`) |
| LiteDB 5.0.21 | MIT (Copyright (c) Maurício David, https://www.litedb.org/). Used unchanged, as its own file beside the programs (`LiteDB.dll`) | Reading a collection of a LiteDB database (`Soro.Core`) |
| StreamJsonRpc and its dependencies (MessagePack, Nerdbank.Streams, Nerdbank.MessagePack, PolyType, Newtonsoft.Json, Microsoft.VisualStudio.Threading, Microsoft.VisualStudio.Validation, Microsoft.NET.StringTools) | MIT | The language server's JSON-RPC |
| ModelContextProtocol, ModelContextProtocol.Core | Apache-2.0 | The MCP server |
| Microsoft.Extensions.Hosting and its dependencies | MIT | Hosting the MCP server |
| SkiaSharp 4.159.0, with its native library `libSkiaSharp` (SkiaSharp.NativeAssets.Win32, .macOS, .Linux.NoDependencies) | MIT (SkiaSharp: Copyright (c) 2015-2016 Xamarin, Inc., Copyright (c) 2017-2018 Microsoft Corporation). The native library is Skia (BSD-3-Clause, Copyright (c) Google Inc.) built with other libraries (libpng, libjpeg-turbo, ICU, the DNG SDK, ANGLE and others), each under its own license: the notices of them all are the `THIRD-PARTY-NOTICES.txt` in each SkiaSharp.NativeAssets package (https://github.com/mono/SkiaSharp). Used unchanged, as its own files beside the programs | Drawing a chart as a picture, PNG and SVG, where no preview draws it (`Soro.Charts`: beside every program of Soro) |

The tests also use xunit (Apache-2.0) and Microsoft.NET.Test.Sdk (MIT); they are not shipped.

## npm packages (bundled into the VS Code extension)

`editors/vscode/out/extension.js` is bundled with esbuild and includes:

| Package | Version | License | Copyright |
|---|---|---|---|
| vscode-languageclient | 9.0.1 | MIT | Copyright (c) Microsoft Corporation |
| vscode-languageserver-protocol | 3.17.5 | MIT | Copyright (c) Microsoft Corporation |
| vscode-languageserver-types | 3.17.5 | MIT | Copyright (c) Microsoft Corporation |
| vscode-jsonrpc | 8.2.0 | MIT | Copyright (c) Microsoft Corporation |
| minimatch | 5.1.9 | ISC | Copyright (c) 2011-2023 Isaac Z. Schlueter and Contributors |
| semver | 7.8.6 | ISC | Copyright (c) Isaac Z. Schlueter and Contributors |
| brace-expansion | 2.1.8 | MIT | Copyright (c) 2013 Julian Gruber |
| balanced-match | 1.0.2 | MIT | Copyright (c) 2013 Julian Gruber |

The MIT License: Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal in the Software
without restriction, including without limitation the rights to use, copy, modify, merge,
publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to
whom the Software is furnished to do so, subject to the following conditions: The above
copyright notice and this permission notice shall be included in all copies or substantial
portions of the Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR
A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS
IN THE SOFTWARE.

The ISC License: Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above copyright notice and
this permission notice appear in all copies. THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR
DISCLAIMS ALL WARRANTIES WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR ANY SPECIAL, DIRECT,
INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR
PROFITS, WHETHER IN AN ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

## Sample pictures

The pictures under `samples/` (the landscapes in `samples/images/assets/` and the ACME logo in
`samples/acme/`) were drawn for this project and are under its license. ACME is a made-up name.
