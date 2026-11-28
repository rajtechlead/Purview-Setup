# Completion ledger — Partial, Unsupported and Blocked requirements

Status counts on 28 November 2026: 68 Tested, 49 Implemented, 20 Simulated, **13 Partial**,
**7 Unsupported**, **1 Blocked** (157 total). `SEC-17` moved from Partial to Implemented when the
release job gained checksums and attested provenance, so the open list is 12, not 15.

This ledger exists so no Partial, Unsupported or Blocked requirement is left implicit, and so the
next action is unambiguous. A requirement may only leave this list with real code and a test that
exercises it; the blocker column says what this repository cannot supply on its own.

## Partial (12)

| Requirement | What is already real | Exact blocker to completion | What closes it |
| --- | --- | --- | --- |
| `DSC-08` | Controls `DSP-01`…`DSP-03`, `AIG-01`…`AIG-03`; the demo snapshot exercises both pass and fail paths. | Microsoft Graph exposes no stable tenant flag for "DSPM enabled" or "DSPM for AI enabled". Inferring it from licences or DLP presence would be a guess, not discovery. | A confirmed Graph or PowerShell source for both flags, plus an E5 tenant run. |
| `DSC-11` | Secure score is collected from Graph; `CPM-01` warns when the compliance score is absent. | Defender product/integration signals are not ingested and the Compliance Manager score has no public Graph endpoint used here. | Confirmed Defender and Compliance Manager APIs, a licence that exposes them, and a live tenant run. |
| `DEP-03` | Review, modify, three-stage approval and pre-change backup are implemented and tested; apply is gated to script generation. | No Windows host, live tenant or signing certificate exists here, so no apply or rollback can be executed and observed. | Execute apply → verify → rollback against a disposable tenant from a Windows host. |
| `SAF-02` | Backup validation, readiness verdict and manual restore checklist; `RollbackTests` (6). | Automatic restore needs a payload-specific reversal per object type, and executing it needs a live tenant. | Reversal executors for each managed object type plus a live restore rehearsal. |
| `SEC-16` | HTTPS manifest, version/URL validation, SHA-256 check, optional RSA-PSS signature; `UpdateCheckerTests` (10). | No Authenticode certificate, no hosted manifest, and the WPF shell does not yet pass a publisher key. | Certificate, published manifest, shell wiring, and a signed install test on Windows. |
| `ARC-01` | Solution targets .NET 10 LTS per `PLT-05`; Release build is clean. | The criterion names .NET 9. It cannot be satisfied as written without reverting the platform decision, and criteria must not be rewritten to match the build. | Owner decision: supersede the criterion with `PLT-05`, or change the platform. |
| `ARC-05` | Graph is consumed through typed `HttpClient` calls to v1.0/beta REST. | The Microsoft Graph SDK is not referenced; adopting it is a code change, but the SDK calls would still need a tenant to verify. | Migrate collection to `Microsoft.Graph` and verify against a tenant. |
| `IDN-02` | All seven roles and the permission matrix are enforced by the collaboration service; `CollaborationClientTests` cover role refusals. | No interactive Entra identity exists, so app-role claims cannot be mapped to the seven roles; the desktop still has four local roles. | `IDN-01`, seven app-role definitions, claim-to-membership mapping, and desktop role alignment. |
| `IDN-03` | Certificate-based app-only automation identity exists. | There is no interactive user identity to separate from the automation registration. | `IDN-01`, then a separation test proving no shared credential or permission set. |
| `CHG-05` | Reversibility is declared per operation and the gate blocks irreversible work until risk acceptance; `IrreversibilityGateTests`. | The catalog has no legal-hold, disposition, deletion or encryption operations, so those effects cannot be marked truthfully. Labelling existing "keep" policies would be false evidence. | Real operations for those four effects, classification and gate tests, and tenant verification. |
| `GOV-01` | Nine guided answers, 19 glossary terms, seven-stage learning path and three hands-on labs; `OnboardingGuideTests` (7). | The multi-step onboarding wizard is not built. | Wizard UI plus a Windows render check. |
| `MON-05` | Offline CSV/JSON audit parsing, analysis and CLI report with seven tests. | No WPF import/preview/drill-down/export/delete path, no encrypted import history, no column mapping or large-file streaming. | Complete the WPF vertical slice, persistence and acceptance tests from the unified delivery prompt; tenant APIs are not required. |
| `SRV-07` | Typed collaboration client with `If-Match`, staged approval, audit and members; eight end-to-end HTTP tests. | The WPF screens still use local services; shared-mode sign-in needs `IDN-01`. | `IDN-01`, then wire sign-in, tenant selection, publish and approve through the client. |

## Unsupported (7)

| Requirement | Why it is not supported |
| --- | --- |
| `AIA-02` | Microsoft Security Copilot has no implemented API integration. |
| `ARC-02` | WinUI 3 was not chosen: it could not be built or verified in this environment, so the shell is WPF with UI-agnostic core layers. |
| `ARC-08` | The optional SQL Server port is not implemented; only SQLite is available. |
| `IDN-01` | Interactive Entra SSO through WAM with browser fallback is absent; only app-only certificate auth and a secondary browser credential exist. |
| `DSC-15` | Data Map and Unified Catalog (sources, scans, collections, products, lineage, quality) are absent — the largest Purview coverage gap. |
| `DSC-16` | Adaptive Protection, Information Barriers, PAM and Data Security Investigations are absent. |
| `UX-07` | No accessibility review against the implemented XAML has been performed; notes exist but no keyboard, contrast, automation-name or screen-reader evidence. |

## Blocked (1)

| Requirement | Blocker |
| --- | --- |
| `SEC-11` | Code signing. The build and CI can sign when a certificate is supplied, but no certificate exists, so nothing is signed. This is an external input, not a code gap. |
