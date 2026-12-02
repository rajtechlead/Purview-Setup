using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class IrreversibilityGateTests
{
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
        Assert.Equal(new[] { "drop", "purge" }, plan.IrreversibleOperationIds);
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

    private static readonly ChangeEffect[] IrreversibleEffects =
    {
        ChangeEffect.LegalHold, ChangeEffect.Disposition, ChangeEffect.Deletion, ChangeEffect.Encryption
    };

    /// <summary>Operations the catalog actually recommends for the four non-restorable effects.</summary>
    private static async Task<List<ChangeOperation>> IrreversibleCatalogOperationsAsync()
    {
        var snapshot = new TenantSnapshot { TenantId = "tenant" };
        var operations = new List<ChangeOperation>();

        foreach (var rule in ModuleCatalog.All.Where(r => IrreversibleEffects.Contains(r.Effect)))
        {
            var module = new StandardModule(
                new ModuleDescriptor(rule.Module, rule.Module.ToString(), "test", Array.Empty<string>(), Array.Empty<string>()),
                new[] { rule });

            var findings = await module.AssessAsync(snapshot);
            var recommendations = await module.RecommendAsync(snapshot, findings);
            operations.Add(recommendations.Single().Operations.Single());
        }

        return operations;
    }

    [Fact]
    public void CatalogClassifiesEveryNonRestorableEffect()
    {
        foreach (var effect in IrreversibleEffects)
        {
            Assert.Contains(ModuleCatalog.All, rule => rule.Effect == effect);
        }

        Assert.All(
            ModuleCatalog.All.Where(rule => IrreversibleEffects.Contains(rule.Effect)),
            rule => Assert.NotEmpty(rule.Remediation));
    }

    [Fact]
    public async Task CatalogRecommendationsForNonRestorableEffectsAreDestructiveAndIrreversible()
    {
        var operations = await IrreversibleCatalogOperationsAsync();

        Assert.Equal(IrreversibleEffects.Length, operations.Count);
        Assert.All(operations, operation =>
        {
            Assert.True(operation.IsDestructive, $"{operation.Id} should be destructive.");
            Assert.Equal(Reversibility.Irreversible, operation.Reversibility);
            Assert.True(operation.RequiresSimulation);
        });

        Assert.Contains(operations, operation => operation.PayloadJson.Contains("LegalHold", StringComparison.Ordinal));
        Assert.Contains(operations, operation => operation.PayloadJson.Contains("Disposition", StringComparison.Ordinal));
        Assert.Contains(operations, operation => operation.PayloadJson.Contains("Deletion", StringComparison.Ordinal));
        Assert.Contains(operations, operation => operation.PayloadJson.Contains("Encryption", StringComparison.Ordinal));
        Assert.Contains(operations, operation => operation.Action == OperationAction.Delete);
    }

    [Fact]
    public async Task GateDemandsRiskAcceptanceForCatalogNonRestorableEffects()
    {
        var plan = Plan((await IrreversibleCatalogOperationsAsync()).ToArray());

        Assert.Equal(IrreversibleEffects.Length, plan.IrreversibleOperationCount);

        var blocked = DeploymentGate.Evaluate(plan, Execution(), Authorization(riskAccepted: false));
        Assert.True(blocked.Blocked);
        Assert.Contains(blocked.Reasons, reason => reason.Contains("Irreversible operations", StringComparison.Ordinal));
        foreach (var operation in plan.IrreversibleOperationIds)
        {
            Assert.Contains(blocked.Reasons, reason => reason.Contains(operation, StringComparison.Ordinal));
        }

        var allowed = DeploymentGate.Evaluate(plan, Execution(), Authorization(riskAccepted: true));
        Assert.False(allowed.Blocked);
    }

    [Fact]
    public async Task ConfigurationRulesStayReversibleOrRestorable()
    {
        var snapshot = new TenantSnapshot { TenantId = "tenant" };
        var rule = ModuleCatalog.All.First(r => r.Effect == ChangeEffect.Configuration);
        var module = new StandardModule(
            new ModuleDescriptor(rule.Module, rule.Module.ToString(), "test", Array.Empty<string>(), Array.Empty<string>()),
            new[] { rule });

        var findings = await module.AssessAsync(snapshot);
        var recommendations = await module.RecommendAsync(snapshot, findings);
        var operation = recommendations.Single().Operations.Single();

        Assert.NotEqual(Reversibility.Irreversible, operation.Reversibility);
        Assert.False(operation.IsDestructive);
    }

    [Fact]
    public void LegalHoldRuleWarnsUntilACaseHoldPolicyIsVisible()
    {
        var rule = ModuleCatalog.All.Single(r => r.Id == "REC-04");

        Assert.Equal(FindingStatus.Warning, rule.ToFinding(new TenantSnapshot()).Status);
        Assert.Equal(FindingStatus.Pass, rule.ToFinding(new TenantSnapshot { LegalHoldPolicyCount = 2 }).Status);
    }
}
