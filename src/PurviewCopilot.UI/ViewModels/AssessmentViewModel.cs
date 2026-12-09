using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Collaboration;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

public sealed class ActionRow
{
    public ActionRow(Finding finding, FindingAction? action)
    {
        Finding = finding;
        Action = action;
    }

    public Finding Finding { get; }
    public FindingAction? Action { get; }
    public string FindingId => Finding.Id;
    public string Title => Finding.Title;
    public string Module => Finding.Module.ToString();
    public string Severity => Finding.Severity.ToString();
    public string OwnerText => string.IsNullOrWhiteSpace(Action?.Owner) ? "Unassigned" : Action!.Owner;
    public string StatusText => Action?.Status.ToString() ?? nameof(ActionStatus.Open);
    public string DueText => Action?.DueUtc is { } due ? due.ToString("yyyy-MM-dd") : "—";
}

/// <summary>
/// One rendered finding row. It carries its own help command so the Learn button binds through
/// its DataContext instead of searching for a UserControl ancestor in the visual tree.
/// </summary>
public sealed record FindingRow(Finding Finding, ICommand OpenHelpCommand)
{
    public string Id => Finding.Id;
    public string Title => Finding.Title;
    public string Module => Finding.Module.ToString();
    public string Status => Finding.Status.ToString();
    public string Severity => Finding.Severity.ToString();
    public string Evidence => Finding.Evidence;
    public string? Remediation => Finding.Remediation;
}

public sealed class AssessmentViewModel : PageViewModel
{
    private readonly GovernanceWorkspace _workspace;
    private readonly ISettingsStore _settings;
    private readonly IFindingActionStore _actions;
    private readonly IClock _clock;
    private readonly NavigationService? _navigation;
    private readonly ISharedSession? _sharedSession;
    private string _status = "Not started.";
    private string _sharedStatus = "Not published to a shared service.";
    private string _search = string.Empty;
    private ActionRow? _selectedActionRow;
    private string _actionOwner = string.Empty;
    private string _actionDueText = string.Empty;
    private string _actionNotes = string.Empty;
    private ActionStatus _actionStatus = ActionStatus.Open;
    private string _actionStatusMessage = "Run an assessment to populate the action centre.";
    private bool _busy;
    private bool _showOnlyGaps = true;
    private bool _isDemoMode;

    public AssessmentViewModel(
        GovernanceWorkspace workspace,
        ISettingsStore settings,
        IFindingActionStore actions,
        IClock clock,
        NavigationService? navigation = null,
        ISharedSession? sharedSession = null)
    {
        _workspace = workspace;
        _settings = settings;
        _actions = actions;
        _clock = clock;
        _navigation = navigation;
        _sharedSession = sharedSession;

        RunLiveCommand = new AsyncRelayCommand(() => RunAsync(IsDemoMode), () => !Busy);
        RunSampleCommand = new AsyncRelayCommand(() => RunAsync(true), () => !Busy);
        SaveActionCommand = new AsyncRelayCommand(SaveActionAsync);
        OpenModuleHelpCommand = new RelayCommand(OpenModuleHelp);
        PublishSharedCommand = new AsyncRelayCommand(PublishSharedAsync, () => !Busy && SharedEnabled);
    }

    /// <summary>Opens the Help Center with the finding's module Learn links preselected.</summary>
    private void OpenModuleHelp(object? parameter)
    {
        var module = parameter switch
        {
            ModuleKey key => key.ToString(),
            string name when !string.IsNullOrWhiteSpace(name) => name,
            _ => null
        };

        if (module is not null) _navigation?.OpenModuleHelp(module);
    }

    public override string Title => "Assessment";
    public override string Subtitle => "Evidence-based discovery across Purview, Microsoft 365, Entra and security posture.";

    public ObservableCollection<FindingRow> Findings { get; } = new();
    public ObservableCollection<Recommendation> Recommendations { get; } = new();
    public ObservableCollection<ActionRow> ActionRows { get; } = new();
    public IReadOnlyList<ActionStatus> ActionStatuses { get; } = Enum.GetValues<ActionStatus>();

    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public bool SharedEnabled => _sharedSession is not null;
    public string SharedStatus { get => _sharedStatus; private set => SetProperty(ref _sharedStatus, value); }
    public bool Busy { get => _busy; private set => SetProperty(ref _busy, value); }
    public bool ShowOnlyGaps { get => _showOnlyGaps; set { if (SetProperty(ref _showOnlyGaps, value)) ApplyFilter(); } }

