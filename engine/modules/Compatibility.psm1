# Compatibility.psm1 — Evaluates hardware, OS, policy, and profile rules before applying anything.
Set-StrictMode -Version Latest

function Test-ProfileRuleCompatibility {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]$SystemProfile,
        [Parameter(Mandatory)]$Rule,
        [ValidateSet('Registry', 'Power', 'Service', 'ScheduledTask', 'StartupRun')][string]$RuleKind
    )
    if (-not $SystemProfile.OS.IsWindows11) {
        return [pscustomobject]@{ Applicable = $false; Reason = 'Requires Windows 11 (build >= 22000).' }
    }

    if ($RuleKind -eq 'Registry') {
        $path = [string]$Rule.path
        if ($SystemProfile.OS.IsOrgManaged -and $path -match '^HKLM:\\SOFTWARE\\Policies') {
            return [pscustomobject]@{ Applicable = $false; Reason = 'Skipped policy key on organization-managed device.' }
        }
        if ($Rule.PSObject.Properties['requiresTier'] -and $Rule.requiresTier) {
            if ($SystemProfile.Classification.Tier -notin @($Rule.requiresTier)) {
                return [pscustomobject]@{ Applicable = $false; Reason = "Targeted for tier(s) $($Rule.requiresTier -join ', '); detected $($SystemProfile.Classification.Tier)." }
            }
        }
        return [pscustomobject]@{ Applicable = $true; Reason = 'Compatible with current Windows 11 build.' }
    }

    if ($RuleKind -eq 'Power') {
        $scheme = [string]$Rule.schemeGuid
        $list = (& powercfg /list) 2>$null | Out-String
        if ($list -notmatch [regex]::Escape($scheme)) {
            return [pscustomobject]@{ Applicable = $false; Reason = "Power scheme $scheme is not present on this OEM firmware." }
        }
        return [pscustomobject]@{ Applicable = $true; Reason = 'Power scheme exists on system.' }
    }

    if ($RuleKind -eq 'Service') {
        $svc = Get-Service -Name $Rule.name -ErrorAction SilentlyContinue
        if (-not $svc) {
            return [pscustomobject]@{ Applicable = $false; Reason = "Service '$($Rule.name)' is not installed." }
        }
        if ($Rule.name -eq 'SysMain' -and $SystemProfile.Memory.TotalGiB -lt 4.5 -and $SystemProfile.Storage.HasHdd) {
            return [pscustomobject]@{ Applicable = $false; Reason = 'Skipped SysMain activation on low-RAM HDD configuration to avoid boot disk contention.' }
        }
        return [pscustomobject]@{ Applicable = $true; Reason = 'Service present and compatible.' }
    }

    return [pscustomobject]@{ Applicable = $true; Reason = 'Compatible.' }
}

function Select-SmartProfileId {
    param([Parameter(Mandatory)]$SystemProfile)
    $tier = $SystemProfile.Classification.Tier
    if ($tier -eq 'low-spec') { return 'low-spec' }
    if ($tier -eq 'ultrabook' -and -not $SystemProfile.Power.OnAcPower) { return 'battery' }
    return 'balanced'
}

Export-ModuleMember -Function Test-ProfileRuleCompatibility, Select-SmartProfileId
