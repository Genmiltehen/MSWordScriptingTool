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

# INCLUDE_DOC-тест использует tests/interpolation.docx. Он не хранится в git,
# поэтому собираем его из tests/interpolation.docsrc перед визуальным прогоном.
$fixtureSource = Join-Path $repo 'tests\interpolation.docsrc'
$fixtureOutput = Join-Path $repo 'tests\interpolation.docx'
if (Test-Path $fixtureSource) {
    Write-Host ''
    Write-Host '=== tests/interpolation.docsrc (fixture) ==='
    & $cli $fixtureSource -o $fixtureOutput
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'FAILED: tests/interpolation.docsrc' -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

$failed = $false
Get-ChildItem -Path $root -Filter '*.docsrc' | Sort-Object Name | ForEach-Object {
    $file = $_
    $defaultOutput = [System.IO.Path]::ChangeExtension($file.FullName, '.docx')
    $output = $defaultOutput

    # Если DOCX открыт в Word/LibreOffice, пишем рядом, чтобы не падать.
    if (Test-Path $output) {
        try {
            $stream = [System.IO.File]::Open($output, 'Open', 'Write', 'None')
            $stream.Close()
        } catch {
            $output = [System.IO.Path]::ChangeExtension($file.FullName, '.new.docx')
            Write-Warning "Файл $([System.IO.Path]::GetFileName($defaultOutput)) занят; пишу $([System.IO.Path]::GetFileName($output))"
        }
    }

    Write-Host ''
    Write-Host "=== $($file.Name) ==="
    & $cli $file.FullName -o $output
    if ($LASTEXITCODE -ne 0) {
        $failed = $true
        Write-Host "FAILED: $($file.Name)" -ForegroundColor Red
    }
}

Write-Host ''
if ($failed) {
    Write-Host 'Done with failures.' -ForegroundColor Red
    exit 1
}

Write-Host 'Done. Open *.docx in Word and LibreOffice.'
