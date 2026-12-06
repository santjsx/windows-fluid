# Implemented Optimisations Reference

> Generated directly from `engine/profiles/*.json` using `scripts/generate-docs.ps1`.

Every optimisation in Windows Fluid is backed up with its exact previous value, type, and existence state before modification, and can be reversed individually, by category, by session, or to the original pre-optimisation baseline.

## Power Profiles

| Profile | ID | CPU Min (AC / DC) | CPU Max (AC / DC) | PCIe ASPM (AC / DC) | Purpose |
|---|---|---|---|---|---|
| **Smart Balanced** | `balanced` | 5% / 5% | 100% / 100% | 1 / 2 | Default adaptive profile: macOS-like native animations, dynamic CPU scaling, hybrid GPU ASPM efficiency, and safe background noise reduction. |
| **Maximum Responsiveness** | `responsiveness` | 15% / 5% | 100% / 100% | 0 / 2 | AC-oriented responsiveness profile: fast CPU ramp without 100% floor lock, ASPM off on AC for zero PCIe wake delay, and full fluid animations. |
| **Battery Efficiency** | `battery` | 5% / 5% | 100% / 85% | 2 / 2 | Mobile battery & quiet thermals: aggressive PCIe ASPM, 85% DC CPU ceiling, reduced iGPU blur passes, while keeping smooth core animations. |
| **Low-Spec Optimization** | `low-spec` | 5% / 5% | 100% / 100% | 1 / 2 | Tailored for 4-8 GB RAM, Celeron/Pentium/4-core, or HDD/eMMC laptops: reduces shader/blur contention while preserving crisp ClearType and clean UI. |
| **Gaming & Heavy Workloads** | `gaming` | 10% / 5% | 100% / 100% | 0 / 2 | Consistent frame pacing and hybrid GPU stability on AC without thermal lock (10% CPU floor, ASPM off on AC, full animations and ClearType preserved). |

## Registry & Service Modifications (`balanced` Baseline)

| ID | Category | Safety | Setting / Target | Value | Restart | Description |
|---|---|---|---|---|---|---|
| `ui.dragFull` | UI | SafeToOptimize | `HKCU:\Control Panel\Desktop\DragFullWindows` | `1` (String) | Sign-out recommended | Show full window contents while dragging |
| `ui.menuDelay` | UI | SafeToOptimize | `HKCU:\Control Panel\Desktop\MenuShowDelay` | `100` (String) | Sign-out recommended | Conservative 100 ms menu delay |
| `ui.fontSmooth` | UI | SafeToOptimize | `HKCU:\Control Panel\Desktop\FontSmoothing` | `2` (String) | None | Preserve font smoothing |
| `ui.clearType` | UI | SafeToOptimize | `HKCU:\Control Panel\Desktop\FontSmoothingType` | `2` (DWord) | None | Preserve ClearType |
| `ui.minAnimate` | UI | SafeToOptimize | `HKCU:\Control Panel\Desktop\WindowMetrics\MinAnimate` | `1` (String) | Sign-out recommended | Preserve window minimize/maximize animations |
| `ui.visualFx` | UI | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects\VisualFXSetting` | `3` (DWord) | Sign-out recommended | Custom visual effects preserving animations and shadows |
| `ui.taskbarAnim` | UI | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\TaskbarAnimations` | `1` (DWord) | Sign-out recommended | Preserve taskbar animations |
| `ui.listviewAlpha` | UI | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ListviewAlphaSelect` | `1` (DWord) | Sign-out recommended | Translucent Explorer selection rectangle |
| `ui.listviewShadow` | UI | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ListviewShadow` | `1` (DWord) | Sign-out recommended | Desktop icon label drop shadows |
| `ui.transparency` | UI | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` | `1` (DWord) | None | Preserve Mica/Acrylic transparency |
| `shell.syncBanner` | WindowsShell | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced\ShowSyncProviderNotifications` | `0` (DWord) | None | Disable promotional sync provider banners in File Explorer |
| `bg.cdmAllowed` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\ContentDeliveryAllowed` | `0` (DWord) | None | Disable consumer promotional content delivery |
| `bg.oemApps` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\OemPreInstalledAppsEnabled` | `0` (DWord) | None | Disable OEM promotional app suggestions |
| `bg.preApps` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\PreInstalledAppsEnabled` | `0` (DWord) | None | Disable pre-installed consumer suggestions |
| `bg.preAppsEver` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\PreInstalledAppsEverEnabled` | `0` (DWord) | None | Prevent consumer app suggestion re-enable |
| `bg.silentApps` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SilentInstalledAppsEnabled` | `0` (DWord) | None | Prevent silent promotional app installs |
| `bg.softLanding` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SoftLandingEnabled` | `0` (DWord) | None | Disable Windows feature tip popups |
| `bg.startSugg` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\SystemPaneSuggestionsEnabled` | `0` (DWord) | None | Disable Start suggestions |
| `bg.lockRot` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\RotatingLockScreenEnabled` | `0` (DWord) | None | Disable Spotlight lock screen rotation |
| `bg.lockOverlay` | Background | SafeToOptimize | `HKCU:\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\RotatingLockScreenOverlayEnabled` | `0` (DWord) | None | Disable Spotlight lock screen overlay tips |
| `svc.sysmain` | Services | SafeToOptimize | Service `SysMain` | Automatic / Running | None | Enable predictive app preloading (skipped automatically on low-RAM HDD) |

## Conditional Modifications (Never Pre-Selected)

Conditional items run **only** when `-IncludeConditional` / `-StartupOptimization` is selected and explicitly confirmed:

- **Scheduled Tasks (`\SoftLanding\*`):** Disable SoftLanding promotional suggestion tasks *(Classification: PotentiallyUnnecessary, Rollback: re-enabled to original state)*
- **Scheduled Tasks (`\GoogleUserPEH\*`):** Disable Google Platform Experience Helper telemetry/unlock tasks *(Classification: PotentiallyUnnecessary, Rollback: re-enabled to original state)*
- **Startup Run Keys (`^MicrosoftEdgeAutoLaunch_`):** Remove Edge auto-launch at sign-in *(Classification: PotentiallyUnnecessary, Rollback: exact command value restored)*
- **Startup Run Keys (`^GoogleChromeAutoLaunch_`):** Remove Chrome auto-launch at sign-in *(Classification: PotentiallyUnnecessary, Rollback: exact command value restored)*

## Optional Graphics Troubleshooting (Explicit Action Only)

- **Multi-Plane Overlay (`HKLM:\SOFTWARE\Microsoft\Windows\Dwm\OverlayTestMode = 5`):** Never modified during normal optimisation. Available solely via Graphics & Display troubleshooting if reproducible flickering occurs. Requires restart and can be reverted via `RestoreMPO` or `Restore.ps1`.

## Protected Components (Never Modified)

- Microsoft Defender, Windows Firewall, Windows Update, SmartScreen, UAC, Secure Boot, TPM, BitLocker, VBS/Memory Integrity, Pagefile, Memory Compression, SSD TRIM, IPv6, TCP autotuning, HPET/BCD timers, and GPU TDR.
