<#
.SYNOPSIS
    Adaptive, transactional Windows 11 laptop optimizer.
.DESCRIPTION
    Detects hardware and OS compatibility, evaluates each optimization rule, creates a
    System Restore Point and verified pre-change manifest, applies approved changes with
    automatic rollback on mid-transaction failures, and verifies every applied setting.
#>
[CmdletBinding()]
param(
    [ValidateSet('auto', 'balanced', 'responsiveness', 'battery', 'low-spec', 'gaming')]
    [string]$Profile = 'auto',

    [switch]$DryRun,
    [switch]$IncludeConditional,
    [switch]$StartupOptimization,

    [ValidateSet('None', 'DisableMPO', 'RestoreMPO')]
    [string]$FlickerMode = 'None',

    [string[]]$SelectedIds,

    [switch]$NonInteractive,
    [switch]$AutoEnableRestorePoint
)

$ErrorActionPreference = 'Stop'
function Write-FluidProgress {
    param([string]$Step, [string]$Status, [string]$Detail = '')
    if ($DryRun) { return }
    $payload = ([ordered]@{ step = $Step; status = $Status; detail = $Detail } | ConvertTo-Json -Compress)
    Write-Output ("@@PROGRESS|" + $payload)
}
$modDir = Join-Path $PSScriptRoot 'modules'
Import-Module (Join-Path $modDir 'Safety.psm1'), (Join-Path $modDir 'Backup.psm1'),
    (Join-Path $modDir 'HardwareDetection.psm1'), (Join-Path $modDir 'Compatibility.psm1'),
    (Join-Path $modDir 'Power.psm1'), (Join-Path $modDir 'Graphics.psm1'),
    (Join-Path $modDir 'Services.psm1'), (Join-Path $modDir 'WindowsShell.psm1'),
    (Join-Path $modDir 'Verification.psm1') -Force

$paths = Get-UniversalPaths -RootPath $PSScriptRoot
$stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
$logFile = Join-Path $paths.Logs "optimize_$stamp.log"

Write-FluidProgress -Step 'Checking system compatibility' -Status 'Running' -Detail "Profile: $Profile"
$sys = Get-UniversalSystemProfile -SkipLiveCounters
$compat = Test-Windows11Compatibility -OsInfo $sys.OS
if (-not $compat.Compatible) {
    throw $compat.Reason
}

if ($Profile -eq 'auto') {
    $Profile = Select-SmartProfileId -SystemProfile $sys
    Write-UniversalLog "Adaptive engine selected profile '$Profile' for tier '$($sys.Classification.Tier)' ($($sys.Classification.Rationale))" 'INFO' $logFile
}

$cfg = Read-UniversalJson -Path (Join-Path $paths.Profiles "$Profile.json")
Write-UniversalLog "Device: $($sys.Device.Manufacturer) $($sys.Device.Model) | CPU: $($sys.CPU.Name) | RAM: $($sys.Memory.TotalGiB) GiB" 'INFO' $logFile
if ($sys.OS.IsOrgManaged) {
    Write-UniversalLog 'Organization-managed / policy-enforced device detected. Policy keys will be skipped.' 'WARN' $logFile
}

# Build compatibility-filtered plan & pre-change backup entries
$plannedEntries = New-Object System.Collections.Generic.List[object]
$skippedReasons = New-Object System.Collections.Generic.List[string]

