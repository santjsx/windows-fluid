# Changelog

All notable changes to Windows Fluid will be documented in this file.

## [1.0.1] - 2026-12-06

### Fixed
- Automatically enable System Protection on the OS drive and restore disabled `vss` / `swprv` service startup types to `Manual` when creating a safety Restore Point from the GUI (`-AutoEnableRestorePoint`), while continuing to block bypasses when Group Policy (`DisableSR` / `DisableConfig`) forbids System Restore.
- Surface the underlying `[ERROR]` log reason directly in the UI when an elevated `Optimize.ps1` or `Restore.ps1` run fails.

### Maintenance
- Updated GitHub Actions workflows (`actions/checkout` `v7.0.1`, `softprops/action-gh-release` `v3.0.5`) and verified per-directory `PSScriptAnalyzer` checks in CI.

## [1.0.0] - 2026-12-06

### Added
- Native Windows 11 WPF desktop interface (`WindowsFluid.exe`) with Dark, Light, and Follow-Windows theming.
- Single collapsible navigation sidebar with Overview, Issues, Optimise, Performance, Startup & Apps, Battery & Heating, Graphics & Display, Changes & History, Settings, Restore, and Help.
- VSync-smoothed `SmoothScrollViewer` with precision-touchpad detection and pixel-unit virtualised process lists.
- Hardware-aware PowerShell engine (`engine/`) supporting device tier classification, compatibility checks, System Restore Point gating, and multi-scope rollback (`Baseline`, `Latest`, `Session`, `Category`, `Entry`).
- Automated test suite (`tests/PowerShell/UniversalOptimizer.Tests.ps1`) and portable release packaging (`scripts/package.ps1`).
