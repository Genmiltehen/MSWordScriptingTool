#Requires -Version 5.1
<#
.SYNOPSIS
    Полный цикл обновления LSP: сборка ядра и сервера -> VSIX -> установка в VS Code.

.DESCRIPTION
    1. dotnet build Md2Docx.slnx
    2. npm run package (compile + dotnet publish -> server/ + VSIX)
    3. Останавливает запущенные процессы Md2Docx.Lsp.dll
    4. Пытается code --install-extension --force
    5. Если VS Code держит расширение (EPERM / "Please restart VS Code"),
       копирует собранные DLL напрямую в папку установленного расширения.
    6. Проверяет, что установленная DLL совпадает со свежесобранной.

    Запуск из любого каталога:
        pwsh -File vscode-docsrc/update-lsp.ps1

    Или через npm (из vscode-docsrc):
        npm run update:lsp
#>

$ErrorActionPreference = 'Stop'

$extensionDir = $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $extensionDir '..')).Path
$vsix = Join-Path $extensionDir 'docsrc-language-support.vsix'
$serverDir = Join-Path $extensionDir 'server'
$installedRoot = Join-Path $env:USERPROFILE '.vscode\extensions'
$installedDir = Join-Path $installedRoot 'local.docsrc-language-support-0.1.0'
$installedServer = Join-Path $installedDir 'server'

function Write-Step([string]$message) {
    Write-Host "`n==> $message" -ForegroundColor Cyan
}

function Write-Ok([string]$message) {
    Write-Host "    OK: $message" -ForegroundColor Green
}

function Write-Warn([string]$message) {
    Write-Host "    WARN: $message" -ForegroundColor Yellow
}

function Stop-LspProcesses {
    $processes = @(Get-CimInstance Win32_Process -Filter "Name = 'dotnet.exe'" |
        Where-Object { $_.CommandLine -like '*Md2Docx.Lsp.dll*' })

    foreach ($process in $processes) {
        try {
            Stop-Process -Id $process.ProcessId -Force -ErrorAction Stop
            Write-Ok "Остановлен процесс $($process.ProcessId)"
        }
        catch {
            Write-Warn "Не удалось остановить процесс $($process.ProcessId): $($_.Exception.Message)"
        }
    }

    if ($processes.Count -eq 0) {
        Write-Ok 'Активных LSP-процессов нет'
    }
}

function Get-CodeCommand {
    $command = Get-Command 'code.cmd' -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    $command = Get-Command 'code' -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    foreach ($candidate in @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Microsoft VS Code\bin\code.cmd'),
        (Join-Path $env:ProgramFiles 'Microsoft VS Code\bin\code.cmd')
    )) {
        if (Test-Path $candidate) { return $candidate }
    }
    return $null
}

# ---------------------------------------------------------------------------
Write-Step 'Проверка окружения'
foreach ($tool in @('dotnet', 'npm', 'node')) {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
        throw "Не найден $tool. Установите необходимые инструменты и повторите."
    }
}
Write-Ok 'dotnet, npm, node найдены'

# ---------------------------------------------------------------------------
Write-Step 'Сборка решения (Debug)'
Push-Location $repoRoot
try {
    & dotnet build Md2Docx.slnx --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet build завершился с кодом $LASTEXITCODE" }
}
finally {
    Pop-Location
}
Write-Ok 'Md2Docx.slnx собран'

# ---------------------------------------------------------------------------
Write-Step 'Упаковка расширения (compile + publish -> VSIX)'
Push-Location $extensionDir
try {
    & npm run package
    if ($LASTEXITCODE -ne 0) { throw "npm run package завершился с кодом $LASTEXITCODE" }
}
finally {
    Pop-Location
}
if (-not (Test-Path $vsix)) { throw "VSIX не создан: $vsix" }
Write-Ok "VSIX создан: $vsix"

# ---------------------------------------------------------------------------
Write-Step 'Остановка запущенных LSP-серверов'
Stop-LspProcesses

# ---------------------------------------------------------------------------
Write-Step 'Установка расширения в VS Code'
$code = Get-CodeCommand
$installed = $false

