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

Con -Package arma los paquetes para instalar en otro equipo y no toca la versión del supervisor: por cada runtime de
-Runtime (por defecto win-x64, osx-arm64, osx-x64, linux-x64 y linux-arm64) publica un ejecutable autocontenido de un
solo archivo (no hace falta .NET en el equipo de destino) y lo deja en -DistPath (por defecto <repo>\dist) como
iaconector-<runtime>.zip (Windows) o .tar.gz (macOS y Linux), junto con appsettings.json (la plantilla, sin
credenciales), el instalador, el desinstalador, un README y config.example.json. En macOS y Linux, scripts/publish.sh
hace lo mismo.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Restart

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Package -Runtime win-x64,linux-x64
#>
[CmdletBinding()]
param(
    [string]$RepoPath = '',
    [string]$OutputPath = (Join-Path $env:LOCALAPPDATA 'IAConector\app'),
    [string]$Configuration = 'Release',
    [switch]$Restart,
    [switch]$Package,
    [string[]]$Runtime = @('win-x64', 'osx-arm64', 'osx-x64', 'linux-x64', 'linux-arm64'),
    [string]$DistPath = ''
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

function Get-SourceDescription {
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
    return '{0}, publicado el {1:yyyy-MM-dd HH:mm:ss}' -f $commit, (Get-Date)
}

function Write-Utf8File([string]$Path, [string]$Text) {
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}

<#
.SYNOPSIS
Arma el .zip con "/" como separador: Compress-Archive de Windows PowerShell usa "\" y otras herramientas no lo
entienden.
#>
function Save-Zip([string]$Folder, [string]$RootName, [string]$Archive) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::Open($Archive, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach($file in Get-ChildItem -LiteralPath $Folder -File -Recurse) {
            $entryName = $RootName + '/' + $file.FullName.Substring($Folder.Length).TrimStart('\').Replace('\', '/')
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entryName, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally {
        $zip.Dispose()
    }
}

<#
.SYNOPSIS
Publica un runtime como ejecutable autocontenido de un solo archivo y lo empaqueta con lo que necesita el instalador.
Solo copia lo que va en el paquete: nunca los appsettings de la carpeta del proyecto, que pueden tener credenciales.
#>
function New-ReleasePackage([string]$Rid, [string]$Dist, [string]$Description) {
    $name = "iaconector-$Rid"
    $staging = Join-Path $Dist "$name.building"
    $publishDir = Join-Path $staging 'publish'
    $packageDir = Join-Path $staging $name
    $installSource = Join-Path $RepoPath 'scripts\install'
    $forWindows = $Rid.StartsWith('win-', [System.StringComparison]::OrdinalIgnoreCase)
    $exeName = if($forWindows) { 'IAConector.Api.exe' } else { 'IAConector.Api' }
    $archive = if($forWindows) { Join-Path $Dist "$name.zip" } else { Join-Path $Dist "$name.tar.gz" }

    if(Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
    Write-Host "Publico $Rid..."
    & dotnet publish $project --configuration $Configuration --runtime $Rid --self-contained true --output $publishDir --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None -p:DebugSymbols=false | Out-Host
    if($LASTEXITCODE -ne 0) {
        throw "dotnet publish falló para $Rid (código $LASTEXITCODE)."
    }
    $exe = Join-Path $publishDir $exeName
    if(-not (Test-Path -LiteralPath $exe)) {
        throw "La publicación de $Rid no dejó $exeName en $publishDir."
    }

    New-Item -ItemType Directory -Path $packageDir -Force | Out-Null
    Copy-Item -LiteralPath $exe -Destination $packageDir
    Copy-Item -LiteralPath (Join-Path $RepoPath 'IAConector.Api\appsettings.template.json') -Destination (Join-Path $packageDir 'appsettings.json')
    Copy-Item -LiteralPath (Join-Path $installSource 'README.md') -Destination $packageDir
    Copy-Item -LiteralPath (Join-Path $installSource 'config.example.json') -Destination $packageDir
    $scripts = if($forWindows) { @('install.ps1', 'uninstall.ps1') } else { @('install.sh', 'uninstall.sh') }
    foreach($script in $scripts) {
        $text = [System.IO.File]::ReadAllText((Join-Path $installSource $script))
        if(-not $forWindows) {
            $text = $text.Replace("`r`n", "`n")
            Write-Utf8File (Join-Path $packageDir $script) $text
        } else {
            Copy-Item -LiteralPath (Join-Path $installSource $script) -Destination $packageDir
        }
    }
    Write-Utf8File (Join-Path $packageDir 'VERSION') "$Description, $Rid`n"

    if(Test-Path -LiteralPath $archive) {
        Remove-Item -LiteralPath $archive -Force
    }
    if($forWindows) {
        Save-Zip $packageDir $name $archive
    } else {
        $tar = Join-Path $env:SystemRoot 'System32\tar.exe'
        if(-not (Test-Path -LiteralPath $tar)) {
            throw "No encontré $tar para armar el .tar.gz."
        }
        & $tar -czf $archive -C $staging $name | Out-Host
        if($LASTEXITCODE -ne 0) {
            throw "tar falló para $Rid (código $LASTEXITCODE)."
        }
    }
    Remove-Item -LiteralPath $staging -Recurse -Force
    return Get-Item -LiteralPath $archive
}

if($Package) {
    if(-not $DistPath) {
        $DistPath = Join-Path $RepoPath 'dist'
    }
    $DistPath = [System.IO.Path]::GetFullPath($DistPath)
    New-Item -ItemType Directory -Path $DistPath -Force | Out-Null
    $description = Get-SourceDescription
    $runtimes = @($Runtime | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $built = @()
    foreach($rid in $runtimes) {
        $built += New-ReleasePackage $rid $DistPath $description
    }
    Write-Host ''
    Write-Host "Paquetes en ${DistPath} ($description):"
    foreach($file in $built) {
        Write-Host ('  {0,-32} {1,8:N1} MB' -f $file.Name, ($file.Length / 1MB))
    }
    exit 0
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

$description = Get-SourceDescription
Write-Utf8File (Get-ReadyMarkerPath $building) $description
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
