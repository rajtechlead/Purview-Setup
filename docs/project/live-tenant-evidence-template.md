# Live tenant evidence — `<date>-live`

Fill this in during the live tenant runs. One copy per tenant and per date. Send it back with the
evidence files named below. Never record a token, secret, PFX or password.

Steps: [owner runbook](runbooks/owner-runbook-dec2026.md) steps 3 to 7, and
[windows-live-tenant-execution.md](runbooks/windows-live-tenant-execution.md) for the commands.

## Who and where

| Field | Value |
| --- | --- |
| Date and time (UTC) | |
| Operator | |
| Windows build (`winver`) | |
| Commit under test (`git rev-parse --short HEAD`) | |
| Tenant name | |
| Tenant id | |
| Application (client) id | |
| Certificate thumbprint | |
| Tenant type (disposable / pilot) | |
| Approved change window | |

## `IDN-01` — interactive sign-in

| Check | Result |
| --- | --- |
| Sign-in method used (WAM / browser fallback) | |
| Signed in as (UPN) | |
| Graph tenant read completed | yes / no |
| Error text, if any | |

Evidence: the sign-in screen and the signed-in tenant page.

## `IDN-02` — role claim at sign-in

| Check | Result |
| --- | --- |
| Role assigned (`Approver` or other) | |
| Claim the app received | |
| Permissions the claim maps to | |
| Page that reflects the role | |

Evidence: the role-assignment output, the claim value, a screenshot of the page.

## `IDN-03` — separate identities

| Check | Result |
| --- | --- |
| Automation app id and credential type | |
| User sign-in credential type | |
| Shared credential between them | none / list |
| Permissions on the automation registration | |

Evidence: both permission lists side by side.

## `ARC-05` — SDK versus REST

| Check | Result |
| --- | --- |
| REST snapshot file | |
| SDK snapshot file | |
| `facts` identical key by key | yes / no |
| Keys that differ, and why | |
| Warning text from each file | |
| Transport printed by each console | |

Evidence: `snapshot-rest.json`, `snapshot-sdk.json`, the comparison.

## `DEP-03` — apply, verify, rollback

| Check | Result |
| --- | --- |
| Plan id and phase name | |
| Approvals present (stages and quorums) | |
| Apply exit code | |
| Verification output | |
| Rollback exit code | |
| Tenant back to its starting state | yes / no |

Evidence: the phase log, before and after object identifiers, verification output, rollback output.

## Result

| Row | Result | Notes |
| --- | --- | --- |
| `IDN-01` | pass / fail | |
| `IDN-02` | pass / fail | |
| `IDN-03` | pass / fail | |
| `ARC-05` | pass / fail | |
| `DEP-03` | pass / fail | |

| Field | Value |
| --- | --- |
| Every row above passed | yes / no |
| Failure text for each failed row | |
| Repeat for one new run needed | yes / no |

The recording session turns each pass into a `TE` row, sets the requirement row's status and the
counts, and updates the gates. Do not change a tracker from the evidence alone.
