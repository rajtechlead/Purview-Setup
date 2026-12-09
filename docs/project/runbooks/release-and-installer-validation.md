# Release publication and Windows installer validation

Two things that must not be improvised: publishing a release with the captured SBOM, provenance
and attestation, and installing the captured setup on Windows. Both are documented here with the
commands and the expected result of each step. Nothing in this page creates a tag or runs the
release job by itself.

Current captured artefacts (from `ci` run 151, `main` @ `67b5ccb`, workflow disabled afterwards):

| Artefact | Size | SHA-256 |
| --- | --- | --- |
| `Purview-Deployment-Governance-Assistant-Setup.exe` (artifact `16200512287`) | 55,418,616 | `a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571` |

Run 150 (`main` @ `2a0b205`) produced the previous setup and is the first run whose installer step proved the app starts; its figures were:

| Artefact | Size | SHA-256 |
| --- | --- | --- |
| `Purview-Deployment-Governance-Assistant-Setup.exe` (artifact `16112423985`) | 54,691,263 | `3ad6dfe385ef45268383e2bea495c912679529cad7e03ef56ee43ca3d14a6ab2` |

Run 150's companion artefacts:

| Artefact | Size | SHA-256 |
| --- | --- | --- |
| CycloneDX SBOM + release manifest (artifact `16112319100`) | — | manifest records the EXE and payload hashes |
| `test-results` TRX (artifact `16114445397`) | 159,036 | `f77bd38699edc2092fa790fcfc2a8f3ddb22574095b7f9157c0f9abc65161266` |

Run 145 (`main` @ `fc92702`) remains the cited prior release evidence: EXE `16095102315`
(54,437,315 bytes, SHA-256 `f27c9e4214276c4689d7f348fee428b52f213e4403088d8776dfcc6e791caa14`) and
SBOM/provenance `16096075519` (SBOM SHA-256 `84031993effd9071e2956d4f9f1f757bb94c614521ad20a5e2b8f44f937c37e8`).

## A. Publishing a release (do not start yet)

Preconditions, in order:

1. A green `ci` run on the exact commit to release, with `upload_test_results=true` and
   `publish_release=false`, so the installer smoke, vulnerability scan, SBOM and manifest all ran.
2. The owner's decision to publish, including the code-signing waiver (`D-08`) recorded in
   `05-risks-decisions.csv`.
3. `gh` authenticated with `contents: write`, `attestations: write` and `id-token: write`.

Steps:

1. **Freeze the commit.** `git rev-parse origin/main` must equal the `head_sha` of the green run.
   If it does not, the captured artefacts do not describe `main` and must not be released.
2. **Download and verify the artefacts** into a scratch directory:
   `gh run download <run-id> -D release-candidate`, then
   `sha256sum -c SHA256SUMS` (or `Get-FileHash -Algorithm SHA256` on Windows). Every file must
   match; a mismatch stops the release.
3. **Create the annotated tag** only now, on that commit: `git tag -a v1.0.0 <sha> -m "1.0.0"` and
   `git push origin v1.0.0`. The tag is the release trigger; creating it before step 2 defeats the
   check.
4. **Dispatch the release job** with `publish_release=true` on the tag:
   `gh workflow run ci.yml --ref v1.0.0 -f publish_release=true`. The job re-downloads the captured
   artefacts, builds the provenance attestation and creates the GitHub release with the EXE, SBOM,
   manifest and `SHA256SUMS`.
5. **Verify the published result:** `gh release view v1.0.0`, then
   `gh attestation verify <downloaded-exe> --repo rajtechlead/Purview-Setup`. Expect the release to
   carry the EXE, SBOM, manifest and checksums, and the attestation to name the release workflow and
   the tagged commit.
6. **Record the evidence:** add a test-evidence row citing the release URL, the attestation and the
   verified hashes, and update `SEC-17`/G12. Disable the workflow again afterwards.

If any step fails after the tag exists, do not re-tag: rerun the release job on the same tag. If the
artefacts are wrong, delete the release draft, fix the cause, and repeat from a new green run.

## B. Windows install, upgrade and uninstall validation

`scripts/New-InstallerEvidence.ps1 -SetupPath <exe> -UpgradeSetupPath <next-exe>` runs the steps
below and writes `installer-evidence.md` with every hash, exit code and log path. Use it, or run the
steps by hand. It stops at the first non-zero exit code and still writes the record. A fill-in form
for a hand run is [`../installer-evidence-template.md`](../installer-evidence-template.md).

Run on a clean Windows 11 VM (no prior install, no `PurviewGovernanceCopilot` data directory).
Record every command's output as the evidence for `INS-07`/G10. The CI job now performs the install,
launch, in-place upgrade and uninstall steps automatically: it builds the setup once at 0.9.0 and
once at 1.0.0, installs the earlier version, starts it so the real encrypted database and key exist,
hashes both, upgrades over the installation without uninstalling, and fails if either hash changed,
if the Inno uninstall key's `DisplayVersion` is not 1.0.0 after the upgrade, if the upgraded app
cannot open the existing data, or if uninstall removes the data directory. It has not run yet. What remains manual here is the semantic check — that the
saved tenant and settings are still shown after the upgrade, that every page and both themes render,
and that "Apps & features" reports the new version.

1. **Verify the file before running it.**
   `Get-FileHash .\Purview-Deployment-Governance-Assistant-Setup.exe -Algorithm SHA256`
   → must equal the hash in the table above. An unsigned prompt appears because signing is waived.
2. **Silent install.**
   `Start-Process .\Purview-Deployment-Governance-Assistant-Setup.exe -Wait -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/LOG="$env:TEMP\pgc-install.log"'`
   → exit code 0; `%LOCALAPPDATA%\Programs\Purview Deployment & Governance Assistant\PurviewGovernanceCopilot.exe`
   exists; Start Menu shortcut present; "Apps & features" shows the product and version 1.0.0.
3. **Launch the installed build.**
   Start the executable, then confirm the shell window appears and stays open, and that Dashboard,
   Settings, AI providers and About render. Close it normally.
   → no "Purview Deployment & Governance Assistant could not start" dialog; the About page shows the
   lion mark with "Identity, Cloud and Managed IT Services".
4. **Seed data for the upgrade test.** Save a settings change and a saved tenant so the data
   directory is not empty:
   `%LOCALAPPDATA%\PurviewGovernanceCopilot\` must contain the database and its key material.
5. **Upgrade in place** with the next build (same command as step 2, without uninstalling first).
   → exit code 0; the app launches; the saved tenant and settings are still present in Settings.
6. **Uninstall.**
   `Start-Process "$env:LOCALAPPDATA\Programs\Purview Deployment & Governance Assistant\unins000.exe" -Wait -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART'`
   → exit code 0; the program directory and Start Menu shortcut are gone; "Apps & features" no
   longer lists the product; `%LOCALAPPDATA%\PurviewGovernanceCopilot\` is retained so an operator
   can reinstall without losing saved tenants (remove it manually only if that is intended).
7. **Reinstall after uninstall** (same command as step 2).
   → exit code 0; the app launches and still shows the saved tenant.

Expected results summary: all exit codes 0; hashes match; the installed app starts and renders every
page in both themes; upgrade preserves data; uninstall removes program files and shortcuts while
leaving operator data; reinstall restores the previous state.