# Power scheme + settings
$powerCompat = Test-ProfileRuleCompatibility -SystemProfile $sys -Rule $cfg.power -RuleKind 'Power'
if ($powerCompat.Applicable) {
    $plannedEntries.Add([ordered]@{
        id = 'power.activeScheme'; kind = 'ActivePowerScheme'; category = 'Power'
        original = [ordered]@{ guid = $sys.Power.ActiveScheme.guid; name = $sys.Power.ActiveScheme.name }
        target   = [ordered]@{ guid = $cfg.power.schemeGuid; name = $cfg.power.schemeName }
    })
    foreach ($ps in @($cfg.power.settings)) {
        $cur = Get-PowerSettingValue -SchemeGuid $cfg.power.schemeGuid -Subgroup $ps.subgroup -Setting $ps.setting
        if ($cur.supported) {
            $plannedEntries.Add([ordered]@{
                id = "power.$($ps.subgroup).$($ps.setting)"; kind = 'PowerSetting'; category = 'Power'
                original = $cur
                target   = [ordered]@{ schemeGuid = $cfg.power.schemeGuid; subgroup = $ps.subgroup; setting = $ps.setting; ac = $ps.ac; dc = $ps.dc }
            })
        } else {
            $skippedReasons.Add("Power $($ps.subgroup)/$($ps.setting): unsupported on current firmware.")
        }
    }
} else {
    $skippedReasons.Add("Power scheme: $($powerCompat.Reason)")
}

# Registry entries
foreach ($r in @($cfg.registry)) {
    $rc = Test-ProfileRuleCompatibility -SystemProfile $sys -Rule $r -RuleKind 'Registry'
    if (-not $rc.Applicable) {
        $skippedReasons.Add("$($r.id): $($rc.Reason)")
        continue
    }
    $snap = Get-RegistryEntrySnapshot -Path $r.path -Name $r.name
    $plannedEntries.Add([ordered]@{
        id = $r.id; kind = 'Registry'; category = $r.category
        original = $snap
        target   = $r
    })
}

# MPO Troubleshooting (only when explicitly requested)
if ($FlickerMode -ne 'None') {
    $mpoSnap = Get-RegistryEntrySnapshot -Path 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm' -Name 'OverlayTestMode'
    $plannedEntries.Add([ordered]@{
        id = 'gfx.mpoOverride'; kind = 'Registry'; category = 'Graphics'
        original = $mpoSnap
        target   = [ordered]@{ path = 'HKLM:\SOFTWARE\Microsoft\Windows\Dwm'; name = 'OverlayTestMode'; type = 'DWord'; value = $(if ($FlickerMode -eq 'DisableMPO') { 5 } else { '<delete>' }); flickerMode = $FlickerMode }
    })
}

# Services
foreach ($s in @($cfg.services)) {
    $sc = Test-ProfileRuleCompatibility -SystemProfile $sys -Rule $s -RuleKind 'Service'
    if (-not $sc.Applicable) {
        $skippedReasons.Add("Service $($s.name): $($sc.Reason)")
        continue
    }
    $cim = Get-CimInstance -ClassName Win32_Service -Filter "Name='$($s.name)'" -ErrorAction SilentlyContinue
    if ($cim) {
        $plannedEntries.Add([ordered]@{
            id = $s.id; kind = 'Service'; category = $s.category
            original = [ordered]@{ name = $s.name; startMode = $cim.StartMode; state = $cim.State }
            target   = $s
        })
    }
}

# Conditional tasks & startup entries (only if requested & approved)
$condTasks = New-Object System.Collections.Generic.List[object]
$condRun = New-Object System.Collections.Generic.List[object]
if ($IncludeConditional -or $StartupOptimization) {
    foreach ($rule in @($cfg.conditional.scheduledTasks)) {
        $matched = @(Get-ScheduledTask -ErrorAction SilentlyContinue | Where-Object { $_.TaskPath -like ($rule.pathPrefix + '*') -and $_.State.ToString() -ne $rule.targetState })
        foreach ($t in $matched) {
            $condTasks.Add([ordered]@{
                id = "task.$($t.TaskName)"; kind = 'ScheduledTask'; category = $rule.category
                original = [ordered]@{ taskPath = $t.TaskPath; taskName = $t.TaskName; state = $t.State.ToString() }
                target   = [ordered]@{ taskPath = $t.TaskPath; taskName = $t.TaskName; targetState = $rule.targetState }
            })
        }
    }
    foreach ($rule in @($cfg.conditional.startupRunValues)) {
        if (Test-Path -LiteralPath $rule.path) {
            $k = Get-Item -LiteralPath $rule.path
            foreach ($vn in @($k.GetValueNames())) {
                if ($vn -match $rule.namePattern) {
                    $snap = Get-RegistryEntrySnapshot -Path $rule.path -Name $vn
                    $condRun.Add([ordered]@{
                        id = "startup.$vn"; kind = 'StartupRun'; category = $rule.category
                        original = $snap
                        target   = [ordered]@{ path = $rule.path; name = $vn; action = 'Remove' }
                    })
                }
            }
        }
    }
}

