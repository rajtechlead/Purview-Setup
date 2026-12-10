# 10 — Security assurance record

This record maps the project's security development lifecycle (Microsoft SDL) and NIST SSDF practices to controls that exist in this repository. It is documentation for SEC-01 and SEC-04, not a claim of independent certification: the guards in this repository check that the mappings are complete and that the files they cite exist, not that the mapped practices were carried out, so SEC-04 stays Implemented rather than Tested.

## 1. SDL practices

| SDL phase | Practice | Evidence in this repository |
| --- | --- | --- |
| Training | Security and privacy awareness | Security expectations, the bug bar and the disclosure route are in `SECURITY.md`; the privacy guardrail has its own test suite (`PrivacyTests`). |
| Requirements | Security and privacy requirements | `docs/03-security-architecture.md` defines certificate-first authentication, DPAPI at rest, the fail-closed live-execution gate and the AI privacy guard. `docs/project/trackers/01-requirements.csv` tracks each with a status and proof. |
| Design | Threat modelling and attack-surface review | `docs/03-security-architecture.md` §Trust boundaries and `docs/01-solution-architecture.md` record the local store, token provider, Graph/PowerShell collectors, AI providers, plugins and the update channel. |
| Implementation | Approved patterns, no secrets in code | Eleven runtime NuGet packages, all pinned (`Azure.Identity`, `Azure.Identity.Broker`, `Microsoft.Bcl.Cryptography` (10.0.16, the patched copy for CVE-2026-128145), `Microsoft.Data.Sqlite.Core`, `SQLite3MC.PCLRaw.bundle`, `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Sqlite.Core`, `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.Extensions.Hosting.WindowsServices`, `Microsoft.Graph`); Graph over REST with an SDK discovery path; secrets arrive through process environment, DPAPI or Key Vault. `ScrubForLog` and the privacy detector cover log/prompt egress. |
| Verification | Static analysis, dependency and secret checks | `.github/workflows/codeql.yml` runs CodeQL for C#; `.github/workflows/ci.yml` builds, runs the desktop and service test suites, scans NuGet packages for known vulnerabilities, publishes without symbols and generates the SBOM plus release manifest. |
| Release | Signing, packaging and rollback | Per-user Inno Setup EXE with SHA-256, data-preserving upgrade and uninstall registration; code signing is waived by owner decision D-08, so releases are labelled unsigned and rely on SBOM and provenance. |
| Response | Vulnerability handling | `SECURITY.md` bug bar with severity, fix targets and disclosure contact. |
| Post-release | Monitoring and drift | Monitoring compares assessments for drift, exports a trend report and can deliver alerts to an operator webhook; the audit log is hash-chained and verified in Settings. |

## 2. NIST SSDF practice mapping

| Practice | Implementation | Evidence |
| --- | --- | --- |
| PO.1 — Security requirements | Requirements tracked with status and proof | `docs/project/trackers/01-requirements.csv` |
| PO.2 — Roles and responsibilities | Separation of duties, approver roles and per-customer RBAC | `SeparationOfDuties`, `TenantAccessPolicy`, approval stages |
| PO.3 — Toolchain | Pinned .NET 10 SDK, deterministic build settings, NuGet audit warnings promoted to errors, CI on `windows-latest` | `global.json`, `Directory.Build.props`, `.github/workflows/ci.yml` |
| PO.4 — Security check criteria | Release gates define what must pass, and the sign-off table in §4 records each result | `docs/project/trackers/07-release-gates.md`, §4 of this record, `.github/workflows/ci.yml` |
| PO.5 — Secure environments | Local-first store, DPAPI, no hosted tenant data | `DpapiSecretProtector`, `SqliteStore`, `docs/03` |
| PS.1 — Protect code | Branch protection and review are repository settings; changes are committed with reviewable diffs | Git history |
| PS.2 — Verify third-party components | Eleven pinned runtime packages; the CI workflow declares a transitive scan (never run) | `.github/workflows/ci.yml` vulnerability step |
| PS.3 — Archive releases | Versioned EXE setup, SHA-256 and artifacts | `dist/`, CI artifact upload |
| PW.1 — Threat modelling | Trust boundaries and abuse cases documented | `docs/03-security-architecture.md` |
| PW.2 — Secure design review | Design decisions recorded before implementation | `docs/01`, `docs/02`, roadmap decisions |
| PW.4 — Reuse secure components | Platform crypto (CNG/DPAPI), Azure.Identity, no custom crypto except hashing for the audit chain | `WindowsCertificateService`, `DpapiSecretProtector` |
| PW.5 — Secure coding | Fail-closed gates, read-only discovery, parameterised SQL, HTML escaping in reports | `ChangeExecutor`, collectors, `SqliteStore`, report exporters |
| PW.6 — Build configuration | Release build, no debug symbols in publish, generated files excluded | `.github/workflows/ci.yml`, `.gitignore` |
| PW.7 — Review code | Multi-axis review before merge; tests accompany behaviour changes | Test suite, PR history |
| PW.8 — Test code | 642 automated tests including privacy, audit chain, database encryption, rollback, RBAC and packaging writers | `tests/PurviewCopilot.Tests` |
| PW.9 — Secure defaults | Live execution off, cloud AI optional, privacy review on, least-privilege Graph scopes | Settings defaults, `ChangeExecutor`, `CopilotService` |
| RV.1 — Identify vulnerabilities | CodeQL, dependency scan, disclosure channel | `.github/workflows/codeql.yml`, `.github/workflows/ci.yml`, `SECURITY.md` |
| RV.2 — Assess and remediate | Bug bar with fix targets; fixes at the cause | `SECURITY.md` |
| RV.3 — Root-cause analysis | Findings recorded in the tracker and changelog with the control that prevents recurrence | `CHANGELOG.md`, tracker evidence |

