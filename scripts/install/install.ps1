<#
.SYNOPSIS
Instala IAConector para tu usuario de Windows, sin permisos de administrador, y corre la configuración guiada.

.DESCRIPTION
Copia iaconector.exe, la carpeta runtimes (whisper.cpp, para las notas de voz) y appsettings.json de esta carpeta a -InstallPath (por defecto
%LOCALAPPDATA%\Programs\IAConector), crea ahí el acceso "iaconector" y agrega esa carpeta al PATH de tu usuario. Después
corre "iaconector setup", que pide el token del bot y detecta tu grupo; con -NoSetup se lo salta.

Con -Autostart corre además "iaconector autostart on", que registra la tarea programada "IAConector-app" de tu usuario:
levanta sin ventana el supervisor del bot al iniciar sesión, al desbloquear, al volver de suspensión y cada 15 min si no
está corriendo, y el supervisor vuelve a levantar el bot en segundos si se cae. Sin -Autostart no se registra nada:
arrancas el bot cuando quieras con "iaconector", y el arranque automático se activa o apaga después con
"iaconector autostart on" u "off". El bot escribe su log, rotado por tamaño, en %LOCALAPPDATA%\IAConector\logs\iaconector.log.
Con la tarea instalada, "iaconector status", "iaconector restart" e "iaconector stop" la manejan. Si encuentra la tarea
"IAConector" del arranque automático anterior (scripts\supervisor.ps1 del repo), la borra: quedaría compitiendo con esta.

Si el bot ya corre desde -InstallPath, lo detiene para reemplazarlo; si la tarea "IAConector-app" ya estaba instalada y
corre el iaconector.exe de -InstallPath, la vuelve a registrar (por si cambió su definición) y la arranca con la versión
nueva. Si la tarea corre otra instalación (por ejemplo la app de escritorio), sin -Autostart la deja como está; con
-Autostart la pasa a esta instalación y lo avisa. Volver a correrlo actualiza la instalación; tu configuración
(%APPDATA%\IAConector\config.json) no se toca. -WhatIf muestra lo que haría sin cambiar nada.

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
    [ValidateSet('IAConector-app')]
    [string]$TaskName = 'IAConector-app'
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$exeName = 'iaconector.exe'
$source = $PSScriptRoot
$sourceExe = Join-Path $source $exeName
if(-not (Test-Path -LiteralPath $sourceExe)) {
    throw "No encontré $exeName junto a este script ($source). Descomprime el paquete completo y vuelve a correrlo."
}

$InstallPath = [System.IO.Path]::GetFullPath($InstallPath).TrimEnd('\')
$targetExe = Join-Path $InstallPath $exeName
$legacyLauncher = Join-Path $InstallPath 'iaconector.cmd'
$legacyTaskName = 'IAConector'

function Get-ProcessRunningFrom([string]$Folder) {
    $prefix = $Folder.TrimEnd('\') + '\'
    return @(Get-Process -Name 'iaconector', 'IAConector.Api' -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
    })
}

<#
.SYNOPSIS
El PATH de tu usuario tal como está en el registro, sin expandir: [Environment]::GetEnvironmentVariable lo expande y
SetEnvironmentVariable lo guarda como REG_SZ, así que las entradas con %USERPROFILE% y otras variables quedarían fijas.
#>
function Get-UserPathEntries {
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment')
    if($null -eq $key) {
        return @()
    }
    try {
        $raw = [string]$key.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
    } finally {
        $key.Dispose()
    }
    return @($raw.Split(';') | Where-Object { $_ })
}

function Set-UserPathEntries([string[]]$Entries) {
    $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment')
    try {
        $key.SetValue('Path', ($Entries -join ';'), [Microsoft.Win32.RegistryValueKind]::ExpandString)
    } finally {
        $key.Dispose()
    }
    if(-not ('IAConectorInstall.NativeMethods' -as [type])) {
        Add-Type -Namespace IAConectorInstall -Name NativeMethods -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
'@
    }
    $result = [UIntPtr]::Zero
    [IAConectorInstall.NativeMethods]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [UIntPtr]::Zero, 'Environment', 2, 5000, [ref]$result) | Out-Null
}

