using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Deployment;
using Xunit;

namespace PurviewCopilot.Tests;

public class WhatIfAnalysisTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SimulationReportsPreChecksPostChecksAndNoTenantChange()
    {
        var plan = Plan(Operation("AUD-01", "{\"enabled\":true}"));
        var result = await new ChangeExecutor().SimulateAsync(plan);

        Assert.True(result.Succeeded);
        Assert.Contains(result.Log, line => line.StartsWith("VALIDATE Update", StringComparison.Ordinal));
        Assert.Contains(result.Log, line => line.StartsWith("PRE-CHECK AUD-01", StringComparison.Ordinal));
        Assert.Contains(result.Log, line => line.StartsWith("POST-CHECK ", StringComparison.Ordinal));
        Assert.Contains(result.Log, line => line.Contains("Dry run only. No tenant change was made.", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Log, line => line.Contains("Connect-IPPSSession", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EmptyPayloadFailsWhatIfBeforeApproval()
    {
        var result = await new ChangeExecutor().SimulateAsync(Plan(Operation("audit", string.Empty)));

        Assert.False(result.Succeeded);
        Assert.Contains(result.Log, line => line.Contains("empty payload", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GateRequiresWhatIfAcknowledgementBeforeExecution()
    {
        var result = DeploymentGate.Evaluate(
            Plan(Operation("AUD-01", "{\"enabled\":true}")),
            Execution(),
            new DeploymentAuthorization(
                true, true, true, true, true, true, true, false,
                DriftRecheckPerformed: true,
                Disclaimer: new DisclaimerAcceptance(
                    DisclaimerPolicy.Version, "alice", Now.AddMinutes(-1), true, false),
                Actor: "alice", EvaluatedAtUtc: Now,
                Environment: TenantEnvironment.Sandbox));

        Assert.True(result.Blocked);
        Assert.Contains(result.Reasons, reason => reason.Contains("what-if", StringComparison.OrdinalIgnoreCase));
    }

    private static ChangeOperation Operation(string id, string payload) =>
        new(id, ModuleKey.Audit, OperationAction.Update, id, payload, false, true);

    private static ChangePlan Plan(params ChangeOperation[] operations) =>
        new(Guid.NewGuid(), "tenant", DeploymentMode.GuidedDeployment, "Plan", Array.Empty<string>(), operations,
            new ChangeImpact("", "", "", "", "", "", "", Array.Empty<string>(),
                new[] { "Verify the audit log is enabled" }, Array.Empty<string>()),
            Now, "alice", true);

    private static PhaseExecution Execution() =>
        new(Guid.NewGuid(), Guid.NewGuid(), DeploymentPhase.MonitoringAndAudit, PhaseStatus.Approved, "bob",
            "Change Manager", Now, Array.Empty<string>());
}
