# Troubleshooting

## System Restore Point creation failed

Windows Fluid requires a System Restore Point before making persistent changes.

- If System Protection is turned off on `C:`, Windows Fluid offers to enable it interactively, or you can enable it in an elevated PowerShell window:
  ```powershell
  Enable-ComputerRestore -Drive "C:\"
  ```
- If a restore point was already created within the last 24 hours, Windows skips creating a second one by default (`SystemRestorePointCreationFrequency`).

## Screen flickering or video stutter

1. Open **Graphics & Display** in Windows Fluid.
2. Click **Screen flickers sometimes** to run graphics diagnostics.
3. Only if flickering is reproducible, click **Test disabling MPO (flicker fix)** and restart your laptop. You can click **Restore default MPO** or use **Changes & History** to revert anytime.

## Changes didn't update window or taskbar animations immediately

Sign out and sign back in (or restart your laptop) so Windows Explorer and Desktop Window Manager reload `WindowMetrics` and `TaskbarAnimations`.

## Administrator permission declined

If you click **No** on the Windows UAC prompt when applying optimisations or rolling back, Windows Fluid cancels the operation cleanly without modifying your laptop.

## Logs and recovery

- UI error logs: `engine\logs\ui_errors.log`
- Engine logs: `engine\logs\optimize_*.log`, `engine\logs\restore_*.log`
- Full rollback from elevated PowerShell:
  ```powershell
  powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\engine\Restore.ps1" -Scope Baseline
  ```
