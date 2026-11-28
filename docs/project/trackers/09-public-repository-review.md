# Public repository review — 28 November 2026

Twenty-seven public GitHub repositories were proposed as sources of features or code. Each was
checked against the GitHub API (archived/disabled state, default branch, last push, licence, size),
shallow-cloned, scanned for executables, obfuscation and credential or downloader patterns, and the
relevant ones were run locally. No repository code, binary, archive or asset has been copied into
this product. The one adopted capability is written fresh in C# and only the *idea* comes from the
reviewed tool, which is recorded below.

## Method and limits

- **Metadata:** GitHub REST API for `archived`, `disabled`, `pushed_at`, size, stars, licence and
  language. None of the 27 is archived or disabled.
- **Content:** `git clone --depth 1 --single-branch` into a throw-away folder, then a scan for
  `Invoke-Expression`, `FromBase64String`, download-and-execute, Defender tampering, credential
  dumping, hard-coded secrets/tokens and binary artefacts, plus README/licence/CI/test inspection.
- **Execution:** only repository unit tests were run, in their own clones with their own
  dependencies. No repository script was executed against a tenant.
- **Limits:** no live Microsoft 365 tenant, Windows host or signing certificate was available, so CI
  jobs that need tenant secrets were not reproduced. Their latest GitHub Actions conclusions were
  read instead and are reported as such.

## Security findings

The text scan produced hits that were reviewed in context. Every hit was a false positive or an
unused repository; nothing malicious was found in, or imported from, any repository:

- `FromBase64String` in DLP-as-Code is certificate PFX input; in ProfKaz it is a partner-API shared
  key; in ganymededl it validates embedded screenshots.
- `downloadFile` in microsoft/PurviewIntegrations is an enum value for an audit activity, not a
  downloader.
- PNG bytes in lab repositories matched `iex`/`amsi` by chance; binary files were excluded from
  adoption.
- technofocus-pte contains a documented `iex "& { $(irm https://aka.ms/install-powershell.ps1) }"`
  line and an ASR test command using a loopback download URL. That repository is documentation-only
  and was rejected; none of it is used.
- ProfKaz publishes a `.zip` and a partner-API collector; no licence and packaged binary, so it is
  not used.
- No repository was found with a hard-coded live secret or token.

## Decisions

