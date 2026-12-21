#Requires -Version 7.0
<#
.SYNOPSIS
    Собирает установщик Icon Manager (Inno Setup 6) в artifacts\installer.
.DESCRIPTION
    1. Публикует самодостаточное приложение в artifacts\publish\win-x64 (если не указан -SkipPublish).
    2. Компилирует installer\IconManager.iss через ISCC.exe.
    Требуется установленный Inno Setup 6: https://jrsoftware.org/isdl.php
    (или winget install JRSoftware.InnoSetup).
.PARAMETER Version
    Версия установщика. По умолчанию 1.0.0.
.PARAMETER SkipPublish
    Не пересобирать приложение, использовать уже готовую папку artifacts\publish\win-x64.
.PARAMETER IsccPath
    Явный путь к ISCC.exe (если он установлен в нестандартное место).
#>
param(
    [string]$Version = "1.0.0",
    [switch]$SkipPublish,
    [string]$IsccPath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root "artifacts\publish\win-x64"
$outputDir = Join-Path $root "artifacts\installer"
$issFile = Join-Path $PSScriptRoot "IconManager.iss"

function Find-Iscc {
    param([string]$Hint)
    if ($Hint) {
        if (Test-Path $Hint) { return (Resolve-Path $Hint).Path }
        throw "ISCC.exe не найден по указанному пути: $Hint"
    }

    $command = Get-Command "iscc.exe" -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    $bases = @(
        (Join-Path $env:LOCALAPPDATA "Programs"),
        ${env:ProgramFiles(x86)},
        $env:ProgramFiles
    ) | Where-Object { $_ }

    foreach ($base in $bases) {
        $candidate = Join-Path $base "Inno Setup 6\ISCC.exe"
        if (Test-Path $candidate) { return $candidate }
    }

    return $null
}

$iscc = Find-Iscc -Hint $IsccPath
if (-not $iscc) {
    Write-Host "Не найден компилятор Inno Setup (ISCC.exe)." -ForegroundColor Red
    Write-Host "Установите Inno Setup 6 и повторите запуск:"
    Write-Host "  winget install JRSoftware.InnoSetup"
    Write-Host "  или скачайте с https://jrsoftware.org/isdl.php"
    exit 2
}

if (-not $SkipPublish) {
    & (Join-Path $root "scripts\publish.ps1") -Output $publishDir
    if ($LASTEXITCODE -ne 0) { throw "Публикация приложения завершилась с ошибкой." }
}

if (-not (Test-Path (Join-Path $publishDir "IconManager.exe"))) {
    throw "В папке публикации нет IconManager.exe: $publishDir. Запустите скрипт без -SkipPublish."
}

New-Item -ItemType Directory -Path $outputDir -Force | Out-Null

Write-Host "Компиляция установщика версии $Version через $iscc"
& $iscc "/DAppVersion=$Version" "/DPublishDir=$publishDir" $issFile
if ($LASTEXITCODE -ne 0) {
    throw "ISCC завершился с кодом $LASTEXITCODE."
}

$setup = Join-Path $outputDir "IconManager-Setup-$Version.exe"
if (-not (Test-Path $setup)) {
    throw "Установщик не найден: $setup"
}

$sizeMb = [Math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host "Готово: $setup ($sizeMb МБ)"
