<#
.SYNOPSIS
Funciones que comparten publish.ps1 y supervisor.ps1 para manejar la versión publicada del bot.

.DESCRIPTION
publish.ps1 compila en <carpeta>.building y, solo si sale bien, la pasa a <carpeta>.next con un archivo .ready;
Install-StagedRelease la pone en <carpeta> y deja la anterior en <carpeta>.old. Mientras el bot corre desde <carpeta>,
Windows no deja renombrarla: la versión nueva espera en .next hasta que el bot se detenga.

publish.ps1 -Restart deja <carpeta>.restart antes de bajar el bot, para que el supervisor sepa que esa salida fue
pedida y no la cuente como caída.
#>

$SupervisorMutexName = 'Local\IAConector.Supervisor'

function Get-StagedReleasePath([string]$AppPath) {
    return "$AppPath.next"
}

function Get-BuildingReleasePath([string]$AppPath) {
    return "$AppPath.building"
}

function Get-RestartRequestPath([string]$AppPath) {
    return "$AppPath.restart"
}

function Test-SupervisorRunning {
    $existing = $null
    try {
        if([System.Threading.Mutex]::TryOpenExisting($SupervisorMutexName, [ref]$existing)) {
            $existing.Dispose()
            return $true
        }
        return $false
    } catch [System.UnauthorizedAccessException] {
        return $true
    }
}

function Get-PreviousReleasePath([string]$AppPath) {
    return "$AppPath.old"
}

function Get-ReadyMarkerPath([string]$ReleasePath) {
    return Join-Path $ReleasePath '.ready'
}

<#
.SYNOPSIS
Aplica la versión que espera en <AppPath>.next. Devuelve $null si no había ninguna lista; si no, un objeto con Applied,
Description (lo que escribió publish.ps1: commit y fecha) y Error. Si falla a medio camino, deja la versión anterior.
#>
function Install-StagedRelease([string]$AppPath) {
    $staged = Get-StagedReleasePath $AppPath
    $marker = Get-ReadyMarkerPath $staged
    if(-not (Test-Path -LiteralPath $marker)) {
        return $null
    }
    $previous = Get-PreviousReleasePath $AppPath
    $description = ''
    try {
        $description = ([System.IO.File]::ReadAllText($marker)).Trim()
    } catch {
        $description = ''
    }
    try {
        if(Test-Path -LiteralPath $previous) {
            Remove-Item -LiteralPath $previous -Recurse -Force
        }
        if(Test-Path -LiteralPath $AppPath) {
            Move-Item -LiteralPath $AppPath -Destination $previous
        }
        Move-Item -LiteralPath $staged -Destination $AppPath
        Remove-Item -LiteralPath (Get-ReadyMarkerPath $AppPath) -Force
        return [pscustomobject]@{ Applied = $true; Description = $description; Error = '' }
    } catch {
        $message = $_.Exception.GetBaseException().Message
        if(-not (Test-Path -LiteralPath $AppPath) -and (Test-Path -LiteralPath $previous)) {
            try {
                Move-Item -LiteralPath $previous -Destination $AppPath
            } catch {
                $message = "$message (y no pude devolver la anterior a ${AppPath}: $($_.Exception.GetBaseException().Message))"
            }
        }
        return [pscustomobject]@{ Applied = $false; Description = $description; Error = $message }
    }
}

function Test-StagedReleaseReady([string]$AppPath) {
    return Test-Path -LiteralPath (Get-ReadyMarkerPath (Get-StagedReleasePath $AppPath))
}

function Get-ProcessRunningFrom([string]$AppPath) {
    $prefix = $AppPath.TrimEnd('\') + '\'
    return @(Get-Process -Name 'IAConector.Api' -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
    })
}
