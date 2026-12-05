# Runs the extension's tests in a real VS Code (editors/vscode/test/e2e): the installed VS Code is
# started on a profile and an extensions folder of its own, in %TEMP%, with the extension loaded
# from the repository. Nothing is installed, and the user's settings and extensions are neither
# read nor changed. A window opens while the tests run and closes when they end.
#
# The clipboard is used by the tests (a paste reads it); its text is put back at the end.
#
# Usage: pwsh tools/Test-Extension.ps1 [-TimeoutSeconds 180]
# Build first: the solution (the server is taken from editors/vscode/server if tools/Package-And-Install.ps1
# put one there, else from Soro.Lsp's Debug build) and `npm run build` in editors/vscode.

param([int]$TimeoutSeconds = 180)

$ErrorActionPreference = 'Stop'
$extension = Join-Path $PSScriptRoot '..\editors\vscode' | Resolve-Path
$tests = Join-Path $extension 'test\e2e'

$cli = (Get-Command code.cmd, code -ErrorAction SilentlyContinue | Select-Object -First 1).Source
if (-not $cli) { throw 'VS Code (the `code` command) was not found.' }
$code = Join-Path (Split-Path (Split-Path $cli)) 'Code.exe'
if (-not (Test-Path $code)) { throw "Code.exe was not found beside $cli." }

$scratch = Join-Path ([System.IO.Path]::GetTempPath()) "soro-e2e-vscode-$PID"
$result = Join-Path $scratch 'result.txt'
New-Item -ItemType Directory $scratch -Force | Out-Null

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
    Start-Sleep -Milliseconds 500
    Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
}
exit $exitCode
