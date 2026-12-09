# Next session checkpoint

**Date:** 2026-12-08. **Branch:** `main`. **Baseline:** `1b083d4` (pushed); fetch latest HEAD first.
**State:** buildable, tests green; 676 total / 672 pass / 4 Windows-only skipped.

## Next session starts here — the December 2026 master prompt

The owner attached `Guided_Purview_Setup_Completion_Prompt_Dec2026.md` as the work order. Its
baseline (`b2a6bea`) is older than the current `main`, so fetch latest HEAD first and recheck every
claim with evidence. The audit started in
[`docs/project/trackers/08-master-prompt-audit.md`](docs/project/trackers/08-master-prompt-audit.md);
work it in the prompt's order: audit, plan, implement, verify, reconcile, report.

1. ~~Reclassify the requirement statuses.~~ **Done on 8 December 2026.** The 16 Unsupported, Blocked
   and Partial rows now use `Tested-Local`, `Tested-Contract`, `Guided-Manual`,
   `Implemented-Pending-Owner-Validation` and `Not-in-scope-by-owner-decision`; the ledger and the
   tracker tests carry the same vocabulary.
2. ~~Fabric/OneLake transition assessment.~~ **Done on 9 December 2026.**
   [`docs/project/fabric-onelake-transition-assessment.md`](docs/project/fabric-onelake-transition-assessment.md)
   maps the sixteen modules to verified Fabric and OneLake capabilities with source URLs and dates,
   and lists the gaps, licensing, roles, sequence and the four owner decisions. No parity claim and
   no automation.
3. ~~Lifecycle alignment.~~ **Done on 9 December 2026.**
   [`docs/project/microsoft-lifecycle-alignment.md`](docs/project/microsoft-lifecycle-alignment.md)
   gives each change its date, effect, replacement, status and source. It corrected the
   Defender for Cloud Apps file-policy date: 6 January 2027 covers SharePoint and OneDrive only,
   non-Microsoft workloads have until 30 April 2027.
4. ~~Remaining audits.~~ **Done on 9 December 2026.**
   [`docs/project/remaining-audits-dec2026.md`](docs/project/remaining-audits-dec2026.md) records the
   five audits, the three defects fixed (unobserved stream readers on cancellation, a non-atomic key
   write, and a bootstrap log that named the tenant and the administrator) and what stays unverified.
5. **Owner-run evidence.** The 11 open rows wait on the owner: Tested-Local (IDN-02), Tested-Contract
   (ARC-05, SRV-07), Guided-Manual (DSC-11, DSC-15, DSC-16, AIA-02) and
   Implemented-Pending-Owner-Validation (DEP-03, IDN-01, IDN-03, INS-07). Each row names the exact
   run, and the admin guide carries the portal steps.

6. ~~Final reconcile and report.~~ **Done on 9 December 2026.**
   [`docs/project/final-reconciliation-dec2026.md`](docs/project/final-reconciliation-dec2026.md)
   reconciles the trackers against the proof, lists the 11 owner-run rows, and states that the Windows
   evidence belongs to `1f93ad0`, `fc92702` and `67b5ccb`, not to HEAD. The master-prompt work order
   is complete; what remains is owner-run evidence and the release decision.

Do not enable Actions, dispatch workflows, publish releases or attempt Windows/QEMU here.

**GitHub Actions policy:** every workflow in `.github/workflows` (`ci`, `codeql`,
`cleanup-actions-runs`, `ui-smoke`) must remain manually disabled. Do not enable Actions or any
workflow without the owner's explicit approval. When approval is given for a Windows smoke run:
`gh workflow enable ui-smoke.yml`, `gh workflow run ui-smoke.yml --ref main`, watch the run, download
the `ui-smoke-results` artifact, record the TRX result, then `gh workflow disable ui-smoke.yml` and
disable Actions again. If the repository-level Actions switch is off, the owner re-enables it only
for that approved run.

## 6 December 2026 — Windows run 9 and first ci attempt

- **`ui-smoke` run 9 passed 16/16 Windows WPF facts** (run `47603993195`, `main` @ `1f93ad0`, GitHub
  windows-latest runner .NET 10, TRX artifact `ui-smoke-results` id `15967544717`, archive sha256
  `23bec6882f6d13b685e98adc5459eb071cc44f9b83de1097f847faff775825e3`). TE-174 and TE-176 now record
  this run; it supersedes run 8 for the current `main`.
- **`ci` run 142 executed the full Windows suite green, then failed before the installer.** The
  build passed, `dotnet test` passed 571 desktop tests, the service suite passed 54 and the WPF smoke
  suite passed 16, all with 0 failed and 0 skipped. The next step, `Install Inno Setup`, exited 1
  because the runner already had Inno Setup 6.7.1 and the pinned Chocolatey install of 6.3.3 treats
  a newer version as a failure. `Build EXE setup`, Trivy, SBOM and provenance were skipped, so no
  EXE or release artifact exists. The step now uses the installed compiler and only invokes
  Chocolatey when `ISCC.exe` is missing; the workflow has **not** been rerun and needs new owner
  approval.
- **Both workflows were disabled again after the runs.** GitHub reports `disabled_manually` for
  `ci` and `ui-smoke`. The repository-level Actions switch remains as the owner left it.

## 6 December 2026 — Assessment Learn smoke re-run

- **`ui-smoke` run 8 passed 16/16 Windows WPF facts** (run `47591563332`, `main` @ `f3e74e5`, GitHub
  windows-latest runner .NET 10, TRX artifact `ui-smoke-results` id `15963295698`). The passing TRX
  includes `AssessmentPageRendersAndRunsTheSampleTenant` and
  `HelpPageRendersLearnReferencesAndFiltersThem`, so the row-carried Assessment Learn command was
  actually exercised on Windows. TE-176 records this run; it supersedes run 7 for the current `main`.

## 4 December 2026 — Windows smoke suite executed

- **`ui-smoke` run 7 passed 16/16 Windows WPF facts** (run `47579222055`, `main` @ `11787cc`, GitHub
  windows-2025 runner .NET 10, TRX artifact `ui-smoke-results` id `15957334168`). TE-176 confirms the
  Assessment row-carried Learn command still opened Help with the finding module selected and only
  that module's references. This supersedes run 6 for the current `main`.

- **`ui-smoke` run 6 passed 16/16 Windows WPF facts** (run `47439660579`, `main` @ `12aa0e8`, GitHub
  windows-2025 runner .NET 10.0.404, TRX artifact `ui-smoke-results`). Every page laid out with its
  real view model and its commands ran; Help search, the module picker, Learn links, onboarding
  walkthrough/offline run, settings save, dashboard refresh and tabs, and the sample assessment all
  have executed evidence. TE-161, TE-164, TE-166, TE-167, TE-168 and the new TE-174 record it.
- **The run found real defects the Linux build could not:** `Run.Text` binds two-way by default, so
  every `Run Text="{Binding ...}"` against read-only view-model properties threw
  `XamlParseException` at layout; `ProgressBar.Value` and the read-only disclaimer `TextBox` had the
  same problem. All are now `Mode=OneWay`. The Help search now trims surrounding whitespace. The
  smoke helper counts only visible text, so collapsed sections no longer pass assertions.
- **The workflow was trimmed afterwards** to restore and build only the smoke project (its UI
  project reference brings the other layers). That trimmed definition has not itself been
  dispatched; the passing facts above come from the earlier, untrimmed workflow.
- **`GOV-01` promoted to Tested** on that executed page evidence.
- **Owner decisions D-06 to D-16 recorded.** ARC-01 is superseded by .NET 10 and moves to
  Unsupported; CHG-05 closes as gate-only and moves to Tested; code signing is waived and its
  hooks are being removed; Windows runs on the owner's host via Bottles/Wine (this sandbox has no
  KVM or privilege escalation); the commercial tenant consents once through `/adminconsent`; the
  Graph SDK, WAM SSO, live apply, desktop/service wiring, one manual `ci` run and independent review
  are scheduled. Current counts (8 December 2026): 108 Tested, 1 Tested-Local, 2 Tested-Contract,
  24 Simulated, 12 Implemented, 4 Implemented-Pending-Owner-Validation, 4 Guided-Manual and
  5 Not-in-scope-by-owner-decision.

