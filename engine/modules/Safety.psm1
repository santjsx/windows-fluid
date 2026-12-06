# Safety.psm1 — Privilege, compatibility, restore point, logging, and atomic JSON helpers.
Set-StrictMode -Version Latest

function Get-UniversalPaths {
    param([string]$RootPath)
    if (-not $RootPath) { $RootPath = Split-Path -Parent $PSScriptRoot }
    $paths = [ordered]@{
        Root     = $RootPath
        Modules  = Join-Path $RootPath 'modules'
        Profiles = Join-Path $RootPath 'profiles'
        Backups  = Join-Path $RootPath 'backups'
        Logs     = Join-Path $RootPath 'logs'
        Reports  = Join-Path $RootPath 'reports'
        Tests    = Join-Path $RootPath 'tests'
    }
    foreach ($d in @($paths.Profiles, $paths.Backups, $paths.Logs, $paths.Reports, $paths.Tests)) {
        if (-not (Test-Path -LiteralPath $d)) {
            [void][IO.Directory]::CreateDirectory($d)
        }
    }
    return [pscustomobject]$paths
}

function Write-UniversalLog {
    param(
        [Parameter(Mandatory)][string]$Message,
        [ValidateSet('INFO', 'WARN', 'ERROR', 'OK', 'SKIP')][string]$Level = 'INFO',
        [string]$LogFile
    )
    $stamp = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')
    $line = "[$stamp] [$Level] $Message"
    $color = switch ($Level) {
        'OK'    { 'Green' }
        'WARN'  { 'Yellow' }
        'ERROR' { 'Red' }
        'SKIP'  { 'DarkGray' }
        default { 'Gray' }
    }
    Write-Host $line -ForegroundColor $color
    if ($LogFile) {
        $parent = Split-Path -Parent $LogFile
        if ($parent -and -not (Test-Path -LiteralPath $parent)) {
            [void][IO.Directory]::CreateDirectory($parent)
        }
        [IO.File]::AppendAllText($LogFile, $line + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false)))
    }
}

function Save-UniversalJson {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)]$Data
    )
    $parent = Split-Path -Parent $Path
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        [void][IO.Directory]::CreateDirectory($parent)
    }
    $json = $Data | ConvertTo-Json -Depth 14
    $tmp = "$Path.tmp"
    [IO.File]::WriteAllText($tmp, $json, (New-Object Text.UTF8Encoding($false)))
    if (Test-Path -LiteralPath $Path) {
        [IO.File]::Replace($tmp, $Path, [Management.Automation.Language.NullString]::Value)
    } else {
        [IO.File]::Move($tmp, $Path)
    }
}

