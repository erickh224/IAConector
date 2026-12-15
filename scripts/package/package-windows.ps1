<#
.SYNOPSIS
Arma el instalador de Windows de IAConector (app de escritorio y bot en un solo paquete) con Velopack.

.DESCRIPTION
Publica iaconector-desktop.exe (la app, ejecutable principal) e iaconector.exe (el bot) para win-x64, autocontenidos y
de un solo archivo, en la misma carpeta, junto con la carpeta runtimes del bot (las bibliotecas nativas de whisper.cpp
para transcribir notas de voz) y appsettings.json (la plantilla, sin credenciales). Después corre
"vpk pack" (la herramienta de Velopack fijada en .config/dotnet-tools.json) y deja en -Output:

  IAConectorApp-win-Setup.exe      el instalador que corre la persona (sin administrador)
  IAConectorApp-<versión>-full.nupkg  el paquete completo de esta versión
  IAConectorApp-<versión>-delta.nupkg solo los cambios desde la versión anterior que ya estaba en -Output
  releases.win.json, RELEASES      el índice que leen las actualizaciones

-Output es a la vez la carpeta de actualizaciones: si la app instalada apunta a ella (Updates:Source, por defecto
%USERPROFILE%\IAConector-actualizaciones), "Buscar actualizaciones" ve la versión nueva. Deja ahí las versiones
anteriores: vpk las usa para armar el delta.

Nunca copia los appsettings de la carpeta del proyecto, que pueden tener credenciales: solo los dos ejecutables, la
carpeta runtimes y la plantilla. Los archivos sin firmar hacen que Windows SmartScreen avise al abrir Setup.exe (ver docs/INSTALACION.md).

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package\package-windows.ps1 -Version 1.4.0

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package\package-windows.ps1 -Version 1.4.1 -Output "$env:USERPROFILE\IAConector-actualizaciones"
#>
[CmdletBinding()]
param(
    [string]$Version = '',
    [string]$Output = '',
    [string]$RepoPath = '',
    [string]$Configuration = 'Release'
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$packId = 'IAConectorApp'
$packTitle = 'IAConector Desktop'
$mainExe = 'iaconector-desktop.exe'
$botExe = 'iaconector.exe'
$runtime = 'win-x64'

if(-not $RepoPath) {
    $RepoPath = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
}
$RepoPath = [System.IO.Path]::GetFullPath($RepoPath)
$desktopProject = Join-Path $RepoPath 'IAConector.Desktop\IAConector.Desktop.csproj'
$botProject = Join-Path $RepoPath 'IAConector.Worker\IAConector.Worker.csproj'
$template = Join-Path $RepoPath 'IAConector.Worker\appsettings.template.json'
$icon = Join-Path $RepoPath 'IAConector.Desktop\Assets\iaconector.ico'
foreach($required in @($desktopProject, $botProject, $template, $icon)) {
    if(-not (Test-Path -LiteralPath $required)) {
        throw "No encontré $required. Pasa -RepoPath."
    }
}
if(-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'No encontré dotnet en el PATH. Instala el SDK de .NET 10.'
}
if(-not $Version) {
    $Version = '1.0.0-dev.{0:yyyyMMddHHmm}' -f (Get-Date).ToUniversalTime()
}
if($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "La versión '$Version' no tiene la forma X.Y.Z (o X.Y.Z-sufijo)."
}
if(-not $Output) {
    $Output = Join-Path $RepoPath 'dist\velopack'
}
$Output = [System.IO.Path]::GetFullPath($Output)
$staging = Join-Path ([System.IO.Path]::GetTempPath()) ("iaconector-package-" + [Guid]::NewGuid().ToString('N'))
$packDir = Join-Path $staging 'pack'

function Publish-Executable([string]$Project, [string]$ExeName, [string]$Name) {
    $publishDir = Join-Path $staging "publish-$Name"
    Write-Host "Publico $ExeName ($runtime)..."
    & dotnet publish $Project --configuration $Configuration --runtime $runtime --self-contained true --output $publishDir --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None -p:DebugSymbols=false "-p:Version=$Version" | Out-Host
    if($LASTEXITCODE -ne 0) {
        throw "dotnet publish falló para $ExeName (código $LASTEXITCODE)."
    }
    $exe = Join-Path $publishDir $ExeName
    if(-not (Test-Path -LiteralPath $exe)) {
        throw "La publicación no dejó $ExeName en $publishDir."
    }
    Copy-Item -LiteralPath $exe -Destination $packDir
    $nativeRuntimes = Join-Path $publishDir 'runtimes'
    if(Test-Path -LiteralPath $nativeRuntimes) {
        Copy-Item -LiteralPath $nativeRuntimes -Destination $packDir -Recurse
    }
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}

try {
    New-Item -ItemType Directory -Path $packDir -Force | Out-Null
    New-Item -ItemType Directory -Path $Output -Force | Out-Null
    Publish-Executable $desktopProject $mainExe 'desktop'
    Publish-Executable $botProject $botExe 'bot'
    Copy-Item -LiteralPath $template -Destination (Join-Path $packDir 'appsettings.json')

    $expected = @($mainExe, $botExe, 'appsettings.json', 'runtimes') | Sort-Object
    $actual = @(Get-ChildItem -LiteralPath $packDir -Force | ForEach-Object { $_.Name }) | Sort-Object
    if(($expected -join '|') -ne ($actual -join '|')) {
        throw "La carpeta del paquete trae algo que no esperaba: $($actual -join ', ')."
    }

    Write-Host "Armo el instalador $packId $Version con Velopack..."
    Push-Location $RepoPath
    try {
        & dotnet tool restore | Out-Host
        if($LASTEXITCODE -ne 0) {
            throw "dotnet tool restore falló (código $LASTEXITCODE)."
        }
        & dotnet vpk pack --packId $packId --packVersion $Version --packDir $packDir --mainExe $mainExe --packTitle $packTitle `
            --packAuthors 'Erick Esaa' --icon $icon --runtime $runtime --outputDir $Output | Out-Host
        if($LASTEXITCODE -ne 0) {
            throw "vpk pack falló (código $LASTEXITCODE)."
        }
    } finally {
        Pop-Location
    }
} finally {
    if(Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
}

Write-Host ''
Write-Host "Instalador y actualizaciones en ${Output}:"
foreach($file in Get-ChildItem -LiteralPath $Output -File | Sort-Object Name) {
    Write-Host ('  {0,-44} {1,8:N1} MB' -f $file.Name, ($file.Length / 1MB))
}
Write-Host ''
Write-Host "Para instalar: abre $packId-win-Setup.exe. Para actualizar una instalación, deja esta carpeta como Updates:Source."
