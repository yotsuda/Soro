<#
.SYNOPSIS
Runs `soro check --brief` on every book under a folder with two builds of soro, and says which books are told otherwise.

.DESCRIPTION
For seeing what a change does to books already written (the books of Soro-Lab's trials/): the checks and the findings
of each book by the build before and by the build now, one book after another (a book of large logs takes the memory
of both if they run at once). The build before is made from a worktree of the commit to compare with:

  git worktree add --detach $env:TEMP\soro-base origin/main
  dotnet build $env:TEMP\soro-base\Soro.Cli -c Release
  dotnet build Soro.Cli -c Release
  tools/Compare-Checks.ps1 -Old $env:TEMP\soro-base\Soro.Cli\bin\Release\net10.0\soro.exe
  git worktree remove $env:TEMP\soro-base

Many of those books read logs of this machine that are still written: a book whose answers differ only in numbers
(how many rows, a time) is counted apart, "but for the numbers", and is mostly a log that grew between the two runs.
What each build said of each book is kept in -Out (old\N.txt, new\N.txt, index.tsv).

--brief tells the checks and the findings alone. A change to which columns a table shows, or to a value no check
reads, is seen with -Full: the whole report of each book, with every table.

.EXAMPLE
tools/Compare-Checks.ps1 -Old C:\tmp\soro-base\Soro.Cli\bin\Release\net10.0\soro.exe
#>
param(
    [Parameter(Mandatory)] [string] $Old,
    [string] $New = (Join-Path (Split-Path $PSScriptRoot -Parent) 'Soro.Cli\bin\Release\net10.0\soro.exe'),
    [string] $Books = 'C:\MyProj\Soro-Lab\trials',
    [string] $Out = (Join-Path ([IO.Path]::GetTempPath()) "soro-compare-checks-$(Get-Date -Format 'yyyyMMdd-HHmmss')"),
    [int] $TimeoutSeconds = 120,
    # The whole report (every table with its columns and first rows), not the checks and findings alone.
    [switch] $Full
)
$ErrorActionPreference = 'Stop'
foreach ($exe in $Old, $New) { if (-not (Test-Path -LiteralPath $exe)) { throw "No soro at $exe" } }
New-Item -ItemType Directory -Force -Path $Out, "$Out\old", "$Out\new" | Out-Null

function Invoke-Check([string] $exe, [string] $book, [string] $to) {
    $psi = [Diagnostics.ProcessStartInfo]::new($exe)
    foreach ($a in @('check', $book) + @(if (-not $Full) { '--brief' })) { $psi.ArgumentList.Add($a) }
    $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.RedirectStandardInput = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8; $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $psi.UseShellExecute = $false; $psi.CreateNoWindow = $true
    $psi.WorkingDirectory = Split-Path $book
    $p = [Diagnostics.Process]::Start($psi)
    $p.StandardInput.Close()
    $so = $p.StandardOutput.ReadToEndAsync(); $se = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
        try { $p.Kill($true) } catch {}
        [IO.File]::WriteAllText($to, "TIMEOUT`n")
        return 'timeout'
    }
    $p.WaitForExit()
    [IO.File]::WriteAllText($to, $so.Result + "`n--- stderr ---`n" + $se.Result)
    return "$($p.ExitCode)"
}

# (A number, a date, a time, a place in a file: all one sign.)
function Get-Shape([string] $path) { @(Get-Content -LiteralPath $path | ForEach-Object { ($_ -replace '\d[\d,.:\-_]*', 'N').TrimEnd() } | Where-Object { $_ -ne '' }) }

$index = Join-Path $Out 'index.tsv'
"n`told`tnew`tsame`tbook" | Set-Content -LiteralPath $index -Encoding utf8
$found = Get-ChildItem -LiteralPath $Books -Recurse -Filter *.soro | Sort-Object FullName
$n = 0; $same = 0; $numbers = 0; $other = @()
foreach ($b in $found) {
    $n++
    $o = Invoke-Check $Old $b.FullName "$Out\old\$n.txt"
    $w = Invoke-Check $New $b.FullName "$Out\new\$n.txt"
    $how = if ((Get-Content -Raw -LiteralPath "$Out\old\$n.txt") -ceq (Get-Content -Raw -LiteralPath "$Out\new\$n.txt")) { $same++; 'same' }
        elseif (-not (Compare-Object (Get-Shape "$Out\old\$n.txt") (Get-Shape "$Out\new\$n.txt") -CaseSensitive)) { $numbers++; 'numbers' }
        else { $other += $n; 'differs' }
    "$n`t$o`t$w`t$how`t$($b.FullName)" | Add-Content -LiteralPath $index -Encoding utf8
    Write-Progress -Activity 'soro check, before and now' -Status "$n of $($found.Count): $($b.Name)" -PercentComplete (100 * $n / $found.Count)
}
Write-Host "$n books: $same the same, $numbers the same but for the numbers, $($other.Count) told otherwise. Kept in $Out"
foreach ($d in $other) {
    $book = (Import-Csv -LiteralPath $index -Delimiter "`t" | Where-Object n -eq "$d").book
    Write-Host "`n=== $d $book"
    Compare-Object (Get-Content -LiteralPath "$Out\old\$d.txt") (Get-Content -LiteralPath "$Out\new\$d.txt") -CaseSensitive | Select-Object -First 6 | ForEach-Object {
        $line = $_.InputObject; if ($line.Length -gt 300) { $line = $line.Substring(0, 300) + '…' }
        Write-Host "$($_.SideIndicator) $line"
    }
}
