# Network.psm1 — Read-only network adapter, DNS latency, and power-management diagnostics.
Set-StrictMode -Version Latest

function Get-NetworkDiagnostics {
    $adapters = @(Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' } | Select-Object Name, InterfaceDescription, LinkSpeed, MacAddress)
    $dnsServers = @(Get-DnsClientServerAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object { $_.ServerAddresses.Count -gt 0 } | ForEach-Object {
        [ordered]@{ interface = $_.InterfaceAlias; servers = @($_.ServerAddresses) }
    })

    $dnsMs = $null
    try {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        [void][System.Net.Dns]::GetHostAddresses('www.microsoft.com')
        $sw.Stop()
        $dnsMs = [math]::Round($sw.Elapsed.TotalMilliseconds, 1)
    } catch { $dnsMs = $null }

    $vpnAdapters = @(Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.InterfaceDescription -match 'VPN|WireGuard|Tailscale|OpenVPN|TAP|Proton|Cisco|GlobalProtect' } | Select-Object Name, Status)

    return [pscustomobject]@{
        ActiveAdapters  = $adapters
        DnsServers      = $dnsServers
        DnsResolutionMs = $dnsMs
        VpnAdapters     = $vpnAdapters
    }
}

Export-ModuleMember -Function Get-NetworkDiagnostics
