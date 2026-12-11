# Code-analysis findings, December 2026

The owner supplied two `pur.csv` exports. The first held 120 rows. The 10 December 2026
export added new security rows and line numbers from a current commit. This page records
which rows are closed and which are still open, grouped by rule and file.

**Closing rule:** a row is closed only when the change is on `main`, the Release build has
0 errors and 0 warnings, and the desktop and service test suites pass. No row needs Windows.

## Closed

The counts in this table come from the 10 December export, not from the first
export. Each row gives the export's total for that rule and the split between
closed rows and rows that the ledger below still marks open. The "What changed"
text describes the closed rows only.

| Rule | Rows in the export | What changed |
| --- | --- | --- |
| S8949 | 31: 24 closed, 7 open | Every async call on the Deployment page passes a token. The 7 open rows at 871 to 966 are closed in code too. |
| S3218 | 3: 1 closed, 2 open | `ThemeManager` implements `IThemeController.Apply` explicitly. The two `LearnReferenceCatalog` rows are still open. |
| S6444 and SYSLIB1045 | 9 closed, 27 open | The `ApprovalReplyParser` patterns are generated and carry a 250 ms match timeout. The 27 test-file regex rows are still open. |
| S8969 | 8: all closed | Every null-forgiving operator in the export is gone: four in `ApproversViewModel`, one in `SqliteStore`, one in `PowerShellDeploymentExecutor` and one in `AssessmentViewModel`, plus the row already closed in the export. |
| S1192 | 17: 4 closed, 13 open | Named constants for `"planned"`, `"ApprovalDecisionRefused"`, `$tenant` and `$payload`. Thirteen repeated literals remain. |
| S3358 | 18: 5 closed, 13 open | Three ternaries in `ApproversViewModel` (3), `SettingsViewModel` and `ThemeManager` became `if`/`return` code. Thirteen nested ternaries remain, one of them in `scripts/Compare-AnalysisRows.py`. |
| S6580 | 1: closed | Inbox dates parse with an invariant provider. |
| S4487 | 3: all closed | The `_loop` field in `ApprovalLinkListener` is gone. The three unread fields are also gone: `_clock` in `OfflineSetupService` and `ObjectBackupService`, and `_workspace` in `SettingsViewModel`. Each constructor lost its parameter too. |
| S3878 | 3: 2 closed, 1 open | Header values pass directly, not in one-element arrays. One array creation remains in `AuditLogInsights`. |
| S1075 | 3: all open | The loopback redirect and the mock origin are built or taken from the cloud profile. The three fixed URIs in `CloudProfiles` remain. |
| S2325 and CA1822 | 31 S2325 rows: 10 closed, 21 open. 30 CA1822 rows: 8 closed, 22 open, 2 of them by design | Three members were static before the export: `AboutViewModel.CompanyName`, `CompanyTagline` and `ApproversViewModel.Roles`. After the export, the seven `GraphSdkTenantCollector` read methods and `MockGraph.ServicePrincipals` became static. Twenty-one methods can still be static; they sit in the ten open rows below. |
| S3776 | 23 export rows: 9 closed in the export, 14 open | The attachment lists 14 open rows. Six are closed in code since: `AuditLogImport` 313 and 143, `ModuleCatalog` 41, `DisclaimerPolicy` 67, `AuditInsightsViewModel` 148, `RestoreRehearsal` 234. Eight stay open: `PluginModuleLoader` 24, `GraphAppRoleCatalog` 14, `Service/Program` N/A, `PlatformSupport` 69, `OfficeReportExporters` 24 and 202, `AiFailoverOrchestrator` 60, `GraphTenantCollector` 29. The open rows below carry a measured cyclomatic score from `scripts/Measure-Complexity`, not a hand count. That measure now puts the highest product method at 15 (`Cli/Program.Main` and `CompliancePowerShellCollector.EnrichAsync`), so no product method reaches the Sonar default of 25. `AuditInsightsViewModel` 148 was already split into `FillEmptyMapping` and `Fill`. |
| S2365 | 2: all open | `ApproversViewModel.VerifiedApprovers` is a method. The two rows in `LearnReferenceCatalog` and `Models` still copy collections. |
| S1643 | 2: 1 closed, 1 open | `FreeProviderId` no longer appends `-copy` in a loop. The loop in `OfficeReportExporters` remains. |
| S107 | 5: 1 closed, 4 open | The `AuditChain` row is closed. Four rows remain open: `GovernanceWorkspace` (fixed in code later), `SqliteStore`, `ModuleCatalog` and `DriftDetector` (all three fixed in code later). The export has no row for `ApprovalMailBuilder.MailParts`, but that record took eight fields, one over the limit. It now takes six, because the three decision links moved into a `MailLinks` record. |
| CA1861 | All closed | Every row is closed in code. An `AnalysisMode=All` build reports 0 CA1861 warnings. | Test code passes a collection expression at the call. Nine named fields stay, for an array read more than once or a long list. The eight small product rows are closed too. A build with `AnalysisMode=All` on `main` today reports 141 product rows: `ModuleCatalog` 98, `StandardModule` 32, the initial migration 4, `Cli/Program` 2, `ChangePlanBuilder` 2, and one each in `WorkloadReportCsv`, `ChangeExecutor` and `PowerShellDeploymentExecutor`.
| S3267 | 2: both closed | `SqliteStore` uses `Cast<IDataRecord>().Select(...)` and `UserRoleClaims.TryParseClaim` uses `Where` and `FirstOrDefault` instead of a loop. |

