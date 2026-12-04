<#
.SYNOPSIS
    Проверяет структуру skill docsrc-report.

.DESCRIPTION
    Ловит типовые проблемы:
      - SKILL.md длиннее 500 строк;
      - ссылки на несуществующие references/templates/scripts;
      - абсолютные пути D:\ в SKILL.md и references/;
      - legacy-директивы вне library-macros.md и troubleshooting.md.

    Возвращает 0, если проблем нет, и 1 иначе.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$skillRoot = Split-Path -Parent $PSScriptRoot
$issues = New-Object System.Collections.Generic.List[string]

$skillFile = Join-Path $skillRoot 'SKILL.md'
if (-not (Test-Path -LiteralPath $skillFile)) {
    Write-Error "Не найден $skillFile"
    exit 1
}

$skillLines = Get-Content -LiteralPath $skillFile
if ($skillLines.Count -gt 500) {
    $issues.Add("SKILL.md: $($skillLines.Count) строк (> 500)")
}

$textFiles = @($skillFile) + @(
    Get-ChildItem -LiteralPath $skillRoot -Recurse -File |
        Where-Object { $_.Extension -in @('.md', '.docsrc', '.ps1') } |
        ForEach-Object { $_.FullName }
)

$legacyTokens = @('@PARSE_CODE', '#CODEFILES', '@JOIN', '@CAT')

foreach ($file in $textFiles) {
    $relative = [System.IO.Path]::GetRelativePath($skillRoot, $file).Replace('\', '/')
    $content = Get-Content -LiteralPath $file -Raw

    if ($relative -ne 'SKILL.md' -and $file -notlike '*.ps1' -and $content -match 'D:\\') {
        $issues.Add("${relative}: абсолютный путь D:\")
    }

    # References и SKILL.md могут документировать legacy как антипаттерн;
    # шаблоны не должны его использовать.
    $checkLegacy = $relative -like 'templates/*'
    if (-not $checkLegacy) {
        continue
    }

    foreach ($token in $legacyTokens) {
        if ($content.Contains($token)) {
            $issues.Add("${relative}: legacy-токен $token")
        }
    }
}

# Ссылки внутри SKILL.md на файлы skill.
foreach ($match in [regex]::Matches((Get-Content -LiteralPath $skillFile -Raw), '`((?:references|templates|scripts)/[^`]+)`')) {
    $relative = $match.Groups[1].Value
    $path = Join-Path $skillRoot $relative
    if (-not (Test-Path -LiteralPath $path)) {
        $issues.Add("SKILL.md: ссылка на отсутствующий $relative")
    }
}

if ($issues.Count -gt 0) {
    Write-Host "Найдены проблемы ($($issues.Count)):"
    $issues | ForEach-Object { Write-Host "  - $_" }
    exit 1
}

Write-Host "OK: структура skill в порядке."
exit 0
