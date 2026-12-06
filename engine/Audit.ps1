<#
.SYNOPSIS
    Universal read-only hardware, OS, and software performance audit.
#>
[CmdletBinding()]
param([switch]$Quiet)

$ErrorActionPreference = 'Stop'
$modDir = Join-Path $PSScriptRoot 'modules'
Import-Module (Join-Path $modDir 'Safety.psm1'), (Join-Path $modDir 'HardwareDetection.psm1'),
    (Join-Path $modDir 'Graphics.psm1'), (Join-Path $modDir 'Memory.psm1'),
    (Join-Path $modDir 'Storage.psm1'), (Join-Path $modDir 'Services.psm1'),
    (Join-Path $modDir 'WindowsShell.psm1'), (Join-Path $modDir 'Network.psm1') -Force

$paths = Get-UniversalPaths -RootPath $PSScriptRoot
$stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
$logFile = Join-Path $paths.Logs "audit_$stamp.log"

Write-UniversalLog 'Running universal read-only system audit...' 'INFO' $logFile
$sys = Get-UniversalSystemProfile
$gfx = Get-GraphicsPipelineDiagnostics -SystemProfile $sys
$mem = Get-MemoryDiagnostics
$sto = Get-StorageDiagnostics -SystemProfile $sys
$bg  = Get-BackgroundAuditClassification -SystemProfile $sys
$shl = Get-ShellDiagnostics
$net = Get-NetworkDiagnostics

$report = [ordered]@{
    generatedAt   = (Get-Date).ToString('o')
    system        = $sys
    graphics      = $gfx
    memory        = $mem
    storage       = $sto
    background    = $bg
    shell         = $shl
    network       = $net
}

$jsonPath = Join-Path $paths.Reports "audit_$stamp.json"
$latestPath = Join-Path $paths.Reports 'latest-audit.json'
Save-UniversalJson -Path $jsonPath -Data $report
Save-UniversalJson -Path $latestPath -Data $report

$md = New-Object System.Collections.Generic.List[string]
$md.Add("# Windows Universal Optimizer - System Audit")
$md.Add("")
$md.Add("- **Generated:** $($report.generatedAt)")
$md.Add("- **Device:** $($sys.Device.Manufacturer) $($sys.Device.Model) | **Tier:** $($sys.Classification.Tier) (Recommended: $($sys.Classification.RecommendedProfile))")
$md.Add("- **OS:** $($sys.OS.Caption) $($sys.OS.DisplayVersion) (Build $($sys.OS.BuildNumber).$($sys.OS.UBR), Arch=$($sys.OS.Architecture), Managed=$($sys.OS.IsOrgManaged))")
$md.Add("- **CPU:** $($sys.CPU.Name) ($($sys.CPU.Cores)C/$($sys.CPU.Logical)T, Vendor=$($sys.CPU.Vendor), Hybrid=$($sys.CPU.IsHybrid))")
$md.Add("- **RAM:** $($sys.Memory.TotalGiB) GiB total, $($sys.Memory.FreeGiB) GiB free ($($mem.UsedPercent)% used)")
$md.Add("- **Power:** $($sys.Power.ActiveScheme.name) ($($sys.Power.ActiveScheme.guid)) | Battery=$($sys.Power.HasBattery) ($($sys.Power.BatteryChargePct)%), AC=$($sys.Power.OnAcPower), S0=$($sys.Power.SupportsModernStandby)")
$md.Add("- **DWM Working Set:** $($gfx.DwmWorkingMiB) MiB | HAGS=$($gfx.HagsHwSchMode) | MPO=$(if($null -eq $gfx.MpoOverride){'Default'}else{$gfx.MpoOverride})")
$md.Add("- **Network DNS Latency:** $($net.DnsResolutionMs) ms")
$md.Add("")
$md.Add("## Classification Rationale")
$md.Add("$($sys.Classification.Rationale)")
$md.Add("")
$md.Add("## Domain Recommendations")
foreach ($r in @($gfx.Recommendations + $mem.Recommendations + $sto.Recommendations)) {
    $md.Add("- $r")
}
$mdPath = Join-Path $paths.Reports "audit_$stamp.md"
[IO.File]::WriteAllText($mdPath, ($md -join [Environment]::NewLine), (New-Object Text.UTF8Encoding($false)))

Write-UniversalLog "Audit report saved: $mdPath" 'OK' $logFile
if (-not $Quiet) {
    Get-Content -LiteralPath $mdPath
}
