# Building from Source

Windows Fluid compiles cleanly using the `.NET Framework 4.8` C# compiler included with Windows 11. Visual Studio and external NuGet packages are not required.

## Prerequisites

- Windows 11 (or Windows 10 for building/testing)
- Windows PowerShell 5.1 (`powershell.exe`)
- `.NET Framework 4.8` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`, pre-installed on Windows 11)

## Build & Test

Run from the repository root (no administrator privileges needed):

```powershell
.\scripts\build.ps1 -Architecture x64 -RunTests
```

This command:

1. Synchronises `src\WindowsFluid.App\Properties\AssemblyInfo.cs` with `version.json`.
2. Compiles `dist\WindowsFluid.exe`.
3. Runs `WindowsFluid.exe --verify` to verify view initialisation and theme switching.
4. Executes `tests\PowerShell\UniversalOptimizer.Tests.ps1`.

## Create a Portable Release Package

```powershell
.\scripts\package.ps1 -Architecture x64
```

This produces `dist\WindowsFluid-v1.0.0-win-x64.zip` and `dist\SHA256SUMS.txt`.

## Regenerate Optimisation Documentation

```powershell
.\scripts\generate-docs.ps1
```
