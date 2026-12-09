# Owner run pack — December 2026

**Purpose:** one document for the owner to run the evidence this sandbox cannot produce. It covers
the 11 open requirement rows, the Windows smoke run at HEAD and the manual installer pass.
**Written:** 9 December 2026. **Baseline:** `main` @ `9513a7a`.

Nothing here was executed. Every step below produces evidence that a later session records; no row
changes status until the run is on record.

## 0. Ground rules

- Use a **disposable or pilot tenant** and test users only. Never production content, never a
  production approval.
- **Never record a secret.** No token value, client secret, certificate password or PFX. Record the
  app id, the thumbprint and the tenant id only.
- **Record the commit.** Every run names the commit it ran from. Windows evidence applies only to that
  commit.
- **One run, one evidence folder.** Use `C:\evidence\<yyyy-mm-dd>-<row>\` for each row (for example
  `C:\evidence\2026-12-10-INS-07\`).
- **Do not enable Actions for more than one approved dispatch.** Disable it again immediately after.

## 1. Where every result is recorded

| File | What to change |
| --- | --- |
| `docs/project/trackers/04-test-evidence.csv` | Add one `TE-2xx` row per run: row ids, kind, file or command, what it proves, the command, the result with the date and host, the date. |
| `docs/project/trackers/01-requirements.csv` | Set the row's `status` and `verification`, put the proof in `test_evidence`, and set `review_date` to the run date. Keep the `Missing proof:` sentence only while proof is missing. |
| `docs/project/trackers/08-completion-ledger.md` | Remove the row from the open table and note the closing evidence. |
| `docs/project/trackers/00-dashboard.md` | Update the status counts, the evidence index and the test totals. |
| `docs/project/trackers/07-release-gates.md` | Update G2 for a smoke run and G10 for the installer pass. |
| `NEXT-SESSION.md` | Add a dated section with the run result and the new baseline commit. |
| `docs/project/trackers/08-master-prompt-audit.md` | Update section 7, the open-items table. |

A row moves to `Tested` only when a run proves its whole acceptance criterion. A partial run keeps
its current status and adds the evidence.

## 2. Part A — Windows smoke run at HEAD (do this first)

Why first: it is the cheapest action and the only one that gives executed evidence at the current
commit. It covers 20 facts, including `TE-196` (Approvers page) and the three PowerShell-runner facts
in `TE-199`.

**Prerequisites:** owner approval for one dispatch; repository Actions enabled for that dispatch only;
access to the GitHub repository.

1. Confirm the current `main` commit: `git rev-parse --short HEAD` on `main`.
2. `gh workflow enable ui-smoke.yml`
3. `gh workflow run ui-smoke.yml --ref main`
4. Watch the run: `gh run list --workflow ui-smoke.yml --limit 1` then `gh run watch <run-id>`.
5. Download the results: `gh run download <run-id> -n ui-smoke-results -D C:\evidence\<date>-smoke`.
6. `gh workflow disable ui-smoke.yml`, then disable Actions again at the repository level.

**Expected evidence:** the run id, the commit, the TRX file, and `Passed: 20, Failed: 0`. If a fact
fails, keep the failure output: it is the useful part.

**Where to record:** a new `TE` row citing the run id, commit, TRX file and the 20/20 result; G2 in
`07-release-gates.md`; the smoke counts in `00-dashboard.md`. `TE-196` and `TE-199` get the run id.

**Stop condition:** if the workflow definition itself needs a change, stop and record why. Do not edit
the workflow and rerun in the same approval.

## 3. Part B — Manual installer pass (`INS-07`, G10)

**Prerequisites:** a clean Windows 11 VM with no prior install and no
`%LOCALAPPDATA%\PurviewGovernanceCopilot`; the captured setup EXE (55,418,616 bytes, SHA-256
`a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`) and the next build for the
upgrade step. Full detail: `docs/project/runbooks/release-and-installer-validation.md` section B.

1. Verify the hash: `Get-FileHash .\Purview-Deployment-Governance-Assistant-Setup.exe -Algorithm SHA256`
   → must equal the value above.
2. Silent install: `Start-Process ... -Wait -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/LOG="%TEMP%\pgc-install.log"'`
   → exit 0; the program file exists under `%LOCALAPPDATA%\Programs`; Start Menu shortcut present;
   Apps & features shows version 1.0.0.
3. Launch the installed app. Go to Dashboard, Settings, AI providers and About. Switch theme.
   → the window opens and stays open; no start-up error dialog; the About page shows the product name
   and the lion mark.
4. Seed data: save a settings change and a tenant. `%LOCALAPPDATA%\PurviewGovernanceCopilot` now holds
   the database and the key file. Hash both files.
5. Upgrade in place over 1.0.0 with the next build, without uninstalling.
   → exit 0; the app opens; the saved tenant and settings are still shown; the database and key hashes
   are unchanged; Apps & features shows the new version.
6. Uninstall silently (`unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`).
   → exit 0; the program folder and shortcut are gone; Apps & features no longer lists the product;
   `%LOCALAPPDATA%\PurviewGovernanceCopilot` still exists.
7. Reinstall.
   → exit 0; the app opens and still shows the saved tenant.

**Expected evidence:** install, upgrade, uninstall and reinstall logs; hash output for the EXE, the
database and the key file; screenshots of About, Settings after upgrade, and Apps & features.

**Where to record:** a new `TE` row for `INS-07`; the `INS-07` row moves to `Tested` with the run
reference; G10 in `07-release-gates.md`; the ledger.

