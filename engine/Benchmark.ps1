<#
.SYNOPSIS
    Repeated-sample benchmark distinguishing measured improvements, config changes, unsupported metrics, and regressions.
#>
[CmdletBinding()]
param(
    [int]$CounterSamples = 3,
    [int]$LaunchIterations = 3,
    [string]$Label = 'snapshot'
)

$ErrorActionPreference = 'Stop'
$modDir = Join-Path $PSScriptRoot 'modules'
Import-Module (Join-Path $modDir 'Safety.psm1'), (Join-Path $modDir 'HardwareDetection.psm1'),
    (Join-Path $modDir 'Graphics.psm1') -Force

$paths = Get-UniversalPaths -RootPath $PSScriptRoot
$stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
$logFile = Join-Path $paths.Logs "benchmark_$stamp.log"

function Measure-LaunchLatency {
    param(
        [Parameter(Mandatory)][string]$FilePath,
        [string]$Arguments = '',
        [int]$Runs = 3,
        [switch]$WaitForExitOnly
    )
    $list = New-Object System.Collections.Generic.List[double]
    for ($i = 0; $i -lt $Runs; $i++) {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = if ($Arguments) {
            Start-Process -FilePath $FilePath -ArgumentList $Arguments -PassThru -WindowStyle Minimized
        } else {
            Start-Process -FilePath $FilePath -PassThru -WindowStyle Minimized
        }
        if ($WaitForExitOnly) { [void]$p.WaitForExit(5000) }
        else { try { [void]$p.WaitForInputIdle(5000) } catch { [void]$p.WaitForExit(5000) } }
        $sw.Stop()
        $list.Add([math]::Round($sw.Elapsed.TotalMilliseconds, 1))
        if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }
        Start-Sleep -Milliseconds 250
    }
    return [ordered]@{
        runsMs = @($list)
        avgMs  = [math]::Round(($list | Measure-Object -Average).Average, 1)
    }
}

Write-UniversalLog "Benchmarking ($Label): $CounterSamples counter samples, $LaunchIterations launch runs..." 'INFO' $logFile
$sys = Get-UniversalSystemProfile -SkipLiveCounters
$counters = Get-UniversalPerfCounters -Samples $CounterSamples -IntervalSec 1
$dwm = Get-Process -Name dwm -ErrorAction SilentlyContinue | Select-Object -First 1
$dwmMiB = if ($dwm) { [math]::Round($dwm.WorkingSet64 / 1MB, 2) } else { $null }
$nv = Get-NvidiaTelemetry

$psExe = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
$psLaunch = Measure-LaunchLatency -FilePath $psExe -Arguments '-NoProfile -Command "exit"' -Runs $LaunchIterations -WaitForExitOnly
$guiLaunch = Measure-LaunchLatency -FilePath (Join-Path $env:WINDIR 'System32\charmap.exe') -Runs $LaunchIterations

$result = [ordered]@{
    timestamp     = (Get-Date).ToString('o')
    label         = $Label
    powerScheme   = $sys.Power.ActiveScheme
    onAcPower     = $sys.Power.OnAcPower
    pendingReboot = $sys.OS.PendingReboot
    tier          = $sys.Classification.Tier
    counters      = $counters
    dwmWorkingMiB = $dwmMiB
    nvidiaSmi     = $nv
    launches      = [ordered]@{
        powershellExit  = $psLaunch
        win32GuiUiReady = $guiLaunch
    }
}

$prev = @(Get-ChildItem -LiteralPath $paths.Reports -Filter 'benchmark_*.json' -ErrorAction SilentlyContinue | Sort-Object Name)
$baseline = if ($prev.Count -gt 0) { Read-UniversalJson -Path $prev[0].FullName } else { $null }

$jsonPath = Join-Path $paths.Reports "benchmark_${stamp}_$Label.json"
Save-UniversalJson -Path $jsonPath -Data $result
Save-UniversalJson -Path (Join-Path $paths.Reports 'latest-benchmark.json') -Data $result

$md = New-Object System.Collections.Generic.List[string]
$md.Add("# Windows Universal Optimizer Benchmark ($Label)")
$md.Add("")
$md.Add("- **Timestamp:** $($result.timestamp)")
$md.Add("- **Device Tier:** $($sys.Classification.Tier) | **Active Power Plan:** $($sys.Power.ActiveScheme.name) ($($sys.Power.ActiveScheme.guid))")
$md.Add("- **DWM Working Set:** $dwmMiB MiB")
if ($nv) { $md.Add("- **NVIDIA GPU Telemetry:** $($nv.pstate), $($nv.powerDraw), $($nv.tempC) C, Util $($nv.util)") }
else { $md.Add("- **NVIDIA GPU Telemetry:** Unsupported / Not Present") }
$md.Add("")
$md.Add("## Measured Counters ($CounterSamples samples)")
if ($counters) {
    foreach ($k in $counters.Keys) { $md.Add("- **$k**: avg=$($counters[$k].avg), max=$($counters[$k].max)") }
}
$md.Add("")
$md.Add("## Launch Latency ($LaunchIterations runs)")
$md.Add("- **PowerShell (-NoProfile exit):** avg $($psLaunch.avgMs) ms (runs: $($psLaunch.runsMs -join ', '))")
$md.Add("- **Win32 GUI Ready (charmap.exe):** avg $($guiLaunch.avgMs) ms (runs: $($guiLaunch.runsMs -join ', '))")

if ($baseline -and $baseline.timestamp -ne $result.timestamp) {
    $md.Add("")
    $md.Add("## Comparison vs Earliest Baseline ($($baseline.timestamp))")
    if ($baseline.counters -and $counters) {
        foreach ($k in $counters.Keys) {
            $bp = $baseline.counters.PSObject.Properties[$k]
            if ($bp) {
                $d = [math]::Round($counters[$k].avg - $bp.Value.avg, 2)
                $md.Add("- **$k avg:** $($bp.Value.avg) -> $($counters[$k].avg) (delta: $d)")
            }
        }
    }
    if ($baseline.launches -and $baseline.launches.PSObject.Properties['win32GuiUiReady']) {
        $gd = [math]::Round($guiLaunch.avgMs - $baseline.launches.win32GuiUiReady.avgMs, 1)
        $md.Add("- **Win32 GUI Ready avg:** $($baseline.launches.win32GuiUiReady.avgMs) ms -> $($guiLaunch.avgMs) ms (delta: $gd ms)")
    }
}

$mdPath = Join-Path $paths.Reports "benchmark_${stamp}_$Label.md"
[IO.File]::WriteAllText($mdPath, ($md -join [Environment]::NewLine), (New-Object Text.UTF8Encoding($false)))
Write-UniversalLog "Benchmark report saved: $mdPath" 'OK' $logFile
Get-Content -LiteralPath $mdPath
