# 07 — Release gates

No release may be published until every gate below is **Pass** or carries an owner-approved,
recorded exception. A gate is Pass only with reproducible evidence, never with a documentation
claim or a successful compile alone. Reviewed 27 November 2026.

**GitHub Actions policy:** every workflow (`ci`, `codeql`, `cleanup-actions-runs`, `ui-smoke`) must
remain manually disabled. Do not re-enable Actions or any workflow without the owner's explicit
approval. When approved, an on-demand `ui-smoke` run is: `gh workflow enable ui-smoke.yml`,
`gh workflow run ui-smoke.yml --ref main`, download `ui-smoke-results`, record the TRX result, then
`gh workflow disable ui-smoke.yml` and disable Actions again.

**2026-12-06/07 approved runs:** on 6 December the owner approved one `ui-smoke` and one `ci`
dispatch on `main` @ `1f93ad0`. `ui-smoke` run 9 passed 16/16; `ci` run 142 passed build and every
test, then failed at the Inno Setup bootstrap before the EXE/SBOM steps. On 7 December `ci` run 143
passed the fixed Inno Setup step and compiled the EXE, then failed before the release payload scan
because the installed `trivy` executable was not on the PowerShell PATH. After the scan step was
fixed, `ci` run 145 on `main` @ `fc92702` passed build, all tests, Inno Setup, the Trivy scan
(0 findings) and uploaded the EXE, SBOM/provenance and test-result artifacts. Both workflows were
disabled again and GitHub reports `disabled_manually` for both.

**Windows checks owed by the owner (10 December 2026):** the sign-in prompt (`IDN-01`), the theme
switch, the three Settings drop-downs, the Assessment demo/live switch, and the About, Approvers and
Deployment pages that changed in December. The exact texts are in
[the Windows UI checklist](../windows-ui-checklist.md). None of these ran in this work.

| Gate | Requirement | Evidence | Status |
| --- | --- | --- | --- |
| G1 | Clean Release build | Domain, Application and Infrastructure build on .NET 10; ci runs 142, 143, 144 and 145 built the WPF app in Release on Windows with 0 warnings and 0 errors | **Pass** |
| G2 | All tests pass | 665 pass, 3 Windows-only skipped, 0 fail (610 desktop + 55 service); 22 WPF smoke tests, the 20 existing ones passed in ui-smoke run 10 (2026-12-09, main @ 35554bb, 20/20), including the Approvers page and the three PowerShell-runner facts; run 9 passed the earlier 16 at 1f93ad0; ci run 142 repeated the full Windows suite and 16 smoke tests green at that revision, and ci run 145 passed 587/587 desktop, 55/55 service and 16/16 smoke tests at `fc92702`, and ci run 151 (2026-12-08, `main` @ `67b5ccb`) passed 602/602 desktop, 55/55 service, 16/16 smoke and the new installer smoke step | **Pass** — the local suite and the executed Windows suites are green |
| G3 | No unresolved critical or high security issue | `dotnet list package --vulnerable` clean; NuGet advisories fail the build | **Pass** |
| G4 | Every requirement maps to code and reproducible proof | 157 tracked; 104 Tested, 1 Tested-Local, 2 Tested-Contract, 24 Simulated, 12 Implemented, 4 Implemented-Pending-Owner-Validation, 4 Guided-Manual, 6 Not-in-scope-by-owner-decision | **Open** — Simulated, contract, guided and pending rows cannot be counted as done |
| G5 | Entra SSO and multi-client tenant-isolated approvals | Service, migration-created store, server RBAC, tenant-isolated approvals, audit, typed client and injectable WPF session wiring are tested locally; the WPF controls were not executed and no production session exists because Entra SSO is absent | **Open** (`SRV-07`, `IDN-01`) |
| G6 | Certificate-first provisioning, 12-month defaults, rotation and consent hand-off | Certificate-first with a 12-month default, 30-day warning, ordered overlap rotation and a tenant-specific admin-consent hand-off link are tested; the live grant still needs a tenant | **Pass, simulated only** |
| G7 | Production writes cannot bypass approval, backup, simulation and revalidation | Fail-closed executor plus gate tests; approvals bind to the plan hash, expire after seven days, refuse self-approval and repeat stage approvals, require a configurable quorum of distinct approvers, name irreversible operations and block them until risk acceptance, and execution is blocked unless a fresh drift recheck matches the approved fingerprint | **Pass, simulated only** |
| G8 | Privacy tests prove secrets/PII are blocked before egress and Local-only makes zero cloud calls | `PrivacyTests`, `ProviderSequenceTests` | **Pass** |
| G9 | AI failover, dashboards and advertised exports work | `AuditChainAndHealthTests`, `DashboardAnalyticsTests`, `OfficeReportTests`, `ReportTypeTests` | **Pass** |
| G10 | Current Windows matrix and a self-contained installer that builds, validates, upgrades and uninstalls | EXE setup definition and the CI build steps are in place. ci run 142 stopped at the Inno Setup bootstrap; the fixed step passed in ci run 145 and compiled and uploaded `Purview-Deployment-Governance-Assistant-Setup.exe` (54,437,315 bytes, SHA-256 `f27c9e4214276c4689d7f348fee428b52f213e4403088d8776dfcc6e791caa14`, artifact `16095102315`). ci run 150 rebuilt it at `2a0b205` after the icon start-up fix (54,691,263 bytes, SHA-256 `3ad6dfe385ef45268383e2bea495c912679529cad7e03ef56ee43ca3d14a6ab2`, artifact `16112423985`). The job now silently installs the setup, requires the installed app to stay running through start-up and uninstalls it (TE-190), ci run 151 (2026-12-08, `main` @ `67b5ccb`) executed that step successfully and uploaded the rebuilt setup (55,418,616 bytes, SHA-256 `a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`, artifact `16200512287`), but no manual upgrade or data-retention pass exists; the plan is `docs/project/runbooks/release-and-installer-validation.md` | **Open** |
| G11 | Documentation covers user, admin, security, API, permissions, operations, troubleshooting, build and install | All nine areas are mapped to checked-in guides in [13](../../13-release-documentation-review.md); `ReleaseDocumentationReviewTests` guards that coverage and `XamlAccessibilityTests` (5) records the static accessibility review. Runtime screen-reader behavior remains `UX-07` and is not claimed here | **Pass** |
| G12 | Release with SBOM and provenance (code signing waived by owner decision D-08) | ci run 145 uploaded a CycloneDX 1.7 SBOM (135 components, SHA-256 `84031993effd9071e2956d4f9f1f757bb94c614521ad20a5e2b8f44f937c37e8`) and a release manifest naming the EXE and payload hashes (artifact `16096075519`). No GitHub release or build-provenance attestation exists because `publish_release=false`, so this remains unproven as a release | **Fail** (`SEC-17`) |
| G14 | Code-analysis findings from `pur.csv` are closed or recorded | Every rule in the product code is closed: S8949 (30), S3218, S6444 and SYSLIB1045 (9), S8969, S1192, S3358, S6580, S4487, S3878, S1075 (3), S2325 and CA1822 (3), S107 (8), CA1861, S3776 (4), S2365 and S1643. S3267 in `SqliteStore` now uses LINQ, so no row in the product code is open. Open: the rows still listed on [sonar findings](../sonar-findings-dec2026.md). The export's security rows (S2930 and seven S8949) are fixed in code; a fresh export is the proof. The list is [sonar findings](../sonar-findings-dec2026.md). The CA1861 rows in GraphSdkTenantCollector, SettingsViewModel and ApplicationRegistrationPayload, the seven static Graph reads, the four S8969 sites, CA1859 in ApplicationRoleManifest and the S3776 splits of ModuleCatalog.Build, ArrayScan.ReadEvents, RestoreRehearsal.Rehearse and AuditInsightsViewModel.PreviewMappingAsync are closed in code. Each commit built with 0 warnings and passed 608 desktop and 55 service tests | **Open** — a fresh analysis run on `main` has not confirmed that the rows are gone |
| G13 | Live verification on a pilot tenant | No tenant, certificate, vault or paid API key available | **Fail** (`R-01`) |