## 4. Part C — Live tenant block

Run in this order. `IDN-01` unblocks three rows. Full detail:
`docs/project/runbooks/windows-live-tenant-execution.md`.

**Prerequisites:** a disposable tenant; an app registration with the certificate; admin consent; one
test user; a Windows host with the repository built.

### C1. `IDN-01` — interactive sign-in

1. On Windows, open Settings → Authentication Provisioning Center and run the interactive bootstrap,
   or start the app's interactive sign-in.
2. If the WAM broker is unavailable, accept the browser fallback and record that choice.
3. Sign in as the test user.

**Expected:** a signed-in identity and a successful Graph tenant read. **Evidence:** the sign-in
result, the method used (WAM or browser), the error text if it failed. **Record:** `IDN-01` row and a
`TE` row.

### C2. `IDN-02` — role claim at sign-in

1. Assign the test user to one of the seven app roles in the enterprise application.
2. Sign in again and read the role claim the app receives.

**Expected:** the claim maps to the assigned role and to the matching permissions. **Evidence:** the
role assignment screenshot, the claim value, and the page that reflects the role. **Record:** `IDN-02`
row; `TE` row.

### C3. `IDN-03` — separate identities

1. List the user sign-in identity and the automation app registration.
2. Compare their credentials and permissions.

**Expected:** no shared credential and no privilege coupling. **Evidence:** both permission lists side
by side. **Record:** `IDN-03` row; `TE` row.

### C4. `SRV-07` — production shared session

1. Start the collaboration service against the pilot store.
2. Sign in from the desktop with the test user, select the shared tenant.
3. Publish one assessment and one plan, start the approval, then approve it with the returned stamp.

**Expected:** the records exist server-side, tenant-scoped, with audit rows; the approval carries the
current stamp. **Evidence:** assessment id, plan id, approval state and stamp, service audit rows.
**Record:** `SRV-07` row; `TE` row; G5.

### C5. `ARC-05` — SDK versus REST

1. REST baseline (variable unset):
   `pgc snapshot --tenant <id> --client <app> --thumbprint <thumb> --out C:\evidence\<date>-arc05\snapshot-rest.json`
2. SDK run in a fresh shell with `$env:PURVIEW_GRAPH_TRANSPORT = 'sdk'`, same arguments, output
   `snapshot-sdk.json`.
3. Compare the two `facts` blocks key by key. Only `transport`, `collectedUtc`, `warningCount` and
   `warnings` may differ. Explain every warning difference.

**Expected:** identical facts on both transports, REST captured first. **Evidence:** both JSON files
and a one-line-per-key comparison. **Record:** `ARC-05` row moves to `Tested`; `TE` row; note the
result in the `D-11` decision row.

### C6. `DEP-03` — apply, verify, rollback

1. In the approved window, enable live execution for one reviewed phase only.
2. Apply one reversible phase to the disposable tenant.
3. Verify the expected object exists.
4. Roll it back with the reviewed reversal script.
5. Confirm the tenant returned to its starting state.

**Expected:** apply and rollback both exit 0; the object appears and then disappears; the phase log and
audit rows exist. **Evidence:** phase log, before/after object identifiers, verification output,
rollback output. **Record:** `DEP-03` row moves to `Tested`; `TE` row; G7 note.

**Stop condition:** any irreversible operation, any production tenant, or any unapproved plan. Stop and
record the refusal.

## 5. Part D — Portal packs (guided manual)

No API exists for these. One portal session each; file the evidence with the date, the account and the
tenant.

### D1. `DSC-11` — Compliance Manager and Defender for Cloud Apps

1. Purview portal → Compliance Manager → read the current score and the improvement-action count.
2. Defender portal → Cloud apps → Connected apps → count the connectors.
3. Record both values.

**Evidence:** the score, the action count, the connector count, with the date and account. Note that
Defender for Cloud Apps file policies retire on 6 January 2027 (SharePoint and OneDrive) and 30 April
2027 (non-Microsoft), so the connector list will change.

### D2. `DSC-15` — Data Map on an existing account

1. Purview portal → Data Map on an **existing** account only. Do not create a new one: support ends
   12 November 2027.
2. Record sources, scans, collections or domains, data products, lineage and data quality.
3. Label the result **existing account / maintenance / transition planning** and pair it with the
   [Fabric and OneLake transition assessment](fabric-onelake-transition-assessment.md).

**Evidence:** the inventory and the label. **Record:** `DSC-15` row; `TE` row.

### D3. `DSC-16` — four missing workloads

For Adaptive Protection, Information Barriers, PAM and Data Security Investigations, record for each:
licensed (yes/no), configured (yes/no), enabled (yes/no), the role that can read it, and the expected
state (policies in force, barriers in force, eligible requests, open investigations).

**Evidence:** one screenshot or export per workload with the date. **Record:** `DSC-16` row; `TE` row.

### D4. `AIA-02` — Security Copilot

1. In the Security Copilot portal, run one representative prompt.
2. Record the session id, the prompt and the answer.
3. Note that the Graph beta route needs an SCU workspace and the Security Copilot Contributor role.

**Evidence:** session id, prompt, answer, date. **Record:** `AIA-02` row; `TE` row.

## 6. What to return

- A folder per row: `C:\evidence\<date>-<row>\`.
- One short note per row: commit, host, tenant, what ran, expected vs actual, and any failure text.
- The evidence rows filled as described in section 1.

A later session turns the returned packs into tracker changes. Until then, no row changes status and
the release decision stays **not releasable**.
