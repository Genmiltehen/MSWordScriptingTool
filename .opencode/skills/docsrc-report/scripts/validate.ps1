<#
.SYNOPSIS
    Конвертирует .docsrc и группирует диагностику Md2Docx.

.DESCRIPTION
    Запускает md2docx, собирает строки error/warning, группирует их по коду
    и возвращает:
      0 — ошибок и warning'ов нет;
      1 — есть warning'и (и не указан -AllowWarnings);
      2 — есть error.

    Путь к CLI: $env:MD2DOCX, затем md2docx в PATH, затем
    src/Md2Docx.Cli/bin/{Debug,Release}/net10.0/md2docx.exe в репозитории.

.EXAMPLE
    pwsh -NoProfile -File scripts/validate.ps1 report.docsrc

.EXAMPLE
    pwsh -NoProfile -File scripts/validate.ps1 report.docsrc -AllowWarnings
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [string]$InputPath,

    [Parameter(Position = 1)]
    [string]$OutputPath,

    [switch]$AllowWarnings,

    [switch]$PassThru
)

$ErrorActionPreference = 'Stop'

function Find-RepoCli {
    param([string]$StartDirectory)

    $directory = $StartDirectory
    while ($directory) {
        if (Test-Path -LiteralPath (Join-Path $directory 'Md2Docx.slnx') -PathType Leaf) {
            foreach ($configuration in @('Debug', 'Release')) {
                $candidate = Join-Path $directory "src/Md2Docx.Cli/bin/$configuration/net10.0/md2docx.exe"
                if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                    return $candidate
                }
            }
        }

        $parent = Split-Path -Parent $directory
        if ($parent -eq $directory) {
            break
        }

        $directory = $parent
    }

    return $null
}

function Resolve-Md2Docx {
    param([string]$StartDirectory)

    if ($env:MD2DOCX -and (Test-Path -LiteralPath $env:MD2DOCX -PathType Leaf)) {
        return $env:MD2DOCX
    }

    $command = Get-Command md2docx -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    $fromInput = Find-RepoCli $StartDirectory
    if ($fromInput) {
        return $fromInput
    }

    return (Find-RepoCli $PSScriptRoot)
}

$inputFile = (Resolve-Path -LiteralPath $InputPath).Path
if (-not $OutputPath) {
    $OutputPath = [System.IO.Path]::ChangeExtension($inputFile, '.docx')
}

$cli = Resolve-Md2Docx ([System.IO.Path]::GetDirectoryName($inputFile))
if (-not $cli) {
    Write-Error @"
Не найден md2docx.
Задайте переменную окружения MD2DOCX или соберите CLI:
  dotnet build Md2Docx.slnx --nologo
"@
    exit 2
}

$lines = & $cli $inputFile -o $OutputPath 2>&1
$cliExit = $LASTEXITCODE
$text = @($lines | ForEach-Object { [string]$_ })

$errors = @()
$warnings = @()

foreach ($line in $text) {
    if ($line -match '^\s*error\s+(?<code>docsrc\.[A-Za-z0-9._-]+)\s*:?\s*(?<message>.*)$') {
        $errors += [pscustomobject]@{
            Code    = $Matches.code
            Message = $Matches.message.Trim()
        }
    }
    elseif ($line -match '^\s*warning\s+(?<code>docsrc\.[A-Za-z0-9._-]+)\s*:?\s*(?<message>.*)$') {
        $warnings += [pscustomobject]@{
            Code    = $Matches.code
            Message = $Matches.message.Trim()
        }
    }
}

Write-Host "CLI: $cli"
Write-Host "Вход:  $inputFile"
Write-Host "Выход: $OutputPath"
Write-Host ""

if ($text.Count -gt 0) {
    $text | Where-Object { $_ -notmatch '^\s*(error|warning)\s+docsrc\.' } | ForEach-Object {
        Write-Host $_
    }
}

if ($errors.Count -gt 0) {
    Write-Host "=== ERROR: $($errors.Count) ==="
    $errors | Group-Object Code | Sort-Object Name | ForEach-Object {
        Write-Host "$($_.Name) ($($_.Count))"
        $_.Group | ForEach-Object { Write-Host "  $($_.Message)" }
    }
    Write-Host ""
}

if ($warnings.Count -gt 0) {
    Write-Host "=== WARNING: $($warnings.Count) ==="
    $warnings | Group-Object Code | Sort-Object Name | ForEach-Object {
        Write-Host "$($_.Name) ($($_.Count))"
        $_.Group | Select-Object -First 3 | ForEach-Object { Write-Host "  $($_.Message)" }
        if ($_.Count -gt 3) {
            Write-Host "  ... ещё $($_.Count - 3)"
        }
    }
    Write-Host ""
}

if ($errors.Count -eq 0 -and $warnings.Count -eq 0) {
    Write-Host 'OK: ошибок и предупреждений нет.'
}

$result = if ($errors.Count -gt 0) {
    2
} elseif ($warnings.Count -gt 0 -and -not $AllowWarnings) {
    1
} else {
    0
}

if ($PassThru) {
    [pscustomobject]@{
        ExitCode = $result
        CliExit  = $cliExit
        Errors   = $errors
        Warnings = $warnings
        Output   = $OutputPath
    }
}

exit $result