## Gate detail

### Security

- Threat model and OWASP/ASVS/CIS/SSDF mapping: `docs/03`, `docs/10`.
- Secret handling: provider keys from environment, lab client secret DPAPI-protected, no secret in
  logs; audit log hash-chained and verifiable.
- Open: SBOM/provenance publication (SEC-17) and plugin manifests. Code signing is waived (D-08). The static accessibility review is complete; a Windows screen-reader pass remains `UX-07`.

### Installer

- Primary distribution is the per-user Inno Setup EXE (`installer/PurviewDeploymentGovernanceAssistant.iss`). No legacy package format is part of the release.
- Both currently require the .NET 10 Desktop Runtime and are **unsigned**. Development artifacts
  must be labelled unsigned in any hand-off.
- Upgrade, rollback (uninstall and reinstall the previous approved EXE setup) and uninstall must be
  executed on a clean Windows VM and recorded here before release.

### Upgrade and rollback

- Data-preserving upgrade depends on the SQLite schema migration path; a restore of
  `%LOCALAPPDATA%\PurviewGovernanceCopilot` is the fallback.
- Tenant rollback is **simulated**: readiness checks, per-object reversal handlers and an in-memory
  rehearsal pass, but no live tenant restore has run (`DEP-03`, `SAF-02`).

### SBOM and vulnerability

- Required: SBOM per release, SHA-256 for every artifact (present), provenance attestation.
- Vulnerability scan must be clean for critical/high at release time.

### Documentation sign-off

| Document | Owner | Status |
| --- | --- | --- |
| User guide | Raj Raja | Exists; onboarding and static accessibility review complete ([13](../../13-release-documentation-review.md)); runtime screen-reader pass remains `UX-07` |
| Admin guide | Raj Raja | Exists; updated for .NET 10 and the lifecycle matrix |
| Security architecture | Raj Raja | Exists; needs SSO/multi-user sections when implemented |
| API and permission specification | Raj Raja | Permissions manifest added; no OpenAPI because the app exposes no inbound API |
| Build and install guide | Raj Raja | Exists; clean-Windows execution not evidenced |

## Sign-off

| Role | Name | Decision | Date |
| --- | --- | --- | --- |
| Product owner | Raj Raja | Pending | |
| Security lead | — | Pending | |
| QA lead | — | Pending | |
| Release manager | — | Pending | |

**Current decision: do not release.** G5, G12 and G13 fail; G4 and G10 are open; G11 passes for documentation coverage.
