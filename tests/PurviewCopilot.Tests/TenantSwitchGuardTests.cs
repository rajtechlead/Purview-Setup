using System.Reflection;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

public class TenantSwitchGuardTests
{
    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class SettingsStore : ISettingsStore
    {
        public AppSettings Settings { get; } = new() { DefaultMode = DeploymentMode.GuidedDeployment };
        public bool BlockSave { get; init; }
        public TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Settings);

        public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            if (!BlockSave) return;

            SaveEntered.TrySetResult();
            await ReleaseSave.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class BackupStore : IBackupStore
    {
        public bool BlockSave { get; init; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task SaveAsync(ConfigurationBackup backup, CancellationToken cancellationToken = default)
        {
            if (!BlockSave) return;

            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }

        public Task<ConfigurationBackup?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ConfigurationBackup?>(null);

        public Task<IReadOnlyList<ConfigurationBackup>> ListAsync(
            string tenantId, int take = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConfigurationBackup>>(Array.Empty<ConfigurationBackup>());
    }

    private sealed class PlanStore : IChangePlanStore
    {
        public bool BlockSave { get; init; }
        public TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int SaveCalls => Volatile.Read(ref _saveCalls);
        private int _saveCalls;

        public async Task SaveAsync(ChangePlan plan, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _saveCalls);

            if (!BlockSave) return;

            SaveEntered.TrySetResult();
            await ReleaseSave.Task.WaitAsync(cancellationToken);
        }

        public Task<ChangePlan?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<ChangePlan?>(null);

        public Task<IReadOnlyList<ChangePlan>> ListAsync(
            string tenantId, int take = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ChangePlan>>(Array.Empty<ChangePlan>());

        public Task UpdateStateAsync(Guid planId, string state, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class Collector : ITenantCollector
    {
        public bool Block { get; init; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls => Volatile.Read(ref _calls);
        private int _calls;

        public async Task<TenantSnapshot> CollectAsync(
            AuthConfiguration auth, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);

            if (Block)
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }

            return DemoTenant.Create();
        }
    }

    private sealed class EmptyProfileStore : ITenantProfileStore
    {
        public Task SaveAsync(TenantProfile profile, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<TenantProfile>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TenantProfile>>(Array.Empty<TenantProfile>());

        public Task DeleteAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class NullAssessmentStore : IAssessmentStore
    {
        public Task SaveAsync(AssessmentResult result, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<AssessmentResult?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<AssessmentResult?>(null);

        public Task<IReadOnlyList<AssessmentResult>> ListAsync(
            string tenantId, int take = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AssessmentResult>>(Array.Empty<AssessmentResult>());
    }

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Array.Empty<AuditEntry>());

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, 0, null, "ok"));
    }

    private static TenantProfile Profile(string tenantId, string owner, IClock clock) =>
        new(tenantId, tenantId, new AuthConfiguration(
            AuthMode.Certificate, tenantId, "client", "thumbprint", null, null), clock.UtcNow, owner);

    private static Recommendation Recommendation()
    {
        var operation = new ChangeOperation(
            "op-1", ModuleKey.DataLossPrevention, OperationAction.Create,
            "Purview/DLP/op-1", "{\"policy\":\"baseline\"}", false, true);
        return new Recommendation(
            "REC-1", ModuleKey.DataLossPrevention, "Remediate REC-1", "evidence",
            Severity.High, "Low", "Low", new[] { "E3" }, new[] { operation });
    }

    private static GovernanceWorkspace CreateWorkspace(
        IClock clock,
        ISettingsStore settings,
        IBackupStore backups,
        IChangePlanStore plans,
        ITenantCollector collector)
    {
        var assessments = new NullAssessmentStore();
        var audit = new NullAuditLog();
        return new GovernanceWorkspace(
            collector,
            new AssessmentService(collector, new ModuleRegistry(), assessments, audit, clock),
            new ChangePlanBuilder(clock),
            new BackupService(backups, clock),
            assessments,
            new EmptyProfileStore(),
            plans,
            null!,
            Array.Empty<IReportExporter>(),
            settings,
            null!,
            audit,
            clock);
    }

    // The command is async void, so invoke the real private task to await the build itself.
    private static Task StartBuild(DeploymentViewModel viewModel) =>
        (Task)typeof(DeploymentViewModel)
            .GetMethod("BuildPlanAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(viewModel, null)!;

    private static async Task<(DeploymentViewModel ViewModel, GovernanceWorkspace Workspace,
        SettingsStore Settings, TestClock Clock)> CreatePlannedSubject()
    {
        var clock = new TestClock();
        var settings = new SettingsStore();
        var workspace = CreateWorkspace(
            clock, settings, new BackupStore(), new PlanStore(), new Collector());
        await workspace.AssessSampleAsync();

        var viewModel = new DeploymentViewModel(
            workspace, settings, clock, null!, null!, null!, null!, null!);
        viewModel.Candidates.Add(new SelectableRecommendation(Recommendation(), selected: true));
        await StartBuild(viewModel).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(viewModel.Plan);
        return (viewModel, workspace, settings, clock);
    }

    [Fact]
    public async Task QueuedAssessmentDoesNotPublishAfterTenantActivation()
    {
        var clock = new TestClock();
        var settings = new SettingsStore { BlockSave = true };
        var collector = new Collector();
        var workspace = CreateWorkspace(clock, settings, new BackupStore(), new PlanStore(), collector);

        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        await settings.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // The assessment captures the old generation while activation holds the gate, then queues.
        var assessment = workspace.AssessAsync(AuthConfiguration.Empty, DeploymentMode.AssessmentOnly);
        settings.ReleaseSave.TrySetResult();

        await activation.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await assessment);

        Assert.Equal(0, collector.Calls);
        Assert.Null(workspace.Assessment);
        Assert.Null(workspace.Tenant);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
    }

    [Fact]
    public async Task InFlightAssessmentDoesNotPublishAfterTenantActivation()
    {
        var clock = new TestClock();
        var collector = new Collector { Block = true };
        var workspace = CreateWorkspace(
            clock, new SettingsStore(), new BackupStore(), new PlanStore(), collector);

        var assessment = workspace.AssessAsync(AuthConfiguration.Empty, DeploymentMode.AssessmentOnly);
        await collector.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Activation must finish while the collector is still blocked; otherwise a tenant switch
        // would hang behind the Graph read.
        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        await activation.WaitAsync(TimeSpan.FromSeconds(5));
        collector.Release.TrySetResult();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await assessment);

        Assert.Equal(1, collector.Calls);
        Assert.Null(workspace.Assessment);
        Assert.Null(workspace.Tenant);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
    }

    [Fact]
    public async Task QueuedPlanBuildDoesNotPersistAfterTenantActivation()
    {
        var clock = new TestClock();
        var settings = new SettingsStore { BlockSave = true };
        var plans = new PlanStore();
        var workspace = CreateWorkspace(clock, settings, new BackupStore(), plans, new Collector());
        await workspace.AssessSampleAsync();

        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        await settings.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var plan = workspace.CreatePlanAsync(
            new[] { Recommendation() }, DeploymentMode.GuidedDeployment, "operator");
        settings.ReleaseSave.TrySetResult();

        await activation.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await plan);

        Assert.Equal(0, plans.SaveCalls);
        Assert.Null(workspace.Assessment);
    }

    [Fact]
    public async Task InFlightPlanBuildDoesNotPersistAfterTenantActivation()
    {
        var clock = new TestClock();
        var backups = new BackupStore { BlockSave = true };
        var plans = new PlanStore();
        var workspace = CreateWorkspace(clock, new SettingsStore(), backups, plans, new Collector());
        await workspace.AssessSampleAsync();

        var plan = workspace.CreatePlanAsync(
            new[] { Recommendation() }, DeploymentMode.GuidedDeployment, "operator");
        await backups.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        backups.Release.TrySetResult();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await plan);
        await activation.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, plans.SaveCalls);
        Assert.Null(workspace.Assessment);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
    }

    [Fact]
    public async Task TenantActivationDoesNotWaitForBackupCapture()
    {
        var clock = new TestClock();
        var backups = new BackupStore { BlockSave = true };
        var plans = new PlanStore();
        var workspace = CreateWorkspace(clock, new SettingsStore(), backups, plans, new Collector());
        await workspace.AssessSampleAsync();

        var plan = workspace.CreatePlanAsync(
            new[] { Recommendation() }, DeploymentMode.GuidedDeployment, "operator");
        await backups.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // A long backup capture must not hold the gate activation needs to switch tenants.
        await workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator")
            .WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);

        backups.Release.TrySetResult();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await plan);

        Assert.Equal(0, plans.SaveCalls);
        Assert.Null(workspace.Assessment);
    }

    [Fact]
    public async Task PlanSaveInFlightCompletesBeforeTenantActivationInvalidates()
    {
        var clock = new TestClock();
        var plans = new PlanStore { BlockSave = true };
        var workspace = CreateWorkspace(
            clock, new SettingsStore(), new BackupStore(), plans, new Collector());
        await workspace.AssessSampleAsync();

        var plan = workspace.CreatePlanAsync(
            new[] { Recommendation() }, DeploymentMode.GuidedDeployment, "operator");
        await plans.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Activation starts while the store is still writing. It must wait for that boundary
        // instead of bumping the generation underneath the save.
        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        Assert.False(activation.IsCompleted);

        plans.ReleaseSave.TrySetResult();
        await plan.WaitAsync(TimeSpan.FromSeconds(5));
        await activation.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, plans.SaveCalls);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
        Assert.Null(workspace.Assessment);
    }

    [Fact]
    public async Task StalePlanIsClearedWhenTenantChanges()
    {
        var subject = await CreatePlannedSubject();
        await subject.Workspace.ActivateTenantAsync(
            Profile("tenant-b", "operator", subject.Clock), "operator");

        await subject.ViewModel.RefreshAsync();

        Assert.Null(subject.ViewModel.Plan);
    }

    [Fact]
    public async Task StalePlanIsClearedWhenAssessmentChanges()
    {
        var subject = await CreatePlannedSubject();
        subject.Clock.UtcNow = subject.Clock.UtcNow.AddMinutes(1);
        await subject.Workspace.AssessSampleAsync();

        await subject.ViewModel.RefreshAsync();

        Assert.Null(subject.ViewModel.Plan);
    }

    [Fact]
    public async Task StalePlanIsClearedWhenModeChanges()
    {
        var subject = await CreatePlannedSubject();
        subject.Settings.Settings.DefaultMode = DeploymentMode.Custom;

        await subject.ViewModel.RefreshAsync();

        Assert.Equal(DeploymentMode.Custom, subject.ViewModel.Mode);
        Assert.Null(subject.ViewModel.Plan);
    }
}
