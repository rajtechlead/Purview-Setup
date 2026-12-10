# 00 — Project dashboard

The single status source of truth for Purview Deployment & Governance Assistant. Every other document links
here; no requirement count or status is duplicated elsewhere. Last verified **9 December 2026**.
The [final reconcile and report](../final-reconciliation-dec2026.md) states what is proved, what the
owner must still run, and what must not be claimed.

| Field | Value |
| --- | --- |
| Version | 1.0.0 |
| Production target | .NET 10 LTS (supported to 2028-11-14) |
| Branch state | `main` |
| Requirements tracked | 157 (135 migrated, 22 added for the current master, adopted review capability and 28 November product-owner decisions) |
| Automated tests | 665 total: 662 pass, 3 Windows-only DPAPI tests skipped on non-Windows hosts (plus 22 Windows-only WPF smoke tests: 20 passed on Windows in ui-smoke run 10 on 2026-12-09 at `main` @ `35554bb`, including the Approvers page and the three PowerShell-runner facts; run 9 passed the earlier 16 at `1f93ad0`; ci run 145 also ran the full Windows suite green at that revision (587/587 desktop, 55/55 service, 16/16 smoke) and completed the Trivy scan and artifact uploads; ci run 151 (2026-12-08, `main` @ `67b5ccb`) repeated that at 602/602 desktop, 55/55 service and 16/16 smoke and passed the new installer install/launch/uninstall step) |
| Evidence index | [04](04-test-evidence.csv) holds 194 runnable rows; TE-199 records the three PowerShell-runner facts and TE-200 the full 20-fact suite, all passed in ui-smoke run 10 on 2026-12-09 at `main` @ `35554bb`; TE-198 records the same stage-coverage warning on the Deployment page; TE-197 records the stage coverage and the warning for an uncovered stage; TE-195 records the role-to-stage rule and TE-196 the Approvers page smoke test; TE-194 covers the interactive bootstrap's delegated scopes, token reuse and consent message; TE-193 records that a mailed decision moves the plan's approval stage under the configured quorum; TE-192 records the approver invitation, decision, mail and reply contract; TE-191 records the read-only `pgc snapshot` export that the live ARC-05 comparison uses; 104 Tested requirements still hold passing evidence, and rows for demoted requirements stay as history, TE-102 records the MON-05 analyzer/CLI and TE-149 the CLI run, TE-150 the MUP-01 claim guard, TE-151 the SEC-08 release payload scan, TE-152 the AUT-11 lab-only proof, TE-109/110 the WPF workflow and encrypted persistence, TE-111 the SAF-04 what-if analysis, TE-112/113 the SAF-06 live-executor and provisioning gates, TE-103 the Simulated DSC-08 readiness model, TE-104/107 the SAF-02 rollback rehearsal, TE-105 the SAF-06 disclaimer gate shared by deployment execution and authentication provisioning, TE-106 the EXE installer definition, TE-108 the GOV-01 onboarding wizard, TE-114 the AUT-07 certificate expiry warning, TE-115 the DEP-01 deployment modes, TE-116 the REP-05 framework readiness mapping, TE-117 the AIA-03 provider catalog, TE-118 the AIA-04 local providers and TE-119 the AIA-05 custom provider, TE-120 the OFF-02 offline/local-only modes, TE-121 the SEC-15 transport-security checks, TE-122 the DEP-04 one-click recommended deployment and TE-123 the AIA-01 assistant task coverage and sanitized assessment context and TE-124 the AUT-09/AUT-10 managed-identity and interactive authentication modes and TE-125 the AUT-07 warning-window load/save seam used by the Settings view model and TE-126 the PLT-06 canonical tracker-suite checks and TE-127 the HLP-01/HLP-02 help catalog and search and TE-128 the SEC-05 read-only collector and parameterised SQL checks and TE-129 the SAF-06 attempt-scoped production confirmation TE-155 the AUT-04 Key Vault request and failure paths, TE-156 the secret-protector seam, TE-157 the bounded child-process output and TE-158 the offline greenfield/brownfield/module setup runs and TE-159 the platform guards, TE-160 the first-run onboarding flag and TE-161 the Windows onboarding smoke path and TE-162 the Microsoft Learn reference catalogue TE-163 the first-run flag recorder TE-164 the shell first-run routing smoke case TE-165 the desktop role alignment TE-166 the Help reference-catalogue smoke case, TE-167 the Help module-picker smoke case TE-168 the module-to-Help link and TE-169 the stored legacy-role reload and TE-170 the app-role claim mapping and TE-171 the imported destructive-operation guard and TE-172 the desktop-to-service publish mapping TE-173 the About view-model identity, and TE-174 the full 16-fact Windows smoke suite TE-175 the app-role registration payload and claim mapping, TE-176 the Assessment finding-row Learn link and TE-177 the SDK discovery parity check, TE-178 the provisioning application-creation wire body and TE-179 the newer-plan-build cancellation check and TE-180 the tenant-switch and stale-plan guards, TE-181 the four executed Windows DPAPI facts, TE-182 the connection-verifier organization-response and permission-failure paths, TE-183 the desktop shared-session publish/approve flow against the real collaboration test host, TE-184 the release-documentation coverage guard, TE-185 the connection-validation success/403 paths through the in-process MockGraph, TE-186 the encrypted database, plaintext migration and wrong-key paths, TE-187 the CI-produced EXE, SBOM and provenance artifacts, TE-188 the WPF-free plug-and-play wizard rules (method and lifetime switching, both provisioning gates and the request it builds), TE-189 the theme-chrome guard (tooltip and hyperlink brushes, both palettes and their WCAG floor) and TE-190 the Windows CI installer smoke step (silent install, start-up survival, uninstall), which passed in ci run 151. Every row's filter names an existing test file; Linux-executable rows record executed runs from 27 November–6 December 2026, the Windows-only WPF rows record passing ui-smoke runs 6-9, and TE-151's CI scan passed in run 145 (Trivy 0.77.0, 0 findings). ARC-01 is Not-in-scope-by-owner-decision under D-06: its .NET 9 criterion is superseded by PLT-05 on .NET 10. |
| Public repositories | [third-party dashboard](../third-party-research/00-third-party-review-dashboard.md) records exactly 27 `EXT` rows with immutable SHAs, licence, verification and decision; inventory is CSV. |
| Final reconciliation | [Final reconcile and report](../final-reconciliation-dec2026.md) reconciles every count against the evidence, names the 11 owner-run rows and the gates, and records where the Windows evidence sits: run 10 at `35554bb` for the smoke facts, `fc92702` and `67b5ccb` for the service and installer, and `1f93ad0` for the earlier pages. |
| Microsoft lifecycle | [Microsoft lifecycle alignment](../microsoft-lifecycle-alignment.md) records each dated Purview and Defender change to October 2027 with its effect, replacement, GA or preview status, source URL and date checked (9 December 2026). |
| Open-item ledger | [08](08-completion-ledger.md) lists every requirement that still owes an owner-run step — Tested-Local (1), Tested-Contract (2), Guided-Manual (4) and Implemented-Pending-Owner-Validation (4) — with what is real and the exact run that closes it, plus the six owner exclusions. |
| Suggested next steps | [09](09-suggested-next-steps.md) is the last-priority list of follow-ups; it is not a requirement source and is worked only after the open items close. |
| Code analysis | `pur.csv` (120 rows) is worked rule by rule and recorded in [sonar findings](../sonar-findings-dec2026.md). Closed: S8949 (30), S3218, S6444 and SYSLIB1045 (9), S8969, S1192, S3358, S6580, S4487, S3878, S1075 (3), S2325 and CA1822 (3), S107 (8), CA1861, S3776 (4), S2365 and S1643. Open: the rows still listed on [sonar findings](../sonar-findings-dec2026.md). The export's security rows are fixed in code; a fresh export is the proof. Every closed row builds with 0 warnings and passes both test suites. |
| Windows checks owed | The owner still has to run [the Windows UI checklist](../windows-ui-checklist.md): the administrator sign-in (IDN-01), the theme switch, the three Settings drop-downs, the Assessment demo/live switch, and the About, Approvers and Deployment pages changed in December. |
| Release decision | **Not releasable.** Gates G5, G12 and G13 in [07](07-release-gates.md) fail; G4 and G10 are open; G11 passes for documentation coverage. |

