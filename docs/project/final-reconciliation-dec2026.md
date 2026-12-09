# Final reconciliation and report — December 2026

**Date:** 9 December 2026. **Reconciled at:** `main` @ `35554bb` (updated after `ui-smoke` run 10). **Host:** Linux gVisor, .NET 10.0.404.
No Windows host, tenant, certificate, vault or paid service was available.

This is the last step of the December 2026 master prompt: reconcile the trackers against what is
actually proved, list the owner-run evidence still outstanding, and state plainly what is and is not
verified.

## 1. What was reconciled

| Check | Result |
| --- | --- |
| Requirement count and status counts | 160 rows; the dashboard, release gates, completion ledger, NEXT-SESSION and README state the same eight counts. `TrackerIntegrityTests` fails if they drift. |
| Evidence index | 199 rows in `04-test-evidence.csv`; every `Tested` row is covered by at least one evidence row. |
| Open rows | 11 rows carry an open status and all 11 appear in the completion ledger. |
| Owner exclusions | 5 rows carry `Not-in-scope-by-owner-decision` and are listed as closed, not open. |
| Local test totals | 679 total: 675 pass, 4 Windows-only DPAPI tests skipped (620 desktop + 55 service). |
| Windows evidence | Applies to the commit it was produced from. Run 10 covers `35554bb`; later commits change documents only. |
| Release gates | G1, G2, G3, G8, G9 and G11 pass; G4, G5 and G10 are open; G6 and G7 pass in simulation only; G12 and G13 fail. |
| Stale claims | The dashboard's last-verified date, a stale "670 pass" figure and the retired `Partial` status were corrected during this work. |

## 2. Requirement status, reconciled

| Status | Count | What it means here |
| --- | --- | --- |
| Tested | 108 | A test on this host proves the acceptance criterion; an evidence row names it. |
| Tested-Local | 1 | The local parts are proved; one live step is open (`IDN-02`). |
| Tested-Contract | 2 | Proved against an in-process mock or test host, not a live service (`ARC-05`, `SRV-07`). |
| Simulated | 24 | Modelled behaviour with no live run; each row names its blocker. |
| Implemented | 12 | Build- or document-verified only. |
| Implemented-Pending-Owner-Validation | 4 | Built and shipped; an owner Windows or live run is the only missing proof. |
| Guided-Manual | 4 | Delivered as documented portal steps because no supported API or live account exists. |
| Not-in-scope-by-owner-decision | 5 | Excluded by the owner; not a defect. |
| **Total** | **160** | |

Only the 108 `Tested` rows meet the "done" bar. The other 52 are not done, and the trackers say so.

## 3. What is verified

- **The local suite at HEAD.** 620 desktop tests and 55 service tests pass on this host; 4 DPAPI tests
  are skipped because they need Windows. This covers the assessment engine, scoring, plan building,
  approval rules, the collaboration service, the CLI, the tracker guards and the document guards.
- **The Windows suite at HEAD.** `ui-smoke` run 10 (9 December 2026, `main` @ `35554bb`) passed
  **20 of 20** WPF facts, including the Approvers page (`TE-196`) and the three PowerShell-runner
  facts (`TE-199`); `TE-200` records the run. `ui-smoke` run 9 (6 December 2026, `main` @ `1f93ad0`)
  passed the earlier 16. `ci` run 145 (`fc92702`) and run 151 (`67b5ccb`, 8 December 2026) passed
  the full Windows suite, and run 151 also installed, start-up checked and uninstalled the compiled
  setup. Those results belong to those commits.
- **The installer artifact.** CI built the setup at `67b5ccb` (55,418,616 bytes, SHA-256
  `a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`, artifact `16200512287`) and
  the automated install/launch/uninstall step passed.
- **Dependencies at HEAD.** `dotnet list package --vulnerable --include-transitive` reports no
  vulnerable package in the nine projects.
- **The document and tracker guards.** Links resolve, counts agree, statuses are from the allowed
  vocabulary, and every open row names its missing proof.

## 4. What is not verified

- **Nothing for the WPF pages at HEAD.** Run 10 covers all 20 facts at `35554bb`. The manual
  installer pass and the live tenant rows are still unverified.
- **Any live tenant behaviour.** Graph discovery, mail, Security & Compliance PowerShell, Key Vault,
  AI providers, SQL Server and tenant apply/rollback have run only against mocks, fakes or synthetic
  data. No token was acquired and no tenant was contacted.
- **The manual installer pass.** Installing the captured setup on a clean Windows VM, upgrading over a
  previous version and confirming that settings, keys and history survive has not been done.
- **The PowerShell runner.** It needs Windows PowerShell and was not executed here.
- **A release.** No tag was created, no GitHub release exists, and no build-provenance attestation was
  produced. Code signing is waived by owner decision D-08.
- **The Fabric, lifecycle and audit documents.** They are desk research against Microsoft sources and
  the code, not portal or tenant runs. Nothing in them was executed against a live service.

