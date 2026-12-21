# Runs the extension's tests in a real VS Code (editors/vscode/test/e2e): the installed VS Code is
# started on a profile and an extensions folder of its own, in %TEMP%, with the extension loaded
# from the repository. Nothing is installed, and the user's settings and extensions are neither
# read nor changed. A window opens while the tests run and closes when they end.
#
# The clipboard is used by the tests (a paste reads it); its text is put back at the end.
#
# Usage: pwsh tools/Test-Extension.ps1 [-TimeoutSeconds 180] [-Build] [-CodeExe PATH]
# Build first: the solution (the server is taken from editors/vscode/server if tools/Package-And-Install.ps1
# put one there, else from Soro.Lsp's Debug build) and `npm run build` in editors/vscode.
# -Build: the server of Soro.Lsp's Debug build is used, though one is in editors/vscode/server (made by an earlier
# package, and older than the code being tested): the profile of the run is told its path (soro.server.path).

# -CodeExe: the Code.exe to run, in place of the installed one (CI runs one unpacked from VS Code's zip: ci.yml).

param([int]$TimeoutSeconds = 180, [switch]$Build, [string]$CodeExe)

$ErrorActionPreference = 'Stop'
$extension = Join-Path $PSScriptRoot '..\editors\vscode' | Resolve-Path
$tests = Join-Path $extension 'test\e2e'

if ($CodeExe) {
    $code = (Resolve-Path $CodeExe).Path
}
else {
    $cli = (Get-Command code.cmd, code -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (-not $cli) { throw 'VS Code (the `code` command) was not found.' }
    $code = Join-Path (Split-Path (Split-Path $cli)) 'Code.exe'
    if (-not (Test-Path $code)) { throw "Code.exe was not found beside $cli." }
}

# What an earlier run could not delete (it was stopped, or a file was still held) is deleted now.
Get-ChildItem ([System.IO.Path]::GetTempPath()) -Directory -Filter 'soro-e2e-*' -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddHours(-1) } |
    ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }

$scratch = Join-Path ([System.IO.Path]::GetTempPath()) "soro-e2e-vscode-$PID"
$result = Join-Path $scratch 'result.txt'
New-Item -ItemType Directory $scratch -Force | Out-Null
if ($Build) {
    $server = Join-Path $PSScriptRoot '..\Soro.Lsp\bin\Debug\net10.0\soro-lsp.exe' | Resolve-Path
    $settings = Join-Path $scratch 'user\User'
    New-Item -ItemType Directory $settings -Force | Out-Null
    @{ 'soro.server.path' = "$server" } | ConvertTo-Json | Set-Content (Join-Path $settings 'settings.json') -Encoding utf8
}

$exitCode = 1
$env:SORO_E2E_RESULT = $result
Remove-Item Env:ELECTRON_RUN_AS_NODE -ErrorAction SilentlyContinue
try {
    $process = Start-Process $code -PassThru -ArgumentList @(
        "--extensionDevelopmentPath=`"$extension`"",
        "--extensionTestsPath=`"$tests`"",
        "--user-data-dir=`"$(Join-Path $scratch 'user')`"",
        "--extensions-dir=`"$(Join-Path $scratch 'extensions')`"",
        '--disable-workspace-trust', '--skip-welcome', '--skip-release-notes', '--disable-updates', '--new-window')
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        $process.Kill($true)
        Write-Host "VS Code did not finish in $TimeoutSeconds seconds; it was stopped."
    }
    if (Test-Path $result) { Get-Content $result -Encoding utf8 } else { Write-Host 'The tests wrote no result: the extension did not start them.' }
    $passed = (Test-Path $result) -and (Get-Content $result -Encoding utf8 | Select-Object -Last 1) -eq 'ALL PASSED'
    $exitCode = if ($passed) { 0 } else { 1 }
}
finally {
    Remove-Item Env:SORO_E2E_RESULT -ErrorAction SilentlyContinue
    # Everything of the run is in $scratch (the profile, and the folders the tests made): deleted, tried again
    # for a few seconds while VS Code's processes let go of their files.
    for ($try = 0; $try -lt 20 -and (Test-Path $scratch); $try++) {
        Start-Sleep -Milliseconds 500
        Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $scratch) { Write-Host "Could not delete $scratch (something still holds a file in it): the next run deletes it." }
}
exit $exitCode
