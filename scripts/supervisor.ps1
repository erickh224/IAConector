<#
.SYNOPSIS
Mantiene IAConector corriendo: lo lanza, guarda su salida en un log y lo vuelve a lanzar si termina.

.DESCRIPTION
Por defecto corre "dotnet run --project <repo>\IAConector.Api --launch-profile http"; con -ExePath corre un
ejecutable publicado. La salida del bot y la del supervisor van a %LOCALAPPDATA%\IAConector\logs\iaconector.log
(pasados -MaxLogMegabytes se rota a iaconector.log.1).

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
$MutexName = 'Local\IAConector.Supervisor'
$Utf8NoBom = New-Object System.Text.UTF8Encoding($false)

New-Item -ItemType Directory -Force -Path $LogDirectory | Out-Null
$LogFile = Join-Path $LogDirectory 'iaconector.log'

function Write-SupervisorLog([string]$Message) {
    $line = '{0:yyyy-MM-dd HH:mm:ss} [supervisor] {1}' -f (Get-Date), $Message
    Write-Host $line
    try {
        [System.IO.File]::AppendAllText($LogFile, $line + [Environment]::NewLine, $Utf8NoBom)
    } catch {
        Write-Host "No pude escribir en ${LogFile}: $($_.Exception.Message)"
    }
}

function Step-LogRotation {
    if(-not (Test-Path -LiteralPath $LogFile)) {
        return
    }
    if((Get-Item -LiteralPath $LogFile).Length -lt ($MaxLogMegabytes * 1MB)) {
        return
    }
    Move-Item -LiteralPath $LogFile -Destination "$LogFile.1" -Force
}

function Get-BotCommand {
    if($ExePath) {
        $exe = (Resolve-Path -LiteralPath $ExePath).Path
        return @{
            CommandLine = '"{0}"' -f $exe
            WorkingDirectory = Split-Path -Parent $exe
            Environment = @{ ASPNETCORE_ENVIRONMENT = $AspNetCoreEnvironment; ASPNETCORE_URLS = $Urls }
        }
    }
    $project = Join-Path $RepoPath 'IAConector.Api'
    if(-not (Test-Path -LiteralPath (Join-Path $project 'IAConector.Api.csproj'))) {
        throw "No encontré IAConector.Api.csproj en $project. Pasa -RepoPath o -ExePath."
    }
    return @{
        CommandLine = 'dotnet run --project "{0}" --launch-profile {1}' -f $project, $LaunchProfile
        WorkingDirectory = $project
        Environment = @{}
    }
}

function Invoke-Bot($Command) {
    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = Join-Path $env:SystemRoot 'System32\cmd.exe'
    $startInfo.Arguments = '/d /s /c "chcp 65001 >nul & {0} >> "{1}" 2>&1"' -f $Command.CommandLine, $LogFile
    $startInfo.WorkingDirectory = $Command.WorkingDirectory
    $startInfo.UseShellExecute = $false
    foreach($name in $Command.Environment.Keys) {
        $startInfo.EnvironmentVariables[$name] = $Command.Environment[$name]
    }
    $process = [System.Diagnostics.Process]::Start($startInfo)
    try {
        while(-not $process.WaitForExit(1000)) { }
        return $process.ExitCode
    } finally {
        $process.Dispose()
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

$supervisorExitCode = 0
try {
    $command = Get-BotCommand
    $delay = $InitialDelaySeconds
    Write-SupervisorLog "Supervisor iniciado (PID $PID). Log: $LogFile"
    while($true) {
        Step-LogRotation
        Write-SupervisorLog "Lanzo el bot: $($command.CommandLine)"
        $started = Get-Date
        $exitCode = Invoke-Bot $command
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
    $mutex.ReleaseMutex()
    $mutex.Dispose()
}
exit $supervisorExitCode
