#Requires -Version 7.0
<#
.SYNOPSIS
    Публикует Icon Manager в самодостаточную папку (self-contained, unpackaged WinUI 3).
.DESCRIPTION
    Собирает Release-версию приложения под win-x64 вместе со всеми зависимостями
    (Windows App SDK, .NET-рантайм) в artifacts\publish\win-x64.
    Эту папку можно запускать на машине без установленного .NET и без Windows App Runtime:
        artifacts\publish\win-x64\IconManager.exe
.PARAMETER Output
    Каталог публикации. По умолчанию artifacts\publish\win-x64.
.PARAMETER Configuration
    Конфигурация сборки. По умолчанию Release.
.PARAMETER Runtime
    RuntimeIdentifier. По умолчанию win-x64.
#>
param(
    [string]$Output = "",
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Output) {
    $Output = Join-Path $root "artifacts\publish\$Runtime"
}

$project = Join-Path $root "src\IconManager.App\IconManager.App.csproj"
Write-Host "Публикация Icon Manager ($Configuration, $Runtime) -> $Output"

& dotnet publish $project -c $Configuration -r $Runtime --self-contained true -o $Output --nologo
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish завершился с кодом $LASTEXITCODE."
}

$exe = Join-Path $Output "IconManager.exe"
if (-not (Test-Path $exe)) {
    throw "Не найден ожидаемый файл $exe."
}

$sizeMb = [Math]::Round(((Get-ChildItem $Output -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "Готово: $exe ($sizeMb МБ)"
