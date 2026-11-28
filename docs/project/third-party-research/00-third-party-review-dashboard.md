# Third-party repository review — dashboard

**Snapshot:** 2026-11-28T23:08:27Z. **Target baseline when captured:** `63b0262` on `main` plus the
uncommitted third-party tracker work in this change. **Scope:** exactly 27 repositories.

| Metric | Value |
| --- | --- |
| Repositories in scope | 27 |
| Reviewed with a terminal decision | 27 |
| Not accessible | 0 |
| Inaccessible/retry outstanding | 0 |
| Adopt (code port) | 0 |
| Adopt design-only | 1 (`EXT-007` → `MON-05`) |
| Reference only | 9 |
| Rejected — licence | 5 |
| Rejected — stale | 3 |
| Rejected — low value | 9 |
| Security quarantines | 0 (suspicious documentation in a rejected repo, no import) |
| Third-party files copied | 0 |

No code, binary, archive, template or asset from these repositories was copied. The one adopted
capability is an independent C# implementation of offline audit-log analysis; the repository is
cited as the design inspiration only. Every decision and its evidence is in
[`01-repository-inventory.csv`](01-repository-inventory.csv); licence obligations are in
[`03-license-provenance.csv`](03-license-provenance.csv).

## Executive recommendation

1. **Keep the audit-insights capability** (`MON-05`): it needs no tenant, has seven product tests and
   a working CLI, and is the only reviewed idea that closes a real gap without new runtime risk.
2. **Do not merge any PowerShell, Python or Node engine.** The two repositories with passing local
   test suites (`EXT-015` DLP-as-Code, `EXT-003` PurviewIntegrations) solve adjacent problems — a
   second policy language and a Data Map GitHub Action — and would duplicate or widen the product.
3. **Treat Data Map/Unified Catalog material as lifecycle reference only** (`EXT-001`, `EXT-002`,
   `EXT-005`, `EXT-009`). No greenfield build.
4. **Reject unlicensed repositories for reuse.** Independent implementation from official
   documentation remains possible where a future need is proven.

## Trackers in this folder

| File | Purpose |
| --- | --- |
| [01-repository-inventory.csv](01-repository-inventory.csv) | 27 rows, `EXT-001`…`EXT-027`, immutable SHA, metadata, decision, scores, reason, recheck date |
| [02-file-level-integration-candidates.csv](02-file-level-integration-candidates.csv) | Candidate components (none copied); port/defer decisions |
| [03-license-provenance.csv](03-license-provenance.csv) | Licence evidence and obligations for every adopted/considered component |
| [04-security-findings.csv](04-security-findings.csv) | Scan findings, false positives and dispositions |
| [05-api-and-capability-evidence.csv](05-api-and-capability-evidence.csv) | APIs/cmdlets named by reviewed sources and their verification status |
| [06-integration-decisions.csv](06-integration-decisions.csv) | Product integration decisions and deferrals |
| [07-review-evidence-index.md](07-review-evidence-index.md) | Commands, SHAs, upstream test results and limits |

## Decision log and cadence

- Decisions were taken after metadata capture, a shallow clone of every repository, static scanning,
  README/licence/test inspection, and local execution of the two suites that could run here.
- Recheck every 90 days (next **2027-02-28**) because APIs, licences and maintenance state change.
- The inventory is canonical. The earlier summary (`docs/project/trackers/09-public-repository-review.md`)
  was replaced by this folder to avoid two competing sources of truth.
