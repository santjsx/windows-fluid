# Power.psm1 — Hardware-supported powercfg query & AC/DC-aware tuning (preserves OEM schemes).
Set-StrictMode -Version Latest

function Get-PowerSettingValue {
    param(
        [Parameter(Mandatory)][string]$SchemeGuid,
        [Parameter(Mandatory)][string]$Subgroup,
        [Parameter(Mandatory)][string]$Setting
    )
    $lines = & powercfg /q $SchemeGuid $Subgroup $Setting 2>$null
    $ac = $null; $dc = $null
    foreach ($line in $lines) {
        if ($line -match 'Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)') { $ac = [Convert]::ToInt32($Matches[1], 16) }
        elseif ($line -match 'Current DC Power Setting Index:\s*0x([0-9a-fA-F]+)') { $dc = [Convert]::ToInt32($Matches[1], 16) }
    }
    return [ordered]@{
        schemeGuid = $SchemeGuid; subgroup = $Subgroup; setting = $Setting
        supported  = ($null -ne $ac -or $null -ne $dc); ac = $ac; dc = $dc
    }
}

function Set-PowerProfileSettings {
    param(
        [Parameter(Mandatory)]$PowerConfig,
        [switch]$DryRun,
        [string]$LogFile
    )
    $scheme = [string]$PowerConfig.schemeGuid
    $list = (& powercfg /list) 2>$null | Out-String
    if ($list -notmatch [regex]::Escape($scheme)) {
        Write-UniversalLog "Target scheme $scheme not found; falling back to active scheme." 'WARN' $LogFile
        $scheme = (Get-ActivePowerSchemeFromCfg).guid
    }
    if (-not $scheme) {
        Write-UniversalLog 'No active power scheme GUID detected; skipping power changes.' 'SKIP' $LogFile
        return
    }

    if (-not $DryRun) {
        & powercfg /setactive $scheme
        if ($LASTEXITCODE -ne 0) { throw "powercfg /setactive failed for $scheme" }
    }

    foreach ($s in @($PowerConfig.settings)) {
        # Safety invariant: never force CPU minimum processor state to 100%
        $acVal = [int]$s.ac
        $dcVal = [int]$s.dc
        if ($s.setting -eq 'PROCTHROTTLEMIN') {
            $acVal = [math]::Min($acVal, 50)
            $dcVal = [math]::Min($dcVal, 25)
        }
        $cur = Get-PowerSettingValue -SchemeGuid $scheme -Subgroup $s.subgroup -Setting $s.setting
        if (-not $cur.supported) {
            Write-UniversalLog "Skipped unsupported power setting $($s.subgroup)/$($s.setting) on this firmware." 'SKIP' $LogFile
            continue
        }
        if ($DryRun) {
            Write-UniversalLog "[DryRun] Power $($s.subgroup)/$($s.setting): AC $($cur.ac)->$acVal, DC $($cur.dc)->$dcVal" 'INFO' $LogFile
        } else {
            & powercfg /setacvalueindex $scheme $s.subgroup $s.setting $acVal
            if ($LASTEXITCODE -ne 0) { throw "powercfg /setacvalueindex failed for $($s.subgroup)/$($s.setting)" }
            & powercfg /setdcvalueindex $scheme $s.subgroup $s.setting $dcVal
            if ($LASTEXITCODE -ne 0) { throw "powercfg /setdcvalueindex failed for $($s.subgroup)/$($s.setting)" }
            Write-UniversalLog "Applied power $($s.subgroup)/$($s.setting): AC=$acVal, DC=$dcVal" 'OK' $LogFile
        }
    }
    if (-not $DryRun) {
        & powercfg /setactive $scheme
        if ($LASTEXITCODE -ne 0) { throw "powercfg /setactive failed while committing $scheme" }
    }
}

Export-ModuleMember -Function Get-PowerSettingValue, Set-PowerProfileSettings
