# Owner run pack — December 2026

**Purpose:** the four portal packs the owner must run by hand. No supported API exists for these rows.
**Written:** 9 December 2026. **Baseline:** `main` @ `35554bb`.

The ordered procedure for everything else — the Windows smoke dispatch, the manual installer pass and
the live tenant rows (`IDN-01`, `IDN-02`, `IDN-03`, `ARC-05`, `DEP-03`) — is
[`runbooks/owner-runbook-dec2026.md`](runbooks/owner-runbook-dec2026.md). That runbook also holds the
recording table and the worked example. This pack does not repeat them.

## Ground rules

- Use a **disposable or pilot tenant** and test users only. Never production content, never a
  production approval.
- **Never record a secret.** No token value, client secret, certificate password or PFX. Record the
  app id, the thumbprint and the tenant id only.
- **Record the commit.** Every run names the commit it ran from.
- **One run, one evidence folder.** Use `C:\evidence\<yyyy-mm-dd>-<row>\` for each row.

## Part D — Portal packs (guided manual)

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

## What to return

- A folder per row: `C:\evidence\<date>-<row>\`.
- One short note per row: commit, host, tenant, what ran, expected vs actual, and any failure text.
- The evidence rows filled as the runbook's recording table says.

A later session turns the returned packs into tracker changes. Until then, no row changes status and
the release decision stays **not releasable**.
