# Code-analysis findings, December 2026

The owner supplied `pur.csv`, a code-analysis export of 120 rows. This page records which
rows are closed and which are still open. Line numbers in the export come from an older
commit, so this page groups rows by rule and file, not by line.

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
| S107 | 8 constructors and methods | Grouped inputs: `AppServices.Dependencies`, `SettingsViewModel.SettingsServices`, `ApproversViewModel.ApprovalCollaboration`, `DeploymentViewModel.DeploymentServices`, `ApprovalMailBuilder.MailParts` and `DecisionNote`. |
| CA1861 | 3 test files | Named `static readonly` arrays replace repeated constant arrays. |

## Open

| Rule | Rows | Note |
| --- | --- | --- |
| S3776 | 4 methods with cognitive complexity 18-24 | Needs a method split per type. Behaviour is covered by tests, so each split can be checked. |
| S2365 | `ApproversViewModel.VerifiedApprovers` | A property that copies a collection. Change to a method and update its callers. |
| S1643 | `SettingsViewModel.cs` | String concatenation in a loop; use `StringBuilder`. |
| S3267 | `SqliteStore.cs` | Loop to `Select`; the line already carries `NOSONAR` for a related warning. |
| CA1826, CA1861 (rest) | Tests and one mock | Style hints in test fixtures. |

## How to re-check

1. Run the analysis again on `main`.
2. Compare the new export with this page.
3. Work one rule per commit, and keep the Release build and both test suites green.

GitHub Actions stays disabled. Nothing here needs a workflow run.
