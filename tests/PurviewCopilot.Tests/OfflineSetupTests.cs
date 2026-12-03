using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Offline;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The offline-first journey: built-in synthetic scenarios, deterministic local assessment and a
/// generated plan plus checklist. None of these tests supplies a tenant, network or credential.
/// </summary>
public class OfflineSetupTests
{
    private sealed class NeverCollects : ITenantCollector
    {
        public Task<TenantSnapshot> CollectAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Offline setup must never contact a tenant.");
    }

    private static async Task<(OfflineSetupResult Result, AssessmentResult Saved)> RunAsync(string scenarioId)
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-offline-" + Guid.NewGuid().ToString("N"));

        try
        {
            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);
            var clock = new SystemClock();
            var assessment = new AssessmentService(
                new NeverCollects(), new ModuleRegistry(), store, store, clock);
            var setup = new OfflineSetupService(assessment, new ChangePlanBuilder(clock), clock);

            var scenario = OfflineScenarios.Find(scenarioId);
            Assert.NotNull(scenario);

            var result = await setup.RunAsync(scenario!);
            var saved = await ((IAssessmentStore)store).GetLatestAsync(scenario!.Snapshot.TenantId);

            Assert.NotNull(saved);
            return (result, saved!);
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    [Fact]
    public void CatalogCoversEverySetupPathAndLabelsScenarioDataAsSynthetic()
    {
        var paths = OfflineScenarios.All.Select(s => s.Path).Distinct().ToArray();

        Assert.Contains(OfflineSetupPath.Greenfield, paths);
        Assert.Contains(OfflineSetupPath.Brownfield, paths);
        Assert.Contains(OfflineSetupPath.ModuleBased, paths);
        Assert.Equal(OfflineScenarios.All.Count, OfflineScenarios.All.Select(s => s.Id).Distinct().Count());
        Assert.All(OfflineScenarios.All, scenario =>
        {
            Assert.True(scenario.IsSynthetic);
            Assert.Contains("synthetic", scenario.Snapshot.TenantName, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(scenario.Snapshot.Warnings, warning => warning.Contains("Synthetic scenario data", StringComparison.Ordinal));
            Assert.Contains(scenario.Label, new[] { OfflineScenarios.SyntheticLabel });
        });
    }

    [Fact]
    public void ScenariosAreDeterministicAndUseAFixedCollectionTime()
    {
        foreach (var scenario in OfflineScenarios.All)
        {
            var again = OfflineScenarios.Find(scenario.Id)!;

            Assert.Equal(OfflineScenarios.SyntheticCollectedUtc, scenario.Snapshot.CollectedUtc);
            Assert.Equal(scenario.Snapshot.UsersEnabled, again.Snapshot.UsersEnabled);
            Assert.Equal(scenario.Snapshot.DlpPolicyCount, again.Snapshot.DlpPolicyCount);
            Assert.Equal(scenario.Snapshot.SensitivityLabelCount, again.Snapshot.SensitivityLabelCount);
        }
    }

    [Fact]
    public void GreenfieldScenarioHasNoPurviewConfiguration()
    {
        var scenario = OfflineScenarios.Find("greenfield-empty")!;

        Assert.True(GreenfieldBaseline.IsGreenfield(scenario.Snapshot));
        Assert.Equal(0, scenario.Snapshot.SensitivityLabelCount);
        Assert.Equal(0, scenario.Snapshot.DlpPolicyCount);
        Assert.Equal(0, scenario.Snapshot.RetentionPolicyCount);
        Assert.False(scenario.Snapshot.UnifiedAuditEnabled);
    }

    [Fact]
    public void ExistingScenariosExposeTheirConfigurationAndDebt()
    {
        var partial = OfflineScenarios.Find("brownfield-partial")!;
        var mature = OfflineScenarios.Find("brownfield-mature")!;

        var partialDebt = BrownfieldAssessmentBuilder.Build(partial.Snapshot);
        var matureDebt = BrownfieldAssessmentBuilder.Build(mature.Snapshot);

        Assert.True(partialDebt.IsBrownfield);
        Assert.NotEmpty(partialDebt.ConfiguredAreas);
        Assert.NotEmpty(partialDebt.Debt);
        Assert.True(matureDebt.IsBrownfield);
        Assert.Contains("Sensitivity labels", matureDebt.ConfiguredAreas);
        Assert.Contains("DLP", matureDebt.ConfiguredAreas);
    }

    [Fact]
    public void ModuleScenarioClearsOnlyItsOwnSignals()
    {
        var scenario = OfflineScenarios.ForModule(ModuleKey.DataLossPrevention);

        Assert.Equal(OfflineSetupPath.ModuleBased, scenario.Path);
        var module = Assert.Single(scenario.Modules);
        Assert.Equal(ModuleKey.DataLossPrevention, module);
        Assert.Equal(0, scenario.Snapshot.DlpPolicyCount);
        Assert.Equal(0, scenario.Snapshot.DlpEnforcedCount);
        // The baseline around the module stays configured, so the plan is not a blank tenant.
        Assert.True(scenario.Snapshot.UnifiedAuditEnabled);
        Assert.True(scenario.Snapshot.SensitivityLabelCount > 0);
        Assert.True(scenario.Snapshot.RetentionPolicyCount > 0);
    }

    [Fact]
    public async Task RunProducesASavedAssessmentGeneratedPlanAndOrderedChecklist()
    {
        var (result, saved) = await RunAsync("brownfield-partial");

        Assert.Equal(result.Assessment.Id, saved.Id);
        Assert.Equal("AssessmentOnly", result.Assessment.Mode);
        Assert.NotEmpty(result.Assessment.Findings);
        Assert.NotEmpty(result.Assessment.Recommendations);

        Assert.NotNull(result.Plan);
        Assert.NotEmpty(result.Plan!.Operations);
        Assert.Equal("offline-operator", result.Plan.CreatedBy);

        Assert.NotEmpty(result.Checklist);
        Assert.Equal(Enumerable.Range(1, result.Checklist.Count), result.Checklist.Select(i => i.Order));
        Assert.Equal("Review", result.Checklist[0].Phase);
        Assert.True(result.Checklist[0].ManualOnly);

        var applied = result.Checklist.Where(i => i.Phase == "Apply").ToArray();
        Assert.Equal(result.Plan.Operations.Count, applied.Length);
        foreach (var operation in result.Plan.Operations)
        {
            var item = Assert.Single(applied, i => i.Title == $"{operation.Action} {operation.Target}");
            Assert.Equal(
                operation.IsDestructive || operation.Reversibility == Reversibility.Irreversible,
                item.ManualOnly);
        }

        Assert.Contains(result.Checklist, i => i.Phase == "Simulate" && !i.ManualOnly);
        Assert.Contains(result.Checklist, i => i.Phase == "Approve");
        Assert.Contains(result.Checklist, i => i.Phase == "Verify");
        Assert.Contains(result.Checklist, i => i.Phase == "Roll back");
    }

    [Fact]
    public async Task ModuleRunGeneratesOnlyThatModulesRecommendations()
    {
        var (result, _) = await RunAsync("module-datalossprevention");

        Assert.NotNull(result.Plan);
        Assert.All(result.Plan!.Operations, operation =>
            Assert.Equal(ModuleKey.DataLossPrevention, operation.Module));
        Assert.All(result.Assessment.Recommendations
                .Where(r => result.Plan.RecommendationIds.Contains(r.Id)),
            recommendation => Assert.Equal(ModuleKey.DataLossPrevention, recommendation.Module));
    }
}
