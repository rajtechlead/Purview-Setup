# Completion ledger — Partial, Unsupported and Blocked requirements

Status counts on 6 December 2026: 108 Tested, 12 Implemented, 24 Simulated, **6 Partial**,
**9 Unsupported**, **1 Blocked** (160 total). Owner decisions D-06 to D-16 record the .NET 10
supersession, the gate-only change-safety design, waived code signing, the Windows/Bottles route,
the adminconsent model and the live-tenant test authorisations. The product-owner decision of
28 November moved legacy packages and automatic updates out of scope, added the EXE setup and the
disclaimer gate, and left the compiled setup artifact blocked on Windows CI.

This ledger exists so no Partial, Unsupported or Blocked requirement is left implicit, and so the
next action is unambiguous. A requirement may only leave this list with real code and a test that
exercises it; the blocker column says what this repository cannot supply on its own.

## What can and cannot close locally (6 December 2026)

No remaining Partial, Unsupported or Blocked row can be closed without external input. The last two
Implemented rows with a locally verifiable missing proof were `PLT-02` and `ARC-03`: the current
Windows smoke run rendered the shell and every page and exercised their commands, so both are now
Tested (TE-174, with TE-176 for the Assessment Learn path). The other Implemented rows still need
an independent design/security/threat review, tenant evidence for the CIS mapping, live Intune/MECM
execution, a desktop composition run with no service, an offline published run, a screen-reader
pass or the manual release job.

Two Simulated rows still have locally verifiable proof increments that stop short of their
acceptance criteria:

- `OFF-03` — the Commercial, GCC, GCC High and DoD authority, Graph, scope, compliance and consent
  endpoint contracts are executed locally by `CloudProfileTests` and `AdminConsentLinkTests`
  (TE-04, 12 tests). That proves endpoint selection, not sovereign-cloud behaviour. The criterion now
  requires a live tenant in each supported cloud to acquire a token, read Graph and open the
  compliance connection where defined; that still needs GCC High/DoD tenants, certificates and
  consent.
- `AUT-08` — the provisioning validation flow is locally testable and tested with the fake gateway
  (TE-22, `ProvisioningTests`): the dry-run plan, separation-of-duties and lifetime rules, and the
  `Validate authentication` step are orchestrated in order. `ConnectionVerifierTests` (TE-182) also
  prove the real verifier sends the Bearer token to `/organization?$select=id,displayName`, parses
  the displayed tenant name and reports a 403 as missing `Organization.Read.All` consent; the same
  200/403 paths run through the in-process MockGraph (TE-185). That is response handling, not the live check: a real token and `/organization` response still need a
  live tenant, certificate and admin consent.

Neither row can move status locally, but local contract tests can still reduce risk. That is
different from the genuinely external work: `IDN-02`/`IDN-03` need an interactive Entra identity,
`DEP-03` needs a live tenant and Windows host, `ARC-05` needs live SDK discovery, `DSC-11` needs a
Microsoft API that does not exist, and `INS-07` needs an install/upgrade/uninstall run.

`SRV-07` now has the local shared wiring: the Assessment and Deployment view models accept an
injected `ISharedSession`, publish an assessment or plan through `CollaborationClient` and
start/decide the service's staged approval with its `If-Match` stamp. A local service test drives
that session through the real in-process collaboration host for all four operations. What it does
not prove: the WPF controls were only compiled here, no production session is constructed, and
interactive Entra sign-in (`IDN-01`) is not implemented or live-verified. The desktop therefore
still defaults to local storage and `SRV-07` stays Partial.

The approved Windows runs on 6 December 2026 closed the two Implemented UI rows above.
`ui-smoke` run 9 passed 16/16, and `ci` run 142 passed all 571 desktop, 54 service and 16 smoke
tests on Windows (including the four DPAPI facts) before failing at the Inno Setup bootstrap. On 7
December `ci` run 145 passed 587/587 desktop, 55/55 service and 16/16 smoke tests, compiled and
uploaded the EXE (SHA-256
`f27c9e4214276c4689d7f348fee428b52f213e4403088d8776dfcc6e791caa14`), passed the Trivy scan with 0
findings, and uploaded the CycloneDX SBOM and release manifest. The installer has still not been
installed, upgraded or uninstalled, and no GitHub release or attestation was published, so `INS-07`
stays Blocked and `SEC-17` remains Implemented.

## Partial (6)

