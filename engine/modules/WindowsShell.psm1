# WindowsShell.psm1 — macOS-inspired native Windows 11 fluidity & shell diagnostics.
Set-StrictMode -Version Latest

function Initialize-ShellNativeApi {
    if (-not ('UniversalShellNative' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class UniversalShellNative {
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam,
        uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
}
'@
    }
}

function Invoke-UniversalUiRefresh {
    param([bool]$DragFullWindows = $true)
    Initialize-ShellNativeApi
    [void][UniversalShellNative]::SystemParametersInfo(0x0025, $(if ($DragFullWindows) { 1 } else { 0 }), [IntPtr]::Zero, 0x03)
    $res = [UIntPtr]::Zero
    [void][UniversalShellNative]::SendMessageTimeout([IntPtr]0xFFFF, 0x001A, [UIntPtr]::Zero, 'Environment', 0x0002, 1000, [ref]$res)
    [void][UniversalShellNative]::SendMessageTimeout([IntPtr]0xFFFF, 0x001A, [UIntPtr]::Zero, 'Control Panel\Desktop', 0x0002, 1000, [ref]$res)
}

function Get-ShellDiagnostics {
    $shellApproved = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Approved' -ErrorAction SilentlyContinue
    $thirdPartyExt = @()
    if ($shellApproved) {
        foreach ($p in $shellApproved.PSObject.Properties) {
            if ($p.Name -notlike 'PS*' -and $p.Value -notmatch 'Microsoft|Windows|WebCheck|Subscription|Shell extensions|DLNA|EPP|contact|group_wab') {
                $thirdPartyExt += [ordered]@{ clsid = $p.Name; name = [string]$p.Value }
            }
        }
    }

    $uiKeys = @(
        @('HKCU:\Control Panel\Desktop', 'DragFullWindows'),
        @('HKCU:\Control Panel\Desktop', 'MenuShowDelay'),
        @('HKCU:\Control Panel\Desktop', 'FontSmoothing'),
        @('HKCU:\Control Panel\Desktop', 'FontSmoothingType'),
        @('HKCU:\Control Panel\Desktop\WindowMetrics', 'MinAnimate'),
        @('HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced', 'TaskbarAnimations'),
        @('HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize', 'EnableTransparency')
    )
    $ui = @()
    foreach ($k in $uiKeys) { $ui += Get-RegistryEntrySnapshot -Path $k[0] -Name $k[1] }

    return [pscustomobject]@{
        UiSettings                = $ui
        ThirdPartyShellExtensions = $thirdPartyExt
    }
}

Export-ModuleMember -Function Invoke-UniversalUiRefresh, Get-ShellDiagnostics
