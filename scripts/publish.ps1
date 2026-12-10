<#
.SYNOPSIS
Publica IAConector.Api (Release) para que el supervisor lo corra sin compilar en cada reinicio.

.DESCRIPTION
Publica en <OutputPath>.next (por defecto %LOCALAPPDATA%\IAConector\app.next) y, si la compilación sale bien, deja ahí
un archivo .ready con el commit y la fecha. Si la compilación falla no se toca nada: el bot sigue con la versión que
tenía.

Si ningún bot corre desde <OutputPath>, la versión nueva reemplaza de inmediato a la anterior, que queda en
<OutputPath>.old. Si hay uno corriendo, la versión nueva queda esperando y el supervisor la aplica la próxima vez que
lance el bot; con -Restart, este script baja ese bot para que el supervisor lo relance ya con la versión nueva.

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
if(Test-Path -LiteralPath $staged) {
    Remove-Item -LiteralPath $staged -Recurse -Force
}

Write-Host "Publico $project ($Configuration) en $staged..."
& dotnet publish $project --configuration $Configuration --output $staged --nologo
$publishExitCode = $LASTEXITCODE
if($publishExitCode -ne 0) {
    if(Test-Path -LiteralPath $staged) {
        Remove-Item -LiteralPath $staged -Recurse -Force -ErrorAction SilentlyContinue
    }
    throw "dotnet publish falló (código $publishExitCode). No cambié nada: el bot sigue con la versión que tenía."
}
$exe = Join-Path $staged 'IAConector.Api.exe'
if(-not (Test-Path -LiteralPath $exe)) {
    throw "La publicación no dejó $exe."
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
[System.IO.File]::WriteAllText((Get-ReadyMarkerPath $staged), $description, (New-Object System.Text.UTF8Encoding($false)))

$running = @(Get-ProcessRunningFrom $OutputPath)
if($running.Count -eq 0) {
    $result = Install-StagedRelease $OutputPath
    if($null -eq $result) {
        Write-Warning "No encontré la versión nueva en $staged."
    } elseif($result.Applied) {
        Write-Host "Listo: $OutputPath tiene la versión nueva ($description). La anterior quedó en $(Get-PreviousReleasePath $OutputPath)."
    } else {
        Write-Warning "No pude reemplazar $OutputPath ($($result.Error)). La versión nueva queda en $staged y el supervisor la aplica la próxima vez que lance el bot."
    }
    $others = @(Get-Process -Name 'IAConector.Api' -ErrorAction SilentlyContinue)
    foreach($other in $others) {
        Write-Host "Hay un bot corriendo desde otra carpeta (PID $($other.Id)). Para que el supervisor pase a la versión publicada, bájalo: Stop-Process -Id $($other.Id)"
    }
    exit 0
}

$ids = ($running | ForEach-Object { $_.Id }) -join ', '
if($Restart) {
    $running | Stop-Process -Force
    Write-Host "Bajé el bot (PID $ids). El supervisor lo relanza con la versión nueva ($description): en 5 s si llevaba 10 min o más arriba; si se reinició hace poco, la espera es mayor (hasta 5 min)."
    exit 0
}

Write-Host "El bot está corriendo desde $OutputPath (PID $ids). La versión nueva queda lista en $staged y el supervisor la aplica la próxima vez que lance el bot. Para aplicarla ahora, vuelve a correr este script con -Restart o baja el bot: Stop-Process -Id $ids"
exit 0
