# Storage.psm1 — Drive-type-aware storage health, TRIM, SysMain, and safe temp analysis.
Set-StrictMode -Version Latest

function Get-StorageDiagnostics {
    param([Parameter(Mandatory)]$SystemProfile)

    $vols = @(Get-CimInstance -ClassName Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object {
        $freePct = if ($_.Size -gt 0) { [math]::Round(($_.FreeSpace / $_.Size) * 100, 1) } else { 0 }
        [ordered]@{
            drive    = $_.DeviceID
            sizeGiB  = [math]::Round($_.Size / 1GB, 1)
            freeGiB  = [math]::Round($_.FreeSpace / 1GB, 1)
            freePct  = $freePct
        }
    })

    $trimDisabled = ($SystemProfile.Storage.TrimQuery -match 'DisableDeleteNotify\s*=\s*1')
    $sysMain = Get-Service -Name SysMain -ErrorAction SilentlyContinue
    $wsearch = Get-Service -Name WSearch -ErrorAction SilentlyContinue

    $tempBytes = 0L
    if (Test-Path -LiteralPath $env:TEMP) {
        $tempBytes = (Get-ChildItem -LiteralPath $env:TEMP -File -Recurse -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
    }
    $tempMiB = [math]::Round(($tempBytes / 1MB), 1)

    $recs = New-Object System.Collections.Generic.List[string]
    if ($trimDisabled -and -not $SystemProfile.Storage.HasHdd) {
        $recs.Add('TRIM is disabled (DisableDeleteNotify=1) on an SSD; run "fsutil behavior set DisableDeleteNotify 0".')
    }
    foreach ($v in $vols) {
        if ($v.freePct -lt 12) {
            $recs.Add("Drive $($v.drive) has only $($v.freePct)% free ($($v.freeGiB) GiB); SSDs and NTFS maintain better write latency with >=15% free space.")
        }
    }
    if ($SystemProfile.Storage.HasHdd) {
        $recs.Add('HDD detected: ensure scheduled defragmentation/optimization remains enabled and limit startup disk contention.')
    }

    return [pscustomobject]@{
        PhysicalDisks   = $SystemProfile.Storage.PhysicalDisks
        Volumes         = $vols
        TrimHealthy     = (-not $trimDisabled)
        SysMainStatus   = if ($sysMain) { "$($sysMain.Status) ($($sysMain.StartType))" } else { 'Missing' }
        WSearchStatus   = if ($wsearch) { "$($wsearch.Status) ($($wsearch.StartType))" } else { 'Missing' }
        UserTempMiB     = $tempMiB
        Recommendations = @($recs)
    }
}

Export-ModuleMember -Function Get-StorageDiagnostics
