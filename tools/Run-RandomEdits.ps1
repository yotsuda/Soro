<#
.SYNOPSIS
Runs the random edits (RandomEditTests) side by side: the runs of the books and the ways their files are held, taken by
several test processes at once, each the next one left as it comes to it.

.DESCRIPTION
The tests are built once; then -Processes test processes go over the books in the same order, the book of many rows
first (its runs are half of all the time), and each run of a book and way is done by the first that claims it: a file
of the run's in a folder they share, made only if none is (SORO_FUZZ_CLAIMS). A process that is done with a long run
takes the next left, so none waits for another that was given more of the long ones (shared out beforehand, every
eighth run to each of 8, the shares took from 229 to 342 seconds of 2,215 in all). Each test process has its own
folder for its files (TestDirs), so they do not clear each other's, and a log of its own. At the end: how each came
out, every run that failed, that every run was claimed once, how long it took and the most memory the test processes
held at once.

.EXAMPLE
tools/Run-RandomEdits.ps1 -From 706
tools/Run-RandomEdits.ps1 -From 706 -Runs 24 -Steps 24 -Processes 20
#>
param(
    [Parameter(Mandatory)] [int] $From,
    [int] $Runs = 6,
    [int] $Steps = 24,
    # (All but four of the cores: the machine stays usable, and a process works mostly on one.)
    [int] $Processes = [Math]::Max(1, [Environment]::ProcessorCount - 4),
    # (Release takes about half as long: 2:52 against 5:28 of the same 468 runs. Debug also holds the names a formula is
    # looked at by against what its rows read, NamesAgainstRows, which Release does not.)
    [ValidateSet('Debug', 'Release')] [string] $Configuration = 'Debug',
    # Where the logs go (default: a new folder in %TEMP%).
    [string] $LogFolder
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$tests = Join-Path $repo 'Soro.Tests'
if (-not $LogFolder) { $LogFolder = Join-Path ([IO.Path]::GetTempPath()) "soro-random-edits-$From-$(Get-Date -Format 'yyyyMMdd-HHmmss')" }
$claims = Join-Path $LogFolder 'claims'
New-Item -ItemType Directory -Force $claims | Out-Null

Write-Host "Building ($Configuration)..."
dotnet build $tests -c $Configuration -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "the build failed" }
# (The tests' assembly itself, not the project: `dotnet test` of the project took 31 seconds to begin, even with
# --no-build, and 20 at once a minute and a half; of the assembly, a second.)
$assembly = Get-ChildItem (Join-Path $tests "bin/$Configuration") -Recurse -Filter Soro.Tests.dll | Sort-Object LastWriteTime | Select-Object -Last 1
if (-not $assembly) { throw "no Soro.Tests.dll under bin/$Configuration" }

$clock = [Diagnostics.Stopwatch]::StartNew()
$began = Get-Date
$started = foreach ($k in 1..$Processes) {
    $log = Join-Path $LogFolder "process-$k.log"
    $out = Join-Path $LogFolder "process-$k.out.txt"
    # (cmd's `set` for each process's own variables; stdin from NUL, as a test process waits on nothing.)
    $line = "set SORO_FUZZ=$Runs& set SORO_FUZZ_STEPS=$Steps& set SORO_FUZZ_FROM=$From& set SORO_FUZZ_CLAIMS=$claims& set SORO_FUZZ_LOG=$log& " +
        "dotnet test `"$($assembly.FullName)`" --filter FullyQualifiedName~RandomEditTests < NUL > `"$out`" 2>&1"
    [pscustomobject]@{ Number = $k; Process = Start-Process cmd.exe -ArgumentList '/d', '/c', $line -WindowStyle Hidden -PassThru; Log = $log; Out = $out }
}
Write-Host "$Processes processes running (runs $From to $($From + $Runs - 1), $Steps steps each); logs in $LogFolder"

# (The memory of the test processes begun here, all together, every two seconds: the most is said at the end.)
$most = 0
while ($started.Process | Where-Object { -not $_.HasExited }) {
    $now = (Get-Process testhost -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -ge $began } | Measure-Object WorkingSet64 -Sum).Sum
    if ($now -gt $most) { $most = $now }
    Start-Sleep -Seconds 2
}
$clock.Stop()

$failed = 0
foreach ($s in $started) {
    $summary = Select-String -Path $s.Out -Pattern '合計:|Total tests|Passed!|Failed!' -ErrorAction SilentlyContinue | Select-Object -Last 1
    # (By its letters as they are: `book: failed moved to used_2.soro` is an edit of a table named `failed`.)
    $bad = @(Select-String -Path $s.Log -Pattern ': FAILED|fewest steps' -CaseSensitive -ErrorAction SilentlyContinue)
    $done = @(Select-String -Path $s.Log -Pattern ': begun$' -ErrorAction SilentlyContinue).Count
    if ($s.Process.ExitCode -ne 0 -or $bad.Count -gt 0) { $failed++ }
    Write-Host ("process {0}: exit {1}, {2} runs  {3}" -f $s.Number, $s.Process.ExitCode, $done, ($summary.Line ?? '(no summary)').Trim())
    $bad | ForEach-Object { Write-Host "  $($_.Line)" }
}
# (Every run of every book and way, claimed once: the claims are the runs there are.)
$claimed = @(Get-ChildItem $claims -File).Count
$cases = @(Select-String -Path $started[0].Out -Pattern '合計:\s*(\d+)|Total:\s*(\d+)' -ErrorAction SilentlyContinue | Select-Object -Last 1)
Write-Host ("{0} runs claimed{1}; the test processes held {2:N1} GB at the most." -f $claimed,
    ($cases.Count -gt 0 ? " of $([int]($cases[0].Matches[0].Groups[1].Value + $cases[0].Matches[0].Groups[2].Value) * $Runs)" : ''), ($most / 1GB))
Write-Host ("{0} of {1} processes failed; {2:mm\:ss} in all. Next from {3}." -f $failed, $Processes, $clock.Elapsed, ($From + $Runs))
if ($failed -gt 0) { exit 1 }
