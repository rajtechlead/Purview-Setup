# Installer evidence — `<date>-INS-07`

Fill this in during the installer pass. Send it back with the logs and screenshots.
Steps: [`runbooks/release-and-installer-validation.md`](runbooks/release-and-installer-validation.md) section B.
`scripts/New-InstallerEvidence.ps1` fills in most of it for you; paste the rest.

## Who and where

| Field | Value |
| --- | --- |
| Date and time (UTC) | |
| Operator | |
| Windows build (`winver`) | |
| Commit under test (`git rev-parse --short HEAD`) | |
| Data directory was empty before the install | yes / no |

## Setup files

| Field | Value |
| --- | --- |
| Setup file name | `Purview-Deployment-Governance-Assistant-Setup.exe` |
| Size in bytes | |
| SHA-256 | |
| Upgrade setup file name | |
| Upgrade size in bytes | |
| Upgrade SHA-256 | |
| Hash source (artifact page or `SHA256SUMS`) | |

## Steps and exit codes

| Step | Exit code | Log path | Notes |
| --- | --- | --- | --- |
| Install | | | |
| Launch | | | window stayed open: yes / no |
| Upgrade in place | | | |
| Uninstall | | | |
| Reinstall | | | |

## Data kept across the upgrade

Run before the upgrade and after it:
`Get-ChildItem "$env:LOCALAPPDATA\PurviewGovernanceCopilot" -File -Recurse | Get-FileHash -Algorithm SHA256`

| File | SHA-256 before upgrade | SHA-256 after upgrade | Same |
| --- | --- | --- | --- |
| database | | | |
| key file | | | |

## The checks CI cannot make (after the upgrade)

| Check | Result |
| --- | --- |
| Settings still shows the saved tenant | yes / no |
| Settings still shows the saved settings change | yes / no |
| Every page renders, light theme | yes / no |
| Every page renders, dark theme | yes / no |
| "Apps & features" shows the new version | version shown: |

## After the uninstall

| Check | Result |
| --- | --- |
| Program folder removed | yes / no |
| Start Menu shortcut removed | yes / no |
| "Apps & features" no longer lists the product | yes / no |
| `%LOCALAPPDATA%\PurviewGovernanceCopilot` still exists | yes / no |

## Screenshots

Attach, named by step: Settings after the upgrade, About, "Apps & features", and any error dialog.

| File | Shows |
| --- | --- |
| | |
| | |

## Result

| Field | Value |
| --- | --- |
| All steps exit 0 | yes / no |
| Data kept across the upgrade | yes / no |
| Result | pass / fail |
| Failure text, if any | |
| Repeat for one new run needed | yes / no |

The recording session turns this into a `TE` row for `INS-07`, moves `INS-07` to `Tested`, and sets
G10. Do not change a tracker from the evidence alone.
