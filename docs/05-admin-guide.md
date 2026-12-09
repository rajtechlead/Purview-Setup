# 05 — Admin Guide: Deployment, Operations and Troubleshooting

## 1. Supported platforms

Windows 11 24H2 Enterprise/Education or 25H2+, Windows Server 2019/2022/2025, or Windows 10 Enterprise LTSC with active ESU. The application refuses to start below build 17763, on an end-of-life release or on a Windows 10 Home/Pro edition, and states why. The authoritative matrix is `docs/project/trackers/06-platform-support.csv`. No administrator rights are required: certificates go to `CurrentUser\My`, data to `%LOCALAPPDATA%\PurviewGovernanceCopilot`.

Prerequisites:

- .NET 10 Desktop Runtime (x64) for the framework-dependent build; the self-contained publish needs nothing installed.
- Windows PowerShell 5.1 with `ExchangeOnlineManagement` (`Install-Module ExchangeOnlineManagement -Scope AllUsers`) for Purview configuration reads.
- Outbound HTTPS to `graph.microsoft.com`, `*.ps.compliance.protection.outlook.com`, and any AI endpoint you enable.

## 2. Build and publish

```powershell
dotnet restore PurviewGovernanceCopilot.sln
dotnet build PurviewGovernanceCopilot.sln -c Release
dotnet test tests/PurviewCopilot.Tests -c Release
dotnet publish src/PurviewCopilot.UI -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish
```

Output: `artifacts/publish/PurviewGovernanceCopilot.exe` plus the .NET runtime payload.

For a one-command publish + EXE setup + checksum, run `powershell -File installer/build.ps1 -Version 1.0.0`. Releases are unsigned by owner decision D-08; the SHA-256 and SBOM/provenance are the integrity evidence. No legacy package format is produced.

## 3. Entra app registration and authentication provisioning

### Automated (recommended)

Before a live provisioning run, accept the disclaimer and classify the tenant; the same production-confirmation gate used for deployment applies. Settings → **Authentication Provisioning Center** creates the app registration, enterprise application and service principal, certificate (RSA 2048/3072/4096 or ECC P-256/P-384; 6–120 months) or lab-only secret, owners, least-privilege Graph role assignments and admin consent, then validates the credential. A saved certificate or secret connection is the administrator bootstrap; with none saved, the plug-and-play administrator sign-in is.

That sign-in uses the Microsoft Graph PowerShell public client, which holds no pre-granted application permissions. It therefore asks for the delegated permissions the write needs — `Application.ReadWrite.All`, `AppRoleAssignment.ReadWrite.All`, `Directory.Read.All` and `Organization.Read.All` — and the operator must accept the consent prompt in the browser. The token is kept for the provisioning run, so there is no second prompt. If consent is declined, or the account may not grant it, the wizard says which permissions are missing and leaves provisioning locked; it does not show a raw `403` or `AADSTS65001` error. The same happens if Graph refuses a write mid-run: the step names the missing consent and offers a saved certificate as the alternative.

1. In **Connect a tenant — plug-and-play**, sign in as a tenant administrator. The Windows account prompt chooses the account (the browser prompt on other systems) and the tenant id is detected from it, so nothing has to be typed into the Connection section first. **Test connection** still validates a saved connection when you are reusing one.
2. Choose the method and lifetime, then in the provisioning center choose **Dry run** and run it once; every check must pass and no tenant change occurs. A 10-year certificate needs the acknowledgement checkbox.
3. Clear **Dry run** and **Provision authentication**. The step list shows each Graph action; success fills the tenant id and the new client id into the connection fields, saves the thumbprint (or lab secret) and registers the tenant profile. Connecting a tenant needs no separate approver: the administrator who signs in for it is the one who provisions it. Deployment phases keep the operator/approver separation.
4. Save the generated **rollback script** before rollout. It removes the service principal, application and local certificate.

Client-secret mode is accepted only when Environment is **Lab**, stores the secret through the DPAPI-protected settings store and should not be used for production. Prefer certificate authentication.

### Approvers and approval mail

**Approvers** invites people from the connected tenant to approve changes, mails them the change and
tracks their answer.

