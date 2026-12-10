# Completion ledger — requirements that still owe an owner-run step

Status counts on 10 December 2026: 104 Tested, 1 Tested-Local, 2 Tested-Contract, 24 Simulated,
12 Implemented, 4 Implemented-Pending-Owner-Validation, 4 Guided-Manual and
6 Not-in-scope-by-owner-decision (157 total). Owner decisions D-06 to D-16 still record the
.NET 10 supersession, the gate-only change-safety design, waived code signing, the Windows/Bottles
route, the admin-consent model and the live-tenant test authorisations.

The statuses mean:

- **Tested** — a test on this host proves the criterion; an evidence row names it.
- **Tested-Local** — the parts that can run here are proven; a live step is recorded below.
- **Tested-Contract** — proven against the in-process mock or test host, not a live service.
- **Simulated** — modelled behaviour, no live run (see each row's stated blocker).
- **Implemented** — build- or document-verified only.
- **Implemented-Pending-Owner-Validation** — built and shipped; an owner Windows or live run is the
  only missing proof.
- **Guided-Manual** — the capability is delivered as documented portal steps with roles, expected
  state and evidence, because no supported API exists or no live account is available here.
- **Not-in-scope-by-owner-decision** — the owner excluded it; it is not a defect.

Dated Microsoft changes that affect these rows are recorded with their sources in
[Microsoft lifecycle alignment](../microsoft-lifecycle-alignment.md), checked 9 December 2026.

This ledger lists every row that still owes an owner-run step or carries an owner exclusion. A row
leaves the open list only with real code, a test that exercises it, and the recorded run.

## What closes which status

- The **Tested-Local** rows are proven on this host; one live step named in the row is still open.
- The **Tested-Contract** rows need one live run each, compared with the local contract result.
- The **Guided-Manual** rows need one owner portal session and a recorded evidence pack. The steps,
  roles and evidence are in `docs/05-admin-guide.md`, section "Manual coverage for workloads without
  a supported API".
- The **Implemented-Pending-Owner-Validation** rows need the Windows or live run named in the row.
  The runbooks are `docs/project/runbooks/release-and-installer-validation.md` and
  `docs/project/runbooks/windows-live-tenant-execution.md`.
- The **Not-in-scope-by-owner-decision** rows stay closed until the owner reverses the decision.

## Tested-Local (1)

| Requirement | What is already real | Owner-run step |
| --- | --- | --- |
| `IDN-02` | The seven roles, the permission matrix, legacy-claim mapping, the stored legacy-role reload and the app-role registration payload are all proved locally (TE-165, TE-169, TE-170, TE-175). | Assign a user to one of the seven app roles and show its claim at interactive sign-in; that needs `IDN-01`. |

## Tested-Contract (2)

| Requirement | What is already real | Owner-run step |
| --- | --- | --- |
| `ARC-05` | `GraphSdkTenantCollector` reads the full discovery through `Microsoft.Graph`; `GraphCollectorFactory` keeps REST as the default and selects the SDK with `PURVIEW_GRAPH_TRANSPORT=sdk`; TE-177 proves SDK/REST parity against the in-process mock and TE-191 exports the live comparison input. | Run discovery once with the SDK transport against a disposable tenant and compare it with the REST `pgc snapshot` export. |
| `SRV-07` | Typed client with `If-Match`, staged approval, audit and members; `DesktopSharedSession` publishes assessments and plans and decides approvals; one local test drives it against the real in-process collaboration host (TE-183). | Sign in with a production identity (`IDN-01`), construct the session from it, and run publish → approve on Windows. |

## Guided-Manual (4)

| Requirement | What is already real | Owner-run step |
| --- | --- | --- |
| `DSC-11` | Secure score and Defender XDR incident counts are collected from Graph v1.0; `CPM-09` scores the incident signal and warns when it was not read. Defender for Cloud Apps file policies retire on 6 January 2027 (SharePoint and OneDrive) and 30 April 2027 (non-Microsoft workloads), so the connector count is a moving target. | Read the Compliance Manager score and the Defender for Cloud Apps connector count in the portal and record them with the date; no supported API exists. |
| `DSC-15` | No Data Map or Unified Catalog module exists; the Data Map REST API route is researched and recorded in the requirement row. Data Governance support ends on 12 November 2027, so this stays maintenance and transition planning. | Assess existing Purview accounts with the portal checklist, label them existing account, maintenance and transition planning, and do not create a new legacy account. |
| `DSC-16` | None of Adaptive Protection, Information Barriers, PAM or Data Security Investigations is implemented. | Run the portal checks in the admin guide, record each workload's state, role and licence, and file the evidence. |
| `AIA-02` | No Security Copilot integration is written; the Graph beta session/prompt route and its permission are recorded. | Use Security Copilot in the portal and record the prompts and answers; the API route needs an SCU workspace and a Contributor role. |

## Implemented-Pending-Owner-Validation (4)

| Requirement | What is already real | Owner-run step |
| --- | --- | --- |
| `DEP-03` | Review, modify, three-stage approval, per-stage quorum, plan-hash binding, expiry, drift recheck and pre-change backup are implemented and tested; apply is gated to script generation. | Execute apply → verify → rollback against a disposable tenant from a Windows host. |
| `IDN-01` | The WAM broker options are wired for Windows with the browser fallback behind them (`WindowsBrokerSignIn`, `AuthModeTests`); the package is referenced and the solution builds. | Run a Windows WAM sign-in, or accept the browser fallback, and record the result. |
| `IDN-03` | The certificate app-only automation identity exists. | After `IDN-01`, prove the user sign-in and the automation registration share no credential or permission set. |
| `INS-07` | CI built and uploaded the setup (ci run 151, 55,418,616 bytes, SHA-256 `a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`, artifact `16200512287`), and the automated install/launch/uninstall step passed. | Install, upgrade over a previous version, verify the saved settings and tenant survive, then uninstall and confirm the data directory stays. |

## Not-in-scope-by-owner-decision (5) — closed, not open

These rows are not defects and are not in the open list. Decisions are recorded in
[05](05-risks-decisions.csv): SEC-11 waives code signing (D-08); SEC-16 excludes every automatic
updater; ARC-01 supersedes .NET 9 with .NET 10 LTS (D-06); ARC-02 keeps WPF instead of WinUI 3; and
INS-02 removes the legacy installer packages in favour of the EXE setup.
