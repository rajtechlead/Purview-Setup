using PurviewCopilot.Application.Guidance;
using Xunit;

namespace PurviewCopilot.Tests;

public class OnboardingWizardTests
{
    private static GuidedRecommendation Guide() => new(
        "DLP-01",
        "Enforce the DLP policy",
        "The assessment found a DLP policy still in test mode.",
        "E5 licence is present and the tenant snapshot is current.",
        "Data Security Administrator",
        "E5 — present",
        "One update on Purview/DataLossPrevention/DLP-01.",
        "Change risk Medium, effort Low. The update is restorable.",
        "Keep the finding, simulation output and post-change assessment.",
        "Restore the captured policy from the phase backup.");

    [Fact]
    public void WizardWalksTheNineQuestionsInOrder()
    {
        var wizard = new OnboardingWizardSession(Guide());

        Assert.Equal(11, wizard.Steps.Count);
        Assert.Equal(new[] { "what", "why", "prerequisites", "role", "licence", "impact", "risk", "evidence", "recovery" },
            wizard.Steps.Take(9).Select(s => s.Key));
        Assert.Equal(OnboardingWizardStepKind.SandboxChecklist, wizard.Steps[9].Kind);
        Assert.Equal(OnboardingWizardStepKind.Finish, wizard.Steps[10].Kind);
        Assert.Contains("E5", wizard.Steps[4].Answer, StringComparison.Ordinal);
    }

    [Fact]
    public void AdvanceAndBackKeepTheBudget()
    {
        var wizard = new OnboardingWizardSession(Guide());
        Assert.True(wizard.Advance());
        Assert.Equal(1, wizard.CurrentIndex);
        Assert.Equal(2 * 100.0 / 11, wizard.Progress, 3);

        Assert.True(wizard.Back());
        Assert.Equal(0, wizard.CurrentIndex);
        Assert.False(wizard.Back());
    }

    [Fact]
    public void SandboxAndRecoveryConfirmationsAreRequired()
    {
        var wizard = new OnboardingWizardSession(Guide());
        for (var i = 0; i < 9; i++) Assert.True(wizard.Advance());

        Assert.Equal(OnboardingWizardStepKind.SandboxChecklist, wizard.Current.Kind);
        Assert.False(wizard.CanAdvance);
        Assert.False(wizard.Advance());
        Assert.Contains("sandbox", wizard.ValidationError, StringComparison.OrdinalIgnoreCase);

        wizard.SandboxValidated = true;
        wizard.RecoveryReviewed = true;
        Assert.True(wizard.CanAdvance);
        Assert.True(wizard.Advance());
        Assert.Equal(OnboardingWizardStepKind.Finish, wizard.Current.Kind);
    }

    [Fact]
    public void FinishRequiresConfirmationsAndRecordsTheOperator()
    {
        var wizard = new OnboardingWizardSession(Guide());
        Assert.Null(wizard.Finish("alice", DateTimeOffset.UtcNow));

        wizard.SandboxValidated = true;
        wizard.RecoveryReviewed = true;
        var at = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
        var completion = wizard.Finish("alice", at);

        Assert.NotNull(completion);
        Assert.Equal("DLP-01", completion!.RecommendationId);
        Assert.Equal("alice", completion.User);
        Assert.True(wizard.IsComplete);
        Assert.True(wizard.Completion!.SandboxValidated);
    }
}
