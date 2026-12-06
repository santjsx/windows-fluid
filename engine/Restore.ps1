<#
.SYNOPSIS
    Multi-scope rollback engine for Windows-Universal-Optimizer.
.DESCRIPTION
    Supports Baseline (full pre-toolkit restore), Latest session, SessionId, Category, or EntryId rollback,
    plus listing available backup sessions and dry-run previews.
#>
[CmdletBinding()]
param(
    [ValidateSet('Baseline', 'Latest', 'Session', 'Category', 'Entry')]
    [string]$Scope = 'Baseline',

    [string]$SessionId,
    [string]$Category,
    [string]$EntryId,
    [switch]$List,
    [switch]$CheckConflicts,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$modDir = Join-Path $PSScriptRoot 'modules'
Import-Module (Join-Path $modDir 'Safety.psm1'), (Join-Path $modDir 'Backup.psm1'),
    (Join-Path $modDir 'WindowsShell.psm1') -Force

$paths = Get-UniversalPaths -RootPath $PSScriptRoot
$stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
$logFile = Join-Path $paths.Logs "restore_$stamp.log"

if ($List) {
    $sessions = @(Get-ChildItem -LiteralPath $paths.Backups -Directory -ErrorAction SilentlyContinue | Sort-Object Name)
    if ($sessions.Count -eq 0) {
        Write-Host 'No backup sessions found.'
        return
    }
    $rows = foreach ($s in $sessions) {
        $mp = Join-Path $s.FullName 'manifest.json'
        if (Test-Path -LiteralPath $mp) {
            $m = Read-UniversalJson -Path $mp
            [pscustomobject]@{
                SessionId = $m.sessionId; CreatedAt = $m.createdAt
                Profile   = $m.profile; Status = $m.status; Entries = @($m.entries).Count
            }
        }
    }
    $rows | Format-Table -AutoSize
    return
}

$resolveScope = if ($Scope -in @('Category', 'Entry')) {
    if ($SessionId) { 'Session' } else { 'Baseline' }
} else {
    $Scope
}

$manifestPath = Resolve-BackupManifestPath -BackupsDir $paths.Backups -Scope $resolveScope -SessionId $SessionId
Write-UniversalLog "Resolved manifest ($Scope): $manifestPath" 'INFO' $logFile

if ($CheckConflicts) {
    $m = Read-UniversalJson -Path $manifestPath
    $conflicts = @()
    foreach ($entry in @($m.entries)) {
        if ($entry.kind -eq 'Registry') {
            $cur = Get-RegistryEntrySnapshot -Path $entry.target.path -Name $entry.target.name
            $expected = if ($entry.target.PSObject.Properties['flickerMode'] -and $entry.target.flickerMode -eq 'RestoreMPO') { $null } else { [string]$entry.target.value }
            $curStr = if ($cur.existed) { [string]$cur.value } else { $null }
            if ($curStr -ne $expected) {
                $conflicts += [ordered]@{ id = $entry.id; kind = $entry.kind; applied = $expected; current = $curStr }
            }
        }
    }
    ([ordered]@{ manifestPath = $manifestPath; conflictCount = $conflicts.Count; conflicts = $conflicts } | ConvertTo-Json -Depth 6)
    return
}

if (-not $DryRun -and -not (Test-IsElevated)) {
    throw 'Administrator privileges are required to perform rollback. Re-run elevated.'
}

$res = Invoke-ManifestRollback -ManifestPath $manifestPath -BackupsDir $paths.Backups -Category $Category -EntryId $EntryId -Scope $Scope -DryRun:$DryRun -LogFile $logFile

if (-not $DryRun) {
    Invoke-UniversalUiRefresh -DragFullWindows $true
    if ($res.Failures.Count -eq 0) {
        Write-UniversalLog "Rollback complete ($($res.RestoredCount) entries restored cleanly)." 'OK' $logFile
    } else {
        Write-UniversalLog "Rollback completed with $($res.Failures.Count) partial warning(s). Check $logFile." 'WARN' $logFile
        throw "Partial rollback failure on $($res.Failures.Count) item(s): $($res.Failures -join '; ')"
    }
}
