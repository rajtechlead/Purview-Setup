using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The Assessment page has one data-source switch. These tests drive the view model, so the saved
/// choice, the restore on refresh, the run that uses the sample tenant and the guard against a newer
/// settings save are all proved without the WPF window.
/// </summary>
public class AssessmentDataSourceTests
{
    private sealed class RoundTripSettingsStore : ISettingsStore
    {
        private readonly object _gate = new();

        public AppSettings Current { get; set; } = new() { DefaultMode = DeploymentMode.GuidedDeployment };

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
        {
            lock (_gate) return Task.FromResult(Current);
        }

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            lock (_gate) Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    }

    private sealed class EmptyProfileStore : ITenantProfileStore
    {
        public Task SaveAsync(TenantProfile profile, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<TenantProfile>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<TenantProfile>>(Array.Empty<TenantProfile>());

        public Task DeleteAsync(string tenantId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NullAuditLog : IAuditLog
    {
        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Array.Empty<AuditEntry>());

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, 0, null, "ok"));
    }

    private sealed class EmptyActionStore : IFindingActionStore
    {
        public Task SaveAsync(FindingAction action, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<FindingAction>> ListAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FindingAction>>(Array.Empty<FindingAction>());
    }

    private sealed class Subject
    {
        public required GovernanceWorkspace Workspace { get; init; }
        public required RoundTripSettingsStore Settings { get; init; }
        public required TestTenantCollector Collector { get; init; }
        public required AssessmentViewModel ViewModel { get; init; }
    }

    private static Subject CreateSubject(AppSettings? saved = null)
    {
        var clock = new TestClock();
        var settings = new RoundTripSettingsStore();
        if (saved is not null) settings.Current = saved;

        var collector = new TestTenantCollector();
        var assessments = new TestAssessmentStore();
        var audit = new NullAuditLog();
        var workspace = new GovernanceWorkspace(
            collector,
            new AssessmentService(collector, new ModuleRegistry(), assessments, audit, clock),
            new ChangePlanBuilder(clock),
            new BackupService(new TestBackupStore(), clock),
            assessments,
            new EmptyProfileStore(),
            new TestPlanStore(),
            null!,
            Array.Empty<IReportExporter>(),
            settings,
            null!,
            audit,
            clock);

        var viewModel = new AssessmentViewModel(workspace, settings, new EmptyActionStore(), clock);

        return new Subject { Workspace = workspace, Settings = settings, Collector = collector, ViewModel = viewModel };
    }

    private static async Task WaitUntil(Func<bool> condition, string failure)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return;
            await Task.Delay(20);
        }

        Assert.Fail(failure);
    }

    [Fact]
    public async Task TurningTheSwitchOnSavesTheChoice()
    {
        var subject = CreateSubject();

        subject.ViewModel.IsDemoMode = true;

        await WaitUntil(() => subject.Settings.Current.DemoDataEnabled, "The demo choice was not saved.");
    }

    [Fact]
    public async Task ARefreshRestoresTheSavedChoice()
    {
        var saved = new AppSettings { DefaultMode = DeploymentMode.GuidedDeployment, DemoDataEnabled = true };
        var subject = CreateSubject(saved);

        await subject.ViewModel.RefreshAsync();

        Assert.True(subject.ViewModel.IsDemoMode);
        Assert.Contains("Demo data", subject.ViewModel.DataSourceText);
    }

    [Fact]
    public async Task TheSwitchDoesNotOverwriteANewerSettingsSave()
    {
        var subject = CreateSubject();

        // The Settings page saves a newer connection while the Assessment page holds an older copy.
        var newer = await subject.Settings.LoadAsync();
        newer.Auth = new AuthConfiguration(
            AuthMode.Certificate,
            "11111111-1111-1111-1111-111111111111",
            "22222222-2222-2222-2222-222222222222",
            "newer-thumbprint",
            null,
            null);
        await subject.Settings.SaveAsync(newer);

        subject.ViewModel.IsDemoMode = true;

        await WaitUntil(() => subject.Settings.Current.DemoDataEnabled, "The demo choice was not saved.");
        Assert.Equal("11111111-1111-1111-1111-111111111111", subject.Settings.Current.Auth.TenantId);
        Assert.Equal("newer-thumbprint", subject.Settings.Current.Auth.CertificateThumbprint);
    }

    [Fact]
    public async Task TheRunUsesTheSampleTenantWhenTheSwitchIsOn()
    {
        var subject = CreateSubject();
        subject.ViewModel.IsDemoMode = true;

        subject.ViewModel.RunLiveCommand.Execute(null);

        await WaitUntil(
            () => subject.Workspace.Assessment is not null && subject.ViewModel.Findings.Count > 0,
            "The run with the switch on produced no findings.");

        Assert.Equal(0, subject.Collector.Calls);
        Assert.Equal(DemoTenant.Create().TenantId, subject.Workspace.Assessment!.TenantId);
        Assert.StartsWith("Completed ", subject.ViewModel.Status, StringComparison.Ordinal);
    }
}
