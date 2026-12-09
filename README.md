# Purview Deployment & Governance Assistant

A Windows desktop workspace for **assessing, planning, deploying, monitoring and reporting** Microsoft Purview governance — with a mandatory local privacy guard in front of every AI call.

Designed and built by **Raj Raja** · Owned by **Belle-Raja Corp** · contact@belle-rajacorp.com

---

## What it does

| Area | Capability |
| --- | --- |
| Discovery | Microsoft Graph (identity, licensing, posture) + Security & Compliance PowerShell (labels, DLP, retention, audit, insider risk, eDiscovery) — **read-only** |
| Assessment | 51 evidence-based controls across 16 Purview modules, deterministic scoring |
| Scoring | Security, Governance, Compliance, Maturity, Risk, AI Governance, Copilot Readiness |
| Planning | Recommended, guided, custom, expert and greenfield change plans with full change-management packs |
| Safety | Pre-change backups, simulation (what-if), 3-stage approval (Security → Compliance → CAB), rollback packages |
| Monitoring | Drift detection, local alerts with optional HTTPS webhook delivery, an in-app check schedule, a generated daily Task Scheduler job for the CLI, licence utilisation and optimisation insights, score trends and a module × severity risk heatmap |
| Audit Insights | Offline CSV/JSON Unified Audit Log import with preview and column mapping, streamed parsing, combined filters and finding/top-row drill-down, encrypted local import history, selected-event details and filtered Markdown/CSV exports |
| National clouds | Connection selector for Commercial/GCC, GCC High and DoD with matching Entra, Graph and compliance PowerShell endpoints |
| Multi-tenant | Customer tenant registry with per-customer Viewer/Operator/Approver/Administrator access with per-tenant credentials, tenant activation, a cross-tenant portfolio of latest scores and CSV export |
| Distribution | Per-user Windows EXE setup; manual versioned releases, no automatic updater |
| Action centre | Owner, due date, status and DPAPI-encrypted notes for every open finding, stored per tenant |
| Collaboration | Optional customer-hosted Windows service/API with a shared SQL Server or SQLite store, seven server-enforced roles, tenant isolation, concurrency control, durable approvals and a per-tenant hash-chained audit ([guide](docs/11-collaboration-service.md)) |
| Reporting | PDF, DOCX, XLSX, HTML, JSON, CSV and Markdown executive/framework reports (ISO 27001, NIST CSF, CIS v8, SOC 2, HIPAA, GDPR, PCI-DSS, ISO 42001, NIST AI RMF), generated with no external report library |
| AI | OpenAI, Azure OpenAI, Anthropic, Gemini, DeepSeek, Grok, OpenRouter, Ollama, LM Studio, Open WebUI, custom endpoints — with quota-aware failover, token/cost tracking and offline mode |

**Local vs shared.** The desktop app stores its own data per user in `%LOCALAPPDATA%` on local SQLite and works fully offline. That local SQLite is single-user only — it is never a shared or multi-user store, and two operators cannot share assessments, plans, approvals or audit through it. Sharing across operators requires the customer-hosted collaboration service described in [docs/11](docs/11-collaboration-service.md).

## Quick start

Requirements: a Windows release inside the [supported platform matrix](docs/project/trackers/06-platform-support.csv) (Windows 11 24H2 Enterprise+ or 25H2+, Windows Server 2019/2022/2025, or Windows 10 Enterprise LTSC with ESU), the **.NET 10 Desktop Runtime** (or the self-contained build), and PowerShell 5.1+ with `ExchangeOnlineManagement` for Purview configuration reads. End-of-life releases are refused at startup.

```powershell
# Build and run from source
dotnet build PurviewGovernanceCopilot.sln
dotnet run --project src/PurviewCopilot.UI

# Tests
dotnet test tests/PurviewCopilot.Tests
dotnet test tests/PurviewCopilot.Service.Tests

# SBOM and release provenance (after building the setup installer)
./scripts/New-ReleaseProvenance.ps1 -Version 1.0.0 -Files dist/Purview-Deployment-Governance-Assistant-Setup.exe
```

No tenant yet? Open **Assessment → Load sample tenant**: the entire workspace (scores, findings, plan, reports) runs against clearly-labelled demo data.

