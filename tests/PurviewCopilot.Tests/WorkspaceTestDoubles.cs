using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Tests;

internal sealed class TestSettingsStore : ISettingsStore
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

internal sealed class TestBackupStore : IBackupStore
{
    private int _saveCalls;

    public bool BlockSave { get; init; }
    public TaskCompletionSource FirstEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource SecondEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseSecond { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Entered => FirstEntered;
    public TaskCompletionSource Release => ReleaseFirst;
    public int SaveCalls => Volatile.Read(ref _saveCalls);

    public async Task SaveAsync(ConfigurationBackup backup, CancellationToken cancellationToken = default)
    {
        var call = Interlocked.Increment(ref _saveCalls);
        if (!BlockSave) return;

        var entered = call == 1 ? FirstEntered : SecondEntered;
        var release = call == 1 ? ReleaseFirst : ReleaseSecond;
        entered.TrySetResult();
        await release.Task.WaitAsync(cancellationToken);
    }

    public Task<ConfigurationBackup?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ConfigurationBackup?>(null);

    public Task<IReadOnlyList<ConfigurationBackup>> ListAsync(
        string tenantId, int take = 20, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ConfigurationBackup>>(Array.Empty<ConfigurationBackup>());
}

internal sealed class TestAssessmentStore : IAssessmentStore
{
    private int _saveCalls;

    public bool BlockSave { get; init; }
    public TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int SaveCalls => Volatile.Read(ref _saveCalls);

    public async Task SaveAsync(AssessmentResult result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _saveCalls);
        if (!BlockSave) return;

        SaveEntered.TrySetResult();
        await ReleaseSave.Task.WaitAsync(cancellationToken);
    }

    public Task<AssessmentResult?> GetLatestAsync(string tenantId, CancellationToken cancellationToken = default) =>
        Task.FromResult<AssessmentResult?>(null);

    public Task<IReadOnlyList<AssessmentResult>> ListAsync(
        string tenantId, int take = 50, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AssessmentResult>>(Array.Empty<AssessmentResult>());
}

internal sealed class TestPlanStore : IChangePlanStore
{
    private int _saveCalls;

    public bool BlockSave { get; init; }
    public TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseSave { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int SaveCalls => Volatile.Read(ref _saveCalls);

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

internal sealed class TestTenantCollector : ITenantCollector
{
    private int _calls;

    public bool Block { get; init; }
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Calls => Volatile.Read(ref _calls);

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
