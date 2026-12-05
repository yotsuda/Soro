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

    if (-not (Test-Path node_modules)) {
        npm install --no-fund --no-audit
        if ($LASTEXITCODE -ne 0) { throw 'npm install failed' }
    }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw 'npm run build failed' }

    # The license and the notices go into the package with it: they are the repository's, copied here each time so they cannot drift.
    foreach ($name in 'LICENSE', 'NOTICE', 'THIRD-PARTY-NOTICES.md') { Copy-Item (Join-Path $PSScriptRoot "..\$name") (Join-Path $extension $name) -Force }

    # No repository yet (docs/HANDOFF.md).
    $vsix = Join-Path $extension 'soro.vsix'
    npx --yes @vscode/vsce package -o $vsix --allow-missing-repository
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
