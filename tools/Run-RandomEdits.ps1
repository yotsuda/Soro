<#
.SYNOPSIS
Runs the random edits (RandomEditTests) side by side: the books and the ways their files are held, shared out among
several test processes at once.

.DESCRIPTION
One `dotnet test` went over the 78 books and ways one after another: 6 runs of 24 steps took 35 minutes with a core
or two at work. Here the tests are built once, and each of -Shares processes takes every Nth of the runs, each book,
way and number of a run one (SORO_FUZZ_SHARD=k/N: the runs of the slow book of many rows are spread over them all),
with a log of its own. 468 runs took 7 minutes in 8 shares (2026-12-21), about 4 GB at the most. Each test process has its own folder for its files (TestDirs), so they
do not clear each other's. At the end: how each share came out, every run that failed, and how long it took.

.EXAMPLE
tools/Run-RandomEdits.ps1 -From 564
tools/Run-RandomEdits.ps1 -From 564 -Runs 6 -Steps 24 -Shares 8
#>
param(
    [Parameter(Mandatory)] [int] $From,
    [int] $Runs = 6,
    [int] $Steps = 24,
    [int] $Shares = 8,
    [ValidateSet('Debug', 'Release')] [string] $Configuration = 'Debug',
    # Where the logs go (default: a new folder in %TEMP%).
    [string] $LogFolder
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$tests = Join-Path $repo 'Soro.Tests'
if (-not $LogFolder) { $LogFolder = Join-Path ([IO.Path]::GetTempPath()) "soro-random-edits-$From-$(Get-Date -Format 'yyyyMMdd-HHmmss')" }
New-Item -ItemType Directory -Force $LogFolder | Out-Null

Write-Host "Building ($Configuration)..."
dotnet build $tests -c $Configuration -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "the build failed" }

$clock = [Diagnostics.Stopwatch]::StartNew()
$started = foreach ($k in 1..$Shares) {
    $log = Join-Path $LogFolder "share-$k.log"
    $out = Join-Path $LogFolder "share-$k.out.txt"
    # (cmd's `set` for each process's own variables; stdin from NUL, as a test process waits on nothing.)
    $line = "set SORO_FUZZ=$Runs& set SORO_FUZZ_STEPS=$Steps& set SORO_FUZZ_FROM=$From& set SORO_FUZZ_SHARD=$k/$Shares& set SORO_FUZZ_LOG=$log& " +
        "dotnet test `"$tests`" -c $Configuration --no-build -nologo --filter FullyQualifiedName~RandomEditTests < NUL > `"$out`" 2>&1"
    [pscustomobject]@{ Share = $k; Process = Start-Process cmd.exe -ArgumentList '/d', '/c', $line -WindowStyle Hidden -PassThru; Log = $log; Out = $out }
}
Write-Host "$Shares shares running (runs $From to $($From + $Runs - 1), $Steps steps each); logs in $LogFolder"
$started.Process | Wait-Process
$clock.Stop()

$failed = 0
foreach ($s in $started) {
    $summary = Select-String -Path $s.Out -Pattern '合計:|Total tests|Passed!|Failed!' -ErrorAction SilentlyContinue | Select-Object -Last 1
    $bad = @(Select-String -Path $s.Log -Pattern ': FAILED|fewest steps' -ErrorAction SilentlyContinue)
    if ($s.Process.ExitCode -ne 0 -or $bad.Count -gt 0) { $failed++ }
    Write-Host ("share {0}: exit {1}  {2}" -f $s.Share, $s.Process.ExitCode, ($summary.Line ?? '(no summary)').Trim())
    $bad | ForEach-Object { Write-Host "  $($_.Line)" }
}
Write-Host ("{0} of {1} shares failed; {2:mm\:ss} in all. Next from {3}." -f $failed, $Shares, $clock.Elapsed, ($From + $Runs))
if ($failed -gt 0) { exit 1 }
