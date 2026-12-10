# Changelog

Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

Status statements in an entry are as of that entry's date; the
[requirements tracker](docs/project/trackers/01-requirements.csv) is the source for current status, and
entries are not rewritten when a requirement is later promoted.

## [Unreleased]

### Removed (multi-customer mode)

- **The MSP customer-tenant feature is gone.** The owner confirmed the product is a standalone
  enterprise deployment. Removed: customer tenant profiles, per-customer roles, the
  `tenant_profiles` table, the Settings "Customer tenants (MSP mode)" card, the Dashboard
  Portfolio tab and its CSV export. The single-tenant role model in `UserRoleClaims` and the
  approval stages stay. Requirement SEC-06 becomes Not-in-scope-by-owner-decision; requirements
  go from 160 to 157 and the desktop suite from 630 to 605 passing tests.

### Added (CLI MockGraphHost switch)

- **The CLI can exercise Graph discovery and provisioning against the local MockGraphHost without touching Entra.** `--mock-graph` accepts only a loopback HTTP(S) origin, rewrites the Graph v1.0 and beta hosts for every cloud profile, uses a dev bearer token and the in-memory secret protector. The override is scoped to the CLI async flow; without the flag the production cloud endpoints are unchanged. A live CLI assessment against the host collected the seeded tenant and wrote a report.

### Added (database page encryption, SEC-14)

- **The local SQLite database is encrypted page-by-page, not just in selected payload columns.** `SqliteStore` generates a random 256-bit key per data directory, protects it through the existing secret protector, and opens the database with that key. Existing plaintext databases are copied into an encrypted file in SQLite before the store opens, and a wrong key is rejected. `DatabaseEncryptionTests` (3, TE-186) cover encryption, migration and wrong-key rejection. SQLite3MC 2.7.1 on SQLite 3.54.1 replaces the deprecated SQLCipher NuGet bundle, which is older than the 3.50.2 fix for CVE-2025-6965.

### Changed (SAF-06 is Tested; Windows screen remains an external gap)

- **SAF-06 is promoted from Simulated to Tested.** The acceptance criterion is the disclaimer acknowledgement and production-use gate, all local policy behaviour: version/user/time binding, unclassified or invalid environment blocking, production confirmation, sandbox validation or a documented exception, and one-shot confirmation consumption. Three new `DisclaimerPolicyTests` cover a case-insensitive same-user match, acknowledgement version/time stamping and that a documented exception does not replace the production confirmation; the existing nine tests already cover the rest, including every live executor and provisioning path. The WPF acknowledgement screen has still not been rendered on Windows and remains an external UI gap, not proof for this row.

### Added (Defender XDR incident posture for DSC-11)

- **The collector now reads Defender XDR incidents from the documented Graph v1.0 `/security/incidents` endpoint** with the read-only `SecurityIncident.Read.All` application permission: active incidents and active high-severity incidents are recorded on the snapshot, and `DefenderSignalsCollected` distinguishes "feed read, none found" from "not read". The new `CPM-09` rule consumes it and warns when the feed was not read or a high-severity incident is active; the permission is added to the manifest, provisioning, admin guide and permission register.
- **No Compliance Manager score is invented.** Microsoft publishes no public API for Compliance Manager assessments, improvement actions or the overall score, so `CPM-01` now says the value is unavailable instead of reporting a misleading 0%. There is also no supported API for Defender for Cloud Apps app-connector inventory; the incident feed is the documented integration signal used here. DSC-11 therefore stays Partial, with its remaining blocker named precisely.

### Fixed (SQLite left the database file locked on Windows)

- **`AuditImportStoreTests` failed on Windows with "purviewcopilot.db is being used by another process".** The test now disposes the store before deleting and retries a transient antivirus/indexer lock for up to ten seconds, which is the mitigation that matches the observed failure. The store also opens private, unpooled connections (`Cache = Private`, `Pooling = false`) so its own handles close deterministically; shared cache was not shown to be the cause.

### Changed (Implemented rows name their own missing proof)

- **SEC-08's borrowed test exposed the same pattern elsewhere.** All 16 Implemented rows were audited: `AUT-11` was the only one whose acceptance was already executed but unrecorded, because its lab-only enforcement is tested by provisioning, live-executor and auth-mode tests (TE-152), so it moves to Tested (secret-at-rest DPAPI stays a Windows-only gap). The other 15 keep Implemented and now state the exact missing proof in their requirement row: Windows rendering for `PLT-02`/`ARC-03`/`ABT-01`, an isolated run of the published app for `OFF-01`/`SRV-06`, live Intune/MECM for `INS-04`/`INS-05`, a tag release run for `SEC-17`, an audit or independent review for `SEC-01`/`SEC-02`/`SEC-04`/`SEC-09`/`PLT-04`, tenant enforcement for `SEC-03`, and a screen-reader run for `UX-07`.

### Tested (the release scans the published payload, SEC-08)

- **The vulnerability gate only looked at the solution, not at what ships.** A self-contained publish bundles the runtime and every package into the executable the setup installs. The release job now publishes the same win-x64 payload unbundled into `artifacts/release-scan`, copies the compiled setup beside it, and runs Trivy with `--severity HIGH,CRITICAL --ignore-unfixed --exit-code 1`, failing the build on a fixable finding. The scan was executed here against the 259-file payload with Trivy 0.77.0 and the current database: 0 findings, exit 0 (TE-151). The setup artifact remains CI-only; its payload is the scanned tree. SEC-08 moves to Tested.

### Fixed (the audit-import store test left a locked database on Windows)

- **The test deleted its temp directory while its SQLite store was still open and pooled.** On Windows that threw `IOException: purviewcopilot.db in use`, failing the Test step and skipping the WPF smoke job that runs after it. The store is now disposed (which clears the connection pool) before deletion, and the delete retries a transient handle for up to two seconds before failing. The test still runs only on Windows where DPAPI is available; on Linux it compiles and is skipped.

### Changed (the first deployment phase is exempt by sequence, not by being read-only)

- **`EnsurePreviousValidated` still named `Discovery` to mean "has no predecessor".** It now calls `DeploymentPhases.IsFirst(phase)`, which is derived from the ordered phase list, so the exemption reads as sequencing and stays separate from `IsReadOnly`. A future read-only phase in the middle of the sequence still needs the previous phase validated, and the existing sequencing test now asserts that only the first phase is exempt.

### Tested (the per-user SQLite claim is guarded, MUP-01)

- **The honest limitation existed in `docs/01` but not in the README, and nothing enforced it.** `HonestyClaimsTests` (2) now require the README to state that the desktop app stores data per user on local SQLite, works offline, is never a shared or multi-user store, and that sharing requires the customer-hosted service; they also require `docs/01`'s single-user statement and reject any README or user-guide line that advertises multi-user SQLite without denying it. This requirement is about documentation wording, so the guard is its direct proof (TE-150), unlike the practice requirements whose doc-only guards were demoted. MUP-01 moves to Tested; the service-based sharing itself remains tracked by `SRV-07`.

### Fixed (Graph-style audit exports lost every actor)

- **A Graph-style `{"value":[...]}` export reported `Users 0` while the same CSV reported 2.** `AuditLogInsights.ParseJsonRow` never read `userPrincipalName`, so top actors and their drill-downs were empty for the export format the importer advertises. The alias is now read, a CSV/JSON parity test imports both formats and requires the same counts, top users and findings, and `pgc audit-insights` was executed end to end on both: `Events 4, Users 2, IPs 2, Findings 2`. MON-05 moves to Tested on that criterion; its WPF page remains an unrendered Windows-only gap (TE-102, TE-149).

### Changed (CHG-05 catalog effects reverted to configuration)

- **Four protective controls were misclassified as irreversible, and `DLM-01` was emitted as a `Delete`.** `IPT-03` (enable label encryption), `REC-02` (add disposition review), `REC-04` (create a legal hold) and `DLM-01` (create a retention policy) do not delete content, release a hold or apply encryption; they configure the control that prevents loss. `ChangeEffect`, `ControlRule.Effect` and the effect branches/targets in `StandardModule` are removed, so every catalog recommendation is reversible or restorable and non-destructive. `DeploymentGate` is unchanged and still blocks hand-built irreversible plans until risk acceptance. `IrreversibilityGateTests` now has 7 tests (three classification tests removed, one configuration-only test added; the three `ArchitectureTests` nullability annotations were also tightened), and CHG-05 is Partial again with TE-147 recording the correction.

