<#
.SYNOPSIS
    Синхронизирует skill docsrc-report из репозитория в глобальную папку OpenCode.

.DESCRIPTION
    Источник истины — .opencode/skills/docsrc-report в репозитории.
    Скрипт зеркально копирует его в ~/.config/opencode/skills/docsrc-report.

    Если глобальная папка скиллов не существует, скрипт завершается с ошибкой
    и подсказкой положить skill туда вручную: политика OpenCode такова, что
    папку скиллов создаёт пользователь.

.PARAMETER SkillsRoot
    Необязательный путь к глобальной папке скиллов OpenCode.
    По умолчанию: $XDG_CONFIG_HOME/opencode/skills или ~/.config/opencode/skills.

.EXAMPLE
    pwsh -NoProfile -File scripts/sync-docsrc-skill.ps1
#>
[CmdletBinding()]
param(
    [string]$SkillsRoot
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$source = Join-Path $repoRoot '.opencode/skills/docsrc-report'
$skillName = 'docsrc-report'

if (-not (Test-Path -LiteralPath $source -PathType Container)) {
    Write-Error @"
Не найден исходный skill в репозитории:
  $source

Создайте каталог .opencode/skills/$skillName и повторите запуск.
"@
    exit 1
}

if (-not $SkillsRoot) {
    $configRoot = if ($env:XDG_CONFIG_HOME) {
        $env:XDG_CONFIG_HOME
    } else {
        Join-Path $HOME '.config'
    }

    $SkillsRoot = Join-Path $configRoot 'opencode/skills'
}

if (-not (Test-Path -LiteralPath $SkillsRoot -PathType Container)) {
    Write-Error @"
Папка скиллов OpenCode не найдена:
  $SkillsRoot

Создайте её и положите skill вручную:
  $SkillsRoot\$skillName

После этого скрипт сможет синхронизировать skill из репозитория.
"@
    exit 1
}

$destination = Join-Path $SkillsRoot $skillName

if (Test-Path -LiteralPath $destination) {
    Remove-Item -LiteralPath $destination -Recurse -Force
}

Copy-Item -LiteralPath $source -Destination $destination -Recurse -Force

$fileCount = @(Get-ChildItem -LiteralPath $destination -Recurse -File).Count

Write-Host 'OK: skill синхронизирован.'
Write-Host "  источник: $source"
Write-Host "  цель:     $destination"
Write-Host "  файлов:   $fileCount"