**GitHub Actions policy:** every workflow in this repository (`ci`, `codeql`, `cleanup-actions-runs`,
`ui-smoke`) stays manually disabled. **Verified 2026-12-06:** GitHub reports the state as
`disabled_manually` for `ci`, `codeql`, `cleanup-actions-runs` and `ui-smoke`. Nothing may
re-enable Actions or a workflow without the owner's explicit approval. Step 1 of
[`docs/project/runbooks/owner-runbook-dec2026.md`](../runbooks/owner-runbook-dec2026.md) holds the
approved dispatch: enable `ui-smoke`, run it on `main`, download the `ui-smoke-results` artifact and
record the TRX result, then disable the workflow and Actions again. That step is the only copy.

## Baseline audit — 27 November 2026

### What genuinely works

- **Solution shape.** Six projects (Domain, Application, Infrastructure, UI, Cli, Tests) with a
  clean dependency direction, a manual composition root and no duplicate abstractions. Release
  builds of Domain, Application and Infrastructure succeed on .NET 10.
- **Assessment engine.** 16 modules, 51 evidence-based controls with unique ids, deterministic
  seven-score output, explainable findings with remediation and framework mappings. Enforced by
  `ScoringAndModuleTests`.
- **Change safety.** Plan building, ten-section change impact, three-stage approval with history,
  DPAPI-encrypted backups, simulation, six-phase rollout, fail-closed live executor and
  post-deployment validation. All covered by tests; no live tenant was available.