## Connect a tenant

1. **Settings → Certificate lifecycle → Create** — generates a 4096-bit RSA self-signed certificate in `CurrentUser\My` and fills in the thumbprint.
2. Register the certificate on an Entra app registration and grant:
   - The read-only Graph permissions in [`GraphPermissionManifest`](src/PurviewCopilot.Application/Auth/GraphPermissionManifest.cs): `Organization.Read.All`, `User.Read.All`, `Group.Read.All`, `Application.Read.All`, `Domain.Read.All`, `Policy.Read.All`, `RoleManagement.Read.Directory`, `SecurityEvents.Read.All`, `SecurityIncident.Read.All`, `AuditLog.Read.All`, `Reports.Read.All`, `DeviceManagementManagedDevices.Read.All`, `Sites.Read.All`, `Team.ReadBasic.All`. Provisioning resolves the role ids from the tenant's Graph service principal, so the list cannot drift from the code.
   - `Exchange.ManageAsApp` (Office 365 Exchange Online) with the service principal added to the **Compliance Administrator** role.
3. Grant admin consent, then **Test connection**.
4. **Assessment → Discover tenant**.

The wizard's checked steps and the full permission rationale are in [`docs/05-admin-guide.md`](docs/05-admin-guide.md).

## Privacy by design

Every prompt and every assessment summary passes through a local detector (email, phone, national ID, payment card with Luhn validation, IBAN, JWT, bearer token, AWS key, private key, connection-string secret, tenant GUID/domain, SharePoint URL) before transmission. Modes: **Redact**, **Mask**, **Tokenize** (reversible locally), **Block**. Secrets and credentials are blocked outright in Block mode. The exact sanitized prompt is shown for review, and every decision plus every provider attempt is written to the local audit log. Cloud AI can be disabled; offline mode restricts calls to local providers.

## Repository layout

```
PurviewGovernanceCopilot.sln
src/
  PurviewCopilot.Domain/          # models, scoring, privacy detection (no I/O)
  PurviewCopilot.Application/     # modules, assessment, planning, approvals, AI orchestration, reports
  PurviewCopilot.Infrastructure/  # Graph, PowerShell, SQLite, certificates, Key Vault, AI providers
  PurviewCopilot.Collaboration/   # shared EF Core store, seven-role RBAC, tenant isolation, audit chain
  PurviewCopilot.Service/         # optional customer-hosted ASP.NET Core collaboration API
  PurviewCopilot.UI/              # WPF shell, dashboards, pages (MVVM)
  PurviewCopilot.Cli/             # headless `pgc assess` / `pgc snapshot` / `pgc decision-pack` / `pgc verify-audit`
tests/
  PurviewCopilot.Tests/           # desktop tests (4 Windows-only DPAPI tests skipped elsewhere)
  PurviewCopilot.Service.Tests/   # store, HTTP API and client tests
docs/                             # architecture, design, security, guides, trackers
installer/                        # Inno Setup EXE installer definition and build script
dist/                             # built EXE setup + SHA-256 (unsigned unless a certificate is supplied)
.github/workflows/                # CI build/test/publish and CodeQL
```

## Headless CLI

`src/PurviewCopilot.Cli` runs the same `GovernanceWorkspace` pipeline for scheduled tasks and pipelines:

```powershell
dotnet run --project src/PurviewCopilot.Cli -c Release -- assess --demo --format json --out report.json
dotnet run --project src/PurviewCopilot.Cli -c Release -- assess --tenant <id> --client <app-id> --thumbprint <thumbprint> --format pdf
dotnet run --project src/PurviewCopilot.Cli -c Release -- verify-audit
```

`--demo` scores the built-in sample tenant, so the command works without a tenant. A live run reuses the certificate in `CurrentUser\My`, stores evidence in `%LOCALAPPDATA%\PurviewGovernanceCopilot` (override with `--data-dir`), and writes Html, Json, Csv, Markdown, Pdf, Docx or Xlsx. It never applies changes, and exits non-zero on failure.

## Documentation

