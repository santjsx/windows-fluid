<#
.SYNOPSIS
    Deep read-only diagnostics for graphics/DWM, storage, DPC/interrupts, Event Viewer, and network.
#>
[CmdletBinding()]
param([switch]$Quiet)

$ErrorActionPreference = 'Stop'
$modDir = Join-Path $PSScriptRoot 'modules'
Import-Module (Join-Path $modDir 'Safety.psm1'), (Join-Path $modDir 'HardwareDetection.psm1'),
    (Join-Path $modDir 'Graphics.psm1'), (Join-Path $modDir 'Storage.psm1'),
    (Join-Path $modDir 'Network.psm1') -Force

$paths = Get-UniversalPaths -RootPath $PSScriptRoot
$stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
$logFile = Join-Path $paths.Logs "diagnostics_$stamp.log"

Write-UniversalLog 'Collecting deep system diagnostics...' 'INFO' $logFile
$sys = Get-UniversalSystemProfile
$gfx = Get-GraphicsPipelineDiagnostics -SystemProfile $sys
$sto = Get-StorageDiagnostics -SystemProfile $sys
$net = Get-NetworkDiagnostics

$since = (Get-Date).AddHours(-24)
$events = @(Get-WinEvent -FilterHashtable @{ LogName = 'System', 'Application'; Level = 1, 2; StartTime = $since } -MaxEvents 15 -ErrorAction SilentlyContinue |
    ForEach-Object {
        [pscustomobject][ordered]@{
            time = $_.TimeCreated.ToString('yyyy-MM-dd HH:mm:ss')
            log  = $_.LogName; provider = $_.ProviderName; id = $_.Id
            msg  = ($_.Message -split "`r?`n")[0]
        }
    })

$diag = [ordered]@{
    timestamp = (Get-Date).ToString('o')
    counters  = $sys.Counters
    graphics  = $gfx
    storage   = $sto
    network   = $net
    events24h = $events
}

$outJson = Join-Path $paths.Reports "diagnostics_$stamp.json"
Save-UniversalJson -Path $outJson -Data $diag
Save-UniversalJson -Path (Join-Path $paths.Reports 'latest-diagnostics.json') -Data $diag
Write-UniversalLog "Diagnostics saved: $outJson" 'OK' $logFile

if (-not $Quiet) {
    Write-Host "`n--- Graphics & DWM ---" -ForegroundColor Cyan
    $gfx | Format-List DwmWorkingMiB, HagsHwSchMode, MpoOverride, TdrLevel, AppGpuPrefCount, Recommendations
    Write-Host "--- Storage ---" -ForegroundColor Cyan
    $sto | Format-List TrimHealthy, SysMainStatus, WSearchStatus, UserTempMiB, Recommendations
    Write-Host "--- Network ---" -ForegroundColor Cyan
    $net | Format-List DnsResolutionMs, ActiveAdapters, VpnAdapters
    Write-Host "--- Recent System/App Errors (24h, max 15) ---" -ForegroundColor Cyan
    $events | Format-Table -AutoSize
}
