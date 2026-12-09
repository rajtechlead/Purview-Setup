# Windows and live-tenant execution runbook

**Status: prepared only — not executed.** No Windows host, Windows VM, test tenant, certificate,
admin consent or live Graph call has been run for this document. Do not mark a requirement Tested
or update test evidence until the returned artifacts in §8 exist and have been reviewed.

This runbook covers the requirements that cannot close from Linux or from the loopback Graph mock:

| Requirement | What this runbook can produce |
| --- | --- |
| `ARC-05` | SDK discovery snapshot compared with the REST snapshot on the tenant |
| `DEP-03` | One approved apply → verify → rollback on a disposable tenant from Windows |
| `IDN-02` | One user assigned to one app role, interactive sign-in and the resulting claim |
| `IDN-03` | Evidence that the interactive user and certificate automation identity are separate |
| `SRV-07` | Desktop sign-in, tenant selection, publish and approve against the collaboration service |
| Simulated discovery rows | A real read-only assessment and its warnings, instead of sample/mock data |
| `INS-07` | An Inno Setup build and a clean install on Windows |

`DSC-11` is **not** covered: Microsoft still publishes no supported Compliance Manager API. Do not
invent a result for it. Interactive sign-in (`IDN-01`) is a prerequisite for `IDN-02`, `IDN-03` and
`SRV-07`; this runbook produces evidence only if that identity path works.

## 1. Guardrails and recorded facts

Use a **disposable Commercial tenant** and a test user. One Global Administrator is needed only for
the consent step; do not store that administrator's password, token or certificate anywhere in the
run artifacts.

Record before touching the tenant:

- Date/time (UTC), operator, approver and the approved change window.
- `git rev-parse HEAD`, app version, Windows build (`winver`), `dotnet --info`.
- Tenant ID, application (client) ID and certificate thumbprint. These are identifiers, not secrets.
- Which transport is being tested: `PURVIEW_GRAPH_TRANSPORT=sdk` or REST (unset).

Do **not** collect or return: PFX files, private keys, client secrets, bearer tokens, administrator
passwords, raw user content or unredacted assessment exports containing personal data.

## 2. Certificate creation

### Preferred: the app's provisioning center

On the Windows guest, open **Settings → Authentication Provisioning Center** and:

1. Connect as the administrator bootstrap and use **Test connection**.
2. Keep the defaults: display name `Purview Deployment & Governance Assistant`, **RSA 4096**,
   **12 months**, environment **Production**. A 10-year certificate needs the explicit
   acknowledgement and is not recommended for this run.
3. Run **Dry run** once. Confirm the planned steps include the certificate, 16 Graph permissions and
   validation, and that no tenant change occurred.
4. Clear **Dry run** and run **Provision authentication** after the disclaimer and production
   confirmation gate pass.
5. Save the generated **rollback script** and record the certificate thumbprint and expiry.
6. Do not export the private key unless the run explicitly requires moving it to another host.

The app creates the certificate in `CurrentUser\My`, keeps the private key with it, uploads only the
public DER to Graph `keyCredentials`, and saves the thumbprint only after `/organization` succeeds.

### Manual fallback: Windows PowerShell

Run in a **Windows PowerShell** session on the disposable guest; `CurrentUser\My` does not require
administrator rights. This creates an
exportable key so a PFX can be moved if needed; the PFX password is operator-supplied and must not
be logged.

```powershell
$cert = New-SelfSignedCertificate `
  -Subject 'CN=Purview Deployment & Governance Assistant' `
  -CertStoreLocation 'Cert:\CurrentUser\My' `
  -KeyAlgorithm RSA -KeyLength 4096 -HashAlgorithm SHA256 `
  -KeyExportPolicy Exportable `
  -KeyUsage DigitalSignature,KeyEncipherment `
  -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.2') `
  -NotAfter (Get-Date).AddMonths(12)

$cert.Thumbprint
Export-Certificate -Cert $cert -FilePath .\Purview.cer | Out-Null

# Only if the PFX must be moved; never write the password to a file or the transcript.
$pfxPassword = Read-Host -AsSecureString 'PFX password'
Export-PfxCertificate -Cert $cert -FilePath .\Purview.pfx -Password $pfxPassword | Out-Null
```

Upload **only `Purview.cer`** to the app registration: **Certificates & secrets → Certificates →
Upload certificate**. Keep `Purview.pfx` off the evidence share.

Verify the public facts without exporting the private key:

```powershell
Get-ChildItem Cert:\CurrentUser\My |
  Where-Object Subject -like '*Purview Deployment*' |
  Format-List Subject, Thumbprint, NotBefore, NotAfter, HasPrivateKey