### Changed (document-only evidence demoted from Tested)

- **Four Tested rows rested on guards, not behaviour.** `SEC-01` (SDL record and `SECURITY.md`), `SEC-09` (threat-model table and cited symbols), `SEC-03` (CIS reference mapping) and `PLT-04` (guidance provenance table) were Tested on tests that only prove documents, citations or catalogue metadata agree with each other. All four are back to Implemented with the specific guard named, the missing proof stated, and passing evidence retained under `TrackerIntegrityTests.PassingEvidenceCannotHideBehindAnImplementedStatus`. Counts move to 98 Tested and 18 Implemented of 159; architecture guards such as ARC-04 and ARC-09 stay Tested because there the structure itself is the requirement.

### Changed (SEC-08 stays Implemented on a recorded scanner gap)

- **The dependency gate is not general vulnerability scanning.** `SEC-07` is Tested because its command was executed against the solution; `SEC-08` covers what ships, and nothing scans the published executable, the self-contained runtime, the `SQLitePCLRaw` native library or the Inno Setup payload. CodeQL covers C# source and its first `main` run (`33a7981`) was green, so that part is now recorded as passing instead of "configured". The row keeps Implemented and names the gap and the closing action rather than borrowing SEC-07's evidence.

### Changed (the SBOM component count is a dated snapshot, not a fixed claim)

- **The recorded SBOM figure was stale.** The tracker and `docs/10` carried "CycloneDX 1.7, 106 components" from a 27 November generation. Regenerating in this sandbox with `dotnet CycloneDX PurviewGovernanceCopilot.sln -o artifacts/sbom -F json` (tool 6.3.2, SDK 10.0.404) produced 125 components for the full solution, so both records now state the figure as a build-time snapshot with the command and date that produced it. The SBOM stays a git-ignored build artefact and no release workflow was run.

### Tested (clean-architecture layering is enforced, ARC-09)

- **The layer graph is a test, not a convention.** `ArchitectureTests` (3) compare each `src` project's references with the allowed graph, reject any `using PurviewCopilot.Infrastructure|UI|Collaboration` in Domain or Application, and assert `SqliteStore` implements all nine persistence ports. ARC-09 moves from Implemented to Tested; SOLID and DRY inside methods remain reviewed rather than proved. Counts are 102 Tested, 14 Implemented, 27 Simulated, 7 Partial, 8 Unsupported, 1 Blocked of 159.

### Changed (read-only phases are identified by their operations, not by name)

- **The live executor no longer special-cases Discovery.** `DeploymentPhases.IsReadOnly(phase)` reports a phase whose definition owns no modules, and `PowerShellDeploymentExecutor` uses it both to skip spending the production confirmation and to return the no-op result. A future read-only phase therefore inherits the exemption instead of silently consuming a confirmation. The discovery confirmation test now also asserts the predicate, and a new test checks it agrees with "no operations" for every phase.

### Changed (security-document guards consolidated)

