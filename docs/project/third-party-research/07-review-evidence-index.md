# Review evidence index

All work was read-only against public sources. No tenant, production credential or external service
was used. Repositories were cloned into a disposable folder inside the workspace with
`git clone --depth 1 --single-branch`, scanned, and the clones plus their `node_modules` were deleted
before commit. Only local unit tests supplied by two repositories were executed.

## Snapshot and provenance

- Snapshot time: **2026-11-28T23:08:27Z** (UTC).
- Remote HEAD SHAs were captured with `git ls-remote https://github.com/<owner>/<name>.git HEAD` and
  are recorded per row in `01-repository-inventory.csv`.
- Repository metadata (GitHub ID, default branch, creation/update/push dates, licence, archive/fork
  flags) was read from the GitHub REST API at the same time.
- No release assets were downloaded. `LatestRelease` is recorded as `Unknown` because no release was
  material to a decision.
- File hashes are not recorded because no third-party file was adopted. The only adopted component
  is an independent implementation.

## Static scan

Every file below 1.5 MB was read as text and matched against: `Invoke-Expression`/`iex`,
`FromBase64String`, `DownloadString`/`DownloadFile`/`Invoke-WebRequest`/`curl | sh`, Defender
tampering (`Set-MpPreference`, AMSI), credential dumping terms, hard-coded secret/token patterns, and
executable/archive extensions. Binary and large files were not opened as code. Findings are in
`04-security-findings.csv`; all hits were false positives or in rejected documentation-only repos.

## Executed upstream tests (source-project evidence, not product tests)

| Repo | Command | Result | Environment | Limits |
| --- | --- | --- | --- | --- |
| `EXT-015` DLP-as-Code | `python -m pytest -q tests` after installing `PyYAML`, `jsonschema`, `pytest` | **30 passed** | Linux, Python 3.12 | Compiler/validator only; no tenant deployment. `validate` CI green; `plan`/`drift` CI fail only because Azure/tenant secrets are absent. |
| `EXT-003` PurviewIntegrations | `npm ci && npm test` | **225 passed, 16 suites** | Linux, Node 24.22.1 | Action unit tests only; no OIDC/Azure/Purview calls. Scheduled CI runs succeed. |

No other repository advertised a runnable suite. `EXT-021` has Pester tests and a green CI run, but
`pwsh` is not installed in this environment, so they were not run locally and are not claimed as
passed here.

## CI observations (GitHub Actions API, 2026-11-28)

- `EXT-003`: scheduled workflow latest runs `success`.
- `EXT-015`: `validate` success; `plan` failure and `drift` failure require environment secrets.
- `EXT-021`: one CI run `success`.
- `EXT-007`: only a GitHub Pages deployment, no unit-test workflow.
- `EXT-002`: Pages build only, no unit-test workflow.

## Limits and external validation

- No live Microsoft 365/E5 tenant, Windows host or certificate was available; no API support status
  was revalidated against Microsoft documentation in this session. `05-api-and-capability-evidence.csv`
  marks those claims as source/README claims rather than verified facts.
- No repository script, notebook, workflow or installer was executed.
- Product tests for `MON-05` are separate: `tests/PurviewCopilot.Tests/AuditLogInsightsTests.cs`
  (7 tests) and the CLI smoke run; see `04-test-evidence.csv` `TE-102`.
- The earlier review summary was replaced by this folder; the tracker-integrity test reads
  `01-repository-inventory.csv` and requires exactly 27 unique `EXT` rows with decisions and reasons.