## Open

The 10 December 2026 export brought new rows. These rows are still open:

| Rule | Rows | Where |
| --- | --- | --- |
| CA1822 | 30 rows: 8 closed, 22 open, 2 of them by design | `MockGraph.ServicePrincipals` and the seven `GraphSdkTenantCollector` read methods are static now. The two `MicrosoftWin32Stubs.ShowDialog` members stay instance members: the dialogs are created as objects and the call is `dialog.ShowDialog()`, which a static member cannot serve. |
| CA1859 | 1 | `ApplicationRoleManifest.Build` can return an array. |
| SYSLIB1054 | 1 | `WindowsBrokerSignIn.GetForegroundWindow` uses `DllImport`; move it to `LibraryImport`. |

### Fixed from the 10 December export

These rows were open in the export and are closed in code on `main`:

| Rule | Rows | What changed |
| --- | --- | --- |
| S2325 and CA1822 | 7 | The seven `GraphSdkTenantCollector` read methods are static: `ReadLicensesAsync`, `ReadSecureScoreAsync`, `ReadDefenderSignalsAsync`, `ReadApplicationsAsync`, `ReadServicePrincipalSecretsAsync`, `ReadGlobalAdministratorsAsync` and `ReadWorkloadReportsAsync`. |
| S2930 | 1 | `DeploymentViewModel` is `IDisposable` and disposes `_planBuild` and `_pageLifetime`. `ShellViewModel.Dispose` disposes every page that is `IDisposable`, and `App.xaml.cs` calls it from `window.Closed` (line 81). `ShellDisposeTests` guards the call without a Windows run. |
| S8949 | 7 | The seven file writes and the import read pass `_pageLifetime.Token`. |
| S1994 | 1 | `FreeProviderId` uses a `while` loop whose condition tests the candidate id. |
| S108 | 1 | Removed an empty `try` block that took and released the assessment gate around nothing. |
| S1172 | 1 | `RefuseInvalidInvitationAsync` no longer takes the unused `actor`. |
| S1481 | 2 | Removed the unused `source` and `comment` locals in `ApproverWorkflow`. |
| S3358 | 1 | `scripts/Compare-AnalysisRows.py` uses `if`/`elif` instead of a nested conditional. |
| CA1861 | 8, plus every test site on `main` | Test code passes a collection expression at each call, so a build with `AnalysisMode=All` reports no CA1861 row in the tests. Nine fields stay: `PrioritiesInOrder`, `AbOrder`, `AllProviderIds`, `ExpectedDebtIds`, `StepKeys`, `FileExtensions`, `SeverityOrder`, `AuditChecklist` and `ApplicationMemberTypes`. The eight product rows came next: the six `GraphSdkTenantCollector` selects use collection expressions, `ApplicationRegistrationPayload` uses `UserMemberType`, and the three `SettingsViewModel` splits use collection expressions. |
| CA1826 | 1 | `ApproversViewModel` reads the first plan with the list indexer, and `HelpViewModel` takes `Topics[0]` after a count check instead of `FirstOrDefault()`. |

