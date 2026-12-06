# Backup.psm1 — Transactional, multi-scope backup and exact rollback engine.
Set-StrictMode -Version Latest

function New-TransactionManifest {
    param(
        [Parameter(Mandatory)][string]$BackupsDir,
        [Parameter(Mandatory)][string]$ProfileId,
        [Parameter(Mandatory)]$SystemSnapshot,
        [Parameter(Mandatory)][AllowEmptyCollection()][array]$PlannedEntries
    )
    $sessionId = (Get-Date).ToString('yyyyMMdd_HHmmss') + '_' + ([guid]::NewGuid().ToString('N').Substring(0, 6))
    $sessionDir = Join-Path $BackupsDir $sessionId
    [void][IO.Directory]::CreateDirectory($sessionDir)
    $manifestPath = Join-Path $sessionDir 'manifest.json'

    $manifest = [ordered]@{
        schemaVersion = '2.0'
        sessionId     = $sessionId
        createdAt     = (Get-Date).ToString('o')
        profile       = $ProfileId
        status        = 'InProgress'
        platform      = $SystemSnapshot.OS
        hardwareTier  = $SystemSnapshot.Classification.Tier
        entries       = $PlannedEntries
    }

    Save-UniversalJson -Path $manifestPath -Data $manifest
    $verified = Read-UniversalJson -Path $manifestPath
    if ($verified.sessionId -ne $sessionId) {
        throw "Backup manifest integrity check failed for $manifestPath"
    }

    $baselinePtr = Join-Path $BackupsDir 'baseline.json'
    if (-not (Test-Path -LiteralPath $baselinePtr)) {
        Save-UniversalJson -Path $baselinePtr -Data ([ordered]@{
            sessionId    = $sessionId
            manifestPath = $manifestPath
            createdAt    = $manifest.createdAt
            profile      = $ProfileId
        })
    }

    return [pscustomobject]@{
        SessionId    = $sessionId
        ManifestPath = $manifestPath
        Manifest     = $manifest
    }
}

function Complete-TransactionManifest {
    param(
        [Parameter(Mandatory)][string]$ManifestPath,
        [Parameter(Mandatory)][string]$BackupsDir,
        [Parameter(Mandatory)][ValidateSet('Committed', 'RolledBack', 'Failed')][string]$Status,
        [array]$UpdatedEntries
    )
    $m = Read-UniversalJson -Path $ManifestPath
    $m.status = $Status
    if ($PSBoundParameters.ContainsKey('UpdatedEntries')) {
        $m.entries = $UpdatedEntries
    }
    $m | Add-Member -NotePropertyName 'completedAt' -NotePropertyValue ((Get-Date).ToString('o')) -Force
    Save-UniversalJson -Path $ManifestPath -Data $m

    if ($Status -eq 'Committed') {
        Save-UniversalJson -Path (Join-Path $BackupsDir 'latest.json') -Data ([ordered]@{
            sessionId    = $m.sessionId
            manifestPath = $ManifestPath
            createdAt    = $m.createdAt
            profile      = $m.profile
        })
    }
}

function Resolve-BackupManifestPath {
    param(
        [Parameter(Mandatory)][string]$BackupsDir,
        [ValidateSet('Baseline', 'Latest', 'Session')][string]$Scope = 'Baseline',
        [string]$SessionId
    )
    if ($Scope -eq 'Session') {
        if (-not $SessionId) { throw 'SessionId is required when Scope=Session.' }
        $p = Join-Path (Join-Path $BackupsDir $SessionId) 'manifest.json'
        if (-not (Test-Path -LiteralPath $p)) { throw "Session manifest not found: $p" }
        return $p
    }
    $ptrName = if ($Scope -eq 'Baseline') { 'baseline.json' } else { 'latest.json' }
    $ptrPath = Join-Path $BackupsDir $ptrName
    if (-not (Test-Path -LiteralPath $ptrPath)) {
        $fallback = Join-Path $BackupsDir 'latest.json'
        if ($Scope -eq 'Baseline' -and (Test-Path -LiteralPath $fallback)) {
            $ptrPath = $fallback
        } else {
            throw "No backup pointer found ($ptrPath)."
        }
    }
    $ptr = Read-UniversalJson -Path $ptrPath
    return $ptr.manifestPath
}

