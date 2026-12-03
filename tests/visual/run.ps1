$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$repo = (Resolve-Path (Join-Path $root '..\..')).Path
$solution = Join-Path $repo 'Md2Docx.slnx'

Write-Host 'Building...'
dotnet build $solution --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Основной путь — m2docx из PATH (bin/Debug). Если PATH не настроен,
# используем тот же бинарник напрямую.
$cliCommand = Get-Command m2docx -ErrorAction SilentlyContinue
$cli = if ($null -ne $cliCommand) {
    $cliCommand.Source
} else {
    Join-Path $repo 'src\Md2Docx.Cli\bin\Debug\net10.0\md2docx.exe'
}

if (-not (Test-Path $cli)) {
    throw "m2docx не найден ни в PATH, ни по пути $cli"
}

Get-ChildItem -Path $root -Filter '*.docsrc' | Sort-Object Name | ForEach-Object {
    $output = [System.IO.Path]::ChangeExtension($_.FullName, '.docx')
    Write-Host ''
    Write-Host "=== $($_.Name) ==="
    & $cli $_.FullName -o $output
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAILED: $($_.Name)" -ForegroundColor Red
    }
}

Write-Host ''
Write-Host 'Done. Open *.docx in Word and LibreOffice.'
