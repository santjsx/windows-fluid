# HardwareDetection.psm1 — Universal Windows 11 laptop detection and adaptive tier classifier.
Set-StrictMode -Version Latest

function Get-UniversalSystemProfile {
    [CmdletBinding()]
    param([switch]$SkipLiveCounters)

    # 1. OS & Security
    $os = Get-CimInstance -ClassName Win32_OperatingSystem
    $cv = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $build = [int]$os.BuildNumber
    $arch = $env:PROCESSOR_ARCHITECTURE
    if ($arch -eq 'AMD64') { $arch = 'x64' }

    $cs = Get-CimInstance -ClassName Win32_ComputerSystem
    $cpu = Get-CimInstance -ClassName Win32_Processor | Select-Object -First 1
    $ramBytes = [double]$cs.TotalPhysicalMemory
    $ramGiB = [math]::Round($ramBytes / 1GB, 2)
    $freeRamGiB = [math]::Round(($os.FreePhysicalMemory * 1KB) / 1GB, 2)

    $dsreg = (& dsregcmd /status) 2>$null | Out-String
    $isEntraOrDomain = ($cs.PartOfDomain -or ($dsreg -match '(?m)^\s*(AzureAdJoined|EnterpriseJoined|DomainJoined)\s*:\s*YES\b'))
    $mdmEnrolled = @(Get-ChildItem -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Enrollments' -ErrorAction SilentlyContinue | ForEach-Object {
        Get-ItemProperty -LiteralPath $_.PSPath -ErrorAction SilentlyContinue
    } | Where-Object { $_.PSObject.Properties['UPN'] -and $_.UPN -and $_.EnrollmentState -eq 1 }).Count -gt 0
    $isManaged = [bool]($isEntraOrDomain -or $mdmEnrolled)

    $pendingReboot = [ordered]@{
        cbsRebootPending  = Test-Path -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending'
        wuRebootRequired  = Test-Path -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired'
        pendingFileRename = $null -ne (Get-ItemProperty -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations -ErrorAction SilentlyContinue)
    }

    $defender = try { Get-MpComputerStatus -ErrorAction Stop } catch { $null }
    $tpm = try { Get-CimInstance -Namespace 'root\cimv2\security\microsofttpm' -ClassName Win32_Tpm -ErrorAction Stop } catch { $null }

    $osInfo = [ordered]@{
        Caption           = $os.Caption
        Version           = $os.Version
        DisplayVersion    = $cv.DisplayVersion
        BuildNumber       = $build
        UBR               = $cv.UBR
        Architecture      = $arch
        IsWindows11       = ($build -ge 22000)
        IsElevated        = (Test-IsElevated)
        IsOrgManaged      = $isManaged
        LastBootUpTime    = $os.LastBootUpTime
        PendingReboot     = $pendingReboot
        DefenderActive    = if ($defender) { [bool]$defender.RealTimeProtectionEnabled } else { $null }
        TpmPresent        = if ($tpm) { [bool]$tpm.IsEnabled_InitialValue } else { $null }
    }

    # 2. CPU Vendor & Hybrid Topology
    $cpuName = [string]$cpu.Name
    $cpuVendor = if ($cpuName -match 'Intel') { 'Intel' }
                 elseif ($cpuName -match 'AMD|Ryzen|Athlon') { 'AMD' }
                 elseif ($cpuName -match 'Snapdragon|Qualcomm' -or $arch -eq 'ARM64') { 'Qualcomm' }
                 else { 'Other' }
    $isHybridCpu = ($cpu.NumberOfLogicalProcessors -ne ($cpu.NumberOfCores * 2)) -and ($cpuVendor -eq 'Intel') -and ($cpu.NumberOfCores -ge 6)

    # 3. GPUs & Displays
    $gpus = @(Get-CimInstance -ClassName Win32_VideoController | ForEach-Object {
        $n = [string]$_.Name
        $vendor = if ($n -match 'NVIDIA') { 'NVIDIA' }
                  elseif ($n -match 'Intel') { 'Intel' }
                  elseif ($n -match 'AMD|Radeon') { 'AMD' }
                  elseif ($n -match 'Qualcomm|Adreno') { 'Qualcomm' }
                  else { 'Other' }
        $isDiscrete = ($vendor -eq 'NVIDIA') -or ($n -match 'Arc\s*A|Radeon RX')
        [pscustomobject][ordered]@{
            name        = $n
            vendor      = $vendor
            isDiscrete  = $isDiscrete
            driver      = $_.DriverVersion
            driverDate  = $_.DriverDate
            width       = $_.CurrentHorizontalResolution
            height      = $_.CurrentVerticalResolution
            refreshHz   = $_.CurrentRefreshRate
        }
    })
    $hasDiscreteGpu = (@($gpus | Where-Object { $_.isDiscrete }).Count -gt 0)
    $hasIntegratedGpu = (@($gpus | Where-Object { -not $_.isDiscrete }).Count -gt 0)
    $isHybridGpu = ($hasDiscreteGpu -and $hasIntegratedGpu)
    $activeDisplays = @($gpus | Where-Object { $_.refreshHz })
    $maxRefreshHz = if ($activeDisplays.Count -gt 0) { [int]($activeDisplays | ForEach-Object { [int]$_.refreshHz } | Measure-Object -Maximum).Maximum } else { 60 }

    # 4. Storage
    $disks = @(try {
        Get-PhysicalDisk -ErrorAction Stop | ForEach-Object {
            $type = if ($_.BusType -eq 'NVMe') { 'NVMe' }
                    elseif ($_.MediaType -eq 'SSD') { 'SATA_SSD' }
                    elseif ($_.MediaType -eq 'HDD') { 'HDD' }
                    elseif ($_.BusType -eq 'MMC' -or $_.BusType -eq 'SD') { 'eMMC' }
                    else { [string]$_.MediaType }
            [pscustomobject][ordered]@{
                name      = $_.FriendlyName
                type      = $type
                busType   = [string]$_.BusType
                health    = [string]$_.HealthStatus
                sizeGiB   = [math]::Round($_.Size / 1GB, 1)
            }
        }
    } catch { @() })
    $hasHdd = (@($disks | Where-Object { $_.type -eq 'HDD' }).Count -gt 0)
    $hasNvme = (@($disks | Where-Object { $_.type -eq 'NVMe' }).Count -gt 0)
    $osDrive = Get-CimInstance -ClassName Win32_LogicalDisk -Filter "DeviceID='$env:SystemDrive'" -ErrorAction SilentlyContinue

    # 5. Power & Battery (+ non-elevated battery health & display modes)
    $bat = Get-CimInstance -ClassName Win32_Battery -ErrorAction SilentlyContinue | Select-Object -First 1
    $onAcPower = if ($bat) { ($bat.BatteryStatus -eq 2) } else { $true }
    $powerScheme = Get-ActivePowerSchemeFromCfg
    $sleepText = (& powercfg /a) 2>$null | Out-String
    $supportsModernStandby = ($sleepText -match 'Standby \(S0 Low Power Idle\)')

    $batHealth = $null
    if ($bat) {
        $brXml = Join-Path $env:TEMP ("wuo_bat_" + [guid]::NewGuid().ToString('N') + '.xml')
        try {
            & powercfg /batteryreport /xml /output "$brXml" 2>$null | Out-Null
            if (Test-Path -LiteralPath $brXml) {
                [xml]$bx = Get-Content -LiteralPath $brXml -ErrorAction SilentlyContinue
                $bNode = $bx.BatteryReport.Batteries.Battery | Select-Object -First 1
                if ($bNode) {
                    $des = [double]$bNode.DesignCapacity
                    $full = [double]$bNode.FullChargeCapacity
                    $pct = if ($des -gt 0) { [math]::Round(($full / $des) * 100, 1) } else { $null }
                    $batHealth = [pscustomobject][ordered]@{
                        id                 = [string]$bNode.Id
                        manufacturer       = [string]$bNode.Manufacturer
                        chemistry          = [string]$bNode.Chemistry
                        designCapacityMWh  = [int]$des
                        fullChargeMWh      = [int]$full
                        healthPercent      = $pct
                        cycleCount         = [int]$bNode.CycleCount
                    }
                }
            }
        } catch { } finally {
            Remove-Item -LiteralPath $brXml -Force -ErrorAction SilentlyContinue
        }
    }

    $supportedRates = Get-SupportedDisplayRefreshRates

    # 6. Software & Customization Signals
    $startupCmds = @(Get-CimInstance -ClassName Win32_StartupCommand -ErrorAction SilentlyContinue | Select-Object Name, Command, Location)
    $nonMsTasks = @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.State -ne 'Disabled' -and $_.TaskPath -notlike '\Microsoft\*' } | Select-Object TaskPath, TaskName, @{N='State';E={$_.State.ToString()}})
    $oemProcs = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'Lenovo|Vantage|Dell|HP|ArmouryCrate|MyASUS|MSI|Center|Predator|Nitro|Surface|Razer|Synapse|ControlCenter' } | Select-Object -ExpandProperty Name -Unique)
    $customUi = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'Rainmeter|TranslucentTB|MonoHost|Aether|GothamLauncher|Wallpaper|StartAllBack|ExplorerPatcher' } | Select-Object -ExpandProperty Name -Unique)

    # 7. Multi-factor Adaptive Tier Classification
    $tier = Resolve-AdaptiveDeviceTier -Architecture $arch -RamGiB $ramGiB -Cores $cpu.NumberOfCores -HasDiscreteGpu $hasDiscreteGpu -HasHdd $hasHdd -HasNvme $hasNvme -MaxRefreshHz $maxRefreshHz -HasBattery ([bool]$bat) -Model ([string]$cs.Model)

    # 8. Optional Live Counters
    $counters = if ($SkipLiveCounters) { $null } else { Get-UniversalPerfCounters -Samples 3 -IntervalSec 1 }

    return [pscustomobject]@{
        DetectedAt     = (Get-Date).ToString('o')
        OS             = [pscustomobject]$osInfo
        Device         = [pscustomobject]@{
            Manufacturer = $cs.Manufacturer
            Model        = $cs.Model
        }
        CPU            = [pscustomobject]@{
            Name         = $cpuName
            Vendor       = $cpuVendor
            Cores        = $cpu.NumberOfCores
            Logical      = $cpu.NumberOfLogicalProcessors
            MaxClockMHz  = $cpu.MaxClockSpeed
            IsHybrid     = $isHybridCpu
        }
        Memory         = [pscustomobject]@{
            TotalGiB     = $ramGiB
            FreeGiB      = $freeRamGiB
        }
        Graphics       = [pscustomobject]@{
            Adapters               = $gpus
            HasDiscreteGpu         = $hasDiscreteGpu
            HasIntegrated          = $hasIntegratedGpu
            IsHybrid               = $isHybridGpu
            MaxRefreshHz           = $maxRefreshHz
            SupportedRefreshRates  = $supportedRates
            HagsValue              = (Get-RegistryEntrySnapshot -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' -Name 'HwSchMode').value
            MpoOverride            = (Get-RegistryEntrySnapshot -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' -Name 'OverlayTestMode').value
        }
        Storage        = [pscustomobject]@{
            PhysicalDisks   = $disks
            HasHdd          = $hasHdd
            HasNvme         = $hasNvme
            OsDriveFreeGiB  = if ($osDrive) { [math]::Round($osDrive.FreeSpace / 1GB, 1) } else { $null }
            TrimQuery       = ((& fsutil behavior query DisableDeleteNotify) 2>$null | Out-String).Trim()
        }
        Power          = [pscustomobject]@{
            HasBattery            = [bool]$bat
            BatteryChargePct      = if ($bat) { $bat.EstimatedChargeRemaining } else { $null }
            BatteryHealth         = $batHealth
            OnAcPower             = $onAcPower
            ActiveScheme          = $powerScheme
            SupportsModernStandby = $supportsModernStandby
        }
        Software       = [pscustomobject]@{
            StartupCount   = $startupCmds.Count
            StartupItems   = $startupCmds
            NonMsTaskCount = $nonMsTasks.Count
            NonMsTasks     = $nonMsTasks
            OemUtilities   = $oemProcs
            CustomUiTools  = $customUi
        }
        Classification = $tier
        Counters       = $counters
    }
}

function Resolve-AdaptiveDeviceTier {
    param(
        [string]$Architecture,
        [double]$RamGiB,
        [int]$Cores,
        [bool]$HasDiscreteGpu,
        [bool]$HasHdd,
        [bool]$HasNvme,
        [int]$MaxRefreshHz,
        [bool]$HasBattery,
        [string]$Model
    )
    if ($Architecture -eq 'ARM64') {
        return [pscustomobject]@{ Tier = 'arm64'; RecommendedProfile = 'balanced'; Rationale = 'ARM64 laptop detected: prioritize native ARM64 paths and Modern Standby efficiency.' }
    }
    if ($RamGiB -lt 8.5 -or $HasHdd -or $Cores -le 4) {
        return [pscustomobject]@{ Tier = 'low-spec'; RecommendedProfile = 'low-spec'; Rationale = "Constrained memory/storage/CPU ($RamGiB GiB RAM, $Cores cores, HDD=$HasHdd): prioritize low contention and responsive UI." }
    }
    if ($HasDiscreteGpu -and ($MaxRefreshHz -ge 120 -or $Model -match 'Gaming|ROG|TUF|Legion|Omen|Victus|Alienware|Predator|Nitro|Thin|Katana|Raider|Blade')) {
        return [pscustomobject]@{ Tier = 'gaming'; RecommendedProfile = 'balanced'; Rationale = "Hybrid discrete-GPU performance laptop ($RamGiB GiB RAM, ${MaxRefreshHz}Hz): use Smart Balanced for daily fluidity/thermals or Gaming on AC." }
    }
    if ($HasBattery -and -not $HasDiscreteGpu -and $HasNvme) {
        return [pscustomobject]@{ Tier = 'ultrabook'; RecommendedProfile = 'battery'; Rationale = "iGPU-only NVMe ultrabook ($RamGiB GiB RAM): prioritize thermal quietness, wake speed, and battery endurance (or Smart Balanced)." }
    }
    return [pscustomobject]@{ Tier = 'mid-range'; RecommendedProfile = 'balanced'; Rationale = "Balanced multi-core laptop ($RamGiB GiB RAM, $Cores cores): Smart Balanced optimizes fluidity and efficiency." }
}

function Get-ActivePowerSchemeFromCfg {
    $raw = (& powercfg /getactivescheme) 2>$null | Out-String
    $m = [regex]::Match($raw, '([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\((.+?)\)')
    if ($m.Success) {
        return [pscustomobject]@{ guid = $m.Groups[1].Value.ToLowerInvariant(); name = $m.Groups[2].Value.Trim() }
    }
    return [pscustomobject]@{ guid = $null; name = 'Unknown' }
}

function Get-UniversalPerfCounters {
    param([int]$Samples = 3, [int]$IntervalSec = 1)
    $paths = @(
        '\Processor(_Total)\% Processor Time',
        '\Memory\Available MBytes',
        '\Memory\Pages/sec',
        '\PhysicalDisk(_Total)\Avg. Disk Queue Length',
        '\Processor Information(_Total)\% DPC Time',
        '\Processor Information(_Total)\% Interrupt Time'
    )
    $data = Get-Counter -Counter $paths -SampleInterval $IntervalSec -MaxSamples $Samples -ErrorAction SilentlyContinue
    if (-not $data) { return $null }
    $buckets = @{}
    foreach ($sample in $data) {
        foreach ($cs in $sample.CounterSamples) {
            $leaf = ($cs.Path -split '\\')[-1]
            if (-not $buckets.ContainsKey($leaf)) {
                $buckets[$leaf] = New-Object System.Collections.Generic.List[double]
            }
            $buckets[$leaf].Add([double]$cs.CookedValue)
        }
    }
    $out = [ordered]@{}
    foreach ($k in $buckets.Keys) {
        $vals = $buckets[$k]
        $out[$k] = [ordered]@{
            avg = [math]::Round(($vals | Measure-Object -Average).Average, 2)
            max = [math]::Round(($vals | Measure-Object -Maximum).Maximum, 2)
        }
    }
    return $out
}

function Get-SupportedDisplayRefreshRates {
    try {
        Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
        if (-not ('UniversalDispProbe' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class UniversalDispProbe {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
}
'@
        }
        $scr = [System.Windows.Forms.Screen]::PrimaryScreen.DeviceName
        $dm = New-Object UniversalDispProbe+DEVMODE
        $dm.dmSize = [int16][Runtime.InteropServices.Marshal]::SizeOf($dm)
        $freqs = New-Object System.Collections.Generic.HashSet[int]
        $i = 0
        while ([UniversalDispProbe]::EnumDisplaySettings($scr, $i, [ref]$dm)) {
            if ($dm.dmDisplayFrequency -gt 0) { [void]$freqs.Add($dm.dmDisplayFrequency) }
            $i++
        }
        return @($freqs | Sort-Object)
    } catch {
        return @()
    }
}

Export-ModuleMember -Function Get-UniversalSystemProfile, Resolve-AdaptiveDeviceTier,
    Get-ActivePowerSchemeFromCfg, Get-UniversalPerfCounters, Get-SupportedDisplayRefreshRates