## Completed

- **Product-owner decisions applied.** Product is **Purview Deployment & Governance Assistant**,
  published by Belle-Raja Corp (owner mentions only). Metadata, window title, About, scripts and
  docs were updated.
- **EXE setup replaces the legacy package formats.** `installer/PurviewDeploymentGovernanceAssistant.iss`
  defines a per-user install in `%LOCALAPPDATA%\Programs`, Start Menu and optional desktop
  shortcuts, uninstall registration, upgrade preservation and no user-data deletion.
  `installer/build.ps1` publishes and compiles it with Inno Setup 6.3+, optionally signs, and writes
  a SHA-256. CI installs Inno Setup and builds/uploads the setup. **No setup was compiled here**
  because this is Linux; `INS-07` records that blocker.
- **SAF-06 disclaimer/production gate.** Draft disclaimer marked legal review required; versioned
  acknowledgement with user/time; Unknown environment blocks; Production requires confirmation and
  sandbox validation or documented exception; Settings records acknowledgement and audits it;
  `DeploymentGate` evaluates the acceptance evidence itself, and authentication provisioning applies the same gate before its first tenant write. Thirteen disclaimer tests plus five live-executor and four provisioning safety cases.
- **Installer definition tests (4)** cover identity, scope, shortcuts, uninstall, data separation and
  optional signing.
- **Trackers reconciled:** 160 requirements (108 Tested, 1 Tested-Local, 2 Tested-Contract,
  24 Simulated, 12 Implemented, 4 Implemented-Pending-Owner-Validation, 4 Guided-Manual,
  5 Not-in-scope-by-owner-decision); 676 tests / 672 pass / 4 Windows-only skipped; SEC-11, SEC-16,
  ARC-01, ARC-02 and INS-02 are excluded by owner decision; INS-07 waits on an owner install run.

- **AUT-09/AUT-10 secondary authentication modes** now have direct proof: managed identity builds a
  system- or user-assigned credential without certificate material, interactive sign-in builds the
  loopback browser credential, and both still reject invalid tenant/client ids while an unsupported
  mode fails closed. Tests: `AuthModeTests` (6). The sixth confirms `AUT-01`'s certificate default
  (enum value 0, `AuthConfiguration.Empty`, `AppSettings.Auth`) while provisioning creates the app in
  certificate mode. No token was acquired and no tenant was contacted, so `AUT-01` remains Simulated:
  the exact blocker is a live tenant, certificate and admin consent for a real Entra app registration.
  `AUT-11` (client-secret DPAPI at rest) remains Implemented because its proof is Windows-only.

- **AUT-04 Key Vault contract proof.** `KeyVaultCertificateStoreTests` (6) exercise the adapter
  without Azure: the vault URI must be absolute https, a download sends a bearer-authenticated GET
  to `/secrets/{name}?api-version=7.4` and returns the secret value, a missing secret returns null,
  a denied one fails, an upload PUTs the base64 value, and secret names are escaped. No vault,
  credential or permission was contacted, so `AUT-04` stays Simulated; the exact blocker is a real
  Key Vault with a certificate secret and a credential holding get/set secret permission. TE-155.

- **Workflows are manual only and the first CI defects are fixed.** `ci`, `codeql` and
  `cleanup-actions-runs` no longer run on push, pull request, tag or schedule; a release publishes
  only when the owner dispatches `ci` on a `v*` tag with `publish_release`. The invalid
  `aquasecurity/setup-trivy@v0.2.3` reference is replaced with commit
  `81e514348e19b6112ce2a7e3ecbafe19c1e1f567` (v0.3.1), test-result artifacts are opt-in with
  seven-day retention, and `AppServices.Create` now shares its single `SqliteStore` with Settings
  instead of opening a second handle on the same database.

- **Secret protection and process execution have testable seams.** `ISecretProtector` now owns
  encryption at rest: production uses `DpapiSecretProtector`, while the deterministic authenticated
  `InMemorySecretProtector` runs the store's encryption, note, settings and audit-import paths on
  Linux, including tamper rejection. Four former Windows-only store tests now execute here, and one
  supplemental `[WindowsFact]` still exercises real DPAPI. `PowerShellRunner` and
  `CompliancePowerShellCollector` pass arguments through `ArgumentList`, validate tenant values,
  cap and drain both output streams with `BoundedText`, enforce timeouts and kill the process tree
  on timeout or cancellation; neither bypasses execution policy. Evidence TE-156/TE-157.

- **Offline-first setup mode.** `OfflineScenarios` defines deterministic greenfield (empty),
  brownfield (partial and mature) and module-focused scenarios with a fixed collection time, a
  synthetic tenant name and the explicit label "Synthetic scenario data — no tenant, network,
  certificate or credential was used." `OfflineSetupService` assesses the fixture directly (no
  collector path), selects up to 12 recommendations, generates a plan and an ordered
  review/simulate/approve/apply/verify/rollback checklist, and flags destructive or irreversible
  steps as manual. Onboarding now opens with the scenario picker and renders the generated plan and
  checklist, and the shell starts there when nothing is assessed. Evidence TE-158; the WPF page
  itself is still unrendered on this host.

- **Obsolete update checker removed.** The custom `UpdateChecker`, its manifest signer, the
  `AppSettings.UpdateManifestUrl` field, the Settings check/download commands, the startup service
  and the ten checker tests are gone. Releases remain manual and versioned; Settings keeps only a
  static notice that updates are installed from the approved distribution channel. `SEC-16` records
  the removal and TE-29 was retired with the test it named.

- **Platform warnings are enforced, not suppressed.** The global `CA1416` `NoWarn` is gone and
  CA1416 is now a build error. `DpapiSecretProtector`, `WindowsCertificateService` and
  `WindowsHostInfo` declare `[SupportedOSPlatform("windows")]`, and `SqliteStore` defaults to a
  `SecretProtection` selector that uses DPAPI only behind `OperatingSystem.IsWindows()`; elsewhere
  it fails closed and never returns DPAPI ciphertext as if it were plaintext. Evidence TE-159.

- **Onboarding is first-run only.** `AppSettings.OnboardingCompleted` is persisted when the
  operator runs an offline scenario or finishes the walkthrough, and the shell opens the dashboard
  instead of onboarding once it is set. Older settings files lack the field, so they onboard once
  more. The scenario and walkthrough flows themselves are unchanged. Evidence TE-160.

- **Offline onboarding gained Windows smoke coverage.** `OnboardingOfflineScenarioShowsItsPlanAndChecklist`
  selects the brownfield synthetic scenario, runs the offline setup through the page command and
  requires the generated plan summary and the first checklist row to render; it also asserts the
  run set the first-run flag. It compiles here but has not executed on this host (TE-161), so the
  suite still reports WPF smoke tests defined and unrun.

- **First-run routing has a Windows smoke case.** `ShellOpensOnboardingOnFirstRunAndDashboardAfterwards`
  builds the shell with the persisted flag unset and set, asserting Onboarding versus Dashboard and
  that onboarding stays reachable from navigation either way. It compiles here but has not run on
  this host (TE-164), so 13 WPF smoke tests remain defined and unexecuted.

- **SRV-07 desktop publish and approval wiring.** `DesktopPublisher` maps the desktop's local
  `AssessmentResult` and `ChangePlan` to the service contract, refusing a record whose tenant is not
  the selected shared tenant (TE-172). `DesktopSharedSession` wraps that mapping and the client for
  an already-authenticated shared tenant; the Assessment and Deployment view models accept an
  injectable `ISharedSession` and expose publish-assessment, publish-plan, start/load-approval and
  approve/reject/request-changes commands. A local service test (TE-183) drives the session through
  the real in-process collaboration host for assessment publish, plan publish, approval start and
  approval with the returned stamp. SRV-07 stays Partial: the WPF controls were compiled but not
  executed here, no production session is constructed, and interactive Entra sign-in needs IDN-01.