function Invoke-ManifestRollback {
    param(
        [Parameter(Mandatory)][string]$ManifestPath,
        [string]$BackupsDir,
        [string]$Category,
        [string]$EntryId,
        [ValidateSet('Baseline', 'Latest', 'Session', 'Category', 'Entry')][string]$Scope = 'Baseline',
        [switch]$DryRun,
        [string]$LogFile
    )
    $manifest = Read-UniversalJson -Path $ManifestPath
    $targets = @($manifest.entries)

    if ($Category) {
        $targets = @($targets | Where-Object { $_.category -eq $Category })
    }
    if ($EntryId) {
        $targets = @($targets | Where-Object { $_.id -eq $EntryId })
    }
    if ($targets.Count -eq 0) {
        throw 'No matching backup entries found for the requested rollback filter.'
    }

    # Roll back in reverse order of application
    [array]::Reverse($targets)
    $failures = New-Object System.Collections.Generic.List[string]
    $restoredCount = 0

    foreach ($entry in $targets) {
        $orig = $entry.original
        if ($DryRun) {
            Write-UniversalLog "[DryRun] Would restore [$($entry.kind)] $($entry.id) ($($entry.category))" 'INFO' $LogFile
            continue
        }
        try {
            switch ($entry.kind) {
                'Registry' {
                    if ($orig.existed) {
                        Set-RegistryEntrySafe -Path $orig.path -Name $orig.name -Type $orig.type -Value $orig.value
                    } elseif (Test-Path -LiteralPath $orig.path) {
                        Remove-ItemProperty -LiteralPath $orig.path -Name $orig.name -ErrorAction SilentlyContinue
                    }
                    $restoredCount++
                }
                'Service' {
                    $svc = Get-Service -Name $orig.name -ErrorAction SilentlyContinue
                    if ($svc) {
                        $modeMap = @{ 'Auto' = 'Automatic'; 'Automatic' = 'Automatic'; 'Manual' = 'Manual'; 'Disabled' = 'Disabled' }
                        $mapped = if ($modeMap.ContainsKey($orig.startMode)) { $modeMap[$orig.startMode] } else { 'Manual' }
                        Set-Service -Name $orig.name -StartupType $mapped
                        if ($orig.state -eq 'Running' -and $svc.Status -ne 'Running') {
                            Start-Service -Name $orig.name -ErrorAction SilentlyContinue
                        } elseif ($orig.state -eq 'Stopped' -and $svc.Status -eq 'Running') {
                            Stop-Service -Name $orig.name -Force -ErrorAction SilentlyContinue
                        }
                        $restoredCount++
                    }
                }
                'PowerSetting' {
                    if ($orig.supported) {
                        if ($null -ne $orig.ac) {
                            & powercfg /setacvalueindex $orig.schemeGuid $orig.subgroup $orig.setting $orig.ac
                            if ($LASTEXITCODE -ne 0) { throw "powercfg /setacvalueindex failed during rollback" }
                        }
                        if ($null -ne $orig.dc) {
                            & powercfg /setdcvalueindex $orig.schemeGuid $orig.subgroup $orig.setting $orig.dc
                            if ($LASTEXITCODE -ne 0) { throw "powercfg /setdcvalueindex failed during rollback" }
                        }
                        $restoredCount++
                    }
                }
                'ActivePowerScheme' {
                    if ($orig.guid) {
                        & powercfg /setactive $orig.guid
                        if ($LASTEXITCODE -ne 0) { throw "powercfg /setactive failed during rollback" }
                        $restoredCount++
                    }
                }
                'ScheduledTask' {
                    if ($orig.state -ne 'Disabled') {
                        Enable-ScheduledTask -TaskPath $orig.taskPath -TaskName $orig.taskName -ErrorAction SilentlyContinue | Out-Null
                    } else {
                        Disable-ScheduledTask -TaskPath $orig.taskPath -TaskName $orig.taskName -ErrorAction SilentlyContinue | Out-Null
                    }
                    $restoredCount++
                }
                'StartupRun' {
                    if ($orig.existed) {
                        Set-RegistryEntrySafe -Path $orig.path -Name $orig.name -Type $orig.type -Value $orig.value
                        $restoredCount++
                    }
                }
            }
            Write-UniversalLog "Restored [$($entry.kind)] $($entry.id)" 'OK' $LogFile
        } catch {
            $err = "$($entry.id): $($_.Exception.Message)"
            $failures.Add($err)
            Write-UniversalLog "Partial rollback warning on $err" 'WARN' $LogFile
        }
    }

    if (-not $DryRun -and $BackupsDir -and $Scope -eq 'Baseline' -and -not $Category -and -not $EntryId -and $failures.Count -eq 0) {
        $manifest.status = 'RolledBack'
        Save-UniversalJson -Path $ManifestPath -Data $manifest
        $basePtr = Join-Path $BackupsDir 'baseline.json'
        if (Test-Path -LiteralPath $basePtr) {
            Remove-Item -LiteralPath $basePtr -Force -ErrorAction SilentlyContinue
        }
    }

    return [pscustomobject]@{
        RestoredCount = $restoredCount
        Failures      = @($failures)
        ManifestPath  = $ManifestPath
    }
}

Export-ModuleMember -Function New-TransactionManifest, Complete-TransactionManifest,
    Resolve-BackupManifestPath, Invoke-ManifestRollback
