<#
.SYNOPSIS
Mantiene IAConector corriendo: lo lanza, guarda su salida en un log y lo vuelve a lanzar si termina.

.DESCRIPTION
Qué lanza, en este orden: el ejecutable de -ExePath; si no, la versión publicada con scripts\publish.ps1
(%LOCALAPPDATA%\IAConector\app\IAConector.Api.exe, o -PublishedAppPath) si existe y no se pasó -UseDotnetRun; si no,
"dotnet run --project <repo>\IAConector.Api --launch-profile http", que compila en cada arranque. Con un ejecutable
(el de -ExePath o el publicado), antes de cada lanzamiento aplica la versión que publish.ps1 haya dejado lista en
<carpeta del ejecutable>.next.

La salida del bot y la del supervisor van a %LOCALAPPDATA%\IAConector\logs\iaconector.log (pasados -MaxLogMegabytes
se rota a iaconector.log.1, también con el bot corriendo).

El supervisor lee la salida del bot por tuberías y es el único que escribe el log: los procesos que lance el bot
(claude, servidores MCP, herdr) heredan a lo más la tubería, nunca el archivo, así que si quedan vivos tras una caída
no traban el log ni el relanzamiento. Si el log está tomado por otro proceso, escribe en uno nuevo con fecha y hora.

Si el bot termina, espera y lo relanza: 5 s la primera vez y el doble cada vez, hasta 5 min. Si el bot alcanzó a
estar arriba 10 min, la espera vuelve a 5 s. Si sale con código distinto de 0 -CrashAlertCount veces en
-CrashAlertWindowMinutes, o si "dotnet run" no compila, deja una línea "ALERTA" en el log. Una salida pedida por
publish.ps1 -Restart (que deja <carpeta del ejecutable>.restart) no cuenta como caída: lo relanza en 5 s.

Si otra instancia tiene el candado del bot (%LOCALAPPDATA%\IAConector\iaconector.lock, o -LockPath), o si el bot sale
con código 3, el supervisor queda en reserva: revisa el candado cada -StandbySeconds (60 s) y lanza el bot cuando se
libere, así que toma el lugar del otro si este se cae.

Un solo supervisor a la vez (mutex con nombre): si ya hay uno, este termina sin hacer nada.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\supervisor.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\supervisor.ps1 -ExePath C:\IAConector\IAConector.Api.exe

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\supervisor.ps1 -UseDotnetRun
#>
[CmdletBinding()]
param(
    [string]$RepoPath = '',
    [string]$ExePath = '',
    [switch]$UseDotnetRun,
    [string]$PublishedAppPath = (Join-Path $env:LOCALAPPDATA 'IAConector\app'),
    [string]$LaunchProfile = 'http',
    [string]$AspNetCoreEnvironment = 'Development',
    [string]$Urls = 'http://localhost:5180',
    [string]$LogDirectory = (Join-Path $env:LOCALAPPDATA 'IAConector\logs'),
    [string]$LockPath = (Join-Path $env:LOCALAPPDATA 'IAConector\iaconector.lock'),
    [int]$InitialDelaySeconds = 5,
    [int]$MaxDelaySeconds = 300,
    [int]$StableRunMinutes = 10,
    [int]$StandbySeconds = 60,
    [int]$CrashAlertCount = 3,
    [int]$CrashAlertWindowMinutes = 2,
    [int]$MaxLogMegabytes = 10
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'published-app.ps1')

if(-not $RepoPath) {
    $RepoPath = Split-Path -Parent $PSScriptRoot
}
$PublishedAppPath = [System.IO.Path]::GetFullPath($PublishedAppPath).TrimEnd('\')
if($ExePath) {
    $ExePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ExePath)
}
$AnotherInstanceExitCode = 3
$SharingViolation = 32
$LockViolation = 33
$LaunchFailedExitCode = -1
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$LogShare = [System.IO.FileShare]'ReadWrite, Delete'
$LockProbeShare = $LogShare
$MaxLogBytes = [long]$MaxLogMegabytes * 1MB
$RotationRetryBytes = 1MB
$OutputDrainSeconds = 3
$BuildErrorPattern = '\berror (CS|MSB|NETSDK|NU)\d{4}\b'
$script:WatchBuildErrors = $false
$script:SawBuildError = $false

New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null
$LogFile = Join-Path $LogDirectory 'iaconector.log'
$script:Log = $null
$script:LogPath = $null
$script:RotateAt = $MaxLogBytes