None of these has a fresh export yet. A new run on `main` is the proof.

## How to re-check

The S3776 scores come from a local measure, not from Sonar. Run it from the repo root:

```
dotnet run scripts/Measure-Complexity.cs -- src
```

It reads the source with Roslyn and counts cyclomatic complexity as 1 plus each decision point:
`if`, `case`, switch arm, `while`, `do`, `for`, `foreach`, `catch`, `?:`, `&&`, `||`, `??` and `??=`.
The output is the score, the file, today's line and the method name, highest first.

The owner keeps the export and passes it as an attachment when a count needs re-checking. It is
not stored in the repo. `scripts/Compare-AnalysisRows.py` still reads a saved copy if you have one:

```
python3 scripts/Compare-AnalysisRows.py <path to pur.csv>
```

The export records the state at the time it was taken. A row it shows as `OPEN` may be closed in
code since, so read it with the closed tables above: the export gives the row and its line, and the
closed table says what changed. Counts taken from the export: 23 S3776 rows of which 14 open,
28 S2325 rows of which 3 closed, 30 CA1822 rows, 8 S8969 rows, 7 S8949 rows, 2 S3267 rows.

No workflow runs this. GitHub Actions stays disabled. You run the scanner from a
Windows shell on `main`, then export the issues to CSV.

### 1. Run the scanner locally

```powershell
dotnet tool install --global dotnet-sonarscanner   # once
$env:SONAR_TOKEN = "<token>"                       # My Account > Security; never commit it
$env:SONAR_HOST_URL = "https://sonarcloud.io"      # your SonarQube Server URL for a self-hosted setup

dotnet sonarscanner begin `
  /k:"<project-key>" /o:"<organisation>" `
  /d:sonar.token="$env:SONAR_TOKEN" /d:sonar.host.url="$env:SONAR_HOST_URL"

dotnet build PurviewGovernanceCopilot.sln -c Release -p:EnableWindowsTargeting=true

dotnet sonarscanner end /d:sonar.token="$env:SONAR_TOKEN"
```

Use the project key shown in the Sonar project. Drop `/o` on a self-hosted server.
The analysis finishes when `end` reports the project key and a dashboard URL.

### 2. Export the open issues as CSV

The export the owner supplied has these columns: Category, Severity, Status,
File, LineRange, Rule, Description, Effort. Two ways to get the same file:

- **From the web UI:** open the project, then **Issues**, set the filter to
  **Unresolved**, and choose **Export > CSV**. This is the shortest path.
- **From the API**, if the UI export changes shape:

  ```powershell
  curl.exe -s -u "$env:SONAR_TOKEN`:" `
    "https://sonarcloud.io/api/issues/search?componentKeys=<project-key>&resolved=false&ps=500&p=1" `
    -o issues.json

  jq -r '["Category","Severity","Status","File","LineRange","Rule","Description","Effort"],
         (.issues[] | [.type, .severity, .status,
                       (.component | sub("^[^:]*:"; "")),
                       (.textRange.startLine | tostring), .rule, .message,
                       (.effort // "0min")]) | @csv' issues.json > pur.csv
  ```

  120 rows fit in one page of 500. For a larger export, repeat `p=2`, `p=3`
  and merge the pages.

