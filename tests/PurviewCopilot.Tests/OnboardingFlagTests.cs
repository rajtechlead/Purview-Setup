using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The first-run flag lives in the settings document. It is false for a fresh document (and for an
/// older file that predates the field), and once set it survives a store round trip so later
/// launches can skip onboarding.
/// </summary>
public class OnboardingFlagTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "pgc-onboarding-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void FreshSettingsHaveNotCompletedOnboarding()
    {
        Assert.False(new AppSettings().OnboardingCompleted);
        Assert.False(AppSettings.CreateDefault().OnboardingCompleted);
    }

    [Fact]
    public async Task CompletedFlagSurvivesASettingsRoundTrip()
    {
        using (var store = new SqliteStore(_directory, InMemorySecretProtector.Default))
        {
            var settings = await store.LoadAsync();
            Assert.False(settings.OnboardingCompleted);

            settings.OnboardingCompleted = true;
            settings.MonitoringIntervalMinutes = 15;
            await store.SaveAsync(settings);
        }

        using (var reopened = new SqliteStore(_directory, InMemorySecretProtector.Default))
        {
            var reloaded = await reopened.LoadAsync();
            Assert.True(reloaded.OnboardingCompleted);
            Assert.Equal(15, reloaded.MonitoringIntervalMinutes);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }
}