function Format-SupervisorLine([string]$Message) {
    return '{0:yyyy-MM-dd HH:mm:ss} [supervisor] {1}' -f (Get-Date), $Message
}

function Open-Log {
    $fallback = Join-Path $LogDirectory ('iaconector-{0:yyyyMMdd-HHmmss}.log' -f (Get-Date))
    $openError = $null
    foreach($path in @($LogFile, $fallback)) {
        try {
            $stream = New-Object System.IO.FileStream($path, [System.IO.FileMode]::Append, [System.IO.FileAccess]::Write, $LogShare)
            $script:Log = New-Object System.IO.StreamWriter($stream, $Utf8NoBom)
            $script:Log.AutoFlush = $true
            $script:LogPath = $path
            if($openError) {
                $script:Log.WriteLine((Format-SupervisorLine "No pude abrir ${LogFile} ($openError); escribo en $path."))
            }
            return
        } catch {
            $openError = $_.Exception.GetBaseException().Message
            Write-Host "No pude abrir ${path}: $openError"
        }
    }
    $script:Log = $null
    $script:LogPath = $null
}

function Close-Log {
    if($script:Log) {
        $script:Log.Dispose()
        $script:Log = $null
    }
}

function Step-LogRotation {
    $rotated = $script:LogPath
    Close-Log
    $failure = $null
    try {
        Move-Item -LiteralPath $rotated -Destination "$rotated.1" -Force
    } catch {
        $failure = $_.Exception.GetBaseException().Message
    }
    Open-Log
    if(-not $failure) {
        $script:RotateAt = $MaxLogBytes
        return
    }
    if($script:Log) {
        $script:RotateAt = [Math]::Max($MaxLogBytes, $script:Log.BaseStream.Position + $RotationRetryBytes)
    }
    Write-SupervisorLog "No pude rotar ${rotated}; lo vuelvo a intentar más adelante: $failure"
}

function Write-LogLine([string]$Line) {
    if(-not $script:Log) {
        return
    }
    try {
        if($script:Log.BaseStream.Position -ge $script:RotateAt) {
            Step-LogRotation
        }
        if($script:Log) {
            $script:Log.WriteLine($Line)
        }
    } catch {
        Write-Host "No pude escribir en el log: $($_.Exception.Message)"
    }
}

function Write-SupervisorLog([string]$Message) {
    $line = Format-SupervisorLine $Message
    Write-Host $line
    Write-LogLine $line
}

function New-ExeCommand([string]$Exe) {
    return @{
        FileName = $Exe
        Arguments = ''
        Display = $Exe
        WorkingDirectory = Split-Path -Parent $Exe
        Environment = @{ ASPNETCORE_ENVIRONMENT = $AspNetCoreEnvironment; ASPNETCORE_URLS = $Urls }
        Compiles = $false
    }
}

function Test-UsesPublishedApp {
    return (-not $ExePath) -and (-not $UseDotnetRun)
}

function Get-BotCommand {
    if($ExePath) {
        return New-ExeCommand (Resolve-Path -LiteralPath $ExePath).Path
    }
    if(Test-UsesPublishedApp) {
        $published = Join-Path $PublishedAppPath 'IAConector.Api.exe'
        if(Test-Path -LiteralPath $published) {
            return New-ExeCommand $published
        }
    }
    $project = Join-Path $RepoPath 'IAConector.Api'
    if(-not (Test-Path -LiteralPath (Join-Path $project 'IAConector.Api.csproj'))) {
        throw "No encontré IAConector.Api.csproj en $project. Pasa -RepoPath o -ExePath, o publica con scripts\publish.ps1."
    }
    $arguments = 'run --project "{0}" --launch-profile {1}' -f $project, $LaunchProfile
    return @{
        FileName = 'dotnet'
        Arguments = $arguments
        Display = "dotnet $arguments"
        WorkingDirectory = $project
        Environment = @{}
        Compiles = $true
    }
}

<#
.SYNOPSIS
Carpeta del bot donde publish.ps1 deja versiones nuevas: la del ejecutable de -ExePath o la versión publicada. $null
con "dotnet run", que compila el repo y no usa versiones publicadas.
#>
function Get-ReleaseAppPath {
    if($ExePath) {
        return Split-Path -Parent $ExePath
    }
    if(Test-UsesPublishedApp) {
        return $PublishedAppPath
    }
    return $null
}

