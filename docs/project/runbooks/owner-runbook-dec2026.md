# Owner runbook — smoke, installer and live tenant, December 2026

**Ordered runbook for the evidence this repository cannot produce itself.** Run the steps in order:
each later step depends on the one before it.
**Written:** 9 December 2026. **Pin every run to a commit.** **Baseline:** `main` @ `35554bb`.

Nothing here has been executed except step 1, which passed on 9 December 2026. No row changes
status until its run is on record.

## Before you start

- **Pin the commit.** Run `git rev-parse --short HEAD` on `main`. Write it in every evidence note.
  Windows evidence applies only to that commit.
- **Use a disposable or pilot tenant.** Never production content, never a production approval.
- **Never record a secret.** No token value, client secret, certificate password or PFX. Record the
  app id, the certificate thumbprint and the tenant id only.
- **One folder per step:** `C:\evidence\<yyyy-mm-dd>-<step>\`.
- **Actions stay off** except during step 1, and are disabled again at its end.

## Where each result is recorded

| File | What changes |
| --- | --- |
| `docs/project/trackers/04-test-evidence.csv` | One new row with its 8 columns: `test_id` (next free id, `TE-201` today), `requirement_ids`, `level`, `automation` (a test file that exists), `expected_result`, `command`, `last_result` (start with `Pass` only on a pass), `run_date`. |
| `docs/project/trackers/01-requirements.csv` | `status`, `verification`, `test_evidence`, `review_date`; delete the `Missing proof:` sentence when the row closes. |
| `docs/project/trackers/08-completion-ledger.md` | Delete the row, decrement the section heading count, and update the status-count sentence at the top. |
| `docs/project/trackers/00-dashboard.md` | The `Progress` table count and share for both statuses, the `108 Tested requirements` figure, the `Open-item ledger` counts, and `Last verified`. |
| `docs/project/trackers/07-release-gates.md` | G4's count line; G2 after step 1, G10 after step 2, G5 and G7 after the live runs. |
| `README.md`, `NEXT-SESSION.md`, `08-master-prompt-audit.md`, `final-reconciliation-dec2026.md`, `09-suggested-next-steps.md` | The stated counts, the open-row figure and any sentence that says a row "stays" its old status. |

The exact before and after values for one row are in the
[owner run pack](../owner-run-pack-dec2026.md), section 1.1.

A row moves to `Tested` only when the run proves its whole acceptance criterion. A partial run keeps
the current status and adds evidence.

## Step 1 — Windows `ui-smoke` dispatch

**State:** done. Run 10 (`48400276694`) passed 20/20 on `main` @ `35554bb` on 9 December 2026. Run
this step again only after code or page changes.

1. Ask the owner to approve one dispatch. Enable repository Actions for that dispatch only.
2. `gh workflow enable ui-smoke.yml`
3. `gh workflow run ui-smoke.yml --ref main`
4. `gh run list --workflow ui-smoke.yml --limit 1`
5. `gh run watch <run-id>`
6. `gh run download <run-id> -n ui-smoke-results -D C:\evidence\<date>-smoke`
7. `gh workflow disable ui-smoke.yml`, then turn repository Actions off again.

**Record:** run id, commit, the TRX `Counters` line, and the TRX SHA-256.
`Get-FileHash .\ui-smoke-results.trx -Algorithm SHA256`

**Closes:** the smoke evidence for `PLT-02` and `GOV-01` at that commit (`TE-196`, `TE-199`,
`TE-200`). No requirement changes status; G2 is updated.

**If a fact fails:** keep the failure text, fix the cause, ask for one new approved dispatch. Do not
edit the workflow and rerun under the same approval.

## Step 2 — Manual installer upgrade pass

**Closes `INS-07`; closes G10.**

**Need:** a clean Windows 11 VM with no prior install and no
`%LOCALAPPDATA%\PurviewGovernanceCopilot`; the setup EXE from the CI run you are validating, with its
size and SHA-256 read from that run's artifact page or `SHA256SUMS`; the next build for the upgrade.
The value in [`release-and-installer-validation.md`](release-and-installer-validation.md) (55,418,616
bytes, SHA-256 `a95c2e25…`) is an example from ci run 151, not a requirement.

1. `Get-FileHash .\Purview-Deployment-Governance-Assistant-Setup.exe -Algorithm SHA256`
   → must equal the hash you recorded for that artifact.
2. Install:
   `Start-Process .\Purview-Deployment-Governance-Assistant-Setup.exe -Wait -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/LOG="%TEMP%\pgc-install.log"'`
   → exit code 0; the EXE exists under `%LOCALAPPDATA%\Programs`; Start Menu shortcut present;
   Apps & features shows version 1.0.0.
3. Launch the installed app. Visit Dashboard, Settings, AI providers and About. Switch theme.
   → the window opens and stays open; no start-up error dialog.
4. Seed data: save a settings change and a tenant. Then hash the data files:
   `Get-ChildItem "$env:LOCALAPPDATA\PurviewGovernanceCopilot" | Get-FileHash -Algorithm SHA256`
5. Upgrade in place over 1.0.0 with the next build (same command as step 2, no uninstall).
   → exit 0; the app opens; the saved tenant and settings are still shown; the database and key
   hashes are unchanged; Apps & features shows the new version.
6. Uninstall:
   `Start-Process "$env:LOCALAPPDATA\Programs\Purview Deployment & Governance Assistant\unins000.exe" -Wait -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART'`
   → exit 0; program folder and shortcut gone; Apps & features no longer lists the product;
   `%LOCALAPPDATA%\PurviewGovernanceCopilot` still exists.
7. Reinstall (same command as step 2).
   → exit 0; the app opens and still shows the saved tenant.

