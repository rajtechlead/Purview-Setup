# Next session checkpoint

**Date:** 2026-11-28. **Branch:** `main`. **Baseline before this slice:** `63b0262`.
**State:** buildable, tests green; all work below is committed.

## Completed in this session

- Read all three supplied prompts and adopted the unified prompt's sequencing (Phase A → Phase B → Phase C).
- **Phase A complete:** canonical third-party research set under `docs/project/third-party-research/`
  with exactly 27 `EXT-001`…`EXT-027` rows, immutable remote HEAD SHAs captured 2026-11-28T23:08Z,
  licence evidence, security findings, API evidence, integration decisions and provenance. The old
  summary doc was removed so there is one inventory. Tracker tests now enforce 27 unique decided rows
  with reasons, SHAs, licences and a provenance record for the design-only adoption.
- **MON-05 corrected to Partial.** The CLI analyzer and seven tests exist, but the prompt requires a
  WPF vertical slice; the earlier "Tested" label was too strong. Ledger, dashboard and gates updated.
- Verified locally: `dotnet build PurviewGovernanceCopilot.sln -c Release` zero warnings;
  desktop 316 passed / 6 Windows-only skipped / 0 failed; service 50 passed.
- **DSC-08** readiness is evidence-based (licence, audit, collected signals, attributed 90-day
  attestation) and DSPM controls no longer fail when nothing was read; nine tests.
- **SAF-02** gained per-object-type reversal handlers and an in-memory rollback rehearsal that
  proves the captured original state; seven tests. Live restore still needs a tenant.

## First incomplete task (do this next)

**Phase B — Audit Insights WPF vertical slice.** Required outcome from the unified prompt:

1. Add a **Audit Insights** page and navigation entry (WPF) with an import command.
2. Import a Purview Unified Audit Log CSV (and optionally Entra sign-in CSV), with encoding/delimiter
   and header detection, a preview and column-mapping/validation step before accepting data.
3. Stream large files (target 100k+ rows) instead of `File.ReadAllText`; keep the 200 MB guard as a
   backstop, not the primary strategy.
4. Normalise to a versioned internal event model retaining source filename/hash, import time, schema
   profile and row provenance. Add date/workload/operation/actor filters, summary cards, top
   operations/users, findings, and drill-down from a summary to underlying rows.
5. Persist imports with the product's existing DPAPI/SQLite protection, audit import/export/delete, and
   enforce workspace separation; add import history, reprocess and secure delete.
6. Export filtered summaries to CSV/JSON/Markdown; include an empty-state sample dataset.
7. Add tests for schema variants, BOM/encoding, malformed/duplicate rows, timezone edges, CSV
   injection in exported values, redaction, permission denial, cancellation and deterministic metrics.
8. Update `MON-05` to Complete-Verified only when the UI slice and tests pass; keep Windows UI runtime
   evidence separate.

## Exact commands

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet build PurviewGovernanceCopilot.sln -c Release
dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release
dotnet test tests/PurviewCopilot.Service.Tests/PurviewCopilot.Service.Tests.csproj -c Release
dotnet run --project src/PurviewCopilot.Cli -c Release -- audit-insights --file <export.csv> --format md --out <report.md>
```

## Genuine external gaps (unchanged)

Live tenant validation, Entra SSO registrations, production Authenticode certificate and hosted
update manifest, and SQL Server instance validation. None blocks the Audit Insights slice.