### 3. Compare the export with this page

```powershell
python3 scripts/Compare-AnalysisRows.py pur.csv
```

The script prints one line per rule: how many rows the export holds, the file,
and whether this page lists the rule as closed, open or missing. Then:

1. Every rule that the script marks **closed** must be absent from the new
   export. If one still appears, reopen its row here and fix it again.
2. Every rule the script marks **missing** is a row this page has not recorded.
   Add it to the open table before you work it.
3. Rules marked **open** should match the open table.

### 4. Close a row

Work one rule per commit. A row is closed only when the change is on `main`,
the Release build has 0 warnings, and both test suites pass. Then move the row
to the closed table with the file and what changed.

## Row ledger for the 10 December export

I read every row in `pur.csv` and checked each rule and file against the code on
`main`. Commit `85f6743` is the baseline. The export has about 520 rows. Many rows
repeat the same rule, file and line. The tables below cover every rule and file
that the export names. The "Export rows" column lists each line the export holds
for that rule and file, so no row is dropped.

Two limits:
- I cannot run Sonar here, so a Sonar score (S3776 and similar) is not re-measured.
  "Closed" means the code no longer has the construct, or an earlier commit split
  the method and no fresh export has confirmed it yet.
- The export was taken before about 40 commits. Most line numbers are stale even
  where the finding still stands. The "Today" column gives the line I found, or
  "not found" when the construct is gone.

### Closed

