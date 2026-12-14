<#
.SYNOPSIS
Desinstala IAConector de tu usuario de Windows.

.DESCRIPTION
Borra la tarea programada "IAConector-app" si arranca el iaconector.exe de -InstallPath (por defecto
%LOCALAPPDATA%\Programs\IAConector); si arranca otra instalación, como la del instalador de la app de escritorio
(%LOCALAPPDATA%\IAConectorApp), la deja. Después detiene el bot que corre desde -InstallPath, quita esa carpeta del PATH
de tu usuario y la borra. Tu configuración
(%APPDATA%\IAConector\config.json, con el token del bot) se conserva para una próxima instalación; con -RemoveConfig
también se borra. Los datos del bot (%LOCALAPPDATA%\IAConector) no se tocan. -WhatIf muestra lo que haría sin cambiar
nada.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\IAConector\uninstall.ps1"
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$InstallPath = (Join-Path $env:LOCALAPPDATA 'Programs\IAConector'),
    [switch]$RemoveConfig,
    [string]$TaskName = 'IAConector-app'
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$InstallPath = [System.IO.Path]::GetFullPath($InstallPath).TrimEnd('\')
$configPath = if($env:IACONECTOR_CONFIG) { $env:IACONECTOR_CONFIG } else { Join-Path $env:APPDATA 'IAConector\config.json' }

<#
.SYNOPSIS
Dice si alguna acción de la tarea arranca uno de estos programas. "iaconector autostart on" registra
conhost.exe --headless "<iaconector.exe>" run --supervised, y las tareas de antes corrían
conhost.exe --headless "<cmd.exe>" /d /s /c ""<IAConector.Api.exe>" >> ...": se miran el programa de la acción y cada
ruta entre comillas de sus argumentos, como rutas completas y sin distinguir mayúsculas.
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

$installedExecutables = @((Join-Path $InstallPath 'iaconector.exe'), (Join-Path $InstallPath 'IAConector.Api.exe'))
$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if($task -and -not (Test-TaskRunsExecutable $task $installedExecutables)) {
    Write-Host "La tarea `"$TaskName`" arranca otra instalación de IAConector, no la de $InstallPath`: la dejo."
} elseif($task -and $PSCmdlet.ShouldProcess("Tarea programada $TaskName", 'Borrar')) {
    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "Tarea `"$TaskName`" borrada."
}

$prefix = $InstallPath + '\'
$running = @(Get-Process -Name 'iaconector', 'IAConector.Api' -ErrorAction SilentlyContinue | Where-Object {
    $_.Path -and $_.Path.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)
})
if($running.Count -gt 0 -and $PSCmdlet.ShouldProcess("IAConector (PID $(($running | ForEach-Object { $_.Id }) -join ', '))", 'Detener')) {
    $running | Stop-Process -Force
    Start-Sleep -Seconds 1
}

# El PATH se lee y se escribe sin expandir, como REG_EXPAND_SZ: [Environment]::SetEnvironmentVariable lo guardaría como
# REG_SZ con %USERPROFILE% y las demás variables ya reemplazadas.
$environmentKey = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment', $true)
if($null -ne $environmentKey) {
    try {
        $userPath = [string]$environmentKey.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        $entries = @($userPath.Split(';') | Where-Object { $_ })
        $kept = @($entries | Where-Object { [Environment]::ExpandEnvironmentVariables($_).TrimEnd('\') -ine $InstallPath })
        if($kept.Count -ne $entries.Count -and $PSCmdlet.ShouldProcess('PATH de tu usuario', "Quitar $InstallPath")) {
            $environmentKey.SetValue('Path', ($kept -join ';'), [Microsoft.Win32.RegistryValueKind]::ExpandString)
            Add-Type -Namespace IAConectorUninstall -Name NativeMethods -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
'@
            $result = [UIntPtr]::Zero
            [IAConectorUninstall.NativeMethods]::SendMessageTimeout([IntPtr]0xffff, 0x1A, [UIntPtr]::Zero, 'Environment', 2, 5000, [ref]$result) | Out-Null
            Write-Host "Quité $InstallPath del PATH."
        }
    } finally {
        $environmentKey.Dispose()
    }
}

if((Test-Path -LiteralPath $InstallPath) -and $PSCmdlet.ShouldProcess($InstallPath, 'Borrar la carpeta')) {
    Remove-Item -LiteralPath $InstallPath -Recurse -Force
    Write-Host "Borré $InstallPath."
}

if($RemoveConfig) {
    if((Test-Path -LiteralPath $configPath) -and $PSCmdlet.ShouldProcess($configPath, 'Borrar la configuración')) {
        Remove-Item -LiteralPath $configPath -Force
        Write-Host "Borré tu configuración ($configPath)."
    }
} elseif(Test-Path -LiteralPath $configPath) {
    Write-Host "Tu configuración sigue en $configPath (con -RemoveConfig también se borra)."
}
