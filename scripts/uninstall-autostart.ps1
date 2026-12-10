<#
.SYNOPSIS
Quita la tarea programada "IAConector" y baja el supervisor y el bot que levantó.

.DESCRIPTION
Borra la tarea y termina los supervisores (scripts\supervisor.ps1) que estén corriendo, con todo su árbol de
procesos (dotnet y IAConector.Api). Con -KeepRunning solo borra la tarea: lo que esté corriendo sigue, pero ya
nadie lo vuelve a levantar si se cae.

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\uninstall-autostart.ps1
#>
[CmdletBinding()]
param(
    [string]$TaskName = 'IAConector',
    [switch]$KeepRunning
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$supervisor = Join-Path $PSScriptRoot 'supervisor.ps1'
$taskkill = Join-Path $env:SystemRoot 'System32\taskkill.exe'

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
if($task) {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "Tarea `"$TaskName`" borrada."
} else {
    Write-Host "La tarea `"$TaskName`" no estaba instalada."
}

if($KeepRunning) {
    return
}

$supervisors = @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe' OR Name='pwsh.exe'" |
    Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($supervisor, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
foreach($process in $supervisors) {
    & $taskkill /PID $process.ProcessId /T /F | Out-Null
}
if($supervisors.Count -gt 0) {
    Write-Host "Bajé $($supervisors.Count) supervisor(es) con su bot."
} else {
    Write-Host 'No había supervisor corriendo.'
}

$bots = @(Get-Process -Name 'IAConector.Api' -ErrorAction SilentlyContinue)
if($bots.Count -gt 0) {
    Write-Host "Sigue corriendo IAConector.Api (PID $(($bots | ForEach-Object { $_.Id }) -join ', ')), lanzado fuera del supervisor. Detenlo con Stop-Process -Id <PID> si quieres."
}
