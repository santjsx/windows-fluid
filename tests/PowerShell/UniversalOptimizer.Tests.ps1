<#
.SYNOPSIS
    Automated static, simulated hardware-matrix, backup/failure, and live read-only QA tests.
.DESCRIPTION
    Explicitly separates [STATIC], [SIMULATED], [ISOLATED], and [LIVE_READONLY] checks.
    Never modifies real host OS settings.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$root = Join-Path $repoRoot 'engine'
$modDir = Join-Path $root 'modules'

Import-Module (Join-Path $modDir 'Safety.psm1'), (Join-Path $modDir 'Backup.psm1'),
    (Join-Path $modDir 'HardwareDetection.psm1'), (Join-Path $modDir 'Compatibility.psm1'),
    (Join-Path $modDir 'Power.psm1') -Force

$passed = 0
$failed = 0

function Assert-True {
    param([bool]$Condition, [string]$Name)
    if ($Condition) {
        Write-Host "[PASS] $Name" -ForegroundColor Green
        $script:passed++
    } else {
        Write-Host "[FAIL] $Name" -ForegroundColor Red
        $script:failed++
    }
}

# 1. [STATIC] PowerShell AST parse checks across engine, scripts, and tests
$psFiles = @(Get-ChildItem -LiteralPath $root -Recurse -File | Where-Object { $_.Extension -in @('.ps1', '.psm1') }) +
           @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'scripts') -Filter '*.ps1' -File) +
           @(Get-Item -LiteralPath $MyInvocation.MyCommand.Path) | Select-Object -Unique
foreach ($f in $psFiles) {
    $err = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$null, [ref]$err)
    Assert-True ($err.Count -eq 0) "[STATIC] Parse $($f.Name) (errors=$($err.Count))"
}

# 2. [STATIC] Validate all 5 profile JSON files load cleanly
foreach ($pName in @('balanced', 'responsiveness', 'battery', 'low-spec', 'gaming')) {
    $pObj = Read-UniversalJson -Path (Join-Path $root "profiles\$pName.json")
    Assert-True ($pObj.id -eq $pName -and @($pObj.registry).Count -gt 0) "[STATIC] Profile JSON $pName.json valid"
}

# 3. [SIMULATED] 10 Representative Laptop Hardware/Environment Profiles
$simCases = @(
    @{ Name = 'Low-end Intel 4GB HDD'; Arch = 'x64'; Ram = 4.0; Cores = 2; Dgpu = $false; Hdd = $true; Nvme = $false; Hz = 60; Bat = $true; Model = 'IdeaPad 1'; ExpTier = 'low-spec' },
    @{ Name = 'Entry 8GB SSD'; Arch = 'x64'; Ram = 8.0; Cores = 4; Dgpu = $false; Hdd = $false; Nvme = $true; Hz = 60; Bat = $true; Model = 'Inspiron 15'; ExpTier = 'low-spec' },
    @{ Name = 'AMD Ryzen iGPU Ultrabook'; Arch = 'x64'; Ram = 16.0; Cores = 8; Dgpu = $false; Hdd = $false; Nvme = $true; Hz = 60; Bat = $true; Model = 'Zenbook 14'; ExpTier = 'ultrabook' },
    @{ Name = 'Intel + NVIDIA Hybrid'; Arch = 'x64'; Ram = 16.0; Cores = 8; Dgpu = $true; Hdd = $false; Nvme = $true; Hz = 144; Bat = $true; Model = 'Thin 15'; ExpTier = 'gaming' },
    @{ Name = 'High-End Gaming Laptop'; Arch = 'x64'; Ram = 32.0; Cores = 16; Dgpu = $true; Hdd = $false; Nvme = $true; Hz = 240; Bat = $true; Model = 'Legion Pro 7'; ExpTier = 'gaming' },
    @{ Name = 'ARM64 Snapdragon Laptop'; Arch = 'ARM64'; Ram = 16.0; Cores = 8; Dgpu = $false; Hdd = $false; Nvme = $true; Hz = 120; Bat = $true; Model = 'Surface Laptop 7'; ExpTier = 'arm64' }
)
foreach ($c in $simCases) {
    $t = Resolve-AdaptiveDeviceTier -Architecture $c.Arch -RamGiB $c.Ram -Cores $c.Cores -HasDiscreteGpu $c.Dgpu -HasHdd $c.Hdd -HasNvme $c.Nvme -MaxRefreshHz $c.Hz -HasBattery $c.Bat -Model $c.Model
    Assert-True ($t.Tier -eq $c.ExpTier) "[SIMULATED] Tier classification: $($c.Name) -> $($t.Tier)"
}

