# Memory.psm1 — Evidence-based memory, pagefile, and compression diagnostics.
Set-StrictMode -Version Latest

function Get-MemoryDiagnostics {
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $pf = @(Get-CimInstance -ClassName Win32_PageFileUsage -ErrorAction SilentlyContinue | Select-Object Name, AllocatedBaseSize, CurrentUsage, PeakUsage)
    $mm = $null
    try { $mm = Get-MMAgent -ErrorAction Stop } catch { $mm = 'RequiresElevation' }

    $totalGiB = [math]::Round(($os.TotalVisibleMemorySize * 1KB) / 1GB, 2)
    $freeGiB = [math]::Round(($os.FreePhysicalMemory * 1KB) / 1GB, 2)
    $commitLimitGiB = [math]::Round(($os.SizeStoredInPagingFiles * 1KB + $os.TotalVisibleMemorySize * 1KB) / 1GB, 2)
    $usedPct = if ($totalGiB -gt 0) { [math]::Round((($totalGiB - $freeGiB) / $totalGiB) * 100, 1) } else { 0 }

    $recs = New-Object System.Collections.Generic.List[string]
    if ($pf.Count -eq 0) {
        $recs.Add('Pagefile appears disabled or missing; keeping a system-managed pagefile is strongly recommended for stability.')
    }
    if ($usedPct -gt 85) {
        $recs.Add("High RAM utilization ($usedPct% used); consider reducing background browser auto-launch processes rather than clearing standby RAM.")
    }

    return [pscustomobject]@{
        TotalGiB         = $totalGiB
        FreeGiB          = $freeGiB
        UsedPercent      = $usedPct
        CommitApproxGiB  = $commitLimitGiB
        PageFiles        = $pf
        MMAgent          = $mm
        Recommendations  = @($recs)
    }
}

Export-ModuleMember -Function Get-MemoryDiagnostics
