# Next session checkpoint

**Date:** 2026-11-28. **Branch:** `main`. **Baseline:** `1ca89cd`.
**State:** buildable, tests green; all work below is committed.

## Completed

- **Product-owner decisions applied.** Product is **Purview Deployment & Governance Assistant**,
  published by Belle-Raja Corp (owner mentions only). Metadata, window title, About, scripts and
  docs were updated.
- **EXE setup replaces MSI/MSIX as the release format.** `installer/PurviewDeploymentGovernanceAssistant.iss`
  defines a per-user install in `%LOCALAPPDATA%\Programs`, Start Menu and optional desktop
  shortcuts, uninstall registration, upgrade preservation and no user-data deletion.
  `installer/build.ps1` publishes and compiles it with Inno Setup 6.3+, optionally signs, and writes
  a SHA-256. CI installs Inno Setup and builds/uploads the setup. **No setup was compiled here**
  because this is Linux; `INS-07` records that blocker.
- **SAF-06 disclaimer/production gate.** Draft disclaimer marked legal review required; versioned
  acknowledgement with user/time; Unknown environment blocks; Production requires confirmation and
  sandbox validation or documented exception; Settings records acknowledgement and audits it;
  `DeploymentGate` enforces it. Six tests.
- **Installer definition tests (4)** cover identity, scope, shortcuts, uninstall, data separation and
  optional signing.
- **Trackers reconciled:** 159 requirements (68 Tested, 44 Implemented, 26 Simulated, 10 Partial,
  10 Unsupported, 1 Blocked); 387 tests / 381 pass / 6 Windows-only skipped; SEC-11, SEC-16 and
  INS-02 are unsupported by owner decision; INS-07 is blocked on a Windows build.
- Verified: zero-warning Release build; 331 desktop passed, 6 skipped; 50 service passed.

- **GOV-01** now has a nine-question onboarding wizard page with a sandbox/recovery gate and four state-machine tests; the WPF page was not rendered on Windows.

## First incomplete task

**Compile and verify the EXE setup on Windows CI.** Run the `ci` workflow on `windows-latest`,
confirm `dist/Purview-Deployment-Governance-Assistant-Setup.exe` is produced, install it on a clean
Windows VM, verify shortcuts/uninstall/data preservation, then record the artifact path and result
and move `INS-07` to Tested. Do not claim this from Linux.

Then resume **MON-05 Audit Insights WPF vertical slice** (unchanged requirements in the previous
checkpoint section of the trackers): import/preview/mapping, streaming, filters, drill-down,
persistence, exports and the specified tests.

## Honest gaps

- Windows EXE setup compile/install is unverified; no artifact exists in `dist/` yet.
- No production Authenticode certificate; unsigned setup may show Unknown Publisher/SmartScreen.
- Disclaimer is a draft pending legal review; UI acknowledgement screen was not rendered on Windows.
- Live tenant, Entra SSO, SQL Server and live restore remain external gates.

## Commands

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet build PurviewGovernanceCopilot.sln -c Release
dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release
dotnet test tests/PurviewCopilot.Service.Tests/PurviewCopilot.Service.Tests.csproj -c Release
```
