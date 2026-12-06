# Contributing to Windows Fluid

Thank you for helping improve Windows Fluid. Please read these guidelines before opening a pull request.

## Local Development Setup

1. Clone the repository:
   ```powershell
   git clone https://github.com/santjsx/windows-fluid.git
   cd windows-fluid
   ```
2. Requirements:
   - Windows 11 (x64)
   - Windows PowerShell 5.1 and .NET Framework 4.8 (both included with Windows 11; no external SDK or NuGet restore required)
3. Build and run all tests (no administrator access required):
   ```powershell
   .\scripts\build.ps1 -RunTests
   ```

## Conventions

- **Language & Tone:** Use clear, everyday Indian/British English (`optimise`, `optimisation`, `behaviour`, `colour`) in user-facing UI and docs. Avoid exaggerated claims or promotional phrasing.
- **Commits:** Use concise Conventional Commits (`feat:`, `fix:`, `perf:`, `refactor:`, `docs:`, `ci:`, `test:`).
- **Formatting:** Follow `.editorconfig` and `.gitattributes` (UTF-8, CRLF for `.cs`/`.ps1`/`.psm1`, LF for `.md`/`.yml`).

## Requirements for Optimisation Changes

Any pull request that adds or modifies an optimisation must:

1. Identify the specific performance, responsiveness, or thermal problem it solves.
2. Provide a reliable Microsoft, Intel, AMD, NVIDIA, or Qualcomm technical reference.
3. Specify supported Windows 11 builds and hardware conditions (skip unsupported hardware gracefully).
4. Document expected benefits and possible drawbacks.
5. Capture exact pre-change state in the transaction manifest and implement complete rollback in `engine/modules/Backup.psm1` and `engine/Restore.ps1`.
6. Include automated unit/compatibility tests in `tests/PowerShell/UniversalOptimizer.Tests.ps1`.
7. Regenerate `docs/OPTIMIZATIONS.md` using `.\scripts\generate-docs.ps1`.

Pull requests that disable core Windows security features (Defender, Firewall, Windows Update, VBS, TPM, SmartScreen, UAC) or add unverified placebo registry tweaks will not be accepted.