function Test-SamePathEntry([string]$Entry, [string]$Folder) {
    return [Environment]::ExpandEnvironmentVariables($Entry).TrimEnd('\') -ieq $Folder
}

function Add-UserPath([string]$Folder) {
    $entries = @(Get-UserPathEntries)
    $present = @($entries | Where-Object { Test-SamePathEntry $_ $Folder })
    if($present.Count -gt 0) {
        return $false
    }
    if($PSCmdlet.ShouldProcess('PATH de tu usuario', "Agregar $Folder")) {
        Set-UserPathEntries ($entries + $Folder)
        $env:Path = "$env:Path;$Folder"
    }
    return $true
}

<#
.SYNOPSIS
La tarea "IAConector" del arranque automático anterior corría scripts\supervisor.ps1 desde el repo, que ya no existe:
quedaría disparándose cada 15 min sin hacer nada o, con un repo viejo, levantando un segundo bot que compite por el
candado. Solo se borra si de verdad es esa (su acción menciona supervisor.ps1), junto con los supervisores que sigan
corriendo.
#>
function Remove-LegacyAutostart {
    $legacy = Get-ScheduledTask -TaskName $legacyTaskName -ErrorAction SilentlyContinue
    if(-not $legacy) {
        return
    }
    $mentionsSupervisor = @($legacy.Actions | Where-Object { "$($_.Execute) $($_.Arguments)" -like '*supervisor.ps1*' }).Count -gt 0
    if(-not $mentionsSupervisor) {
        return
    }
    if($PSCmdlet.ShouldProcess("Tarea programada $legacyTaskName (arranque automático anterior, con supervisor.ps1)", 'Borrar')) {
        Stop-ScheduledTask -TaskName $legacyTaskName -ErrorAction SilentlyContinue
        Unregister-ScheduledTask -TaskName $legacyTaskName -Confirm:$false
        $supervisors = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe' OR Name='pwsh.exe'" |
            Where-Object { $_.CommandLine -and $_.CommandLine -like '*supervisor.ps1*' })
        foreach($process in $supervisors) {
            & (Join-Path $env:SystemRoot 'System32\taskkill.exe') /PID $process.ProcessId /T /F | Out-Null
        }
        Write-Host "Borré la tarea `"$legacyTaskName`" del arranque automático anterior$(if($supervisors.Count -gt 0) { " y bajé su supervisor con su bot" })."
    }
}

<#
.SYNOPSIS
Dice si alguna acción de la tarea arranca uno de estos programas. "iaconector autostart on" registra
conhost.exe --headless "<iaconector.exe>" run --supervised, y las tareas de antes corrían
conhost.exe --headless "<cmd.exe>" /d /s /c ""<IAConector.Api.exe>" >> ...": se miran el programa de la acción y cada
ruta entre comillas de sus argumentos, como rutas completas y sin distinguir mayúsculas. Es la misma regla que usa
uninstall.ps1.
#>
function Test-TaskRunsExecutable([object]$Task, [string[]]$Executables) {
    $targets = @($Executables | ForEach-Object { [System.IO.Path]::GetFullPath($_) })
    foreach($action in @($Task.Actions)) {
        $execute = if($action.PSObject.Properties['Execute']) { [string]$action.Execute } else { '' }
        $arguments = if($action.PSObject.Properties['Arguments']) { [string]$action.Arguments } else { '' }
        $quoted = @([regex]::Matches($arguments, '"([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
        foreach($candidate in @($execute) + $quoted) {
            $path = [Environment]::ExpandEnvironmentVariables($candidate.Trim().Trim('"'))
            if(-not $path -or -not [System.IO.Path]::IsPathRooted($path)) {
                continue
            }
            try {
                $full = [System.IO.Path]::GetFullPath($path)
            } catch {
                continue
            }
            if(@($targets | Where-Object { $_ -ieq $full }).Count -gt 0) {
                return $true
            }
        }
    }
    return $false
}

function Register-Autostart {
    if($PSCmdlet.ShouldProcess("Tarea programada $TaskName", 'Registrar y arrancar con "iaconector autostart on"')) {
        & $targetExe autostart on
        if($LASTEXITCODE -ne 0) {
            throw "No pude activar el arranque automático: ""iaconector autostart on"" terminó con código $LASTEXITCODE."
        }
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
    $sourceRuntimes = Join-Path $source 'runtimes'
    if(Test-Path -LiteralPath $sourceRuntimes) {
        $targetRuntimes = Join-Path $InstallPath 'runtimes'
        if(Test-Path -LiteralPath $targetRuntimes) {
            Remove-Item -LiteralPath $targetRuntimes -Recurse -Force
        }
        Copy-Item -LiteralPath $sourceRuntimes -Destination $InstallPath -Recurse -Force
        Get-ChildItem -LiteralPath $targetRuntimes -File -Recurse | Unblock-File
    }
    Unblock-File -LiteralPath $targetExe
    foreach($legacy in @($legacyLauncher, (Join-Path $InstallPath 'IAConector.Api.exe'))) {
        if(Test-Path -LiteralPath $legacy) {
            Remove-Item -LiteralPath $legacy -Force
        }
    }
    Write-Host "IAConector quedó en $InstallPath."
}

$pathAdded = Add-UserPath $InstallPath

if(-not $NoSetup -and $PSCmdlet.ShouldProcess($targetExe, 'Correr la configuración guiada (setup)')) {
    & $targetExe setup
    if($LASTEXITCODE -ne 0) {
        Write-Warning 'La configuración no terminó. Cuando quieras, córrela de nuevo con: iaconector setup'
    }
}

$installedExecutables = @($targetExe, (Join-Path $InstallPath 'IAConector.Api.exe'))
$existingTask = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
$taskRunsThisInstall = $existingTask -and (Test-TaskRunsExecutable $existingTask $installedExecutables)
$autostartActive = $false
if($Autostart) {
    if($existingTask -and -not $taskRunsThisInstall) {
        Write-Warning "La tarea `"$TaskName`" arrancaba otra instalación de IAConector. Como pediste -Autostart, ahora arranca la de $InstallPath y la otra ya no arranca sola."
    }
    Remove-LegacyAutostart
    Register-Autostart
    $autostartActive = $true
} elseif($taskRunsThisInstall) {
    Write-Host "La tarea `"$TaskName`" ya estaba instalada: la actualizo y arranco el bot con la versión nueva."
    Register-Autostart
    $autostartActive = $true
} elseif($existingTask) {
    Write-Host "La tarea `"$TaskName`" arranca otra instalación de IAConector (por ejemplo la app de escritorio): la dejo como está."
}

Write-Host ''
Write-Host 'Listo.'
if($pathAdded) {
    Write-Host 'Abre una terminal nueva para usar el comando "iaconector" (el PATH se actualiza en las ventanas nuevas).'
}
if($autostartActive) {
    Write-Host 'El bot ya corre en segundo plano y vuelve solo al iniciar sesión. Para verlo: iaconector status'
} else {
    Write-Host 'Arranca el bot con: iaconector    (para que arranque solo al iniciar sesión, repite con -Autostart)'
}
Write-Host "Para desinstalar: powershell -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $InstallPath 'uninstall.ps1')`""