- **Three documentation guards became one suite.** `SdlPracticesTests`, `OwaspAsvsTests` and `SsdfMappingTests` each re-implemented repository-root lookup, markdown section parsing and citation checks, and two of them recomputed the runtime package count. They are now `SecurityAssuranceDocsTests` (12 assertions: SDL phases and citations, `SECURITY.md` disclosure and bug bar, cited CI gates, OWASP Top 10 rows, ASVS statuses and exceptions, cited symbols, SSDF practices and the PW.3 removal, PS.2's package count), backed by a shared `RepositoryFacts` helper that `DependencyScanTests` also uses. Coverage is unchanged except that the separate "every cited file exists" checks for the SDL and SSDF sections are now one assertion over both. Test totals move from 534 to 533.

### Tested (irreversible effects are modelled and gated, CHG-05)

- **The irreversibility catalog is complete.** Legal hold, disposition review, retention deletion and label encryption now exist as catalog effects rather than a generic "create policy" operation. Their recommendations are destructive and non-restorable, tagged with an effect-specific target, so `DeploymentGate` blocks a plan containing them until risk acceptance and names every operation. Legal hold is collected read-only with `Get-CaseHoldPolicy` into a new `LegalHoldPolicyCount` snapshot fact. `IrreversibilityGateTests` (10) verify the catalog, the generated operations and the gate's block/allow path; configuration rules still stay reversible or restorable. Counts are 101 Tested, 15 Implemented, 27 Simulated, 7 Partial, 8 Unsupported, 1 Blocked of 159.

### Changed (accessibility reviewed, stale SQL Server claim corrected)

- **The accessibility gap (UX-07) is closed statically.** Every text box and combo box in the views now carries an accessible name (or is labelled by its own text), glyph-only and panel-content buttons are named, the navigation button is named from its label, and the danger red was lightened to `#EC5F52` so it reaches 4.63:1 on the darkest surface. `XamlAccessibilityTests` (5) fails if a view stops being well-formed XAML, an input or action loses its accessible name, a control leaves the tab order, or a theme text colour drops below WCAG AA. A live screen-reader pass on Windows was not performed and is not claimed.
- **ARC-08 was stale.** The collaboration service already chooses SQL Server or SQLite from `Collaboration:Provider`; the provider-selection test now also builds the SQL Server EF model (without connecting) and asserts its options extension and shared entities. The row moves from Unsupported to Simulated because no SQL Server instance was available.
- **The remaining unsupported rows were researched, not faked.** Security Copilot exposes Graph beta session/prompt resources but needs an SCU workspace and live role; WAM needs the `Azure.Identity.Broker` package (a compile check against the pinned Azure.Identity failed); Data Map and the DSC-16 workloads need Purview accounts and their own permissions; Inno Setup cannot be installed without root. Each row records the exact route and blocker.

### Added (WPF smoke coverage for every page)

- **The Windows smoke suite now renders every page, not just two.** `tests/PurviewCopilot.UI.SmokeTests` builds the service graph the shell builds over a temporary SQLite store, lays out Dashboard, Assessment, Deployment, Monitoring, Reports, AI Assistant, Settings, Help and About at 1280x900 with their real view models, and requires each page's own headings, labels and buttons in the visual tree before exercising one command: refresh loads the empty portfolio, the sample assessment completes with findings, Build change plan explains that no recommendation is selected, Refresh signals reports no drift, Export HTML refuses without an assessment, Prepare sanitized prompt fills the preview, Save settings persists, and the Help page's filter narrows the catalog, a list selection drives the detail pane, a filtered-out selection falls back to the first remaining topic, matching ignores case and whitespace, clearing restores the catalog, and a no-match filter clears the detail. About has no commands, so its identity and support content is required instead. The project stays outside the solution because `Microsoft.WindowsDesktop.App` aborts a Linux solution run; the Windows CI step now runs all 11 smoke tests.

### Corrected (documentation guards are not behaviour tests)

- **SEC-02 and SEC-04 overstated their proof as Tested.** `OwaspAsvsTests` checks that `docs/03` §6 lists each OWASP Top 10 risk once, gives every ASVS entry a status and cites symbols that exist; `SsdfMappingTests` checks that `docs/10` §2 maps each SSDF v1.1 practice once and that every cited file exists. Neither exercises redaction, authentication, request handling or any SSDF activity, so both rows are back to Implemented with no Tested-level claim. The tests and evidence rows (TE-139, TE-136) keep their place and now say "documentation guard only". Counts are 100 Tested, 14 Implemented, 26 Simulated, 8 Partial, 10 Unsupported, 1 Blocked of 159.

### Changed (WPF smoke tests require page content)

- **A blank page can no longer pass the Windows smoke suite.** The onboarding and audit-insights tests no longer accept "some text blocks and buttons"; they collect the rendered `TextBlock` texts and `Button` labels and require the page's own content — "Guided onboarding" with its "Pick a finding" guidance and Start walkthrough/Back/Next, and "Import an exported audit log" with the CSV/JSON explanation, mapping labels and Choose audit file/Import selected file. The onboarding test also re-renders and requires the current step title and progress text to appear. GOV-01 and MON-05 stay Simulated until that suite runs green on Windows.

### Fixed (SSDF row understated the dependency set)

- **PS.2 said "only two runtime packages".** The mapping table still carried the old dependency claim after `docs/10` §1 and SEC-07 were corrected to eight runtime packages among 13 direct references. PS.2 now says eight, pinned and scanned transitively. The rest of the v1.1 mapping was re-checked against the practice list: PO.4 is present and PW.3 is explained as folded into PO.1.3/PW.4.4, and deleting the PO.4 row fails `SsdfMappingTests`, so the table cannot silently lose a practice again.

### Tested (dependency scanning, SEC-07)

- **The scan was run, not just documented.** `dotnet list PurviewGovernanceCopilot.sln package --vulnerable --include-transitive` reported no vulnerable packages across the nine projects on 1 December 2026, and CI runs the same command before the SBOM step, throwing on any advisory. `DependencyScanTests` (4) requires exact pinned versions on all 13 direct references, the failing gate, no audit suppression, and that `docs/10` names the runtime packages it counts — which caught and corrected a stale "two runtime NuGet dependencies" claim (the real figure is eight). `SEC-07` is Tested with TE-144; no source or binary scanner exists.

### Changed (one home for the factory claim)

- **The duplicate factory assertion is gone.** `PatternTests` looped every provider kind to prove the factory returned a strategy, which `AiProviderCatalogTests` already covers by exact type for all eleven kinds (native Anthropic/Gemini, OpenAI-compatible for the rest). The loop and its helpers were removed; `PatternTests` (3) keeps the repository-port, module-port and layering claims, and `ARC-10`/TE-131 now name where the factory mapping is proved.

### Changed (guidance provenance is table-scoped)

- **The provenance test now binds the catalog to the table, not the file.** `DesignGuidanceTests` already failed if the review document lost a source name somewhere, so a family could be dropped from the §9 table while the word survived in prose. It now reads only the table's Source column and requires every reference family actually used by a control — ISO 27001/27701/42001, NIST CSF/800-53/AI RMF, CIS v8, SOC 2, HIPAA, GDPR, PCI-DSS, OWASP ASVS/LLM/Top 10 — to be named there, matching the longest prefix so a generic "NIST" row cannot stand in for NIST CSF or 800-53. A mutation check renamed the NIST row and the test failed with "does not name: NIST CSF, NIST 800-53". TE-143; PLT-04 stays Tested.

### Changed (status-claim guard scope)

- **The guard now checks live claims only.** `EveryCurrentStatusClaimMatchesTheTracker` reads present-tense sentences with backticked ids (`SEC-01` is Tested) in the tracker documents, README and `NEXT-SESSION.md`. Dated CHANGELOG entries are excluded, and past-tense history ("moved to", "was briefly") is not read as a current claim, so promoting a requirement no longer forces old entries to be rewritten. A mutation check confirmed the narrowed pattern still fails on a wrong claim with a precise message.

### Tested (Microsoft SDL practices, SEC-01)

- **The SDL claim is now checked, not just written.** `SECURITY.md` keeps its supported-version policy, private disclosure route with 3- and 10-business-day targets, and four-level bug bar with a fix target each, while `docs/10` §1 maps all eight SDL phases to files that exist and to the CI gates that are actually configured (both test suites, failing transitive NuGet scan, CodeQL for C#). `SdlPracticesTests` (5) fails on any missing phase, severity, target or gate. `SEC-01` is Tested with TE-141; the release remains unsigned and unaudited.

### Changed (Help Center extraction reviewed)

- **The `HelpCatalog` extraction was re-reviewed and tidied.** All 12 articles moved byte-for-byte and the blank/no-match/case-insensitive filter semantics are unchanged, so Help Center behaviour is preserved. `HelpViewModel` lost its duplicate static `Topics` list and its unused `ApplyFilterCommand`; a guard test now fails if the UI assembly defines `HelpTopic` again or copies article text back into the view model. TE-140. The page remains unrendered on this host.

### Tested (OWASP Top 10 and ASVS review, SEC-02)

- **The OWASP/ASVS review is now held to its claim.** `docs/03` §6 maps all ten Top 10 (2021) risks once with relevance and handling, and every selected ASVS 4.0 entry states `satisfied` or `partial`. The Gemini API key in the query string was labelled satisfied with an exception; it is now honestly `partial` against 8.3.1 and cites finding S-03. `OwaspAsvsTests` (4) enforces the categories, the statuses, that rule, and that cited symbols still exist. `SEC-02` is Tested; this remains a self-assessment, with no DAST or penetration test.

### Tested (Settings load/save seams)

- **The approval quorum and AI provider list no longer map settings inside the view model.** `ApprovalQuorumEditor` loads the persisted policy and writes a validated one back (an invalid stage throws before the document is touched); `AiProviderListEditor` normalises both directions and applies the enable flags, so the persisted priority order is the orchestrator's auto-switch order. `SettingsEditorTests` (8) prove load, save, round-trip and rejection without a WPF host. TE-137/TE-138.

### Tested (NIST SSDF mapping, SEC-04)

- **The SSDF mapping now matches SSDF v1.1.** `docs/10` §2 gained the missing PO.4 (security check criteria, mapped to the release gates and sign-off table) and a note that PW.3 was removed in v1.1 and folded into PO.1.3 and PW.4.4, so the mapping no longer claims a practice that no longer exists. Workflow evidence now uses full paths. `SsdfMappingTests` requires all 19 practices once, the removal note, and that every cited file exists. `SEC-04` is Tested; the record remains self-attestation, not independent certification.

### Added (Windows WPF smoke suite)

- **The two unrendered pages now have a real Windows check.** `tests/PurviewCopilot.UI.SmokeTests` hosts the onboarding and audit-insights views on an STA dispatcher with the application resources, lays them out off-screen, requires text and buttons in the visual tree, then exercises the walkthrough start/next/back commands and the audit filter bindings. The project stays outside the solution because `Microsoft.WindowsDesktop.App` does not exist on Linux; CI runs it in a dedicated Windows step and uploads the TRX. `GOV-01` and `MON-05` were left Simulated until that step is green.

### Changed (GOV-01 and MON-05 back to Simulated)

- **Two WPF requirements were overclaimed as Tested.** `GOV-01` (onboarding wizard) and `MON-05` (Audit Insights) have state-machine and workspace tests, but their pages were never rendered on Windows. Both return to Simulated with the evidence kept and the rendering gap recorded; `GOV-02`, `REP-07` and `SRV-02` stay Tested.

### Tested (CIS Controls v8 mapping, SEC-03)

- **The CIS review and the control catalog now have to agree.** `CisMappingTests` fails if a safeguard reviewed in `docs/03` §6 (3.13, 4.1, 5.4, 6.3, 6.5, 8.2) has no `CIS v8 X.Y` catalog reference, if a catalog reference is malformed, or if the references stop reaching the findings that reporting maps. `SEC-03` is Tested, and the stale "155 automated tests" line in `docs/10` was corrected to the current total.

### Tested (STRIDE threat model, SEC-09)

- **The threat model now shows its STRIDE coverage and trust boundaries.** `docs/03` §5 gained a STRIDE column, a new Repudiation threat (operator denies an assessment, approval or export) mitigated by the audit chain, and a trust-boundary table covering the UI/CLI, local store, Graph, PowerShell, AI providers, Entra registration and collaboration service. `ThreatModelTests` requires every category, a mitigation and residual risk for each threat, unique ids, six boundaries with controls, and code-named mitigations that resolve to real types. `SEC-09` is Tested.

### Fixed (status regression guard)

- **A passing test can no longer sit under an Implemented label.** `TrackerIntegrityTests` now fails when a requirement has a passing evidence row but is labelled Implemented, unless its verification is build-, document-, CI- or definition-level, and fails outright when an Implemented row's verification claims unit- or integration-tested proof. This is the 9c689b6 shape, where a count update flipped six verified requirements back to Implemented; a simulated flip of PLT-04 was rejected before the file was restored.

### Tested (MVVM structure, ARC-04)

- **The MVVM claim is now checked at the source level.** `MvvmTests` proves every view model derives from `PageViewModel` or `ObservableObject`, commands come only from `RelayCommand`/`AsyncRelayCommand` (the only `ICommand` implementations in the app), all 11 view code-behind files hold nothing but `InitializeComponent()`, and every view maps to a view model registered in `App.xaml.cs`. `ARC-04` is Tested; the windows were not rendered on Linux, which stays an external check.

### Tested (REST integrations, ARC-06)

- **The REST-only claim is now checked.** `RestClientTests` fails if a Microsoft Graph, Key Vault, RestSharp, Refit or GraphQL SDK enters a project or the source, proves the Graph collector, connection verifier, Key Vault store and all three AI provider types take an `HttpClient`, and proves the Key Vault adapter rejects non-HTTPS or relative vault URIs before touching a credential. `ARC-06` is Tested; no tenant or vault was contacted.

### Tested (repository, factory and strategy patterns, ARC-10)

- **The claimed patterns are now checked rather than asserted.** `PatternTests` proves that one `SqliteStore` adapter satisfies all ten persistence ports, that `AiProviderFactory` returns an `IAiProvider` strategy for every provider kind, that all 16 modules are assessed through `IModule`, and that the ports stay in Application while the adapters live in Infrastructure with no reverse reference. `ARC-10` is Tested.

### Tested (design guidance provenance, PLT-04)

- **Every control now proves its published-guidance grounding.** `DesignGuidanceTests` evaluates the whole `ModuleCatalog` against the demo snapshot and fails if a control has no framework reference, if a reference falls outside the reviewed set, or if one of the seven required frameworks stops being mapped. `docs/03` gained a guidance-provenance section naming every source (Microsoft Learn, Purview, Entra, Graph, Security Copilot, ISO 27001/27701/42001, NIST, CIS v8, SOC 2, HIPAA, GDPR, PCI-DSS, OWASP) and a test keeps it there. No live guidance retrieval is built in. `PLT-04` is Tested.

### Fixed (stale status claim)

- **A status sentence now matches the tracker again.** The open-item-ledger entry said `REP-07` and `GOV-02` "moved to Implemented"; both are Tested, so the sentence now records that they were briefly Implemented and were later promoted back. `TrackerIntegrityTests` also checks every current-status claim in the documentation against the requirements file, so the six AIA-*/REP-05/DEP-01/SAF-04 statements stay aligned.

### Changed (attempt-scoped production confirmation)

- **Every live attempt that can change the tenant now spends the production confirmation, even when it never reaches the safety gate.** `ProductionConfirmation.BeginAttempt` consumes the operator's confirmation and returns a fresh one-shot token for the gate. The deployment executor spends it on entry, so a run refused because live execution is disabled or the authentication mode is wrong cannot reuse the tick; the provisioning service spends it before request validation for live runs. Dry runs leave the confirmation untouched, and a retry always requires a new confirmation. TE-129 records the tests.

  **Refinement:** the read-only `Discovery` phase is exempt. The executor now checks the phase before `BeginAttempt`, so a discovery run that executes nothing no longer burns the operator's tick; it stays unspent for the next phase that can change the tenant. TE-142 covers it.

### Tested (secure coding and least privilege, SEC-05)

- **The collector and SQL path are now checked, not just reviewed.** Tests prove the embedded compliance script exposes only read-only `Get-*` discovery plus certificate connection and local JSON output, rejects any tenant-mutating cmdlet, covers every discovery area and never accepts a credential or password. A hostile provider id round-trips through the store intact, and no `CommandText` in `src/` is interpolated. `SEC-05` is Tested with TE-128; the live cmdlets were still not run against a tenant.

### Tested (help center and search, HLP-01/HLP-02)

- **The help center content and its search are now proved outside WPF.** `HelpCatalog` owns the 12 beginner articles, the glossary, learning path and labs, and a case-insensitive filter over title, category and body. Tests cover every required subject, the extra sections, title/category/body matches, blank queries and no-match results. `HLP-01` and `HLP-02` are Tested with TE-127; the Help Center page itself was not rendered on Windows.

### Tested (canonical tracker suite, PLT-06)

- **The canonical tracker suite is now enforced, not just documented.** `TrackerIntegrityTests` adds checks that the required 00-08 documents exist, every internal tracker link resolves, the removed legacy trackers are absent and unlinked, and every stated status count agrees with the requirements file. `PLT-06` is Tested with TE-126. A broken dashboard link to the third-party review dashboard was fixed.

### Added (Settings warning-window seam)

- **The certificate expiry warning window is now proved on both sides of the Settings page.** `CertificateExpiryWarningWindow` loads `CertificateExpiryWarningDays` from the saved document and writes the edited value back on Save; the Settings view model delegates both operations to it. Tests cover a persisted 45 loading into the editor, a saved 90 round-tripping through the settings store, negative values clamping to zero and the default of 30. The UI project builds with zero warnings; the WPF view model was still not executed on Linux.

### Tested (secondary authentication modes, AUT-09/AUT-10)

- **Managed identity and interactive sign-in now have direct proof.** `EntraTokenProvider` builds a system- or user-assigned `ManagedIdentityCredential` and an `InteractiveBrowserCredential` with the loopback redirect without needing certificate or secret material, still requires valid tenant and client ids, and fails closed on an unsupported mode. `AUT-09` and `AUT-10` are Tested with TE-124. No token was acquired and no tenant was contacted; client-secret DPAPI storage (`AUT-11`) remains Windows-only and unverified here.

### Changed (tracker status audit)

- **Five requirements with existing proof were reclassified as Tested.** `GOV-02` and `REP-07` moved from Implemented, and `SRV-02`, `GOV-01` and `MON-05` from Simulated, because their existing tests (TE-46, TE-48, TE-32/41/49, TE-50/108 and TE-102/109/110) assert the acceptance criteria. Rows whose proof still depends on a live tenant, a sovereign cloud, a compiled setup or the real collector were left unchanged. The WPF pages for the onboarding and audit-insights workspaces compiled but were still not rendered on Windows. Counts are now 88 Tested, 28 Implemented, 24 Simulated, 8 Partial, 10 Unsupported, 1 Blocked of 159.

### Tested (AI assistant task coverage, AIA-01)

- **Every required assistant task is now explicitly instructed and the outbound context is proved sanitized.** The system prompt names recommendations, security/governance/compliance analysis, troubleshooting, deployment planning, executive summaries, reports, risk analysis and remediation guidance. A test builds an assessment with a failing and a passing finding, checks that only the failing one and the seven scores reach the provider, and confirms the owner's email is tokenized before egress. `AIA-01` is Tested; no live provider call was made.

### Fixed (tracker regression)

- **Six verified requirements were restored to Tested.** Commit `9c689b6` accidentally changed `DEP-01`, `AIA-03`, `AIA-04`, `AIA-05`, `SAF-04` and `REP-05` from Tested to Implemented while updating unrelated tracker counts. All six have existing evidence and are now counted as Tested again.

### Tested (one-click deployment, DEP-04)

- **One-click recommended deployment now has direct proof.** One-Click Recommended preselects every high and critical recommendation, builds the plan automatically, and is the only deployment mode that builds automatically. The new test also pins that no other mode has automatic plan building. `DEP-04` is Tested; simulation, approvals and phased execution remain mandatory.

### Tested (encryption in transit, SEC-15)

- **AI endpoints can no longer silently downgrade to plaintext.** The AI provider factory requires HTTPS for cloud and non-loopback endpoints and permits HTTP only for loopback local models. Tests also verify every Microsoft cloud, Graph and compliance endpoint and the Key Vault endpoint use HTTPS.

### Tested (offline operation, OFF-02)

- **Local-only and no-cloud operation now have direct proof.** `OfflineMode` and `CloudAiEnabled` filter the provider list to local entries before the factory constructs anything. Tests cover each mode independently, both modes together with a factory that would fail if a cloud provider were requested, and the fail-closed path when no local provider is configured.

### Changed (run-scoped production confirmation)

- **A production tick now authorizes one run only.** `ProductionConfirmation` is consumed by the deployment gate or authentication provisioning service and is no longer stored in `AppSettings`, so a previous run's checkbox cannot authorize a later deployment. The checkbox is cleared after each attempt, and regression tests prove a consumed confirmation blocks the next run before any tenant write.

### Tested (custom AI providers, AIA-05)

- **Custom APIs, endpoints and private LLMs now have direct proof.** A Custom provider uses its configured OpenAI-compatible endpoint and model, resolves its own environment key, sends the bearer request and parses the completion. `AIA-05` is Tested; the request ran against a stub handler.

### Tested (local AI providers, AIA-04)

- **Local AI coverage now has direct proof.** Ollama ships as a local preset, and Ollama, LM Studio and Open WebUI all map to the OpenAI-compatible local adapter and probe the loopback `/models` endpoint without requiring an API key. `AIA-04` is Tested; the probe ran against a stub handler, not a live local model.

### Tested (AI provider coverage, AIA-03)

- **Hosted AI provider coverage now has direct proof.** Azure OpenAI, OpenAI, Claude and Gemini presets exist, while the factory routes Claude and Gemini to native adapters and OpenAI-compatible kinds—including DeepSeek, Grok and OpenRouter—to the compatible adapter. `AIA-03` is Tested at the unit level; no live provider call was made.

### Added (certificate warning setting)

- **The certificate expiry warning window is editable in Settings.** Operators can change `CertificateExpiryWarningDays` without editing stored JSON; the value is loaded with the rest of the settings, updates the warning immediately, and is persisted through the normal Save path. A SQLite round-trip test covers load and save.

### Tested (framework readiness, REP-05)

- **Framework readiness now has direct coverage.** All seven required frameworks—ISO 27001, NIST CSF, CIS, SOC 2, HIPAA, GDPR and PCI-DSS—are present in the control catalog and produced by the mapper; coverage counts assessed controls, treats passing controls as covered and lists the rest as gaps. `REP-05` is Tested.

### Tested (deployment modes, DEP-01)

- **All six required deployment modes now have direct proof.** Assessment, guided, one-click, custom, expert and greenfield are defined and each has its own operator-facing description; existing policy tests cover their distinct plan and selection behaviour. `DEP-01` is Tested.

### Tested (what-if analysis, SAF-04)

- **What-if analysis now has dedicated proof.** Simulation validates operation payloads, reports pre-checks and post-checks, and explicitly states that no tenant change was made; an empty payload fails before approval, and the safety gate blocks execution until the operator acknowledges the what-if report. Three tests cover the three paths.

### Added (offline audit insights WPF slice, MON-05)

- **Audit exports can now be investigated in the app.** The new Audit Insights page previews and maps CSV columns, streams CSV/JSON files, applies combined filters, drills into findings and top users/operations, keeps an encrypted local import history with delete, and exports filtered Markdown or CSV. Offline analysis still never opens a tenant connection. Tests cover mapping, preview, 12k-row streaming, JSON arrays and Graph `value` wrappers, filter and drill-down semantics, exports and the SQLite history round trip. The WPF page compiled but was not rendered on Windows.

### Added (collaboration service)

- **Customer-hosted collaboration service**: `PurviewCopilot.Service` (ASP.NET Core, optional Windows service) with JWT validation, fail-closed startup, tenant-scoped endpoints for assessments, plans, approvals, audit and membership, and a `/health` probe. HTTPS and Entra authority/audience are mandatory outside the test environment.
- **Shared store**: `PurviewCopilot.Collaboration` uses EF Core 10 against SQLite (single node) or SQL Server (team), with optimistic concurrency stamps, payload and operation limits, and a schema marker. Versioned migrations are still to come.
- **Seven-role server-side RBAC**: Viewer, Analyst, Designer, Operator, Approver, Auditor and Application Administrator, each with an explicit permission set. Authorisation is resolved from the membership table on every request, so a path parameter cannot cross tenants and an Entra role alone grants nothing.
- **Durable approvals and shared audit**: approvals survive restarts, bind to the plan hash, expire after seven days and refuse self-approval; the audit is a per-tenant SHA-256 chain with a verification endpoint.
- **Service operations**: `installer/Install-CollaborationService.ps1` registers the Windows service with restart-on-failure and `-WhatIf`; CI now runs the service test suite.

### Added (guided onboarding wizard, GOV-01)

- **The missing onboarding wizard now exists as a product page.** It starts from a real assessment recommendation, walks the nine questions (what, why, prerequisites, role, licence, impact, risk, evidence, recovery), then blocks completion until sandbox validation and recovery review are confirmed. It records operator/time but never approves or applies a change. Four state-machine tests cover order, navigation, gating and completion. The WPF page compiled but was not rendered on Windows.

### Added (product rollback path, SAF-02)

- **Rollback rehearsal is now a product path, not a library-only capability.** The deployment rollback action reconstructs the pre-change state from the stored backup and records the rehearsal in the phase log. Operators can run `pgc rollback-rehearse --backup <backup.json> --plan <plan.json> [--out report.json]`; a process-level integration test writes a real backup/plan, invokes that CLI and verifies exit 0 and the saved report. SAF-02 moves to Tested; live tenant restore remains unexecuted.

### Changed (product-owner decisions, 28 November 2026)

- **Renamed the product to Purview Deployment & Governance Assistant.** Belle-Raja Corp appears only as publisher/owner in metadata and About; the executable keeps the internal `PurviewGovernanceCopilot` identifier. No Microsoft affiliation is implied.
- **Distribution is now a per-user Windows EXE setup.** `installer/PurviewDeploymentGovernanceAssistant.iss` and `installer/build.ps1` produce `dist/Purview-Deployment-Governance-Assistant-Setup.exe` with Start Menu and optional desktop shortcuts, uninstall registration, data-preserving upgrades and optional signing. Legacy package formats are superseded; the setup has not been compiled or installed on Windows here.
- **Automatic updates and production Authenticode signing are out of scope for this release.** Manual versioned releases, checksums, SBOM and provenance remain; unsigned setups must not be described as publisher-verified.
- **Disclaimer and production-use gate (SAF-06).** `DisclaimerPolicy` carries the draft disclaimer marked for legal review, records version/user/time, blocks unknown environments and requires production confirmation plus sandbox validation or a documented exception. The deployment gate validates the acknowledgement evidence itself, treats an unclassified tenant as Unknown, and authentication provisioning uses the same gate before its first tenant write. The disclaimer, phased-deployment and provisioning tests prove every blocked case makes no gateway or PowerShell call.
- **Installation requirement records reconciled:** INS-01/03/06 are simulated definitions, INS-02/SEC-11/SEC-16 are unsupported by owner decision, and INS-07 is blocked on a Windows/Inno build artifact.

### Added (rollback rehearsal, SAF-02)

- **Rollback can now be proved before a tenant is touched.** Per-object-type reversal handlers cover every built-in module, and `RestoreRehearsal` applies a plan in memory, reverses it and compares the JSON state with the captured original. Missing before-state, unsupported modules and irreversible work fail closed; no tenant call is made. Seven new tests supplement the six readiness tests. Live restore remains external and is recorded as such.

### Added (DSPM readiness, DSC-08)

- **DSPM existence is no longer guessed from a missing flag.** `DspmReadiness` derives a state from the E5/A5/G5 licence, unified audit, collected tenant signals and a named admin attestation with a 90-day freshness limit, returning EnabledAndVerified, ConfiguredButNotVerified, PrerequisitesMissing, NotDetected, Unknown, UnsupportedInCloud, InsufficientPermission or StaleEvidence. DSP-01/02 now warn when nothing was read instead of failing, and DSP-03 requires verified DSPM plus DLP. Nine tests cover the matrix; live E5 verification remains external.

### Changed (third-party review reconciled to the delivery prompt)

- **The 27-repository review now has one canonical evidence set.** `docs/project/third-party-research/` holds 27 `EXT` rows with immutable HEAD SHAs, licence/provenance, security, API and integration registers; the earlier summary doc was removed. The adopted audit-insights capability is recorded as design-only with no code copied. `MON-05` was corrected from Tested to Partial because the prompt requires a WPF vertical slice, which is the next task in `NEXT-SESSION.md`.

### Added (offline audit-log insights, MON-05)

- **Exported Purview audit logs can now be investigated without a tenant.** `pgc audit-insights --file <csv|json>` parses a Unified Audit Log locally and reports event/user/IP counts, the time range, top operations and users, and findings for bulk downloads (20 in 30 minutes), after-hours activity and sensitive mailbox/sharing operations. CSV, Graph-style JSON, quoted cells and malformed rows are covered by seven tests. The capability was chosen after reviewing 27 public repositories; `docs/project/trackers/09-public-repository-review.md` records every licence, verification and decision, and no third-party code, binary or asset was copied.

### Added (open-item ledger)

- **Every Partial, Unsupported and Blocked requirement now has one place that says what is real and what is missing.** `docs/project/trackers/08-completion-ledger.md` records the exact blocker for each of the 12 Partial, 7 Unsupported and 1 Blocked requirement, and a tracker test fails if the ledger and the requirement file disagree. `REP-07` and `GOV-02` were recorded as Implemented at that point because their code and unit tests were complete and only a Windows UI run was outstanding; the later status audit promoted both back to Tested.

### Added (release publication)

- **Tag builds now publish a release with hashes and attested provenance.** The new `release` job writes `SHA256SUMS` for the executable, setup package, SBOM and release manifest, attests build provenance with GitHub's attestation service, and creates the GitHub release with every asset. SBOM and provenance were already produced by CI; they were never published together with hashes. Authenticode signing remains blocked on a certificate.

### Added (hands-on labs)

- **Three guided labs now sit next to the glossary and learning path in Help.** Each lab uses only shipped behaviour (`pgc assess --demo`, `pgc decision-pack --demo`, plan simulation) and ends before approval, so a new operator can practise reading a tenant, interrogating a recommendation and recognising an unsafe plan without touching a real tenant. A test pins the commands and the stop-before-apply rule.

### Added (signed update manifests)

- **An update manifest can now be verified against a publisher key, not just HTTPS.** `UpdateManifestSignature` signs a canonical `version/URL/SHA-256` payload with RSA-PSS over SHA-256, and `UpdateChecker` accepts an optional public key: with a key configured, unsigned, tampered or wrong-key manifests are rejected before any download. Four tests cover acceptance, unsigned, tampered and wrong-key paths. Installation stays manual and no Authenticode or hosted manifest exists.

### Fixed (script injection through imported plans)

- **A newline in an imported plan's title or target could start a PowerShell line.** Script headers and manual-step comments interpolated those strings directly, so a crafted JSON package could place a command after a comment. Title, tenant, operation id, target and derived control ids are now flattened before they reach a comment, and a test feeds a plan with embedded CRLF through both the apply and rollback generators. The cmdlet bodies themselves were always fixed templates and never interpolated payload data.

### Added (tracker integrity checks)

- **The tracker files now test themselves.** Four tests read `01-requirements.csv`, `04-test-evidence.csv` and the dashboard: ids must be unique, statuses known, dashboard counts must match the requirement file, every evidence row must point at an existing requirement and test file, and every Tested requirement must have an evidence row (ranges such as `AIA-06..AIA-10` are expanded). They immediately caught three evidence rows pointing at deleted `UX-*` requirements; those rows now reference the requirements they actually cover. CI also now fails the vulnerability step instead of printing the report and exiting zero.

### Added (onboarding guidance)

- **Nine answers per recommendation, plus a glossary and a learning path.** `OnboardingGuideBuilder` derives what, why, prerequisites, role, licence, impact, risk, evidence and recovery from the recommendation, the collected licences and each operation's reversibility; a missing licence reads as blocked rather than as a footnote. The glossary has 19 terms and the learning path has seven stages with the artefact each produces; the Help Center now lists both and searches them alongside the existing articles. Six tests, plus a compile-checked Help view. No step-by-step wizard or hands-on labs yet.

### Added (store migration)

- **`pgc store-copy` moves a single-node collaboration database to a shared one.** It migrates both stores, then copies memberships, assessments, plans, approvals and the audit chain, preserving GUID identifiers, plan/approval links and audit sequence numbers, and refuses a non-empty target or the same database. Three tests cover the copy and both guards; the command ran end to end between two SQLite files. SQL Server remains unverified because no instance is available.

### Added (deployment view surfaces)

- **The deployment view can export the decision pack and show brownfield debt.** An `Export decision pack (.md)` button writes the pack through the audited workspace export, and the Brownfield mode renders a debt card listing each item's id, severity, evidence and remediation. Both are compile-checked and the XAML is well-formed; the WPF window itself was not run on this host.

### Added (brownfield onboarding)

- **Existing tenants get a debt list and three incremental waves.** A new Brownfield deployment mode preselects only critical and high work, and `BrownfieldAssessmentBuilder` names nine kinds of debt with the evidence that triggered them — audit off while Purview is configured, all-test DLP, labels nothing publishes, partial retention coverage, a cloud-only DLP boundary — then schedules fixes in increasing-severity waves. Six tests. The WPF deployment view does not display it yet, and conflicts are inferred from configuration counts rather than object-level overlaps.

### Added (decision-pack export path)

- **`pgc decision-pack --demo`** builds the sample assessment and plan, then writes the Markdown decision pack through `GovernanceWorkspace.ExportDecisionPackAsync`, which records the export in the audit log. Offline commands no longer construct the Windows certificate stack, so the command compiles and runs on the same host as the rest of the CLI. It was not executed in the Linux build environment because every stored payload is DPAPI-encrypted.

### Added (restore readiness)

- **Backups can be checked for restore readiness.** `RollbackPlanner` checks that a backup belongs to the plan's tenant, uses a supported schema, parses, covers every operation and contains the object export when a deletion must be recreated; missing coverage, irreversible work and absent exports make it unready instead of silently partial. It produces a manual checklist. A no-op executor that would have reported success without issuing any command was removed rather than shipped.

### Added (decision pack)

- **Three scoped options with the evidence a change board needs.** `DecisionPackBuilder` derives Minimum (critical only), Recommended (critical/high/medium) and Enhanced (all) from the recommendations, then adds phases, module owners, acceptance criteria, licence costs (prices only when supplied) and rollback limits, including irreversible operations by id. `DecisionPackRenderer` exports Markdown. Wiring it to a report type or CLI command is still open.

### Added (irreversibility)

- **Each operation now states how far it can be undone.** A new `Reversibility` value distinguishes reversible, backup-restorable and irreversible work; generated updates are restorable, plans count and name irreversible operations, and the deployment gate refuses to run any of them until the operator accepts the risk. Older plans default to reversible.

### Security (lab secrets)

- **Client secrets are lab-only, capped and rotated.** A new policy defaults lab secrets to 12 months, refuses anything beyond Entra's 24-month maximum, warns 14 days before expiry and treats a missing expiry as expired. Provisioning enforces it; certificates remain the only production credential.

### Security (plugin trust)

- **Plugins must be signed and declare their permissions.** The loader now requires a `<name>.plugin.json` manifest whose publisher key verifies the DLL's SHA-256, whose name and version match, and whose permissions stay inside the `assessment:read` allowlist. Unsigned, tampered or over-permissioned assemblies are rejected before any code runs; eight tests cover the rejection paths.

### Changed (service quorum)

- **The service enforces its own approval quorum.** `Collaboration:Approval:{Security,Compliance,Cab}` sets distinct approvers per stage; values outside 1-9 stop startup, and three tests prove a staged two-person decision over HTTP, invalid-configuration rejection and the single-approver default.

### Added (versioned schema)

- **The shared store is migration-managed.** A committed EF Core `InitialCreate` migration replaces `EnsureCreated`, so the schema is versioned and startup applies pending migrations. Three tests prove a fresh file is created by the migration, initialization is idempotent and the migrated schema serves the store; all 43 service tests now run against the migrated schema. SQL Server uses the same migration but is still unverified against a real instance.

### Added (approval quorum)

- **Per-stage approver quorum.** Security, Compliance and CAB can each require 1-9 distinct approvers, configured in Settings and enforced inside the shared approval workflow. One person cannot satisfy a stage twice, a change request resets the round so earlier approvals cannot be reused, and invalid configuration is rejected rather than silently ignored. The service host still uses the default single approver per stage.

### Added (release provenance)

- **SBOM and a release manifest.** `New-ReleaseProvenance.ps1` produces a CycloneDX 1.7 SBOM for the solution and `pgc provenance` writes a manifest with the product, version, commit, SBOM digest and SHA-256 of every shipped artefact. CI publishes both. Missing artefacts fail the manifest instead of producing incomplete provenance; signing and build-service attestation remain open.

### Added (collaboration client)

- **Typed client for the collaboration service.** `CollaborationClient` covers identity, assessments, plans, staged approvals with an `If-Match` stamp, audit verification and member management, with errors mapped to actionable 401/403/404/409 messages. A bearer handler keeps token acquisition out of the UI, and an already-set `Authorization` header is preserved. Eight end-to-end tests run against the real host, covering role enforcement and tenant-scoped round trips. The desktop screens still use local storage and are the remaining binding work.

### Added (admin consent hand-off)

- **A consent link the operator can act on.** When programmatic admin consent fails, provisioning now returns a tenant-specific admin-consent URL and the exact administrator role needed, and a successful grant records a re-grant link. The link carries only the tenant and application id — never a secret — and respects the GCC High/DoD authority.

### Added (certificate lifecycle)

- **Overlap rotation policy.** Certificates remain the default credential with a 12-month default, but rotation is now a tested policy rather than an instruction: a 30-day expiry warning, explicit acknowledgement for lifetimes over 24 months, and an ordered plan that adds and validates the replacement before retiring the old key after a 7-day overlap. The settings rotation action reports the overlap deadline.

### Added (Entra permissions)

- **One permission manifest, resolved at runtime.** The provisioner previously requested a fixed six-permission set that did not match what the collectors call, including the broad `Directory.Read.All`. A single read-only manifest now declares every permission, covers Conditional Access, roles/PIM, apps, devices, sites and teams, and provisioning resolves the role ids from the tenant's Microsoft Graph service principal, failing loudly on an unknown permission instead of requesting an invented id. The erroneous delegated-scope consent call was removed; app-only consent is app role assignments only.

### Added (change safety)

- **Pre-execution drift recheck**: a phase records a deterministic fingerprint of the governance signals it was simulated against. Immediately before execution the desktop client re-collects the tenant and refuses when anything changed, and `DeploymentGate` blocks unless the recheck ran and the fingerprint still matches. A changed tenant therefore invalidates the approval instead of silently applying it to a different state.

### Changed

- **Canonical tracker suite**: requirements, deliverables and traceability status were spread across three documents that could disagree. They are replaced by `docs/project/trackers/` (dashboard, requirements, Purview capabilities, Entra permissions, test evidence, risks and decisions, platform support, release gates), with all 135 legacy requirement ids migrated and 21 requirements added for the current master prompt. The superseded `docs/07`, `docs/08` and `docs/09` are removed and every inbound link now points at the dashboard.
- **.NET 10 LTS**: all projects target .NET 10 and the SDK is pinned in `global.json`; CI and CodeQL use the .NET 10 SDK. The About page, installer metadata, admin guide and README state .NET 10.

### Added

- **Plan-bound approvals**: every approval now records a SHA-256 fingerprint of the plan's tenant, mode and operations. A decision against a changed plan is refused and the earlier decisions are invalidated, a submitted request expires after seven days, and the requester cannot approve their own change. `GovernanceWorkspace` re-reads the stored plan before each decision, so the check cannot be bypassed by the UI. Five new tests cover hash stability, expiry, self-approval and the recorded evidence.
- **Windows lifecycle gate**: `PlatformSupport` now validates build, edition, servicing branch and ESU against an 11-release matrix, refuses end-of-life releases and Windows 10 Home/Pro, and warns inside 90 days of end of support. The WPF shell reads the real build and edition from the registry. Covered by 14 tests.
- **Dependency audit gate**: NuGet audit advisories (`NU1901`–`NU1904`) are build errors, so a known-vulnerable package cannot be merged silently.

### Fixed

- **High-severity SQLite advisory**: `Microsoft.Data.Sqlite` 10.0.15 pulled `SQLitePCLRaw.lib.e_sqlite3` 2.1.11, which is affected by GHSA-2m69-gcr7-jv3q. `SQLitePCLRaw.bundle_e_sqlite3` 2.1.14 is pinned and the vulnerability scan is clean.
- **DPAPI test portability**: the six tests that exercise Windows DPAPI are marked with a Windows-only fact, so a non-Windows audit host reports them as skipped with a reason instead of failing them.
- **Duplicate compliance control id**: two Compliance Manager controls both used `CPM-07`, so findings from "Service principals avoid client secrets" and "Secure score is actively managed" collided when remediation actions were keyed by finding id. The client-secret controls are now `CPM-06` (service principals) and `CPM-07` (app registrations), the secure-score control is `CPM-08`, and `Catalog_CoversEveryModule_WithAtLeastTwoControls` fails if a control id is ever duplicated again.

### Changed

- **Per-module lifecycle**: deployment validation now re-evaluates each touched module's own rules before and after a phase, not just tenant-wide counters, and every drift signal carries its module so monitoring is attributable. This closes MOD-02; the remaining DSPM/Defender evidence gaps are tracked separately under DSC-08/DSC-11.
- **Repository cleanup**: removed the stale duplicate status table from `docs/07` (now an index to the authoritative tracker), deleted generated installer intermediates from `dist/` and the abandoned tenant-rollout archive, consolidated two trend-series implementations into `TrendReport`, and removed the unused `IChangeExecutor.RollbackAsync` path that only returned a validation message. Trackers and roadmap now agree on the delivered/partial/blocked boundary.

### Added

- **Tamper-evident audit log**: every entry stores the SHA-256 of its canonical fields plus the previous entry's hash. `IAuditLog.VerifyAsync` recomputes the chain in insertion order and names the first broken entry; existing databases are backfilled on first open. A **Verify audit log integrity** action is available in Settings.
- **Provider health circuit breaker**: the AI failover orchestrator now probes each candidate with a five-second timeout before dispatch, records `Unhealthy` attempts, and cools a failing provider down for two minutes so subsequent calls go straight to the fallback.
- **DPAPI secret protection**: the lab Entra client secret is encrypted at rest with Windows DPAPI (`CurrentUser`) through `DpapiSecretProtector`, which uses crypt32 directly and adds no package. Legacy plaintext secrets are encrypted on the next save; a secret protected under another profile decrypts to empty rather than throwing.

### Added (Phase 1.2)

- **Real PowerShell payloads**: `PurviewScriptLibrary` generates idempotent cmdlets for labels, label policies, auto-labelling, DLP create/enforce, retention labels, retention policies, audit enablement and audit retention. Controls without a reliable cmdlet are emitted as explicit `MANUAL` steps with the verification command.
- **Rollback script**: generated in reverse operation order, naming the pre-change backup and leaving destructive removals commented for approval.
- **Configuration-as-code**: change plans export as a portable JSON package and as `.ps1`, and import back with a new plan id so simulation and approval cannot be bypassed. Deployment gained Export JSON / Export PowerShell / Export rollback / Import plan / Apply (gated) actions.
- **Command state refresh**: plan-dependent buttons now enable and disable correctly after a plan is built or imported.

### Added (Phase 1.3)

- **PDF, DOCX and XLSX exports**: a paginated PDF 1.4 writer with base-14 fonts, plus OOXML DOCX and XLSX packages built directly with `ZipArchive` — no new dependencies. XLSX carries Scores, Findings and Frameworks sheets. All three are available from Reports.
- **Binary report path**: `IReportExporter.RenderBytes` with a text default, and `GovernanceWorkspace.ExportReportAsync` now writes bytes so every format shares one audited export path.
- **Persona dashboards, risk heatmap and trends**: Executive, Security, Governance and Compliance tabs; module × severity heatmap of open findings; the last twelve overall scores charted from stored assessments with maturity trail and delta.
- **MSP tenancy**: a `tenant_profiles` registry with DPAPI-protected credentials, save/activate from Settings, in-session evidence cleared on activation, and a cross-tenant Portfolio tab built from each tenant's latest assessment.
- **Legacy package format (removed).** The superseded package project and artifacts were removed when the EXE setup became the only approved distribution.
- **One-click deployment**: One-Click Recommended now builds the preselected high/critical plan automatically, with the mandatory simulation and approvals unchanged.
- **Real workload counts**: mailbox and OneDrive totals come from Graph usage reports with `Reports.Read.All` instead of being approximated from enabled users.
- **Security assurance**: added `SECURITY.md` (disclosure, bug bar), `docs/10-security-assurance.md` (SDL phases, SSDF mapping, threat model, release sign-off) and a CodeQL C# workflow.
- **Deeper Entra discovery**: role inventory, active assignments, PIM eligibility, service principals with secrets and Conditional Access enabled/MFA counts now feed the Compliance Manager rules.
- **Customer-information guard**: the privacy detector now catches labelled customer/client/tenant names, organisation names with legal suffixes and titled person names, so they are masked or blocked like other customer data.
- **Distinct deployment modes**: Assessment Only blocks plans, Guided preselects high/critical, One-Click builds the recommended plan automatically, Custom starts empty, Expert preselects everything and Greenfield selects the first-run foundation set.
- **Plugin modules**: external `IModule` assemblies in `%LOCALAPPDATA%\PurviewGovernanceCopilot\plugins` are discovered and registered as custom modules; broken assemblies are skipped and plugins cannot impersonate a built-in.
- **Upgrade rollback**: a shipped PowerShell script uninstalls the current application and installs a named previous package with `-WhatIf` support and verbose logs, removing the manual uninstall/reinstall step.
- **Greenfield baseline**: an empty tenant is detected from evidence and Greenfield preselects the foundational label, DLP, retention and audit controls; a configured tenant gets an explicit warning instead of a false baseline.
- **Licence price list**: Settings takes optional monthly SKU prices, so unused and over-assigned seats report a monetary opportunity instead of zero.
- **Report types**: Reports selects Full, Executive, Governance, Security, Compliance or Remediation; HTML, PDF and Markdown filter findings and recommendations to the audience, and JSON records the type.
- **Platform floor**: the manifest no longer claims Windows 7/8/8.1, and a shared `PlatformSupport` check refuses pre-1809 builds before the database opens.
- **Trend report**: Monitoring exports a Markdown time series of overall, security, governance, compliance and risk scores with first-to-last direction and per-assessment rows.
- **Per-customer RBAC**: tenant profiles carry Viewer/Operator/Approver/Administrator assignments, editable in Settings. Tenant visibility, activation, edits, portfolio and deployment operator/approver checks are enforced; legacy profiles stay limited to their recorded owner.
- **Object-level backups**: **Back up tenant objects** exports labels, label/auto-label policies and rules, DLP, retention and compliance tags with the read-only script and stores the JSON as an encrypted backup.
- **Phased production deployment**: six ordered phases, one at a time, each simulated, backed up, approved by someone other than the operator, executed through an opt-in live executor and validated against a fresh snapshot. A failed phase blocks its successor; destructive phases require risk acceptance.
- **Automatic deployment protection**: a safety gate blocks execution when simulation, approval, backup, rollback package, authentication, connectivity or risk acceptance is missing.
- **Post-deployment validation**: compares tenant identity, audit, labels, DLP, retention and collection warnings against the pre-phase snapshot and records every check.
- **Authentication Provisioning Center**: Settings can create the Entra app registration, enterprise application/service principal, certificate or lab secret, owners, least-privilege Graph role assignments and admin consent, then validate the new credential. Dry run, separation of duties, 10-year acknowledgement, a generated rollback script and automatic settings/tenant save are included.
- **Certificate algorithms**: RSA 2048/3072/4096 and ECC P-256/P-384 with 6–120 month lifetimes, public DER export for Graph keyCredentials, and ECDSA-aware install.
- **Config-as-code breadth**: Deployment exports existing labels, DLP, retention and compliance tags to JSON with a read-only PowerShell script, and saves ARM, Bicep and Terraform templates for the Purview account.
- **Unattended scheduling**: Monitoring generates a PowerShell script that registers a daily Task Scheduler job running `pgc assess` and writing timestamped HTML reports.
- **Government clouds**: a Cloud selector routes Entra authority, Graph scope and hosts, the connection test and compliance PowerShell to Commercial/GCC, GCC High or DoD endpoints.
- **Portfolio export**: the Dashboard exports the cross-tenant portfolio to CSV with quoting and one aggregate row per customer.
- **Alert webhooks**: Monitoring delivers alerts to an operator HTTPS webhook, on demand or after a scheduled check, with non-HTTPS URLs rejected.
- **Key Vault**: certificate PFX upload/import from Settings, authenticated with the configured Entra credential; the Windows store remains the default.
- **Action centre**: open findings carry an owner, due date, status and notes, persisted per tenant in `finding_actions` with DPAPI-encrypted notes.
- **Update check**: Settings validates an https manifest, compares versions and downloads an installer only when its SHA-256 matches; installation remains manual and unsigned.
- **AI ledger totals**: Monitoring aggregates every stored usage row in SQL instead of the newest 1,000, so spend and token totals cannot silently truncate.
- **Provider order**: Settings moves providers up or down, persists priorities 1..n and that sequence drives auto-switch; covered by ordering tests.
- **Headless CLI**: `pgc assess` (including `--demo`) writes any supported report format to a path for pipelines, and `pgc verify-audit` checks the chain, sharing the desktop evidence store and workspace.
- **Legacy package format (removed).** The superseded package project and artifacts were removed when the EXE setup became the only approved distribution.
- **Encrypted evidence**: assessment, change-plan, approval and backup payloads are DPAPI-encrypted before they reach SQLite and decrypted on read, with legacy plaintext rows still loading.
- **AI usage ledger**: Monitoring reports request count, tokens, success rate and estimated spend from the local ledger.
- **Continuous monitoring**: an optional in-app check interval (minimum 15 minutes) that re-runs the read-only assessment and refreshes drift and licence signals, plus locally generated alerts for drift, score regressions and critical failures.

### Changed

- `AppSettings` is now a record so the settings document can be copied with a protected secret without mutating the live object.
- Test suite expanded from 36 to 51 tests (audit chain, tampering, DPAPI round trip, unhealthy provider, cooldown, real payloads, manual fallback, rollback order, config-package round trip).
- Roadmap Phase 1.1 is 3 of 5 complete; Phase 1.2 is 2 of 4 complete with rollback and config-as-code partially done. SQLCipher page encryption, a signed build/update channel, a live executor, per-object config export and ARM/Bicep/Terraform remain open.

## [1.0.0] - 2026-11-25

### Added

- **Domain**: 16-module, 48-control catalog; deterministic scoring (security, governance, compliance, maturity, risk, AI governance, Copilot readiness); sensitive-data detection with Luhn validation; redaction/tokenization/masking/blocking.
- **Application**: assessment orchestration, recommendation generation, change-plan builder with change-management pack, 3-stage approval state machine, backup capture, drift detection, licence optimisation, framework mapping, HTML/JSON/CSV/Markdown report exporters, AI failover orchestrator, privacy-guarded copilot service.
- **Infrastructure**: Microsoft Graph discovery (licensing, users, roles, conditional access, secure score, devices, app secrets); read-only Security & Compliance PowerShell collection; SQLite persistence with schema; Windows certificate lifecycle (create/import/export/install/rotate/remove/expiry); Key Vault PFX storage over REST; Entra certificate/managed identity/interactive/secret credentials; OpenAI-compatible, Anthropic and Gemini adapters; change simulation and rollback validation.
- **UI**: WPF shell with executive dashboard, assessment, deployment/approval, monitoring, reports, AI assistant, settings/certificate wizard, searchable help center and about page.
- **Tooling**: 36 automated tests, installer projects, GitHub Actions CI, full documentation set.

### Known limitations

- Live tenant mutation is disabled in this build; apply generates the reviewed script instead of executing it.
- PDF/DOCX/XLSX exports are not implemented; HTML is print-ready for PDF.
- ARM/Bicep/Terraform export and multi-tenant MSP switching are not implemented.
- Legacy installer projects are no longer part of the repository.
