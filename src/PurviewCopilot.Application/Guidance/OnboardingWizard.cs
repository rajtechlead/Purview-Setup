using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace PurviewCopilot.Application.Guidance;

public enum OnboardingWizardStepKind
{
    Question,
    SandboxChecklist,
    Finish
}

public sealed record OnboardingWizardStep(
    int Index,
    string Key,
    OnboardingWizardStepKind Kind,
    string Title,
    string Prompt,
    string Answer);

public sealed record OnboardingCompletion(
    string RecommendationId,
    string User,
    DateTimeOffset CompletedUtc,
    bool SandboxValidated,
    bool RecoveryReviewed);

/// <summary>
/// A deterministic nine-question walkthrough for a recommendation, followed by a sandbox and
/// recovery checklist. It refuses to finish until the operator confirms both and is on the finish
/// step; it never approves or applies a change, so it is safe to run against a real tenant.
/// </summary>
public sealed class OnboardingWizardSession : INotifyPropertyChanged
{
    private GuidedRecommendation _guide;
    private List<OnboardingWizardStep> _steps;
    private int _currentIndex;
    private bool _sandboxValidated;
    private bool _recoveryReviewed;
    private bool _isComplete;
    private OnboardingCompletion? _completion;
    private string? _validationError;

    public OnboardingWizardSession(GuidedRecommendation guide)
    {
        _guide = guide ?? throw new ArgumentNullException(nameof(guide));
        _steps = BuildSteps(_guide);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<OnboardingWizardStep> Steps => _steps;
    public int CurrentIndex => _currentIndex;
    public OnboardingWizardStep Current => _steps[_currentIndex];
    public bool SandboxValidated
    {
        get => _sandboxValidated;
        set => Set(ref _sandboxValidated, value);
    }

    public bool RecoveryReviewed
    {
        get => _recoveryReviewed;
        set => Set(ref _recoveryReviewed, value);
    }

    public bool IsComplete
    {
        get => _isComplete;
        private set => Set(ref _isComplete, value);
    }

    public OnboardingCompletion? Completion
    {
        get => _completion;
        private set => Set(ref _completion, value);
    }

    public string? ValidationError
    {
        get => _validationError;
        private set => Set(ref _validationError, value);
    }

    public double Progress => _steps.Count == 0 ? 0 : (_currentIndex + 1) * 100.0 / _steps.Count;

    public bool CanAdvance =>
        Current.Kind != OnboardingWizardStepKind.SandboxChecklist || (SandboxValidated && RecoveryReviewed);

    /// <summary>Starts a fresh walkthrough on the same session and clears every prior confirmation.</summary>
    public void Restart(GuidedRecommendation guide)
    {
        _guide = guide ?? throw new ArgumentNullException(nameof(guide));
        _steps = BuildSteps(guide);
        _currentIndex = 0;

        // These setters raise PropertyChanged so bound checkboxes clear on a restart.
        SandboxValidated = false;
        RecoveryReviewed = false;
        IsComplete = false;
        Completion = null;
        ValidationError = null;

        Raise(nameof(CurrentIndex));
        Raise(nameof(Current));
        Raise(nameof(Progress));
        Raise(nameof(CanAdvance));
    }

    public bool Advance()
    {
        ValidationError = null;

        if (Current.Kind == OnboardingWizardStepKind.SandboxChecklist &&
            (!SandboxValidated || !RecoveryReviewed))
        {
            ValidationError = "Confirm sandbox validation and recovery review before continuing.";
            return false;
        }

        if (_currentIndex < _steps.Count - 1)
        {
            _currentIndex++;
            Raise(nameof(CurrentIndex));
            Raise(nameof(Current));
            Raise(nameof(Progress));
            Raise(nameof(CanAdvance));
            return true;
        }

        return false;
    }

    public bool Back()
    {
        ValidationError = null;
        if (_currentIndex == 0) return false;

        _currentIndex--;
        Raise(nameof(CurrentIndex));
        Raise(nameof(Current));
        Raise(nameof(Progress));
        Raise(nameof(CanAdvance));
        return true;
    }

    public OnboardingCompletion? Finish(string user, DateTimeOffset at)
    {
        ValidationError = null;

        if (Current.Kind != OnboardingWizardStepKind.Finish)
        {
            ValidationError = "Finish is available only on the final step.";
            return null;
        }

        if (!SandboxValidated || !RecoveryReviewed)
        {
            ValidationError = "Confirm sandbox validation and recovery review before finishing.";
            return null;
        }

        IsComplete = true;
        Completion = new OnboardingCompletion(_guide.Id, user, at, SandboxValidated, RecoveryReviewed);
        return Completion;
    }

    private static List<OnboardingWizardStep> BuildSteps(GuidedRecommendation guide) => new()
    {
        Step(0, "what", "What will change", "Read the exact recommendation before looking at any command.", guide.What),
        Step(1, "why", "Why it matters", "Connect the change to a finding, not to a generic best practice.", guide.Why),
        Step(2, "prerequisites", "Prerequisites", "Confirm the licence, assessment and access the change needs.", guide.Prerequisites),
        Step(3, "role", "Who owns it", "Name the role accountable for the change and its evidence.", guide.Role),
        Step(4, "licence", "Licence", "Check the required licence is present; a missing licence is a stop, not a warning.", guide.Licence),
        Step(5, "impact", "Impact", "Understand the affected objects and users before approving anything.", guide.Impact),
        Step(6, "risk", "Risk", "Separate reversible updates from destructive or irreversible work.", guide.Risk),
        Step(7, "evidence", "Evidence", "Decide what you will keep to prove the change worked.", guide.Evidence),
        Step(8, "recovery", "Recovery", "Read the rollback or compensation method before execution.", guide.Recovery),
        new OnboardingWizardStep(9, "sandbox", OnboardingWizardStepKind.SandboxChecklist,
            "Sandbox and recovery check",
            "Confirm the change was exercised outside production and that recovery was reviewed.",
            "Both confirmations are required before this walkthrough can finish."),
        new OnboardingWizardStep(10, "finish", OnboardingWizardStepKind.Finish,
            "Ready to decide",
            "This walkthrough does not approve or apply the change.",
            "Continue to the deployment workflow; approval, simulation, backup and the production gate remain separate.")
    };

    private static OnboardingWizardStep Step(int index, string key, string title, string prompt, string answer) =>
        new(index, key, OnboardingWizardStepKind.Question, title, prompt, answer);

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(propertyName);
        return true;
    }

    private void Raise([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
