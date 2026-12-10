# 06 — Roadmap and remaining work

Status source of truth: [00 — Project dashboard](project/trackers/00-dashboard.md). This page explains sequencing and why anything is still open.

**Current position (8 December 2026):** See the [project dashboard](project/trackers/00-dashboard.md) for current requirement and test counts. Build succeeds on .NET 10. ci run 151 passed the release build, every test and the installer install/launch/uninstall step, so the EXE setup is compiled, installed in CI and captured (TE-190). No live tenant, signing certificate, Key Vault, webhook or AI key was available, so tenant-dependent paths remain unverified rather than claimed.

## Completed phases

### Phase 1.1 — Safety baseline

Complete. DPAPI payload encryption, SQLite3MC database page encryption with a protected per-data-directory key, plaintext-database migration, hash-chained audit log with Settings verification, provider health probing and cooldown, and DPAPI-protected lab secrets are implemented and tested.

### Phase 1.2 — Deployment depth

Complete except automated tenant restore.

- **Live executor** — done (unverified live): session opt-in, fail-closed by default, certificate-only, every phase gated by simulation, backup, separation-of-duties approval, rollback package, authentication, connectivity and risk acceptance.
- **Real operation payloads** — done: twelve controls map to real idempotent cmdlets; unsupported controls are explicit `MANUAL` steps, never guessed syntax.
- **Six-phase rollout and validation** — done: per-phase backup, approval, execution and post-deployment comparison of identity, audit, labels, DLP and retention.
- **Configuration-as-code** — done: plan JSON export/import with forced re-approval, PowerShell generation, and ARM/Bicep/Terraform for the Azure Purview account.
- **Object backups** — done (unverified live): read-only export of labels, label policies, auto-label rules, DLP, retention and compliance tags stored as an encrypted `objects/` backup.
- **Rollback** — **simulated (DEP-03, SAF-02)**: stored packages, per-object-type reversal handlers and an in-memory rehearsal that proves the original state exist; no tenant restore executes. This needs a live tenant and a reviewed restore design; it remains the top engineering gap in this phase.

### Phase 1.2A — Authentication provisioning

Complete (unverified live). The Authentication Provisioning Center creates the app registration, service principal, certificate or lab secret, owners, least-privilege Graph roles and admin consent, validates the credential, produces a rollback script and saves the resulting settings. Dry run and separation of duties are mandatory. No tenant was available to exercise the Graph calls.

### Phase 1.3 — Reporting and monitoring

Complete.

- **Reporting** — six audience profiles (Full, Executive, Governance, Security, Compliance, Remediation); HTML, PDF, Markdown and JSON reflect the profile; CSV/XLSX remain raw data tables.
- **Persona dashboards** — Executive, Security, Governance and Compliance tabs with risk heatmap, trend series and maturity trail.
- **Approvals by mail** — the Approvers page invites tenant users as approvers (validated against
  the tenant directory), mails the change summary, implementation detail, risks and rollback with
  per-approver Approve/Deny links, and records the decision from either a link or a reply in the
  audit log. A mailed decision is applied to the plan's approval stage under the configured quorum
  and plan-hash binding, so mail approvals move the workflow instead of being a side record. The two
  mail permissions are granted by the provisioning run. The click endpoint is a local listener by
  default; a customer-hosted endpoint is the production path and is not built.
  No live tenant or mailbox was available, so mail delivery and the link round trip remain unverified.
- **Monitoring** — drift, alerts, HTTPS webhook, in-app schedule and a generated Task Scheduler job for headless `pgc assess`. There is no Windows service or native email/Teams connector; that is a convenience gap, not a missing requirement.
- **Licence optimisation** — exact utilisation plus optional per-SKU pricing for monetary opportunity.
- **Greenfield and mode differentiation** — empty-tenant detection and distinct behaviour for all six modes.
- **Entra and workload discovery** — role/PIM/CA/service-principal signals plus Graph usage-report mailbox and OneDrive counts.
- **Installer** — per-user EXE setup with Start Menu/optional desktop shortcuts, uninstall registration, data-preserving upgrade and optional signing. ci run 145 compiled it and ci run 151 rebuilt it after the icon start-up fix, then installed, start-up checked and uninstalled it before publishing the artefact (TE-190). The CI job now also installs a 0.9.0 build, starts it so the encrypted database and key exist, upgrades in place to 1.0.0 and requires both files to be unchanged and the upgraded app to open them, then uninstalls and requires the data directory to survive. That upgrade step has not yet run in CI (it is unverified until the next dispatch). The plan for the remaining manual semantic pass is [release and installer validation](project/runbooks/release-and-installer-validation.md); that pass has not been run.
- **Appearance and identity** — Light/Dark/System theme applied live from one palette in `Styles/Theme.xaml`, including tooltip and hyperlink chrome; the supplied square-flat icon is the application/desktop icon and the dashboard header mark, and the About page carries the Belle-Raja Corp lion with "Identity, Cloud and Managed IT Services".
- **Per-module lifecycle** — complete: discovery rules, assessment, recommendations, module-tagged deployment operations, module-scoped validation, reporting, rollback traversal and module-tagged drift signals. The depth of DSPM/Defender evidence is tracked separately under DSC-08/DSC-11.