- **AI privacy guard.** Layered detector (PII, secrets, tenant and customer identifiers), four
  treatment modes, mandatory pre-egress gate, prompt review and a hash-chained audit log.
- **Reporting.** PDF, DOCX, XLSX, HTML, JSON, CSV and Markdown writers implemented without an
  external report library; audience profiles and framework coverage.
- **Operations.** Drift detection, alerting with HTTPS webhook, Task Scheduler script generation,
  licence optimisation and phased deployment with approvals.

### Verified state changes in this cycle

| Change | Evidence |
| --- | --- |
| .NET 9 → .NET 10 LTS on all projects, SDK pinned | `global.json`, Release build, `PLT-05` |
| High-severity SQLite advisory closed (GHSA-2m69-gcr7-jv3q) | `Microsoft.Data.Sqlite.Core` 10.0.15 + `SQLite3MC` 2.7.1 (SQLite 3.54.1); `dotnet list package --vulnerable` clean |
| NuGet audit advisories now fail the build | `Directory.Build.props` (`NU1901`–`NU1904` as errors) |
| Windows lifecycle gate replaces a single build floor | `PlatformSupport` + 14 tests (`PLT-07`) |
| DPAPI tests no longer fail the suite on non-Windows agents | `WindowsFact`, 6 skipped with a stated reason |
| Canonical tracker suite replaces three overlapping trackers | this directory; old 07/08/09 deleted |

### Delivered after the baseline audit

| Milestone | Evidence |
| --- | --- |
| Collaboration service with HTTPS/Entra JWT fail-closed host and installer | `SRV-01`, service tests |
| Recheck drift and snapshot fingerprint before apply | `CHG-04`, `DeploymentDriftRecheckTests` |
| One read-only Graph permission manifest resolved against the tenant service principal | `IDN-06`, `GraphPermissionManifestTests` |
| Certificate and client-secret lifecycle policies (12-month default, 24-month cap, rotation warnings) | `IDN-04`, `IDN-05` |
| Admin-consent hand-off links for commercial, GCC High and DoD | `IDN-07` |
| Typed collaboration client with bearer handler | `SRV-07`, 8 HTTP tests |
| CycloneDX SBOM and release provenance with SHA-256 per artefact | `SEC-17`, `ReleaseManifestTests` |
| Per-stage approval quorum in the desktop flow and the service | `CHG-03`, `ServiceQuorumTests` |
| EF Core initial migration replaces `EnsureCreated` for the shared store | `SRV-02`, `MigrationTests` |
| Signed plugin manifests with hash and allowlist | `SEC-18`, `PluginTrustTests` |
| Reversibility model and irreversible-change gate | `CHG-05`, `IrreversibilityGateTests` |
| Three-option decision pack with Markdown export (UI button and CLI) | `REP-07`, `DecisionPackTests` |
| Restore readiness, per-object-type reversal handlers and an in-memory rollback rehearsal (no tenant restore) | `SAF-02`, `RollbackTests`, `RestoreRehearsalTests` |
| Brownfield debt assessment with three remediation waves and deployment-view card | `GOV-02`, `BrownfieldAssessmentTests` |

