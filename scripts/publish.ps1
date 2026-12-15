<#
.SYNOPSIS
Arma los paquetes de IAConector para instalar con el instalador (lo mismo que scripts/publish.sh en macOS y Linux).

.DESCRIPTION
Por cada runtime de -Runtime (por defecto win-x64, osx-arm64, osx-x64, linux-x64 y linux-arm64) publica un ejecutable
autocontenido de un solo archivo (no hace falta .NET en el equipo de destino) y lo deja en -DistPath (por defecto
<repo>\dist) como iaconector-<runtime>.zip (Windows) o .tar.gz (macOS y Linux), junto con la carpeta runtimes (las
bibliotecas nativas de whisper.cpp para transcribir notas de voz, solo las de ese runtime), appsettings.json (la
plantilla, sin credenciales), el instalador, el desinstalador, un README, config.example.json y un archivo VERSION.
Nunca copia los appsettings de la carpeta del proyecto, que pueden tener credenciales. Al terminar escribe SHA256SUMS
con el hash de cada paquete de -DistPath, en el formato de sha256sum.

-Version estampa esa versión en el programa (la muestran /version, /ayuda, el log y "iaconector --version"); sin ella
queda 1.0.0-<fecha>. Los releases de GitHub la toman del tag vX.Y.Z.

Con -Install, después de armar el paquete de win-x64 lo instala en este equipo con su install.ps1 (sin la
configuración guiada): reemplaza el programa instalado y, si la tarea "IAConector-app" está instalada, la vuelve a
arrancar con la versión nueva. Con -Install -Autostart además deja instalado el arranque automático (la primera vez).
Es la forma de probar en tu PC un cambio de código igual que lo recibirá otra persona.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Runtime win-x64,linux-x64 -Version 1.4.0

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1 -Install
#>
[CmdletBinding()]
param(
    [string]$RepoPath = '',
    [string]$Configuration = 'Release',
    [string[]]$Runtime = @('win-x64', 'osx-arm64', 'osx-x64', 'linux-x64', 'linux-arm64'),
    [string]$DistPath = '',
    [string]$Version = '',
    [switch]$Install,
    [switch]$Autostart
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

if(-not $RepoPath) {
    $RepoPath = Split-Path -Parent $PSScriptRoot
}
$project = Join-Path $RepoPath 'IAConector.Worker\IAConector.Worker.csproj'
if(-not (Test-Path -LiteralPath $project)) {
    throw "No encontré $project. Pasa -RepoPath."
}
if(-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'No encontré dotnet en el PATH. Instala el SDK de .NET 10.'
}
if($Version -and $Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "La versión '$Version' no tiene la forma X.Y.Z (o X.Y.Z-sufijo)."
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
    $prefix = if($Version) { "$Version, " } else { '' }
    return '{0}{1}, publicado el {2:yyyy-MM-dd HH:mm:ss}' -f $prefix, $commit, (Get-Date)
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
    $exeName = if($forWindows) { 'iaconector.exe' } else { 'iaconector' }
    $archive = if($forWindows) { Join-Path $Dist "$name.zip" } else { Join-Path $Dist "$name.tar.gz" }
    $versionArguments = if($Version) { @("-p:Version=$Version") } else { @() }

    if(Test-Path -LiteralPath $staging) {
        Remove-Item -LiteralPath $staging -Recurse -Force
    }
    Write-Host "Publico $Rid..."
    & dotnet publish $project --configuration $Configuration --runtime $Rid --self-contained true --output $publishDir --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None -p:DebugSymbols=false @versionArguments | Out-Host
    if($LASTEXITCODE -ne 0) {
        throw "dotnet publish falló para $Rid (código $LASTEXITCODE)."
    }
    $exe = Join-Path $publishDir $exeName
    if(-not (Test-Path -LiteralPath $exe)) {
        throw "La publicación de $Rid no dejó $exeName en $publishDir."
    }

    New-Item -ItemType Directory -Path $packageDir -Force | Out-Null
    Copy-Item -LiteralPath $exe -Destination $packageDir
    $nativeRuntimes = Join-Path $publishDir 'runtimes'
    if(-not (Test-Path -LiteralPath $nativeRuntimes)) {
        throw "La publicación de $Rid no dejó la carpeta runtimes (whisper.cpp) en $publishDir."
    }
    Copy-Item -LiteralPath $nativeRuntimes -Destination $packageDir -Recurse
    Copy-Item -LiteralPath (Join-Path $RepoPath 'IAConector.Worker\appsettings.template.json') -Destination (Join-Path $packageDir 'appsettings.json')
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
    if($Install -and $forWindows) {
        $installer = Join-Path $packageDir 'install.ps1'
        Write-Host "Instalo $name en este equipo..."
        $installArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $installer, '-NoSetup')
        if($Autostart) {
            $installArgs += '-Autostart'
        }
        & (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') @installArgs | Out-Host
        if($LASTEXITCODE -ne 0) {
            throw "install.ps1 falló (código $LASTEXITCODE). El paquete quedó en $archive."
        }
    }
    Remove-Item -LiteralPath $staging -Recurse -Force
    return Get-Item -LiteralPath $archive
}

if(-not $DistPath) {
    $DistPath = Join-Path $RepoPath 'dist'
}
$DistPath = [System.IO.Path]::GetFullPath($DistPath)
New-Item -ItemType Directory -Path $DistPath -Force | Out-Null
$description = Get-SourceDescription
$runtimes = @($Runtime | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if($Autostart -and -not $Install) {
    throw '-Autostart va con -Install.'
}
if($Install) {
    if(-not ($runtimes -contains 'win-x64')) {
        throw '-Install instala el paquete de win-x64: inclúyelo en -Runtime.'
    }
    if(-not $PSBoundParameters.ContainsKey('Runtime')) {
        $runtimes = @('win-x64')
    }
}
$built = @()
foreach($rid in $runtimes) {
    $built += New-ReleasePackage $rid $DistPath $description
}
$packages = @(Get-ChildItem -LiteralPath $DistPath -File | Where-Object { $_.Name -like 'iaconector-*.zip' -or $_.Name -like 'iaconector-*.tar.gz' } | Sort-Object Name)
$checksums = ($packages | ForEach-Object { '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }) -join "`n"
Write-Utf8File (Join-Path $DistPath 'SHA256SUMS') "$checksums`n"
Write-Host ''
Write-Host "Paquetes en ${DistPath} ($description):"
foreach($file in $built) {
    Write-Host ('  {0,-32} {1,8:N1} MB' -f $file.Name, ($file.Length / 1MB))
}