### Phase 1.4 — Code quality pass

Complete for the owner's analysis export. `pur.csv` holds 120 findings. The MSP feature is removed,
and every rule in the product code is closed: S8949 (30 cancellation-token bugs), S3218, S6444 and
SYSLIB1045, S8969, S1192, S3358, S6580, S4487, S3878, S1075, S2325 and CA1822, S107 (8 long
parameter lists), CA1861, S3776 (4 complex methods), S2365, S1643, S3267, CA1826, CA1861, S2930,
S8949 and the S108, S1172, S1481 and S1994 rows from the 10 December export. Open: the rows still
listed on the findings page. The list is in
[sonar findings](project/sonar-findings-dec2026.md).

Still open for the owner: the Windows checks — sign-in (`IDN-01`), theme switch, drop-down values,
demo/live switch, and the About, Approvers and Deployment pages changed in this pass. The exact
texts are in [the Windows UI checklist](project/windows-ui-checklist.md).


## Phase 2 — Remaining engineering

Ordered by risk to a commercial claim.

0. **Desktop wiring and Entra SSO (SRV-07, IDN-01–IDN-07).** The customer-hosted service now exists and is tested: shared store, seven-role server RBAC, tenant isolation, concurrency, durable approvals and a per-tenant audit chain ([service guide](11-collaboration-service.md)). Remaining: construct and inject the WPF shared session after MSAL/WAM sign-in and claim mapping, execute the shared controls on Windows, verify SQL Server against a real instance, and ship versioned migrations.
1. **Windows installer verification (INS-07).** The `ci` job installs, start-up checks and uninstalls the compiled setup automatically (passed in ci run 151, TE-190) and now upgrades a 0.9.0 install in place, requiring the saved database and key to be byte-identical; what remains is installing the captured EXE on a clean VM and completing the manual upgrade and data-preservation pass in [release and installer validation](project/runbooks/release-and-installer-validation.md), and record the artifact. Code signing and automatic updates are deferred/excluded by owner decision (SEC-11, SEC-16).
2. **Automated rollback restore (DEP-03, SAF-02).** Implement a reviewed restore of the exported object backup against a live tenant, execute it through the fail-closed executor, validate post-restore state and record the result. Blocked without a tenant; must not be faked.
3. **DSPM and AI-governance discovery (DSC-08) and Defender/Compliance Manager ingestion (DSC-11).** DSPM readiness is now evidence-based (licence, audit, collected signals, attributed attestation, staleness) and reports Unknown instead of failing when nothing was read; live E5 tenant verification remains external. Defender XDR incident counts are now read from Graph v1.0 (`/security/incidents`, `SecurityIncident.Read.All`) and scored by `CPM-09`; Compliance Manager scores still have no public API at all, so the compliance-score half remains blocked and is reported as unavailable rather than guessed.
4. **Graph SDK and optional SQL Server (ARC-05, ARC-08).** The Microsoft Graph SDK discovery collector is implemented behind `PURVIEW_GRAPH_TRANSPORT=sdk`, with REST still the default; mock parity is proved and `pgc snapshot` exports one run's raw facts and warnings so the live comparison is a fact diff, but live tenant verification remains outstanding. The collaboration service already selects SQL Server through `Collaboration:Provider` and its EF model is verified without a connection; a migration and round-trip against a real instance are still outstanding.
5. ~~**Database page encryption (SEC-14).**~~ Complete: SQLite3MC 2.7.1 encrypts database pages with a random key protected by the existing secret protector. Existing plaintext databases migrate on open. SQLCipher's NuGet bundle was rejected because it is unmaintained and bundles SQLite older than 3.50.2.
6. **WinUI 3 shell (ARC-02).** Not buildable in this environment. The Application layer is UI-agnostic, so a second shell remains feasible without rewriting domain logic.
7. **Security Copilot (AIA-02).** No generally available tenant-licensed API surface was available to integrate; do not invent one.

**Microsoft lifecycle dates (checked 9 December 2026).** These change what the remaining work means.
The record with sources is [Microsoft lifecycle alignment](project/microsoft-lifecycle-alignment.md).

- **DSPM classic** and DSPM for AI classic retire by the end of January 2027. The current DSPM is GA.
- **Defender for Cloud Apps file policies** retire on 6 January 2027 for SharePoint and OneDrive and on
  30 April 2027 for non-Microsoft workloads. The replacement is Purview DLP or auto-labelling.
- **Purview Data Governance** support ends on 12 November 2027. Data Map work is maintenance and
  transition planning only, and Fabric with the OneLake catalog is the stated direction.
- **Non-Microsoft connected-app DLP** is in preview, currently paused, with a new preview on
  15 March 2027 and GA on 31 March 2027.

## Phase 3 — Product depth

- Custom sensitive information type authoring and validation.
- Localisation of UI strings and report templates.
- Signed plugin manifests with explicit permission declarations (the loader currently trusts the user's own plugin folder).
- Windows service host for monitoring, with native email/Teams delivery.
- High-fidelity UI designs and accessibility review against the implemented XAML.

## Explicitly out of scope

- Writing to tenants without an approved, signed executor profile.
- Storing AI provider keys in the application database.
- Sending raw tenant identifiers to any AI provider.
- Supporting end-of-life Windows versions.