- **CHG-05 import hardening.** `ConfigurationPackage.Import` now treats a package as untrusted:
  any `Delete` operation is forced destructive and irreversible unless the package explicitly
  labels it `Restorable`, so omitting flags cannot hide a delete from the risk-acceptance gate.
  `DeploymentScriptTests` grew to 13 (TE-171). CHG-05 was Partial at that point; owner decision D-07
  later accepted the gate-only design and moved it to Tested.

- **IDN-02 claim mapping added.** `UserRoleClaims` maps Entra app-role claim values to the seven
  desktop roles case-insensitively, accepts the legacy `Administrator` alias, builds `TenantAccess`
  for a signed-in identity, and fails closed on unknown or numeric values; `UserRoleClaimsTests` (5)
  cover it (TE-170). The requirement stays Partial: no interactive Entra identity exists to obtain
  those claims, so the mapper is not yet wired into a desktop session. That needs `IDN-01` (WAM
  broker and a live tenant).

- **IDN-02 advanced, not closed.** The desktop now uses the same seven role names as the
  collaboration service, keeps the legacy `Administrator` numeric value and text alias,
  and leaves the original operate/approve/manage gates unchanged; `UserRoleAlignmentTests` (4)
  cover it locally. Provisioning now also declares those seven app roles on the application
  registration (`ApplicationRoleManifest`, `ApplicationRegistrationPayload`) with stable GUIDs,
  enabled `User` membership and no write permission; `ApplicationRoleManifestTests` (4) check the
  exact wire JSON and that every declared value maps back through `UserRoleClaims` (TE-175). It
  stays Partial because assigning a user to a role, receiving the app-role claim at interactive
  sign-in and wiring the claim into the desktop session still need `IDN-01` and a live tenant.

- **Help catalogue has a Windows smoke case.** `HelpPageRendersLearnReferencesAndFiltersThem` renders
  the Help page, requires a clickable Hyperlink per reference with its URL as the command
  parameter, checks category/type/status and verified-date text, and asserts the search narrows
  both the list and the rendered links. It compiles here but has not run (TE-166), so 14 WPF smoke
  tests remain defined and unexecuted.

- **Help module picker has its own Windows smoke case.** `HelpModulePickerFiltersTheLearnReferences`
  renders the page, requires the catalogue rows and the module ComboBox, asserts selecting
  `DataLossPrevention` re-filters the list and links, and returns to All modules. It compiles here
  but has not run (TE-167), so 15 WPF smoke tests remain defined and unexecuted.

- **Module rows open Help preselected.** `NavigationService` lets a dashboard module row ask the
  shell to show Help with that module already chosen in the Learn picker; `HelpViewModel.ShowModule`
  falls back to All modules when the module has no references. `ModuleListOpensHelpWithThatModuleSelected`
  covers the wiring on Windows (TE-168, defined and unrun), so 16 WPF smoke tests remain.

- **Learn URL re-checks are repeatable.** `scripts/Test-LearnReferences.sh` extracts every URL from
  `learn-references.json`, follows redirects with curl, reports failures, moved paths and expected
  locale redirects, and exits non-zero on a failure. It is a maintainer tool only: the product and
  the offline suite still make no network call, and CI does not depend on it. Run on 2026-12-03:
  27/27 HTTP 200; a probe with a 404 and a moved path exited 1.

- **Maintained Microsoft Learn catalogue in Help.** 27 hand-checked Purview, Microsoft Graph and
  licensing references live in `learn-references.json`, embedded in the application and parsed
  strictly by `LearnReferenceCatalog`. Each entry carries its module, page type, verification
  status, category and last-verified date; every assessable module has at least one link, and
  the Help page renders them as clickable links with a module picker and the Topics search.
  `Validate()` and `LearnReferenceCatalogTests` (12) enforce host, known values, module coverage,
  duplicates and date rules offline; all 27 URLs answered HTTP 200 when checked with `curl -L` on
  2026-12-03. Requirement HLP-03 and evidence TE-162.

- **First-run flag hardened.** `OnboardingFlagRecorder` now reports a failed load or save in
  words instead of swallowing it, leaves the flag unrecorded so the next attempt retries, and is
  awaited when the walkthrough finishes (next/finish are async commands) rather than running
  unobserved. Concurrent attempts share one in-flight write, so finishing and an offline scenario
  cannot both save. Startup reads settings with `await` in an async `OnStartup` instead of blocking
  the dispatcher, and awaits `shell.InitializeAsync()` so a refresh failure reaches the fatal-error
  handler instead of vanishing into a discarded task. Evidence TE-163 (3 tests); the WPF startup
  path was not rendered here.

- **Tracker status audit.** Five rows already had direct evidence and were promoted to Tested:
  `GOV-02` and `REP-07` from Implemented (TE-48, TE-46), and `SRV-02`, `GOV-01` and `MON-05` from
  Simulated (TE-32/41/49, TE-50/108, TE-102/109/110). Rows that still need a live tenant, sovereign
  cloud, compiled setup or real collector remain Simulated or Implemented; WPF rendering and DPAPI
  verification remain external gaps.
- Verified: zero-warning Release build; 467 desktop passed, 7 skipped; 50 service passed.

- **GOV-01 and MON-05 returned to Simulated.** Their onboarding wizard and Audit Insights pages
  have state-machine and workspace tests, but the WPF pages were never rendered on Windows, so the
  user-facing behaviour is not verified. `GOV-02`, `REP-07` and `SRV-02` remain Tested.

- **SEC-03 CIS Controls mapping** now has direct proof: every safeguard named in `docs/03` §6
  (3.13, 4.1, 5.4, 6.3, 6.5, 8.2) exists as a `CIS v8 X.Y` catalog reference, every catalog CIS
  reference is well formed, and the references reach the findings that reporting maps. Tests:
  `CisMappingTests` (3), TE-135. The stale "155 automated tests" line in `docs/10` was corrected.

- **SEC-09 threat model** now has direct proof: `docs/03` §5 records 13 threats across all six STRIDE
  categories (the missing Repudiation threat was added), each with vector, impact, mitigation and
  residual risk, plus six trust boundaries with controls. Mitigations that name code resolve to real
  types, and gaps referenced in the model exist in §7. Tests: `ThreatModelTests` (4), TE-134.

- **Regression guard against the 9c689b6 flip.** `TrackerIntegrityTests.PassingEvidenceCannotHideBehindAnImplementedStatus`
  fails when a requirement has a passing evidence row but is labelled Implemented, unless its
  verification is build-, document-, CI- or definition-level, and fails outright on an Implemented
  row whose verification says unit- or integration-tested. A simulated flip of PLT-04 to
  Implemented was rejected by the test before it was restored.

- **ARC-04 MVVM structure** now has direct proof: every view model derives from `PageViewModel` or
  `ObservableObject`, commands are built only from `RelayCommand`/`AsyncRelayCommand`, all 11
  code-behind files contain only `InitializeComponent()`, and every view maps to a registered view
  model. Tests: `MvvmTests` (4), TE-133. The WPF windows were not rendered on Linux.

- **ARC-06 REST integrations** now cover everything outside Graph discovery: Key Vault, RestSharp,
  Refit and GraphQL remain absent; the Graph REST collector, connection verifier, Key Vault store
  and all three AI provider types accept an `HttpClient`; and the Key Vault adapter rejects
  non-HTTPS or relative vault URIs before a credential is used. `RestClientTests` (3) allow only
  `Microsoft.Graph`, which D-11 adopts for discovery. TE-132. No tenant or vault was contacted.

- **ARC-05 migration started under D-11.** `GraphSdkTenantCollector` reads the same discovery facts
  through `GraphServiceClient` and typed models. `GraphCollectorFactory` keeps REST as the default
  and selects the SDK with `PURVIEW_GRAPH_TRANSPORT=sdk`. TE-177 proves parity against the loopback
  mock; ARC-05 stays Partial until the live tenant run verifies the SDK path.

