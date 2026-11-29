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
/// recovery checklist. It refuses to finish until the operator confirms both; it never approves or
/// applies a change, so it is safe to run against a real tenant.
/// </summary>
public sealed class OnboardingWizardSession
{
    private readonly GuidedRecommendation _guide;
    private readonly List<OnboardingWizardStep> _steps;

    public OnboardingWizardSession(GuidedRecommendation guide)
    {
        _guide = guide ?? throw new ArgumentNullException(nameof(guide));
        _steps = new List<OnboardingWizardStep>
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
    }

    public IReadOnlyList<OnboardingWizardStep> Steps => _steps;
    public int CurrentIndex { get; private set; }
    public OnboardingWizardStep Current => _steps[CurrentIndex];
    public bool SandboxValidated { get; set; }
    public bool RecoveryReviewed { get; set; }
    public bool IsComplete { get; private set; }
    public OnboardingCompletion? Completion { get; private set; }
    public string? ValidationError { get; private set; }

    public double Progress => _steps.Count == 0 ? 0 : (CurrentIndex + 1) * 100.0 / _steps.Count;

    public bool CanAdvance =>
        Current.Kind != OnboardingWizardStepKind.SandboxChecklist || (SandboxValidated && RecoveryReviewed);

    public bool Advance()
    {
        ValidationError = null;

        if (Current.Kind == OnboardingWizardStepKind.SandboxChecklist &&
            (!SandboxValidated || !RecoveryReviewed))
        {
            ValidationError = "Confirm sandbox validation and recovery review before continuing.";
            return false;
        }

        if (CurrentIndex < _steps.Count - 1)
        {
            CurrentIndex++;
            return true;
        }

        return false;
    }

    public bool Back()
    {
        ValidationError = null;
        if (CurrentIndex == 0) return false;
        CurrentIndex--;
        return true;
    }

    public OnboardingCompletion? Finish(string user, DateTimeOffset at)
    {
        if (!SandboxValidated || !RecoveryReviewed)
        {
            ValidationError = "Confirm sandbox validation and recovery review before finishing.";
            return null;
        }

        IsComplete = true;
        Completion = new OnboardingCompletion(_guide.Id, user, at, SandboxValidated, RecoveryReviewed);
        return Completion;
    }

    private static OnboardingWizardStep Step(int index, string key, string title, string prompt, string answer) =>
        new(index, key, OnboardingWizardStepKind.Question, title, prompt, answer);
}