if ($code) {
    try {
        $output = & $code --install-extension $vsix --force 2>&1 | Out-String
        if ($LASTEXITCODE -eq 0) {
            $installed = $true
            Write-Ok 'Расширение установлено через code --install-extension'
        }
        else {
            Write-Warn "code --install-extension не смог установить расширение:"
            Write-Host ($output -replace '(?m)^', '    ') -ForegroundColor DarkYellow
        }
    }
    catch {
        Write-Warn "Ошибка вызова code CLI: $($_.Exception.Message)"
    }
}
else {
    Write-Warn 'code CLI не найден — будет использовано прямое копирование'
}

# ---------------------------------------------------------------------------
Write-Step 'Прямое копирование DLL в установленное расширение (fallback)'
if (-not (Test-Path $installedServer)) {
    throw "Папка установленного расширения не найдена: $installedServer`nСначала установите VSIX вручную: code --install-extension `"$vsix`""
}

# Повторно останавливаем процесс: code CLI мог его перезапустить.
Stop-LspProcesses

$copied = 0
foreach ($file in @(
    'Md2Docx.Lsp.dll',
    'Md2Docx.Lsp.deps.json',
    'Md2Docx.Lsp.runtimeconfig.json',
    'Md2Docx.Lib.dll'
)) {
    $source = Join-Path $serverDir $file
    $target = Join-Path $installedServer $file
    if (-not (Test-Path $source)) {
        Write-Warn "Нет исходного файла $file — пропущен"
        continue
    }
    try {
        Copy-Item -Path $source -Destination $target -Force -ErrorAction Stop
        $copied++
    }
    catch {
        Write-Warn "Не удалось скопировать ${file}: $($_.Exception.Message)"
    }
}
Write-Ok "Скопировано файлов: $copied"

# Клиентская часть тоже может измениться.
foreach ($file in @('package.json', 'README.md', 'LICENSE.txt')) {
    $source = Join-Path $extensionDir $file
    $target = Join-Path $installedDir $file
    if (Test-Path $source) {
        Copy-Item -Path $source -Destination $target -Force -ErrorAction SilentlyContinue
    }
}
Copy-Item -Path (Join-Path $extensionDir 'out\*') -Destination (Join-Path $installedDir 'out') -Force -Recurse -ErrorAction SilentlyContinue

# ---------------------------------------------------------------------------
Write-Step 'Проверка результата'
$sourceDll = Get-Item (Join-Path $serverDir 'Md2Docx.Lsp.dll')
$targetDll = Get-Item (Join-Path $installedServer 'Md2Docx.Lsp.dll')
$sourceLib = Get-Item (Join-Path $serverDir 'Md2Docx.Lib.dll')
$targetLib = Get-Item (Join-Path $installedServer 'Md2Docx.Lib.dll')

Write-Host "    server/Md2Docx.Lsp.dll : $($sourceDll.LastWriteTime.ToString('HH:mm:ss')) [$($sourceDll.Length)]" -ForegroundColor Gray
Write-Host "    installed Md2Docx.Lsp.dll: $($targetDll.LastWriteTime.ToString('HH:mm:ss')) [$($targetDll.Length)]" -ForegroundColor Gray
Write-Host "    server/Md2Docx.Lib.dll  : $($sourceLib.LastWriteTime.ToString('HH:mm:ss')) [$($sourceLib.Length)]" -ForegroundColor Gray
Write-Host "    installed Md2Docx.Lib.dll : $($targetLib.LastWriteTime.ToString('HH:mm:ss')) [$($targetLib.Length)]" -ForegroundColor Gray

if ($sourceDll.Length -ne $targetDll.Length -or $sourceLib.Length -ne $targetLib.Length) {
    throw 'Установленные DLL отличаются от собранных. Перезапустите VS Code и повторите скрипт.'
}

Write-Ok 'Установленные DLL совпадают со свежесобранными'

Write-Host "`nГотово. В VS Code выполните 'Developer: Reload Window', чтобы подхватить новый сервер." -ForegroundColor Green
