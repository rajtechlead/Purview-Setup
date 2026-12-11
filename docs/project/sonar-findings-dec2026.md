# Code-analysis findings, December 2026

The owner supplied two `pur.csv` exports. The first held 120 rows. The 10 December 2026
export added new security rows and line numbers from a current commit. This page records
which rows are closed and which are still open, grouped by rule and file.

**Closing rule:** a row is closed only when the change is on `main`, the Release build has
0 errors and 0 warnings, and the desktop and service test suites pass. No row needs Windows.

## Closed

| Rule | Rows | What changed |
| --- | --- | --- |
| S8949 | 30 BUG rows, `DeploymentViewModel.cs` | Every async call on the Deployment page passes a token. |
| S3218 | 1, `ThemeManager.cs` | The controller implements `IThemeController.Apply` explicitly. |
| S6444 and SYSLIB1045 | 9, `ApprovalReplyParser.cs` | Generated patterns with a 250 ms match timeout. |
| S8969 | 4 files | Removed null-forgiving operators the compiler does not need. |
| S1192 | 4 literals | Named constants for `"planned"`, `"ApprovalDecisionRefused"`, `$tenant` and `$payload`. |
| S3358 | 5, 3 files | Nested ternaries replaced with `if`/`return` code. |
| S6580 | 1, `GraphApproverAdapters.cs` | Inbox dates parse with an invariant provider. |
| S4487 | 1, `ApprovalLinkListener.cs` | Removed the unread `_loop` field. |
| S3878 | 1, `GraphSdkTenantCollector.cs` | Header values pass directly, not in one-element arrays. |
| S1075 | 3, 3 files | The loopback redirect, the mock origin and the organization read are built or taken from the cloud profile. |
| S2325 and CA1822 | 3 members | `AboutViewModel.CompanyName`, `CompanyTagline` and `ApproversViewModel.Roles` are static; the XAML reads them with `x:Static`. |
| S3776 | 4 rows, 9 methods | Each method now calls named steps: `DeploymentGate.Evaluate` calls `AddEvidenceReasons`, `AddOperationRiskReasons`, `AddDisclaimerReasons`, `AddDriftReasons` and `AddStatusReasons`; `LearnReferenceCatalog.Validate` calls `ValidateReference` plus the duplicate and coverage checks; `DspmReadiness.Assess` calls `AddPrerequisiteEvidence`, `AddAttestationEvidence`, `UnavailableState` and `ResolveState`; `AuditLogImport.ReadJsonEventsAsync` hands the token walk to the private `ArrayScan`. Two more methods in the same rows: `BrownfieldAssessmentBuilder.FindDebt` calls one method per debt theme, the `DeploymentViewModel` command wiring runs in four groups behind one `ReadyWhen` guard, `AuditEventFilter.Matches` and `Describe` call small helpers, so no array is built for each event, `ApprovalWorkflow.Decide` calls `EnsureDecidable`, `EnsurePlanUnchanged`, `EnsureNotSelfApproval`, `EnsureDistinctApprover` and `Apply`, and `DisclaimerPolicy.Evaluate` calls `AddAcceptanceReasons`, `AddUserReasons` and `AddEnvironmentReasons`. Reason order, message text, parse behaviour and command guards are unchanged. |
| S2365 | 1, `ApproversViewModel.cs` | `VerifiedApprovers` is a method, so no property copies the collection. `RecipientSummary` also reads the list once instead of three times. |
| S1643 | 1, `SettingsViewModel.cs` | `AddCustomProvider` no longer appends `-copy` to the id in a loop. `FreeProviderId` returns the first free `-copy-N` id, so no string grows by `+`. The copy statement in `SqliteStore` also moved into `CopyTableSql`, so its `NOSONAR` note is gone. |
| S107 | 8 constructors and methods | Grouped inputs: `SettingsViewModel.SettingsServices`, `ApproversViewModel.ApprovalCollaboration`, `DeploymentViewModel.DeploymentServices`, `ApprovalMailBuilder.MailParts`, `DecisionNote` and the audit chain's `AuditLink`. `AppServices` no longer has a 20-argument constructor: the composition root sets required properties in one initialiser. The `GovernanceWorkspace` constructor now takes one `WorkspaceServices` record, `SqliteStore.AuditHash` takes one `AuditHashInput` record, and the local helpers in `ModuleCatalog`, `DriftDetector` and `BrownfieldAssessment` take the rule, comparison or debt record. |
| CA1861 | 4 test files | Named `static readonly` arrays replace repeated constant arrays. |
| S3267 | 1, `SqliteStore.cs` | The schema and column reads use `reader.Cast<IDataRecord>().Select(...)`, so no loop just adds one projected value. The table copy loop stays because each pass sends one statement to SQLite, and a `Select` would only build text. No suppression is used. `EncryptExistingDatabaseTests` now covers that copy on any host: schema, rows, null and real values, and the index survive into the encrypted file. |

## Open

The 10 December 2026 export brought new rows. These rows are still open:

| Rule | Rows | Where |
| --- | --- | --- |
| S3776 | 1 | `AuditLogImport.ArrayScan.ReadEvents` scores 17; split it further. |
| S8969 | 4 | `ApproversViewModel` null-forgiving operators at lines 364, 449, 481 and 546. |
| S2325 and CA1822 | 14 | Seven `GraphSdkTenantCollector` read methods do not touch instance data and can be static. |
| CA1861 | 8 | `GraphSdkTenantCollector` (six sites), `SettingsViewModel` line 677 and `ApplicationRegistrationPayload`. The test rows are closed. |
| CA1822 | 3 | `MockGraph.ServicePrincipals` and the two `MicrosoftWin32Stubs.ShowDialog` members. |
| CA1859 | 1 | `ApplicationRoleManifest.Build` can return an array. |
| SYSLIB1054 | 1 | `WindowsBrokerSignIn.GetForegroundWindow` uses `DllImport`; move it to `LibraryImport`. |

### Fixed from the 10 December export

These rows were open in the export and are closed in code on `main`:

| Rule | Rows | What changed |
| --- | --- | --- |
| S2930 | 1 | `DeploymentViewModel` is `IDisposable` and disposes `_planBuild` and `_pageLifetime`. |
| S8949 | 7 | The seven file writes and the import read pass `_pageLifetime.Token`. |
| S1994 | 1 | `FreeProviderId` uses a `while` loop whose condition tests the candidate id. |
| S108 | 1 | Removed an empty `try` block that took and released the assessment gate around nothing. |
| S1172 | 1 | `RefuseInvalidInvitationAsync` no longer takes the unused `actor`. |
| S1481 | 2 | Removed the unused `source` and `comment` locals in `ApproverWorkflow`. |
| S3358 | 1 | `scripts/Compare-AnalysisRows.py` uses `if`/`elif` instead of a nested conditional. |
| CA1861 | 5 | The four test files pass named `static readonly` arrays: `E3Licence`, `ApplicationMemberTypes`, `UserMemberType` and the two role claim lists. |
| CA1826 | 1 | `ApproversViewModel` reads the first plan with the list indexer. |

None of these has a fresh export yet. A new run on `main` is the proof.

## How to re-check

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