## 5. Owner-run evidence still outstanding

Eleven rows wait on the owner. Each names the exact run that closes it; the ledger carries the same
list with what is already real.

| Row | Status | The run that closes it |
| --- | --- | --- |
| `IDN-02` | Tested-Local | Assign a user to one of the seven app roles and show its claim at interactive sign-in. |
| `ARC-05` | Tested-Contract | Run discovery once with `PURVIEW_GRAPH_TRANSPORT=sdk` against a disposable tenant and compare it with the REST `pgc snapshot` export. |
| `SRV-07` | Tested-Contract | Sign in with a production identity, build the shared session from it, and run publish → approve on Windows. |
| `DSC-11` | Guided-Manual | Read the Compliance Manager score and the Defender for Cloud Apps connector count in the portal and record them with the date. |
| `DSC-15` | Guided-Manual | Assess existing Purview accounts with the portal checklist and label the result existing account, maintenance and transition planning. |
| `DSC-16` | Guided-Manual | Run the portal checks for Adaptive Protection, Information Barriers, PAM and Data Security Investigations, and file the evidence. |
| `AIA-02` | Guided-Manual | Use Security Copilot in the portal and record the prompts and answers. |
| `DEP-03` | Implemented-Pending-Owner-Validation | Execute apply → verify → rollback against a disposable tenant from a Windows host. |
| `IDN-01` | Implemented-Pending-Owner-Validation | Run a Windows WAM sign-in, or accept the browser fallback, and record the result. |
| `IDN-03` | Implemented-Pending-Owner-Validation | After `IDN-01`, prove the user sign-in and the automation registration share no credential or permission set. |
| `INS-07` | Implemented-Pending-Owner-Validation | Install, upgrade over a previous version, verify the saved settings and tenant survive, then uninstall and confirm the data directory stays. |

Two further owner actions are not requirement rows but block the release gates:

1. ~~One Windows smoke run at HEAD~~ Done on 9 December 2026: run 10 passed 20/20 at `35554bb`.
2. **The manual install, upgrade and uninstall pass** in
   `docs/project/runbooks/release-and-installer-validation.md`, so G10 can close.

## 6. Release gates, reconciled

| Gate | Status | Note |
| --- | --- | --- |
| G1 Clean Release build | Pass | 0 warnings, 0 errors on this host; Windows builds passed at earlier commits. |
| G2 All tests pass | Pass | Local suite green; Windows suites green at `35554bb` (20/20 smoke), `fc92702` and `67b5ccb`. |
| G3 No critical or high security issue | Pass | No vulnerable package at HEAD. |
| G4 Every requirement has reproducible proof | Open | 52 rows are not `Tested`. |
| G5 Entra SSO and tenant-isolated approvals | Open | `SRV-07`, `IDN-01`. |
| G6 Certificate provisioning | Pass, simulated only | No live grant. |
| G7 Production writes cannot bypass the gates | Pass, simulated only | No live apply. |
| G8 Privacy before egress | Pass | Local tests. |
| G9 Failover, dashboards and exports | Pass | Local tests. |
| G10 Installer builds, validates, upgrades and uninstalls | Open | Automated step passed; manual pass absent. |
| G11 Documentation coverage | Pass | Guards pass. |
| G12 Release with SBOM and provenance | Fail | No release or attestation. |
| G13 Live pilot verification | Fail | No tenant. |

**Decision: not releasable.** G5, G12 and G13 fail; G4 and G10 are open.

## 7. What must not be claimed

- Not "all tests pass on Windows at today's HEAD". The smoke facts ran at `35554bb` (run 10); the
  service and the installer ran at `67b5ccb`; the pages before that at `1f93ad0`. Commits after
  `35554bb` change documents only.
- Not "live verified", "tenant tested" or "production ready". No tenant was contacted.
- Not "released". No tag, release or provenance attestation exists.
- Not "installer validated". The automated install passed; the manual upgrade and data-retention pass
  did not run.
- Not "Fabric parity" or "migrated to Fabric". The assessment records gaps and claims no parity.
- Not "Purview is retiring". Only Data Governance and two classic DSPM experiences retire.
- Not "the PowerShell runner works everywhere". Its three facts passed on Windows in run 10
  (`TE-199`); they cannot run on this Linux host.

## 8. Next actions, in order

1. ~~Run `ui-smoke` at HEAD~~ Done on 9 December 2026 (run 10, 20/20 at `35554bb`).
2. Complete the manual install, upgrade and uninstall pass on a clean Windows VM and record it.
3. Run the live tenant evidence: `IDN-01`, `IDN-03`, `IDN-02`, `ARC-05`, `SRV-07`, `DEP-03`.
4. Collect the four guided-manual portal packs: `DSC-11`, `DSC-15`, `DSC-16`, `AIA-02`.
5. Re-run this reconciliation with the new evidence, then ask the owner for the release decision.
