using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Analytics;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Deployment;
using PurviewCopilot.UI.ViewModels;
using PurviewCopilot.UI.Views;
using Xunit;

namespace PurviewCopilot.UI.SmokeTests;

/// <summary>
/// GOV-01 (onboarding) and MON-05 (audit insights) cannot be marked Tested from a Linux host
/// because their pages were never rendered. These smoke tests run on Windows CI: they lay out the
/// real view with its real view model, require visible content, and then exercise the commands the
/// operator would use.
/// </summary>
[Collection(WpfUiCollection.Name)]
public class UiSmokeTests
{
    private readonly WpfUiFixture _ui;

    public UiSmokeTests(WpfUiFixture ui) => _ui = ui;

    private sealed class NeverCollects : ITenantCollector
    {
        public Task<TenantSnapshot> CollectAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("The smoke test never talks to a tenant.");
    }

    private static GovernanceWorkspace BuildWorkspace(SqliteStore store, IClock clock)
    {
        var collector = new NeverCollects();
        var assessment = new AssessmentService(collector, new ModuleRegistry(), store, store, clock);

        return new GovernanceWorkspace(
            collector,
            assessment,
            new ChangePlanBuilder(clock),
            new BackupService(store, clock),
            store,
            store,
            store,
            store,
            Array.Empty<IReportExporter>(),
            store,
            new ChangeExecutor(allowLiveExecution: false),
            store,
            clock);
    }

    private static string NewDataDirectory() =>
        Path.Combine(Path.GetTempPath(), "pgc-ui-smoke-" + Guid.NewGuid().ToString("N"));

    /// <summary>Lays the view out off-screen; no window is shown, so the CI session needs no desktop.</summary>
    private static void Render(FrameworkElement view)
    {
        view.Width = 1280;
        view.Height = 900;
        view.Measure(new Size(1280, 900));
        view.Arrange(new Rect(0, 0, 1280, 900));
        view.UpdateLayout();
    }

    private static int CountVisuals(DependencyObject root)
    {
        var count = 0;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            count++;
            count += CountVisuals(VisualTreeHelper.GetChild(root, i));
        }

        return count;
    }

    private static int CountType<T>(DependencyObject root) where T : DependencyObject
    {
        var count = root is T ? 1 : 0;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            count += CountType<T>(VisualTreeHelper.GetChild(root, i));
        }

        return count;
    }

    [WindowsUiFact]
    public void OnboardingPageRendersAndRespondsToTheWalkthrough()
    {
        var directory = NewDataDirectory();
        try
        {
            _ui.Run(() =>
            {
                var clock = new SystemClock();
                using var store = new SqliteStore(directory);
                var viewModel = new OnboardingViewModel(BuildWorkspace(store, clock));
                viewModel.RefreshAsync().GetAwaiter().GetResult();

                var view = new OnboardingView { DataContext = viewModel };
                Render(view);

                Assert.True(view.ActualWidth > 0 && view.ActualHeight > 0, "The onboarding page laid out at zero size.");
                Assert.True(CountVisuals(view) > 10, "The onboarding page produced almost no visual tree.");
                Assert.True(CountType<TextBlock>(view) >= 3, "The onboarding page rendered no text.");
                Assert.True(CountType<Button>(view) >= 2, "The onboarding page rendered no buttons.");

                // Without a recommendation the page must explain itself instead of starting.
                viewModel.StartCommand.Execute(null);
                Assert.Contains("Select a recommendation", viewModel.Status);
                Assert.False(viewModel.WizardActive);

                // With one, the walkthrough starts and advances on the rendered page.
                viewModel.Recommendations.Add(new Recommendation(
                    "DLP-01", ModuleKey.DataLossPrevention, "Baseline DLP policy", "No DLP policy exists.",
                    Severity.Critical, "Low", "Low", Array.Empty<string>(), Array.Empty<ChangeOperation>()));
                viewModel.Selected = viewModel.Recommendations[0];
                Assert.True(viewModel.StartCommand.CanExecute(null));

                viewModel.StartCommand.Execute(null);
                Assert.True(viewModel.WizardActive);
                Assert.False(string.IsNullOrWhiteSpace(viewModel.StepTitle));
                Assert.False(string.IsNullOrWhiteSpace(viewModel.ProgressText));

                Render(view);
                var firstStep = viewModel.StepTitle;
                viewModel.NextCommand.Execute(null);
                Render(view);
                Assert.True(
                    viewModel.WizardActive &&
                    (viewModel.StepTitle != firstStep || viewModel.Status.Contains("Complete this step", StringComparison.Ordinal)),
                    "Next neither advanced the walkthrough nor reported why it could not.");

                viewModel.BackCommand.Execute(null);
                Render(view);
                Assert.True(viewModel.WizardActive);
            });
        }
        finally
        {
            TryDelete(directory);
        }
    }

    [WindowsUiFact]
    public void AuditInsightsPageRendersAndRespondsToFilters()
    {
        var directory = NewDataDirectory();
        try
        {
            _ui.Run(() =>
            {
                var clock = new SystemClock();
                using var store = new SqliteStore(directory);
                var viewModel = new AuditInsightsViewModel(new AuditInsightsWorkspace(store, clock));

                var view = new AuditInsightsView { DataContext = viewModel };
                Render(view);

                Assert.True(view.ActualWidth > 0 && view.ActualHeight > 0, "The audit-insights page laid out at zero size.");
                Assert.True(CountVisuals(view) > 10, "The audit-insights page produced almost no visual tree.");
                Assert.True(CountType<TextBlock>(view) >= 3, "The audit-insights page rendered no text.");
                Assert.True(CountType<Button>(view) >= 2, "The audit-insights page rendered no buttons.");

                // The actions that need an import are unavailable before one exists.
                Assert.False(viewModel.ImportCommand.CanExecute(null));
                Assert.False(viewModel.ApplyFilterCommand.CanExecute(null));
                Assert.False(string.IsNullOrWhiteSpace(viewModel.Status));

                // Typing a filter updates the bound state and is visible to the page.
                var raised = new List<string?>();
                viewModel.PropertyChanged += (_, args) => raised.Add(args.PropertyName);
                viewModel.FilterText = "mailbox";
                viewModel.FilterUser = "alice@contoso.com";

                Assert.Contains(nameof(AuditInsightsViewModel.FilterText), raised);
                Assert.Contains(nameof(AuditInsightsViewModel.FilterUser), raised);
                Assert.Equal("mailbox", viewModel.FilterText);

                Render(view);
                Assert.False(viewModel.ApplyFilterCommand.CanExecute(null));
            });
        }
        finally
        {
            TryDelete(directory);
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
