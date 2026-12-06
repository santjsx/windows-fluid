# Verification.psm1 — Post-apply and post-rollback verification against transaction manifests.
Set-StrictMode -Version Latest

function Test-AppliedChangesVerification {
    param(
        [Parameter(Mandatory)][AllowEmptyCollection()][array]$AppliedEntries,
        [string]$LogFile
    )
    $mismatches = New-Object System.Collections.Generic.List[string]
    foreach ($entry in $AppliedEntries) {
        if ($entry.kind -eq 'Registry') {
            $cur = Get-RegistryEntrySnapshot -Path $entry.target.path -Name $entry.target.name
            if (-not $cur.existed -or ([string]$cur.value -ne [string]$entry.target.value)) {
                $m = "Registry mismatch $($entry.target.path)\$($entry.target.name): expected '$($entry.target.value)', got '$($cur.value)'"
                $mismatches.Add($m)
                Write-UniversalLog $m 'WARN' $LogFile
            }
        }
        elseif ($entry.kind -eq 'Service') {
            $cim = Get-CimInstance -ClassName Win32_Service -Filter "Name='$($entry.target.name)'" -ErrorAction SilentlyContinue
            if ($cim -and $entry.target.targetState -ne 'Ignore' -and $cim.State -ne $entry.target.targetState) {
                $m = "Service mismatch $($entry.target.name): expected $($entry.target.targetState), got $($cim.State)"
                $mismatches.Add($m)
                Write-UniversalLog $m 'WARN' $LogFile
            }
        }
    }
    return [pscustomobject]@{
        Verified   = ($mismatches.Count -eq 0)
        Mismatches = @($mismatches)
    }
}

Export-ModuleMember -Function Test-AppliedChangesVerification
