using System.Collections.ObjectModel;
using System.Windows.Input;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Guidance;
using PurviewCopilot.Application.Offline;
using PurviewCopilot.Application.Onboarding;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.Mvvm;

namespace PurviewCopilot.UI.ViewModels;

/// <summary>
/// The guided onboarding wizard. It walks a real assessment recommendation through the nine
/// questions, then requires sandbox and recovery confirmations. It never approves or applies work.
/// </summary>
public sealed class OnboardingViewModel : PageViewModel
{
    private readonly GovernanceWorkspace _workspace;
    private readonly OnboardingFlagRecorder? _flagRecorder;
    private Task<OnboardingFlagResult>? _flagWrite;
    private string _firstRunStatus = string.Empty;
    private Recommendation? _selected;
    private OnboardingWizardSession? _session;
    private string _status = "Choose a recommendation and start the walkthrough.";
    private string _completion = string.Empty;
    private OfflineScenario _selectedScenario = OfflineScenarios.All[0];
    private string _offlineStatus = "Pick a synthetic scenario to assess locally. No tenant is contacted.";
    private string _offlinePlanSummary = string.Empty;
    private bool _offlineBusy;
    private bool _hasOfflineRun;

    public OnboardingViewModel(GovernanceWorkspace workspace, ISettingsStore? settings = null)
    {
        _workspace = workspace;
        _flagRecorder = settings is null ? null : new OnboardingFlagRecorder(settings);
        StartCommand = new RelayCommand(Start);
        NextCommand = new AsyncRelayCommand(NextAsync);
        BackCommand = new RelayCommand(Back);
        FinishCommand = new AsyncRelayCommand(FinishAsync);
        RunOfflineSetupCommand = new AsyncRelayCommand(RunOfflineSetupAsync, () => !OfflineBusy);
    }

    /// <summary>Built-in scenarios: greenfield, two brownfield tenants and module-focused setups.</summary>
    public IReadOnlyList<OfflineScenario> Scenarios { get; } = OfflineScenarios.All;

    public string SyntheticDataNotice => OfflineScenarios.SyntheticLabel;

    public OfflineScenario SelectedScenario
    {
        get => _selectedScenario;
        set
        {
            if (SetProperty(ref _selectedScenario, value))
            {
                Raise(nameof(OfflineScenarioSummary));
            }
        }
    }

    public string OfflineScenarioSummary =>
        $"{SelectedScenario.Path} · {SelectedScenario.ModuleSummary} · {SelectedScenario.Summary}";

    public string OfflineStatus { get => _offlineStatus; private set => SetProperty(ref _offlineStatus, value); }
    public string OfflinePlanSummary { get => _offlinePlanSummary; private set => SetProperty(ref _offlinePlanSummary, value); }
    public bool OfflineBusy { get => _offlineBusy; private set => SetProperty(ref _offlineBusy, value); }
    public bool HasOfflineRun { get => _hasOfflineRun; private set => SetProperty(ref _hasOfflineRun, value); }
    public ObservableCollection<OfflineChecklistItem> Checklist { get; } = new();
    public ICommand RunOfflineSetupCommand { get; }

    public override string Title => "Onboarding";
    public override string Subtitle => "A nine-question walkthrough, then sandbox and recovery proof — before any approval.";

    public ObservableCollection<Recommendation> Recommendations { get; } = new();
    public ICommand StartCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand FinishCommand { get; }

    public Recommendation? Selected
    {
        get => _selected;
        set => SetProperty(ref _selected, value);
    }

    public bool WizardActive => _session is not null;
    public OnboardingWizardStep? CurrentStep => _session?.Current;
    public string StepTitle => CurrentStep?.Title ?? "No walkthrough active";
    public string StepPrompt => CurrentStep?.Prompt ?? "Select a recommendation to begin.";
    public string StepAnswer => CurrentStep?.Answer ?? string.Empty;
    public string ProgressText => _session is null ? string.Empty : $"{_session.CurrentIndex + 1} of {_session.Steps.Count}";
    public double Progress => _session?.Progress ?? 0;
    public bool IsSandboxStep => CurrentStep?.Kind == OnboardingWizardStepKind.SandboxChecklist;
    public bool IsFinishStep => CurrentStep?.Kind == OnboardingWizardStepKind.Finish;
    public OnboardingWizardSession? Session => _session;
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Completion { get => _completion; private set => SetProperty(ref _completion, value); }

    /// <summary>
    /// What happened to the first-run flag. Shown next to the completion text so a persistence
    /// failure is visible rather than silent.
    /// </summary>
    public string FirstRunStatus { get => _firstRunStatus; private set => SetProperty(ref _firstRunStatus, value); }

    public override Task RefreshAsync()
    {
        Recommendations.Clear();
        foreach (var recommendation in _workspace.Assessment?.Recommendations ?? Array.Empty<Recommendation>())
            Recommendations.Add(recommendation);

        Selected ??= Recommendations.FirstOrDefault();
        Status = Recommendations.Count == 0
            ? "Run an assessment first; the walkthrough uses its findings."
            : "Choose a recommendation and start the walkthrough.";
        return Task.CompletedTask;
    }

