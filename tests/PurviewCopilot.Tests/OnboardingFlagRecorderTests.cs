using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Onboarding;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The first-run flag is not a control, but losing it silently is still a bug: these tests pin the
/// contract that a completed onboarding reports a real save, reports a failed one in words, and
/// leaves the flag unrecorded so the next attempt retries.
/// </summary>
public class OnboardingFlagRecorderTests
{
    [Fact]
    public async Task RecordsTheFlagOnceAndReportsIt()
    {
        var store = new FlakySettingsStore();
        var recorder = new OnboardingFlagRecorder(store);

        var first = await recorder.RecordAsync();
        Assert.True(first.Persisted);
        Assert.False(first.AlreadyRecorded);
        Assert.Contains("saved", first.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True((await store.LoadAsync()).OnboardingCompleted);
        Assert.Equal(1, store.Saves);

        var second = await recorder.RecordAsync();
        Assert.True(second.Persisted);
        Assert.True(second.AlreadyRecorded);
        Assert.Contains("already recorded", second.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, store.Saves);
    }

    [Fact]
    public async Task FailedSaveIsReportedAndTheFlagIsRetried()
    {
        var store = new FlakySettingsStore { FailNextSave = true };
        var recorder = new OnboardingFlagRecorder(store);

        var failed = await recorder.RecordAsync();
        Assert.False(failed.Persisted);
        Assert.False(failed.AlreadyRecorded);
        Assert.Contains("could not be saved", failed.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("retried", failed.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("disk is read-only", failed.Message, StringComparison.Ordinal);
        Assert.False((await store.LoadAsync()).OnboardingCompleted);

        var retried = await recorder.RecordAsync();
        Assert.True(retried.Persisted);
        Assert.False(retried.AlreadyRecorded);
        Assert.Equal(2, store.Saves);
        Assert.True((await store.LoadAsync()).OnboardingCompleted);
    }

    [Fact]
    public async Task FailedLoadIsReportedRatherThanThrown()
    {
        var recorder = new OnboardingFlagRecorder(new FlakySettingsStore { FailLoad = true });

        var result = await recorder.RecordAsync();

        Assert.False(result.Persisted);
        Assert.Contains("could not be saved", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("settings are unavailable", result.Message, StringComparison.Ordinal);
    }

    private sealed class FlakySettingsStore : ISettingsStore
    {
        private AppSettings _settings = new();

        public int Saves { get; private set; }

        public bool FailNextSave { get; set; }

        public bool FailLoad { get; set; }

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            FailLoad
                ? Task.FromException<AppSettings>(new IOException("settings are unavailable"))
                : Task.FromResult(Clone());

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Saves++;
            if (FailNextSave)
            {
                FailNextSave = false;
                return Task.FromException(new IOException("disk is read-only"));
            }

            _settings = settings;
            return Task.CompletedTask;
        }

        private AppSettings Clone() => _settings with { };
    }
}