| Repository | Last push | Licence | What was verified | Decision | Why |
| --- | --- | --- | --- | --- | --- |
| [microsoft/purview-data-governance-masterclass](https://github.com/microsoft/purview-data-governance-masterclass) | 2025-09-01 | CC-BY-4.0 | Docs and images only; no code, tests or CI | Reference only | Useful Data Map and Unified Catalog guidance, but this product does not implement that workload (`DSC-15`) and CC-BY content would need attribution; nothing merged. |
| [Niki9001/purview-unified-sdk](https://github.com/Niki9001/purview-unified-sdk) | 2026-08-12 | None | Python SDK, PyPI 0.1.2, no tests or CI | Not used | No licence means no code can be reused; it targets Unified Catalog (`DSC-15`), which is out of scope, and it is Python against a preview API. |
| [microsoft/PurviewIntegrations](https://github.com/microsoft/PurviewIntegrations) | 2026-10-31 | MIT | TypeScript GitHub Action; `npm test` 225/225; scheduled CI success | Reference only | Well-tested, but it pushes repository files into Purview Data Map over OIDC, which is a different product surface; no merge into an offline-first compliance assessor. |
| [jcordtz/microsoft-purview-stuff](https://github.com/jcordtz/microsoft-purview-stuff) | 2026-06-25 | MIT | 106 MB of presentations, images and docs; no code or tests | Not used | Training material, not a library or tool; no capability to integrate. |
| [Macula-Systems-LLC/purview-automation](https://github.com/Macula-Systems-LLC/purview-automation) | 2026-03-26 | None | Portal data-governance import documentation; no licence | Not used | No licence and no executable code relevant to compliance assessment; targets the classic Data Map portal. |
| [givenscj/mslearn-purview](https://github.com/givenscj/mslearn-purview) | 2022-06-28 | MIT | 2022 Microsoft Learn lab files; setup scripts download AzCopy | Rejected | Stale (2022), lab-only, downloads external tools; nothing to adopt. |
| [dannystewart/purviewer](https://github.com/dannystewart/purviewer) | 2026-07-08 | MIT | Python CLI; no unit tests; Pages build success | **Adopted concept** | Offline audit-log analysis is a real gap this product did not cover. The capability is reimplemented in C# as `pgc audit-insights` with seven tests; no Python code copied. |
| [ByteEngr/Purview-Compliance-Baselines](https://github.com/ByteEngr/Purview-Compliance-Baselines) | 2026-03-18 | None | One PowerShell script and markdown templates; no tests | Not used | No licence, tiny, untested; our catalogue already covers these controls. |
| [mrobson1975/purview-api-cookbook](https://github.com/mrobson1975/purview-api-cookbook) | 2025-02-11 | None | Jupyter notebooks for Atlas/Purview REST | Reference only | No licence; educational notebooks, not production code. |
| [Sanjanadhananjayaa/Microsoft-Purview-Sandbox](https://github.com/Sanjanadhananjayaa/Microsoft-Purview-Sandbox) | 2024-01-30 | None | Screenshots and lab markdown; no README | Rejected | No code, no licence, stale. |
| [GarthVDW/m365-purview-dlp-enable-sensitivity-labels](https://github.com/GarthVDW/m365-purview-dlp-enable-sensitivity-labels) | 2025-11-07 | None | A single PowerShell script plus README; no tests | Not used | No licence and no tests; our label and DLP planning already goes further. |
| [ProfKaz/MicrosoftPurviewTools](https://github.com/ProfKaz/MicrosoftPurviewTools) | 2026-05-25 | None | Scripts, a `.zip` and a partner-API collector; no tests | Not used | No licence and packaged binary; scan hits explained above. |
| [olafwrieden/microsoft-purview-network-isolated-deployment](https://github.com/olafwrieden/microsoft-purview-network-isolated-deployment) | 2022-12-14 | None | Bicep templates for vNet/private endpoints | Not used | Azure infrastructure, not Microsoft 365 compliance; no licence; stale. |
| [CoC-MS/ALSO-Microsoft-Security-Purview](https://github.com/CoC-MS/ALSO-Microsoft-Security-Purview) | 2026-11-17 | Apache-2.0 | PowerShell baseline toolkit and documentation; no tests | Reference only | Overlaps our label/DLP catalogue and would duplicate operation generation; not merged. |
| [s0undsystem/DLP-as-Code](https://github.com/s0undsystem/DLP-as-Code) | 2026-08-10 | Apache-2.0 | `pytest` 30/30; validate workflow success; plan/drift workflows fail without tenant secrets | Reference only | Strong YAML policy-as-code design, but adding a second policy language and Python compiler is a larger architectural change than this review justifies; recorded as a future option. |
| [seyed-nouraie/Purview-Tools](https://github.com/seyed-nouraie/Purview-Tools) | 2024-01-10 | None | README and one script | Rejected | Two files, no licence, stale. |
| [technofocus-pte/dplymntgdsdepth](https://github.com/technofocus-pte/dplymntgdsdepth) | 2026-11-19 | None | 900+ screenshots and lab markdown; no code | Rejected | Documentation-only, no licence, contains install one-liners that are unsuitable to ship. |
| [Halhebshi/Purview-Copilot-Security-Lab](https://github.com/Halhebshi/Purview-Copilot-Security-Lab) | 2026-06-09 | None | PDF lab and README | Reference only | Narrative lab; no code or licence to reuse. |
| [imrajankumar95/microsoft-365-enterprise-rollout](https://github.com/imrajankumar95/microsoft-365-enterprise-rollout) | 2026-04-26 | None | Portfolio markdown and a DOCX | Rejected | Career portfolio, not a tool. |
| [Solomon-Botchway/Microsoft-365-Full-Administration-Purview-Lab-Portfolio](https://github.com/Solomon-Botchway/Microsoft-365-Full-Administration-Purview-Lab-Portfolio) | 2026-11-08 | None | Markdown lab write-up, no README | Rejected | Portfolio content only. |
| [SamKloosK/purview-as-code](https://github.com/SamKloosK/purview-as-code) | 2026-11-10 | MIT | PowerShell module, Pester tests, CI success | Reference only | Closest design to our plan/diff/`-WhatIf` flow, but merging PowerShell would duplicate the C# planner and cannot be verified here (no `pwsh`). Our implementation already matches its safety properties. |
| [JasSuri/msec-deployment-assistant](https://github.com/JasSuri/msec-deployment-assistant) | 2026-05-14 | None | Copilot CLI workshop, YAML prompts, docs | Not used | Workshop content; no licence; no runtime component to merge. |
| [CoC-MS/security-template](https://github.com/CoC-MS/security-template) | 2026-10-07 | Apache-2.0 | 737 Intune JSON exports; no tests | Not used | Endpoint/Intune templates, not Microsoft 365 compliance; outside this product's scope. |
| [ganymededl/purview-copilot-walkthrough-kit](https://github.com/ganymededl/purview-copilot-walkthrough-kit) | 2026-10-10 | MIT | PowerShell packaging of an offline HTML walkthrough; no tests | Not used | Content-packaging utility, not compliance logic; the base64 hit is image validation. |
| [Compcode1/sharepoint-purview](https://github.com/Compcode1/sharepoint-purview) | 2026-06-30 | MIT | README and licence only | Rejected | No implementation. |
| [ejiroifie/azure-m365-secure-office-project](https://github.com/ejiroifie/azure-m365-secure-office-project) | 2026-02-24 | None | Lab write-up and screenshots | Rejected | Self-guided lab, no code or licence. |
| [JordanSTodd/enterprise-cloud-ai-governance](https://github.com/JordanSTodd/enterprise-cloud-ai-governance) | 2026-07-18 | None | Lab evidence, screenshots, a Bicep file and a script | Rejected | Portfolio lab, no licence; scan hits were PNG bytes. |

## What was adopted

**Offline audit-log insights (`MON-05`)** — inspired by purviewer's investigation workflow, written
from scratch in C#:

- `AuditLogReader` parses an exported Purview Unified Audit Log in CSV or JSON, including Graph-style
  `{"value":[...]}` payloads, quoted commas and malformed-row skipping.
- `AuditLogInsights.Analyze` reports event/user/IP counts, the time range, top operations and top
  users, and raises findings for bulk downloads (sliding window, default 20 in 30 minutes),
  after-hours activity and sensitive administration (mailbox rules, permissions, sharing).
- `pgc audit-insights --file <log> [--format md|json] [--out path]` writes a Markdown or JSON report.
  It reads a local file only, caps input at 200 MB and never executes content.
- `AuditLogInsightsTests` (7) cover CSV/JSON parsing, the bulk threshold, window behaviour,
  after-hours and admin findings, Markdown output, and an empty log.

## What was deliberately not adopted

- **Python/PowerShell toolchains** (DLP-as-Code, SamKloosK, Niki SDK, purviewer source): adding a
  second runtime to a .NET desktop product would add supply-chain and packaging cost without
  replacing existing capability. The concepts are enough.
- **Data Map/Unified Catalog tools** (masterclass, Niki SDK, PurviewIntegrations, Macula): `DSC-15`
  is Unsupported and remains so; none of these tools assesses compliance posture.
- **Unlicensed repositories:** no code, content or template from a repository without a licence is
  used, regardless of quality.
- **Binaries and archives:** none were imported; the only `.zip` found was rejected with its
  repository.

## Follow-up options (not implemented)

1. YAML policy-as-code import modelled on DLP-as-Code, if a second authoring format is wanted.
2. A GitHub Action that runs `pgc assess` and publishes the report, using the OIDC pattern shown by
   microsoft/PurviewIntegrations.
3. Audit-log ingestion from the Microsoft 365 Management API, extending `MON-05` beyond local files.