| Rule | File | Export rows | What closed it |
| --- | --- | --- | --- |
| S8949 | `DeploymentViewModel.cs` | about 30 `N/A` rows plus 871, 894, 915, 942, 943, 944, 966 | Every file call now passes `_pageLifetime.Token`. All those lines are stale. |
| S2930 | `DeploymentViewModel.cs` | 82 | The view model is `IDisposable` and disposes both tokens. The shell disposes it at `ShellViewModel.cs:54`, called from `App.xaml.cs:81` on `window.Closed`. The field is still near line 82. |
| S1994 | `SettingsViewModel.cs` | 1007 | `FreeProviderId` uses a `while` loop with a real stop test. |
| S107 | `GovernanceWorkspace.cs` | 39 | The constructor takes one `WorkspaceServices` record. |
| S107 | `SqliteStore.cs` | 677 | `AuditHash` takes one `AuditHashInput` record. |
| S107 | `ModuleCatalog.cs` | 45 | The local `Add` takes one `ControlRule`. |
| S107 | `DriftDetector.cs` | 15 | The local `Check` takes one `DriftCheck`. |
| S107 | `AuditChain.cs` | `N/A` | Already closed in the export (the `AuditLink` record). |
| S108 | `GovernanceWorkspace.cs` | 113 | The empty `try` block is gone. |
| S1172 | `ApproverWorkflow.cs` | 259 | The unused `actor` parameter is gone. |
| S1481 | `ApproverWorkflow.cs` | 392, 393 | The unused `source` and `comment` locals are gone. |
| CA1826 | `ApproversViewModel.cs` | 280 | The page reads the first plan with the list indexer. |
| S3776 | `ModuleCatalog.cs` | 41 (score 124) | `Build` now chains 16 group methods, one per module. Today it is at line 41, and each group is a short method. |
| S3776 | `AuditLogImport.cs` | 143 (score 22) | `ReadEvents` reads the stream and calls `ReadToken`, which calls `AddEvent`. |
| S3776 | `RestoreRehearsal.cs` | 234 (score 23) | `Rehearse` calls `ApplyForward`, `RevertBack` and `CompareWithOriginal`. |
| S3776 | `AuditInsightsViewModel.cs` | 148 (score 19) | `PreviewMappingAsync` calls `FillEmptyMapping` and `Fill`; it now has about 2 branches. Today it is at line 148. |
| S4487 | `OfflineSetupService.cs` | 37 | The unread `_clock` field and its parameter are gone. |
| S4487 | `ObjectBackupService.cs` | 15 | Same. |
| S4487 | `SettingsViewModel.cs` | 60 | The unread `_workspace` field and its parameter are gone. |
| CA1826 | `HelpViewModel.cs` | 20 | The constructor checks the count, then reads `Topics[0]`. |
| CA1861 | 23 desktop and 3 service test files | see the export | Most test calls pass an inline collection expression, for example `Assert.Equal(["E3"], licenses)`. Nine named fields stay, where the array is read more than once or the name explains a long list. |
| CA1861 | `GraphSdkTenantCollector.cs` | 45, 52, 103, 166, 219, 232 | The six `Select` assignments take a collection expression. |
| S2325 and CA1822 | `GraphSdkTenantCollector.cs` | 162, 178, 188, 214, 227, 240, 257 | The seven read methods are static; none touched instance data. |
| S8969 | `ApproversViewModel.cs` | 364, 449, 481, 546 | The three sends and the link accept read a checked local value, so the `!` is gone. |
| S8969 | `SqliteStore.cs` | 994 | The save path copies the secret into a local and checks it before protecting it. |
| S8969 | `PowerShellDeploymentExecutor.cs` | 83 | The thumbprint falls back to an empty string instead of a null-forgiving operator. |
| S8969 | `AssessmentViewModel.cs` | 26 | `OwnerText` matches the owner with a pattern and checks it for blank text. |
| CA1861 | `SettingsViewModel.cs` | 565, 672, 1028 | The three `Split` calls take a collection expression. |
| CA1861 | `ModuleCatalog.cs` | 65 to 406, 98 rows | Each rule names its framework and licence lists as a field (`Frameworks01` to `Frameworks51`, `Licenses01` to `Licenses06`). The rule order and text are the same. |
| CA1861 | `StandardModule.cs` | 110 to 140, 32 rows | The module descriptors name their lists as a field (`Frameworks01` to `Frameworks13`, `Licenses01` to `Licenses03`). |
| CA1861 | `WorkloadReportCsv.cs`, `ChangePlanBuilder.cs`, `ChangeExecutor.cs`, `PowerShellDeploymentExecutor.cs` | 10; 64, 71; 67; 68 | The `Split` calls and the two blocked results take a collection expression. `ValidationSteps` and `RollbackSteps` are named fields, because an inline array in an object initializer still warns. |
| CA1861 | `Cli/Program.cs` | 134, 295 | Both `Split` calls take `[';', ',']`. |
| CA1861 | `20261127225012_InitialCreate.cs` | 138, 143, 149, 155 | The four index column lists are collection expressions. |
| CA1861 | `ApplicationRegistrationPayload.cs` | 29 | The payload uses the `UserMemberType` field. |
| CA1861 | `UserRoleAlignmentTests.cs` | 40, 41 | The two calls pass a collection expression. |
| CA1861 | `ApproverWorkflowTests.cs` | 484, 500, 501, 502 | The calls pass a collection expression. |
| CA1861 | `ApplicationRoleManifestTests.cs` | 62 | The call passes `["User"]`. |
| CA1861 | `DeploymentPlanBuildTests.cs` | 66 | The call passes `["E3"]`. |
| CA1861 | `GraphAuthenticationProvisionerWireTests.cs` | 173 | The object initializer keeps the `ApplicationMemberTypes` field, because an inline array there still warns. |
| CA1861 | `MockGraph.cs` | 78, 115 | Two named fields, `MultiFactorControl` and `ApplicationMemberType`, replace the literals. |
| S3776 | `DspmReadiness.cs` | `N/A` | Already closed in the export; the method calls named steps. |
| S3776 | `DeploymentGate.cs` | `N/A` | Already closed in the export. |
| S3776 | `BrownfieldAssessment.cs` | `N/A` | Already closed in the export. |
| S3776 | `LearnReferenceCatalog.cs` | `N/A` | Already closed in the export. |
| S3776 | `AuditLogImport.cs` | `N/A` (score 36) | Already closed in the export. |
| S2325 and CA1822 | `AboutViewModel.cs` (CompanyName, CompanyTagline), `ApproversViewModel.cs` (Roles) | 3 members, `N/A` | Static members, read by the XAML with `x:Static`. |
| CA1869 | `TenantProfileTests.cs` | `N/A` | Closed in the export. |
| CA1861 | `UserRoleClaimsTests.cs` | `N/A` (two rows) | Closed in the export. |

