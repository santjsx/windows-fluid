<p align="left">
  <img src="assets/branding/logo.svg" alt="Windows Fluid logo" width="44" height="44" />
</p>

# Windows Fluid

A smoother Windows experience, without the guesswork.

Windows Fluid is a lightweight, transparent Windows 11 diagnostics and optimisation application for laptops. It checks your hardware and running processes, explains what may be slowing down your laptop in plain language, lets you review every setting before applying it, and measures before-and-after results.

[Download](https://github.com/santjsx/windows-fluid/releases/latest) · [Documentation](docs/OPTIMIZATIONS.md) · [Report an issue](https://github.com/santjsx/windows-fluid/issues/new/choose)

---

![Windows Fluid Overview screen showing device summary, laptop condition, and live usage](assets/screenshots/overview.png)

## Why Windows Fluid?

Most Windows optimisers apply a collection of generic tweaks without explaining whether they are necessary.

Windows Fluid checks your laptop, identifies possible performance issues, explains what can be improved, and allows you to safely review and undo changes.

## Features

- Understand what is slowing down your laptop with plain-language diagnostics.
- View real-time CPU, memory, storage, graphics, and battery usage.
- Review safe, hardware-aware optimisations with collapsible technical details.
- Compare performance before and after changes using repeatable benchmarks.
- Manage unnecessary startup applications without uninstalling your apps.
- Diagnose graphics stuttering, refresh rates, and flickering.
- Review battery health, capacity wear, and power profiles.
- Undo individual changes, sessions, or everything using original configuration backups.

## Download

Download the latest portable archive from [GitHub Releases](https://github.com/santjsx/windows-fluid/releases/latest):

- **Windows x64 (`WindowsFluid-v1.0.0-win-x64.zip`)** — Verified portable build for Intel and AMD Windows 11 laptops.
- **SHA-256 verification:** Compare your downloaded ZIP against `SHA256SUMS.txt` attached to the release.

*(Windows ARM64 builds are not published yet because ARM64 hardware verification has not been completed.)*

## Getting Started

1. Download `WindowsFluid-v1.0.0-win-x64.zip`.
2. Extract the folder to a location of your choice.
3. Open `WindowsFluid.exe`.
4. Click **Scan my laptop**.
5. Open **Issues** to review detected findings.
6. Open **Optimise**, review each proposed change, and apply what you approve.
7. Restart or sign out if prompted, then compare results in **Performance**.

Windows Fluid runs without administrator permissions by default. Windows UAC elevation is requested only when you apply persistent changes or restore a backup.

## Safety and Privacy

- Original settings are backed up in a transaction manifest before modification.
- A Windows System Restore Point is required before persistent changes are applied.
- Core security features (Microsoft Defender, Windows Firewall, Windows Update, SmartScreen, UAC, Secure Boot, TPM, VBS) remain untouched.
- Changes can be reviewed individually and undone at any time from **Changes & History**.
- All diagnostics and logs stay locally on your laptop by default.
- Measurable improvements depend on your laptop's workload and current configuration; Windows Fluid does not guarantee higher benchmark scores on every device.

## Compatibility

- **Supported & verified:** Windows 11 (x64, build `22000` and newer, tested on Windows 11 `26H2` Build `26300` with Intel hybrid CPU, Intel UHD + NVIDIA RTX 3050 graphics, and NVMe storage).
- **Hardware-adaptive rules (tested via simulation):** Low-RAM HDD configurations (`SysMain` skipped), AMD/iGPU ultrabooks, gaming laptops, and organization-managed devices (policy keys skipped).
- **Untested on physical hardware:** Windows 11 on ARM64 (Snapdragon), external multi-monitor setups, and OEM-specific thermal utilities beyond standard Windows `powercfg` interfaces.
- **Runtime requirements:** Windows 11 with built-in `.NET Framework 4.8` and Windows PowerShell 5.1 (no extra runtime download required).
- **Note on unsigned binaries:** Community release binaries are not Authenticode-signed unless explicitly stated in release notes.

## Screenshots

| Issues & Findings | Optimisation Preview |
|---|---|
| ![Windows Fluid Issues screen](assets/screenshots/issues.png) | ![Windows Fluid Optimisation Preview screen](assets/screenshots/optimisation-preview.png) |

| Before & After Performance | Battery & Heating |
|---|---|
| ![Windows Fluid Performance screen](assets/screenshots/performance.png) | ![Windows Fluid Battery and Heating screen](assets/screenshots/battery.png) |

## Documentation

- [Optimisations Reference](docs/OPTIMIZATIONS.md) — Every profile, registry key, service, and rollback behaviour
- [Architecture](docs/ARCHITECTURE.md) — UI, structured JSON bridge, and safety engine
- [Building from Source](docs/BUILDING.md) — Local build, packaging, and doc generation
- [Troubleshooting](docs/TROUBLESHOOTING.md) — Restore points, MPO flicker testing, and logs

## Build from Source

Requires Windows 11 with built-in Windows PowerShell 5.1 and `.NET Framework 4.8`:

```powershell
git clone https://github.com/santjsx/windows-fluid.git
cd windows-fluid
.\scripts\build.ps1 -Architecture x64 -RunTests
.\dist\WindowsFluid.exe
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for development conventions and requirements for optimisation changes, and [SECURITY.md](SECURITY.md) for vulnerability reporting.

## Licence

Released under the [MIT License](LICENSE).

Windows Fluid is an independent open-source project and is not affiliated with, endorsed by, or sponsored by Microsoft Corporation.
