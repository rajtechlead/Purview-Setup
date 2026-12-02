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

    /// <summary>Every non-empty TextBlock text in the rendered visual tree, trimmed.</summary>
    private static List<string> Texts(DependencyObject root)
    {
        var texts = new List<string>();
        if (root is TextBlock { Text: { } text } && !string.IsNullOrWhiteSpace(text))
        {
            texts.Add(text.Trim());
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            texts.AddRange(Texts(VisualTreeHelper.GetChild(root, i)));
        }

        return texts;
    }

    /// <summary>Every button's string content, so a page must show the actions it owns.</summary>
    private static List<string> Buttons(DependencyObject root)
    {
        var labels = new List<string>();
        if (root is Button { Content: string content } && !string.IsNullOrWhiteSpace(content))
        {
            labels.Add(content.Trim());
        }

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            labels.AddRange(Buttons(VisualTreeHelper.GetChild(root, i)));
        }

        return labels;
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

                // The page's own content, not just any controls: heading, guidance and its actions.
                var texts = Texts(view);
                var buttons = Buttons(view);
                Assert.Contains("Guided onboarding", texts);
                Assert.Contains(texts, text => text.Contains("Pick a finding", StringComparison.Ordinal));
                Assert.Contains("Start walkthrough", buttons);
                Assert.Contains("Back", buttons);
                Assert.Contains("Next", buttons);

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
                Assert.Contains(viewModel.StepTitle, Texts(view));
                Assert.Contains(viewModel.ProgressText, Texts(view));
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

                // The page's own content: its import heading, the mapping labels and its actions.
                var texts = Texts(view);
                var buttons = Buttons(view);
                Assert.Contains("Import an exported audit log", texts);
                Assert.Contains(texts, text => text.Contains("CSV and JSON exports", StringComparison.Ordinal));
                Assert.Contains("Creation date", texts);
                Assert.Contains("Operation", texts);
                Assert.Contains("Choose audit file", buttons);
                Assert.Contains("Import selected file", buttons);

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