1. Set the **mailbox** the registered application sends from and reads replies from, for example
   `approvals@contoso.com`, and the **link base URL** the Approve and Deny buttons point at. Both are
   saved with the settings. The two mail permissions (`Mail.Send`, `Mail.Read`) are already declared
   and admin-consented by the provisioning run, so there is no portal step; `Mail.Read` is
   application-wide, so scope the approval mailbox and review it with the customer.
2. **Load tenant users**, select one, choose a role (change manager, CAB member, governance,
   compliance or risk officer, business owner — administrator roles are refused) and **Invite as
   approver**. The invitation mail carries an accept link.

   The role decides which approval stage that person's answer counts for:

   | Role | Stage |
   | --- | --- |
   | Risk Officer | Security |
   | Compliance Officer | Compliance |
   | Change Manager, CAB Member, Governance Officer, Business Owner | CAB |

   A decision is accepted only while the plan is on that stage. At any other stage the click is
   refused, written to the audit log as `ApprovalStageRefused`, and the message names the roles the
   current stage needs. The link keeps working, so the same person can decide when the plan reaches
   their stage — a business owner cannot satisfy the security gate.

   A plan with no approval request yet, a request that was never submitted or has expired, a plan that
   changed after approval started and an attempt to approve your own request are refused the same
   way: nothing is stored, so the approver keeps their one decision, and the refusal is audited as
   `ApprovalDecisionRefused`.

   The **Invited approvers** list shows the stage each role decides. Under **Approval stages covered**
   the page names the stages that the accepted or verified approvers cover. When no one covers
   security, compliance or CAB, the page shows a warning that names the role to invite. The same
   warning is added to the result of **Send approval request**, so an uncovered stage does not stall
   a plan without notice. The **Deployment** page shows the same coverage and warning above its
   approval buttons, so the gap is visible where the plan is applied.
3. The invited user follows the link (or you paste the token under **Accept invitation**) and then
   **Verify** checks the tenant directory: the account must still exist, be enabled and match the
   invited UPN.
4. **Send approval request** mails every accepted or verified approver the latest change plan: a
   what/why/how summary, the operations, validation, risks and rollback, the plan JSON as an
   attachment, and Approve / Deny / Request changes buttons bound to that approver and that plan.
   The card shows the plan's approval request first and warns when it is not submitted, because no
   click can be recorded until it is. The mail also names the plan's current stage, so the recipient
   knows whether a decision counts now.
5. Decisions return two ways: the buttons land on the configured endpoint (the local listener the
   page can start, for recipients who can reach this workstation, or a customer-hosted endpoint),
   or the approver replies `approved` or `denied` in the first line and **Check replies** records it.
   Each channel is recorded once per approver per plan, and `ApproverInvited`, `ApproverAccepted`,
   `ApproverVerified`, `ApprovalRequestSent` and `ApprovalDecisionRecorded` are written to the
   audit log.

### Manual coverage for workloads without a supported API

Some workloads have no supported API, or need a live account that is not available here. For those,
the product tells you the exact portal check instead of inventing a score. Record the result with the
date, your account and the tenant. These steps close the `Guided-Manual` rows in the completion
ledger.

**Compliance Manager score and Defender for Cloud Apps connectors** (`DSC-11`)

1. **Purview portal → Compliance Manager** → read the current score and the improvement actions.
   No public API exists, so the app reports the score as unavailable and never estimates it.
2. **Defender portal → Cloud apps → Connected apps** → count the connected apps. No supported API
   enumerates them.
3. Record both values, the date and the account in the evidence pack.

**Data Map and Unified Catalog** (`DSC-15`) — existing accounts only

1. Use **Purview portal → Data Map** on an existing account. Do not create a new legacy governance
   account: Microsoft is retiring it on 12 November 2027.
2. Record sources, scans, collections or domains, data products, lineage and data quality, and label
   the result **existing account / maintenance / transition planning**.
3. For a transition plan, list the governance outcomes that must move to Fabric or OneLake, with the
   licensing and sequencing gaps. The verified capabilities and the gaps are in the
   [Fabric and OneLake transition assessment](project/fabric-onelake-transition-assessment.md).
   Do not claim one-to-one parity.
