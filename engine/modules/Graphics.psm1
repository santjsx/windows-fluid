# Graphics.psm1 — DWM, HAGS, MPO troubleshooting, and vendor-aware GPU recommendations.
Set-StrictMode -Version Latest

function Get-NvidiaTelemetry {
    $cmd = Get-Command 'nvidia-smi.exe' -ErrorAction SilentlyContinue
    if (-not $cmd) { return $null }
    try {
        $csv = & $cmd.Source --query-gpu=name,driver_version,pstate,temperature.gpu,utilization.gpu,memory.used,memory.total,power.draw --format=csv,noheader 2>$null
        if (-not $csv) { return $null }
        $p = @($csv -split ',\s*')
        if ($p.Count -lt 8) { return $null }
        return [ordered]@{
            name = $p[0].Trim(); driver = $p[1].Trim(); pstate = $p[2].Trim()
            tempC = $p[3].Trim(); util = $p[4].Trim(); memUsed = $p[5].Trim()
            memTotal = $p[6].Trim(); powerDraw = $p[7].Trim()
        }
    } catch { return $null }
}

function Get-GraphicsPipelineDiagnostics {
    param([Parameter(Mandatory)]$SystemProfile)
    $dwm = Get-Process -Name dwm -ErrorAction SilentlyContinue | Select-Object -First 1
    $hags = Get-RegistryEntrySnapshot -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' -Name 'HwSchMode'
    $mpo = Get-RegistryEntrySnapshot -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' -Name 'OverlayTestMode'
    $tdr = Get-RegistryEntrySnapshot -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' -Name 'TdrLevel'
    $gpuPrefs = Get-ItemProperty -LiteralPath 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences' -ErrorAction SilentlyContinue

    $recs = New-Object System.Collections.Generic.List[string]
    $vendors = @($SystemProfile.Graphics.Adapters | ForEach-Object { $_.vendor } | Select-Object -Unique)

    if ($vendors -contains 'Intel') {
        $intel = $SystemProfile.Graphics.Adapters | Where-Object { $_.vendor -eq 'Intel' } | Select-Object -First 1
        if ($intel -and $intel.driverDate -and (((Get-Date) - [datetime]$intel.driverDate).TotalDays -gt 365)) {
            $recs.Add("Intel Graphics driver ($($intel.driver)) is over 1 year old; consider OEM/Intel DSA update if frame pacing stutters.")
        } else {
            $recs.Add('Intel iGPU: keep desktop compositor and browsers on integrated GPU for smooth 144Hz/60Hz pacing and battery savings.')
        }
    }
    if ($vendors -contains 'AMD') {
        $recs.Add('AMD Radeon: preserve Vari-Bright/FreeSync defaults unless brightness flicker occurs on OLED/IPS panels.')
    }
    if ($vendors -contains 'NVIDIA') {
        $recs.Add('NVIDIA GPU: prefer per-app GPU assignment via Windows Graphics Settings; close unused NVIDIA Overlay when not recording.')
    }
    if ($vendors -contains 'Qualcomm') {
        $recs.Add('Qualcomm Adreno (ARM64): rely on Windows Update / OEM WDDM drivers; keep hardware acceleration enabled for native Edge/ARM64 apps.')
    }

    $refreshRates = @($SystemProfile.Graphics.Adapters | Where-Object { $_.refreshHz } | ForEach-Object { [int]$_.refreshHz } | Select-Object -Unique)
    if ($refreshRates.Count -gt 1) {
        $recs.Add("Mixed display refresh rates detected ($($refreshRates -join ' Hz, ') Hz): keep MPO enabled so DWM can compose independent flip planes cleanly.")
    }

    return [pscustomobject]@{
        DwmWorkingMiB   = if ($dwm) { [math]::Round($dwm.WorkingSet64 / 1MB, 2) } else { $null }
        HagsHwSchMode   = $hags.value
        MpoOverride     = $mpo.value
        TdrLevel        = $tdr.value
        AppGpuPrefCount = if ($gpuPrefs) { (@($gpuPrefs.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' })).Count } else { 0 }
        NvidiaLive      = (Get-NvidiaTelemetry)
        Recommendations = @($recs)
    }
}

function Set-MpoFlickerTroubleshooting {
    param(
        [Parameter(Mandatory)][ValidateSet('DisableMPO', 'RestoreMPO')][string]$Mode,
        [string]$LogFile
    )
    $path = 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm'
    if ($Mode -eq 'DisableMPO') {
        Set-RegistryEntrySafe -Path $path -Name 'OverlayTestMode' -Type 'DWord' -Value 5
        Write-UniversalLog 'Set OverlayTestMode=5 to disable DWM MPO for flicker troubleshooting (restart required).' 'WARN' $LogFile
    } else {
        if (Test-Path -LiteralPath $path) {
            Remove-ItemProperty -LiteralPath $path -Name 'OverlayTestMode' -ErrorAction SilentlyContinue
        }
        Write-UniversalLog 'Removed OverlayTestMode override to restore default DWM MPO (restart required).' 'OK' $LogFile
    }
}

Export-ModuleMember -Function Get-NvidiaTelemetry, Get-GraphicsPipelineDiagnostics, Set-MpoFlickerTroubleshooting
