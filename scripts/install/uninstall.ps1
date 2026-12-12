<#
.SYNOPSIS
Desinstala IAConector de tu usuario de Windows.

.DESCRIPTION
Borra la tarea programada "IAConector-app" si existe, detiene el bot que corre desde -InstallPath (por defecto
%LOCALAPPDATA%\Programs\IAConector), quita esa carpeta del PATH de tu usuario y la borra. Tu configuración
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

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if($task -and $PSCmdlet.ShouldProcess("Tarea programada $TaskName", 'Borrar')) {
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
