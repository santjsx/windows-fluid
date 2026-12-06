<#
.SYNOPSIS
    Builds WindowsFluid.exe from src/WindowsFluid.App without requiring Visual Studio or external SDKs.
.DESCRIPTION
    Reads version.json as the single authoritative version source, verifies AssemblyInfo.cs version sync,
    compiles WindowsFluid.exe into dist/, runs --verify smoke test, and optionally runs the PowerShell test suite.
#>
[CmdletBinding()]
param(
    [ValidateSet('x64', 'anycpu')]
    [string]$Architecture = 'x64',

    [switch]$RunTests,
    [switch]$SkipVerify
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$appDir   = Join-Path $repoRoot 'src\WindowsFluid.App'
$distDir  = Join-Path $repoRoot 'dist'
$outExe   = Join-Path $distDir 'WindowsFluid.exe'

$verObj = Get-Content -LiteralPath (Join-Path $repoRoot 'version.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$ver = [string]$verObj.version
if ($ver -notmatch '^\d+\.\d+\.\d+$') {
    throw "Invalid version in version.json: '$ver'"
}

# Keep AssemblyInfo.cs synchronized with version.json
$asmPath = Join-Path $appDir 'Properties\AssemblyInfo.cs'
$asmText = @"
using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("Windows Fluid")]
[assembly: AssemblyDescription("Lightweight Windows 11 laptop diagnostics and performance optimiser")]
[assembly: AssemblyProduct("Windows Fluid")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Windows Fluid Contributors")]
[assembly: ComVisible(false)]
[assembly: AssemblyVersion("$ver.0")]
[assembly: AssemblyFileVersion("$ver.0")]
[assembly: AssemblyInformationalVersion("$ver")]
"@
[IO.File]::WriteAllText($asmPath, $asmText, (New-Object Text.UTF8Encoding($false)))

$fx = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
$csc = Join-Path $fx 'csc.exe'
$wpf = Join-Path $fx 'WPF'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "C# compiler not found at $csc. Windows .NET Framework 4.8 runtime is required."
}

if (-not (Test-Path -LiteralPath $distDir)) {
    [void][IO.Directory]::CreateDirectory($distDir)
}

$csFiles = @(Get-ChildItem -LiteralPath $appDir -Filter '*.cs' -Recurse | Select-Object -ExpandProperty FullName)
$manifest = Join-Path $appDir 'App.manifest'

$cscArgs = @(
    '/nologo',
    '/optimize+',
    "/platform:$Architecture",
    '/target:winexe',
    "/win32manifest:$manifest",
    "/out:$outExe",
    "/r:$wpf\PresentationFramework.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll",
    '/r:System.Xaml.dll',
    '/r:System.Web.Extensions.dll',
    '/r:System.Management.dll',
    '/r:System.Windows.Forms.dll'
) + $csFiles

Write-Host "Building Windows Fluid v$ver ($Architecture) from $($csFiles.Count) source files..." -ForegroundColor Cyan
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE."
}
Write-Host "Built: $outExe" -ForegroundColor Green

if (-not $SkipVerify) {
    $vProc = Start-Process -FilePath $outExe -ArgumentList '--verify' -Wait -PassThru -WindowStyle Hidden
    if ($vProc.ExitCode -ne 0) {
        throw "WindowsFluid.exe --verify failed with exit code $($vProc.ExitCode)."
    }
    $verifyLog = Join-Path $distDir 'logs\ui_verify.txt'
    if (Test-Path -LiteralPath $verifyLog) {
        Write-Host (Get-Content -LiteralPath $verifyLog -Raw).Trim() -ForegroundColor Green
        Remove-Item -LiteralPath (Join-Path $distDir 'logs') -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if ($RunTests) {
    $testScript = Join-Path $repoRoot 'tests\PowerShell\UniversalOptimizer.Tests.ps1'
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $testScript
    if ($LASTEXITCODE -ne 0) {
        throw "PowerShell test suite failed with exit code $LASTEXITCODE."
    }
}
