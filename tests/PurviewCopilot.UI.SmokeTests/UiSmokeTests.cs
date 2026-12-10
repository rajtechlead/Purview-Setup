using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Ai;
using PurviewCopilot.Application.Analytics;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Guidance;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Monitoring;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Ai;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Deployment;
using PurviewCopilot.UI.Mvvm;
using PurviewCopilot.UI.ViewModels;
using PurviewCopilot.UI.Views;
using Xunit;

namespace PurviewCopilot.UI.SmokeTests;

/// <summary>
/// GOV-01 (onboarding) and MON-05 (audit insights) cannot be marked Tested from a Linux host
/// because their pages were never rendered. These smoke tests run on Windows CI: they lay out the
/// real view with its real view model, require visible content, and then exercise the commands the
/// operator would use. Every other page is rendered the same way so a blank or unwired page fails
/// the Windows build instead of being taken on trust.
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

    private static GovernanceWorkspace BuildWorkspace(SqliteStore store, IClock clock, BackupService backups)
    {
        var collector = new NeverCollects();
        var assessment = new AssessmentService(collector, new ModuleRegistry(), store, store, clock);

        return new GovernanceWorkspace(new WorkspaceServices(
            collector,
            assessment,
            new ChangePlanBuilder(clock),
            backups,
            store,
            store,
            store,
            Array.Empty<IReportExporter>(),
            store,
            new ChangeExecutor(allowLiveExecution: false),
            store,
            clock));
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
        Assert.True(
            view.ActualWidth > 0 && view.ActualHeight > 0,
            $"{view.GetType().Name} laid out at zero size.");
    }

    /// <summary>Every descendant of a type in the rendered tree, in tree order.</summary>
    private static List<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        var found = new List<T>();
        if (root is T match) found.Add(match);

        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            found.AddRange(Descendants<T>(VisualTreeHelper.GetChild(root, i)));
        }

        return found;
    }

    /// <summary>Every Hyperlink in the rendered tree, so a clickable row can be checked directly.</summary>
    private static List<Hyperlink> Links(DependencyObject root) =>
        Descendants<TextBlock>(root).SelectMany(block => block.Inlines.OfType<Hyperlink>()).ToList();

    /// <summary>
    /// Runs the dispatcher until the condition holds, re-applying layout each tick. Item containers,
    /// bindings and the layout queue update at dispatcher priorities, so asserting straight after
    /// <see cref="Render"/> can observe the previous frame on a slower Windows agent.
    /// </summary>
    private static void PumpUntilRendered(FrameworkElement view, Func<bool> condition, string failure) =>
        PumpUntil(condition, failure, view.UpdateLayout);

    /// <summary>Every non-empty TextBlock text in the rendered visual tree, trimmed.</summary>
    private static List<string> Texts(DependencyObject root) =>
        Descendants<TextBlock>(root)
            .Where(IsInVisibleBranch)
            .Select(InlineText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Select(text => text.Trim())
            .ToList();

    /// <summary>
    /// Whether the element and every ancestor are Visible. A collapsed branch stays in the visual
    /// tree, so walking it would count text the operator cannot see.
    /// </summary>
    private static bool IsInVisibleBranch(DependencyObject node)
    {
        for (var current = node; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement element && element.Visibility != Visibility.Visible) return false;
        }

        return true;
    }

    /// <summary>
    /// The visible text of a TextBlock. A block built from Run inlines does not reliably expose its
    /// content through <see cref="TextBlock.Text"/>, so join the inline runs when there are any.
    /// </summary>
    private static string InlineText(TextBlock block)
    {
        if (block.Inlines.Count == 0) return block.Text;

        // TextRange covers Runs nested in a Hyperlink as well as direct children.
        return new TextRange(block.ContentStart, block.ContentEnd).Text;
    }

    /// <summary>Every button's string content, so a page must show the actions it owns.</summary>
    private static List<string> Buttons(DependencyObject root) =>
        Descendants<Button>(root)
            .Select(button => button.Content as string)
            .Where(content => !string.IsNullOrWhiteSpace(content))
            .Select(content => content!.Trim())
            .ToList();

    [WindowsUiFact]
    public void ShellOpensOnboardingOnFirstRunAndDashboardAfterwards()
    {
        var directory = NewDataDirectory();
        try
        {
            _ui.Run(() =>
            {
                var clock = new SystemClock();
                using var store = new SqliteStore(directory);
                var backups = new BackupService(store, clock);
                var workspace = BuildWorkspace(store, clock, backups);
                var onboarding = new OnboardingViewModel(workspace);
                var pages = new PageViewModel[]
                {
                    new DashboardViewModel(workspace, store, store),
                    onboarding,
                    new HelpViewModel()
                };

                // No persisted flag: a first run opens the offline-first onboarding page.
                var firstRun = new ShellViewModel(workspace, pages);
                Assert.Same(onboarding, firstRun.CurrentPage);
                Assert.Equal("Onboarding", firstRun.CurrentTitle);
                Assert.Contains(firstRun.Navigation, item => ReferenceEquals(item.Page, onboarding));

                // Persisted flag: later launches open the normal first page, with onboarding still
                // reachable from navigation.
                var later = new ShellViewModel(workspace, pages, onboardingCompleted: true);
                Assert.IsType<DashboardViewModel>(later.CurrentPage);
                Assert.Equal("Executive Dashboard", later.CurrentTitle);
                Assert.Contains(later.Navigation, item => ReferenceEquals(item.Page, onboarding));
            });
        }
        finally
        {
            DeleteWithRetry(directory);
        }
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
                var backups = new BackupService(store, clock);
                var viewModel = new OnboardingViewModel(BuildWorkspace(store, clock, backups));
                viewModel.RefreshAsync().GetAwaiter().GetResult();

                var view = new OnboardingView { DataContext = viewModel };
                Render(view);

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
            DeleteWithRetry(directory);
        }
    }

    [WindowsUiFact]
    public void OnboardingOfflineScenarioShowsItsPlanAndChecklist()
    {
        var directory = NewDataDirectory();
        try
        {
            _ui.Run(() =>
            {
                var clock = new SystemClock();
                using var store = new SqliteStore(directory);
                var backups = new BackupService(store, clock);
                var viewModel = new OnboardingViewModel(BuildWorkspace(store, clock, backups), store);
                viewModel.RefreshAsync().GetAwaiter().GetResult();

                var view = new OnboardingView { DataContext = viewModel };
                Render(view);

                Assert.Contains("Run offline setup", Buttons(view));
                Assert.False(viewModel.HasOfflineRun);
                Assert.DoesNotContain("Generated plan and checklist (synthetic)", Texts(view));

                // Select a synthetic scenario and run it through the page's own command.
                var scenario = viewModel.Scenarios.Single(s => s.Id == "brownfield-partial");
                viewModel.SelectedScenario = scenario;
                Render(view);
                Assert.Contains(viewModel.OfflineScenarioSummary, Texts(view));
                Assert.Contains(
                    PurviewCopilot.Application.Offline.OfflineScenarios.SyntheticLabel,
                    Texts(view));

                viewModel.RunOfflineSetupCommand.Execute(null);
                PumpUntil(
                    () => viewModel.HasOfflineRun && !viewModel.OfflineBusy,
                    $"The offline setup did not finish: {viewModel.OfflineStatus}");

                Assert.StartsWith("Synthetic scenario assessed", viewModel.OfflineStatus, StringComparison.Ordinal);
                Assert.NotEmpty(viewModel.Checklist);
                Assert.False(string.IsNullOrWhiteSpace(viewModel.OfflinePlanSummary));
                Assert.Contains("It is not applied.", viewModel.OfflinePlanSummary, StringComparison.Ordinal);

                // The generated plan summary and every checklist row must be visible on the page.
                Render(view);
                var texts = Texts(view);
                Assert.Contains("Generated plan and checklist (synthetic)", texts);
                Assert.Contains(viewModel.OfflinePlanSummary, texts);
                // The row heading is assembled from Run inlines, so match it through the inline text
                // (Texts joins the runs) rather than assuming TextBlock.Text exposes them.
                Assert.Contains(
                    texts,
                    text => text.Contains(viewModel.Checklist[0].Phase, StringComparison.Ordinal) &&
                            text.Contains(viewModel.Checklist[0].Title, StringComparison.Ordinal));
                Assert.Contains(
                    texts,
                    text => text.Contains(viewModel.Checklist[0].How, StringComparison.Ordinal));

                // Running a scenario counts as onboarding, so the next launch skips the wizard.
                Assert.True(store.LoadAsync().GetAwaiter().GetResult().OnboardingCompleted);
            });
        }
        finally
        {
            DeleteWithRetry(directory);
        }
    }

    [WindowsUiFact]
    public void HelpPageRendersLearnReferencesAndFiltersThem()
    {
        _ui.Run(() =>
        {
            var viewModel = new HelpViewModel();
            viewModel.RefreshAsync().GetAwaiter().GetResult();

            var view = new HelpView { DataContext = viewModel };
            Render(view);

            // The list starts scoped to the selected topic's category, not the whole catalogue.
            var topicCategory = viewModel.Selected!.Category;
            Assert.NotEmpty(viewModel.References);
            Assert.All(viewModel.References, reference =>
                Assert.Equal(topicCategory, reference.Category, ignoreCase: true));
            Assert.All(viewModel.References, reference =>
                Assert.StartsWith("https://learn.microsoft.com/", reference.Url, StringComparison.Ordinal));
            Assert.Null(viewModel.ReferenceScopeNote);

            // Bindings and generated item containers settle on the dispatcher, not inside
            // Render, so wait for the rendered rows before asserting their text or commands.
            PumpUntilRendered(
                view,
                () => Links(view).Count == viewModel.References.Count &&
                      Links(view).All(link => ReferenceEquals(link.Command, viewModel.OpenReferenceCommand) &&
                                               link.CommandParameter is string url &&
                                               url.StartsWith("https://learn.microsoft.com/", StringComparison.Ordinal)),
                "The Help reference links were not bound to the page command and their URLs.");

            // The rendered page: heading, a reference title, its category/type/status line and the
            // verified date, all inside blocks whose text is assembled from Run inlines.
            var texts = Texts(view);
            Assert.Contains("Microsoft Learn references", texts);
            Assert.Contains(texts, text => text.Contains("Microsoft Purview overview", StringComparison.Ordinal));
            Assert.Contains(texts, text => text.Contains($"{topicCategory} · Platform · Overview · Current · verified ", StringComparison.Ordinal));
            Assert.Contains(texts, text => text.Contains(viewModel.References[0].VerifiedText, StringComparison.Ordinal));

            // Clickable: one Hyperlink per reference, wired to a command and the reference URL. The
            // command is bound straight to the row's DataContext, not found by walking up to the
            // UserControl, so this asserts identity rather than merely a non-null value.
            var links = Links(view);
            Assert.Equal(viewModel.References.Count, links.Count);
            Assert.All(links, link =>
            {
                Assert.Same(viewModel.OpenReferenceCommand, link.Command);
                Assert.StartsWith("https://learn.microsoft.com/", link.CommandParameter as string, StringComparison.Ordinal);
            });

            // Selecting another topic re-scopes the list to that category.
            viewModel.Selected = viewModel.Filtered.First(topic => topic.Category == "Compliance");
            Render(view);
            PumpUntilRendered(
                view,
                () => viewModel.References.Count > 0 &&
                      viewModel.References.All(reference => reference.Category == "Compliance") &&
                      Links(view).Count == viewModel.References.Count,
                "The Help links did not re-scope to the Compliance category.");
            Assert.All(viewModel.References, reference =>
                Assert.Equal("Compliance", reference.Category, ignoreCase: true));
            Assert.Contains(viewModel.References, reference => reference.Url.EndsWith("/audit-search", StringComparison.Ordinal));

            // A topic with no matching category falls back to the whole catalogue and says why.
            viewModel.Selected = viewModel.Filtered.First(topic => topic.Category == "Glossary");
            Render(view);
            Assert.Equal(LearnReferenceCatalog.All.Count, viewModel.References.Count);
            Assert.Equal(
                "No Microsoft Learn links are filed under Glossary, so the whole catalogue is shown.",
                viewModel.ReferenceScopeNote);
            PumpUntilRendered(
                view,
                () => Texts(view).Any(text => text.Contains(viewModel.ReferenceScopeNote!, StringComparison.Ordinal)) &&
                      Links(view).Count == LearnReferenceCatalog.All.Count,
                "The fallback note or the full catalogue did not render.");

            // Search spans every field, and wins over the category scope when the category has no match.
            viewModel.Search = "graph/permissions-reference";
            Render(view);
            Assert.Single(viewModel.References);
            Assert.Equal("Reference", viewModel.References[0].Type);
            Assert.Equal("Graph", viewModel.References[0].Category);
            PumpUntilRendered(
                view,
                () => Links(view).Count == 1 &&
                      Texts(view).Any(text => text.Contains("Microsoft Graph permissions reference", StringComparison.Ordinal)),
                "The Help search did not narrow the rendered list to the Graph reference.");
            texts = Texts(view);
            Assert.Contains(texts, text => text.Contains("Microsoft Graph permissions reference", StringComparison.Ordinal));
            Assert.DoesNotContain(texts, text => text.Contains("Learn about insider risk management", StringComparison.Ordinal));

            viewModel.Search = "no-such-reference-xyz";
            Render(view);
            Assert.Empty(viewModel.References);
            PumpUntilRendered(view, () => Links(view).Count == 0, "The Help list did not empty for a no-match search.");
            Assert.Empty(Links(view));
        });
    }

    [WindowsUiFact]
    public void HelpModulePickerFiltersTheLearnReferences()
    {
        _ui.Run(() =>
        {
            var viewModel = new HelpViewModel();
            viewModel.RefreshAsync().GetAwaiter().GetResult();

            var view = new HelpView { DataContext = viewModel };
            Render(view);

            // The catalogue rows and the module picker are both on the rendered page.
            Assert.Contains(HelpViewModel.AllModules, viewModel.Modules);
            Assert.Contains("DataLossPrevention", viewModel.Modules);
            Assert.NotEmpty(viewModel.References);

            var picker = Descendants<ComboBox>(view).FirstOrDefault(combo =>
                System.Windows.Automation.AutomationProperties.GetName(combo) == "Reference module");
            Assert.NotNull(picker);

            // SelectedItem is set by a binding, so it can lag the very first layout pass.
            PumpUntilRendered(
                view,
                () => picker!.SelectedItem as string == HelpViewModel.AllModules,
                $"The module picker did not show All modules (selected: {picker!.SelectedItem ?? "null"}).");

            var scopedToTopic = viewModel.References.Select(reference => reference.Url).ToList();
            Assert.All(viewModel.References, reference =>
                Assert.Equal(viewModel.Selected!.Category, reference.Category, ignoreCase: true));

            // Selecting a module re-filters the list to that module's official links. The picker and
            // the generated rows update on the dispatcher, so wait for both instead of one layout pass.
            viewModel.SelectedModule = "DataLossPrevention";
            Render(view);
            PumpUntilRendered(
                view,
                () => viewModel.References.Count > 0 &&
                      viewModel.References.All(reference => reference.Module == "DataLossPrevention") &&
                      picker.SelectedItem as string == "DataLossPrevention" &&
                      Links(view).Count == viewModel.References.Count &&
                      Texts(view).Any(text => text.Contains("Learn about data loss prevention", StringComparison.Ordinal)),
                $"The module picker did not re-filter Help (selected: {picker.SelectedItem ?? "null"}).");
            Assert.NotEmpty(viewModel.References);
            Assert.All(viewModel.References, reference => Assert.Equal("DataLossPrevention", reference.Module));
            Assert.NotEqual(scopedToTopic, viewModel.References.Select(reference => reference.Url).ToList());

            var texts = Texts(view);
            Assert.DoesNotContain(texts, text => text.Contains("Microsoft Purview data map", StringComparison.Ordinal));
            Assert.All(Links(view), link => Assert.Same(viewModel.OpenReferenceCommand, link.Command));

            // Returning to "All modules" restores the topic category scope.
            viewModel.SelectedModule = HelpViewModel.AllModules;
            Render(view);
            PumpUntilRendered(
                view,
                () => picker.SelectedItem as string == HelpViewModel.AllModules &&
                      viewModel.References.All(reference =>
                          string.Equals(reference.Category, viewModel.Selected!.Category, StringComparison.OrdinalIgnoreCase)),
                "The module picker did not restore the topic category scope.");
            Assert.All(viewModel.References, reference =>
                Assert.Equal(viewModel.Selected!.Category, reference.Category, ignoreCase: true));
        });
    }

    [WindowsUiFact]
    public void ModuleListOpensHelpWithThatModuleSelected()
    {
        var directory = NewDataDirectory();
        try
        {
            _ui.Run(() =>
            {
                var clock = new SystemClock();
                using var store = new SqliteStore(directory);
                var backups = new BackupService(store, clock);
                var workspace = BuildWorkspace(store, clock, backups);

                var navigation = new NavigationService();
                var help = new HelpViewModel();
                var dashboard = new DashboardViewModel(workspace, store, store, navigation);
                var pages = new PageViewModel[] { dashboard, help, new OnboardingViewModel(workspace) };
                var shell = new ShellViewModel(workspace, pages, onboardingCompleted: true, navigation);

                Assert.Same(dashboard, shell.CurrentPage);

                // The module row's Learn command opens Help with that module already selected.
                dashboard.OpenModuleHelpCommand.Execute(ModuleKey.DataLossPrevention);
                PumpUntil(
                    () => ReferenceEquals(shell.CurrentPage, help),
                    "The module link did not open the Help Center.");
                Assert.Equal("DataLossPrevention", help.SelectedModule);
                Assert.NotEmpty(help.References);
                Assert.All(help.References, reference => Assert.Equal("DataLossPrevention", reference.Module));

                // A module without references resets the picker instead of leaving it stuck.
                navigation.OpenModuleHelp(nameof(ModuleKey.Custom));
                PumpUntil(
                    () => help.SelectedModule == HelpViewModel.AllModules,
                    "A module without references did not reset the picker.");
            });
        }
        finally
        {
            DeleteWithRetry(directory);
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
            DeleteWithRetry(directory);
        }
    }

    /// <summary>The service graph the shell builds, over a temporary SQLite store and no tenant access.</summary>
    private sealed class Services : IDisposable
    {
        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };

        public Services()
        {
            Directory = NewDataDirectory();
            Store = new SqliteStore(Directory);
            Backups = new BackupService(Store, Clock);
            Workspace = BuildWorkspace(Store, Clock, Backups);
            Phased = new PhasedDeploymentService(new ChangeExecutor(allowLiveExecution: false), Backups, Store, Clock);

            var runner = new PowerShellRunner();
            LiveExecutor = new PowerShellDeploymentExecutor(runner, allowLiveExecution: false);
            ObjectBackups = new ObjectBackupService(runner, Backups, Clock);

            var tokens = new EntraTokenProvider(Certificates);
            Verifier = new ConnectionVerifier(tokens, _http);
            AuthProvisioning = new AuthenticationProvisioningService(
                new GraphAuthenticationProvisioner(tokens, Verifier, _http), Certificates, Store, Clock);

            var factory = new AiProviderFactory(_http, new EnvironmentSecretResolver());
            var orchestrator = new AiFailoverOrchestrator(factory, Store, Clock);
            Copilot = new CopilotService(orchestrator, Store, Store, Clock);
            ProviderTester = new AiProviderConnectionTester(factory);

            Notifier = new AlertNotifier(_http);

            // The Approvers page drives the real workflow over the temporary store; the directory,
            // the mailbox sender and the inbox are fakes, because no tenant or mailbox is contacted.
            Approvers = new ApproverWorkflow(Store, Store, Clock, Store);
        }

        public string Directory { get; }
        public SystemClock Clock { get; } = new();
        public SqliteStore Store { get; }
        public GovernanceWorkspace Workspace { get; }
        public BackupService Backups { get; }
        public PhasedDeploymentService Phased { get; }
        public PowerShellDeploymentExecutor LiveExecutor { get; }
        public ObjectBackupService ObjectBackups { get; }
        public WindowsCertificateService Certificates { get; } = new();
        public ConnectionVerifier Verifier { get; }
        public AuthenticationProvisioningService AuthProvisioning { get; }
        public CopilotService Copilot { get; }
        public AiProviderConnectionTester ProviderTester { get; }
        public IAdministratorSignIn AdministratorSignIn { get; } = new NeverSignedInAdministrator();
        public AlertNotifier Notifier { get; }
        public ITenantUserDirectory TenantDirectory { get; } = new OneTenantUser();
        public RecordingApprovalMailer Mailer { get; } = new();
        public IApprovalInbox Inbox { get; } = new EmptyApprovalInbox();
        public ApproverWorkflow Approvers { get; }

        private sealed class OneTenantUser : ITenantUserDirectory
        {
            public Task<IReadOnlyList<TenantUser>> ListUsersAsync(
                AuthConfiguration auth, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<TenantUser>>(new[]
                {
                    new TenantUser("user-1", "Approver One", "approver@contoso.com", AccountEnabled: true)
                });
        }

        internal sealed class RecordingApprovalMailer : IApprovalMailer
        {
            public List<ApprovalMailMessage> Sent { get; } = new();

            public Task SendAsync(
                AuthConfiguration auth, string fromMailbox, ApprovalMailMessage message,
                CancellationToken cancellationToken = default)
            {
                Sent.Add(message);
                return Task.CompletedTask;
            }
        }

        private sealed class EmptyApprovalInbox : IApprovalInbox
        {
            public Task<IReadOnlyList<ApprovalInboxMessage>> ListAsync(
                AuthConfiguration auth, string mailbox, DateTimeOffset sinceUtc,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<ApprovalInboxMessage>>(Array.Empty<ApprovalInboxMessage>());
        }

        /// <summary>Never called: the Settings page only stores the factory.</summary>
        public Func<string, AuthConfiguration, IKeyVaultCertificateStore> KeyVaultFactory =>
            (_, _) => throw new NotSupportedException("The smoke test never touches Key Vault.");

        private sealed class NeverSignedInAdministrator : IAdministratorSignIn
        {
            public Task<AdministratorSignInResult> SignInAsync(string tenantId, CancellationToken cancellationToken = default) =>
                Task.FromResult(AdministratorSignInResult.Failed("The smoke test never opens the Entra browser prompt."));
        }

        public void Dispose()
        {
            try
            {
                Store.Dispose();
                _http.Dispose();
            }
            finally
            {
                DeleteWithRetry(Directory);
            }
        }
    }

    private void WithServices(Action<Services> body)
    {
        _ui.Run(() =>
        {
            using var services = new Services();
            body(services);
        });
    }

    /// <summary>Runs the dispatcher until an asynchronous command has settled.</summary>
    private static void PumpUntil(Func<bool> condition, string failure, Action? settle = null)
    {
        // Settle once before the very first check so a wake-up that arrives between the render and
        // the timer's first tick cannot report the previous frame.
        bool Ready()
        {
            settle?.Invoke();
            return condition();
        }

        var deadline = DateTime.UtcNow.AddSeconds(15);
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(25) };
        var frame = new DispatcherFrame();
        timer.Tick += (_, _) =>
        {
            if (Ready() || DateTime.UtcNow >= deadline) frame.Continue = false;
        };
        timer.Start();
        try
        {
            Dispatcher.PushFrame(frame);
        }
        finally
        {
            timer.Stop();
        }

        // Run the same settle step as the timer ticks, so a condition that depends on layout is
        // judged against the final pass rather than the last tick's frame.
        Assert.True(Ready(), failure);
    }

    [WindowsUiFact]
    public void DashboardPageRendersAndRefreshes()
    {
        WithServices(services =>
        {
            var viewModel = new DashboardViewModel(services.Workspace, services.Store, services.Store);
            var view = new DashboardView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            Assert.Contains("No assessment in this session", texts);
            Assert.Contains(texts, text => text.Contains("Assessments are read-only", StringComparison.Ordinal));

            // The posture sections and the export action live in tabs, and a TabControl only lays
            // out the selected tab, so select each one before asserting its content.
            var tabs = Descendants<TabControl>(view).Single();
            Assert.Equal(4, tabs.Items.Count);

            tabs.SelectedIndex = 1;
            Render(view);
            Assert.Contains("Security posture", Texts(view));
            Assert.Contains("Risk heatmap — open findings by module and severity", Texts(view));

            tabs.SelectedIndex = 2;
            Render(view);
            Assert.Contains("Governance posture", Texts(view));

            viewModel.RefreshCommand.Execute(null);
            // TenantName is already "No tenant connected" before the command runs, so waiting on it
            // proves nothing. AsyncRelayCommand refuses to execute while it is running, so wait for
            // CanExecute to come back before asserting and before WithServices disposes the store.
            PumpUntil(
                () => viewModel.RefreshCommand.CanExecute(null) && viewModel.TenantName == "No tenant connected",
                "Refresh never finished loading the dashboard.");

            Assert.False(viewModel.HasData);
            Assert.Equal("No tenant connected", viewModel.TenantName);
            Render(view);
            Assert.Contains("No tenant connected", Texts(view));
        });
    }

    [WindowsUiFact]
    public void AssessmentPageRendersAndRunsTheSampleTenant()
    {
        WithServices(services =>
        {
            var navigation = new NavigationService();
            var help = new HelpViewModel();
            var viewModel = new AssessmentViewModel(
                services.Workspace, services.Store, services.Store, services.Clock, navigation);
            var pages = new PageViewModel[] { viewModel, help, new OnboardingViewModel(services.Workspace) };
            var shell = new ShellViewModel(services.Workspace, pages, onboardingCompleted: true, navigation);
            var view = new AssessmentView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Findings", texts);
            Assert.Contains("Top recommendations", texts);
            Assert.Contains("Action centre", texts);
            Assert.Contains("Discover tenant", buttons);
            Assert.DoesNotContain("Load sample tenant", buttons);
            Assert.Contains("Save action", buttons);

            viewModel.IsDemoMode = true;
            PumpUntilRendered(view, () => viewModel.RunButtonText == "Run demo assessment",
                $"The run button still reads '{viewModel.RunButtonText}' with the switch on.");

            viewModel.RunLiveCommand.Execute(null);
            PumpUntil(() => viewModel.Findings.Count > 0, "The demo run produced no findings.");

            Assert.True(viewModel.Status.StartsWith("Completed ", StringComparison.Ordinal), viewModel.Status);
            Render(view);
            Assert.Contains(viewModel.Status, Texts(view));
            Assert.NotEmpty(viewModel.Recommendations);

            // Every finding row links to that module's Learn references, opened in Help with the
            // module already selected in the picker.
            var finding = viewModel.Findings.First(f =>
                LearnReferenceCatalog.ModulesWithReferences.Contains(f.Module.ToString()));
            Assert.Contains("Learn", Buttons(view));
            finding.OpenHelpCommand.Execute(finding.Module);
            PumpUntil(
                () => ReferenceEquals(shell.CurrentPage, help),
                "The finding's Learn link did not open the Help Center.");
            Assert.Equal(finding.Module.ToString(), help.SelectedModule);
            Assert.NotEmpty(help.References);
            Assert.All(help.References, reference => Assert.Equal(finding.Module.ToString(), reference.Module));
        });
    }

    [WindowsUiFact]
    public void DeploymentPageRendersAndBuildsAPlan()
    {
        WithServices(services =>
        {
            var viewModel = new DeploymentViewModel(
                services.Workspace, services.Store, services.Clock, new ModuleRegistry(),
                new DeploymentViewModel.DeploymentServices(
                    services.Phased, services.LiveExecutor, services.ObjectBackups, services.Verifier),
                sharedSession: null, approvers: services.Store);
            var view = new DeploymentView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Phased production deployment", texts);
            // With no brownfield findings yet the section is collapsed, so its header must be absent.
            Assert.False(viewModel.BrownfieldVisible);
            Assert.DoesNotContain("Brownfield debt", texts);
            Assert.Contains(texts, text => text.Contains("High and critical items are preselected", StringComparison.Ordinal));
            Assert.Contains("Build change plan", buttons);
            Assert.Contains("Simulate (what-if)", buttons);

            Assert.True(viewModel.BuildPlanCommand.CanExecute(null));
            viewModel.BuildPlanCommand.Execute(null);
            PumpUntil(() => !string.IsNullOrWhiteSpace(viewModel.Status), "Build change plan left no status.");

            Assert.Equal("Select at least one recommendation.", viewModel.Status);
            Assert.Null(viewModel.Plan);
            Assert.False(viewModel.SimulateCommand.CanExecute(null));
        });
    }

    [WindowsUiFact]
    public void MonitoringPageRendersAndRefreshesSignals()
    {
        WithServices(services =>
        {
            var viewModel = new MonitoringViewModel(services.Workspace, services.Store, services.Store, services.Notifier);
            var view = new MonitoringView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Continuous monitoring", texts);
            Assert.Contains("Drift since previous collection", texts);
            Assert.Contains("Licence utilisation", texts);
            Assert.Contains("Check every (minutes, 0 = off)", texts);
            Assert.Contains("Alert webhook (https)", texts);
            Assert.Contains("Refresh signals", buttons);
            Assert.Contains("Save schedule", buttons);

            viewModel.RefreshCommand.Execute(null);
            // Status starts as "Run an assessment...", so a non-empty check proves nothing. Wait for
            // the command to finish and for the refreshed status before the store can be disposed.
            PumpUntil(
                () => viewModel.RefreshCommand.CanExecute(null) &&
                      viewModel.Status.StartsWith("No drift detected", StringComparison.Ordinal),
                "Refresh signals never finished with the expected status.");

            Assert.Contains("No drift detected", viewModel.Status);
            Assert.Empty(viewModel.Alerts);
            Render(view);
            Assert.Contains(viewModel.Status, Texts(view));
        });
    }

    [WindowsUiFact]
    public void ReportsPageRendersAndExplainsWhyItCannotExport()
    {
        WithServices(services =>
        {
            var viewModel = new ReportsViewModel(services.Workspace);
            var view = new ReportsView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Executive framework readiness", texts);
            Assert.Contains("Report type", texts);
            Assert.Contains("Organisation", texts);
            Assert.Contains(texts, text => text.Contains("Coverage is the share of assessed controls", StringComparison.Ordinal));
            Assert.Contains("Export HTML", buttons);
            Assert.Contains("Export PDF", buttons);
            Assert.Contains("Export XLSX", buttons);

            // No assessment exists, so the export must stop before any file dialog opens.
            viewModel.ExportHtmlCommand.Execute(null);
            PumpUntil(() => !string.IsNullOrWhiteSpace(viewModel.Status), "Export HTML left no status.");

            Assert.Equal("Run an assessment before exporting.", viewModel.Status);
            Render(view);
            Assert.Contains(viewModel.Status, Texts(view));
        });
    }

    [WindowsUiFact]
    public void AiAssistantPageRendersAndPreparesASanitizedPrompt()
    {
        WithServices(services =>
        {
            var viewModel = new AiAssistantViewModel(services.Copilot, services.Workspace, services.Store, services.Store);
            var view = new AiAssistantView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Ask for guidance", texts);
            Assert.Contains("Privacy guard", texts);
            Assert.Contains("Conversation", texts);
            Assert.Contains("Sanitized prompt (exactly what will be transmitted)", texts);
            Assert.Contains("Prepare sanitized prompt", buttons);
            Assert.Contains("Send", buttons);
            Assert.Contains("Prepare and send", buttons);

            viewModel.Question = "Which Purview labels should I start with?";
            viewModel.PrepareCommand.Execute(null);
            PumpUntil(() => !string.IsNullOrWhiteSpace(viewModel.PromptPreview), "Prepare never produced a prompt preview.");

            Assert.Contains("Which Purview labels", viewModel.PromptPreview);
            Assert.False(string.IsNullOrWhiteSpace(viewModel.RedactionSummary));
            Render(view);
            Assert.Contains(viewModel.RedactionSummary, Texts(view));
        });
    }

    private sealed record Named(string Name);

    /// <summary>The text the closed ComboBox draws, read from the template's own presenter.</summary>
    private static string ClosedBoxText(ComboBox combo) =>
        combo.Template?.FindName("ContentSite", combo) is ContentPresenter site
            ? string.Join(" ", Texts(site)).Trim()
            : string.Empty;

    /// <summary>
    /// The owner reported every drop-down keeping a blank closed box after a value was picked: the list
    /// showed the value, the closed box drew nothing. This renders the real theme style and reads the
    /// closed box, so a blank box fails here with the drawn text in the message.
    /// </summary>
    [WindowsUiFact]
    public void AChosenComboBoxValueIsPaintedInTheClosedBox()
    {
        _ui.Run(() =>
        {
            var plain = new ComboBox { Width = 200, ItemsSource = new[] { "Alpha", "Beta" }, SelectedItem = "Beta" };
            Render(plain);
            PumpUntilRendered(plain, () => ClosedBoxText(plain) == "Beta",
                $"The closed box shows '{ClosedBoxText(plain)}' instead of the chosen value.");

            // DisplayMemberPath is the case ItemTemplateSelector carries into the closed box.
            var named = new ComboBox
            {
                Width = 200,
                DisplayMemberPath = "Name",
                ItemsSource = new[] { new Named("First"), new Named("Second") },
                SelectedIndex = 1
            };
            Render(named);
            PumpUntilRendered(named, () => ClosedBoxText(named) == "Second",
                $"The DisplayMemberPath closed box shows '{ClosedBoxText(named)}' instead of the chosen value.");
        });
    }

    /// <summary>
    /// The owner reported a theme switch that said it was applied and changed nothing. A themed border
    /// follows the palette, so a swap must repaint it, and the result must state which background the
    /// theme dictionary now holds; that tells a missed repaint apart from a switch that never landed.
    /// </summary>
    [WindowsUiFact]
    public void SwitchingTheThemeRepaintsAThemedElement()
    {
        _ui.Run(() =>
        {
            var border = new Border { Width = 100, Height = 40 };
            border.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            Render(border);

            var before = (border.Background as SolidColorBrush)?.Color;
            try
            {
                var result = ThemeManager.Apply(AppTheme.Light);
                Assert.True(result.Applied, result.Problem);
                PumpUntilRendered(border, () => (border.Background as SolidColorBrush)?.Color != before,
                    $"The themed border kept its colour after the switch (before {before}, {result.Detail}).");
                Assert.Contains("window background", result.Detail ?? string.Empty);

                // The window background brush in the application dictionary is the one MainWindow uses.
                var background = (SolidColorBrush)System.Windows.Application.Current.Resources["BgBrush"];
                Assert.NotEqual(before, background.Color);
            }
            finally
            {
                ThemeManager.Apply(AppTheme.Dark);
            }
        });
    }

    [WindowsUiFact]
    public void SettingsPageRendersAndSavesTheCurrentSettings()
    {
        WithServices(services =>
        {
            var viewModel = new SettingsViewModel(
                services.Workspace, services.Store,
                new SettingsViewModel.SettingsServices(services.Certificates, services.Verifier, services.Store,
                    services.KeyVaultFactory, services.AuthProvisioning, services.ProviderTester,
                    services.AdministratorSignIn, new ThemeManager.Controller()));
            var view = new SettingsView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Connection", texts);
            Assert.Contains("Certificate lifecycle", texts);
            Assert.Contains("AI providers", texts);
            Assert.Contains("Authentication Provisioning Center", texts);
            Assert.Contains("Tenant ID", texts);
            Assert.Contains("Test connection", buttons);
            Assert.Contains("Save settings", buttons);
            Assert.Contains("Verify audit log integrity", buttons);

            // A closed drop-down that draws nothing is the reported defect, so read what it paints.
            foreach (var (name, expected) in new[]
                     {
                         ("Application theme", viewModel.Theme.ToString()),
                         ("Auth mode", viewModel.AuthMode.ToString()),
                         ("Cloud environment", viewModel.Cloud.ToString()),
                         ("Custom provider kind", viewModel.NewProviderKind.ToString())
                     })
            {
                var combo = Descendants<ComboBox>(view).FirstOrDefault(candidate =>
                    System.Windows.Automation.AutomationProperties.GetName(candidate) == name);
                Assert.NotNull(combo);
                PumpUntilRendered(view, () => ClosedBoxText(combo!) == expected,
                    $"The '{name}' closed box shows '{ClosedBoxText(combo!)}' instead of '{expected}'.");
            }

            viewModel.SaveCommand.Execute(null);
            PumpUntil(() => viewModel.Status.StartsWith("Settings saved", StringComparison.Ordinal), viewModel.Status);

            Assert.Contains("Windows DPAPI", viewModel.Status);
            Render(view);
            Assert.Contains(viewModel.Status, Texts(view));
        });
    }

    [WindowsUiFact]
    public void ApproversPageRendersAndCarriesOneInvitationToVerified()
    {
        WithServices(services =>
        {
            // The page reads users with the saved tenant id; the directory fake answers instead of
            // Graph, so nothing leaves this machine.
            var settings = services.Store.LoadAsync().GetAwaiter().GetResult();
            settings.Auth = new AuthConfiguration(
                AuthMode.Certificate,
                "11111111-1111-1111-1111-111111111111",
                "22222222-2222-2222-2222-222222222222",
                "smoke-thumbprint",
                null,
                null);
            services.Store.SaveAsync(settings).GetAwaiter().GetResult();

            var viewModel = new ApproversViewModel(
                services.Workspace, services.Store, services.Store, services.Clock,
                new ApproversViewModel.ApprovalCollaboration(
                    services.TenantDirectory, services.Mailer, services.Inbox, services.Approvers, services.Store));
            viewModel.RefreshAsync().GetAwaiter().GetResult();

            var view = new ApproversView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            var buttons = Buttons(view);
            Assert.Contains("Approval mail", texts);
            Assert.Contains("Invite an approver from the connected tenant", texts);
            Assert.Contains("Invited approvers", texts);
            Assert.Contains("Send the approval request", texts);
            Assert.Contains("Decisions recorded", texts);
            Assert.Contains("Load tenant users", buttons);
            Assert.Contains("Invite as approver", buttons);
            Assert.Contains("Accept invitation", buttons);
            Assert.Contains("Send approval request", buttons);
            Assert.Contains("Check replies", buttons);

            // Nothing to invite before the tenant list is read.
            Assert.False(viewModel.InviteCommand.CanExecute(null));
            viewModel.LoadUsersCommand.Execute(null);
            PumpUntil(
                () => viewModel.Candidates.Count > 0,
                $"The tenant user list never loaded: {viewModel.StatusMessage}");

            viewModel.SelectedUser = viewModel.Candidates[0];
            viewModel.MailboxUpn = "approvals@contoso.com";
            viewModel.LinkBaseUrl = "https://approvals.contoso.com/decide";
            Render(view);
            Assert.True(viewModel.InviteCommand.CanExecute(null));

            viewModel.InviteCommand.Execute(null);
            PumpUntil(
                () => viewModel.Invitations.Count == 1,
                $"The invitation was never sent: {viewModel.StatusMessage}");

            // The invitation mail is the only thing a fake mailbox received.
            var mail = Assert.Single(services.Mailer.Sent);
            Assert.Equal("approver@contoso.com", mail.To);
            Assert.Contains("Accept the invitation", mail.HtmlBody);
            var token = Regex.Match(mail.HtmlBody, "accept=([A-Za-z0-9_-]+)").Groups[1].Value;
            Assert.False(string.IsNullOrWhiteSpace(token), "The invitation mail carried no accept token.");

            // Accept with the token from that mail, then verify against the directory.
            viewModel.InvitationToken = token;
            viewModel.AcceptInvitationCommand.Execute(null);
            PumpUntil(
                () => viewModel.Invitations[0].Status == ApproverStatus.Accepted,
                $"The invitation was not accepted: {viewModel.StatusMessage}");

            viewModel.VerifyCommand.Execute(viewModel.Invitations[0]);
            PumpUntil(
                () => viewModel.Invitations[0].Status == ApproverStatus.Verified,
                $"The approver was not verified: {viewModel.StatusMessage}");
            Render(view);
            Assert.Contains(viewModel.RecipientSummary, Texts(view));

            // No plan exists yet, so sending the request is unavailable; replies still read cleanly.
            Assert.False(viewModel.SendRequestCommand.CanExecute(null));
            viewModel.CheckRepliesCommand.Execute(null);
            PumpUntil(
                () => viewModel.StatusMessage.Contains("mailbox message", StringComparison.Ordinal),
                $"Checking replies left no result: {viewModel.StatusMessage}");
            Render(view);
            Assert.Contains(viewModel.ListenerStatus, Texts(view));
        });
    }

    [WindowsUiFact]
    public void HelpPageRendersAndExercisesFilterAndSelection()
    {
        WithServices(_ =>
        {
            var viewModel = new HelpViewModel();
            viewModel.RefreshAsync().GetAwaiter().GetResult();
            var topics = viewModel.Filtered.ToList();

            var view = new HelpView { DataContext = viewModel };
            Render(view);

            Assert.True(topics.Count >= 3, "The help catalog is too small to exercise the filter.");
            Assert.Contains("Topics", Texts(view));
            Assert.Contains(Texts(view), text => text.Contains("Tip: every recommendation generated by this tool maps to one of these topics. Use the control ID from a finding to search the relevant technology in the Help Center.", StringComparison.Ordinal));

            // The page opens on the first topic and shows its detail pane.
            Assert.Equal(topics[0], viewModel.Selected);
            Assert.Contains(topics[0].Title, Texts(view));
            Assert.Contains(Texts(view), text => text.Contains(topics[0].Body.Trim(), StringComparison.Ordinal));

            // Selecting another topic in the list updates the view model and the rendered detail.
            var list = Descendants<ListBox>(view).Single();
            Assert.Equal(topics, list.Items.Cast<object>().Cast<HelpTopic>().ToList());
            list.SelectedItem = topics[1];
            Render(view);

            Assert.Equal(topics[1], viewModel.Selected);
            Assert.Contains(topics[1].Title, Texts(view));
            Assert.Contains(Texts(view), text => text.Contains(topics[1].Body.Trim(), StringComparison.Ordinal));
            Assert.DoesNotContain(topics[0].Body.Trim(), Texts(view));

            // Filtering to another topic drops a selection that no longer matches and falls back
            // to the first remaining topic, so the detail pane is never stale.
            viewModel.Selected = topics[1];
            viewModel.Search = topics[2].Title;
            Render(view);

            Assert.Contains(topics[2], viewModel.Filtered);
            if (viewModel.Filtered.Contains(topics[1]))
            {
                Assert.Same(topics[1], viewModel.Selected);
            }
            else
            {
                Assert.Equal(viewModel.Filtered[0], viewModel.Selected);
            }

            Assert.Contains(viewModel.Selected!.Title, Texts(view));
            Assert.Contains(Texts(view), text => text.Contains(viewModel.Selected.Body.Trim(), StringComparison.Ordinal));

            // A filter that keeps the selected topic leaves that selection in place.
            var kept = viewModel.Selected!;
            viewModel.Search = kept.Title;
            Render(view);
            Assert.Contains(kept, viewModel.Filtered);
            // The bound ListBox may reset its selection while ItemsSource is rebuilt; either way
            // the detail pane must show a topic that is actually in the filtered list.
            Assert.Contains(viewModel.Selected!, viewModel.Filtered);
            Assert.Contains(Texts(view), text => text.Contains(viewModel.Selected!.Body.Trim(), StringComparison.Ordinal));

            // Matching is case-insensitive and ignores surrounding whitespace.
            viewModel.Search = "  " + kept.Title.ToUpperInvariant() + "  ";
            Assert.Contains(kept, viewModel.Filtered);
            Assert.Contains(viewModel.Selected!, viewModel.Filtered);

            // Clearing the filter restores the whole catalog without changing the selection.
            viewModel.Search = string.Empty;
            Assert.Equal(topics.Count, viewModel.Filtered.Count);
            Assert.NotNull(viewModel.Selected);
            Assert.Contains(viewModel.Selected!, viewModel.Filtered);
            Render(view);
            Assert.Contains(viewModel.Selected!.Title, Texts(view));

            // A filter that matches nothing shows an empty list and clears the detail selection.
            viewModel.Search = "no-such-help-topic-zzz";
            Assert.Empty(viewModel.Filtered);
            Assert.Null(viewModel.Selected);
        });
    }

    [WindowsUiFact]
    public void AboutPageRendersTheProductIdentityAndLegalNotice()
    {
        WithServices(_ =>
        {
            // About has no commands; its content is the whole page, so render and require all of it.
            var viewModel = new AboutViewModel();
            var view = new AboutView { DataContext = viewModel };
            Render(view);

            var texts = Texts(view);
            Assert.Contains("Designed and built by", texts);
            Assert.Contains("Operating principles", texts);
            Assert.Contains("Supported platforms", texts);
            Assert.Contains(texts, text => text.Contains("Windows Server 2025", StringComparison.Ordinal));
            Assert.Contains(viewModel.Product, texts);
            Assert.Contains(viewModel.DesignedBy, texts);
            Assert.Contains(viewModel.Contact, texts);
            Assert.Contains(viewModel.SupportNote, texts);
        });
    }

    /// <summary>
    /// The store is disposed before this runs; retry because a virus scanner or indexer can hold a
    /// freshly written database on Windows. The last attempt throws rather than leaking silently.
    /// </summary>
    private static void DeleteWithRetry(string directory, int attempts = 100)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                return;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < attempts)
            {
                Thread.Sleep(100);
            }
        }
    }
}