    /// <summary>
    /// One switch for the data source. On, the run uses the built-in sample tenant and never contacts
    /// a tenant; off, it reads the connected tenant. The choice is saved in settings.
    /// </summary>
    public bool IsDemoMode
    {
        get => _isDemoMode;
        set
        {
            if (!SetProperty(ref _isDemoMode, value)) return;

            Raise(nameof(DataSourceText));
            Raise(nameof(RunButtonText));
            _ = SaveDemoModeAsync(value);
        }
    }

    public string DataSourceText => IsDemoMode
        ? "Demo data: the built-in sample tenant. No tenant is contacted."
        : "Live tenant: the run reads the tenant saved in Settings.";

    public string RunButtonText => IsDemoMode ? "Run demo assessment" : "Discover tenant";

    private async Task SaveDemoModeAsync(bool value)
    {
        try
        {
            var settings = await _settings.LoadAsync().ConfigureAwait(true);
            settings.DemoDataEnabled = value;
            await _settings.SaveAsync(settings).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Status = $"The data-source choice was not saved: {ex.Message}";
        }
    }

    public string Search
    {
        get => _search;
        set { if (SetProperty(ref _search, value)) ApplyFilter(); }
    }

    public string LastRun => _workspace.Assessment is null
        ? "No assessment in this session."
        : $"Last run {_workspace.Assessment.RunUtc:yyyy-MM-dd HH:mm} UTC · mode {_workspace.Assessment.Mode}";

    public string ActionOwner { get => _actionOwner; set => SetProperty(ref _actionOwner, value); }
    public string ActionDueText { get => _actionDueText; set => SetProperty(ref _actionDueText, value); }
    public string ActionNotes { get => _actionNotes; set => SetProperty(ref _actionNotes, value); }
    public ActionStatus SelectedActionStatus { get => _actionStatus; set => SetProperty(ref _actionStatus, value); }
    public string ActionStatusMessage { get => _actionStatusMessage; private set => SetProperty(ref _actionStatusMessage, value); }

    public ActionRow? SelectedActionRow
    {
        get => _selectedActionRow;
        set
        {
            if (!SetProperty(ref _selectedActionRow, value)) return;

            ActionOwner = value?.Action?.Owner ?? string.Empty;
            ActionDueText = value?.Action?.DueUtc?.ToString("yyyy-MM-dd") ?? string.Empty;
            SelectedActionStatus = value?.Action?.Status ?? ActionStatus.Open;
            ActionNotes = value?.Action?.Notes ?? string.Empty;
        }
    }

    public ICommand RunLiveCommand { get; }
    public ICommand RunSampleCommand { get; }
    public ICommand SaveActionCommand { get; }
    public ICommand OpenModuleHelpCommand { get; }
    public ICommand PublishSharedCommand { get; }

    public override async Task RefreshAsync()
    {
        _isDemoMode = (await _settings.LoadAsync().ConfigureAwait(true)).DemoDataEnabled;
        Raise(nameof(IsDemoMode));
        Raise(nameof(DataSourceText));
        Raise(nameof(RunButtonText));
        ApplyFilter();
        await LoadActionsAsync().ConfigureAwait(true);
        Raise(nameof(LastRun));
    }

