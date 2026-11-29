using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class RestoreRehearsalTests
{
    private const string Tenant = "contoso.onmicrosoft.com";

    private sealed class Clock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);
    }

    private sealed class MemoryBackups : IBackupStore
    {
        public List<ConfigurationBackup> Items { get; } = new();

        public Task SaveAsync(ConfigurationBackup backup, CancellationToken cancellationToken = default)
        {
            Items.Add(backup);
            return Task.CompletedTask;
        }

        public Task<ConfigurationBackup?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.LastOrDefault(b => b.TenantId == tenantId));

        public Task<IReadOnlyList<ConfigurationBackup>> ListAsync(string tenantId, int take = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConfigurationBackup>>(Items.Where(b => b.TenantId == tenantId).ToArray());
    }

    private static ChangeOperation Operation(
        string id,
        ModuleKey module,
        OperationAction action,
        string target,
        string payload,
        Reversibility reversibility = Reversibility.Restorable) =>
        new(id, module, action, target, payload, action == OperationAction.Delete, false, reversibility);

    private static ChangePlan Plan(params ChangeOperation[] operations) =>
        new(Guid.NewGuid(), Tenant, DeploymentMode.GuidedDeployment, "Plan", Array.Empty<string>(), operations,
            new ChangeImpact("", "", "", "", "", "", "", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()),
            new DateTimeOffset(2026, 11, 28, 9, 0, 0, TimeSpan.Zero), "alice", true);

    private static async Task<ConfigurationBackup> PhaseBackupAsync(
        ChangePlan plan, params ChangeOperation[] operations)
    {
        var service = new BackupService(new MemoryBackups(), new Clock());
        return await service.CapturePhaseAsync(
            new TenantSnapshot { TenantId = Tenant }, plan,
            DeploymentPhases.For(DeploymentPhase.InformationProtection), operations, "alice");
    }

    private static async Task<ConfigurationBackup> ExportBackupAsync(
        ChangePlan plan, string exportedJson)
    {
        var service = new BackupService(new MemoryBackups(), new Clock());
        return await service.CaptureExportedObjectsAsync(
            new TenantSnapshot { TenantId = Tenant }, plan, exportedJson, "alice");
    }

    [Fact]
    public async Task UpdateIsReversedToTheCapturedState()
    {
        var target = "Purview/SensitivityLabels/lbl-1";
        var before = "{\"name\":\"Confidential\",\"enabled\":true}";
        var operation = Operation("lbl-1", ModuleKey.SensitivityLabels, OperationAction.Update, target,
            "{\"before\":" + before + ",\"after\":{\"name\":\"Confidential\",\"enabled\":false}}");
        var plan = Plan(operation);
        var backup = await PhaseBackupAsync(plan, operation);

        var result = RestoreRehearsal.Rehearse(backup, plan,
            new Dictionary<string, string> { [target] = before });

        Assert.True(result.Rehearsed, string.Join("; ", result.Errors));
        Assert.Equal(before, result.FinalState[target]);
        Assert.Contains(result.Steps, s => s.Contains("reverted Update", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CreatedObjectIsRemovedByRollback()
    {
        var target = "Purview/DataLossPrevention/dlp-1";
        var operation = Operation("dlp-1", ModuleKey.DataLossPrevention, OperationAction.Create, target,
            "{\"after\":{\"name\":\"PII\",\"mode\":\"enforce\"}}");
        var plan = Plan(operation);
        var backup = await PhaseBackupAsync(plan, operation);

        var result = RestoreRehearsal.Rehearse(backup, plan, new Dictionary<string, string>());

        Assert.True(result.Rehearsed, string.Join("; ", result.Errors));
        Assert.Empty(result.FinalState);
    }

    [Fact]
    public async Task DeletedObjectIsRecreatedFromTheExport()
    {
        var target = "Purview/RecordsManagement/ret-1";
        var state = "{\"name\":\"ret-1\",\"duration\":\"7y\"}";
        var operation = Operation("ret-1", ModuleKey.RecordsManagement, OperationAction.Delete, target, "{}");
        var plan = Plan(operation);
        var backup = await ExportBackupAsync(plan, "{\"" + target + "\":" + state + "}");

        var result = RestoreRehearsal.Rehearse(backup, plan,
            new Dictionary<string, string> { [target] = state });

        Assert.True(result.Rehearsed, string.Join("; ", result.Errors));
        Assert.Equal(state, result.FinalState[target]);
    }

    [Fact]
    public async Task MultipleOperationsAreReversedInOrder()
    {
        var updated = "Purview/SensitivityLabels/lbl-1";
        var created = "Purview/Audit/alt-1";
        var before = "{\"name\":\"Confidential\",\"enabled\":true}";
        var update = Operation("lbl-1", ModuleKey.SensitivityLabels, OperationAction.Update, updated,
            "{\"before\":" + before + ",\"after\":{\"name\":\"Confidential\",\"enabled\":false}}");
        var create = Operation("alt-1", ModuleKey.Audit, OperationAction.Create, created,
            "{\"after\":{\"name\":\"alert\"}}");
        var plan = Plan(update, create);
        var backup = await PhaseBackupAsync(plan, update, create);

        var result = RestoreRehearsal.Rehearse(backup, plan,
            new Dictionary<string, string> { [updated] = before });

        Assert.True(result.Rehearsed, string.Join("; ", result.Errors));
        Assert.Equal(before, result.FinalState[updated]);
        Assert.False(result.FinalState.ContainsKey(created));
    }

    [Fact]
    public async Task MissingBeforeStateIsNotReportedAsSuccess()
    {
        var target = "Purview/SensitivityLabels/lbl-1";
        var operation = Operation("lbl-1", ModuleKey.SensitivityLabels, OperationAction.Update, target,
            "{\"after\":{\"name\":\"Confidential\",\"enabled\":false}}");
        var plan = Plan(operation);
        var backup = await PhaseBackupAsync(plan, operation);

        var result = RestoreRehearsal.Rehearse(backup, plan,
            new Dictionary<string, string> { [target] = "{\"name\":\"Confidential\",\"enabled\":true}" });

        Assert.False(result.Rehearsed);
        Assert.Contains(result.Errors, e => e.Contains("before", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task UnsupportedObjectTypeAndIrreversibleWorkFailClosed()
    {
        var custom = Operation("custom", ModuleKey.Custom, OperationAction.Update, "Purview/Custom/x",
            "{\"before\":{},\"after\":{}}");
        var irreversible = Operation("drop", ModuleKey.DataLifecycle, OperationAction.Delete,
            "Purview/DataLifecycle/drop", "{}", Reversibility.Irreversible);

        var customPlan = Plan(custom);
        var customResult = RestoreRehearsal.Rehearse(
            await PhaseBackupAsync(customPlan, custom), customPlan, new Dictionary<string, string>());
        Assert.False(customResult.Rehearsed);
        Assert.Contains(customResult.Errors, e => e.Contains("no reversal handler", StringComparison.Ordinal));

        var dropPlan = Plan(irreversible);
        var dropResult = RestoreRehearsal.Rehearse(
            await PhaseBackupAsync(dropPlan, irreversible), dropPlan, new Dictionary<string, string>());
        Assert.False(dropResult.Rehearsed);
    }

    [Fact]
    public void EveryBuiltInModuleMapsToAHandledObjectType()
    {
        foreach (var module in Enum.GetValues<ModuleKey>().Where(m => m != ModuleKey.Custom))
        {
            var operation = Operation("x", module, OperationAction.Update, $"Purview/{module}/x",
                "{\"before\":{},\"after\":{}}");
            var type = RestoreRehearsal.ObjectType(operation);
            Assert.NotEqual(ManagedObjectType.Unsupported, type);
            Assert.Contains(RestoreRehearsal.DefaultHandlers, h => h.Type == type);
        }
    }
}
