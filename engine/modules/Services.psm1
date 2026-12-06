# Services.psm1 — Background startup, scheduled task, and service classification engine.
Set-StrictMode -Version Latest

function Get-BackgroundAuditClassification {
    param([Parameter(Mandatory)]$SystemProfile)

    $classifiedStartup = @()
    foreach ($item in $SystemProfile.Software.StartupItems) {
        $n = [string]$item.Name
        $c = [string]$item.Command
        $cls = if ($n -match 'SecurityHealth|Defender|RtkAud|Realtek|Intel|AMD|NVIDIA|Synaptics|ELAN|Touchpad|Bluetooth|Surface|Lenovo|Dell|HP|ASUS|MSI') {
            'Essential'
        } elseif ($n -match 'EdgeAutoLaunch|ChromeAutoLaunch|Updater|OneDrive') {
            'PotentiallyUnnecessary'
        } elseif ($n -match 'Spotify|Discord|Steam|Epic|FDM|PastePaw|Gemini|Raycast') {
            'Optional'
        } else {
            'RequiresManualApproval'
        }
        $classifiedStartup += [pscustomobject]@{ Name = $n; Command = $c; Classification = $cls }
    }

    $classifiedTasks = @()
    foreach ($t in $SystemProfile.Software.NonMsTasks) {
        $full = "$($t.TaskPath)$($t.TaskName)"
        $cls = if ($full -match 'SoftLanding|GoogleUserPEH|Updater|SelfUpdate') {
            'PotentiallyUnnecessary'
        } elseif ($full -match 'NvDriver|NVIDIA|Intel|AMD|Lenovo|Dell|HP|ASUS|MSI|CreateExplorerShellUnelevatedTask') {
            'RecommendedToKeep'
        } else {
            'RequiresManualApproval'
        }
        $classifiedTasks += [pscustomobject]@{ Task = $full; State = $t.State; Classification = $cls }
    }

    return [pscustomobject]@{
        StartupItems   = $classifiedStartup
        ScheduledTasks = $classifiedTasks
    }
}

function Set-ServiceStateSafe {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][ValidateSet('Automatic', 'Manual', 'Disabled')][string]$StartupType,
        [ValidateSet('Running', 'Stopped', 'Ignore')][string]$TargetState = 'Ignore',
        [string]$LogFile
    )
    $svc = Get-Service -Name $Name -ErrorAction SilentlyContinue
    if (-not $svc) {
        Write-UniversalLog "Service '$Name' not found; skipped." 'SKIP' $LogFile
        return
    }
    Set-Service -Name $Name -StartupType $StartupType
    if ($TargetState -eq 'Running' -and $svc.Status -ne 'Running') {
        Start-Service -Name $Name
    } elseif ($TargetState -eq 'Stopped' -and $svc.Status -eq 'Running') {
        Stop-Service -Name $Name -Force
    }
    Write-UniversalLog "Service $Name -> StartupType=$StartupType, TargetState=$TargetState" 'OK' $LogFile
}

Export-ModuleMember -Function Get-BackgroundAuditClassification, Set-ServiceStateSafe