    /// <summary>
    /// Runs the selected synthetic scenario through local assessment, plan generation and the
    /// checklist builder, then offers its recommendations to the walkthrough. No network path exists
    /// in this flow.
    /// </summary>
    private async Task RunOfflineSetupAsync()
    {
        OfflineBusy = true;
        OfflineStatus = "Assessing the synthetic scenario locally…";

        try
        {
            var result = await _workspace.RunOfflineSetupAsync(SelectedScenario).ConfigureAwait(true);

            Checklist.Clear();
            foreach (var item in result.Checklist) Checklist.Add(item);

            Recommendations.Clear();
            foreach (var recommendation in result.Assessment.Recommendations) Recommendations.Add(recommendation);
            Selected = Recommendations.FirstOrDefault();

            OfflinePlanSummary = result.Plan is null
                ? "No change operations were generated for this scenario."
                : $"Plan {result.Plan.Id}: {result.Plan.Operations.Count} operation(s), " +
                  $"{result.Plan.DestructiveOperationCount} destructive, {result.Checklist.Count(i => i.ManualOnly)} manual step(s). It is not applied.";

            HasOfflineRun = true;
            await MarkOnboardingCompletedAsync().ConfigureAwait(true);
            OfflineStatus = $"Synthetic scenario assessed: {result.Assessment.Findings.Count} finding(s), " +
                $"{result.Assessment.Recommendations.Count} recommendation(s), {result.Checklist.Count} checklist step(s). " +
                "Saved locally; no tenant or network call was made.";
        }
        catch (Exception ex)
        {
            OfflineStatus = $"Offline setup failed: {ex.Message}";
        }
        finally
        {
            OfflineBusy = false;
        }
    }

    private void Start()
    {
        if (Selected is null)
        {
            Status = "Select a recommendation first.";
            return;
        }

        var guide = OnboardingGuideBuilder.Explain(Selected, _workspace.Tenant);
        if (_session is null)
        {
            _session = new OnboardingWizardSession(guide);
        }
        else
        {
            _session.Restart(guide);
        }

        Completion = string.Empty;
        Status = $"Walkthrough started for {Selected.Id}.";
        RaiseStep();
    }

    private async Task NextAsync()
    {
        if (_session is null) return;

        if (_session.Current.Kind == OnboardingWizardStepKind.Finish)
        {
            await FinishAsync().ConfigureAwait(true);
            return;
        }

        if (!_session.Advance())
        {
            Status = _session.ValidationError ?? "Complete this step before continuing.";
            return;
        }

        Status = $"Step {_session.CurrentIndex + 1}: {_session.Current.Title}.";
        RaiseStep();
    }

    private void Back()
    {
        if (_session is null) return;
        _session.Back();
        RaiseStep();
    }

    private async Task FinishAsync()
    {
        if (_session is null) return;

        if (!IsFinishStep)
        {
            Status = "Finish is available only on the final step.";
            return;
        }

        var completion = _session.Finish(Environment.UserName, DateTimeOffset.UtcNow);
        if (completion is null)
        {
            Status = _session.ValidationError ?? "Complete the sandbox and recovery confirmations.";
            return;
        }

        Completion = $"Walkthrough complete for {completion.RecommendationId} by {completion.User} at {completion.CompletedUtc:u}. This is not an approval.";
        Status = Completion;
        RaiseStep();

        // Await the flag so a finished walkthrough cannot be lost to a process exit, and so the
        // outcome (saved or failed) is reported on the page.
        await MarkOnboardingCompletedAsync().ConfigureAwait(true);
    }

    /// <summary>
    /// Records that onboarding is done so the next launch opens the dashboard. A failure is
    /// reported in <see cref="FirstRunStatus"/> and leaves the flag unrecorded, so a later
    /// completion attempt retries; the scenario and walkthrough still finish either way.
    /// </summary>
    private async Task MarkOnboardingCompletedAsync()
    {
        if (_flagRecorder is null) return;

        // One write at a time: finishing the walkthrough and running an offline scenario can both
        // try to record the flag. A failed write clears the task so the next attempt retries.
        _flagWrite ??= _flagRecorder.RecordAsync();
        var result = await _flagWrite.ConfigureAwait(true);
        FirstRunStatus = result.Message;
        if (!result.Persisted) _flagWrite = null;
    }

    private void RaiseStep()
    {
        Raise(nameof(WizardActive));
        Raise(nameof(CurrentStep));
        Raise(nameof(StepTitle));
        Raise(nameof(StepPrompt));
        Raise(nameof(StepAnswer));
        Raise(nameof(ProgressText));
        Raise(nameof(Progress));
        Raise(nameof(IsSandboxStep));
        Raise(nameof(IsFinishStep));
        Raise(nameof(Session));
    }
}
