# Calculates the sample books with the CLI and writes each as test/data/<name>.js, for test/harness.html.
# Usage: pwsh test/Make-HarnessData.ps1     (build the solution first: it runs Soro.Cli's Debug build)

$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '..\..\..' | Resolve-Path
$cli = Join-Path $repo 'Soro.Cli\bin\Debug\net10.0\soro.dll'
$data = Join-Path $PSScriptRoot 'data'
New-Item -ItemType Directory $data -Force | Out-Null

foreach ($book in Get-ChildItem (Join-Path $repo 'samples') -Recurse -Filter *.soro) {
    $json = (dotnet $cli check $book.FullName --json --rows 500) -join "`n"
    $target = Join-Path $data "$($book.BaseName).js"
    [System.IO.File]::WriteAllText($target, "window.__book = $json;`n", [System.Text.UTF8Encoding]::new($false))
    Write-Host "wrote $target"
}