```

## 3. The 16 Graph app roles and admin consent

These are the exact entries in `GraphPermissionManifest.Provisioned`: 14 read-only discovery roles
from `Required`, plus the two approval-mail roles from `ApprovalMail` that the Approvers page cannot
work without. Provisioning resolves each name to the role id published by the tenant's Microsoft
Graph service principal and does not hardcode role GUIDs, so both mail permissions are declared and
admin-consented by the same run — no manual portal step.

| # | Graph application permission | Used for |
| --- | --- | --- |
| 1 | `User.Read.All` | User, guest and MFA registration counts |
| 2 | `Group.Read.All` | Group counts for exposure and sharing checks |
| 3 | `Application.Read.All` | App registrations, service principals and credential expiry |
| 4 | `Organization.Read.All` | Tenant identity and subscribed licence SKUs |
| 5 | `Domain.Read.All` | Verified domain names |
| 6 | `Policy.Read.All` | Conditional Access policy coverage |
| 7 | `RoleManagement.Read.Directory` | Directory roles, standing assignments and PIM eligibility |
| 8 | `SecurityEvents.Read.All` | Secure score |
| 9 | `SecurityIncident.Read.All` | Defender XDR incident counts by status and severity |
| 10 | `AuditLog.Read.All` | Directory audit data used for evidence correlation |
| 11 | `Reports.Read.All` | Mailbox and OneDrive usage reports |
| 12 | `DeviceManagementManagedDevices.Read.All` | Device onboarding coverage |
| 13 | `Sites.Read.All` | SharePoint site counts |
| 14 | `Team.ReadBasic.All` | Team counts |
| 15 | `Mail.Send` | Send approver invitations and approval requests from the configured mailbox |
| 16 | `Mail.Read` | Read approver replies as the fallback approval/denial channel (app-wide; scope the mailbox and review with the customer) |

`Exchange.ManageAsApp` is **not** one of the 16 Graph roles. The manual Purview/Compliance PowerShell
fallback also needs that Exchange permission and a Compliance Administrator role assignment; add it
only if the run is meant to exercise the compliance enrichment, and record it separately.

### Primary consent path: programmatic app-role assignments

The provisioning center calls `GrantGraphAdminConsentAsync`, which:

1. Finds the Microsoft Graph service principal (`appId 00000003-0000-0000-c000-000000000000`).
2. Reads its published `appRoles` and resolves all 14 names.
3. Posts one `appRoleAssignments` entry per role to the new service principal.
4. Treats an existing assignment as success, so a retry is idempotent.

Verify the grant without exposing a token:

```text
GET https://graph.microsoft.com/v1.0/servicePrincipals/{new-service-principal-id}/appRoleAssignments
```

Return the count (must be 14) and each `appRoleId`; do not return the access token.

### Fallback link: tenant admin consent

The app's `AdminConsentLink.Build` produces a tenant-specific, secret-free URL:

```text
Commercial / GCC:
https://login.microsoftonline.com/<tenant-id>/v2.0/adminconsent?client_id=<application-client-id>

GCC High / DoD:
https://login.microsoftonline.us/<tenant-id>/v2.0/adminconsent?client_id=<application-client-id>
```

The link carries only the tenant and application IDs and has no redirect URI. A Global
Administrator (or Privileged Role Administrator where permitted) opens it, signs in once and
approves the requested permissions. Record the timestamp and a screenshot of the success page; do
not record the administrator's credentials.

Use the link only when the programmatic grant fails. After either path, re-run **Test connection**,
then re-read `appRoleAssignments`; if the programmatic path was interrupted, a retry completes the
remaining assignments without duplicating them.

## 4. Quickemu: authoritative full-Windows path

Use Quickemu when a full Windows desktop is needed for the app, certificate store, DPAPI, browser
consent and live tenant work. Quickemu is a Linux host tool; it is not available inside the gVisor
workspace. Commands vary by Quickemu release; check `quickemu --help` on the host.

### Host preparation

```bash
# Debian/Ubuntu example; use the host distribution's packages.
sudo apt update
sudo apt install quickemu qemu-system-x86 ovmf

