# Stages part of a file that two sessions changed: the hunks of its diff whose changed lines do not match -Theirs
# (a regex, case-sensitive). The other hunks stay in the working tree, unstaged, for the session that made them.
# The diff is written and read as bytes (UTF-8, line ends as they are): nothing of it passes through the console.
#
# Usage: pwsh tools/Stage-Hunks.ps1 -File editors/vscode/media/grid.js -Theirs 'pair|TAB_MARKS'
# Then look: `git diff --cached --stat` is what was staged, `git diff --stat` what was left.
# (Hunks are as `git diff` cuts them, three lines around each change: changes of the two sessions closer than that are
# one hunk, and it is left out whole when any line of it matches. -Context 0 cuts at every unchanged line: for
# changes of the two a line or two apart.)
param([Parameter(Mandatory)][string]$File, [Parameter(Mandatory)][string]$Theirs, [int]$Context = 3)

$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..' | Resolve-Path
$name = $File -replace '[\\/]', '_'
$whole = Join-Path ([System.IO.Path]::GetTempPath()) "soro-stage-whole-$PID-$name.patch"
$patch = Join-Path ([System.IO.Path]::GetTempPath()) "soro-stage-mine-$PID-$name.patch"
try {
    git -C $repo diff --no-color "-U$Context" "--output=$whole" -- $File
    $utf8 = [System.Text.UTF8Encoding]::new($false)
    $lines = [System.IO.File]::ReadAllText($whole, $utf8).Split("`n")
    if ($lines.Count -lt 3) { throw "no diff for $File" }
    $head = [System.Collections.Generic.List[string]]::new()
    $hunks = [System.Collections.Generic.List[object]]::new()
    $current = $null
    foreach ($line in $lines) {
        if ($line.StartsWith('@@')) { $current = [System.Collections.Generic.List[string]]::new(); $hunks.Add($current) }
        if ($null -eq $current) { $head.Add($line) } else { $current.Add($line) }
    }
    # Each hunk says where it stands in the file as it will be (`+c,d`): with the hunks before it that are left out,
    # that is so many lines less. (A hunk that only adds lines is placed by that number when there are no lines around
    # it, -Context 0: left as it was, the lines went in a few lines too far down.)
    $kept = [System.Collections.Generic.List[string]]::new()
    $kept.AddRange($head)
    $staged = 0; $left = 0
    foreach ($hunk in $hunks) {
        $at = [regex]::Match($hunk[0], '^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@(.*)$')
        if (-not $at.Success) { throw "a hunk of $File is not read: $($hunk[0])" }
        $old = $at.Groups[2].Success ? [int]$at.Groups[2].Value : 1
        $new = $at.Groups[4].Success ? [int]$at.Groups[4].Value : 1
        if (@($hunk | Where-Object { $_ -cmatch '^[+-]' -and $_ -cmatch $Theirs }).Count) { $left += $new - $old; continue }
        $staged++
        $kept.Add("@@ -$($at.Groups[1].Value),$old +$([int]$at.Groups[3].Value - $left),$new @@$($at.Groups[5].Value)")
        $kept.AddRange([string[]]($hunk | Select-Object -Skip 1))
    }
    "{0}: {1} hunks, {2} staged" -f $File, $hunks.Count, $staged
    if ($staged -eq 0) { return }
    $text = $kept -join "`n"
    if (-not $text.EndsWith("`n")) { $text += "`n" }
    [System.IO.File]::WriteAllText($patch, $text, $utf8)
    if ($Context -eq 0) { git -C $repo apply --cached --unidiff-zero $patch } else { git -C $repo apply --cached $patch }
    if ($LASTEXITCODE -ne 0) { throw "git apply failed for $File" }
}
finally {
    Remove-Item $whole, $patch -ErrorAction SilentlyContinue
}
