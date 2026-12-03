$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$repo = (Resolve-Path (Join-Path $root '..\..')).Path
$solution = Join-Path $repo 'Md2Docx.slnx'
$cli = Join-Path $repo 'src\Md2Docx.Cli\bin\Debug\net10.0\md2docx.dll'

Write-Host 'Building...'
dotnet build $solution --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Get-ChildItem -Path $root -Filter '*.docsrc' | Sort-Object Name | ForEach-Object {
    $output = [System.IO.Path]::ChangeExtension($_.FullName, '.docx')
    Write-Host ''
    Write-Host "=== $($_.Name) ==="
    dotnet $cli $_.FullName -o $output
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAILED: $($_.Name)" -ForegroundColor Red
    }
}

Write-Host ''
Write-Host 'Done. Open *.docx in Word and LibreOffice.'