# Confirm the host has the acceleration Quickemu expects (KVM recommended).
ls -l /dev/kvm
quickemu --version
```

If `/dev/kvm` is unavailable, do **not** present the run as representative. Use the repository's TCG
harness in §5 for the WPF smoke suite only, or restore a Windows host with virtualisation enabled.

### Create and boot the VM

```bash
# Place the Windows ISO outside the repository.
quickemu --vm windows-11.conf --iso /path/to/Win11_24H2.iso
```

Follow the Quickemu prompt/definition steps (Windows 11 needs its TPM/Secure Boot settings). Once
installed, boot it with:

```bash
quickemu --vm windows-11.conf --display sdl
```

Inside Windows:

1. Install the **.NET 10 SDK**, Git and a browser.
2. Install **Inno Setup 6.3+** only if the run includes `INS-07`.
3. Clone the exact commit under test, outside any OneDrive-synced folder:

   ```powershell
   git clone https://github.com/rajtechlead/Purview-Setup.git C:\pgc\repo
   git -C C:\pgc\repo checkout <recorded-commit>
   dotnet --info
   ```

4. Build and run the UI:

   ```powershell
   dotnet build C:\pgc\repo\src\PurviewCopilot.UI\PurviewCopilot.UI.csproj -c Release
   dotnet run --project C:\pgc\repo\src\PurviewCopilot.UI\PurviewCopilot.UI.csproj -c Release
   ```

5. Create the certificate by §2, run the provisioning center by §3, and save the rollback script.
6. For `ARC-05`, run the read-only `snapshot` export twice, REST first and then the SDK, by the
   **ARC-05: SDK versus REST** sequence below. Keep both JSON files.

7. For `DEP-03`, enable live execution only inside the approved window, apply the reviewed phase,
   verify the expected object, then roll it back. Capture the phase log, before/after identifiers,
   verification output and rollback output. Never use production content.
8. For `IDN-02`/`IDN-03`/`SRV-07`, assign one test user to one app role, complete interactive
   sign-in, publish one assessment to the collaboration service, approve it and record the claim and
   audit rows. Use a separate automation identity/certificate for `IDN-03`.

### IDN-02 and IDN-03: role assignment and the two identities

Assign the test user to one app role, then read the claim the app receives at sign-in:

```powershell
Connect-MgGraph -Scopes 'Application.Read.All','AppRoleAssignment.ReadWrite.All','User.Read.All'
$sp   = Get-MgServicePrincipal -Filter "appId eq '<app-id>'"
$role = $sp.AppRoles | Where-Object { $_.DisplayName -eq 'Approver' }
$user = Get-MgUser -UserId '<upn>'
New-MgServicePrincipalAppRoleAssignedTo -ServicePrincipalId $sp.Id -PrincipalId $user.Id `
  -ResourceId $sp.Id -AppRoleId $role.Id
Get-MgUserAppRoleAssignment -UserId $user.Id
```

Compare the user identity with the automation app registration:

```powershell
Get-MgServicePrincipalAppRoleAssignment -ServicePrincipalId '<automation-sp-id>' |
  Select-Object PrincipalDisplayName, AppRoleId
Get-MgApplication -Filter "appId eq '<automation-app-id>'" |
  Select-Object DisplayName, AppId, PasswordCredentials, KeyCredentials
```

Record the claim value and both permission lists. The automation registration must hold only
application permissions with its certificate; the user must hold only a delegated sign-in with no
certificate.

### ARC-05: SDK versus REST

REST stays the default transport (D-11). `PURVIEW_GRAPH_TRANSPORT` is read once per process, so the
SDK run is a separate invocation and nothing in the product, the settings or the data directory is
switched. Run **REST first**: if the SDK run then fails or differs, the REST baseline is already on
record and the difference cannot be mistaken for a collection failure.

1. REST baseline with the variable unset:

   ```powershell
   Remove-Item Env:\PURVIEW_GRAPH_TRANSPORT -ErrorAction SilentlyContinue
   dotnet run --project C:\pgc\repo\src\PurviewCopilot.Cli -c Release -- snapshot `
     --tenant <tenant-id> --client <app-id> --thumbprint <thumbprint> `
     --out C:\evidence\<run-id>\snapshot-rest.json
   ```

2. SDK run in a fresh shell, or after setting the variable:

   ```powershell
   $env:PURVIEW_GRAPH_TRANSPORT = 'sdk'
   dotnet run --project C:\pgc\repo\src\PurviewCopilot.Cli -c Release -- snapshot `
     --tenant <tenant-id> --client <app-id> --thumbprint <thumbprint> `
     --out C:\evidence\<run-id>\snapshot-sdk.json
   Remove-Item Env:\PURVIEW_GRAPH_TRANSPORT
   ```

