# Has Excel open a workbook that `soro export` wrote, and compares what Excel calculates with what
# the book calculated. Every formula cell in the file carries the book's result beside its formula;
# Excel calculates all of them again on opening, so the two can be read side by side.
#
# It needs Excel on this machine. Excel is started hidden, opens the file read-only, and is closed
# again; nothing is saved.
#
# Usage: pwsh tools/Check-Xlsx.ps1 BOOK.soro [...] [-Show 40]     (build the solution first: it runs Soro.Cli's Debug build)
# Of each book the first 8 cells that differ are shown: -Show says how many.
# Exit code 0 when every formula of every book agrees and Excel did not have to repair a file.

[CmdletBinding(PositionalBinding = $false)]
param([Parameter(Mandatory, Position = 0, ValueFromRemainingArguments)][string[]]$Books, [int]$Show = 8)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$cli = Join-Path $PSScriptRoot '..\Soro.Cli\bin\Debug\net10.0\soro.dll' | Resolve-Path
$scratch = Join-Path ([System.IO.Path]::GetTempPath()) "soro-xlsx-$PID"
New-Item -ItemType Directory $scratch -Force | Out-Null

# The formula cells of a workbook as written: sheet, address, formula and the result written beside it.
function Read-Formulas([string]$path) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($path)
    try {
        $read = { param($name) $r = [System.IO.StreamReader]::new($zip.GetEntry($name).Open()); try { [xml]$r.ReadToEnd() } finally { $r.Dispose() } }
        $workbook = & $read 'xl/workbook.xml'
        $n = 0
        foreach ($sheet in $workbook.workbook.sheets.sheet) {
            $n++
            $xml = & $read "xl/worksheets/sheet$n.xml"
            foreach ($row in $xml.worksheet.sheetData.row) {
                foreach ($c in $row.c) {
                    if (-not $c.f) { continue }
                    $formula = if ($c.f -is [string]) { $c.f } else { $c.f.InnerText }
                    [pscustomobject]@{ Sheet = $sheet.name; Address = $c.r; Formula = $formula; Type = $c.t; Written = $c.v }
                }
            }
        }
    }
    finally { $zip.Dispose() }
}

$failed = 0
$excel = New-Object -ComObject Excel.Application
try {
    $excel.Visible = $false
    $excel.DisplayAlerts = $false
    foreach ($book in $Books) {
        $name = [System.IO.Path]::GetFileNameWithoutExtension($book)
        $xlsx = Join-Path $scratch "$name.xlsx"
        $said = dotnet $cli export (Resolve-Path $book) $xlsx
        Write-Host "== $name"
        $said | ForEach-Object { Write-Host "   $_" }

        $cells = @(Read-Formulas $xlsx)
        $wb = $excel.Workbooks.Open($xlsx, 0, $true)
        try {
            # A file Excel had to repair opens under a name that says so.
            $caption = $excel.ActiveWindow.Caption
            if ($caption -notlike "$name*" -or $caption -match '\[.*(Repaired|修復).*\]') { Write-Host "   ! Excel repaired the file: '$caption'"; $failed++ }
            $excel.CalculateFull()

            $differ = 0
            foreach ($cell in $cells) {
                $range = $wb.Worksheets.Item($cell.Sheet).Range($cell.Address)
                $value = $range.Value2
                $excelSays = if ($value -is [double]) { $value } elseif ($value -is [bool]) { [double][int]$value } elseif ($null -eq $value) { '' } elseif ($value -is [int]) { "#error $($range.Text)" } else { [string]$value }
                $bookSays = if ($null -eq $cell.Written) { '' } elseif ($cell.Type -eq 'str') { [string]$cell.Written } else { [double]::Parse($cell.Written, [cultureinfo]::InvariantCulture) }
                $same = if ($excelSays -is [double] -and $bookSays -is [double]) {
                    # Excel calculates in binary floating point, the book in decimal: equal to twelve digits is equal.
                    # A length of time is days there, and 1e-9 of a day is 86 µs: it is held against the book by its
                    # seconds (6 min 30 s that Excel had as 390.000001 s passed for the same). A day and time, which
                    # Excel holds to the microsecond or so, to 2 µs.
                    $format = [string]$range.NumberFormat
                    if ($format -match '[yd]' -and $format -match '[hs]') { [Math]::Abs($excelSays - $bookSays) * 86400 -le 2e-6 }
                    elseif ($format -match '[hs]') { [Math]::Abs($excelSays - $bookSays) * 86400 -le 1e-9 * [Math]::Max(1.0, [double][Math]::Abs($bookSays) * 86400) }
                    else { [Math]::Abs($excelSays - $bookSays) -le 1e-9 * [Math]::Max(1.0, [double][Math]::Abs($bookSays)) }
                } else { "$excelSays" -ceq "$bookSays" }
                if (-not $same) {
                    $differ++
                    if ($differ -le $Show) { Write-Host "   ! $($cell.Sheet)!$($cell.Address): Excel $excelSays, the book $bookSays   =$($cell.Formula)" }
                }
            }
            Write-Host "   $($cells.Count) formulas; $($cells.Count - $differ) agree with the book, $differ differ"
            if ($differ -gt 0) { $failed++ }
        }
        finally { $wb.Close($false) }
    }
}
finally {
    $excel.Quit()
    [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($excel)
    Remove-Item $scratch -Recurse -Force -ErrorAction SilentlyContinue
}
exit ([int]($failed -gt 0))