- **Dependency scanning verified (SEC-07).** The CI gate command was executed here and reported no
  vulnerable packages across nine projects; `DependencyScanTests` (4) checks exact pinning, the
  failing gate, no audit suppression and that the review lists the nine runtime packages it
  claims. A stale "two runtime dependencies" sentence was corrected. TE-144.

- **ARC-10 repository/factory/strategy patterns** now have direct proof: a single `SqliteStore`
  adapter implements all ten persistence ports, `AiProviderFactory` returns an `IAiProvider`
  strategy for every provider kind, all 16 modules are assessed through `IModule`, and the ports
  stay in Application while adapters live in Infrastructure with no reverse reference. Tests:
  `PatternTests` (3); the kind-to-strategy mapping lives in `AiProviderCatalogTests`. TE-131. No
  tenant or Windows host is required.

- **PLT-04 design guidance** now has direct proof: every `ModuleCatalog` control evaluates on the demo
  snapshot and carries at least one framework reference from the reviewed set, all seven required
  frameworks are mapped, `docs/03` §9 records the guidance provenance, and no code retrieves guidance
  at run time. Tests: `DesignGuidanceTests` (4), TE-130. No tenant is required.

- **Status claims reconciled.** At that point the tracker had 94 requirements in the Tested state and 22 in Implemented; AIA-03, AIA-04, AIA-05,
  REP-05, DEP-01 and SAF-04 are Tested and the notes describing them as Tested are accurate. One stale
  CHANGELOG sentence that said `REP-07` and `GOV-02` "moved to Implemented" was corrected, and
  `TrackerIntegrityTests` now fails when a current-status claim in any document disagrees with the tracker.

- **Attempt-scoped production confirmation.** `ProductionConfirmation.BeginAttempt` spends the operator's
  confirmation and hands the safety gate a fresh one-shot token. The deployment executor spends it on
  entry, so a run refused before the gate (disabled executor, wrong auth, discovery) still spends it; the
  provisioning service spends it before validation for live runs, while dry runs leave it untouched. A
  retry therefore always needs a new tick. Tests: `ProductionConfirmationTests`, plus the deployment and
  provisioning refusal cases (TE-129).

- **SEC-05 secure coding** now has direct proof: the compliance collector script exposes only `Get-*`
  discovery plus certificate connection and local JSON output, contains no tenant-mutating command, and
  queries every discovery area. SQL is parameterised (hostile values round-trip and no `CommandText` is
  interpolated), report writers escape output and the setup stays per-user. The live cmdlets were still
  not run against a tenant.

- **HLP-01/HLP-02 help center** now has direct proof: the articles and their search moved into
  `HelpCatalog`, with 12 beginner topics covering every named subject plus scoring and the privacy guard,
  merged with the glossary, learning path and labs. Tests cover filtering by title, category and body,
  case-insensitivity, blank queries and no-match results. The UI builds with zero warnings; the Help
  Center page was not rendered on Windows.

- **PLT-06 canonical tracker suite** now has direct proof: `TrackerIntegrityTests` (9) asserts the
  required 00-08 documents exist, every internal tracker link resolves, the removed legacy trackers are
  absent and unlinked, and every stated status count agrees with the requirements file. A broken
  dashboard link to the third-party review was fixed at the same time.

- **AUT-07 warning-window load/save seam.** The saved `CertificateExpiryWarningDays` now travels through
  `CertificateExpiryWarningWindow`, which the Settings view model calls on refresh (load) and on Save
  (write back). Four tests cover loading 45, saving 90 through the settings store, clamping negatives and
  the default of 30; the UI project still builds with zero warnings. The WPF view model itself was not
  executed on Linux, so the final binding path remains a Windows check.

- **AIA-01 AI task coverage** now has direct proof: the assistant system prompt instructs every required
  task family (recommendations, security/governance/compliance analysis, troubleshooting, deployment
  planning, executive summaries, reports, risk analysis and remediation guidance), and the prepared prompt
  carries the seven scores plus failing/warning findings only, capped at 25, with PII tokenized before
  egress. A test asserts the provider receives the sanitized prompt unchanged. `AIA-01` is Tested; no live
  provider call was made.

- **OFF-02 offline/local-only modes** now have direct proof: `OfflineMode` and `CloudAiEnabled` filter cloud providers out before the provider factory is asked to construct them. Tests cover each mode, both together, and the fail-closed case without a local provider.

- **Tracker regression repaired.** Restored `DEP-01`, `AIA-03`, `AIA-04`, `AIA-05`, `SAF-04` and `REP-05` to Tested after commit `9c689b6` reverted their verified status while updating unrelated tracker counts.

- **DEP-04 one-click recommended deployment** now has direct proof: One-Click Recommended preselects every high and critical recommendation, builds the plan automatically, and is the only mode with automatic plan building. `DEP-04` is Tested.

- **SEC-15 encryption in transit** now has direct proof: Microsoft cloud, Graph, compliance and Key Vault endpoints use HTTPS, and the AI factory rejects plaintext cloud and non-loopback endpoints while allowing loopback HTTP for local models.

- **AIA-05 custom AI providers** now have direct proof: a Custom provider uses its configured endpoint/model, resolves its own key reference and parses the completion. `AIA-05` is Tested; the request used a stub handler.

- **AIA-04 local AI providers** now have direct proof: Ollama is a local preset, and Ollama, LM Studio and Open WebUI map to the local OpenAI-compatible adapter and probe `/models` without an API key. `AIA-04` is Tested; the probe used a stub handler.

- **AIA-03 hosted AI providers** are now covered by catalog and factory tests: required presets exist and the native/OpenAI-compatible kinds map to the correct adapters. `AIA-03` is Tested; no live provider call was made.

- **REP-05 framework readiness** now has direct proof that all seven required frameworks are present in the control catalog and produced by the mapper, and that coverage counts assessed controls and lists gaps. `REP-05` is Tested.

- **DEP-01 six deployment modes** are now covered directly: all six required modes are defined and described, with their plan and selection behaviour proved by the deployment-mode policy tests. `DEP-01` is Tested.

- **SAF-04 what-if analysis** now has three dedicated tests: simulation reports pre/post checks and makes no tenant change, an empty payload fails before approval, and the gate blocks execution until the what-if report is acknowledged. `SAF-04` is Tested.

- **AUT-07 certificate expiration monitoring** now uses the configured `CertificateExpiryWarningDays` window (default 30) instead of a hardcoded threshold, states the active threshold in the warning, and is covered by three policy tests. `AUT-07` is Tested.

- **PRV-09 administrator prompt review** now enforces `RequirePromptReview`: the service refuses the combined ask-and-send path by default, and the UI prepares the sanitized prompt for review until the operator clicks Send. Disabling the setting allows the combined path. `PRV-09` is Tested with two focused tests.

- **PRV-11 cloud AI disable** is now covered by two service tests: cloud-disabled preparation keeps only local providers and dispatch never touches the cloud provider; a cloud-only configuration fails before any request. `PRV-11` is Tested.

- **SAF-06 tenant-write audit** confirmed the phased live executor and authentication provisioning both evaluate the disclaimer and production gate before a tenant write. The unused direct gateway delete route was removed; rollback remains a reviewed script generated by the gated service, with a regression test guarding against a new ungated delete path.

- **PRV-12 offline AI support** is now covered by two service tests: offline preparation keeps only local providers and dispatch never calls the cloud provider; a cloud-only configuration fails closed. `PRV-12` is Tested.

- **MON-05 Audit Insights WPF slice** now has import/preview/column mapping, streamed CSV and JSON reading, combined filters, finding and top-row drill-down, encrypted SQLite import history, Markdown/CSV exports and a new navigation page. The page compiled but was not rendered on Windows.

- **GOV-01** now has a nine-question onboarding wizard page with a sandbox/recovery gate and six state-machine tests; the WPF page was not rendered on Windows.

- **Microsoft SDL practices now guarded (SEC-01).** All eight SDL phases map to existing repository
  evidence; `SECURITY.md` keeps the disclosure targets and a four-severity bug bar; the CI gates it
  cites are configured. `SecurityAssuranceDocsTests` (12, shared with the OWASP/ASVS and SSDF guards), TE-141. Process evidence only: no signed release.

