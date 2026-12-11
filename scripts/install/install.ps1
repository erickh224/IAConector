<#
.SYNOPSIS
Instala IAConector para tu usuario de Windows, sin permisos de administrador, y corre la configuración guiada.

.DESCRIPTION
Copia IAConector.Api.exe y appsettings.json de esta carpeta a -InstallPath (por defecto
%LOCALAPPDATA%\Programs\IAConector), crea ahí el acceso "iaconector" y agrega esa carpeta al PATH de tu usuario. Después
corre "iaconector setup", que pide el token del bot y detecta tu grupo; con -NoSetup se lo salta.

Con -Autostart registra además la tarea programada "IAConector-app" de tu usuario: levanta el bot sin ventana al iniciar
sesión, al desbloquear, al volver de suspensión y cada 15 min si se cayó. Sin -Autostart no se registra nada: arrancas el
bot cuando quieras con "iaconector". La salida del bot queda en %LOCALAPPDATA%\IAConector\logs\iaconector-app.log.

Si el bot ya corre desde -InstallPath, lo detiene para reemplazarlo. Volver a correrlo actualiza la instalación; tu
configuración (%APPDATA%\IAConector\config.json) no se toca. -WhatIf muestra lo que haría sin cambiar nada.

Para desinstalar: uninstall.ps1, que queda copiado en -InstallPath.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -Autostart
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$InstallPath = (Join-Path $env:LOCALAPPDATA 'Programs\IAConector'),
    [switch]$Autostart,
    [switch]$NoSetup,
    [string]$TaskName = 'IAConector-app'
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$exeName = 'IAConector.Api.exe'
$source = $PSScriptRoot
$sourceExe = Join-Path $source $exeName
if(-not (Test-Path -LiteralPath $sourceExe)) {
    throw "No encontré $exeName junto a este script ($source). Descomprime el paquete completo y vuelve a correrlo."
}

$InstallPath = [System.IO.Path]::GetFullPath($InstallPath).TrimEnd('\')
$targetExe = Join-Path $InstallPath $exeName
$launcher = Join-Path $InstallPath 'iaconector.cmd'
$logPath = Join-Path $env:LOCALAPPDATA 'IAConector\logs\iaconector-app.log'

function Get-ProcessRunningFrom([string]$Folder) {
    $prefix = $Folder.TrimEnd('\') + '\'
    return @(Get-Process -Name 'IAConector.Api' -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
    })
}

function Add-UserPath([string]$Folder) {
    $current = [Environment]::GetEnvironmentVariable('Path', 'User')
    $entries = @()
    if($current) {
        $entries = @($current.Split(';') | Where-Object { $_ })
    }
    $present = @($entries | Where-Object { $_.TrimEnd('\') -ieq $Folder })
    if($present.Count -gt 0) {
        return $false
    }
    if($PSCmdlet.ShouldProcess('PATH de tu usuario', "Agregar $Folder")) {
        [Environment]::SetEnvironmentVariable('Path', (($entries + $Folder) -join ';'), 'User')
        $env:Path = "$env:Path;$Folder"
    }
    return $true
}

function ConvertTo-XmlText([string]$Value) {
    return [System.Security.SecurityElement]::Escape($Value)
}

function Register-Autostart {
    $system32 = Join-Path $env:SystemRoot 'System32'
    $conhost = Join-Path $system32 'conhost.exe'
    $cmd = Join-Path $system32 'cmd.exe'
    if(-not (Test-Path -LiteralPath $conhost)) {
        throw "No encontré ${conhost}: esta versión de Windows no puede correr el bot sin ventana."
    }
    $userSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $repetitionStart = (Get-Date).ToString('s', [System.Globalization.CultureInfo]::InvariantCulture)
    $wakeQuery = '<QueryList><Query Id="0" Path="System">' +
        '<Select Path="System">*[System[Provider[@Name=''Microsoft-Windows-Power-Troubleshooter''] and EventID=1]]</Select>' +
        '<Select Path="System">*[System[Provider[@Name=''Microsoft-Windows-Kernel-Power''] and EventID=507]]</Select>' +
        '</Query></QueryList>'
    $arguments = '--headless "{0}" /d /s /c ""{1}" >> "{2}" 2>&1"' -f $cmd, $targetExe, $logPath
    $taskXml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>Mantiene IAConector corriendo sin ventana: al iniciar sesión, al desbloquear, al despertar y cada 15 min si se cayó. Se quita con uninstall.ps1.</Description>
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
    <RestartOnFailure>
      <Interval>PT1M</Interval>
      <Count>3</Count>
    </RestartOnFailure>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$(ConvertTo-XmlText $conhost)</Command>
      <Arguments>$(ConvertTo-XmlText $arguments)</Arguments>
      <WorkingDirectory>$(ConvertTo-XmlText $InstallPath)</WorkingDirectory>
    </Exec>
  </Actions>
</Task>
"@
    if($PSCmdlet.ShouldProcess("Tarea programada $TaskName", 'Registrar y arrancar')) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $logPath) -Force | Out-Null
        Register-ScheduledTask -TaskName $TaskName -Xml $taskXml -Force | Out-Null
        Start-ScheduledTask -TaskName $TaskName
        Write-Host "Tarea `"$TaskName`" registrada y arrancada. Log: $logPath"
    }
}

$running = @(Get-ProcessRunningFrom $InstallPath)
if($running.Count -gt 0 -and $PSCmdlet.ShouldProcess("IAConector (PID $(($running | ForEach-Object { $_.Id }) -join ', '))", 'Detener para actualizar')) {
    $running | Stop-Process -Force
    Start-Sleep -Seconds 1
}

if($PSCmdlet.ShouldProcess($InstallPath, 'Copiar IAConector')) {
    New-Item -ItemType Directory -Path $InstallPath -Force | Out-Null
    foreach($file in @($exeName, 'appsettings.json', 'README.md', 'config.example.json', 'VERSION', 'uninstall.ps1')) {
        $path = Join-Path $source $file
        if(Test-Path -LiteralPath $path) {
            Copy-Item -LiteralPath $path -Destination $InstallPath -Force
        }
    }
    Unblock-File -LiteralPath $targetExe
    [System.IO.File]::WriteAllText($launcher, "@`"%~dp0$exeName`" %*`r`n", (New-Object System.Text.UTF8Encoding($false)))
    Write-Host "IAConector quedó en $InstallPath."
}

$pathAdded = Add-UserPath $InstallPath

if(-not $NoSetup -and $PSCmdlet.ShouldProcess($targetExe, 'Correr la configuración guiada (setup)')) {
    & $targetExe setup
    if($LASTEXITCODE -ne 0) {
        Write-Warning 'La configuración no terminó. Cuando quieras, córrela de nuevo con: iaconector setup'
    }
}

if($Autostart) {
    Register-Autostart
}

Write-Host ''
Write-Host 'Listo.'
if($pathAdded) {
    Write-Host 'Abre una terminal nueva para usar el comando "iaconector" (el PATH se actualiza en las ventanas nuevas).'
}
if($Autostart) {
    Write-Host 'El bot ya corre en segundo plano y vuelve solo al iniciar sesión.'
} else {
    Write-Host 'Arranca el bot con: iaconector    (para que arranque solo al iniciar sesión, repite con -Autostart)'
}
Write-Host "Para desinstalar: powershell -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $InstallPath 'uninstall.ps1')`""