3. `snapshot` only collects and writes facts. It saves no assessment, writes no report and makes no
   tenant change; the console prints the transport so each file is self-identifying.

4. Compare the two files. Only the envelope (`transport`, `collectedUtc`, `warningCount`,
   `warnings`) may differ. `collectedUtc` and `warnings` deliberately sit outside `facts`, so a diff
   of the facts shows discovery differences only and warnings are compared once, from
   `warnings`/`warningCount`, never a second time inside the facts. Every key below must match.

   | Fact group | Keys | Expected on both transports |
   | --- | --- | --- |
   | Identity | `tenantId`, `tenantName`, `tenantDomain` | Identical |
   | Licences | `licenses` (part number, consumed, enabled) | Identical, same order |
   | Directory | `usersEnabled`, `guests`, `groups`, `servicePrincipals`, `directoryRoles`, `globalAdministrators` | Identical |
   | Credentials | `servicePrincipalsWithSecrets`, `appRegistrationsWithSecrets` | Identical |
   | Access | `conditionalAccessPolicies*`, `mfaRegistrationPercent`, `pimEnabled` | Identical |
   | Defender | `defenderSignalsCollected`, `defenderActiveIncidents`, `defenderHighSeverityIncidents` | Identical, and `defenderSignalsCollected` true for both |
   | Scores | `secureScorePercent`, `complianceScorePercent` | Identical |
   | Workloads | `exchangeMailboxes`, `sharePointSites`, `oneDriveAccounts`, `teamsCount`, `devicesOnboarded` | Identical, including any zero the tenant really has |
   | Purview | `sensitivityLabelCount`, `labelPolicyCount`, `autoLabelingRuleCount`, `labelEncryptionInUse`, `dlpPolicyCount`, `dlpEnforcedCount`, `retentionPolicyCount`, `retentionLabelCount`, `insiderRiskPolicyCount`, `communicationCompliancePolicyCount` | Identical |
   | Audit | `unifiedAuditEnabled`, `auditRetentionDays`, `auditAlertPolicyCount` | Identical |
   | DSPM | `dspmEnabled`, `dspmForAiEnabled`, `dspmSignalsCollected`, `dspmEvidenceSource`, `dspmEvidenceUri`, `dspmEvidenceUtc`, `dspmAttestedBy`, `dspmAttestationNote` | Identical, including an unread feed staying false |
   | Copilot | `copilotLicenses`, `copilotGovernanceControls`, `aiGovernancePolicyConfigured` | Identical |

5. Treat any `warnings` difference as a finding to explain, not noise: the two collectors are
   expected to report the same unread feeds. Record the warning text from both files next to the
   fact diff.

6. **Evidence gap.** The export and the mock parity test (TE-191) prove the export contract and that
   the two collectors agree in-process. They do not prove the SDK path on a real tenant, so `ARC-05`
   stays Tested-Contract until both exports come from the same disposable tenant at the recorded commit
   inside the approved window, `facts` matches key for key, and a reviewer signs the diff. Do not
   promote the row from a single transport, from a mock run, or from the export existing.

7. **Transport rollback.** There is nothing persisted to roll back: unset
   `PURVIEW_GRAPH_TRANSPORT` (or close the shell) and Graph discovery is REST again. Confirm it with
   one more `snapshot` run: the console must print `Transport   : rest`. Do not edit settings, the
   data directory or any endpoint to force the transport; if the SDK run cannot be reverted to REST
   that way, stop and record a failure instead of continuing.

## 5. Bottles/Wine: UI-only, non-authoritative

Bottles is a Wine prefix manager, not a Windows kernel. WPF, CNG certificate stores and DPAPI do
not behave as they do on Windows. **Do not use Bottles/Wine output to close `DEP-03`, certificate,
DPAPI, `INS-07`, `IDN-02/03` or `SRV-07`.** It may be used only for an exploratory UI check, and
must be labelled non-authoritative.

```bash
flatpak install flathub com.usebottles.bottles
flatpak run com.usebottles.bottles
```

Create a Bottle named `Purview`, choose Windows 10/11, then run the Windows **.NET 10 SDK** installer
inside that Bottle and launch the UI from a terminal in the Bottle. Capture the Wine/Bottles console
output. If WPF or the certificate store fails, stop and use Quickemu; do not patch around Wine with a
claimed Windows result.

## 6. Existing TCG harness (fallback for the WPF smoke suite)

The repository already contains `scripts/windows-vm/` for software-emulated QEMU. It is useful when
KVM is unavailable, but it boots headless (`-display none`) and runs only the WPF smoke suite; it is
**not** a live-tenant or interactive-desktop harness.