### Gaps and duplication found

- **Multi-user collaboration is partially delivered.** The customer-hosted service, shared store,
  seven-role server-side RBAC, tenant isolation, concurrency stamps, durable approvals and shared
  audit are implemented and tested over HTTP ([service doc](../../11-collaboration-service.md)).
  The desktop client has injectable shared publish/approve wiring, but no production session or
  sign-in yet (`SRV-07`), SQL Server has not been run against a real instance, and `pgc store-copy`
  has only been run between SQLite files.
- **No interactive Entra SSO.** MSAL/WAM sign-in and claim-to-role mapping are missing; the service
  enforces all seven roles from its membership store, but the desktop app still has four local
  roles (`IDN-01`, `IDN-02`).
- **Permissions, rotation and consent are aligned.** One read-only manifest covers every collector
  API and is resolved against the tenant's Graph service principal; certificate rotation and the
  admin-consent hand-off are policy-tested. Captured in [03](03-entra-permissions.csv) and `IDN-06`.
- **No Data Map / Unified Catalog, Adaptive Protection, Information Barriers, PAM or Data Security
  Investigations** (`DSC-15`, `DSC-16`). DSPM enablement has no stable universal tenant flag, so
  readiness is derived from licence, audit, collected signals and attributed attestation; an
  uncollected signal reports Unknown rather than a false failure (`DSC-08`, `R-06`).
- **Approval hardening.** Plan-hash binding, a 7-day expiry, self-approval refusal, a
  pre-execution drift recheck and a per-stage quorum of distinct approvers are enforced and tested
  (`CHG-03`, `CHG-04`). The desktop and the service host both enforce the configured quorum, and an
  approver's mailed decision is applied only to the stage its role decides (risk officer → security,
  compliance officer → compliance, change manager/CAB member/governance officer/business owner →
  CAB); a decision for any other stage is refused, audited and leaves the link usable.
- **Release engineering.** `ReleaseManifestTests` hash the CycloneDX SBOM and provenance manifest;
  ci run 145 produced the SBOM and provenance artifacts, but no GitHub release or attestation exists because `publish_release=false` (`SEC-17`), and plugins load only
  from a signed, hash-matching manifest with an assessment-read-only allowlist (`SEC-18`).
  Code signing is waived (`SEC-11`, decision D-08) and the released installers stay unsigned and
  framework-dependent; attested provenance still needs the release job (`SEC-17`).
- **Documentation drift corrected.** README claimed Windows 10/11 blanket support and .NET 9; the
  permission list did not match the provisioner; three trackers restated status independently.

### Obsolete dependencies and risks

| Item | Finding | Action |
| --- | --- | --- |
| .NET 9 | End of support 2026-11-10 | Retargeted to .NET 10 LTS |
| SQLitePCLRaw 2.1.11 | High-severity advisory GHSA-2m69-gcr7-jv3q | Replaced with SQLite3MC 2.7.1 on SQLite 3.54.1; advisories now break the build |
| Azure.Identity 1.13.1 | Older but no advisory | Left unchanged; upgrade is a separate change |
| Azure.Identity.Broker 1.2.0 | Added for the Windows Web Account Manager sign-in (`IDN-01`); no advisory | Pinned; the broker is used only on Windows and the browser fallback stays |
| WPF shell | Works, UI-agnostic core | Kept; WinUI 3 remains unsupported (`ARC-02`) |

### Unverified or live-only paths

Tenant discovery, certificate provisioning against Entra, Key Vault, live deployment execution,
object restore, webhook delivery and every AI provider call are exercised only against mocks or
simulations. They are recorded as `Simulated`, never as `Live-verified`.

## Milestones

