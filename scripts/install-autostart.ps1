<#
.SYNOPSIS
Registra la tarea programada "IAConector" que mantiene el bot corriendo sin ventana.

.DESCRIPTION
La tarea es de tu usuario (no pide permisos de administrador) y corre scripts\supervisor.ps1 oculto
(conhost --headless). Se dispara al iniciar sesión, al desbloquear el equipo, al volver de suspensión o
hibernación, y cada 15 min desde que se instala (un disparo de hora propio, sin esperar a un nuevo inicio de
sesión). Si la tarea ya está corriendo, el disparo no hace nada (IgnoreNew), y el supervisor además es de instancia
única, así que nunca quedan dos.

El supervisor corre la versión publicada con scripts\publish.ps1 si existe (en %LOCALAPPDATA%\IAConector\app, o en
-PublishedAppPath si publicas con publish.ps1 -OutputPath); con -UseDotnetRun corre siempre "dotnet run", y con
-ExePath, ese ejecutable.

Volver a ejecutarlo actualiza la tarea. Para quitarla: scripts\uninstall-autostart.ps1.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-autostart.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -ExePath C:\IAConector\IAConector.Api.exe -NoStart

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install-autostart.ps1 -PublishedAppPath D:\IAConector\app
#>
[CmdletBinding()]
param(
    [string]$TaskName = 'IAConector',
    [string]$ExePath = '',
    [string]$PublishedAppPath = '',
    [string]$LaunchProfile = 'http',
    [switch]$UseDotnetRun,
    [switch]$NoStart
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$supervisor = Join-Path $PSScriptRoot 'supervisor.ps1'
$repoPath = Split-Path -Parent $PSScriptRoot
$system32 = Join-Path $env:SystemRoot 'System32'
$conhost = Join-Path $system32 'conhost.exe'
$powershell = Join-Path $system32 'WindowsPowerShell\v1.0\powershell.exe'

if(-not (Test-Path -LiteralPath $supervisor)) {
    throw "No encontré $supervisor."
}
if(-not (Test-Path -LiteralPath $conhost)) {
    throw "No encontré $conhost."
}
if($ExePath -and $PublishedAppPath) {
    throw 'Pasa -ExePath o -PublishedAppPath, no los dos.'
}
if($UseDotnetRun -and $PublishedAppPath) {
    throw 'Con -UseDotnetRun el supervisor no usa la versión publicada: no pases -PublishedAppPath.'
}
if($ExePath) {
    $ExePath = (Resolve-Path -LiteralPath $ExePath).Path
} elseif(-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'No encontré dotnet en el PATH. Instala el SDK de .NET 10 o pasa -ExePath con un ejecutable publicado.'
}
if($PublishedAppPath) {
    $PublishedAppPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PublishedAppPath).TrimEnd('\')
}

$supervisorArguments = '--headless "{0}" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{1}" -RepoPath "{2}" -LaunchProfile {3}' -f $powershell, $supervisor, $repoPath, $LaunchProfile
if($ExePath) {
    $supervisorArguments += ' -ExePath "{0}"' -f $ExePath
} elseif($UseDotnetRun) {
    $supervisorArguments += ' -UseDotnetRun'
} elseif($PublishedAppPath) {
    $supervisorArguments += ' -PublishedAppPath "{0}"' -f $PublishedAppPath
}

$userSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$repetitionStart = (Get-Date).ToString('s', [System.Globalization.CultureInfo]::InvariantCulture)
$wakeQuery = '<QueryList><Query Id="0" Path="System">' +
    '<Select Path="System">*[System[Provider[@Name=''Microsoft-Windows-Power-Troubleshooter''] and EventID=1]]</Select>' +
    '<Select Path="System">*[System[Provider[@Name=''Microsoft-Windows-Kernel-Power''] and EventID=507]]</Select>' +
    '</Query></QueryList>'

function ConvertTo-XmlText([string]$Value) {
    return [System.Security.SecurityElement]::Escape($Value)
}

$taskXml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Mantiene IAConector corriendo: lanza scripts\supervisor.ps1 al iniciar sesión, al desbloquear, al despertar y cada 15 min. Se quita con scripts\uninstall-autostart.ps1.</Description>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>$(ConvertTo-XmlText $userSid)</UserId>
    </LogonTrigger>
    <TimeTrigger>
      <Enabled>true</Enabled>
      <StartBoundary>$repetitionStart</StartBoundary>
      <Repetition>
        <Interval>PT15M</Interval>
        <StopAtDurationEnd>false</StopAtDurationEnd>
      </Repetition>
    </TimeTrigger>
    <SessionStateChangeTrigger>
      <Enabled>true</Enabled>
      <StateChange>SessionUnlock</StateChange>
      <UserId>$(ConvertTo-XmlText $userSid)</UserId>
    </SessionStateChangeTrigger>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Subscription>$(ConvertTo-XmlText $wakeQuery)</Subscription>
    </EventTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>$(ConvertTo-XmlText $userSid)</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>LeastPrivilege</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>5</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$(ConvertTo-XmlText $conhost)</Command>
      <Arguments>$(ConvertTo-XmlText $supervisorArguments)</Arguments>
      <WorkingDirectory>$(ConvertTo-XmlText $repoPath)</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@

Register-ScheduledTask -TaskName $TaskName -Xml $taskXml -Force | Out-Null
Write-Host "Tarea `"$TaskName`" registrada: levanta el bot al iniciar sesión, al desbloquear, al despertar y cada 15 min."
Write-Host "Log: $(Join-Path $env:LOCALAPPDATA 'IAConector\logs\iaconector.log')"

if($NoStart) {
    Write-Host 'No la arranqué (-NoStart): corre sola en el próximo disparo, o usa Start-ScheduledTask -TaskName IAConector.'
    return
}
Start-ScheduledTask -TaskName $TaskName
Write-Host 'Tarea arrancada. Si ya corría un bot a mano, el tuyo sigue y el supervisor de la tarea queda en reserva: toma su lugar si se cae.'