### Still open

| Rule | File | Export rows | Today |
| --- | --- | --- | --- |
| S3776 | `PlatformSupport.cs` | 69 | 69. `Evaluate` scores 11 after the split; `CheckWindows10Esu` at 131 scores 5. |
| S3776 | `ScoringEngine.cs` | `N/A` | 45. `Compute` scores 2 and calls `ScoreModule` at 67 (score 6), `Weighted` at 95 (score 5) and `MaturityFor` at 121 (score 6). |
| S3776 | `OfflineScenarios.cs` | `N/A` | 364. `DisplayName` scores 2 and reads a name table. |
| S3776 | `OfflineScenarios.cs` | `N/A` | 301. `ClearModule` scores 2 and calls the clearer that `Clearers` at 70 maps to the module. Each clearer is one method. |
| S3776 | `LicenseOptimizer.cs` | 19 | 19. `Analyze` scores 3 and calls one `Add*` method per insight; `Family` at 152 scores 9. |
| S3776 | `OfficeReportExporters.cs` | 408 | 24. `RenderBytes` scores 1 and only calls the section methods. Line 408 is now `Escape` at 292 (score 11). |
| S3776 | `PluginModuleLoader.cs` | 24 | 24. `Load` scores 4 after the split; `TryTrust` checks the manifest and `TryCreate` vets each type. |
| S3776 | `GraphAppRoleCatalog.cs` | 14 | 14. `Resolve` scores 1 and calls `CollectRoles` at 19 (score 4) and `Split`. |
| S3776 | `GraphTenantCollector.cs` | 29 | 29. `CollectAsync` scores 1 and calls the organisation, domain, directory, MFA and workload steps; `ReadLicensesAsync` at 135 scores 9. |
| S3776 | `Cli/Program.cs` | 154 | 154. `AssessAsync` scores 9; `Main` at 31 scores 15. |
| S3776 | `AuditLogImport.cs` | 50 | 143. `PreviewAsync` scores 13. `Matches` is gone. |
| S3776 | `AuditLogInsights.cs` | 288 | 288. `Parse` is a 6-line dispatcher (score 3) that calls `ParseCsv` at 314 (score 8) and `ParseJson` at 373 (score 8). |
| S3776 | `LearnReferenceCatalog.cs` | 237 | 240. `Load` scores 12. `Contains` is gone. |
| S2365 | `LearnReferenceCatalog.cs` | 84 | 84. `ModulesWithReferences` still copies. |
| S2365 | `Models.cs` | 71 | 70. `IrreversibleOperationIds` still copies. |
| S3218 | `LearnReferenceCatalog.cs` | 270, 274 | The nested record still shadows the outer names. |
| S1144 | `LearnReferenceCatalog.cs` | 274 to 287 (ten rows) | The private setters are still there. |
| S1144 | `ModuleCatalog.cs` | 15 | 15. `Cis` is still declared and only used once at its declaration. |
| S3358 | `ModuleCatalog.cs` | 156, 271, 279, 287, 326 | The nested ternaries are still there. |
| S3358 | `DspmReadiness.cs` | 121, 134 | Still there. |
| S3358 | `AuditLogInsights.cs` | 381 | Still there. |
| S3358 | `PlatformSupport.cs` | 138 | Still there. |
| S3358 | `SqliteStore.cs` | 674 | Still there. |
| S3358 | `Cli/Program.cs` | 470 | Still there. |
| S3358 | `Converters.cs` | 14 | 14. |
| S127 | `AuditLogInsights.cs` | 477 | Still there. |
| S127 | `Cli/Program.cs` | 448 | About 448. `args[++i]` stays. |
| S6608 | `ShellViewModel.cs` | 27, 28 | 27 and 28. Two `.First()` calls stay. |
| S1172 | `SqliteStore.cs` | 453, 462, 500, 559, 564, 705, 835, 865 | Eight `cancellationToken` parameters stay unused. |
| S1172 | `OfflineScenarios.cs` | 126 | Still there. |
| S1172 | `OnboardingGuide.cs` | 222 | Still there. |
| S1172 | `ApprovalWorkflow.cs` | 255 | The `stage` parameter stays. |
| S1192 | `ModuleCatalog.cs` | 13, 17, 62, 73, 283 | Five literals repeat. |
| S1192 | `StandardModule.cs` | 110, 120 | Two literals repeat. |
| S1192 | `GraphTenantCollector.cs` | 41 | `"value"` repeats. |
| S1192 | `GraphPermissionManifest.cs` | 18 | `"Directory"` repeats. |
| S1192 | `SqliteStore.cs` | 469 | `"$take"` repeats. |
| S1192 | `DashboardViewModel.cs` | 60 | `"No assessment."` repeats. |
| S1192 | `OfficeReportExporters.cs` | 460 | The XML header repeats. |
| S1192 | `ReportExporters.cs` | 67 | `</table>` repeats. |
| S2325 and CA1822 | `AboutViewModel.cs` | 10, 11, 12, 13, 16, 17, 18, 21, 24 | Nine members can be static. |
| S2325 and CA1822 | `SettingsViewModel.cs` | 264, 265 | `DisclaimerText` and `DisclaimerVersion`. |
| S2325 and CA1822 | `OfflineScenarios.cs` | 26, 28 | `IsSynthetic` and `Label`. |
| S2325 and CA1822 | `OnboardingViewModel.cs` | 47 | `SyntheticDataNotice`. |
| S2325 and CA1822 | `AuditInsightsWorkspace.cs` | 20 | `PreviewAsync`. |
| S2325 and CA1822 | `DeploymentViewModel.cs` | 231, 232 | `PhaseDefinitions` and `ApproverRoles`. |
| S2325 and CA1822 | `AuthenticationProvisioningService.cs` | 229 | `BuildRollbackScript`. |
| S2325 and CA1822 | `CollaborationStore.cs` | 598 | `LoadPlanEntityAsync`. |
| S2325 and CA1822 | `WindowsCertificateService.cs` | 180 | `LoadForAuthentication`. |
| S2325 | `App.xaml.cs` | 92 | `OnUnhandledException`. |
| S3400 | `PurviewScriptLibrary.cs` | 93, 105, 120, 131, 145, 159, 169, 180, 191, 201 | Ten one-line methods return a constant string. |
| S6618 | `OfficeReportExporters.cs` | 40, 135, 159, 160, 163, 173, 176, 194, 295, 520, 533, 536, 539 | Thirteen `FormattableString` sites. |
| S1643 | `OfficeReportExporters.cs` | 557 | The loop builds a string. |
| S1075 | `CloudProfiles.cs` | 22, 31, 40 | Three fixed URIs stay. |
| S3415 | `SecureCodingTests.cs`; `ConfigurationExportTests.cs` | 63; 38, 55 | Expected and actual order is still suspect. |
| S6966 | `Service/Program.cs`; `Cli/Program.cs` | 158; 66, 71 | Calls still skip `await`. |
| S1118 | `Service/Program.cs` | 186 | The class has no static keyword. |
| ASP0027 | `Service/Program.cs` | 186 | `public partial class Program` stays. |
| S1871 | `CollaborationDbContext.cs` | 112 | Two cases are identical. |
| S2342 | `Roles.cs` | 19 | The enum name does not match the pattern. |
| S4136 | `SqliteStore.cs` | 439 | The `SaveAsync` overloads are apart. |
| SYSLIB1054 | `WindowsBrokerSignIn.cs`; `DpapiSecretProtector.cs` | 19; 118, 129, 140 | `DllImport` stays in four places. |
| CA1875 and SYSLIB1045 | `TrackerIntegrityTests.cs` | 241, 290, 355, 392, 412, 422, 433, 465, 467, 536 | Regex calls stay. |
| SYSLIB1045 | `SecurityAssuranceDocsTests.cs` | 24, 107, 125, 157, 255, 271, 272, 278, 280 | Regex calls stay. |
| SYSLIB1045 | `SecureCodingTests.cs`; `DependencyScanTests.cs`; `CisMappingTests.cs`; `ObjectBackupTests.cs`; `HonestyClaimsTests.cs`; `XamlAccessibilityTests.cs` | 13, 38, 112; 35; 50; 74; 48; 253 | Regex calls stay. |
| xUnit2022 | `HonestyClaimsTests.cs` | 54 | `Assert.True` still takes a negation. |
| xUnit2032 | `PatternTests.cs` | 47 | `Assert.IsAssignableFrom` stays. |
| CA1816 | `CollaborationStoreTests.cs`; `ReleaseManifestTests.cs` | 38; 78 | `Dispose` does not call `GC.SuppressFinalize`. |
| CA1846 | `XamlAccessibilityTests.cs` | 257 | `Substring` stays. |
| CA1834 | `OfficeReportExporters.cs` | 186 | `Append` takes a one-character string. |
| CA1869 | `AuditLogImport.cs`; `Cli/Program.cs`; `ReportExporters.cs` | 385; 89, 123; 128 | New `JsonSerializerOptions` per call. |
| CA1859 | `ApplicationRoleManifest.cs` | 20 | `Build` returns `ApplicationRole[]` now. The other CA1859 sites stay. |
| DUPLICATION | `20261127225012_InitialCreate.cs`; `HelpCatalog.cs`; `OfflineScenarios.cs` | 46 to 59; 13 to 33; 145 to 166 | The duplicated blocks stay. |