function Read-UniversalJson {
    param([Parameter(Mandatory)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) {
        throw "JSON file not found: $Path"
    }
    $raw = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
    if ([string]::IsNullOrWhiteSpace($raw)) {
        throw "JSON file is empty: $Path"
    }
    return ($raw | ConvertFrom-Json)
}

function Test-IsElevated {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($id)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-Windows11Compatibility {
    param([Parameter(Mandatory)]$OsInfo)
    if (-not $OsInfo.IsWindows11) {
        return [pscustomobject]@{
            Compatible = $false
            Reason     = "Windows 11 (build >= 22000) is required. Detected $($OsInfo.Caption) build $($OsInfo.BuildNumber)."
        }
    }
    return [pscustomobject]@{ Compatible = $true; Reason = "Supported Windows 11 build $($OsInfo.BuildNumber)." }
}

function Test-SystemRestoreDisabledError {
    param($ErrorRecord)
    if ($null -eq $ErrorRecord) { return $false }
    $msgs = @($ErrorRecord.Exception.Message)
    if ($ErrorRecord.Exception.InnerException) { $msgs += $ErrorRecord.Exception.InnerException.Message }
    $joined = ($msgs -join ' ')
    $hr = 0
    try { $hr = [int]$ErrorRecord.Exception.HResult } catch { }
    # 0x80070422 (-2147023838) = ERROR_SERVICE_DISABLED; 0x81000203 (-2130705917) = SR not enabled
    if ($hr -in @(-2147023838, -2130705917)) { return $true }
    return ($joined -match 'disabled|enabled devices|0x80070422|0x81000203|\b1058\b')
}

function Test-SystemRestorePolicyBlocked {
    param([string]$PolicyPath = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore')
    if (-not (Test-Path -LiteralPath $PolicyPath)) { return $false }
    try {
        $pol = Get-ItemProperty -LiteralPath $PolicyPath -ErrorAction Stop
        if ($pol.DisableSR -eq 1 -or $pol.DisableConfig -eq 1) { return $true }
    } catch { }
    return $false
}

function Initialize-RestorePointSafety {
    param(
        [Parameter(Mandatory)][string]$Description,
        [string]$LogFile,
        [switch]$NonInteractive,
        [switch]$AutoEnableRestorePoint
    )
    Write-UniversalLog 'Creating System Restore Point before persistent modifications...' 'INFO' $LogFile
    try {
        Checkpoint-Computer -Description $Description -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
        Write-UniversalLog 'System Restore Point created (or verified within 24h cooldown).' 'OK' $LogFile
        return [pscustomobject]@{ Success = $true; Message = 'Restore point ready.' }
    } catch {
        $err = $_
        $msg = $err.Exception.Message
        if (Test-SystemRestoreDisabledError -ErrorRecord $err) {
            if (Test-SystemRestorePolicyBlocked) {
                $polMsg = 'System Restore is disabled by organisation/Group Policy (DisableSR/DisableConfig). Persistent changes cannot proceed safely.'
                Write-UniversalLog "System Restore Point creation failed: $polMsg ($msg)" 'ERROR' $LogFile
                return [pscustomobject]@{ Success = $false; Message = $polMsg }
            }

            $shouldEnable = [bool]$AutoEnableRestorePoint
            if (-not $shouldEnable -and -not $NonInteractive) {
                Write-UniversalLog "System Protection appears disabled on $env:SystemDrive\ ($msg)" 'WARN' $LogFile
                $ans = Read-Host "Enable System Protection on $env:SystemDrive\ and retry restore point creation? (y/N)"
                $shouldEnable = ($ans -match '^(y|yes)$')
            }

            if ($shouldEnable) {
                Write-UniversalLog "System Protection or Volume Shadow Copy appears disabled on $env:SystemDrive\. Enabling required protection..." 'WARN' $LogFile
                try {
                    foreach ($svcName in @('vss', 'swprv')) {
                        $svc = Get-Service -Name $svcName -ErrorAction SilentlyContinue
                        if ($svc -and $svc.StartType -eq 'Disabled') {
                            Set-Service -Name $svcName -StartupType Manual -ErrorAction Stop
                            Write-UniversalLog "Changed prerequisite service '$svcName' startup type from Disabled to Manual." 'INFO' $LogFile
                        }
                    }
                    Enable-ComputerRestore -Drive "$env:SystemDrive\" -ErrorAction Stop
                    Start-Sleep -Seconds 1
                    Checkpoint-Computer -Description $Description -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop
                    Write-UniversalLog "Enabled System Protection on $env:SystemDrive\ and created System Restore Point." 'OK' $LogFile
                    return [pscustomobject]@{ Success = $true; Message = 'System Protection enabled and restore point created.' }
                } catch {
                    $msg = $_.Exception.Message
                }
            }

            $guidance = "$msg To fix manually, search Windows for 'Create a restore point', choose Configure on $env:SystemDrive\, and turn on System protection (ensure Volume Shadow Copy service is Manual, not Disabled)."
            Write-UniversalLog "System Restore Point creation failed: $guidance" 'ERROR' $LogFile
            return [pscustomobject]@{ Success = $false; Message = $guidance }
        }
        Write-UniversalLog "System Restore Point creation failed: $msg" 'ERROR' $LogFile
        return [pscustomobject]@{ Success = $false; Message = $msg }
    }
}

function Get-RegistryEntrySnapshot {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Name
    )
    if (-not (Test-Path -LiteralPath $Path)) {
        return [ordered]@{
            path      = $Path
            name      = $Name
            keyExists = $false
            existed   = $false
            type      = $null
            value     = $null
        }
    }
    try {
        $key = Get-Item -LiteralPath $Path -ErrorAction Stop
        if (@($key.GetValueNames()) -contains $Name) {
            $kind = $key.GetValueKind($Name).ToString()
            $val = $key.GetValue($Name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            if ($kind -eq 'Binary' -and $val -is [byte[]]) {
                $val = @($val | ForEach-Object { [int]$_ })
            }
            return [ordered]@{
                path      = $Path
                name      = $Name
                keyExists = $true
                existed   = $true
                type      = $kind
                value     = $val
            }
        }
    } catch { }
    return [ordered]@{
        path      = $Path
        name      = $Name
        keyExists = $true
        existed   = $false
        type      = $null
        value     = $null
    }
}

function Set-RegistryEntrySafe {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][ValidateSet('String', 'ExpandString', 'DWord', 'QWord', 'Binary', 'MultiString')][string]$Type,
        [Parameter(Mandatory)]$Value
    )
    if (-not (Test-Path -LiteralPath $Path)) {
        [void](New-Item -Path $Path -Force)
    }
    $typed = switch ($Type) {
        'DWord'  { [int]$Value }
        'QWord'  { [long]$Value }
        'Binary' { [byte[]]$Value }
        default  { $Value }
    }
    Set-ItemProperty -LiteralPath $Path -Name $Name -Value $typed -Type $Type -Force
}

Export-ModuleMember -Function Get-UniversalPaths, Write-UniversalLog, Save-UniversalJson, Read-UniversalJson,
    Test-IsElevated, Test-Windows11Compatibility, Test-SystemRestoreDisabledError, Test-SystemRestorePolicyBlocked,
    Initialize-RestorePointSafety, Get-RegistryEntrySnapshot, Set-RegistryEntrySafe