**Record:** install, upgrade, uninstall and reinstall logs; the four hashes (EXE, database, key,
upgraded database and key); screenshots of About, Settings after upgrade, and Apps & features; exit
codes. **Closes:** `INS-07` → Tested; G10 → Pass; ledger row removed.

## Step 3 — `IDN-01` interactive sign-in

**Need:** the certificate installed in `CurrentUser\My`; the app registration with admin consent; one
test user.

1. Start the app and open **Settings → Authentication Provisioning Center**.
2. Run the interactive bootstrap. The app opens a browser sign-in (the current fallback). WAM is not
   wired because the `Azure.Identity.Broker` package is not referenced.
3. Sign in as the test user and let the tenant read complete.
4. Record whether the browser fallback was used, or that WAM was unavailable.

**Record:** the sign-in result, the method, the tenant name and id, the error text if any. Never the
token. **Closes:** `IDN-01` → Tested. It unblocks `IDN-02`, `IDN-03` and `SRV-07`.

## Step 4 — `IDN-02` role claim at sign-in

**Closes `IDN-02`.**

1. Assign the test user to one app role, for example `Approver`:

   ```powershell
   Connect-MgGraph -Scopes 'Application.Read.All','AppRoleAssignment.ReadWrite.All','User.Read.All'
   $sp   = Get-MgServicePrincipal -Filter "appId eq '<app-id>'"
   $role = $sp.AppRoles | Where-Object { $_.DisplayName -eq 'Approver' }
   $user = Get-MgUser -UserId '<upn>'
   New-MgServicePrincipalAppRoleAssignedTo -ServicePrincipalId $sp.Id -PrincipalId $user.Id `
     -ResourceId $sp.Id -AppRoleId $role.Id
   Get-MgUserAppRoleAssignment -UserId $user.Id
   ```

2. Sign in again as that user.
3. Read the role claim the app receives (Settings shows the signed-in role, or the tenant profile in
   the app after sign-in).
4. Check that the role maps to the matching permissions and that the page reflects it.

**Record:** the role assignment output, the claim value, and the screen showing the role. **Closes:**
`IDN-02` → Tested.

## Step 5 — `IDN-03` separate identities

**Closes `IDN-03`.** Run after step 3.

1. Compare the user sign-in identity with the automation app registration:

   ```powershell
   Get-MgServicePrincipalAppRoleAssignment -ServicePrincipalId '<automation-sp-id>' |
     Select-Object PrincipalDisplayName, AppRoleId
   Get-MgApplication -Filter "appId eq '<automation-app-id>'" |
     Select-Object DisplayName, AppId, PasswordCredentials, KeyCredentials
   ```

2. Confirm the automation registration holds only application permissions with its certificate, and
   the user holds only a delegated sign-in with no certificate.

**Record:** both permission lists side by side and the credential type of each identity. **Closes:**
`IDN-03` → Tested.

## Step 6 — `ARC-05` SDK versus REST

**Closes `ARC-05`.** REST stays the default; the SDK run is a separate process.

1. REST baseline, variable unset:

   ```powershell
   Remove-Item Env:\PURVIEW_GRAPH_TRANSPORT -ErrorAction SilentlyContinue
   dotnet run --project C:\pgc\repo\src\PurviewCopilot.Cli -c Release -- snapshot `
     --tenant <tenant-id> --client <app-id> --thumbprint <thumbprint> `
     --out C:\evidence\<date>-arc05\snapshot-rest.json
   ```

2. SDK run in a fresh shell:

   ```powershell
   $env:PURVIEW_GRAPH_TRANSPORT = 'sdk'
   dotnet run --project C:\pgc\repo\src\PurviewCopilot.Cli -c Release -- snapshot `
     --tenant <tenant-id> --client <app-id> --thumbprint <thumbprint> `
     --out C:\evidence\<date>-arc05\snapshot-sdk.json
   Remove-Item Env:\PURVIEW_GRAPH_TRANSPORT
   ```

3. Compare the `facts` blocks key by key. Only `transport`, `collectedUtc`, `warningCount` and
   `warnings` may differ. Explain every warning difference.

**Record:** both JSON files; a one-line-per-key comparison; the transport line each console printed.
**Closes:** `ARC-05` → Tested; note the result in decision `D-11`.

## Step 7 — `DEP-03` apply, verify, rollback

**Closes `DEP-03`.** Run last. Use the disposable tenant and one reversible phase only.

1. In the app, open **Deployment**, build a plan for one low-risk module, simulate it and get the
   required approvals.
2. Enable live execution for that phase only, inside the approved window.
3. Apply the phase.
4. Verify the expected object exists (portal or Graph read).
5. Run the reviewed reversal script.
6. Confirm the tenant is back to its starting state.

**Record:** the phase log, before/after object identifiers, verification output, the rollback output,
and the audit rows for the phase. **Closes:** `DEP-03` → Tested; G7 note updated.

**Stop immediately** on any irreversible operation, any production tenant, or any plan without the
full approval set. Record the refusal; that is a valid result.

## What this runbook does not close

- `SRV-07` — the shared session still needs a production session built from a signed-in identity
  after step 3, plus the publish and approve run.
- `DSC-11`, `DSC-15`, `DSC-16`, `AIA-02` — the four portal packs, in
  [`owner-run-pack-dec2026.md`](../owner-run-pack-dec2026.md) Part D.
- G12 and G13 — release and pilot verification, which need the owner's release decision.

## After each step

Send back the evidence folder and a short note: commit, host, tenant, what ran, expected versus
actual, and any failure text. A later session turns the notes into tracker changes. Until then no row
changes status and the release decision stays **not releasable**.