- **Help Center extraction reviewed (HLP-02).** The 12 articles, glossary, learning path and labs
  moved byte-for-byte and the filter semantics are unchanged. The view model's duplicate static
  topic list and its unused apply-filter command were removed; a guard fails if the UI assembly
  defines `HelpTopic` again or copies article text. TE-140. The page itself is still unrendered
  here.

- **OWASP Top 10 / ASVS review now guarded (SEC-02).** All ten risks are mapped once, every ASVS
  entry has an explicit status, and the Gemini query-string key is recorded as partial (S-03)
  instead of satisfied. `SecurityAssuranceDocsTests` (12), TE-139. The guard checks the document, not the controls; SEC-02 is back to Implemented. Self-assessment only; no DAST.

- **Settings load/save seams proved without WPF.** `ApprovalQuorumEditor` and
  `AiProviderListEditor` now own the quorum and provider-list mapping; the view model only copies
  values. `SettingsEditorTests` (8) cover load, validated save, persistence round-trip, invalid
  quorum rejection, enable flags and normalised order. TE-137/TE-138.

- **SEC-04 SSDF mapping completed.** `docs/10` §2 now maps the whole SSDF v1.1 practice set,
  including PO.4 (security check criteria), and states that PW.3 was folded into PO.1.3 and PW.4.4
  rather than pretending it is active. Cited workflow files use full paths. Tests:
  `SecurityAssuranceDocsTests` (12), TE-136. The guard checks mappings and citations, not the practices; SEC-04 is back to Implemented. Self-attestation only.

- **Document-only evidence was demoted (SEC-01, SEC-03, SEC-09, PLT-04).** These rows were Tested
  on guards that only prove documents, citations or catalogue metadata agree with each other: the SDL
  record, the CIS reference mapping, the threat-model table and the guidance provenance table. Each is
  back to Implemented with the guard and the missing proof named; each later demotion moved one
  more row out of Tested, and CHG-05 is the most recent (see the reconciled counts above). `TrackerIntegrityTests.PassingEvidenceCannotHideBehindAnImplementedStatus`
  keeps passing evidence from hiding behind the new status.

- **Clean-architecture layering is now enforced (ARC-09).** `ArchitectureTests` (3) pin the exact
  project-reference graph, reject outward `using` directives in Domain and Application, and require
  `SqliteStore` to remain the single local adapter behind all nine persistence ports. SOLID and DRY
  inside methods stay a review concern. TE-148.

- **The irreversible-change gate is tested, but its catalog classification was reverted (CHG-05).**
  The gate still labels every operation reversible, restorable or irreversible, names irreversible
  ones and blocks a plan until risk acceptance; `IrreversibilityGateTests` (7) cover that.
  Classifying `IPT-03`, `REC-02`, `REC-04` and `DLM-01` as irreversible was wrong: their
  remediation is protective configuration (enable encryption, add a review stage, create a hold or a
  retention policy), and `DLM-01` was even emitted as a `Delete`. `REC-04` stays a normal control.
  The catalog now produces only reversible/restorable, non-destructive operations (TE-147); a real
  destructive operation needs a live tenant, so CHG-05 was Partial again until decision D-07 closed it as gate-only.

- **Accessibility reviewed and guarded (UX-07).** All 61 text boxes and combo boxes now carry
  accessible names, template buttons are labelled by their own text, and the danger red meets WCAG
  AA on every surface. `XamlAccessibilityTests` (5) checks well-formedness, names, labels, tab order
  and contrast on every view; TE-145. A live screen-reader run remains a Windows task.

- **SQL Server support corrected (ARC-08).** The collaboration service already selects
  `SqlServer` through `Collaboration:Provider`; the provider test now builds the SQL Server EF model
  without connecting and checks the options extension and shared entities. The row moved from
  Unsupported to Simulated (no live instance); TE-146.

- **Windows WPF smoke suite now covers every page.** `tests/PurviewCopilot.UI.SmokeTests` lays out
  the onboarding (`GOV-01`) and audit-insights (`MON-05`) pages off-screen with their real view
  models, requires text and buttons in the visual tree, then exercises the walkthrough and filter
  commands. It now does the same for Dashboard, Assessment, Deployment, Monitoring, Reports, AI
  Assistant, Settings, Help and About: each view is measured at 1280x900 with the service graph the
  shell builds, its own heading, labels and action buttons must appear in the visual tree, and then
  one command runs on it (refresh, sample assessment, plan build, signal refresh, guarded export,
  prompt preparation, settings save, and Help filter plus list-selection behaviour; About has no
  commands, so its identity and support content is required instead). It is deliberately outside the solution because
  `Microsoft.WindowsDesktop.App` is Windows-only. The `ci` workflow defines a Windows step that
  uploads `ui-smoke-results.trx`; it has not been dispatched. The dedicated manual-only `ui-smoke`
  workflow now restores and builds only the smoke project (its UI project reference brings the
  other layers) before its `--no-build` test step, and it ran on `windows-latest` in run 6 on
  2026-12-04: all 16 facts passed, so `GOV-01` is Tested. The trimmed workflow definition itself has
  not been dispatched.
  MON-05 is now Tested on its offline-analysis criterion, with the unrendered page recorded as the
  external UI gap (see the first incomplete task). The other pages have no own status row, so this is
  rendering evidence only.

- **SAF-06 promoted to Tested.** Its acceptance criterion is the local disclaimer/version/environment policy and the production-use gate, not the WPF screen. Three new `DisclaimerPolicyTests` cover version/time stamping, case-insensitive same-user matching and that a documented production exception never substitutes for the explicit production confirmation; the existing suite already proves every live executor and provisioning path gates first. The unrendered acknowledgement screen remains an external UI gap, recorded rather than counted.

## First incomplete task

**Windows CI is green through the installer; the manual passes are what remain.** `ci` run 151
(`48132808742`, `main` @ `67b5ccb`) installed, start-up checked and uninstalled the compiled setup,
so `INS-07`'s CI half and G10's automated half are proved (TE-190). `ui-smoke` run 9 re-confirmed
all 16 WPF facts on `main` @ `1f93ad0`. `SEC-17` and G12 still fail by design: no tag or release was
created.

**Remaining manual passes.** Install the captured setup (55,418,616 bytes, SHA-256
`a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`, artifact `16200512287`) on a
clean Windows VM and complete the upgrade/data-retention pass in
`docs/project/runbooks/release-and-installer-validation.md`. Separately run the REST-first
SDK-versus-REST sweep with `pgc snapshot` from
`docs/project/runbooks/windows-live-tenant-execution.md` §4; `ARC-05` stays Partial until that live
fact diff exists. Do not claim either from Linux.

**Local evidence versus external gates.** No open row can close locally, but two Simulated rows
still have useful local proof increments: `OFF-03` proves Commercial/GCC/GCC High/DoD endpoint and
consent-link selection with `CloudProfileTests` and `AdminConsentLinkTests` (TE-04); `AUT-08` proves
the dry-run, separation-of-duties, lifetime and validation-step orchestration with the fake gateway
(TE-22) and the `/organization` success/403 response handling with a fake HTTP handler (TE-182).
Neither reaches its live acceptance criterion: `OFF-03` now explicitly requires a live tenant in
each supported government cloud, with a token, Graph read and compliance connection where defined;
that needs sovereign tenants, certificates and consent. `AUT-08` needs a real token and a real
`/organization` response; the fake handler proves only the response contract. Apart from `SRV-07`,
the Partial rows are externally gated: `IDN-02`/`IDN-03` need interactive Entra identity,
`DEP-03` needs a live tenant and Windows host, `ARC-05` needs live SDK discovery, and `DSC-11` needs
a Microsoft API that does not exist. `SRV-07` now has the local shared wiring: the Assessment and
Deployment view models accept an injected `ISharedSession` and can publish and approve through the
client, with TE-183 driving that session against the real test host. It still cannot close here: no
production session is constructed, the WPF controls were not executed, and end-to-end sign-in and
tenant selection depend on `IDN-01`.