| Requirement | What is already real | Exact blocker to completion | What closes it |
| --- | --- | --- | --- |
| `DSC-11` | Secure score and Defender XDR incident counts are collected from Graph v1.0; `CPM-09` scores the incident signal. | The Compliance Manager score has no public API at all, so it is reported unavailable rather than estimated, and no supported API enumerates Defender for Cloud Apps connectors. | A Microsoft-published Compliance Manager API and a live tenant run. |
| `DEP-03` | Review, modify, three-stage approval and pre-change backup are implemented and tested; apply is gated to script generation. | No Windows host, live tenant or signing certificate exists here, so no apply or rollback can be executed and observed. | Execute apply → verify → rollback against a disposable tenant from a Windows host. |
| `ARC-05` | `GraphSdkTenantCollector` uses `Microsoft.Graph` and typed models for the full discovery read; `GraphCollectorFactory` keeps REST as the default and selects the SDK with `PURVIEW_GRAPH_TRANSPORT=sdk`; TE-177 proves parity against the in-process mock. | The SDK path has not been run against a live tenant, so ARC-05 stays Partial until that verification. | A disposable tenant run with the SDK transport selected, compared with the REST run's read-only `pgc snapshot` export (see the Windows live-tenant runbook). |
| `IDN-02` | All seven roles and the permission matrix are enforced by the collaboration service; the desktop uses the same names with legacy `Administrator` values preserved; provisioning now declares the seven enabled, user-assignable app roles with stable GUIDs and only read-only Graph permissions. `UserRoleAlignmentTests` (4), `TenantAccessTests` (5), the SQLite legacy-role reload, `UserRoleClaimsTests` (5) and `ApplicationRoleManifestTests` (4, TE-175) cover the JSON and claim mapping. | No interactive Entra identity exists to assign a role and receive its claim at sign-in. | `IDN-01`, a user assigned to an app role, and the claim wired into the desktop session. |
| `IDN-03` | Certificate-based app-only automation identity exists. | There is no interactive user identity to separate from the automation registration. | `IDN-01`, then a separation test proving no shared credential or permission set. |
| `SRV-07` | Typed client with `If-Match`, staged approval, audit and members; `DesktopSharedSession` publishes assessments/plans and starts/decides approvals; Assessment and Deployment view models accept an injectable session; one local test drives the session against the real collaboration test host. | The WPF controls were compiled but not executed here; no production session is constructed, and interactive sign-in (`IDN-01`) is not implemented or live-verified. | `IDN-01`, then construct a session from the signed-in identity and run the desktop publish/approve flow on Windows. |

## Unsupported (9)

| Requirement | Why it is not supported |
| --- | --- |
| `AIA-02` | Microsoft Security Copilot has no implemented API integration. The Graph beta session/prompt resources exist but need an SCU workspace and live role; see the requirement row. |
| `ARC-02` | WinUI 3 was not chosen: it could not be built or verified in this environment, so the shell is WPF with UI-agnostic core layers. |
| `ARC-01` | Superseded by owner decision D-06: the .NET 9 criterion is replaced by .NET 10 LTS (`PLT-05`), which the Release build and the test suites run on. |
| `IDN-01` | Interactive Entra SSO through WAM needs the `Azure.Identity.Broker` package and a Windows broker; the browser fallback exists as the Interactive auth mode. See the requirement row for the exact next step. |
| `INS-02` | Superseded by the product-owner decision: only the installable EXE setup is distributed. |
| `SEC-11` | Waived by the product owner (decision D-08): code signing is not required; releases rely on SHA-256, SBOM and provenance, and unsigned builds must never be described as publisher-verified. |
| `SEC-16` | Excluded by the product owner: manual versioned releases only; no hosted manifest, custom update server, in-app auto-check or auto-install. |
| `DSC-15` | Data Map and Unified Catalog (sources, scans, collections, products, lineage, quality) are absent — the largest Purview coverage gap. |
| `DSC-16` | Adaptive Protection, Information Barriers, PAM and Data Security Investigations are absent. |

## Blocked (1)

| Requirement | Blocker |
| --- | --- |
| `INS-07` | The sandbox has no Windows host or Inno Setup compiler, so the EXE must come from CI. ci run 142 failed at the Inno Setup bootstrap; the fixed step passed in ci run 145, which uploaded `Purview-Deployment-Governance-Assistant-Setup.exe` (54,437,315 bytes, SHA-256 `f27c9e4214276c4689d7f348fee428b52f213e4403088d8776dfcc6e791caa14`, artifact `16095102315`) after a clean Trivy scan. ci run 150 rebuilt the setup after the icon start-up fix (54,691,263 bytes, SHA-256 `3ad6dfe385ef45268383e2bea495c912679529cad7e03ef56ee43ca3d14a6ab2`, artifact `16112423985`). The `ci` job now silently installs, start-up checks and uninstalls the setup in the same run (TE-190, passed in ci run 151 on 2026-12-08 at `67b5ccb`, which also rebuilt the setup at 55,418,616 bytes, SHA-256 `a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`, artifact `16200512287`), and the manual install/upgrade/uninstall plan is `docs/project/runbooks/release-and-installer-validation.md`; the automated pass is recorded, but until a manual upgrade and data-retention pass is recorded the requirement stays Blocked. |
