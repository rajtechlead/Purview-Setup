using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

public class CertificateExpiryWarningWindowTests
{
    private sealed class InMemorySettingsStore : ISettingsStore
    {
        public AppSettings Settings { get; private set; } = AppSettings.CreateDefault();
        public int Saves { get; private set; }

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Settings);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Settings = settings;
            Saves++;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Load_ReadsThePersistedWarningWindow()
    {
        var store = new InMemorySettingsStore();
        var saved = AppSettings.CreateDefault();
        saved.CertificateExpiryWarningDays = 45;
        await store.SaveAsync(saved);

        var window = new CertificateExpiryWarningWindow();
        var loaded = await store.LoadAsync();

        Assert.Equal(45, window.Load(loaded));
        Assert.Equal(45, window.Days);
    }

    [Fact]
    public async Task Save_WritesTheEditedValueBackToSettingsAndTheStore()
    {
        var store = new InMemorySettingsStore();
        var settings = await store.LoadAsync();
        var window = new CertificateExpiryWarningWindow();
        window.Load(settings);

        window.Save(settings, 90);
        Assert.Equal(90, settings.CertificateExpiryWarningDays);
        Assert.Equal(90, window.Days);

        await store.SaveAsync(settings);

        Assert.Equal(1, store.Saves);
        Assert.Equal(90, (await store.LoadAsync()).CertificateExpiryWarningDays);
    }

    [Fact]
    public void NegativeWindowsAreClampedToZeroOnLoadAndSave()
    {
        var settings = AppSettings.CreateDefault();
        settings.CertificateExpiryWarningDays = -5;

        var window = new CertificateExpiryWarningWindow();

        Assert.Equal(0, window.Load(settings));
        window.Save(settings, -1);
        Assert.Equal(0, settings.CertificateExpiryWarningDays);
        Assert.Equal(0, window.Days);
    }

    [Fact]
    public void DefaultMatchesTheSettingsDefault()
    {
        Assert.Equal(
            AppSettings.CreateDefault().CertificateExpiryWarningDays,
            CertificateExpiryWarningWindow.DefaultDays);
    }
}
