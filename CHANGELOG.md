# Changelog

All notable changes to Windows Fluid will be documented in this file.

## [1.0.0] - 2026-12-06

### Added
- Native Windows 11 WPF desktop interface (`WindowsFluid.exe`) with Dark, Light, and Follow-Windows theming.
- Single collapsible navigation sidebar with Overview, Issues, Optimise, Performance, Startup & Apps, Battery & Heating, Graphics & Display, Changes & History, Settings, Restore, and Help.
- VSync-smoothed `SmoothScrollViewer` with precision-touchpad detection and pixel-unit virtualised process lists.
- Hardware-aware PowerShell engine (`engine/`) supporting device tier classification, compatibility checks, System Restore Point gating, and multi-scope rollback (`Baseline`, `Latest`, `Session`, `Category`, `Entry`).
- Automated test suite (`tests/PowerShell/UniversalOptimizer.Tests.ps1`) and portable release packaging (`scripts/package.ps1`).