4. The Data Map REST API needs a Purview account; it can be automated only where one exists.

**Adaptive Protection, Information Barriers, PAM and Data Security Investigations** (`DSC-16`)

1. For each workload, record whether it is licensed, configured and enabled, and the role that can
   read it (Compliance Administrator, Insider Risk Management Administrator, Exchange Administrator
   or Purview Administrator as appropriate).
2. Record the expected state: policies in force, barriers in force, eligible PAM requests, open
   investigations.
3. File a screenshot or export per workload with the date. Automating these needs a live tenant and
   a separate permission set per workload.

**Microsoft Security Copilot** (`AIA-02`)

1. Use Security Copilot in the portal: run the prompt, record the session ID and the answer.
2. The Graph beta session and prompt route needs an SCU-provisioned workspace and the Security
   Copilot Contributor role. Record that route on the requirement row; it is not automated.

### Microsoft lifecycle dates that change this work

Checked **9 December 2026**. The full record, with the effect on existing configurations and the
replacement path, is in the
[Microsoft lifecycle alignment](project/microsoft-lifecycle-alignment.md).

| Change | Date | Status | Source |
| --- | --- | --- | --- |
| DSPM classic and DSPM for AI classic retire | By the end of January 2027 | Announced; current DSPM is GA | [DSPM overview](https://learn.microsoft.com/en-us/purview/data-security-posture-management-learn-about) |
| Defender for Cloud Apps file-based DLP policies retire: SharePoint and OneDrive | 6 January 2027 | Announced; replace with Purview DLP or auto-labelling | [Migration guide](https://learn.microsoft.com/en-us/defender-cloud-apps/migrate-file-policies-to-purview) |
| Defender for Cloud Apps file-based DLP policies retire: non-Microsoft workloads | 30 April 2027 | Announced | [Migration guide](https://learn.microsoft.com/en-us/defender-cloud-apps/migrate-file-policies-to-purview) |
| Purview Data Governance (Data Map, Unified Catalog, Workflows) support ends | 12 November 2027 | Announced 12 November 2026; no new accounts | [Data-governance overview](https://learn.microsoft.com/en-us/purview/data-governance-overview) |
| Purview DLP and auto-labelling for non-Microsoft connected apps | New preview 15 March 2027; GA 31 March 2027 | Preview, currently paused | [DLP for connected apps](https://learn.microsoft.com/en-us/purview/dlp-non-microsoft-connected-applications) |

Do not treat these dates as one date. The 6 January 2027 file-policy deadline covers SharePoint and
OneDrive only. The replacement for non-Microsoft apps cannot be configured until the preview restarts
on 15 March 2027.

### Manual fallback

1. **Entra admin center → App registrations → New registration**. Name `Purview Deployment & Governance Assistant`, single tenant, no redirect URI (app-only).
2. **Certificates & secrets → Certificates → Upload certificate**: upload the `.cer` (public key) exported from the app's Settings page.
3. **API permissions → Microsoft Graph → Application permissions**:
   - `Organization.Read.All`
   - `Reports.Read.All` (mailbox and OneDrive usage counts)
   - `User.Read.All`
   - `Group.Read.All`
   - `Application.Read.All`
   - `Domain.Read.All`
   - `RoleManagement.Read.Directory`
   - `Policy.Read.All`
   - `SecurityEvents.Read.All`
   - `SecurityIncident.Read.All` (Defender XDR incident counts)
   - `DeviceManagementManagedDevices.Read.All`
   - `AuditLog.Read.All`
4. **Add permissions → APIs my organization uses → Office 365 Exchange Online → Application permission → `Exchange.ManageAsApp`**.
5. **Grant admin consent** for the tenant.
6. **Entra → Roles and administrators**: assign the app's service principal the **Compliance Administrator** role (or a custom read-only group). Do **not** use Global Administrator.
7. In the app: enter tenant ID, client ID and certificate thumbprint, then **Test connection**.

Least-privilege note: each permission maps to facts in `docs/02-detailed-design.md` §2. Removing a permission degrades those facts and adds a discovery warning; it does not break the assessment.

### Managed identity

For an Azure VM or managed workstation, choose `ManagedIdentity`, optionally supply the user-assigned client ID, and grant the same Graph app roles to the identity. Exchange `Exchange.ManageAsApp` still requires the service principal to exist and hold the compliance role.

## 4. Install options

### EXE setup (primary and only distribution format)

Build the per-user installer with Inno Setup 6.3+:

```powershell
.\installer\build.ps1 -Version 1.0.0
```

Output: `dist\Purview-Deployment-Governance-Assistant-Setup.exe` plus its `.sha256`. It installs
to `%LOCALAPPDATA%\Programs\Purview Deployment & Governance Assistant`, creates Start Menu
shortcuts, offers an unchecked desktop shortcut and registers a normal Windows uninstaller. No
elevation is required.

See [the Windows installer guide](12-windows-installer-guide.md) for prerequisites, silent
switches, verification and upgrade/uninstall.

### Intune (Win32 app)

1. Wrap the setup EXE with the Intune Content Prep Tool, or upload it as a Win32 app.
2. Install command: `Purview-Deployment-Governance-Assistant-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`. The full install, upgrade, uninstall and evidence steps are in [release and installer validation, section B](project/runbooks/release-and-installer-validation.md).
3. Uninstall: the registered Inno Setup uninstaller, or the app entry in **Apps & features**.
4. Detection: product version or `%LOCALAPPDATA%\Programs\Purview Deployment & Governance Assistant\PurviewGovernanceCopilot.exe`.
5. Requirement: 64-bit Windows 10 1809+.

### MECM/SCCM

Create an application from the same setup EXE with the install command above. Deploy only to a
governance workstation collection, not all users, because the tool holds assessment evidence and
AI configuration.

## 5. Upgrade and rollback

- **Deployment rollback**: every phase is backed up before execution. Use **Mark rolled back** for the phase, export the reviewed reversal script from the plan, and restore the named backup. Re-run the assessment afterwards; validation compares labels, DLP, retention and audit against the pre-phase snapshot.
- **Upgrade**: run the newer setup over the installed version. Inno Setup keeps the previous install directory and shortcut tasks; the SQLite database, settings, logs and backups remain in `%LOCALAPPDATA%\PurviewGovernanceCopilot`.
- **Rollback of the application**: uninstall the new version and reinstall the previous signed/approved setup. There is no installer product code and no automatic rollback of the application binaries.
- **Back up before upgrade**: copy `%LOCALAPPDATA%\PurviewGovernanceCopilot` (database plus generated scripts).
- **Uninstall safety**: uninstall removes the application directory only; it never deletes the user-data directory.

### Rehearsing a stored rollback (headless)

Before a change window, prove the rollback against the stored backup and plan without contacting a tenant:

```powershell
pgc rollback-rehearse --backup C:\evidence\backup.json --plan C:\evidence\plan.json --out C:\evidence\rehearsal.json
```

`--backup` is the serialized `ConfigurationBackup` captured before the phase; `--plan` is the `ChangePlan` export. `--out` is optional and writes the full result as JSON (`Rehearsed`, `Summary`, `Steps`, `Errors`, `FinalState`). The command reconstructs the pre-change state, applies the plan in memory, reverses it with the per-object handlers, and compares the final state with the original. It never calls Graph or Purview.

Worked example: a plan updates `Purview/SensitivityLabels/lbl-1` from `enabled: true` to `enabled: false`, and the backup holds the original object.

```text
> pgc rollback-rehearse --backup C:\evidence\backup.json --plan C:\evidence\plan.json --out C:\evidence\rehearsal.json
Backup      : C:\evidence\backup.json
Plan        : C:\evidence\plan.json
Rehearsed   : yes
Summary     : Rollback rehearsed in memory across 1 operation(s); all state restored.
  SensitivityLabel: applied Update Purview/SensitivityLabels/lbl-1.
  SensitivityLabel: reverted Update Purview/SensitivityLabels/lbl-1.
Report      : C:\evidence\rehearsal.json
```

Exit behavior:

| Exit | Meaning | Action |
| --- | --- | --- |
| `0` | Rehearsal succeeded; every operation reversed and the final state matched the backup. | Retain the report as change evidence. |
| `2` | Rehearsal ran but failed: an operation could not be reversed, a delete had no exported object, or the final state differed. | Read `Errors` in the report and fix the backup/plan or the reversal gap; do not rely on this rollback. |
| `1` | The command did not run: missing `--backup`/`--plan`, an unreadable file, invalid JSON or an output-path error. | Correct the input and rerun. No rehearsal result is produced. |

### Module plugins

Put a compiled plugin assembly and its signed manifest in `%LOCALAPPDATA%\PurviewGovernanceCopilot\plugins` and restart the app. A plugin is a public class with a parameterless constructor that implements `PurviewCopilot.Application.Modules.IModule`; it must return a descriptor whose `Key` matches its `Key` property and is registered as `ModuleKey.Custom`. Broken assemblies are skipped and listed in the load result rather than stopping the assessment.

Each `<name>.dll` must ship `<name>.plugin.json`:

```json
{
  "name": "contoso.module",
  "version": "1.2.0",
  "publisher": "Contoso",
  "permissions": ["assessment:read"],
  "sha256": "<lowercase SHA-256 of the dll>",
  "publicKeyPem": "-----BEGIN PUBLIC KEY-----\n...",
  "signature": "<base64 RSA PKCS#1 SHA-256 signature over the raw hash bytes>"
}
```

`assessment:read` is the only permission a module may request. A missing manifest, a hash mismatch, an unknown permission or an invalid/absent signature causes the assembly to be skipped before any code runs — unsigned plugins are not loaded.

**Trust boundary:** loading a plugin executes its code as the signed-in user, so the signature proves integrity and publisher identity, not safety. Install only packages you trust, keep the folder out of shared profiles, and remove the DLL to disable it.

## 6. Operations runbook

| Cadence | Task |
| --- | --- |
| Daily (during rollout) | Review new findings and drift items; confirm no unexpected DLP/audit regression |
| Weekly | Run assessment; export the HTML report to the evidence store; review AI usage and cost |
| Monthly | Check certificate expiry warning; rotate if ≤30 days; review privileged role changes; tune DLP thresholds |
| Quarterly | Re-validate app registration permissions; review audit log export; test restore of a backup |
| Per change | Plan → simulate → per-phase backup → separation-of-duties approval → apply in window → validate → record evidence |
| Per phase | Confirm the previous phase validated; back up tenant objects; execute only the selected phase; export the validation result |

Evidence handling: reports and backups can contain tenant identifiers. Keep them in the compliance evidence store, not in email or git. The app writes nothing to the repo; `assessments/` is git-ignored for the CLI-style workflow.

### Phased production rollout

1. Run an assessment and build a change plan. Only recommendations with mapped operations can be executed; manual steps remain in the plan.
2. On Deployment choose a phase and **Simulate + backup phase**. The phase is failed if simulation fails.
3. **Back up tenant objects** for a full label/DLP/retention export, in addition to the automatic phase backup.
4. Enter an approver and role and **Approve phase**. Self-approval and tenant-administrator roles are rejected.
5. Review the change-management pack and tick **I acknowledge the what-if report**. Enable **live execution this session** only inside the change window; accept the risk when the phase contains destructive operations. **Execute approved phase (live)** runs the reviewed PowerShell with certificate environment variables. The build ships fail-closed and the opt-in is not persisted.
6. The app re-collects the tenant and validates the phase automatically. A failed phase blocks the next phase; correct it or roll back.
7. Repeat in order: discovery, audit/monitoring, information protection, DLP, records, insider risk/AI. Do not combine phases.

If any gate fails (simulation, approval, backup, rollback package, authentication, connectivity, risk), execution is blocked and the reason is listed. No bypass exists in the UI.

### Customer access roles (MSP mode)

When saving a customer tenant, the **Access** field takes `user=Role` assignments separated by semicolons:

| Role | Can do |
| --- | --- |
| Viewer | See the tenant in the list and its portfolio row; cannot activate or deploy |
| Operator | Activate the tenant, assess, plan and execute approved phases; cannot approve |
| Approver | Everything an Operator can do plus phase approval |
| Administrator | Manage the tenant record, assignments and all operations |

The signed-in user is always retained as Administrator, and only an Administrator can change the tenant. Separation of duties still applies: the approver must be a different person from the operator, even with Administrator access. Profiles created before this feature remain limited to their recorded owner.

### Unattended runs (headless CLI)

`src/PurviewCopilot.Cli` exposes the same pipeline for Task Scheduler or a CI job:

```powershell
# Acceptance smoke test with the built-in sample tenant
dotnet run --project src/PurviewCopilot.Cli -c Release -- assess --demo --format json --out C:\evidence\smoke.json

# Live read-only assessment, certificate from CurrentUser\My
dotnet run --project src/PurviewCopilot.Cli -c Release -- assess `
  --tenant <tenant-id> --client <app-id> --thumbprint <thumbprint> `
  --format pdf --out C:\evidence\purview.pdf --org "Contoso"

# Verify the hash-chained audit log
dotnet run --project src/PurviewCopilot.Cli -c Release -- verify-audit
```

Use `--data-dir` to point at a service account's evidence store. The CLI never applies changes, writes the same assessment rows as the desktop app, and returns exit code 0 on success, 1 on failure and 2 when the audit chain is invalid.

## 7. Troubleshooting

| Symptom | Likely cause | Resolution |
| --- | --- | --- |
| `AADSTS700027` / certificate not found | Certificate not in `CurrentUser\My`, or wrong thumbprint | Re-import the PFX; check Settings list; remove spaces from thumbprint |
| `AADSTS700016` | Wrong tenant or client ID | Re-copy from the app registration Overview |
| `Authorization_RequestDenied` on Graph | Missing application permission or consent | Add the permission and grant admin consent |
| Assessment shows Purview facts as zero | Missing `Exchange.ManageAsApp`, no compliance role, or module not installed | Run the generated `Get-PurviewFacts.ps1` manually to read the error; install `ExchangeOnlineManagement` |
| `Get-InsiderRiskPolicy` unrecognised | Tenant not licensed for Insider Risk | Expected; the finding reports the licensing gap |
| Discovery notes about sites/teams/devices | Missing Graph permissions | Add `Sites.Read.All`, `Team.ReadBasic.All`, `DeviceManagementManagedDevices.Read.All` and re-run |
| AI: "No AI providers are enabled" | All providers disabled, or offline mode with no local provider | Enable a provider; start Ollama on `http://localhost:11434` |
| AI: 401/403 from provider | Key missing or invalid | Set the environment variable named in the provider's key reference, restart the app |
| AI: 429/quota | Free tier exhausted | Failover should continue automatically; check the usage panel and provider priority |
| Prompt blocked | Block mode and a secret/tenant identifier detected | Remove the value, or switch to Tokenize for a reviewable sanitized prompt |
| PFX export fails | Certificate has no exportable private key | Recreate the certificate from the app (created exportable) |
| App will not start | OS below build 17763, an end-of-life Windows release, an unsupported edition, or .NET runtime missing | Use a supported OS from `docs/project/trackers/06-platform-support.csv`; install the .NET 10 Desktop Runtime or the self-contained build |
| Report looks stale | Assessment not re-run | Reports are generated from the current assessment only |

## 8. Logs and diagnostics

- Audit log: `audit_log` table (assessment, plan, approval, AI decision, export). Query with any SQLite client.
- AI usage: `ai_usage` table (provider, model, tokens, cost, success, error code).
- Generated PowerShell: `%LOCALAPPDATA%\PurviewGovernanceCopilot\scripts\Get-PurviewFacts.ps1`.
- No telemetry is collected or transmitted.

## 9. Uninstall

Uninstall from **Settings → Apps → Installed apps**, or run the registered `unins000.exe /VERYSILENT`. Then, only when the organisation approves destroying its data, delete `%LOCALAPPDATA%\PurviewGovernanceCopilot` and the per-user certificates (`certmgr.msc` → Personal → Certificates → subject `Purview Deployment & Governance Assistant`). Removing the certificate breaks authentication until a new one is registered.

## 10. Support

Belle-Raja Corp · contact@belle-rajacorp.com