if ($SelectedIds -and $SelectedIds.Count -gt 0) {
    $selSet = New-Object System.Collections.Generic.HashSet[string]([StringComparer]::OrdinalIgnoreCase)
    foreach ($sid in $SelectedIds) {
        foreach ($part in ($sid -split ',')) {
            $trimmed = $part.Trim()
            if ($trimmed) { [void]$selSet.Add($trimmed) }
        }
    }
    if ($selSet.Count -gt 0) {
        $filtered = New-Object System.Collections.Generic.List[object]
        foreach ($pe in $plannedEntries) {
            if ($selSet.Contains($pe.id)) { $filtered.Add($pe) }
            else { $skippedReasons.Add("$($pe.id): Excluded by user selection.") }
        }
        $plannedEntries = $filtered
    }
}

Write-Host "`n=== Optimization Preview ($($cfg.name)) ===" -ForegroundColor Cyan
Write-Host "Planned Entries : $($plannedEntries.Count) safe/profile entries"
Write-Host "Skipped Entries : $($skippedReasons.Count)"
foreach ($sk in $skippedReasons) { Write-UniversalLog $sk 'SKIP' $logFile }
if ($condTasks.Count -gt 0 -or $condRun.Count -gt 0) {
    Write-Host "Conditional     : $($condTasks.Count) task(s), $($condRun.Count) startup Run item(s)" -ForegroundColor Yellow
}

if ($DryRun) {
    Write-UniversalLog 'Dry-run complete: zero persistent changes applied.' 'OK' $logFile
    return
}

if (-not (Test-IsElevated)) {
    throw 'Administrator privileges are required to apply persistent optimizations. Re-run elevated.'
}

$approveConditional = $false
if (($IncludeConditional -or $StartupOptimization) -and ($condTasks.Count -gt 0 -or $condRun.Count -gt 0)) {
    if ($NonInteractive) {
        $approveConditional = $true
    } else {
        $ans = Read-Host "Approve $($condTasks.Count) scheduled task(s) and $($condRun.Count) startup Run optimization(s)? (y/N)"
        $approveConditional = ($ans -match '^(y|yes)$')
    }
}
if ($approveConditional) {
    foreach ($x in $condTasks) { $plannedEntries.Add($x) }
    foreach ($x in $condRun) { $plannedEntries.Add($x) }
}

Write-FluidProgress -Step 'Checking system compatibility' -Status 'Done' -Detail "$($plannedEntries.Count) changes approved"
Write-FluidProgress -Step 'Creating a restore point' -Status 'Running' -Detail 'Windows System Restore'
$rp = Initialize-RestorePointSafety -Description "Windows-Universal-Optimizer ($Profile)" -LogFile $logFile -NonInteractive:$NonInteractive -AutoEnableRestorePoint:$AutoEnableRestorePoint
if (-not $rp.Success) {
    Write-FluidProgress -Step 'Creating a restore point' -Status 'Failed' -Detail $rp.Message
    throw "Restore point failed ($($rp.Message)). Aborting persistent changes per safety policy."
}
Write-FluidProgress -Step 'Creating a restore point' -Status 'Done' -Detail $rp.Message

Write-FluidProgress -Step 'Backing up original settings' -Status 'Running' -Detail 'Saving transaction manifest'
$tx = New-TransactionManifest -BackupsDir $paths.Backups -ProfileId $Profile -SystemSnapshot $sys -PlannedEntries @($plannedEntries)
Write-UniversalLog "Transaction manifest verified: $($tx.ManifestPath)" 'OK' $logFile
Write-FluidProgress -Step 'Backing up original settings' -Status 'Done' -Detail $tx.SessionId

