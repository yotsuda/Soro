<#
.SYNOPSIS
Stages some of the changes of a file: the hunks (with no lines of context) that match a pattern.

.DESCRIPTION
For a file that holds another session's changes beside one's own (CHANGELOG.md, docs/HANDOFF.md): the hunks of
`git diff -U0` whose text matches -Match are put in the index, the others left in the working tree. A hunk taken
after one that is left stands that many lines higher in the index than in the working tree, which is counted here
(applied as it is, with no context, git puts it at the line it names: a paragraph went into the middle of another).

Look at what was staged after: git diff --cached -U1 -- FILE

.EXAMPLE
pwsh tools/Add-HunksToIndex.ps1 CHANGELOG.md -Match '11\.449'
#>
param(
    [Parameter(Mandatory, Position = 0)] [string] $File,
    [Parameter(Mandatory)] [string] $Match
)

$ErrorActionPreference = 'Stop'
# (A patch of Japanese piped to git: UTF-8 without a mark at its head.)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.UTF8Encoding]::new($false)

$head = [Collections.Generic.List[string]]::new()
$hunks = [Collections.Generic.List[Collections.Generic.List[string]]]::new()
foreach ($line in (git diff --no-color -U0 -- $File)) {
    if ($line -like '@@*') { $hunks.Add([Collections.Generic.List[string]]::new()) }
    if ($hunks.Count -gt 0) { $hunks[-1].Add($line) } else { $head.Add($line) }
}
if ($hunks.Count -eq 0) { Write-Output "${File}: no changes"; return }

$patch = [Collections.Generic.List[string]]::new($head)
$left = 0     # how many lines the hunks left out add (less what they take away)
$taken = 0
foreach ($hunk in $hunks) {
    if ($hunk[0] -notmatch '^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@(.*)$') { throw "not a hunk: $($hunk[0])" }
    $was = if ($Matches[2]) { [int]$Matches[2] } else { 1 }
    $now = if ($Matches[4]) { [int]$Matches[4] } else { 1 }
    if (($hunk -join "`n") -match $Match) {
        # (The same match again: $Matches was overwritten by the test above.)
        $null = $hunk[0] -match '^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@(.*)$'
        $old = if ($Matches[2]) { ",$($Matches[2])" } else { '' }
        $new = if ($Matches[4]) { ",$($Matches[4])" } else { '' }
        $hunk[0] = "@@ -$($Matches[1])$old +$([int]$Matches[3] - $left)$new @@$($Matches[5])"
        $patch.AddRange($hunk)
        $taken++
    }
    else { $left += $now - $was }
}
Write-Output "${File}: $taken of $($hunks.Count) hunks staged"
if ($taken -eq 0) { return }
($patch -join "`n") + "`n" | git apply --cached --unidiff-zero -
if ($LASTEXITCODE -ne 0) { throw "git apply failed for $File" }