function Install-PendingRelease([string]$AppPath) {
    $result = Install-StagedRelease $AppPath
    if($null -eq $result) {
        return
    }
    if($result.Applied) {
        Write-SupervisorLog "Apliqué la versión publicada nueva ($($result.Description)). La anterior quedó en $(Get-PreviousReleasePath $AppPath)."
    } else {
        Write-SupervisorLog "No pude aplicar la versión publicada nueva ($($result.Description)): $($result.Error). Sigo con la que había."
    }
}

function Clear-RestartRequest([string]$AppPath) {
    if(-not $AppPath) {
        return $false
    }
    $request = Get-RestartRequestPath $AppPath
    if(-not (Test-Path -LiteralPath $request)) {
        return $false
    }
    try {
        Remove-Item -LiteralPath $request -Force
    } catch {
        Write-SupervisorLog "No pude borrar ${request}: $($_.Exception.GetBaseException().Message)"
    }
    return $true
}

<#
.SYNOPSIS
Si otro proceso tiene el candado del bot. El bot abre el archivo para escritura compartiendo solo la lectura, así que
pedir escritura falla con una violación de uso compartido mientras él viva. Cualquier otro error se toma como libre:
lo peor que pasa es que el bot salga con código 3 y el supervisor vuelva a la reserva.
#>
function Test-InstanceLockHeld {
    if(-not (Test-Path -LiteralPath $LockPath)) {
        return $false
    }
    try {
        $stream = New-Object System.IO.FileStream($LockPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, $LockProbeShare)
        $stream.Dispose()
        return $false
    } catch {
        $code = $_.Exception.GetBaseException().HResult -band 0xFFFF
        return ($code -eq $SharingViolation) -or ($code -eq $LockViolation)
    }
}

function Get-InstanceLockOwner {
    try {
        $stream = New-Object System.IO.FileStream($LockPath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, $LockProbeShare)
        $reader = New-Object System.IO.StreamReader($stream)
        try {
            $content = $reader.ReadToEnd()
        } finally {
            $reader.Dispose()
        }
        if($content -match 'pid=(\d+)') {
            return $Matches[1]
        }
    } catch {
        return $null
    }
    return $null
}

function Wait-InstanceLockRelease([string]$Reason) {
    $owner = Get-InstanceLockOwner
    $ownerText = if($owner) { " (PID $owner)" } else { '' }
    Write-SupervisorLog "Otra instancia de IAConector$ownerText tiene el candado ($Reason): quedo en reserva, reviso cada $StandbySeconds s y lanzo el bot cuando se libere."
    do {
        Start-Sleep -Seconds $StandbySeconds
    } while(Test-InstanceLockHeld)
    Write-SupervisorLog 'El candado está libre: salgo de la reserva.'
}

function Invoke-Bot($Command) {
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $Command.FileName
    $startInfo.Arguments = $Command.Arguments
    $startInfo.WorkingDirectory = $Command.WorkingDirectory
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = $Utf8NoBom
    $startInfo.StandardErrorEncoding = $Utf8NoBom
    foreach($name in $Command.Environment.Keys) {
        $startInfo.EnvironmentVariables[$name] = $Command.Environment[$name]
    }
    $process = [System.Diagnostics.Process]::Start($startInfo)
    try {
        Copy-BotOutput $process
        while(-not $process.WaitForExit(1000)) { }
        return $process.ExitCode
    } finally {
        $process.Dispose()
    }
}

<#
.SYNOPSIS
Copia al log stdout y stderr del bot hasta que ambos se cierran o, si el bot ya terminó, hasta $OutputDrainSeconds
después: un proceso hijo que siguió vivo mantiene abierta la tubería y no hay que esperarlo.
#>
function Copy-BotOutput($Process) {
    $outputs = @(
        @{ Reader = $Process.StandardOutput; Pending = $null },
        @{ Reader = $Process.StandardError; Pending = $null }
    )
    $exitedAt = $null
    while($true) {
        $open = @($outputs | Where-Object { $_.Reader })
        if($open.Count -eq 0) {
            return
        }
        foreach($output in $open) {
            if(-not $output.Pending) {
                $output.Pending = $output.Reader.ReadLineAsync()
            }
        }
        [void][System.Threading.Tasks.Task]::WaitAny([System.Threading.Tasks.Task[]]@($open | ForEach-Object { $_.Pending }), 1000)
        foreach($output in $open) {
            if(-not $output.Pending.IsCompleted) {
                continue
            }
            $line = $null
            if($output.Pending.Status -eq [System.Threading.Tasks.TaskStatus]::RanToCompletion) {
                $line = $output.Pending.Result
            }
            $output.Pending = $null
            if($null -eq $line) {
                $output.Reader = $null
            } else {
                Write-LogLine $line
                if($script:WatchBuildErrors -and $line -match $BuildErrorPattern) {
                    $script:SawBuildError = $true
                }
            }
        }
        if($Process.HasExited) {
            if(-not $exitedAt) {
                $exitedAt = Get-Date
            } elseif(((Get-Date) - $exitedAt).TotalSeconds -ge $OutputDrainSeconds) {
                return
            }
        }
    }
}