SSDF v1.1 removed practice PW.3; its tasks moved to PO.1.3 (communicate security requirements to third-party suppliers) and PW.4.4. The mapping therefore covers PO.1–PO.5, PS.1–PS.3, PW.1, PW.2 and PW.4–PW.9, and RV.1–RV.3.

## 3. Threat model summary

| Asset | Threat | Control |
| --- | --- | --- |
| Tenant evidence and assessments | Theft from the local SQLite file | DPAPI-encrypted payloads plus SQLite3MC page encryption; the random database key is DPAPI-protected and a wrong key is rejected |
| Certificate private key | Export or misuse | Non-exportable key by default; explicit export requires confirmation; no key in settings |
| Graph / compliance access | Over-privileged app | Certificate-first app-only auth, least-privilege scopes, admin consent recorded, separation of duties |
| Change execution | Accidental or malicious destructive change | Six-phase plan, simulation, per-phase backup, SoD approval, opt-in session-only live execution, post-validation, rollback package |
| AI prompt | PII, secret or customer data leaving the machine | Local deterministic detection, four redaction modes, optional prompt review, cloud AI switch, offline local-only mode, audit without values |
| Update channel | Tampered setup | HTTPS-only manifest, version and URL validation, mandatory SHA-256 over the downloaded bytes, explicit operator install; signing pending |
| Plugins | Malicious local assembly | A `<name>.plugin.json` manifest must be signed by the declared publisher key, match the DLL's SHA-256, declare a version and request only `assessment:read`; unsigned, tampered or over-permissioned plugins are rejected before any code loads, and each assembly still loads in isolation |
| Reports | Formula or HTML injection | CSV quoting, HTML escaping, formula-prefix neutralisation where data is tabular |

## 4. Release security sign-off

Complete for each release and keep the record with the build.

| Check | Result for this build |
| --- | --- |
| Release build succeeds | Pass — 0 errors |
| Full test suite | Pass — 683 tests (679 pass, 4 Windows-only skipped; all 20 WPF smoke tests passed in ui-smoke run 10 on 2026-12-09) |
| Dependency vulnerability scan | Pass — no known vulnerable direct or transitive package at build time |
| CodeQL workflow present and green | Pass for source analysis — the first `main` run (`33a7981`, run 46937649688) completed successfully. `SEC-08` is configured to scan the published win-x64 payload and setup tree with Trivy in the release job; the scan was executed on the 259-file payload in this sandbox (0 fixable HIGH/CRITICAL), but the CI step itself has not run because Actions is disabled. |
| Secrets or private keys in the tree | None found; `.gitignore` excludes local data and environment files |
| Live execution defaults | Fail-closed and opt-in per session |
| Rollback package | Generated for every plan; application rollback is uninstall/reinstall of the previous approved setup |
| Privacy guard tests | Pass |
| Software bill of materials | Pass — CycloneDX 1.7 SBOM is generated for the solution at build time and published with the release manifest. The component count is a dated snapshot of the dependency graph: 125 components when regenerated on 2 December 2026 with `dotnet CycloneDX PurviewGovernanceCopilot.sln -o artifacts/sbom -F json` (tool 6.3.2), replacing the 106 recorded on 27 November. |
| Release provenance | Pass for the local command — `pgc provenance` records version, commit, SBOM digest and the SHA-256 of every shipped artefact; the CI workflow declares the upload, but no run has uploaded them |
| Signing | Application signing not performed — no certificate available (SEC-11 partial). Plugin assemblies require a signed manifest (SEC-18). |
| Independent penetration test | Not performed — owner action before an enterprise GA claim |

Engineering owner: Belle-Raja Corp. Product owner sign-off is recorded outside this repository when a release is approved.