    private async Task RunAsync(bool sample)
    {
        Busy = true;
        Status = sample ? "Running assessment against sample data…" : "Discovering tenant. Graph and Purview reads only…";

        try
        {
            if (sample)
            {
                await _workspace.AssessSampleAsync().ConfigureAwait(true);
            }
            else
            {
                var settings = await _settings.LoadAsync().ConfigureAwait(true);

                if (string.IsNullOrWhiteSpace(settings.Auth.TenantId) || string.IsNullOrWhiteSpace(settings.Auth.ClientId))
                {
                    Status = "Complete the connection settings first (Settings → Tenant and application).";
                    return;
                }

                await _workspace.AssessAsync(settings.Auth, settings.DefaultMode).ConfigureAwait(true);
            }

            var assessment = _workspace.Assessment;
            if (assessment is null) return;

            Recommendations.Clear();
            foreach (var recommendation in assessment.Recommendations.Take(50))
            {
                Recommendations.Add(recommendation);
            }

            ApplyFilter();
            await LoadActionsAsync().ConfigureAwait(true);
            Raise(nameof(LastRun));

            Status = $"Completed {assessment.RunUtc:HH:mm:ss} UTC · overall {assessment.Scores.Overall:0.#}/100 · " +
                     $"{assessment.Findings.Count(f => f.Status == FindingStatus.Fail)} failures · " +
                     $"{assessment.Recommendations.Count} recommendations.";
        }
        catch (OperationCanceledException)
        {
            Status = "Assessment stopped because the active tenant changed.";
        }
        catch (Exception ex)
        {
            Status = $"Assessment failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task PublishSharedAsync()
    {
        var assessment = _workspace.Assessment;
        if (_sharedSession is null)
        {
            SharedStatus = "Shared mode is not configured for this session.";
            return;
        }

        if (assessment is null)
        {
            SharedStatus = "Run an assessment before publishing to the shared service.";
            return;
        }

        Busy = true;
        try
        {
            var published = await _sharedSession.PublishAssessmentAsync(assessment).ConfigureAwait(true);
            SharedStatus =
                $"Published assessment {published.Id:N} to {published.TenantId} · overall {published.Overall:0.#}/100.";
        }
        catch (Exception ex)
        {
            SharedStatus = $"Shared publish failed: {ex.Message}";
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task LoadActionsAsync()
    {
        ActionRows.Clear();
        var assessment = _workspace.Assessment;

        if (assessment is null)
        {
            SelectedActionRow = null;
            ActionStatusMessage = "Run an assessment to populate the action centre.";
            return;
        }

        var stored = (await _actions.ListAsync(assessment.TenantId).ConfigureAwait(true))
            .ToDictionary(a => a.FindingId, StringComparer.OrdinalIgnoreCase);

        foreach (var finding in assessment.Findings
                     .Where(f => f.Status is FindingStatus.Fail or FindingStatus.Warning)
                     .OrderByDescending(f => f.Severity)
                     .ThenBy(f => f.Id))
        {
            stored.TryGetValue(finding.Id, out var action);
            ActionRows.Add(new ActionRow(finding, action));
        }

        var previousId = SelectedActionRow?.FindingId;
        SelectedActionRow = ActionRows.FirstOrDefault(r =>
                                string.Equals(r.FindingId, previousId, StringComparison.OrdinalIgnoreCase))
                            ?? ActionRows.FirstOrDefault();

        ActionStatusMessage = ActionRows.Count == 0
            ? "No open findings to assign."
            : $"{ActionRows.Count(r => r.Action is not null)} of {ActionRows.Count} open findings have an assignment recorded.";
    }

    private async Task SaveActionAsync()
    {
        var row = SelectedActionRow;
        var assessment = _workspace.Assessment;

        if (row is null || assessment is null)
        {
            ActionStatusMessage = "Select an open finding first.";
            return;
        }

        DateTimeOffset? due = null;
        if (!string.IsNullOrWhiteSpace(ActionDueText))
        {
            if (!DateTimeOffset.TryParse(ActionDueText, CultureInfo.CurrentCulture, DateTimeStyles.AssumeLocal, out var parsed))
            {
                ActionStatusMessage = "Due date must be a date such as 2026-12-31.";
                return;
            }

            due = new DateTimeOffset(parsed.Date, parsed.Offset);
        }

        var action = new FindingAction(
            row.FindingId,
            assessment.TenantId,
            ActionOwner.Trim(),
            due,
            SelectedActionStatus,
            ActionNotes.Trim(),
            _clock.UtcNow);

        try
        {
            await _actions.SaveAsync(action).ConfigureAwait(true);
            await LoadActionsAsync().ConfigureAwait(true);

            ActionStatusMessage =
                $"Saved {action.FindingId}: {action.Status} · " +
                $"{(string.IsNullOrWhiteSpace(action.Owner) ? "unassigned" : action.Owner)}" +
                (due is null ? "." : $" · due {due:yyyy-MM-dd}.");
        }
        catch (Exception ex)
        {
            ActionStatusMessage = $"Action save failed: {ex.Message}";
        }
    }

    private void ApplyFilter()
    {
        Findings.Clear();
        var assessment = _workspace.Assessment;
        if (assessment is null) return;

        var query = assessment.Findings.AsEnumerable();

        if (ShowOnlyGaps)
        {
            query = query.Where(f => f.Status is FindingStatus.Fail or FindingStatus.Warning);
        }

        if (!string.IsNullOrWhiteSpace(Search))
        {
            query = query.Where(f =>
                f.Id.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
                f.Title.Contains(Search, StringComparison.OrdinalIgnoreCase) ||
                f.Module.ToString().Contains(Search, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var finding in query.OrderByDescending(f => f.Severity).ThenBy(f => f.Id).Take(300))
        {
            Findings.Add(new FindingRow(finding, OpenModuleHelpCommand));
        }
    }
}