```bash
scripts/windows-vm/run-ui-smoke.sh \
  --image /path/to/windows.qcow2 \
  --user Administrator \
  --ssh-key ~/.ssh/pgc_windows
```

Follow `scripts/windows-vm/README.md` for the one-time Windows image and OpenSSH preparation. This
run returns `artifacts/windows-vm/results/ui-smoke.trx` and `artifacts/windows-vm/logs/`. It does not
create a certificate or contact a tenant.

## 7. Logs and results to return

Create one evidence folder (`C:\evidence\<run-id>` on Windows) and return the files below. Use a
redacted copy; never include private keys, passwords or tokens.

Return [`../live-tenant-evidence-template.md`](../live-tenant-evidence-template.md) filled in, so each
run has the same shape of record.

### A. Host and build identity

- `quickemu --version` or Bottles/Flatpak version; host OS and kernel.
- Windows `winver` screenshot/text, `Get-ComputerInfo` summary, `dotnet --info`.
- `git -C C:\pgc\repo rev-parse HEAD` and `git status --short` (must be clean for the commit under
  test; record any intended local change).
- App version and the exact transport value used.

### B. Certificate and app registration

- Certificate subject, thumbprint, `NotBefore`, `NotAfter`, `HasPrivateKey` and store location
  (`CurrentUser\My`). **No PFX and no private key.**
- `.cer` public certificate only.
- Application/client ID, service-principal ID and tenant ID (identifiers).
- The rollback script generated by provisioning (review it; it contains no secret, but check before
  sharing).

### C. Consent and permissions

- `appRoleAssignments` count (must be 14) and the resolved role names/IDs.
- The consent URL used, timestamp and consent success screenshot if the fallback link was used.
- The provisioning step list and status text, including any warning that consent fell back to manual.
- No bearer token, no admin password, no client secret.

### D. Windows test results

```powershell
dotnet test C:\pgc\repo\tests\PurviewCopilot.UI.SmokeTests\PurviewCopilot.UI.SmokeTests.csproj `
  -c Release --logger "trx;LogFileName=windows-ui-smoke.trx" `
  --results-directory C:\evidence\<run-id>
```

Return the TRX, console output, and a screenshot of the Assessment/Dashboard pages if visual layout
is part of the claim. Record whether the Assessment row-carried Learn command opened Help with the
module selected.

### E. Tenant assessment and deployment evidence

- `snapshot-rest.json` and `snapshot-sdk.json`, plus a fact-by-fact comparison (every `facts` key,
  the warning text from each file, and any difference) taken from the ARC-05 sequence in §4.
- The assessment PDF/JSON export, with tenant identifiers and personal data reviewed/redacted.
- `dotnet run --project C:\pgc\repo\src\PurviewCopilot.Cli -c Release -- verify-audit` output.
- For `DEP-03`: the approved plan, pre-change backup, phase log, apply output, verification output,
  rollback output and final state.
- For `IDN-02/03`: the role assignment, sign-in result, claim values and proof that the automation
  certificate is a separate identity.
- For `SRV-07`: the publish/approve requests and responses, plus audit rows.
- For `INS-07`: the built setup hash and a clean-install/uninstall log (no signing claim).

### F. Failure logs

- Quickemu terminal output and the VM's `C:\evidence` logs; Bottles/Wine console output if used.
- Application/event-log errors, provisioning step failures and any Graph error text.
- PowerShell transcript only if it contains no secrets; otherwise provide the relevant redacted
  command output.

Package the folder with a checksum manifest and a short `README.txt` stating date, commit, Windows
build, tenant classification (disposable test), transport, and which rows the evidence is intended
to support. Do not change tracker statuses from this runbook alone; review the artifacts first.

## 8. Return checklist

- [ ] No secrets, PFX, private keys, tokens or admin passwords in the evidence folder.
- [ ] Commit and Windows build recorded.
- [ ] Certificate thumbprint/expiry and public `.cer` present.
- [ ] All 16 Graph app roles evidenced by the app registration and/or assignments, including
      `Mail.Send` and `Mail.Read` for the approval workflow.
- [ ] Consent path and timestamp recorded.
- [ ] REST and SDK `snapshot` exports present for `ARC-05`, with REST captured first and the fact
      diff recorded.
- [ ] Windows smoke TRX present; no claim made beyond what it covers.
- [ ] Apply/verify/rollback output present before any `DEP-03` claim.
- [ ] Each intended tracker row has a named artifact and reviewer.