## Latest UI hardening (4 December 2026)

- **ABT-01 now has executed proof.** `AboutViewModelTests` instantiates the real `AboutViewModel`
  and asserts the product name, Raj Raja, Belle-Raja Corp, the contact address, version, platform
  line, support disclaimer, legal draft notice and build line. The WPF UI assembly cannot load on
  this host, so the three WPF-free sources it needs (`AboutViewModel`, `PageViewModel`,
  `ObservableObject`) are compiled into the desktop test assembly as links to the product files;
  adding a WPF type to any of them fails that build instead of going untested. ABT-01 moves to
  Tested (TE-173); rendering the About page is still the external Windows gap. Desktop tests are
  now 625 total / 621 pass / 4 Windows-only skipped, and the smoke count stays 16.

- **Assessment module rows open Help.** Every finding row now renders the same Learn button as
  the dashboard module rows: it asks `NavigationService` for Help with that finding's module
  preselected. `AssessmentPageRendersAndRunsTheSampleTenant` asserts the rendered finding-row
  Learn button, the page switch, the preselected picker and the module-filtered links; it passed on
  the Windows runner in ui-smoke run 6 on 2026-12-04. `NavigationService` lost its unused page-navigation half
  (`PageRequested`, `Open`): nothing called it, and the shell now only carries the module-to-Help
  event. `ShowModuleHelpAsync` reports a failed page refresh on the shell status instead of
  letting the discarded task throw, and `HelpViewModel.ShowModule` no longer returns an unused
  flag. Desktop tests stay 551/547/4 and the smoke count stays 16.

- **Deployment mode switches and refreshes keep their state.** A plan build is stamped with the
  mode it started for; a mode switch invalidates it, and only the last build in flight clears
  `Busy`, so a slower older plan cannot land for the wrong mode. `RefreshAsync` now loads
  settings and profiles before clearing candidates and resets `_refreshing` in a `finally`, so a
  failed load leaves the previous list and never disables automatic plan building for the session.
  Both are compile-verified only: the desktop test project does not reference the WPF UI project,
  and the Windows smoke suite is unrun, so neither guard has an executed test yet.

- **Unhandled-exception dialog is honest.** It no longer claims details were written to the audit
  log; nothing is logged there, so the message now shows only the exception.

## Honest gaps

- Windows EXE setup compile/install is unverified; no artifact exists in `dist/` yet.
- No production Authenticode certificate; unsigned setup may show Unknown Publisher/SmartScreen.
- Disclaimer is a draft pending legal review; UI acknowledgement screen was not rendered on Windows.
- Live tenant, Entra SSO, SQL Server and live restore remain external gates.
- **Implemented rows audited for borrowed evidence.** `AUT-11` had executed lab-only proof already
  (`ClientSecret_IsAllowedOnlyInLab`, `LiveExecutor_RejectsClientSecretAuthentication`) and moved to
  Tested (TE-152); the other 15 now name their own missing proof in the requirement row, so none reads as a
  passing test for a different claim. The ledger stays limited to Partial, Unsupported and Blocked
  because its guard rejects closed rows there.

- `SEC-08` now scans what ships: the release job publishes the win-x64 payload unbundled, adds the
  compiled setup, and fails on fixable HIGH/CRITICAL Trivy findings. The scan was executed here on
  the 259-file payload (0 findings, exit 0); the CI step itself awaits Actions being enabled.