| ID | Milestone | Status | Evidence |
| --- | --- | --- | --- |
| M0 | Baseline audit and verification | Complete | This page; Release build; 171 tests at the time of the baseline audit |
| M1 | .NET 10 LTS, dependency advisory, lifecycle platform gate | Complete | Commit `a879e87`; `PLT-05`, `PLT-07` |
| M2 | Canonical tracker suite and documentation reset | Complete | This directory; `PLT-06` |
| M2.1 | Approval hardening: plan hash, expiry, self-approval block | Complete | `ChangePlanHasher`, `WorkflowTests` |
| M2.2 | Pre-execution drift recheck and stale-approval invalidation | Complete | `DeploymentDriftRecheck`, `TenantSnapshotFingerprint`, `DeploymentDriftRecheckTests` |
| M3 | Self-hosted multi-user service, central store, server RBAC | In progress — service, typed client, injectable desktop wiring and versioned migrations delivered; SQL Server, production session and desktop execution pending | `SRV-01`–`SRV-07`; [service doc](../../11-collaboration-service.md) |
| M4 | Entra SSO (WAM), seven app roles, provisioning hand-off | Not started | `IDN-01`–`IDN-07` |
| M5 | Approval hardening: plan hash, expiry, quorum, drift recheck | Complete | `ApprovalQuorumTests`, `DeploymentDriftRecheckTests`, `ServiceQuorumTests` |
| M6 | Data Map / Unified Catalog and missing workload coverage | Not started — Data Governance support ends 12 November 2027, so this is maintenance and transition planning only | `DSC-15`, `DSC-16` |
| M7 | Release integrity: SBOM and provenance | Partly complete — SBOM and provenance shipped; code signing waived by owner decision D-08; the release job has not run | `SEC-11`, `SEC-17` |

## Progress

| Status | Count | Share |
| --- | --- | --- |
| Tested | 104 | 66% |
| Tested-Local (unit or HTTP proof on this host) | 1 | 1% |
| Tested-Contract (proof against an in-process mock or test host) | 2 | 1% |
| Implemented (build-verified or documented) | 12 | 8% |
| Simulated (code + tests, no live verification) | 24 | 15% |
| Implemented-Pending-Owner-Validation | 4 | 3% |
| Guided-Manual (documented portal steps, no supported API) | 4 | 3% |
| Not-in-scope-by-owner-decision | 6 | 4% |
| **Total** | **157** | |

"Done" means working behaviour plus reproducible proof. Only **Tested** meets that bar; the
dashboard does not count Implemented, Simulated, Tested-Local, Tested-Contract, Guided-Manual or
Implemented-Pending-Owner-Validation as complete.

## Health

| Area | Health | Note |
| --- | --- | --- |
| Build | Green | Domain, Application and Infrastructure build in Release on .NET 10; WPF requires Windows |
| Tests | Green | 672 pass, 4 skipped on non-Windows, 0 fail; on Windows ci run 145 ran the full suite and the 16 then-existing smoke tests green at that revision, including all three DPAPI facts (ui-smoke run 9, then all 20 in run 10 at `35554bb`), and ci run 151 repeated it at 602/602 desktop plus the installer smoke step |
| Dependencies | Green | No vulnerable packages; audit advisories are build errors |
| Security | Amber | Strong local controls and a published SBOM/provenance manifest; unsigned binaries and no live verification |
| Coverage | Amber | Shared service delivered; SSO, production shared session and Data Map are absent, and Data Map retires on 12 November 2027 |
| Documentation | Amber | Canonical trackers now exist; user-facing gaps are labelled |

## Trackers

| Document | Purpose |
| --- | --- |
| [01 Requirements](01-requirements.csv) | Every requirement with status, verification, code path and evidence |
| [02 Purview capabilities](02-purview-capabilities.csv) | Workload × capability, API/cmdlet, status, role, licence, limits |
| [03 Entra permissions](03-entra-permissions.csv) | Exact permissions, rationale, consent, RBAC and credential lifecycle |
| [04 Test evidence](04-test-evidence.csv) | Test level, expected result, automation and last result |
| [05 Risks and decisions](05-risks-decisions.csv) | Risks, decisions, mitigation, owner and status |
| [06 Platform support](06-platform-support.csv) | Windows release × edition × build × architecture × .NET support |
| [07 Release gates](07-release-gates.md) | Security, signing, installer, upgrade, SBOM and sign-off |

Narrative architecture, design, security and guides remain in `docs/01`–`docs/05` and
`docs/10-security-assurance.md`. [Roadmap](../../06-roadmap.md) links here for status.
