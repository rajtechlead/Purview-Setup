using System.Reflection;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

public class DeploymentPlanBuildTests
{
    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Array.Empty<AuditEntry>());

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, 0, null, "ok"));
    }

    private static Recommendation Recommendation()
    {
        var operation = new ChangeOperation(
            "op-1", ModuleKey.DataLossPrevention, OperationAction.Create,
            "Purview/DLP/op-1", "{\"policy\":\"baseline\"}", false, true);
        return new Recommendation(
            "REC-1", ModuleKey.DataLossPrevention, "Remediate REC-1", "evidence",
            Severity.High, "Low", "Low", new[] { "E3" }, new[] { operation });
    }

    private static (DeploymentViewModel ViewModel, GovernanceWorkspace Workspace,
        TestBackupStore Backups, TestClock Clock) CreateSubject()
    {
        var clock = new TestClock();
        var settings = new TestSettingsStore();
        var collector = new TestTenantCollector();
        var backups = new TestBackupStore { BlockSave = true };
        var workspace = new GovernanceWorkspace(
            collector, null!, new ChangePlanBuilder(clock), new BackupService(backups, clock),
            null!, null!, new TestPlanStore(), null!, Array.Empty<IReportExporter>(),
            settings, null!, new NullAuditLog(), clock);

        var snapshot = DemoTenant.Create();
        SetWorkspaceState(workspace, snapshot, AssessmentFor(snapshot, clock.UtcNow.AddMinutes(-1)));

        var viewModel = new DeploymentViewModel(
            workspace, settings, clock, null!, null!, null!, null!, null!);
        viewModel.Candidates.Add(new SelectableRecommendation(Recommendation(), selected: true));
        return (viewModel, workspace, backups, clock);
    }

    private static AssessmentResult AssessmentFor(
        TenantSnapshot snapshot, DateTimeOffset runUtc) =>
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

    // The public command is async void. Invoke the real private task so the test can await the
    // actual BuildPlanAsync race through the real view model and workspace collaborators.
    private static Task StartBuild(DeploymentViewModel viewModel) =>
        (Task)typeof(DeploymentViewModel)
            .GetMethod("BuildPlanAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(viewModel, null)!;

    [Fact]
    public async Task NewerPlanBuildCancelsOlderBuildAndOnlyNewestClearsBusy()
    {
        var (viewModel, _, backups, _) = CreateSubject();

        var first = StartBuild(viewModel);
        await backups.FirstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(viewModel.Busy);

        var second = StartBuild(viewModel);
        await backups.SecondEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // The first build has been cancelled and its finally block must not clear Busy while the
        // newer build is still running.
        await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(viewModel.Busy);

        backups.ReleaseSecond.TrySetResult();
        await second.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(viewModel.Busy);
        Assert.NotNull(viewModel.Plan);
        Assert.Equal(2, backups.SaveCalls);
        Assert.Contains("created", viewModel.Status);
    }

    [Fact]
    public async Task PlanBuiltBeforeANewerAssessmentIsDiscarded()
    {
        var (viewModel, workspace, backups, clock) = CreateSubject();
        var build = StartBuild(viewModel);
        await backups.FirstEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var newer = AssessmentFor(workspace.Tenant!, clock.UtcNow.AddMinutes(1));
        typeof(GovernanceWorkspace)
            .GetProperty(nameof(GovernanceWorkspace.Assessment))!
            .GetSetMethod(nonPublic: true)!
            .Invoke(workspace, new object?[] { newer });

        backups.ReleaseFirst.TrySetResult();
        await build.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(viewModel.Busy);
        Assert.Null(viewModel.Plan);
        Assert.Contains("discarded", viewModel.Status);
    }
}