## Commands

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet build PurviewGovernanceCopilot.sln -c Release
dotnet test tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj -c Release
dotnet test tests/PurviewCopilot.Service.Tests/PurviewCopilot.Service.Tests.csproj -c Release
```

## 7 December 2026 — appearance, wizard and installer smoke

- **Theme audit.** Only one view-level hard-coded colour remained (the About logo plate); it now uses
  the `LogoPlateBrush` theme brush. The real gap was system chrome: 26 tooltips and the one hyperlink
  kept fixed system colours, so the theme's light ink landed on a light tooltip in dark mode. Both
  now have implicit styles in `Theme.xaml`, and `XamlAccessibilityTests` guards them (TE-189).
  `ThemeManager` no longer repeats 32 hex values: it reads the dark and `Light*` colours from the one
  palette table in `Theme.xaml`.
- **Plug-and-play wizard.** The method/lifetime rules, the administrator + permission-review gate and
  the request it builds are now WPF-free (`ProvisioningWizard`), with 7 facts in
  `ProvisioningWizardTests` (TE-188). Step 2 now prompts an interactive Entra browser sign-in
  (`EntraInteractiveSignIn`, Azure.Identity `InteractiveBrowserCredential` + a Graph tenant read);
  a build or host that cannot open the prompt fails with a clear message and leaves provisioning
  locked. It has not been exercised against a live tenant.
- **Installer proof in CI.** The `ci` job gained an installer smoke step: silent install into a temp
  directory, installed executable must stay running through start-up, then silent uninstall with the
  files gone (TE-190, not yet run). The manual upgrade/data-retention plan is
  `docs/project/runbooks/release-and-installer-validation.md`.
- **Release plan.** `docs/project/runbooks/release-and-installer-validation.md` also documents the
  tag, attestation and verification sequence for publishing with the captured SBOM and provenance.
  No tag was created and the release job was not run.
- **Store race audit.** Only the settings store can change active state; its desktop writes are
  single-writer and gated by `Busy`, while backups are tenant-scoped and the audit log is
  append-only, so no further guard was added.
- **Tests:** 675 total / 671 pass / 4 Windows-only skipped on Linux; the offline setup path now has the same blocked-save and queued-activation proofs as the live assessment. Windows smoke and the new
  installer step still need an approved CI run.

## 9 December 2026 — the vocabulary migration is committed, and the Fabric assessment is written

- **Committed and pushed to `main` as `6454dc8`.** The reclassification, the vocabulary test, the
  ledger rewrite and the tracker counts are on `main`.
- **Fresh-eyes review found and fixed contradictions.** `ARC-05`, `AIA-02` and `DSC-16` still said
  "remains Partial" or "keep Unsupported" in their own evidence; `SRV-07` had two `Missing proof:`
  sentences; `09-suggested-next-steps.md`, `11-collaboration-service.md`, the live-tenant runbook,
  `05-risks-decisions.csv` and the README status line still used the old vocabulary. `Tested-Local`
  is now an open status, so `IDN-02` appears in the ledger and the open list is 11 rows.
- **Fabric/OneLake transition assessment written.**
  [`docs/project/fabric-onelake-transition-assessment.md`](docs/project/fabric-onelake-transition-assessment.md)
  checks 20 Microsoft sources on 9 December 2026 and maps all sixteen modules. It records six modules
  with no verified Fabric equivalent, the label inheritance direction, DLP Restrict Access as preview,
  no verified automated migration from classic Data Map, the licensing paths and four owner decisions.
  Nothing was automated and no parity is claimed.
- **Lifecycle alignment written.**
  [`docs/project/microsoft-lifecycle-alignment.md`](docs/project/microsoft-lifecycle-alignment.md)
  covers six dated changes to October 2027, each with its status and source. It corrected the
  file-policy deadline: 6 January 2027 is SharePoint and OneDrive only; non-Microsoft workloads have
  until 30 April 2027, and the replacement preview is paused until 15 March 2027.
- **Tests:** 617 pass, 4 Windows-only skipped, 621 total; Release build 0 warnings, 0 errors.

## 8 December 2026 — the status vocabulary migration, and the Master prompt queue moves on

- **New vocabulary in the trackers.** `TrackerIntegrityTests` now accepts and checks
  `Tested-Local`, `Tested-Contract`, `Guided-Manual`, `Implemented-Pending-Owner-Validation` and
  `Not-in-scope-by-owner-decision` beside `Tested`, `Implemented` and `Simulated`. It also requires a
  `Missing proof:` or `Blocker:` sentence on every contract, guided and pending row, and treats the
  contract, guided and pending rows as open in the completion ledger.
- **The 16 rows reclassified.** Five owner exclusions moved to `Not-in-scope-by-owner-decision`
  (SEC-11, SEC-16, ARC-01, ARC-02, INS-02); two contract-tested (ARC-05, SRV-07); one locally tested
  (IDN-02); four built and waiting for the owner (DEP-03, IDN-01, IDN-03, INS-07); four guided manual
  (DSC-11, DSC-15, DSC-16, AIA-02). Each open row now names the exact run that closes it.
- **The guided manual rows have real steps.** The admin guide gained "Manual coverage for workloads
  without a supported API": portal steps, roles, expected state and the evidence to file for the
  Compliance Manager score and Defender for Cloud Apps connectors, the Data Map on existing accounts,
  the four missing workloads and Security Copilot.
- **Counts:** 108 Tested, 1 Tested-Local, 2 Tested-Contract, 24 Simulated, 12 Implemented,
  4 Implemented-Pending-Owner-Validation, 4 Guided-Manual, 5 Not-in-scope-by-owner-decision.
  676 total / 672 pass / 4 skipped; no test was added or removed.

## 8 December 2026 — the approval mail shows the plan's stage, and an unsubmitted plan is a warning

- **The Approvers page warns before it mails.** It now reads the plan's `ApprovalRequest` (through the
  store) and shows "Approval request: not submitted" (or the current stage, or the final state) above
  the send button. When the request is missing or a draft, a banner says every Approve or Deny click
  will be refused and points to the Deployment page; the result of **Send approval request** repeats
  the warning.
- **The mail names the plan's stage.** `ApprovalMailBuilder.BuildRequest` takes the plan's
  `ApprovalRequest` and adds one line to the text and HTML body: the current stage while it is
  pending, or that a decision cannot be recorded because the request is missing or not submitted.
- **Tests:** the mail fact now requires "Current plan stage: Security" in both bodies and the
  no-request sentence; 676 total / 672 pass / 4 skipped. The page banner itself is unrendered here.

## 8 December 2026 — the warning reaches the Deployment page, and the stage map has one home

- **The uncovered-stage warning is on the Deployment page.** `DeploymentViewModel` now takes an
  optional `IApproverStore`, reads the accepted or verified approvers for the active tenant and shows
  the same coverage line and warning above the approval buttons. The gap is visible where the plan is
  applied, before the request is mailed. The app passes the SQLite store; a page without a store (a
  test) says coverage is not available instead of warning wrongly.
- **One stage map, no row wrapper.** The role-to-stage map moved to `Domain.ApprovalRoleStage`, so
  `ApproverInvitation.Stage` is a plain property and the extra `ApproverSlot` record and its duplicate
  collection are gone. `ApprovalRolePolicy` is deleted: `ApprovalRoleStage` owns `For`, `RolesFor`,
  `Label` and `Describe`, and `StageCoverage.Of(roles)` builds the coverage. One name, one map, one
  list.
- **Tests:** `DeploymentWarnsAboutAStageThatNoAcceptedApproverCovers` covers invited-only, CAB-only and
  complete coverage; 676 total / 672 pass / 4 skipped. The Deployment page banner itself has not been
  rendered on this host.

## 8 December 2026 — the role-to-stage change reviewed: one refusal path, one stage name

- **One refusal path.** `ApproverWorkflow.RecordDecisionAsync` used to store the decision and then
  apply it, so a plan with no submitted request, an expired request, a changed plan or a
  self-approval left a stored decision that never counted — and because a decision is stored once per
  approver per plan, that approver was then locked out of the resubmitted request. The workflow now
  dry-runs `ApprovalWorkflow.Decide` before it writes anything. Every case the workflow refuses is
  refused before the decision is stored, audited as `ApprovalDecisionRefused`, and the link keeps
  working. `ApplyToApprovalAsync` is gone; the save and its audit sit in the same method.
- **Stage names agree.** The refusal message and the approval mail printed the enum name `Cab`; both
  now use `StageCoverage.Label`, so the page, the mail and the docs say `CAB`, `Security` and
  `Compliance`. The mail line also says the decision counts only while the plan is on that stage.
- **Mapping re-checked.** All six recommended approver roles are mapped (risk officer → security,
  compliance officer → compliance, change manager, CAB member, governance officer and business
  owner → CAB), so no inviteable role is left without a stage.
- **Tests:** `ADecisionTheApprovalWorkflowCannotUseIsRefusedAndNotStored` replaces the old test that
  expected a kept decision, and the mail test now requires the CAB stage line; 12 approver facts;
  675 total / 671 pass / 4 skipped.

## 8 December 2026 — the Approvers page shows which stage each approver covers and warns about a gap

- **Stage coverage is visible on the page.** Each row of **Invited approvers** now shows the stage the
  approver's role decides (Security, Compliance or CAB). Under **Approval stages covered** the page
  lists the stages the accepted or verified approvers cover, with the roles behind each.
- **An uncovered stage is a warning, not a surprise.** `ApprovalRolePolicy.Coverage` returns the
  covered and missing stages. When nobody covers security, compliance or CAB the page shows a warning
  that names the stage and the roles to invite, and **Send approval request** adds the same warning to
  its result. `StageCoverageShowsEachAcceptedApproversStageAndWarnsAboutTheGaps` covers no approvers,
  a CAB-only set and a complete set.
- **Tests:** 12 approver facts (1 new); 675 total / 671 pass / 4 skipped. The warning banner itself is
  a WPF layout change that has not been rendered on this host.

## 8 December 2026 — approvals follow their stage, the upgrade step is tightened, and Approvers is smoke-tested

- **A mailed decision counts only for its role's stage.** `ApprovalRolePolicy` maps the recommended
  approver roles to the three stages: risk officer → security, compliance officer → compliance,
  change manager, CAB member, governance officer and business owner → CAB. A decision from a role
  whose stage is not the plan's current stage is refused before it is recorded, audited as
  `ApprovalStageRefused`, and says which roles the current stage needs — so a business owner can no
  longer satisfy the security gate, and their link still works when the plan reaches CAB. The
  approval mail now names the stage the recipient's role decides.
- **The CI upgrade step was re-read and tightened.** It now reads the installed version from the
  Inno uninstall key (`DisplayVersion`) instead of guessing from the uninstaller's file version,
  waits for the database and key to appear rather than sleeping a fixed time, reuses the 1.0.0
  setup the previous step already built (one rebuild instead of two), and waits for the executable
  to be writable after the app stops before upgrading over it. The data-survival proof is unchanged:
  both files must keep their SHA-256 and the upgraded app must open them. Still **unrun** until the
  next Windows dispatch.
- **The Approvers page is in the WPF smoke suite.** The test lays the real view out with the real
  view model, requires the page's own headings and buttons, loads tenant users from a directory fake,
  mails an invitation to a recording mailbox, accepts it with the token taken from that mail,
  verifies the approver, checks that sending is unavailable with no plan, and reads an empty inbox.
  Windows-only: it compiles here and is unrun.
- **Tests:** 11 approver facts (1 new) and the 17th smoke test; 675 total / 671 pass / 4 skipped;
  solution and smoke projects build clean.

## 8 December 2026 — the interactive bootstrap asks for what it needs, and a theme can never crash start-up

- **The interactive bootstrap was asking for the wrong token.** `EntraTokenProvider` requested
  `<graph>/.default` for every mode, but the Microsoft Graph PowerShell public client holds no
  pre-granted application permissions, so every write in provisioning would have come back 403 with a
  raw error. The interactive path now requests the delegated permissions the write needs
  (`Application.ReadWrite.All`, `AppRoleAssignment.ReadWrite.All`, `Directory.Read.All`,
  `Organization.Read.All`) against the tenant's own Graph host, and the sign-in keeps that token so
  provisioning does not prompt a second time (reused only for the same tenant and resource).
- **Consent refusals are explained, not echoed.** A 403 from Graph during an interactive run, and a
  sign-in refused for `AADSTS65001` or insufficient privileges, now return the permission list and
  two ways forward (sign in again and accept, or use a saved certificate whose app holds the write
  roles). A failed step is named `Grant administrator consent`.
- **A frozen theme brush can no longer crash start-up.** `ThemeManager.Apply` returns
  `ThemeApplyResult` instead of throwing, reports which brushes are frozen, and the settings page
  shows that on its status line; start-up ignores the result. Not viewed: no Windows host here, so
  neither the theme swap nor the ComboBox keyboard focus ring was seen on screen.
- **Reviewed the four earlier changes.** The ComboBox template gained the keyboard focus cue the
  stock frame used to draw (accessibility), and lost a fade animation, a redundant toggle-button
  background and a bold-selected font weight that no test or view relied on. The approver field is
  gone from `ProvisioningRequest` with no leftovers; the provisioning copy no longer calls the
  permissions "read-only" now that the approval mailbox roles are in the set.
- **Tests:** 5 new facts for scopes, token reuse and the consent message (TE-194); 673 total / 669
  pass / 4 skipped; solution Release build clean.

## 8 December 2026 — upgrade smoke, mail decisions that count, and one copy of the warnings

- **Installer upgrade smoke in CI.** The `ci` job now builds the setup twice (0.9.0 then 1.0.0),
  installs 0.9.0 into a temporary directory, starts it so the real encrypted database and key exist,
  records both SHA-256 hashes, upgrades in place without uninstalling, and fails if the hash of
  either file changed, if the uninstaller still reports 0.9.0, if the upgraded app cannot open the
  pre-existing database, or if uninstall removes the data directory. It also proves uninstall leaves
  the program directory gone. **Not yet run** — no Windows host or Actions dispatch here, so the
  step is unverified until the next `ci` run.
- **Mailed decisions now move the approval workflow.** A decision recorded from a link or a reply is
  applied to the plan's current `ApprovalStage` through `ApprovalWorkflow.Decide`, under the quorum
  saved in settings and the plan-hash binding: nothing, one approval or the whole Security →
  Compliance → CAB chain, whichever the quorum allows. A plan with no submitted approval, an
  expired request, a changed plan or self-approval now leaves the plan alone, stores no decision,
  records `ApprovalDecisionRefused` and says so in the result (see the review above).
- **One copy of the discovery warnings.** `pgc snapshot` now omits `warnings` from `facts`, so the
  envelope's `warnings`/`warningCount` is the only copy and the runbook's fact matrix and every
  SDK-versus-REST diff compare it once. The export test asserts the key is absent from the facts.
- **Tests:** 10 approver facts (2 new) plus the strengthened snapshot export test; 668 total / 664
  pass / 4 Windows-only skipped; solution Release build clean.

## 8 December 2026 — approvers invited, mailed and tracked

- **New Approvers page.** Loads the connected tenant's users through the registered application,
  invites one in a recommended approver role (administrator roles are refused), and follows the
  invitation from invited to accepted (single-use token, 14-day window) to verified (the directory
  must still show the same, enabled account).
- **Approval mail.** Each accepted or verified approver receives one message: what/why/how, the
  operations, validation, risks and rollback, the plan JSON as an attachment, and Approve / Deny /
  Request changes buttons bound to that approver and plan by a derived token. The subject carries
  the change title.
- **Decisions are tracked and audited.** A decision link, and the reply fallback (`approved` or
  `denied` in the first line, with the quoted mail carrying the token), both land in
  `ApproverDecisionRecorded`; each approver decides a plan once, enforced in the workflow and by a
  unique store index. Invitations, sends and verifications are audited too.
- **Permissions automated.** `GraphPermissionManifest` now has an `ApprovalMail` set (`Mail.Send`,
  `Mail.Read`) beside the 14 read-only discovery roles, and provisioning declares and
  admin-consents all 16 in the same run. `Mail.Read` is application-wide: scope the approval mailbox
  and review it with the customer.
- **The link endpoint is local by default.** The page can host a loopback listener for the mail
  buttons, which only works for recipients who can reach the workstation; the base URL is
  configurable so a customer-hosted endpoint can be used instead. That hosted endpoint is not built.
- **Unverified live.** No tenant, mailbox or mail was available here: invite, send, click and reply
  paths are proved against fakes and the real encrypted store only (TE-192, 8 tests). The page
  itself was not rendered; it is in the Windows smoke-suite backlog. Tests: 666 total / 662 pass /
  4 Windows-only skipped.

## 8 December 2026 — theme switch, readable selection and a plug-and-play connect

- **The theme switch now reaches the screen.** `Theme.xaml` declares every brush
  `po:Freeze="False"`, so the shared instances views hold through `StaticResource` stay mutable and
  `ThemeManager` recolours them in place. Previously the brushes loaded frozen, the manager wrote a
  replacement into the application dictionary, and nothing already on screen changed.
- **The selected value is readable.** The stock ComboBox template paints its closed selection box
  with fixed system brushes, which hid the theme ink. The ComboBox style now owns its template
  (themed frame, value, arrow and popup) and the selected item is drawn on the accent with white
  text, so the chosen option is obvious. `XamlAccessibilityTests` grew a seventh fact guarding both
  (frozen brushes and a template-less ComboBox both fail it).
- **Plug-and-play detects the ids instead of asking for them.** The administrator sign-in may run
  without a tenant id; the browser prompt picks the account, the tenant id is read from the sign-in
  and filled in, and a successful provisioning run fills the tenant and application ids and saves
  them as the live connection. With no saved credential the sign-in itself is the bootstrap, so a
  first connection needs nothing typed in the Connection section.
- **No approver for connecting a tenant.** The approver/role fields are gone from both the
  plug-and-play section and the Authentication Provisioning Center, `ProvisioningRequest` no longer
  carries them, and authentication provisioning no longer validates separation of duties. Deployment
  phases still require a separate approver (`SeparationOfDuties` is unchanged for them).
- **Tests:** 658 total / 654 pass / 4 Windows-only skipped. The two provisioning separation-of-duties
  cases were retired with the rule and one theme fact was added. Nothing here was seen on Windows:
  the theme switch, the ComboBox rendering and the browser sign-in still need a live desktop check.

## 8 December 2026 — read-only snapshot export for the SDK/REST comparison

- **`pgc snapshot` exports one run's collected facts and warnings.** `SnapshotExport` writes the
  `TenantSnapshot` facts under `facts`, with the collection timestamp and transport in the envelope
  and every warning listed, so two runs can be diffed fact by fact. It saves no assessment, writes
  no report and makes no tenant change; REST stays the default and no endpoint or setting moves.
- **Two facts in `SnapshotExportTests`** (TE-191): the export carries every fact and warning, and
  the REST and SDK collectors produce identical `facts` against the mock. `ARC-05` stays Partial:
  this proves the export contract and in-process parity, not a live tenant.
- **Runbook made executable.** `docs/project/runbooks/windows-live-tenant-execution.md` §4 now
  documents the REST-first sequence, the fact matrix, the evidence gap and the transport rollback
  instead of two `assess` calls; §7E and the return checklist ask for `snapshot-rest.json`,
  `snapshot-sdk.json` and the fact diff.
- **Tracker drift fixed.** The roadmap's opening position and installer bullets still described the
  EXE as uncompiled after run 142; they now match run 151. Tests: 659 total / 655 pass / 4
  Windows-only skipped.

## 8 December 2026 — ci run 151 proves the installer smoke

- `ci` run 151 (`48132808742`, `main` @ `67b5ccb`) passed build, 602/602 desktop, 55/55 service and
  16/16 Windows smoke tests, then the new **Installer smoke (install, launch, uninstall)** step:
  the setup installed silently, the installed app stayed running through start-up, and the
  uninstaller removed it. Trivy, SBOM and provenance followed, and the setup artefact was uploaded.
- Captured EXE: 55,418,616 bytes, SHA-256
  `a95c2e25bddeb1001b3210f7f749c712a5405726a6847fd50cc26e3fd60c1571`, artifact `16200512287`
  (the shipped `.sha256` was verified against the extracted file). TE-190 and G10 now record the pass.
- The workflow was disabled again after the run. G10 stays **Open** only for the manual upgrade and
  data-retention pass in `docs/project/runbooks/release-and-installer-validation.md`.
