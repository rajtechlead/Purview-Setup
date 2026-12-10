# 09 — Suggested next steps (last priority)

This is a suggestion list, not a requirement source. It is worked **only after** every in-progress
tracker item is completed with implementation and evidence. Nothing here changes the status counts in
[00](00-dashboard.md); a suggestion becomes work only when the owner turns it into a requirement row.

Ordered by the proof each one unlocks:

| # | Suggestion | Why it is next | What it needs |
| --- | --- | --- | --- |
| 1 | Re-run the Windows DPAPI suite after storage or secret-handling changes | The three Windows DPAPI facts passed in ci runs 142, 143, 144 and 145 on 2026-12-06/07; keep them green as storage evolves. | A Windows desktop session with the repository and .NET SDK. |
| 2 | Run one assessment against a disposable tenant | Turns the Simulated discovery rows into observed read-only behaviour and exercises the certificate path. | A test tenant, app registration, certificate and consent. |
| 3 | Complete one manually dispatched release | Proves `SEC-17` end to end: SBOM, hashes, provenance attestation and published assets. | Actions enabled, then the `ci` workflow dispatched on a `v*` tag with `publish_release`. |
| 4 | Verify the Microsoft Graph SDK path on a tenant | D-11 is in progress: the SDK discovery collector and mock parity test exist, and REST remains the default; `ARC-05` stays Tested-Contract until a live run confirms the SDK path. | A disposable tenant and a run with `PURVIEW_GRAPH_TRANSPORT=sdk`. |
| 5 | Re-check the Compliance Manager API | `DSC-11` cannot close while Microsoft publishes no public API for assessments or improvement actions. | A documented Microsoft API, then a collector and rule update. |
| 6 | Independent security review and Windows screen-reader pass | Replaces self-attestation for the SDL/OWASP/SSDF rows and closes the remaining runtime gap in `UX-07`; the static XAML review is recorded in [13](../../13-release-documentation-review.md). | An independent reviewer and a Windows screen-reader pass. |

Do not start these while a tracker row still owes its owner run (Tested-Local, Tested-Contract,
Guided-Manual or Implemented-Pending-Owner-Validation): closing the named run is the higher-value work.
