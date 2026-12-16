# Has Word open a page that `soro export --tab PAGE out.docx` wrote, and says what Word found in it: that it opened
# (a file Word has to repair does not open here), its pages, headings, tables, pictures and lists. With -Pdf, Word
# prints each to a PDF beside it, to look at.
#
# It needs Word on this machine. Word is started hidden, opens the file read-only, and is closed again; nothing is
# saved over the document.
#
# Usage: pwsh tools/Check-Docx.ps1 BOOK.soro PAGE [-Pdf] [-Out FOLDER] [-Sources] [-Evidence]
#        (build the solution first: it runs Soro.Cli's Debug build)
# Exit code 0 when Word opened the document.

param(
    [Parameter(Mandatory)][string]$Book,
    [Parameter(Mandatory)][string]$Page,
    [string]$Out = (Join-Path ([System.IO.Path]::GetTempPath()) "soro-docx-$PID"),
    [switch]$Pdf,
    [switch]$Sources,
    [switch]$Evidence
)

$ErrorActionPreference = 'Stop'
$cli = Join-Path $PSScriptRoot '..\Soro.Cli\bin\Debug\net10.0\soro.dll' | Resolve-Path
New-Item -ItemType Directory $Out -Force | Out-Null
$docx = Join-Path $Out ([System.IO.Path]::GetFileNameWithoutExtension($Book) + "-$Page.docx")
$more = @(); if ($Sources) { $more += '--sources' }; if ($Evidence) { $more += '--evidence' }
dotnet $cli export $Book $docx --tab $Page --force @more
if ($LASTEXITCODE -ne 0) { exit 1 }

$word = New-Object -ComObject Word.Application
$word.Visible = $false
$word.DisplayAlerts = 0
try {
    # (OpenAndRepair false: a file that is not sound is an error here, not a file put right without a word.)
    $document = $word.Documents.Open($docx, $false, $true, $false, '', '', $false, '', '', 0, 0, $false, $false)
    try {
        $headings = @($document.Paragraphs | Where-Object { $_.OutlineLevel -lt 10 })
        $listed = @($document.Paragraphs | Where-Object { $_.Range.ListFormat.ListType -ne 0 })
        "   pages $($document.ComputeStatistics(2)), headings $($headings.Count), tables $($document.Tables.Count), pictures $($document.InlineShapes.Count), list items $($listed.Count), links $($document.Hyperlinks.Count)"
        foreach ($heading in $headings) { "   heading $($heading.OutlineLevel): $($heading.Range.Text.Trim())" }
        if ($Pdf) {
            $printed = [System.IO.Path]::ChangeExtension($docx, '.pdf')
            $document.ExportAsFixedFormat($printed, 17)
            "   $printed"
        }
    }
    finally { $document.Close($false) }
}
catch { Write-Error "Word did not open ${docx}: $_"; exit 1 }
finally { $word.Quit(); [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($word) }
exit 0
