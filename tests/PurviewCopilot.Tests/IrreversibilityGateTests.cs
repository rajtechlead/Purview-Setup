using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class IrreversibilityGateTests
{
    private static readonly string[] ExpectedOperationIds = { "drop", "purge" };
    private static ChangeOperation Operation(string id, Reversibility reversibility, bool destructive = false) =>
        new(id, ModuleKey.DataLifecycle, OperationAction.Delete, $"policy/{id}", "{}", destructive, true, reversibility);

    private static ChangePlan Plan(params ChangeOperation[] operations) =>
        new(Guid.NewGuid(), "tenant", DeploymentMode.GuidedDeployment, "Plan", Array.Empty<string>(), operations,
            new ChangeImpact("", "", "", "", "", "", "", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()),
            DateTimeOffset.UtcNow, "alice", true);

    private static PhaseExecution Execution() =>
        new(Guid.NewGuid(), Guid.NewGuid(), DeploymentPhase.RecordsManagement, PhaseStatus.Approved, "bob", "Change Manager",
            DateTimeOffset.UtcNow, Array.Empty<string>());

    private static DeploymentAuthorization Authorization(bool riskAccepted) =>
        new(true, true, true, true, true, true, riskAccepted, true, DriftRecheckPerformed: true,
            Disclaimer: new DisclaimerAcceptance(
                DisclaimerPolicy.Version, "alice", DateTimeOffset.UtcNow.AddMinutes(-1), true, false),
            Actor: "alice", EvaluatedAtUtc: DateTimeOffset.UtcNow,
            Environment: TenantEnvironment.Sandbox);

    [Fact]
    public void PlanCountsAndNamesIrreversibleOperations()
    {
        var plan = Plan(
            Operation("keep", Reversibility.Reversible),
            Operation("restore", Reversibility.Restorable),
            Operation("drop", Reversibility.Irreversible),
            Operation("purge", Reversibility.Irreversible));

        Assert.Equal(2, plan.IrreversibleOperationCount);
        Assert.Equal(ExpectedOperationIds, plan.IrreversibleOperationIds);
    }

    [Fact]
    public void GateBlocksIrreversibleOperationsWithoutRiskAcceptance()
    {
        var result = DeploymentGate.Evaluate(
            Plan(Operation("drop", Reversibility.Irreversible)),
            Execution(),
            Authorization(riskAccepted: false));

        Assert.True(result.Blocked);
        Assert.Contains(result.Reasons, r =>
            r.Contains("Irreversible operations", StringComparison.Ordinal) &&
            r.Contains("drop", StringComparison.Ordinal));
    }

    [Fact]
    public void GateAllowsIrreversibleOperationsOnceRiskIsAccepted()
    {
        var result = DeploymentGate.Evaluate(
            Plan(Operation("drop", Reversibility.Irreversible)),
            Execution(),
            Authorization(riskAccepted: true));

        Assert.False(result.Blocked);
    }

    [Fact]
    public void ReversibleOperationsDoNotNeedRiskAcceptance()
    {
        var result = DeploymentGate.Evaluate(
            Plan(Operation("create", Reversibility.Reversible), Operation("update", Reversibility.Restorable)),
            Execution(),
            Authorization(riskAccepted: false));

        Assert.False(result.Blocked);
        Assert.Empty(result.Reasons);
    }

    [Fact]
    public void OperationDefaultsToReversibleForOlderPlans()
    {
        var legacy = new ChangeOperation("op", ModuleKey.Audit, OperationAction.Create, "audit", "{}", false, true);

        Assert.Equal(Reversibility.Reversible, legacy.Reversibility);
    }

    [Fact]
    public async Task CatalogRecommendationsAreConfigurationNotDestructive()
    {
        var snapshot = new TenantSnapshot { TenantId = "tenant" };

        foreach (var rule in ModuleCatalog.All)
        {
            var module = new StandardModule(
                new ModuleDescriptor(rule.Module, rule.Module.ToString(), "test", Array.Empty<string>(), Array.Empty<string>()),
                new[] { rule });

            var findings = await module.AssessAsync(snapshot);
            var recommendations = await module.RecommendAsync(snapshot, findings);

            if (recommendations.Count == 0) continue; // every control passes: nothing to change

            var operation = recommendations.Single().Operations.Single();
            Assert.True(
                operation.Reversibility is Reversibility.Reversible or Reversibility.Restorable,
                $"{rule.Id} recommends {operation.Action} {operation.Target}, which the catalog cannot call restorable.");
            Assert.False(operation.IsDestructive, $"{rule.Id} should not be destructive.");
            Assert.NotEqual(OperationAction.Delete, operation.Action);
        }
    }

    [Fact]
    public void LegalHoldRuleWarnsUntilACaseHoldPolicyIsVisible()
    {
        var rule = ModuleCatalog.All.Single(r => r.Id == "REC-04");

        Assert.Equal(FindingStatus.Warning, rule.ToFinding(new TenantSnapshot()).Status);
        Assert.Equal(FindingStatus.Pass, rule.ToFinding(new TenantSnapshot { LegalHoldPolicyCount = 2 }).Status);
    }
}
