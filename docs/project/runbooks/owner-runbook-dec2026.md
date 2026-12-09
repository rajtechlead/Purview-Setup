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

The tracker guards in `TrackerIntegrityTests` fail when these files disagree, so change them in one
commit. A dry run on 9 December 2026 found that the first version of this table named the wrong CSV
columns and missed four files.

| File | Exact edit |
| --- | --- |
| `docs/project/trackers/04-test-evidence.csv` | Add one row with its 8 columns in this order: `test_id` (next free id — `TE-201` today; ids are not sequential), `requirement_ids` (`IDN-01`; ranges such as `AIA-06..AIA-10` are allowed), `level` (reuse an existing value: `Unit`, `Integration`, `UI smoke`, `Component`, `Simulation`, `Artifact`, `CLI`, `Contract`, `Release scan` or `Static/configuration`; there is no `Manual` level, so a live tenant run uses `Integration`), `automation` (a path to a test file that exists — the guard checks it), `expected_result`, `command`, `last_result` (start it with `Pass` only when the run passed), `run_date` (`yyyy-mm-dd`). |
| `docs/project/trackers/01-requirements.csv` | 13 columns; change only `status`, `verification`, `test_evidence` and `review_date`. Keep the `Missing proof:` sentence while the row is open. When the row closes, delete that sentence and state what the run proved. |
| `docs/project/trackers/08-completion-ledger.md` | Delete the row from its status table — the guard fails on a stale row. Decrement the count in that section heading, and update the status-count sentence at the top of the file. The ledger has no column for a closing note; the proof lives in the requirement row and the `TE` row. |
| `docs/project/trackers/00-dashboard.md` | Four places: the `Progress` table count and share for both statuses, the `108 Tested requirements still hold passing evidence` figure in the Evidence index, the `Open-item ledger` row counts, and `Last verified`. Add a clause that names the new `TE` row. |
| `docs/project/trackers/07-release-gates.md` | G4's count line, G2 for a smoke run, G10 for the installer, and G5 when the last live row closes. |
| `README.md` | The `Status` paragraph counts. |
| `NEXT-SESSION.md` | A dated section with the result, and every stated count — the guard reads all of them. |
| `docs/project/trackers/08-master-prompt-audit.md` | Section 7's row and the `11 owner-run rows` figure. |
| `docs/project/final-reconciliation-dec2026.md` | The status table, the open-row count and the evidence-row count. |
| `docs/project/trackers/09-suggested-next-steps.md` | Any sentence that says a row "stays" its old status. |

### Worked example — the dry run for `IDN-01`

`IDN-01` is still `Implemented-Pending-Owner-Validation`. A passing owner sign-in would change these
values, and nothing else:

| File | Before | After |
| --- | --- | --- |
| `01-requirements.csv` | `status` = `Implemented-Pending-Owner-Validation`; `verification` = `Build-verified; owner validation pending`; `test_evidence` ends with `Missing proof: a Windows WAM broker sign-in; ...`; `review_date` = `2026-12-08` | `status` = `Tested`; `verification` = `Owner-run on Windows: browser fallback sign-in`; the `Missing proof:` sentence is replaced by the run result; `review_date` = the run date |
| `04-test-evidence.csv` | 199 rows, last id `TE-200` | one new row `TE-201`: `IDN-01`, `Integration`, `tests/PurviewCopilot.Tests/AuthModeTests.cs`, the expected sign-in result, the command or UI path, `Pass (date, host, tenant id, method)`, the run date |
| `08-completion-ledger.md` | `Implemented-Pending-Owner-Validation (4)` with the `IDN-01` row; top line `4 Implemented-Pending-Owner-Validation` | `(3)`; row deleted; top line `3 Implemented-Pending-Owner-Validation` |
| `00-dashboard.md` | `Tested \| 108 \| 68%`; `Implemented-Pending-Owner-Validation \| 4 \| 3%`; `108 Tested requirements`; `Implemented-Pending-Owner-Validation (4)` in the ledger row | `109 \| 68%`; `3 \| 2%`; `109 Tested requirements`; `(3)` |
| `07-release-gates.md` | G4: `108 Tested ... 4 Implemented-Pending-Owner-Validation` | `109 Tested ... 3 Implemented-Pending-Owner-Validation` |
| `README.md` | `108 Tested ... 4 Implemented-Pending-Owner-Validation` | `109 Tested ... 3 ...` |
| `NEXT-SESSION.md` | the three count sentences | the same three, with 109 and 3 |
| `08-master-prompt-audit.md` | section 7 row for `IDN-01`; `11 owner-run rows` | row marked done; `10 owner-run rows` |
| `final-reconciliation-dec2026.md` | table `108` / `4`; `11 rows carry an open status`; `198 rows` in the evidence index | `109` / `3`; `10 rows`; `199 rows` |

The share column is rounded to a whole percent: 109/160 = 68%, 3/160 = 2%.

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

**Steps:** run section B of [`release-and-installer-validation.md`](release-and-installer-validation.md).
It holds the hash check, the silent install, the launch, the seed data, the in-place upgrade, the
silent uninstall and the reinstall, with the expected result of each. That file is the only copy of
these commands; do not copy them here.

Or run [`scripts/New-InstallerEvidence.ps1`](../../../scripts/New-InstallerEvidence.ps1) from the
repository. It performs those steps and writes the hashes, exit codes and log paths into the evidence
folder in one go. It pauses where a person is needed: saving a tenant, and looking at the upgraded
app.

**What to confirm by eye after the upgrade** (CI cannot check these):

1. Settings still shows the saved tenant and the saved settings change.
2. Every page renders, in both themes.
3. "Apps & features" shows the new version, not 1.0.0.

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
