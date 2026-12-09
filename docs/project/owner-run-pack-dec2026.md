# Owner run pack — December 2026

**Purpose:** one document for the owner to run the evidence this sandbox cannot produce. It covers
the 11 open requirement rows, the Windows smoke run at HEAD and the manual installer pass.
**Written:** 9 December 2026. **Baseline:** `main` @ `35554bb`.

The Windows smoke part is done (run 10, 20/20 at `35554bb`). The ordered version of these steps, with
the exact commands and the rows each result closes, is
[`runbooks/owner-runbook-dec2026.md`](runbooks/owner-runbook-dec2026.md). Every step below produces
evidence that a later session records; no row changes status until the run is on record.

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

A row moves to `Tested` only when a run proves its whole acceptance criterion. A partial run keeps
its current status and adds the evidence.

### 1.1 Worked example — the dry run for `IDN-01`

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

The dry run also found one stale figure outside the pack: the reconciliation said `198 rows` while
the evidence file held 199. It is corrected.

## 2. Part A — Windows smoke run at HEAD (do this first)

Why first: it is the cheapest action and the only one that gives executed evidence at the current
commit. It covers 20 facts, including `TE-196` (Approvers page) and the three PowerShell-runner facts
in `TE-199`.

**Done on 9 December 2026.** Run 10 (`48400276694`) passed 20/20 at `main` @ `35554bb` and the
workflow was disabled again. Keep the steps for the next run; this part needs no repeat now.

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

**Runbook:** [`release-and-installer-validation.md`](runbooks/release-and-installer-validation.md)
section B holds the commands — hash check, silent install, launch, seed data, in-place upgrade, silent
uninstall, reinstall — and the expected result of each. That file is the only copy; this pack and the
owner runbook point at it.

**Which file to install.** Use the setup EXE from the CI run you are validating. Read its size and
SHA-256 from that run's artifact page, or from the `SHA256SUMS` file in the same run. Do not compare
against a fixed value: the setup is rebuilt on every run, so its hash changes. The value in the
runbook's table (55,418,616 bytes, SHA-256 `a95c2e25…`) is an example from ci run 151, not a
requirement.

**What this pack adds: the checks CI cannot make.** The CI job already proves install, start-up, an
in-place upgrade with unchanged database and key hashes, and uninstall. After the upgrade, confirm by
eye:

1. Settings still shows the saved tenant and the saved settings change.
2. Every page renders, in both themes.
3. "Apps & features" shows the new version, not 1.0.0.

**Expected evidence:** the runbook's logs and hashes, plus screenshots of Settings after the upgrade,
About, and Apps & features.

**Where to record:** a new `TE` row for `INS-07`; the `INS-07` row moves to `Tested`; G10 in
`07-release-gates.md`; the ledger.

## 4. Part C — Live tenant block

Run in this order; `IDN-01` unblocks three rows. **Runbook:**
[`windows-live-tenant-execution.md`](runbooks/windows-live-tenant-execution.md) holds the host setup,
the certificate, the 16 Graph roles, consent, the ARC-05 snapshot commands and the evidence checklist.
This pack keeps only what is specific to each row.

**Prerequisites:** a disposable tenant; an app registration with the certificate; admin consent; one
test user; a Windows host with the repository built.

### C1. `IDN-01` — interactive sign-in

**Steps:** open Settings → Authentication Provisioning Center and run the interactive bootstrap, or
start the app's interactive sign-in. Sign in as the test user. If the WAM broker is unavailable,
accept the browser fallback and record that choice.

**Expected:** a signed-in identity and a successful Graph tenant read. **Evidence:** the sign-in
result, the method used (WAM or browser), the error text if it failed. **Record:** `IDN-01` row and a
`TE` row.

### C2. `IDN-02` — role claim at sign-in

**Steps:** assign the test user to one of the seven app roles in the enterprise application. Sign in
again and read the role claim the app receives.

**Expected:** the claim maps to the assigned role and to the matching permissions. **Evidence:** the
role assignment screenshot, the claim value, and the page that reflects the role. **Record:** `IDN-02`
row; `TE` row.

### C3. `IDN-03` — separate identities

**Steps:** list the user sign-in identity and the automation app registration. Compare their
credentials and permissions.

**Expected:** no shared credential and no privilege coupling. **Evidence:** both permission lists side
by side. **Record:** `IDN-03` row; `TE` row.

### C4. `SRV-07` — production shared session

**Steps:** start the collaboration service against the pilot store. Sign in from the desktop with the
test user and select the shared tenant. Publish one assessment and one plan, start the approval, then
approve it with the returned stamp.

**Expected:** the records exist server-side, tenant-scoped, with audit rows; the approval carries the
current stamp. **Evidence:** assessment id, plan id, approval state and stamp, service audit rows.
**Record:** `SRV-07` row; `TE` row; G5.

### C5. `ARC-05` — SDK versus REST

**Steps:** the runbook's "ARC-05: SDK versus REST" sequence — the REST snapshot first, then the SDK
snapshot in a fresh shell, then the key-by-key comparison.

**Expected:** identical facts on both transports, REST captured first. **Evidence:** both JSON files
and a one-line-per-key comparison. **Record:** `ARC-05` row moves to `Tested`; `TE` row; note the
result in the `D-11` decision row.

### C6. `DEP-03` — apply, verify, rollback

**Steps:** the runbook's §4 step 7 — one reviewed phase, live execution enabled only inside the
approved window, apply, verify, roll back with the reviewed reversal script, confirm the tenant
returned to its starting state.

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