$mutex = New-Object System.Threading.Mutex($false, $SupervisorMutexName)
$ownsMutex = $false
try {
    $ownsMutex = $mutex.WaitOne(0)
} catch [System.Threading.AbandonedMutexException] {
    $ownsMutex = $true
}
if(-not $ownsMutex) {
    Write-Host 'Ya hay un supervisor de IAConector corriendo; este termina sin hacer nada.'
    $mutex.Dispose()
    exit 0
}

try {
    [Console]::OutputEncoding = $Utf8NoBom
} catch {
    Write-Host "No pude pasar la consola a UTF-8; la salida del bot puede verse con caracteres raros: $($_.Exception.Message)"
}

$supervisorExitCode = 0
try {
    Open-Log
    $delay = $InitialDelaySeconds
    $recentExits = @()
    $crashAlerted = $false
    Write-SupervisorLog "Supervisor iniciado (PID $PID). Log: $LogFile"
    while($true) {
        if(-not $script:Log) {
            Open-Log
        }
        if(Test-InstanceLockHeld) {
            Wait-InstanceLockRelease 'detectado antes de lanzar el bot'
            $delay = $InitialDelaySeconds
            continue
        }
        $appPath = Get-ReleaseAppPath
        if($appPath) {
            Install-PendingRelease $appPath
        }
        [void](Clear-RestartRequest $appPath)
        $command = Get-BotCommand
        Write-SupervisorLog "Lanzo el bot: $($command.Display)"
        $script:WatchBuildErrors = $command.Compiles
        $script:SawBuildError = $false
        $started = Get-Date
        try {
            $exitCode = Invoke-Bot $command
        } catch {
            Write-SupervisorLog "No pude lanzar el bot: $($_.Exception.Message)"
            $exitCode = $LaunchFailedExitCode
        }
        $now = Get-Date
        $uptime = $now - $started
        if($exitCode -eq $AnotherInstanceExitCode) {
            Wait-InstanceLockRelease 'el bot salió con código 3'
            $delay = $InitialDelaySeconds
            continue
        }
        if(Clear-RestartRequest $appPath) {
            Write-SupervisorLog ('El bot se detuvo a pedido de publish.ps1 -Restart (código {0} tras {1:N0} s); no cuenta como caída. Lo relanzo en {2} s.' -f $exitCode, $uptime.TotalSeconds, $InitialDelaySeconds)
            Start-Sleep -Seconds $InitialDelaySeconds
            $delay = $InitialDelaySeconds
            continue
        }
        if($uptime.TotalMinutes -ge $StableRunMinutes) {
            $delay = $InitialDelaySeconds
            $recentExits = @()
            $crashAlerted = $false
        }
        $recentExits = @($recentExits | Where-Object { ($now - $_).TotalMinutes -le $CrashAlertWindowMinutes })
        if($exitCode -ne 0) {
            $recentExits += $now
        }
        if($script:SawBuildError -and $exitCode -ne 0) {
            Write-SupervisorLog 'ALERTA: el bot no compila (dotnet run falló al compilar; el error está más arriba en el log). Corrige el código o corre con la versión publicada (scripts\publish.ps1); sigo reintentando con espera creciente.'
        } elseif(-not $crashAlerted -and $recentExits.Count -ge $CrashAlertCount) {
            Write-SupervisorLog ('ALERTA: el bot se cayó {0} veces en {1} min, al arrancar o poco después; la causa está más arriba en el log. Sigo reintentando con espera creciente.' -f $recentExits.Count, $CrashAlertWindowMinutes)
            $crashAlerted = $true
        }
        Write-SupervisorLog ('El bot terminó con código {0} tras {1:N0} s; lo relanzo en {2} s.' -f $exitCode, $uptime.TotalSeconds, $delay)
        Start-Sleep -Seconds $delay
        $delay = [Math]::Min($delay * 2, $MaxDelaySeconds)
    }
} catch {
    Write-SupervisorLog "El supervisor falló: $($_.Exception.Message)"
    $supervisorExitCode = 1
} finally {
    Close-Log
    $mutex.ReleaseMutex()
    $mutex.Dispose()
}
exit $supervisorExitCode
