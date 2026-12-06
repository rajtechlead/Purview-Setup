# 07 — Release gates

No release may be published until every gate below is **Pass** or carries an owner-approved,
recorded exception. A gate is Pass only with reproducible evidence, never with a documentation
claim or a successful compile alone. Reviewed 27 November 2026.

**GitHub Actions policy:** every workflow (`ci`, `codeql`, `cleanup-actions-runs`, `ui-smoke`) must
remain manually disabled. Do not re-enable Actions or any workflow without the owner's explicit
approval. When approved, an on-demand `ui-smoke` run is: `gh workflow enable ui-smoke.yml`,
`gh workflow run ui-smoke.yml --ref main`, download `ui-smoke-results`, record the TRX result, then
`gh workflow disable ui-smoke.yml` and disable Actions again.

| Gate | Requirement | Evidence | Status |
| --- | --- | --- | --- |
| G1 | Clean Release build | Domain, Application and Infrastructure build on .NET 10; the WPF app and Inno Setup EXE require a Windows agent | **Pass** (Windows WPF build not run here) |
| G2 | All tests pass | 620 pass, 4 Windows-only skipped, 0 fail (566 desktop + 54 service); 16 WPF smoke tests passed on the Windows runner in ui-smoke run 8 (2026-12-06, 16/16) | **Pass** — the local suite and the executed Windows smoke suite are green |
| G3 | No unresolved critical or high security issue | `dotnet list package --vulnerable` clean; NuGet advisories fail the build | **Pass** |
| G4 | Every requirement maps to code and reproducible proof | 160 tracked; 106 Tested, 14 Implemented, 24 Simulated, 6 Partial, 9 Unsupported, 1 Blocked | **Open** — Simulated/Partial cannot be counted as done |
| G5 | Entra SSO and multi-client tenant-isolated approvals | Service, migration-created store, server RBAC, tenant-isolated approvals, audit and a typed client are tested over HTTP; the WPF screens are not bound to the client and Entra SSO is absent | **Open** (`SRV-07`, `IDN-01`) |
| G6 | Certificate-first provisioning, 12-month defaults, rotation and consent hand-off | Certificate-first with a 12-month default, 30-day warning, ordered overlap rotation and a tenant-specific admin-consent hand-off link are tested; the live grant still needs a tenant | **Pass, simulated only** |
| G7 | Production writes cannot bypass approval, backup, simulation and revalidation | Fail-closed executor plus gate tests; approvals bind to the plan hash, expire after seven days, refuse self-approval and repeat stage approvals, require a configurable quorum of distinct approvers, name irreversible operations and block them until risk acceptance, and execution is blocked unless a fresh drift recheck matches the approved fingerprint | **Pass, simulated only** |
| G8 | Privacy tests prove secrets/PII are blocked before egress and Local-only makes zero cloud calls | `PrivacyTests`, `ProviderSequenceTests` | **Pass** |
| G9 | AI failover, dashboards and advertised exports work | `AuditChainAndHealthTests`, `DashboardAnalyticsTests`, `OfficeReportTests`, `ReportTypeTests` | **Pass** |
| G10 | Current Windows matrix and a self-contained installer that builds, validates, upgrades and uninstalls | EXE setup definition and the CI build steps are in place but have never run; the setup is unsigned and has not been compiled, installed, upgraded or uninstalled here | **Open** |
| G11 | Documentation covers user, admin, security, API, permissions, operations, troubleshooting, build and install | Guides exist; API specification is consumed-surface only; no accessibility review | **Open** |
| G12 | Release with SBOM and provenance (code signing waived by owner decision D-08) | CycloneDX SBOM and a hash/commit provenance manifest are defined in the CI workflow, but the manual job has not run, so no artifact or attestation exists | **Fail** (`SEC-17`) |
| G13 | Live verification on a pilot tenant | No tenant, certificate, vault or paid API key available | **Fail** (`R-01`) |

## Gate detail

### Security

- Threat model and OWASP/ASVS/CIS/SSDF mapping: `docs/03`, `docs/10`.
- Secret handling: provider keys from environment, lab client secret DPAPI-protected, no secret in
  logs; audit log hash-chained and verifiable.
- Open: SBOM/provenance publication (SEC-17), plugin manifests, accessibility review. Code signing is waived (D-08).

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
| User guide | Raj Raja | Exists; needs accessibility and onboarding updates |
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

**Current decision: do not release.** G5, G12 and G13 fail; G4, G10 and G11 are open.
