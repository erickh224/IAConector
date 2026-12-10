<#
.SYNOPSIS
Publica IAConector.Api (Release) para que el supervisor lo corra sin compilar en cada reinicio.

.DESCRIPTION
Compila en <OutputPath>.building (por defecto %LOCALAPPDATA%\IAConector\app.building) y, solo si sale bien, la pasa a
<OutputPath>.next con un archivo .ready con el commit y la fecha. Si la compilación falla no se toca nada: el bot sigue
con la versión que tenía y, si ya había una versión esperando en .next, esa sigue lista.

Si ningún bot corre desde <OutputPath>, la versión nueva reemplaza de inmediato a la anterior, que queda en
<OutputPath>.old. Si hay uno corriendo, la versión nueva queda esperando y el supervisor la aplica la próxima vez que
lance el bot; con -Restart, este script baja ese bot para que el supervisor lo relance ya con la versión nueva. Si no
hay un supervisor corriendo, -Restart no baja el bot, porque nadie lo volvería a levantar.

El supervisor aplica la versión de la carpeta desde la que lanza el bot: %LOCALAPPDATA%\IAConector\app, la de
-PublishedAppPath o la del ejecutable de -ExePath. Si publicas en otra carpeta con -OutputPath, instala la tarea con
la misma carpeta: install-autostart.ps1 -PublishedAppPath <OutputPath>.

La publicación copia los appsettings de IAConector.Api: si cambias la configuración, vuelve a publicar.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Restart
#>
[CmdletBinding()]
param(
    [string]$RepoPath = '',
    [string]$OutputPath = (Join-Path $env:LOCALAPPDATA 'IAConector\app'),
    [string]$Configuration = 'Release',
    [switch]$Restart
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'published-app.ps1')

if(-not $RepoPath) {
    $RepoPath = Split-Path -Parent $PSScriptRoot
}
$project = Join-Path $RepoPath 'IAConector.Api\IAConector.Api.csproj'
if(-not (Test-Path -LiteralPath $project)) {
    throw "No encontré $project. Pasa -RepoPath."
}
if(-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'No encontré dotnet en el PATH. Instala el SDK de .NET 10.'
}

$OutputPath = [System.IO.Path]::GetFullPath($OutputPath).TrimEnd('\')
$staged = Get-StagedReleasePath $OutputPath
$building = Get-BuildingReleasePath $OutputPath

function Remove-Building {
    if(Test-Path -LiteralPath $building) {
        Remove-Item -LiteralPath $building -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Get-UnchangedText {
    $text = 'No cambié nada: el bot sigue con la versión que tenía'
    if(Test-StagedReleaseReady $OutputPath) {
        $text += " y la que ya esperaba en $staged sigue lista"
    }
    return "$text."
}

if(Test-Path -LiteralPath $building) {
    Remove-Item -LiteralPath $building -Recurse -Force
}

Write-Host "Publico $project ($Configuration) en $building..."
& dotnet publish $project --configuration $Configuration --output $building --nologo
$publishExitCode = $LASTEXITCODE
if($publishExitCode -ne 0) {
    Remove-Building
    throw "dotnet publish falló (código $publishExitCode). $(Get-UnchangedText)"
}
if(-not (Test-Path -LiteralPath (Join-Path $building 'IAConector.Api.exe'))) {
    Remove-Building
    throw "La publicación no dejó IAConector.Api.exe en $building. $(Get-UnchangedText)"
}

$commit = 'sin commit'
$previousPreference = $ErrorActionPreference
try {
    $ErrorActionPreference = 'Continue'
    $head = & git -C $RepoPath rev-parse --short HEAD 2>$null
    if($LASTEXITCODE -eq 0 -and $head) {
        $commit = "commit $head"
    }
} catch {
    $commit = 'sin commit'
} finally {
    $ErrorActionPreference = $previousPreference
}
$description = '{0}, publicado el {1:yyyy-MM-dd HH:mm:ss}' -f $commit, (Get-Date)
[System.IO.File]::WriteAllText((Get-ReadyMarkerPath $building), $description, (New-Object System.Text.UTF8Encoding($false)))
if(Test-Path -LiteralPath $staged) {
    Remove-Item -LiteralPath $staged -Recurse -Force
}
Move-Item -LiteralPath $building -Destination $staged

$defaultOutputPath = [System.IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'IAConector\app')).TrimEnd('\')
$supervisorHint = ''
if(-not [string]::Equals($OutputPath, $defaultOutputPath, [System.StringComparison]::OrdinalIgnoreCase)) {
    $supervisorHint = " Publicaste en una carpeta distinta de la por defecto: el supervisor solo la usa si lo lanzas con -PublishedAppPath `"$OutputPath`" (o -ExePath con el exe de esa carpeta); con la tarea programada, reinstálala con install-autostart.ps1 -PublishedAppPath `"$OutputPath`"."
}

$running = @(Get-ProcessRunningFrom $OutputPath)
if($running.Count -eq 0) {
    $result = Install-StagedRelease $OutputPath
    if($null -eq $result) {
        Write-Warning "No encontré la versión nueva en $staged."
    } elseif($result.Applied) {
        Write-Host "Listo: $OutputPath tiene la versión nueva ($description). La anterior quedó en $(Get-PreviousReleasePath $OutputPath).$supervisorHint"
    } else {
        Write-Warning "No pude reemplazar $OutputPath ($($result.Error)). La versión nueva queda en $staged y el supervisor la aplica la próxima vez que lance el bot.$supervisorHint"
    }
    $others = @(Get-Process -Name 'IAConector.Api' -ErrorAction SilentlyContinue)
    foreach($other in $others) {
        Write-Host "Hay un bot corriendo desde otra carpeta (PID $($other.Id)). Para que el supervisor pase a la versión publicada, bájalo: Stop-Process -Id $($other.Id)"
    }
    exit 0
}

$ids = ($running | ForEach-Object { $_.Id }) -join ', '
if($Restart) {
    if(-not (Test-SupervisorRunning)) {
        Write-Warning "No hay un supervisor corriendo, así que no bajo el bot (PID $ids): nadie lo volvería a levantar. La versión nueva queda lista en $staged; arranca el supervisor (o la tarea IAConector) y baja el bot, o reinícialo a mano."
        exit 0
    }
    $restartRequest = Get-RestartRequestPath $OutputPath
    [System.IO.File]::WriteAllText($restartRequest, "pid=$ids", (New-Object System.Text.UTF8Encoding($false)))
    try {
        $running | Stop-Process -Force
    } catch {
        Remove-Item -LiteralPath $restartRequest -Force -ErrorAction SilentlyContinue
        throw
    }
    Write-Host "Bajé el bot (PID $ids). El supervisor lo relanza en unos segundos con la versión nueva ($description); esta salida no cuenta como caída."
    exit 0
}

Write-Host "El bot está corriendo desde $OutputPath (PID $ids). La versión nueva queda lista en $staged y el supervisor la aplica la próxima vez que lance el bot. Para aplicarla ahora, vuelve a correr este script con -Restart o baja el bot: Stop-Process -Id $ids"
exit 0
