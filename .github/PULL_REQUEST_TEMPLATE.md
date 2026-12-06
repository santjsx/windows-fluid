## Summary

<!-- Briefly describe what this pull request changes and why. -->

## Related Issue

<!-- Link any related issue, e.g. Fixes #12 -->

## Checklist

- [ ] Changes keep existing security protections (Defender, Firewall, Windows Update, VBS/TPM) intact.
- [ ] Any system modification includes exact-state backup and rollback support.
- [ ] Scripts parse cleanly and pass `.\tests\PowerShell\UniversalOptimizer.Tests.ps1`.
- [ ] `.\scripts\build.ps1 -RunTests` passes locally without requiring admin privileges.
- [ ] Documentation (`README.md`, `docs/OPTIMIZATIONS.md` via `.\scripts\generate-docs.ps1`) is updated if needed.
