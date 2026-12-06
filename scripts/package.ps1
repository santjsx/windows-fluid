<#
.SYNOPSIS
    Creates a clean, distribution-ready portable ZIP package and SHA256SUMS.txt.
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'anycpu')]
    [string]$Architecture = 'x64',

    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$distDir  = Join-Path $repoRoot 'dist'
$ver = ([string](Get-Content -LiteralPath (Join-Path $repoRoot 'version.json') -Raw | ConvertFrom-Json).version)

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot 'build.ps1') -Architecture $Architecture -RunTests
}

$exePath = Join-Path $distDir 'WindowsFluid.exe'
if (-not (Test-Path -LiteralPath $exePath)) {
    throw "Built binary not found: $exePath"
}

$pkgName = "WindowsFluid-v$ver-win-$Architecture"
$stageDir = Join-Path $distDir $pkgName
$zipPath = Join-Path $distDir "$pkgName.zip"

if (Test-Path -LiteralPath $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
[void][IO.Directory]::CreateDirectory($stageDir)

# Copy binary, docs, license, and clean engine (explicitly excluding runtime logs/backups/reports)
Copy-Item -LiteralPath $exePath -Destination (Join-Path $stageDir 'WindowsFluid.exe') -Force
Copy-Item -LiteralPath (Join-Path $repoRoot 'README.md') -Destination (Join-Path $stageDir 'README.md') -Force
Copy-Item -LiteralPath (Join-Path $repoRoot 'LICENSE') -Destination (Join-Path $stageDir 'LICENSE') -Force

$stageEngine = Join-Path $stageDir 'engine'
[void][IO.Directory]::CreateDirectory($stageEngine)
Copy-Item -Path (Join-Path $repoRoot 'engine\*.ps1') -Destination $stageEngine -Force
Copy-Item -Path (Join-Path $repoRoot 'engine\modules') -Destination (Join-Path $stageEngine 'modules') -Recurse -Force
Copy-Item -Path (Join-Path $repoRoot 'engine\profiles') -Destination (Join-Path $stageEngine 'profiles') -Recurse -Force

# Scan staged text files for accidental secrets or developer local paths
$scanMatches = @(Get-ChildItem -LiteralPath $stageDir -Recurse -File | Where-Object { $_.Extension -in @('.ps1', '.psm1', '.json', '.md') } |
    Select-String -Pattern 'ghp_|gho_|github_pat_|BEGIN RSA PRIVATE|BEGIN OPENSSH PRIVATE|C:\\Users\\' -ErrorAction SilentlyContinue)
if ($scanMatches.Count -gt 0) {
    throw "Packaging aborted: sensitive pattern detected in staged files ($($scanMatches[0].Path):$($scanMatches[0].LineNumber))."
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $zipPath, [IO.Compression.CompressionLevel]::Optimal, $false)
Remove-Item -LiteralPath $stageDir -Recurse -Force

# Generate SHA256SUMS.txt across all release ZIPs in dist/
$sumLines = @(Get-ChildItem -LiteralPath $distDir -Filter 'WindowsFluid-*.zip' | Sort-Object Name | ForEach-Object {
    $h = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $($_.Name)"
})
$sumPath = Join-Path $distDir 'SHA256SUMS.txt'
[IO.File]::WriteAllText($sumPath, ($sumLines -join "`n") + "`n", (New-Object Text.UTF8Encoding($false)))

Write-Host "Package ready : $zipPath" -ForegroundColor Green
Write-Host "Checksums     : $sumPath" -ForegroundColor Green
