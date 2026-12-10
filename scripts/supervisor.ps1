<#
.SYNOPSIS
Mantiene IAConector corriendo: lo lanza, guarda su salida en un log y lo vuelve a lanzar si termina.

.DESCRIPTION
Por defecto corre "dotnet run --project <repo>\IAConector.Api --launch-profile http"; con -ExePath corre un
ejecutable publicado. La salida del bot y la del supervisor van a %LOCALAPPDATA%\IAConector\logs\iaconector.log
(pasados -MaxLogMegabytes se rota a iaconector.log.1, también con el bot corriendo).

El supervisor lee la salida del bot por tuberías y es el único que escribe el log: los procesos que lance el bot
(claude, servidores MCP, herdr) heredan a lo más la tubería, nunca el archivo, así que si quedan vivos tras una caída
no traban el log ni el relanzamiento. Si el log está tomado por otro proceso, escribe en uno nuevo con fecha y hora.

Si el bot termina, espera y lo relanza: 5 s la primera vez y el doble cada vez, hasta 5 min. Si el bot alcanzó a
estar arriba 10 min, la espera vuelve a 5 s. Si el bot sale con código 3, otra instancia tiene el candado: el
supervisor no insiste y termina con ese mismo código.

Un solo supervisor a la vez (mutex con nombre): si ya hay uno, este termina sin hacer nada.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\supervisor.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\supervisor.ps1 -ExePath C:\IAConector\IAConector.Api.exe
#>
[CmdletBinding()]
param(
    [string]$RepoPath = '',
    [string]$ExePath = '',
    [string]$LaunchProfile = 'http',
    [string]$AspNetCoreEnvironment = 'Development',
    [string]$Urls = 'http://localhost:5180',
    [string]$LogDirectory = (Join-Path $env:LOCALAPPDATA 'IAConector\logs'),
    [int]$InitialDelaySeconds = 5,
    [int]$MaxDelaySeconds = 300,
    [int]$StableRunMinutes = 10,
    [int]$MaxLogMegabytes = 10
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

if(-not $RepoPath) {
    $RepoPath = Split-Path -Parent $PSScriptRoot
}
$AnotherInstanceExitCode = 3
$LaunchFailedExitCode = -1
$MutexName = 'Local\IAConector.Supervisor'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$LogShare = [System.IO.FileShare]'ReadWrite, Delete'
$MaxLogBytes = [long]$MaxLogMegabytes * 1MB
$RotationRetryBytes = 1MB
$OutputDrainSeconds = 3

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

function Get-BotCommand {
    if($ExePath) {
        $exe = (Resolve-Path -LiteralPath $ExePath).Path
        return @{
            FileName = $exe
            Arguments = ''
            Display = $exe
            WorkingDirectory = Split-Path -Parent $exe
            Environment = @{ ASPNETCORE_ENVIRONMENT = $AspNetCoreEnvironment; ASPNETCORE_URLS = $Urls }
        }
    }
    $project = Join-Path $RepoPath 'IAConector.Api'
    if(-not (Test-Path -LiteralPath (Join-Path $project 'IAConector.Api.csproj'))) {
        throw "No encontré IAConector.Api.csproj en $project. Pasa -RepoPath o -ExePath."
    }
    $arguments = 'run --project "{0}" --launch-profile {1}' -f $project, $LaunchProfile
    return @{
        FileName = 'dotnet'
        Arguments = $arguments
        Display = "dotnet $arguments"
        WorkingDirectory = $project
        Environment = @{}
    }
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

$mutex = New-Object System.Threading.Mutex($false, $MutexName)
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
    $command = Get-BotCommand
    $delay = $InitialDelaySeconds
    Write-SupervisorLog "Supervisor iniciado (PID $PID). Log: $LogFile"
    while($true) {
        if(-not $script:Log) {
            Open-Log
        }
        Write-SupervisorLog "Lanzo el bot: $($command.Display)"
        $started = Get-Date
        try {
            $exitCode = Invoke-Bot $command
        } catch {
            Write-SupervisorLog "No pude lanzar el bot: $($_.Exception.Message)"
            $exitCode = $LaunchFailedExitCode
        }
        $uptime = (Get-Date) - $started
        if($exitCode -eq $AnotherInstanceExitCode) {
            Write-SupervisorLog 'El bot salió con código 3: ya hay otra instancia de IAConector con el candado. El supervisor termina.'
            $supervisorExitCode = $AnotherInstanceExitCode
            break
        }
        if($uptime.TotalMinutes -ge $StableRunMinutes) {
            $delay = $InitialDelaySeconds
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
