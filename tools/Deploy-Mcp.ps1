# Publishes the Soro MCP server (soro-mcp) to a fixed place, so an MCP client can be pointed at it
# once and keep using it across rebuilds of the repository.
#
# Usage: pwsh tools/Deploy-Mcp.ps1 [-Destination <dir>]
#   default destination: %LOCALAPPDATA%\Soro\mcp
# Register it once with Claude Code (user scope):
#   claude mcp add --scope user soro -- "<destination>\soro-mcp.exe"
#
# The server may be running (a client keeps it open): a file in use cannot be overwritten on Windows,
# but it can be renamed. So each file is published to a staging folder first, and a file that cannot be
# overwritten is renamed out of the way (*.old-<time>) before the new one is copied in. Running servers
# keep their old files; the next start runs the new build (reconnect it: /mcp in Claude Code). Old files
# are deleted on a later deploy once nothing holds them.

param([string]$Destination = (Join-Path $env:LOCALAPPDATA 'Soro\mcp'))

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\Soro.Mcp\Soro.Mcp.csproj' | Resolve-Path
$rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
$staging = Join-Path ([System.IO.Path]::GetTempPath()) "soro-mcp-staging-$PID"

try {
    dotnet publish $project -c Release -r $rid --no-self-contained -o $staging --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

    New-Item -ItemType Directory $Destination -Force | Out-Null
    Get-ChildItem $Destination -Recurse -File -Filter '*.old-*' | ForEach-Object {
        try { Remove-Item $_.FullName -Force } catch { } # still held by a running server: next time
    }

    $stamp = Get-Date -Format 'yyyyMMddHHmmss'
    $moved = 0
    foreach ($file in Get-ChildItem $staging -Recurse -File) {
        $relative = [System.IO.Path]::GetRelativePath($staging, $file.FullName)
        $target = Join-Path $Destination $relative
        New-Item -ItemType Directory (Split-Path $target) -Force | Out-Null
        try {
            Copy-Item $file.FullName $target -Force
        }
        catch [System.IO.IOException] {
            Rename-Item $target "$(Split-Path $target -Leaf).old-$stamp"
            Copy-Item $file.FullName $target -Force
            $moved++
        }
    }

    # What the place holds that this build does not is taken away: the place is the server's alone. (A build that
    # carried .NET itself left hostfxr.dll there; the server of today, which runs on the .NET that is installed, then
    # took the place for that .NET, found none of it, and did not start.) The extension's mark (.copied-from: which
    # server it copied there) stays, so the extension does not write over this build until its own server changes.
    $kept = [System.Collections.Generic.HashSet[string]]::new([string[]]@(Get-ChildItem $staging -Recurse -File | ForEach-Object { [System.IO.Path]::GetRelativePath($staging, $_.FullName) }), [System.StringComparer]::OrdinalIgnoreCase)
    $gone = 0
    foreach ($file in Get-ChildItem $Destination -Recurse -File) {
        $relative = [System.IO.Path]::GetRelativePath($Destination, $file.FullName)
        if ($kept.Contains($relative) -or $file.Name -like '*.old-*' -or $relative -eq '.copied-from') { continue }
        try { Remove-Item -LiteralPath $file.FullName -Force; $gone++ } catch { }      # held: next time
    }
    Get-ChildItem $Destination -Recurse -Directory | Sort-Object { $_.FullName.Length } -Descending | Where-Object { -not (Get-ChildItem -LiteralPath $_.FullName -Force) } | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force }
    if ($gone -gt 0) { Write-Host "$gone file(s) of an earlier build were taken away." }

    $exe = Join-Path $Destination 'soro-mcp.exe'
    Write-Host "Deployed: $exe"
    if ($moved -gt 0) { Write-Host "$moved file(s) were in use and were renamed aside: reconnect the server (/mcp in Claude Code) to run the new build." }
    Write-Host "Register once:  claude mcp add --scope user soro -- `"$exe`""
}
finally {
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
}
