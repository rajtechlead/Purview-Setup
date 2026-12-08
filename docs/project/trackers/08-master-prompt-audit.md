# Master prompt audit — December 2026

**Work order:** `Guided_Purview_Setup_Completion_Prompt_Dec2026.md` (owner attachment).
**Prompt baseline:** `b2a6bea` (8 Dec 2026). **Audited at:** `main` after the 8 Dec stage-coverage work.
**Host:** Linux gVisor, no Windows, KVM, tenant, certificate or paid service. Actions stay disabled.

## How to use this file

Work the prompt in its own order: audit, plan, implement, verify, reconcile, report. Each open item
below names its evidence and the requirement IDs it touches. Update this file with the evidence when
an item closes; do not mark a row `Tested` for work that ran only against a mock or a static check.

## Checks that already pass (re-verified this session)

| Prompt requirement | Verdict | Evidence |
| --- | --- | --- |
| Product name is exactly `Purview Deployment & Governance Assistant` | Pass | `src/PurviewCopilot.UI/ViewModels/AboutViewModel.cs:11-15`; `Directory.Build.props:6-7`; `AboutViewModelTests` |
| Owner/publisher is Belle-Raja Corp, never the product or executable name | Pass | `installer/PurviewDeploymentGovernanceAssistant.iss:10`; `InstallableDefinitionTests` assert `<Company>` and the publisher define |
| Workflows are manual-only and dormant | Pass | `.github/workflows/{ci,codeql,ui-smoke,cleanup-actions-runs}.yml` declare `on: workflow_dispatch` only |
| No in-app updater, hosted manifest or update polling | Pass | SEC-16 records the owner exclusion; the `UpdateChecker` was removed (NEXT-SESSION, CHANGELOG) |
| CA1416 is a build error, not a suppression | Pass | `Directory.Build.props:17-18`; `PlatformGuardTests` |
| No MSI or portable edition in the tree | Pass | `installer/` holds only the Inno Setup `.iss` and build scripts |
| Dashboard and evidence counts reconciled to 8 Dec HEAD | Pass | `docs/project/trackers/00-dashboard.md` row `Automated tests`; the prompt's "dated 6 Dec" note is stale |

## Open work, in the prompt's priority order

1. **Status vocabulary (largest item).** 160 requirement rows still carry `Unsupported` (9),
   `Blocked` (1) and `Partial` (6). Reclassify them with the prompt's vocabulary and give each one an
   owner-run path. Owner exclusions stay excluded: MSI, portable, auto-updater, mandatory Authenticode,
   WinUI replacement. Files: `01-requirements.csv`, `00-dashboard.md`, `06-roadmap.md`.
   `TrackerIntegrityTests` fixes the current six statuses (`Tested`, `Implemented`, `Simulated`,
   `Partial`, `Unsupported`, `Blocked`), so this step starts by teaching that test and the dashboard
   summary the new vocabulary, then rewrites the rows. The rows to move first, because they are
   environment-only validation: INS-07 (installer binary built, install unverified), DEP-03 (live
   apply/rollback), ARC-05 (SDK parity), SRV-07 (desktop collaboration wiring), IDN-01/02/03
   (interactive SSO and role separation). Genuine owner exclusions stay as they are: SEC-11, SEC-16,
   ARC-01, ARC-02, INS-02.
2. **Named gaps need owner-run paths or tested local alternatives.** DSC-15/16 (governance coverage),
   AIA-02 (Security Copilot), IDN-01 (interactive Entra SSO), IDN-02/03 (role and session separation),
   SRV-07 (desktop collaboration wiring), DSC-11 (unavailable signals), DEP-03 (live apply/rollback),
   ARC-05 (live SDK parity), INS-07 (manual installer validation). Runbooks:
   `docs/project/runbooks/`.
3. **Fabric/OneLake transition assessment (new in scope).** Inventory governance outcomes, map each to
   a verified Fabric/OneLake capability with source URL and date checked, report gaps, licensing,
   permissions, sequencing and approvals. Do not claim one-to-one parity or automate migration.
4. **Microsoft lifecycle alignment.** DSPM classic retirement (end of Jan 2027), Defender for Cloud
   Apps file policies (6 Jan 2027, migrate to Purview DLP/auto-labeling), Data Governance retirement
   (12 Nov 2027, existing accounts and transition planning only), non-Microsoft connected-app
   preview (revised 8 Dec 2026). Each needs source URL, date checked and announced/preview/GA status.
5. **Remaining audits.**
   - PowerShell invocation: `ArgumentList`, fixed script paths, execution policy, input validation,
     bounded output, process-tree kill, cancellation and cleanup.
   - SQLite: lifetime, pooling, WAL/SHM, key lifecycle, plaintext migration, backup/restore and
     uninstall data preservation.
   - Composition root: duplicate stores and resource leaks; no startup network call.
   - Dependencies: direct and transitive vulnerability report.
   - Secrets: no credentials, PII or tenant identifiers in logs, exceptions, generated scripts or AI
     prompts.
   The mailed-approval audit (scopes, token reuse, stage mapping, quorum, self-approval, tenant
   isolation, refusal order) is complete; see the 8 Dec sections in `NEXT-SESSION.md`.

## Rules that stay in force

- Do not enable Actions, dispatch or rerun workflows, publish releases or create tags.
- Do not attempt Windows, QEMU, Wine or Bottles in this host.
- Existing Windows evidence applies only to the commit it was produced from.
- Run `dotnet build PurviewGovernanceCopilot.sln -c Release -p:EnableWindowsTargeting=true` and
  `dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release` before each commit;
  keep the tracker counts in `00-dashboard.md`, `07-release-gates.md` and `NEXT-SESSION.md` in step
  with the real totals.
