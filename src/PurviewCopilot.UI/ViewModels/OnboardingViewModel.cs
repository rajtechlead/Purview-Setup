using System.Collections.ObjectModel;
using System.Windows.Input;
using PurviewCopilot.Application.Guidance;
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
    private Recommendation? _selected;
    private OnboardingWizardSession? _session;
    private bool _sandboxValidated;
    private bool _recoveryReviewed;
    private string _status = "Choose a recommendation and start the walkthrough.";
    private string _completion = string.Empty;

    public OnboardingViewModel(GovernanceWorkspace workspace)
    {
        _workspace = workspace;
        StartCommand = new RelayCommand(Start);
        NextCommand = new RelayCommand(Next);
        BackCommand = new RelayCommand(Back);
        FinishCommand = new RelayCommand(Finish);
    }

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
    public bool SandboxValidated
    {
        get => _sandboxValidated;
        set => SetProperty(ref _sandboxValidated, value);
    }
    public bool RecoveryReviewed
    {
        get => _recoveryReviewed;
        set => SetProperty(ref _recoveryReviewed, value);
    }
    public string Status { get => _status; private set => SetProperty(ref _status, value); }
    public string Completion { get => _completion; private set => SetProperty(ref _completion, value); }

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

    private void Start()
    {
        if (Selected is null)
        {
            Status = "Select a recommendation first.";
            return;
        }

        var guide = OnboardingGuideBuilder.Explain(Selected, _workspace.Tenant);
        _session = new OnboardingWizardSession(guide);
        _sandboxValidated = false;
        _recoveryReviewed = false;
        _completion = string.Empty;
        Status = $"Walkthrough started for {Selected.Id}.";
        RaiseStep();
    }

    private void Next()
    {
        if (_session is null) return;

        _session.SandboxValidated = SandboxValidated;
        _session.RecoveryReviewed = RecoveryReviewed;

        if (_session.Current.Kind == OnboardingWizardStepKind.Finish)
        {
            Finish();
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

    private void Finish()
    {
        if (_session is null) return;

        _session.SandboxValidated = SandboxValidated;
        _session.RecoveryReviewed = RecoveryReviewed;
        var completion = _session.Finish(Environment.UserName, DateTimeOffset.UtcNow);
        if (completion is null)
        {
            Status = _session.ValidationError ?? "Complete the sandbox and recovery confirmations.";
            return;
        }

        Completion = $"Walkthrough complete for {completion.RecommendationId} by {completion.User} at {completion.CompletedUtc:u}. This is not an approval.";
        Status = Completion;
        RaiseStep();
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
    }
}
