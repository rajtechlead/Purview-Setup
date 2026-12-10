# Code-analysis findings, December 2026

The owner supplied `pur.csv`, a code-analysis export of 120 rows. This page records which
rows are closed and which are still open. Line numbers in the export come from an older
commit, so this page groups rows by rule and file, not by line.

**Closing rule:** a row is closed only when the change is in `main`, the Release build has
0 errors and 0 warnings, and the desktop and service test suites pass. No row needs Windows.

## Closed

| Rule | Rows | What changed |
| --- | --- | --- |
| S8949 | 30 BUG rows, `DeploymentViewModel.cs` | Every async call on the Deployment page now receives a token. A page-lifetime `CancellationTokenSource` is passed. |
| S3218 | 1, `ThemeManager.cs` | `ThemeManager.Controller` implements `IThemeController.Apply` explicitly, so it no longer shadows `ThemeManager.Apply`. |
| S6444 and SYSLIB1045 | 9, `ApprovalReplyParser.cs` | The five patterns use `[GeneratedRegex]` with a 250 ms match timeout. |
| S8969 | 3, `ApproverWorkflow.cs`, `SettingsViewModel.cs`, `SnapshotExport.cs` | Removed null-forgiving operators the compiler does not need. |
| S1192 | 2, `AuthenticationProvisioningService.cs`, `ApproverWorkflow.cs` | Named constants replace the repeated `"planned"` and `"ApprovalDecisionRefused"` literals. |
| S3358 | 3, `ApproversViewModel.cs`, `SettingsViewModel.cs`, `ThemeManager.cs` | Nested ternaries replaced with clear `if`/`return` code. |
| S6580 | 1, `GraphApproverAdapters.cs` | The inbox date parses with `CultureInfo.InvariantCulture` and `DateTimeStyles.RoundtripKind`. |
| S4487 | 1, `ApprovalLinkListener.cs` | Removed the unread `_loop` field; the task stays alive without it. |
| S3878 | 1, `GraphSdkTenantCollector.cs` | Header values pass directly instead of through one-element arrays. |

## Open

| Rule | Rows | Note |
| --- | --- | --- |
| S107 | 8 constructors and methods with 8-20 parameters | Needs small option objects. Behaviour change risk; do it one type at a time. |
| S3776 | 4 methods with cognitive complexity 18-24 | Needs a method split per type. |
| S1075 | 3 hard-coded URIs, `WindowsBrokerSignIn.cs`, `EntraInteractiveSignIn.cs`, `GraphEndpointOverride.cs` | The cloud hosts are fixed Microsoft endpoints; a named constant per host is the likely fix. |
| S2325 and CA1822 | `AboutViewModel.CompanyName`, `CompanyTagline`, `ApproversViewModel.Roles` | WPF binds these from XAML, so a static property would break the binding. Keep instance properties. |
| S1192 | `$tenant` and `$payload` in `SqliteStore.cs` | SQL parameter names. The fix needs interpolated SQL text; low value. |
| S2365 | `ApproversViewModel.VerifiedApprovers` | A property that copies a collection. Change to a method and update its callers. |
| S1643 | `SettingsViewModel.cs` | String concatenation in a loop; use `StringBuilder`. |
| S3267 | `SqliteStore.cs` | Loop to `Select`; the line already carries `NOSONAR` for a related warning. |
| CA1861, CA1822, CA1826 | Tests and one mock | Test-only style rows. |
| S6444 (new) | None known | Re-run the analysis to confirm. |

## How to re-check

1. Run the analysis again on `main`.
2. Compare the new export with this page.
3. Work one rule per commit, and keep the Release build and both test suites green.

GitHub Actions stays disabled. Nothing here needs a workflow run.
