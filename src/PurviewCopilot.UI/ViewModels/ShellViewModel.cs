using System.Collections.ObjectModel;
using System.Windows.Input;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class ShellViewModel : ObservableObject, IDisposable
{
    private readonly GovernanceWorkspace _workspace;
    private PageViewModel _currentPage;
    private string _statusMessage = "Ready. No tenant connected.";

    public ShellViewModel(
        GovernanceWorkspace workspace,
        IEnumerable<PageViewModel> pages,
        bool onboardingCompleted = false,
        NavigationService? navigation = null)
    {
        _workspace = workspace;
        var list = pages.ToList();
        Navigation = new ObservableCollection<NavigationItem>(list.Select(p => new NavigationItem(p.Title, GlyphFor(p), p)));
        // First run only: open the offline-first onboarding page. Once the operator has finished
        // onboarding or run an offline scenario, the persisted flag sends later launches to the
        // normal first page.
        _currentPage = onboardingCompleted
            ? list.First()
            : list.OfType<OnboardingViewModel>().FirstOrDefault() ?? list.First();
        NavigateCommand = new AsyncRelayCommand(async parameter =>
        {
            if (parameter is NavigationItem item)
            {
                await NavigateAsync(item.Page).ConfigureAwait(true);
            }
        });

        if (navigation is not null)
        {
            navigation.ModuleHelpRequested += module => _ = ShowModuleHelpAsync(module);
        }
    }

    /// <summary>
    /// Opens the Help Center with the requested module already selected in the Learn reference
    /// picker, so a module's links are one click away from the module itself. A failed page
    /// refresh is reported on the shell instead of being dropped with this task.
    /// </summary>
    /// <summary>
    /// Releases the page tokens. The pages live as long as the shell, so this runs when the window
    /// closes; a page that holds a timer or a cancellation source disposes it here.
    /// </summary>
    public void Dispose()
    {
        foreach (var page in Navigation.Select(item => item.Page).OfType<IDisposable>())
        {
            page.Dispose();
        }
    }

    public async Task ShowModuleHelpAsync(string? module)
    {
        try
        {
            var help = Navigation.Select(item => item.Page).OfType<HelpViewModel>().FirstOrDefault();
            if (help is null) return;

            help.ShowModule(module);
            await NavigateAsync(help).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Help could not be opened: {ex.Message}";
        }
    }

    public ObservableCollection<NavigationItem> Navigation { get; }

    public PageViewModel CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                Raise(nameof(CurrentTitle));
                Raise(nameof(CurrentSubtitle));
            }
        }
    }

    public string CurrentTitle => CurrentPage.Title;
    public string CurrentSubtitle => CurrentPage.Subtitle;

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public string TenantLabel =>
        _workspace.Tenant is null ? "No tenant connected" : _workspace.Tenant.TenantName;

    public string ScoreLabel =>
        _workspace.Assessment is null ? "Not assessed" : $"{_workspace.Assessment.Scores.Overall:0.#} / 100";

    public string AiModeLabel { get; set; } = "Cloud AI: review required";

    public ICommand NavigateCommand { get; }

    public async Task InitializeAsync()
    {
        await CurrentPage.RefreshAsync().ConfigureAwait(true);
        Raise(nameof(TenantLabel));
        Raise(nameof(ScoreLabel));
    }

    public async Task NavigateAsync(PageViewModel page)
    {
        CurrentPage = page;
        await page.RefreshAsync().ConfigureAwait(true);
        Raise(nameof(TenantLabel));
        Raise(nameof(ScoreLabel));
    }

    public void NotifyStateChanged()
    {
        Raise(nameof(TenantLabel));
        Raise(nameof(ScoreLabel));
    }

    private static string GlyphFor(PageViewModel page) => page switch
    {
        DashboardViewModel => "\uE80F",
        AssessmentViewModel => "\uE9D9",
        DeploymentViewModel => "\uE8B7",
        MonitoringViewModel => "\uE9D2",
        AuditInsightsViewModel => "\uE7C3",
        ReportsViewModel => "\uE9F9",
        AiAssistantViewModel => "\uE99A",
        ApproversViewModel => "\uE8FB",
        SettingsViewModel => "\uE713",
        OnboardingViewModel => "\uE82D",
        HelpViewModel => "\uE897",
        _ => "\uE946"
    };
}
