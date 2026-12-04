# Completion ledger — Partial, Unsupported and Blocked requirements

Status counts on 4 December 2026: 104 Tested, 14 Implemented, 25 Simulated, **8 Partial**,
**8 Unsupported**, **1 Blocked** (160 total). The product-owner decision of 28 November moved
Legacy packages and automatic updates out of scope, deferred Authenticode signing, added the EXE setup and
the disclaimer gate, and left the compiled setup artifact blocked on Windows CI.

This ledger exists so no Partial, Unsupported or Blocked requirement is left implicit, and so the
next action is unambiguous. A requirement may only leave this list with real code and a test that
exercises it; the blocker column says what this repository cannot supply on its own.

## Partial (8)

| Requirement | What is already real | Exact blocker to completion | What closes it |
| --- | --- | --- | --- |
| `CHG-05` | The gate labels every plan operation reversible, restorable or irreversible, names irreversible ones and blocks until risk acceptance; `IrreversibilityGateTests` (7) cover it, authentication provisioning reuses the check, and imported packages cannot hide a delete behind the reversible default (`DeploymentScriptTests`). | No operation in this repository deletes content, releases a hold or applies encryption, so no catalog recommendation may be flagged destructive; doing so blocked the protective controls that prevent loss. | A real non-restorable operation in a live tenant, or an owner decision that CHG-05 stays gate-only. |
| `DSC-11` | Secure score and Defender XDR incident counts are collected from Graph v1.0; `CPM-09` scores the incident signal. | The Compliance Manager score has no public API at all, so it is reported unavailable rather than estimated, and no supported API enumerates Defender for Cloud Apps connectors. | A Microsoft-published Compliance Manager API and a live tenant run. |
| `DEP-03` | Review, modify, three-stage approval and pre-change backup are implemented and tested; apply is gated to script generation. | No Windows host, live tenant or signing certificate exists here, so no apply or rollback can be executed and observed. | Execute apply → verify → rollback against a disposable tenant from a Windows host. |
| `ARC-01` | Solution targets .NET 10 LTS per `PLT-05`; Release build is clean. | The criterion names .NET 9. It cannot be satisfied as written without reverting the platform decision, and criteria must not be rewritten to match the build. | Owner decision: supersede the criterion with `PLT-05`, or change the platform. |
| `ARC-05` | Graph is consumed through typed `HttpClient` calls to v1.0/beta REST. | The Microsoft Graph SDK is not referenced; adopting it is a code change, but the SDK calls would still need a tenant to verify. | Migrate collection to `Microsoft.Graph` and verify against a tenant. |
| `IDN-02` | All seven roles and the permission matrix are enforced by the collaboration service, and the desktop now uses the same seven role names with legacy `Administrator` values preserved; `UserRoleAlignmentTests` (4), `TenantAccessTests` (5), the SQLite legacy-role reload and `UserRoleClaimsTests` (5) cover claim mapping, the alias and fail-closed unknowns. | No interactive Entra identity exists, so app-role claims cannot be mapped to those roles at sign-in. | `IDN-01`, seven app-role definitions and claim-to-membership mapping. |
| `IDN-03` | Certificate-based app-only automation identity exists. | There is no interactive user identity to separate from the automation registration. | `IDN-01`, then a separation test proving no shared credential or permission set. |
| `SRV-07` | Typed collaboration client with `If-Match`, staged approval, audit and members, plus `DesktopPublisher` mapping local assessments and plans to the service contract; eleven end-to-end HTTP tests. | The WPF screens still use local services; shared-mode sign-in needs `IDN-01`. | `IDN-01`, then wire sign-in, tenant selection, publish and approve through the client. |

## Unsupported (8)

| Requirement | Why it is not supported |
| --- | --- |
| `AIA-02` | Microsoft Security Copilot has no implemented API integration. The Graph beta session/prompt resources exist but need an SCU workspace and live role; see the requirement row. |
| `ARC-02` | WinUI 3 was not chosen: it could not be built or verified in this environment, so the shell is WPF with UI-agnostic core layers. |
| `IDN-01` | Interactive Entra SSO through WAM needs the `Azure.Identity.Broker` package and a Windows broker; the browser fallback exists as the Interactive auth mode. See the requirement row for the exact next step. |
| `INS-02` | Superseded by the product-owner decision: only the installable EXE setup is distributed. |
| `SEC-11` | Deferred by the product owner: production Authenticode signing is optional, and no certificate exists; unsigned builds must never be described as publisher-verified. |
| `SEC-16` | Excluded by the product owner: manual versioned releases only; no hosted manifest, custom update server, in-app auto-check or auto-install. |
| `DSC-15` | Data Map and Unified Catalog (sources, scans, collections, products, lineage, quality) are absent — the largest Purview coverage gap. |
| `DSC-16` | Adaptive Protection, Information Barriers, PAM and Data Security Investigations are absent. |

## Blocked (1)

| Requirement | Blocker |
| --- | --- |
| `INS-07` | No Windows host or Inno Setup compiler exists in this sandbox, so the EXE setup has not been compiled. CI installs Inno Setup 6.3.3 and builds it on windows-latest; that artifact and an install result must be recorded before this is complete. |