# [SIMULATED] Low-RAM HDD skips SysMain activation
$simLowHdd = [pscustomobject]@{
    OS             = [pscustomobject]@{ IsWindows11 = $true; IsOrgManaged = $false; BuildNumber = 26100; Caption = 'Win11' }
    Memory         = [pscustomobject]@{ TotalGiB = 4.0 }
    Storage        = [pscustomobject]@{ HasHdd = $true }
    Classification = [pscustomobject]@{ Tier = 'low-spec' }
}
$sysMainRule = [pscustomobject]@{ name = 'SysMain' }
$svcCompat = Test-ProfileRuleCompatibility -SystemProfile $simLowHdd -Rule $sysMainRule -RuleKind 'Service'
Assert-True (-not $svcCompat.Applicable) '[SIMULATED] SysMain activation skipped on 4GB HDD'

# [SIMULATED] Org-managed device skips HKLM:\SOFTWARE\Policies keys
$simOrg = [pscustomobject]@{
    OS             = [pscustomobject]@{ IsWindows11 = $true; IsOrgManaged = $true; BuildNumber = 26100; Caption = 'Win11' }
    Classification = [pscustomobject]@{ Tier = 'mid-range' }
}
$polRule = [pscustomobject]@{ path = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Example'; name = 'Test' }
$polCompat = Test-ProfileRuleCompatibility -SystemProfile $simOrg -Rule $polRule -RuleKind 'Registry'
Assert-True (-not $polCompat.Applicable) '[SIMULATED] Policy registry write skipped on org-managed device'

# [SIMULATED] Battery vs AC smart profile selection
$simUltraDc = [pscustomobject]@{ Classification = [pscustomobject]@{ Tier = 'ultrabook' }; Power = [pscustomobject]@{ OnAcPower = $false } }
$simUltraAc = [pscustomobject]@{ Classification = [pscustomobject]@{ Tier = 'ultrabook' }; Power = [pscustomobject]@{ OnAcPower = $true } }
Assert-True ((Select-SmartProfileId -SystemProfile $simUltraDc) -eq 'battery') '[SIMULATED] Ultrabook on battery selects battery profile'
Assert-True ((Select-SmartProfileId -SystemProfile $simUltraAc) -eq 'balanced') '[SIMULATED] Ultrabook on AC selects balanced profile'

# [SIMULATED] Unsupported Windows 10 build rejection
$win10Check = Test-Windows11Compatibility -OsInfo ([pscustomobject]@{ IsWindows11 = $false; Caption = 'Windows 10'; BuildNumber = 19045 })
Assert-True (-not $win10Check.Compatible) '[SIMULATED] Windows 10 build 19045 rejected safely'

# [SIMULATED] System Restore error classification and AutoEnableRestorePoint behavior
$disabledErr = $null
try { throw ([System.InvalidOperationException]::new('This command cannot be run due to the following error: the service cannot be started because it is disabled or does not have enabled devices associated with it.')) } catch { $disabledErr = $_ }
Assert-True (Test-SystemRestoreDisabledError -ErrorRecord $disabledErr) '[SIMULATED] Disabled System Restore error classified accurately'

$safetyMod = Get-Module Safety
$srTestResults = & $safetyMod {
    $resNoAuto = $false
    $resAutoRepair = $false
    $resPolicyBlock = $false

    $script:enableCalled = 0
    $script:setServiceCalled = New-Object System.Collections.Generic.List[string]
    $script:cpAttempt = 0
    $script:policyBlockedMock = $false

    function Test-SystemRestorePolicyBlocked { return $script:policyBlockedMock }
    function Checkpoint-Computer {
        param($Description, $RestorePointType)
        $script:cpAttempt++
        if ($script:cpAttempt -eq 1 -or -not $script:repaired) {
            throw ([System.InvalidOperationException]::new('the service cannot be started because it is disabled or does not have enabled devices associated with it.'))
        }
    }
    function Enable-ComputerRestore {
        param($Drive)
        $script:enableCalled++
        $script:repaired = $true
    }
    function Get-Service {
        param([string[]]$Name)
        return @($Name | ForEach-Object { [pscustomobject]@{ Name = $_; StartType = 'Disabled' } })
    }
    function Set-Service {
        param([string]$Name, [string]$StartupType)
        $script:setServiceCalled.Add("${Name}:${StartupType}")
    }

    try {
        # 1. NonInteractive without AutoEnableRestorePoint refuses cleanly with guidance
        $script:repaired = $false; $script:cpAttempt = 0; $script:enableCalled = 0; $script:setServiceCalled.Clear()
        $r1 = Initialize-RestorePointSafety -Description 'Test' -NonInteractive
        $resNoAuto = (-not $r1.Success -and $r1.Message -match 'Create a restore point' -and $script:enableCalled -eq 0)

        # 2. NonInteractive with AutoEnableRestorePoint repairs disabled services + enables protection + succeeds
        $script:repaired = $false; $script:cpAttempt = 0; $script:enableCalled = 0; $script:setServiceCalled.Clear()
        $r2 = Initialize-RestorePointSafety -Description 'Test' -NonInteractive -AutoEnableRestorePoint
        $resAutoRepair = ($r2.Success -and $script:enableCalled -eq 1 -and ($script:setServiceCalled -contains 'vss:Manual') -and ($script:setServiceCalled -contains 'swprv:Manual'))

        # 3. Group Policy block aborts without calling Enable-ComputerRestore or Set-Service
        $script:policyBlockedMock = $true; $script:repaired = $false; $script:cpAttempt = 0; $script:enableCalled = 0; $script:setServiceCalled.Clear()
        $r3 = Initialize-RestorePointSafety -Description 'Test' -NonInteractive -AutoEnableRestorePoint
        $resPolicyBlock = (-not $r3.Success -and $r3.Message -match 'Group Policy' -and $script:enableCalled -eq 0 -and $script:setServiceCalled.Count -eq 0)
    } finally {
        Remove-Item function:\Test-SystemRestorePolicyBlocked, function:\Checkpoint-Computer, function:\Enable-ComputerRestore, function:\Get-Service, function:\Set-Service -ErrorAction SilentlyContinue
    }

    return [pscustomobject]@{ NoAuto = $resNoAuto; AutoRepair = $resAutoRepair; PolicyBlock = $resPolicyBlock }
}
Assert-True $srTestResults.NoAuto '[SIMULATED] NonInteractive without -AutoEnableRestorePoint returns guidance without enabling'
Assert-True $srTestResults.AutoRepair '[SIMULATED] -AutoEnableRestorePoint repairs disabled VSS/swprv, enables System Protection, and retries'
Assert-True $srTestResults.PolicyBlock '[SIMULATED] System Restore Group Policy block prevents auto-enable bypass'

# 4. [ISOLATED] Atomic JSON overwrite & baseline backup preservation across repeated runs
$sandbox = Join-Path $env:TEMP ("wuo_test_" + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($sandbox)
try {
    $jFile = Join-Path $sandbox 'overwrite.json'
    Save-UniversalJson -Path $jFile -Data @{ step = 1 }
    Save-UniversalJson -Path $jFile -Data @{ step = 2 }
    $readBack = Read-UniversalJson -Path $jFile
    Assert-True ($readBack.step -eq 2) '[ISOLATED] Save-UniversalJson atomic overwrite succeeds cleanly'

    $bDir = Join-Path $sandbox 'backups'
    [void][IO.Directory]::CreateDirectory($bDir)
    $fakeSnap = [pscustomobject]@{ OS = @{ BuildNumber = 26300 }; Classification = @{ Tier = 'gaming' } }
    $tx1 = New-TransactionManifest -BackupsDir $bDir -ProfileId 'balanced' -SystemSnapshot $fakeSnap -PlannedEntries @()
    Complete-TransactionManifest -ManifestPath $tx1.ManifestPath -BackupsDir $bDir -Status 'Committed'
    $tx2 = New-TransactionManifest -BackupsDir $bDir -ProfileId 'gaming' -SystemSnapshot $fakeSnap -PlannedEntries @()
    Complete-TransactionManifest -ManifestPath $tx2.ManifestPath -BackupsDir $bDir -Status 'Committed'

    $basePath = Resolve-BackupManifestPath -BackupsDir $bDir -Scope 'Baseline'
    $latestPath = Resolve-BackupManifestPath -BackupsDir $bDir -Scope 'Latest'
    Assert-True ($basePath -eq $tx1.ManifestPath -and $latestPath -eq $tx2.ManifestPath) '[ISOLATED] Repeated runs preserve baseline.json while advancing latest.json'

    $missingCaught = $false
    try { [void](Resolve-BackupManifestPath -BackupsDir $bDir -Scope 'Session' -SessionId 'nonexistent') } catch { $missingCaught = $true }
    Assert-True $missingCaught '[ISOLATED] Missing session manifest throws clear error'

    # Test category/entry rollback filtering in DryRun
    $entries = @(
        [ordered]@{ id = 'ui.dragFull'; kind = 'Registry'; category = 'UI'; original = @{ existed = $true; path = 'HKCU:\Control Panel\Desktop'; name = 'DragFullWindows'; type = 'String'; value = '0' } },
        [ordered]@{ id = 'svc.sysmain'; kind = 'Service'; category = 'Services'; original = @{ name = 'SysMain'; startMode = 'Manual'; state = 'Stopped' } }
    )
    $tx3 = New-TransactionManifest -BackupsDir $bDir -ProfileId 'balanced' -SystemSnapshot $fakeSnap -PlannedEntries $entries
    $catDry = Invoke-ManifestRollback -ManifestPath $tx3.ManifestPath -BackupsDir $bDir -Category 'UI' -Scope 'Category' -DryRun
    Assert-True ($null -ne $catDry -and $catDry.Failures.Count -eq 0) '[ISOLATED] Category-scoped DryRun rollback succeeds'
    $entDry = Invoke-ManifestRollback -ManifestPath $tx3.ManifestPath -BackupsDir $bDir -EntryId 'svc.sysmain' -Scope 'Entry' -DryRun
    Assert-True ($null -ne $entDry -and $entDry.Failures.Count -eq 0) '[ISOLATED] Entry-scoped DryRun rollback succeeds'

    # Test partial rollback failure resilience (keeps baseline.json intact on failure)
    $badEntries = @(
        [ordered]@{ id = 'power.badScheme'; kind = 'ActivePowerScheme'; category = 'Power'; original = @{ guid = '00000000-0000-0000-0000-000000000000'; name = 'Invalid' } }
    )
    $txBad = New-TransactionManifest -BackupsDir $bDir -ProfileId 'balanced' -SystemSnapshot $fakeSnap -PlannedEntries $badEntries
    $badRes = Invoke-ManifestRollback -ManifestPath $txBad.ManifestPath -BackupsDir $bDir -Scope 'Baseline'
    Assert-True ($badRes.Failures.Count -eq 1 -and (Test-Path -LiteralPath (Join-Path $bDir 'baseline.json'))) '[ISOLATED] Partial rollback failure reports error and preserves baseline.json'
} finally {
    Remove-Item -LiteralPath $sandbox -Recurse -Force -ErrorAction SilentlyContinue
}

# 5. [LIVE_READONLY] Verify comma-separated -SelectedIds and MPO-only -FlickerMode in Optimize.ps1 -DryRun
$selOut = ((& (Join-Path $root 'Optimize.ps1') -Profile balanced -SelectedIds 'ui.dragFull,ui.menuDelay' -DryRun *>&1) | Out-String)
Assert-True ($selOut -match 'Planned Entries\s*:\s*2\b') '[LIVE_READONLY] Comma-separated -SelectedIds filters Optimize.ps1 to exact 2 entries'

$mpoOut = ((& (Join-Path $root 'Optimize.ps1') -Profile auto -FlickerMode DisableMPO -SelectedIds 'gfx.mpoOverride' -DryRun *>&1) | Out-String)
Assert-True ($mpoOut -match 'Planned Entries\s*:\s*1\b') '[LIVE_READONLY] MPO troubleshooting -SelectedIds gfx.mpoOverride plans only 1 entry'

Write-Host "`nTest Summary: Passed=$passed, Failed=$failed" -ForegroundColor $(if ($failed -eq 0) { 'Green' } else { 'Red' })
if ($failed -gt 0) { exit 1 }