### Stale line numbers

The export was taken before the December commits. These files changed enough that
the export line no longer points at the finding, even where the finding is still
open:

| File | Export line | Today |
| --- | --- | --- |
| `ModuleCatalog.cs` | 41, 45, 62 to 373 | 41 and 45. The rule calls sit about 11 lines higher, because the local `Add` signature shrank from 13 lines to one. |
| `SqliteStore.cs` | 439, 453, 462, 500, 559, 564, 674, 677, 705, 835, 865, 994 | `AuditHash` moved into `AuditHashInput` and the record added about eight lines, so the rows below it sit about eight lines lower. |
| `DeploymentViewModel.cs` | 82, 231, 232, 871 to 966 | The file grew with `Dispose` and the wrapped file calls; every row below 787 sits about 10 lines lower. |
| `GovernanceWorkspace.cs` | 39, 113 | 39 is gone (the record is above it); the collection path lost the empty block, so rows below sit 10 lines higher. |
| `SettingsViewModel.cs` | 60, 264, 265, 570, 1007, 1034 | `FreeProviderId` is shorter, so rows below it sit about six lines higher. |
| `DriftDetector.cs` | 15 | 15 is the `Check` call now; the record sits above the method. |
| `ApproverWorkflow.cs` | 255, 259, 392, 393 | Rows below 256 sit four lines higher (the unused parameter and two locals are gone). |
| `BrownfieldAssessment.cs` | 54, 72 | The local helper is gone, so rows below sit about 10 lines lower. |

### How this ledger was checked

Each rule and file was read in the code with a text search for the construct the
rule names, then the line was read to see whether the rule still applies. The
Release build on `main` has 0 warnings, so these rows are not build warnings; they
are analyser and Sonar rows that need a fresh export for a final answer.
