<#
.SYNOPSIS
    Generates docs/OPTIMIZATIONS.md directly from engine/profiles/*.json metadata to prevent drift.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$profilesDir = Join-Path $repoRoot 'engine\profiles'
$outFile = Join-Path $repoRoot 'docs\OPTIMIZATIONS.md'

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('# Implemented Optimisations Reference')
$lines.Add('')
$lines.Add('> Generated directly from `engine/profiles/*.json` using `scripts/generate-docs.ps1`.')
$lines.Add('')
$lines.Add('Every optimisation in Windows Fluid is backed up with its exact previous value, type, and existence state before modification, and can be reversed individually, by category, by session, or to the original pre-optimisation baseline.')
$lines.Add('')
$lines.Add('## Power Profiles')
$lines.Add('')
$lines.Add('| Profile | ID | CPU Min (AC / DC) | CPU Max (AC / DC) | PCIe ASPM (AC / DC) | Purpose |')
$lines.Add('|---|---|---|---|---|---|')

$order = @('balanced', 'responsiveness', 'battery', 'low-spec', 'gaming')
$loaded = @{}
foreach ($id in $order) {
    $p = Get-Content -LiteralPath (Join-Path $profilesDir "$id.json") -Raw -Encoding UTF8 | ConvertFrom-Json
    $loaded[$id] = $p
    $min = $p.power.settings | Where-Object { $_.setting -eq 'PROCTHROTTLEMIN' } | Select-Object -First 1
    $max = $p.power.settings | Where-Object { $_.setting -eq 'PROCTHROTTLEMAX' } | Select-Object -First 1
    $aspm = $p.power.settings | Where-Object { $_.setting -eq 'ASPM' } | Select-Object -First 1
    $lines.Add("| **$($p.name)** | ``$($p.id)`` | $($min.ac)% / $($min.dc)% | $($max.ac)% / $($max.dc)% | $($aspm.ac) / $($aspm.dc) | $($p.description) |")
}

$lines.Add('')
$lines.Add('## Registry & Service Modifications (`balanced` Baseline)')
$lines.Add('')
$lines.Add('| ID | Category | Safety | Setting / Target | Value | Restart | Description |')
$lines.Add('|---|---|---|---|---|---|---|')

$bal = $loaded['balanced']
foreach ($r in $bal.registry) {
    $restart = if ($r.signOutRecommended) { 'Sign-out recommended' } else { 'None' }
    $lines.Add("| ``$($r.id)`` | $($r.category) | $($r.classification) | ``$($r.path)\$($r.name)`` | ``$($r.value)`` ($($r.type)) | $restart | $($r.description) |")
}
foreach ($s in $bal.services) {
    $lines.Add("| ``$($s.id)`` | $($s.category) | $($s.classification) | Service ``$($s.name)`` | $($s.startupType) / $($s.targetState) | None | $($s.description) |")
}

$lines.Add('')
$lines.Add('## Conditional Modifications (Never Pre-Selected)')
$lines.Add('')
$lines.Add('Conditional items run **only** when `-IncludeConditional` / `-StartupOptimization` is selected and explicitly confirmed:')
$lines.Add('')
foreach ($t in $bal.conditional.scheduledTasks) {
    $lines.Add("- **Scheduled Tasks (``$($t.pathPrefix)*``):** $($t.description) *(Classification: $($t.classification), Rollback: re-enabled to original state)*")
}
foreach ($u in $bal.conditional.startupRunValues) {
    $lines.Add("- **Startup Run Keys (``$($u.namePattern)``):** $($u.description) *(Classification: $($u.classification), Rollback: exact command value restored)*")
}

$lines.Add('')
$lines.Add('## Optional Graphics Troubleshooting (Explicit Action Only)')
$lines.Add('')
$lines.Add('- **Multi-Plane Overlay (`HKLM:\SOFTWARE\Microsoft\Windows\Dwm\OverlayTestMode = 5`):** Never modified during normal optimisation. Available solely via Graphics & Display troubleshooting if reproducible flickering occurs. Requires restart and can be reverted via `RestoreMPO` or `Restore.ps1`.')
$lines.Add('')
$lines.Add('## Protected Components (Never Modified)')
$lines.Add('')
$lines.Add('- Microsoft Defender, Windows Firewall, Windows Update, SmartScreen, UAC, Secure Boot, TPM, BitLocker, VBS/Memory Integrity, Pagefile, Memory Compression, SSD TRIM, IPv6, TCP autotuning, HPET/BCD timers, and GPU TDR.')

[IO.File]::WriteAllText($outFile, ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding($false)))
Write-Host "Generated: $outFile" -ForegroundColor Green
