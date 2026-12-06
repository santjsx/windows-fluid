# Architecture

Windows Fluid separates presentation and live telemetry from persistent system configuration changes.

## Layers

1. **Desktop UI (`src/WindowsFluid.App/`)**
   - Built on C# and .NET Framework 4.8 WPF with `PerMonitorV2` DPI awareness (`App.manifest`).
   - Uses lightweight Win32 APIs (`GetSystemTimes`, `GlobalMemoryStatusEx`, `GetSystemPowerStatus`, `GetProcessIoCounters`) in `NativeTelemetryService.cs` for real-time monitoring without loading `perflib` counter providers or running background services.
   - Live sampling automatically pauses when the window is minimised or when neither `Overview` nor `Performance` is visible.

2. **Structured Bridge (`EngineBridgeService.cs`)**
   - Reads JSON outputs produced by the engine (`engine/reports/`, `engine/profiles/`, `engine/backups/`).
   - Executes read-only scripts (`Audit.ps1`, `Diagnostics.ps1`, `Benchmark.ps1`) without elevation.
   - Requests UAC elevation (`runas`) only for persistent `Optimize.ps1` and `Restore.ps1` calls with validated profile IDs, rule IDs, and rollback scopes.

3. **Optimisation & Rollback Engine (`engine/`)**
   - `HardwareDetection.psm1` detects OS build, architecture, organization/MDM management (`dsregcmd`, `PartOfDomain`, active UPN enrollments), CPU, GPU, displays/refresh rates, RAM, NVMe/SATA/HDD/eMMC storage, battery capacity (`powercfg /batteryreport /xml`), and power schemes.
   - `Compatibility.psm1` filters profile rules against detected hardware and OS constraints.
   - `Safety.psm1` and `Backup.psm1` gate persistent changes on System Restore Point creation and write verified timestamped transaction manifests (`engine/backups/<sessionId>/manifest.json`) while preserving `baseline.json` across repeated runs.
