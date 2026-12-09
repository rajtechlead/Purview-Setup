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

1. ~~Status vocabulary.~~ **Done 8 December 2026.** The 16 `Unsupported`, `Blocked` and `Partial`
   rows now carry `Tested-Local` (IDN-02), `Tested-Contract` (ARC-05, SRV-07), `Guided-Manual`
   (DSC-11, DSC-15, DSC-16, AIA-02), `Implemented-Pending-Owner-Validation` (DEP-03, IDN-01, IDN-03,
   INS-07) and `Not-in-scope-by-owner-decision` (SEC-11, SEC-16, ARC-01, ARC-02, INS-02).
   `TrackerIntegrityTests` enforces the vocabulary and the ledger lists the open rows.
   The owner-run steps are in the requirement rows, `08-completion-ledger.md`, the runbooks and the
   admin guide's "Manual coverage for workloads without a supported API" section.
2. **Named gaps: evidence is now an owner run, not a block.** The steps exist; the next work here is
   to keep them accurate and to record owner runs when the owner returns them.
3. ~~Fabric/OneLake transition assessment.~~ **Done 9 December 2026.**
   [`docs/project/fabric-onelake-transition-assessment.md`](../fabric-onelake-transition-assessment.md)
   maps all sixteen modules to verified Fabric and OneLake capabilities, each with its source URL and
   last-updated date, and states the gaps: Endpoint DLP, Records Management, Data Lifecycle, Insider
   Risk, Communication Compliance and eDiscovery have no verified Fabric equivalent, labels do not
   inherit from Power BI to Fabric, DLP Restrict Access for structured OneLake data is preview, and
   no supported automated migration from classic Data Map was verified. Licensing (Fabric capacity,
   E5 or Purview capacities, pay-as-you-go for DSPM for AI), roles, a ten-step sequence and four
   owner decisions are recorded there. No parity is claimed and nothing was automated.
4. ~~Microsoft lifecycle alignment.~~ **Done 9 December 2026.**
   [`docs/project/microsoft-lifecycle-alignment.md`](../microsoft-lifecycle-alignment.md) records
   each change with its date, effect, replacement, status, source URL and page date: DSPM classic by
   the end of January 2027; Defender for Cloud Apps file policies on **6 January 2027 for SharePoint
   and OneDrive and 30 April 2027 for non-Microsoft workloads** (the earlier note here gave only the
   first date); Data Governance support ends 12 November 2027; the non-Microsoft connected-app
   preview is paused with a new preview on 15 March 2027 and GA on 31 March 2027; the four DSPM
   partner integrations left preview on 7 December 2026 with no replacement; and the
   `Search-UnifiedAuditLog` cmdlet retires on 15 October 2027 in favour of the Graph AuditLogQuery
   API. It also lists what the product must not claim and an owner action list in date order.
5. ~~Remaining audits.~~ **Done 9 December 2026.**
   [`docs/project/remaining-audits-dec2026.md`](../remaining-audits-dec2026.md) covers all five.
   PowerShell: absolute host path, `ArgumentList`, no policy bypass, validated inputs, bounded and
   drained output, timeout, tree kill and cleanup; the cancellation path now observes both stream
   readers. SQLite: one unpooled store, WAL, a DPAPI-protected key that fails closed, a plaintext
   migration with sidecar cleanup, and an installer that never deletes user data; the key file is now
   written to a temporary file and moved into place. Composition root: one store, one `HttpClient`,
   no startup network call. Dependencies: no vulnerable package in nine projects on 9 December 2026.
   Secrets: tokens are stored hashed, scripts read credentials from environment variables, and the
   service bootstrap warning no longer logs the tenant id or the administrator's UPN.
   The mailed-approval audit (scopes, token reuse, stage mapping, quorum, self-approval, tenant
   isolation, refusal order) was already complete; see the 8 Dec sections in `NEXT-SESSION.md`.

6. ~~Final reconcile and report.~~ **Done 9 December 2026.**
   [`docs/project/final-reconciliation-dec2026.md`](../final-reconciliation-dec2026.md) reconciles
   all 160 rows and the 197 evidence rows against the eight counts, records that the Windows evidence
   belongs to `1f93ad0`, `fc92702` and `67b5ccb` and not to HEAD, lists the 11 owner-run rows and the
   two extra owner actions (one Windows smoke run at HEAD and the manual installer pass), and states
   plainly what is and is not verified. The decision is unchanged: not releasable.

## Rules that stay in force

- Do not enable Actions, dispatch or rerun workflows, publish releases or create tags.
- Do not attempt Windows, QEMU, Wine or Bottles in this host.
- Existing Windows evidence applies only to the commit it was produced from.
- Run `dotnet build PurviewGovernanceCopilot.sln -c Release -p:EnableWindowsTargeting=true` and
  `dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release` before each commit;
  keep the tracker counts in `00-dashboard.md`, `07-release-gates.md` and `NEXT-SESSION.md` in step
  with the real totals.
