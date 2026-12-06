# Security Policy

## Supported Versions

| Version | Supported |
|---|---|
| `v1.0.x` | Yes |

## Reporting a Vulnerability

Please do not open a public GitHub issue for security vulnerabilities.

Use GitHub's private vulnerability reporting on this repository (`Security -> Advisories -> Report a vulnerability`). We aim to acknowledge reports within 72 hours and provide a fix or mitigation plan once confirmed.

## Security Architecture

Because Windows Fluid modifies Windows configuration settings when requested by the user, the following protections are built into the codebase:

- **Least Privilege by Default:** `WindowsFluid.exe` runs as a standard user (`asInvoker`). Windows UAC elevation is requested only when applying persistent optimisations or restoring system backups.
- **No Arbitrary Script Execution:** The UI invokes only validated local script names (`Audit.ps1`, `Diagnostics.ps1`, `Benchmark.ps1`, `Optimize.ps1`, `Restore.ps1`) with allow-listed profile IDs, rollback scopes, and strict character-validated setting IDs.
- **Restore Point & Transaction Backups:** `Optimize.ps1` attempts to create a Windows System Restore Point before any persistent write and aborts if creation fails. Every modified registry value, service startup state, scheduled task, and power setting is backed up in `engine/backups/<sessionId>/manifest.json` before changes are written.
- **Local-Only Diagnostics:** System reports and logs remain on the user's laptop. Exported reports redact the local Windows username and device name.
- **No Remote Script Downloads:** Windows Fluid never downloads or executes remote PowerShell scripts.