| Document | Contents |
| --- | --- |
| [01 Solution architecture](docs/01-solution-architecture.md) | Layers, folder structure, module and plugin architecture, deployment modes |
| [02 Detailed design](docs/02-detailed-design.md) | Database schema, API/Graph surface, UI wireframes |
| [03 Security architecture](docs/03-security-architecture.md) | Auth, certificate lifecycle, AI privacy, threat model, security review |
| [04 User guide](docs/04-user-guide.md) | Every screen, end to end |
| [05 Admin guide](docs/05-admin-guide.md) | Deployment, Intune/MECM, install, upgrade, operations, troubleshooting |
| [06 Roadmap](docs/06-roadmap.md) | Completed phases and the remaining work with reasons |
| [Project trackers](docs/project/trackers/00-dashboard.md) | Canonical dashboard, requirements, Purview capabilities, Entra permissions, test evidence, risks, platform support and release gates |
| [10 Security assurance](docs/10-security-assurance.md) | SDL/SSDF mapping, threat model and release security sign-off |
| [11 Collaboration service](docs/11-collaboration-service.md) | Customer-hosted service: deployment, Entra setup, roles, endpoints, database and limits |
| [12 Windows installer guide](docs/12-windows-installer-guide.md) | EXE setup build, per-user install, upgrade, uninstall and optional signing |
| [13 Release documentation review](docs/13-release-documentation-review.md) | G11 documentation coverage and static accessibility evidence, with remaining limits |
| [Fabric and OneLake transition assessment](docs/project/fabric-onelake-transition-assessment.md) | Verified Fabric and OneLake governance capabilities, the gaps, licensing, roles, sequence and approvals, checked 9 December 2026 |
| [Microsoft lifecycle alignment](docs/project/microsoft-lifecycle-alignment.md) | Dated Purview and Defender changes to 2027: what retires, what replaces it, status and sources, checked 9 December 2026 |
| [Remaining audits](docs/project/remaining-audits-dec2026.md) | PowerShell invocation, SQLite lifetime and keys, composition root, dependencies and secret redaction, with the fixes and the unverified parts |
| [Owner runbook](docs/project/runbooks/owner-runbook-dec2026.md) | One ordered runbook for the owner: the Windows smoke dispatch, the manual installer upgrade, and the live tenant runs for IDN-01, IDN-02, IDN-03, ARC-05 and DEP-03, with exact commands, what to record and the tracker rows each closes |
| [Owner run pack](docs/project/owner-run-pack-dec2026.md) | The four portal packs the owner must run by hand (DSC-11, DSC-15, DSC-16, AIA-02); the ordered procedure for everything else is the owner runbook |
| [Final reconciliation](docs/project/final-reconciliation-dec2026.md) | The trackers reconciled against the proof, the 11 owner-run rows, the gates and what must not be claimed, 9 December 2026 |
| [SECURITY.md](SECURITY.md) | Vulnerability disclosure and the severity bug bar |

## Status

Version **1.0.0** — 160 tracked requirements: 108 Tested, 1 Tested-Local, 2 Tested-Contract, 24 Simulated, 12 Implemented, 4 Implemented-Pending-Owner-Validation, 4 Guided-Manual and 5 Not-in-scope-by-owner-decision; buildable, tested and runnable. Status lives only in the [project dashboard](docs/project/trackers/00-dashboard.md). Assessment, scoring, planning, approval, backup, simulation, reporting, AI failover and privacy guard are implemented and covered by tests. The local audit log is hash-chained and verifiable from Settings, AI failover probes provider health and cools down failed providers, and the lab client secret is DPAPI-protected at rest. Deployment exports a reviewed PowerShell script built from real Purview cmdlets, a reversal script and a portable JSON plan that can be imported on another workstation. Settings includes an Authentication Provisioning Center that can create the app registration, service principal, certificate, Graph permissions and consent in one guided flow (dry run first), and certificate generation supports RSA 2048/3072/4096 and ECC P-256/P-384. Deployment now adds a six-phase production rollout: simulate, per-phase backup (including a full label/DLP/retention object export), separation-of-duties approval, an opt-in live executor behind automatic safety gates, and post-deployment validation. Live execution is off at every start and no live tenant was available to verify it. See the trackers for the precise boundary.

The application is read-only by default and requires no administrator rights: certificates install per-user and data is stored in `%LOCALAPPDATA%\PurviewGovernanceCopilot`.
