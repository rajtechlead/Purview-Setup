using System.Reflection;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

public class TenantSwitchGuardTests
{
    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class ImmediateBackupStore : IBackupStore
    {
        public Task SaveAsync(ConfigurationBackup backup, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<ConfigurationBackup?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ConfigurationBackup?>(null);

        public Task<IReadOnlyList<ConfigurationBackup>> ListAsync(
            string tenantId, int take = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConfigurationBackup>>(Array.Empty<ConfigurationBackup>());
    }

    private sealed class MemoryPlanStore : IChangePlanStore
    {
        public Task SaveAsync(ChangePlan plan, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<ChangePlan?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<ChangePlan?>(null);

        public Task<IReadOnlyList<ChangePlan>> ListAsync(
            string tenantId, int take = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ChangePlan>>(Array.Empty<ChangePlan>());

        public Task UpdateStateAsync(Guid planId, string state, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeSettingsStore : ISettingsStore
    {
        public AppSettings Settings { get; } = new() { DefaultMode = DeploymentMode.GuidedDeployment };

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Settings);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class BlockingSettingsStore : ISettingsStore
    {
        public TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppSettings { DefaultMode = DeploymentMode.GuidedDeployment });

        public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            SaveEntered.TrySetResult();
            await ReleaseSave.Task.WaitAsync(cancellationToken);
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

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Array.Empty<AuditEntry>());

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, 0, null, "ok"));
    }

    private sealed class RecordingCollector : ITenantCollector
    {
        public int Calls => Volatile.Read(ref _calls);
        private int _calls;

        public Task<TenantSnapshot> CollectAsync(AuthConfiguration auth, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(DemoTenant.Create());
        }
    }

    private sealed class BlockingCollector : ITenantCollector
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls => Volatile.Read(ref _calls);
        private int _calls;

        public async Task<TenantSnapshot> CollectAsync(
            AuthConfiguration auth, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return DemoTenant.Create();
        }
    }

    private sealed class BlockingBackupStore : IBackupStore
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task SaveAsync(ConfigurationBackup backup, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }

        public Task<ConfigurationBackup?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<ConfigurationBackup?>(null);

        public Task<IReadOnlyList<ConfigurationBackup>> ListAsync(
            string tenantId, int take = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ConfigurationBackup>>(Array.Empty<ConfigurationBackup>());
    }

    private sealed class CountingPlanStore : IChangePlanStore
    {
        public int SaveCalls => Volatile.Read(ref _saveCalls);
        private int _saveCalls;

        public Task SaveAsync(ChangePlan plan, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _saveCalls);
            return Task.CompletedTask;
        }

        public Task<ChangePlan?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult<ChangePlan?>(null);

        public Task<IReadOnlyList<ChangePlan>> ListAsync(
            string tenantId, int take = 50, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ChangePlan>>(Array.Empty<ChangePlan>());

        public Task UpdateStateAsync(Guid planId, string state, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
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

    private static AssessmentResult AssessmentFor(IClock clock, TenantSnapshot snapshot, DateTimeOffset runUtc) =>
        new(Guid.NewGuid(), snapshot.TenantId, runUtc, "GuidedDeployment",
            ScoreSet.Empty, Array.Empty<Finding>(), new[] { Recommendation() }, 0);

    private static void SetWorkspaceState(
        GovernanceWorkspace workspace, TenantSnapshot snapshot, AssessmentResult assessment)
    {
        typeof(GovernanceWorkspace)
            .GetField("_lastCollected", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(workspace, snapshot);
        typeof(GovernanceWorkspace)
            .GetProperty(nameof(GovernanceWorkspace.Assessment))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(workspace, new object?[] { assessment });
    }

    private static Task StartBuild(DeploymentViewModel viewModel) =>
        (Task)typeof(DeploymentViewModel)
            .GetMethod("BuildPlanAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(viewModel, null)!;

    private static async Task<(DeploymentViewModel ViewModel, GovernanceWorkspace Workspace,
        FakeSettingsStore Settings, TestClock Clock)> CreatePlannedSubject()
    {
        var clock = new TestClock();
        var settings = new FakeSettingsStore();
        var workspace = new GovernanceWorkspace(
            null!, null!, new ChangePlanBuilder(clock), new BackupService(new ImmediateBackupStore(), clock),
            null!, new EmptyProfileStore(), new MemoryPlanStore(), null!, Array.Empty<IReportExporter>(),
            settings, null!, new NullAuditLog(), clock);

        var snapshot = DemoTenant.Create();
        SetWorkspaceState(workspace, snapshot, AssessmentFor(clock, snapshot, clock.UtcNow.AddMinutes(-1)));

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
        var settings = new BlockingSettingsStore();
        var collector = new RecordingCollector();
        var workspace = new GovernanceWorkspace(
            collector, null!, new ChangePlanBuilder(clock), new BackupService(new ImmediateBackupStore(), clock),
            null!, null!, new MemoryPlanStore(), null!, Array.Empty<IReportExporter>(),
            settings, null!, new NullAuditLog(), clock);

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
        var collector = new BlockingCollector();
        var workspace = new GovernanceWorkspace(
            collector, null!, new ChangePlanBuilder(clock), new BackupService(new ImmediateBackupStore(), clock),
            null!, null!, new MemoryPlanStore(), null!, Array.Empty<IReportExporter>(),
            new FakeSettingsStore(), null!, new NullAuditLog(), clock);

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
        var settings = new BlockingSettingsStore();
        var plans = new CountingPlanStore();
        var workspace = new GovernanceWorkspace(
            null!, null!, new ChangePlanBuilder(clock), new BackupService(new ImmediateBackupStore(), clock),
            null!, null!, plans, null!, Array.Empty<IReportExporter>(), settings, null!, new NullAuditLog(), clock);
        var snapshot = DemoTenant.Create();
        SetWorkspaceState(workspace, snapshot, AssessmentFor(clock, snapshot, clock.UtcNow.AddMinutes(-1)));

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
        var backups = new BlockingBackupStore();
        var plans = new CountingPlanStore();
        var workspace = new GovernanceWorkspace(
            null!, null!, new ChangePlanBuilder(clock), new BackupService(backups, clock),
            null!, null!, plans, null!, Array.Empty<IReportExporter>(), new FakeSettingsStore(),
            null!, new NullAuditLog(), clock);
        var snapshot = DemoTenant.Create();
        SetWorkspaceState(workspace, snapshot, AssessmentFor(clock, snapshot, clock.UtcNow.AddMinutes(-1)));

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
        var snapshot = subject.Workspace.Tenant!;
        SetWorkspaceState(
            subject.Workspace, snapshot,
            AssessmentFor(subject.Clock, snapshot, subject.Clock.UtcNow.AddMinutes(1)));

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