$signOutNeeded = $false
$restartNeeded = $false

try {
    Write-FluidProgress -Step 'Applying approved changes' -Status 'Running' -Detail "$($plannedEntries.Count) item(s)"
    $hasPowerPlan = @($plannedEntries | Where-Object { $_.kind -in @('ActivePowerScheme', 'PowerSetting') }).Count -gt 0
    if ($powerCompat.Applicable -and $hasPowerPlan) {
        Set-PowerProfileSettings -PowerConfig $cfg.power -LogFile $logFile
    }

    foreach ($entry in $plannedEntries) {
        if ($entry.kind -eq 'Registry') {
            if ($entry.id -eq 'gfx.mpoOverride') {
                Set-MpoFlickerTroubleshooting -Mode $entry.target.flickerMode -LogFile $logFile
                $restartNeeded = $true
            } else {
                Set-RegistryEntrySafe -Path $entry.target.path -Name $entry.target.name -Type $entry.target.type -Value $entry.target.value
                if ($entry.target.signOutRecommended) { $signOutNeeded = $true }
            }
        }
        elseif ($entry.kind -eq 'Service') {
            Set-ServiceStateSafe -Name $entry.target.name -StartupType $entry.target.startupType -TargetState $entry.target.targetState -LogFile $logFile
        }
        elseif ($entry.kind -eq 'ScheduledTask') {
            Disable-ScheduledTask -TaskPath $entry.target.taskPath -TaskName $entry.target.taskName -ErrorAction Stop | Out-Null
            Write-UniversalLog "Disabled conditional task $($entry.target.taskPath)$($entry.target.taskName)" 'OK' $logFile
        }
        elseif ($entry.kind -eq 'StartupRun') {
            Remove-ItemProperty -LiteralPath $entry.target.path -Name $entry.target.name -ErrorAction Stop
            Write-UniversalLog "Removed conditional startup Run $($entry.target.name)" 'OK' $logFile
        }
    }

    Write-FluidProgress -Step 'Applying approved changes' -Status 'Done' -Detail 'Configuration written'
    Write-FluidProgress -Step 'Verifying changes' -Status 'Running' -Detail 'Checking registry and service states'
    Invoke-UniversalUiRefresh -DragFullWindows $true
    $verify = Test-AppliedChangesVerification -AppliedEntries @($plannedEntries) -LogFile $logFile
    Complete-TransactionManifest -ManifestPath $tx.ManifestPath -BackupsDir $paths.Backups -Status 'Committed'
    Write-FluidProgress -Step 'Verifying changes' -Status 'Done' -Detail $(if ($verify.Verified) { 'All verified' } else { "$($verify.Mismatches.Count) mismatch(es)" })
    Write-FluidProgress -Step 'Preparing results' -Status 'Done' -Detail "Session $($tx.SessionId)"

    if ($verify.Verified) {
        Write-UniversalLog "Profile '$Profile' applied and verified (Session: $($tx.SessionId))." 'OK' $logFile
    } else {
        Write-UniversalLog "Profile '$Profile' applied with $($verify.Mismatches.Count) verification warning(s)." 'WARN' $logFile
    }

    if ($restartNeeded) {
        Write-UniversalLog 'Restart recommended for DWM/MPO changes (not rebooting automatically).' 'WARN' $logFile
    } elseif ($signOutNeeded) {
        Write-UniversalLog 'Sign out/in recommended for WindowMetrics/Taskbar animation settings.' 'INFO' $logFile
    }
} catch {
    $err = $_.Exception.Message
    Write-UniversalLog "Mid-transaction failure: $err. Initiating automatic rollback..." 'ERROR' $logFile
    [void](Invoke-ManifestRollback -ManifestPath $tx.ManifestPath -BackupsDir $paths.Backups -Scope 'Session' -LogFile $logFile)
    Complete-TransactionManifest -ManifestPath $tx.ManifestPath -BackupsDir $paths.Backups -Status 'RolledBack'
    throw "Optimization failed and rolled back cleanly: $err"
}
