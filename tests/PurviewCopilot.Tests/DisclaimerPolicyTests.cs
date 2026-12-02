using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class DisclaimerPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static DisclaimerAcceptance Accepted(bool sandbox = true, bool exceptionDocumented = false) =>
        DisclaimerPolicy.Acknowledge("alice", Now.AddMinutes(-5), sandbox, exceptionDocumented);

    private static ChangePlan Plan() => new(
        Guid.NewGuid(), "contoso.onmicrosoft.com", DeploymentMode.GuidedDeployment, "Plan",
        Array.Empty<string>(),
        new[] { new ChangeOperation("a", ModuleKey.Audit, OperationAction.Update, "Target", "{}", false, false) },
        new ChangeImpact("", "", "", "", "", "", "", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()),
        Now, "alice", true);

    private static PhaseExecution Execution() => new(
        Guid.NewGuid(), Guid.NewGuid(), DeploymentPhase.InformationProtection, PhaseStatus.Approved,
        "alice", "Change Manager", Now, Array.Empty<string>());

    [Fact]
    public void MissingAcknowledgementBlocksEverything()
    {
        var decision = DisclaimerPolicy.Evaluate(null, TenantEnvironment.Sandbox, false, "alice", Now);

        Assert.False(decision.Allowed);
        Assert.Contains(decision.Reasons, r => r.Contains("not been acknowledged", StringComparison.Ordinal));
    }

    [Fact]
    public void StaleVersionOrDifferentUserBlocks()
    {
        var stale = Accepted() with { Version = "old" };
        Assert.False(DisclaimerPolicy.Evaluate(stale, TenantEnvironment.Sandbox, false, "alice", Now).Allowed);

        var otherUser = Accepted() with { AcceptedBy = "bob" };
        Assert.False(DisclaimerPolicy.Evaluate(otherUser, TenantEnvironment.Sandbox, false, "alice", Now).Allowed);
    }

    [Fact]
    public void UnknownEnvironmentBlocksUntilClassified()
    {
        var decision = DisclaimerPolicy.Evaluate(Accepted(), TenantEnvironment.Unknown, false, "alice", Now);

        Assert.False(decision.Allowed);
        Assert.Contains(decision.Reasons, r => r.Contains("Classify", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SandboxAllowsAfterAcknowledgement()
    {
        Assert.True(DisclaimerPolicy.Evaluate(Accepted(), TenantEnvironment.Sandbox, false, "alice", Now).Allowed);
    }

    [Fact]
    public void ProductionNeedsConfirmationAndSandboxValidation()
    {
        var noConfirmation = DisclaimerPolicy.Evaluate(
            Accepted(sandbox: false), TenantEnvironment.Production, false, "alice", Now);
        Assert.False(noConfirmation.Allowed);
        Assert.Contains(noConfirmation.Reasons, r => r.Contains("production confirmation", StringComparison.OrdinalIgnoreCase));

        var noValidation = DisclaimerPolicy.Evaluate(
            Accepted(sandbox: false), TenantEnvironment.Production, true, "alice", Now);
        Assert.False(noValidation.Allowed);

        var exception = DisclaimerPolicy.Evaluate(
            Accepted(sandbox: false, exceptionDocumented: true), TenantEnvironment.Production, true, "alice", Now);
        Assert.True(exception.Allowed);
    }

    [Fact]
    public void UnclassifiedOrInvalidEnvironmentBlocksEvenWithAValidAcknowledgement()
    {
        var accepted = Accepted();

        Assert.False(DisclaimerPolicy.Evaluate(accepted, TenantEnvironment.Unknown, false, "alice", Now).Allowed);
        Assert.False(DisclaimerPolicy.Evaluate(accepted, (TenantEnvironment)99, false, "alice", Now).Allowed);
    }

    [Fact]
    public void MissingActorOrFutureAcceptanceBlocks()
    {
        Assert.False(DisclaimerPolicy.Evaluate(Accepted(), TenantEnvironment.Sandbox, false, "", Now).Allowed);

        var future = Accepted() with { AcceptedUtc = Now.AddMinutes(1) };
        var decision = DisclaimerPolicy.Evaluate(future, TenantEnvironment.Sandbox, false, "alice", Now);
        Assert.False(decision.Allowed);
        Assert.Contains(decision.Reasons, r => r.Contains("future", StringComparison.Ordinal));
    }

    [Fact]
    public void AcknowledgementStampsTheCurrentPolicyVersionAndRecordsTheExactTime()
    {
        var at = Now.AddMinutes(-1);
        var acceptance = DisclaimerPolicy.Acknowledge("alice", at, sandboxValidated: true, exceptionDocumented: false);

        Assert.Equal(DisclaimerPolicy.Version, acceptance.Version);
        Assert.Equal("alice", acceptance.AcceptedBy);
        Assert.Equal(at, acceptance.AcceptedUtc);
        Assert.True(acceptance.SandboxValidated);
    }

    [Fact]
    public void TheSameUserIsMatchedCaseInsensitively()
    {
        var acceptance = Accepted() with { AcceptedBy = "ALICE" };

        var decision = DisclaimerPolicy.Evaluate(acceptance, TenantEnvironment.Sandbox, false, "alice", Now);

        Assert.True(decision.Allowed);
    }

    [Fact]
    public void AProductionExceptionDoesNotReplaceTheProductionConfirmation()
    {
        var decision = DisclaimerPolicy.Evaluate(
            Accepted(sandbox: false, exceptionDocumented: true), TenantEnvironment.Production, false, "alice", Now);

        Assert.False(decision.Allowed);
        Assert.Contains(decision.Reasons, r => r.Contains("production confirmation", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DeploymentGateDefaultsToUnclassifiedAndBlocks()
    {
        var result = DeploymentGate.Evaluate(Plan(), Execution(), new DeploymentAuthorization(
            true, true, true, true, true, true, true, true, DriftRecheckPerformed: true,
            Disclaimer: Accepted(), Actor: "alice", EvaluatedAtUtc: Now));

        Assert.True(result.Blocked);
        Assert.Contains(result.Reasons, r => r.Contains("Classify", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DeploymentGateRequiresDisclaimerAndProductionConfirmation()
    {
        var missingDisclaimer = DeploymentGate.Evaluate(Plan(), Execution(), new DeploymentAuthorization(
            true, true, true, true, true, true, true, true, DriftRecheckPerformed: true,
            Actor: "alice", EvaluatedAtUtc: Now,
            Environment: TenantEnvironment.Production, ProductionConfirmed: new ProductionConfirmation(true)));
        Assert.True(missingDisclaimer.Blocked);
        Assert.Contains(missingDisclaimer.Reasons, r => r.Contains("disclaimer", StringComparison.OrdinalIgnoreCase));

        var missingConfirmation = DeploymentGate.Evaluate(Plan(), Execution(), new DeploymentAuthorization(
            true, true, true, true, true, true, true, true, DriftRecheckPerformed: true,
            Disclaimer: Accepted(), Actor: "alice", EvaluatedAtUtc: Now,
            Environment: TenantEnvironment.Production));
        Assert.True(missingConfirmation.Blocked);
        Assert.Contains(missingConfirmation.Reasons, r => r.Contains("production confirmation", StringComparison.OrdinalIgnoreCase));

        var allowed = DeploymentGate.Evaluate(Plan(), Execution(), new DeploymentAuthorization(
            true, true, true, true, true, true, true, true, DriftRecheckPerformed: true,
            Disclaimer: Accepted(), Actor: "alice", EvaluatedAtUtc: Now,
            Environment: TenantEnvironment.Production, ProductionConfirmed: new ProductionConfirmation(true)));
        Assert.False(allowed.Blocked);
    }

    [Fact]
    public void DeploymentGateConsumesProductionConfirmationForOneRun()
    {
        var confirmation = new ProductionConfirmation(true);
        var authorization = new DeploymentAuthorization(
            true, true, true, true, true, true, true, true, DriftRecheckPerformed: true,
            Disclaimer: Accepted(), Actor: "alice", EvaluatedAtUtc: Now,
            Environment: TenantEnvironment.Production, ProductionConfirmed: confirmation);

        var first = DeploymentGate.Evaluate(Plan(), Execution(), authorization);
        var second = DeploymentGate.Evaluate(Plan(), Execution(), authorization);

        Assert.False(first.Blocked);
        Assert.True(second.Blocked);
        Assert.Contains(second.Reasons, r => r.Contains("production confirmation", StringComparison.OrdinalIgnoreCase));
        Assert.False(confirmation.IsConfirmed);
    }
}
