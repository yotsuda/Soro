# Builds the Soro VS Code extension with the language server inside it, and installs it into this
# machine's VS Code.
#
# Run it after changing the engine (Soro.Core / Soro.Lsp) or the extension (editors/vscode),
# then run "Developer: Reload Window" in the open VS Code windows. Open windows run the server from a
# copy in %TEMP%, so the reinstall can overwrite the installed one while they are open.
#
# Usage: pwsh tools/Package-And-Install.ps1 [-NoInstall]
#   -NoInstall  build editors/vscode/soro.vsix only, don't install it

param([switch]$NoInstall)

$ErrorActionPreference = 'Stop'
$extension = Join-Path $PSScriptRoot '..\editors\vscode' | Resolve-Path
Push-Location $extension
try {
    # The language server ships in server/: framework-dependent here (.NET 10 must be installed),
    # for this machine only.
    if (Test-Path server) { Remove-Item server -Recurse -Force }
    $rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
    dotnet publish ..\..\Soro.Lsp\Soro.Lsp.csproj -c Release -r $rid --no-self-contained -o server --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
    # The MCP server ships in the same folder (it shares every file both have). The command
    # "Add the MCP Server to Claude Code" copies server/ out to a place of its own.
    dotnet publish ..\..\Soro.Mcp\Soro.Mcp.csproj -c Release -r $rid --no-self-contained -o server --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed (mcp)' }
    # And the command line: the extension puts server/ on the PATH of VS Code's terminals.
    dotnet publish ..\..\Soro.Cli\Soro.Cli.csproj -c Release -r $rid --no-self-contained -o server --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed (cli)' }

    if (-not (Test-Path node_modules/@vscode/vsce)) {
        npm install --no-fund --no-audit
        if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
    }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw 'npm run build failed' }

    # The license, the notices and the changelog go into the package with it: they are the repository's, copied here each time so they cannot drift.
    foreach ($name in 'LICENSE', 'NOTICE', 'THIRD-PARTY-NOTICES.md', 'CHANGELOG.md') { Copy-Item (Join-Path $PSScriptRoot "..\$name") (Join-Path $extension $name) -Force }

    $vsix = Join-Path $extension 'soro.vsix'
    npx --no vsce package -o $vsix
    if ($LASTEXITCODE -ne 0) { throw 'vsce package failed' }

    if (-not $NoInstall) {
        code --install-extension $vsix --force
        if ($LASTEXITCODE -ne 0) { throw 'code --install-extension failed' }
        Write-Host 'Installed. Run "Developer: Reload Window" in the open VS Code windows.'
    }
}
finally {
    Pop-Location
}
