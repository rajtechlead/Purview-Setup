using System.Reflection;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Offline;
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
        ITenantCollector collector,
        IAssessmentStore? assessments = null)
    {
        assessments ??= new TestAssessmentStore();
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
        TestSettingsStore Settings, TestClock Clock)> CreatePlannedSubject()
    {
        var clock = new TestClock();
        var settings = new TestSettingsStore();
        var workspace = CreateWorkspace(
            clock, settings, new TestBackupStore(), new TestPlanStore(), new TestTenantCollector());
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
        var settings = new TestSettingsStore { BlockSave = true };
        var collector = new TestTenantCollector();
        var workspace = CreateWorkspace(clock, settings, new TestBackupStore(), new TestPlanStore(), collector);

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
        var collector = new TestTenantCollector { Block = true };
        var workspace = CreateWorkspace(
            clock, new TestSettingsStore(), new TestBackupStore(), new TestPlanStore(), collector);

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
    public async Task AssessmentSaveInFlightCompletesBeforeTenantActivationInvalidates()
    {
        var clock = new TestClock();
        var assessments = new TestAssessmentStore { BlockSave = true };
        var workspace = CreateWorkspace(
            clock, new TestSettingsStore(), new TestBackupStore(), new TestPlanStore(),
            new TestTenantCollector(), assessments);

        var assessment = workspace.AssessAsync(AuthConfiguration.Empty, DeploymentMode.AssessmentOnly);
        await assessments.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Activation starts while the assessment store is still writing. It must wait for that
        // persistence boundary instead of clearing the tenant underneath the save.
        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        Assert.False(activation.IsCompleted);

        assessments.ReleaseSave.TrySetResult();
        await assessment.WaitAsync(TimeSpan.FromSeconds(5));
        await activation.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, assessments.SaveCalls);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
        Assert.Null(workspace.Assessment);
        Assert.Null(workspace.Tenant);
    }

    [Fact]
    public async Task OfflineAssessmentSaveInFlightCompletesBeforeTenantActivationInvalidates()
    {
        var clock = new TestClock();
        var assessments = new TestAssessmentStore { BlockSave = true };
        var workspace = CreateWorkspace(
            clock, new TestSettingsStore(), new TestBackupStore(), new TestPlanStore(),
            new TestTenantCollector(), assessments);

        var offline = workspace.RunOfflineSetupAsync(OfflineScenarios.All[0]);
        await assessments.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // The deferred offline save holds the same gate as a live assessment, so activation must
        // wait for it rather than clear the tenant underneath the write.
        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        Assert.False(activation.IsCompleted);

        assessments.ReleaseSave.TrySetResult();
        await offline.WaitAsync(TimeSpan.FromSeconds(5));
        await activation.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, assessments.SaveCalls);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
        Assert.Null(workspace.Assessment);
    }

    [Fact]
    public async Task QueuedOfflineSetupDoesNotPersistAfterTenantActivation()
    {
        var clock = new TestClock();
        var settings = new TestSettingsStore { BlockSave = true };
        var assessments = new TestAssessmentStore();
        var workspace = CreateWorkspace(
            clock, settings, new TestBackupStore(), new TestPlanStore(),
            new TestTenantCollector(), assessments);

        var activation = workspace.ActivateTenantAsync(Profile("tenant-b", "operator", clock), "operator");
        await settings.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // The offline run finishes its local work, then queues for the gate while activation holds it.
        var offline = workspace.RunOfflineSetupAsync(OfflineScenarios.All[0]);
        settings.ReleaseSave.TrySetResult();

        await activation.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await offline);

        Assert.Equal(0, assessments.SaveCalls);
        Assert.Null(workspace.Assessment);
        Assert.Equal("tenant-b", workspace.ActiveProfile!.TenantId);
    }

    [Fact]
    public async Task QueuedPlanBuildDoesNotPersistAfterTenantActivation()
    {
        var clock = new TestClock();
        var settings = new TestSettingsStore { BlockSave = true };
        var plans = new TestPlanStore();
        var workspace = CreateWorkspace(clock, settings, new TestBackupStore(), plans, new TestTenantCollector());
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
        var backups = new TestBackupStore { BlockSave = true };
        var plans = new TestPlanStore();
        var workspace = CreateWorkspace(clock, new TestSettingsStore(), backups, plans, new TestTenantCollector());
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
        var backups = new TestBackupStore { BlockSave = true };
        var plans = new TestPlanStore();
        var workspace = CreateWorkspace(clock, new TestSettingsStore(), backups, plans, new TestTenantCollector());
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
    public async Task NewerAssessmentDiscardsPlanBeforeSave()
    {
        var clock = new TestClock();
        var backups = new TestBackupStore { BlockSave = true };
        var plans = new TestPlanStore();
        var workspace = CreateWorkspace(clock, new TestSettingsStore(), backups, plans, new TestTenantCollector());
        await workspace.AssessSampleAsync();

        var plan = workspace.CreatePlanAsync(
            new[] { Recommendation() }, DeploymentMode.GuidedDeployment, "operator");
        await backups.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // A newer assessment commits while the plan is holding the old snapshot through a long
        // backup. The plan must be discarded instead of persisting against stale evidence.
        await workspace.AssessSampleAsync();

        backups.Release.TrySetResult();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await plan);

        Assert.Equal(0, plans.SaveCalls);
        Assert.NotNull(workspace.Assessment);
    }

    [Fact]
    public async Task PlanSaveInFlightCompletesBeforeTenantActivationInvalidates()
    {
        var clock = new TestClock();
        var plans = new TestPlanStore { BlockSave = true };
        var workspace = CreateWorkspace(
            clock, new TestSettingsStore(), new TestBackupStore(), plans, new TestTenantCollector());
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
