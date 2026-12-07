using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

public class CertificateLifecyclePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 0, 0, 0, TimeSpan.Zero);

    private static CertificateInfo Certificate(DateTimeOffset notAfter) =>
        new("THUMB", "CN=Purview Deployment & Governance Assistant", "CN=Self", Now.AddMonths(-11), notAfter, true, "CurrentUser\\My");

    [Fact]
    public void DefaultLifetimeIsTwelveMonths()
    {
        Assert.Equal(12, CertificateLifecyclePolicy.DefaultValidityMonths);
        Assert.Contains(12, CertificateLifecyclePolicy.SupportedValidityMonths);
    }

    [Theory]
    [InlineData(120, CertificateLifetimeState.Healthy)]
    [InlineData(31, CertificateLifetimeState.Healthy)]
    [InlineData(30, CertificateLifetimeState.Expiring)]
    [InlineData(1, CertificateLifetimeState.Expiring)]
    [InlineData(0, CertificateLifetimeState.Expired)]
    [InlineData(-5, CertificateLifetimeState.Expired)]
    public void LifetimeStateFollowsTheRotationLead(int daysRemaining, CertificateLifetimeState expected)
    {
        Assert.Equal(expected, CertificateLifecyclePolicy.Evaluate(Certificate(Now.AddDays(daysRemaining)), Now));
    }

    [Fact]
    public void ExpiryWarningUsesTheConfiguredThreshold()
    {
        Assert.Equal(30, AppSettings.CreateDefault().CertificateExpiryWarningDays);

        var certificates = new[]
        {
            Certificate(Now.AddDays(10)),
            Certificate(Now.AddDays(60)),
            Certificate(Now.AddDays(120))
        };

        var thirtyDays = CertificateLifecyclePolicy.BuildExpiryWarning(certificates, 30, Now);
        Assert.Contains("1 certificate(s) expire within 30 days", thirtyDays, StringComparison.Ordinal);
        Assert.Contains(Now.AddDays(10).ToString("yyyy-MM-dd"), thirtyDays, StringComparison.Ordinal);
        Assert.DoesNotContain(Now.AddDays(60).ToString("yyyy-MM-dd"), thirtyDays, StringComparison.Ordinal);

        var ninetyDays = CertificateLifecyclePolicy.BuildExpiryWarning(certificates, 90, Now);
        Assert.Contains("2 certificate(s) expire within 90 days", ninetyDays, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CertificateExpiryWarningDays_RoundTripsThroughTheSettingsStore()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"pgc-settings-{Guid.NewGuid():N}");
        try
        {
            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);
            var settings = AppSettings.CreateDefault();
            settings.CertificateExpiryWarningDays = 45;

            await store.SaveAsync(settings);
            var loaded = await store.LoadAsync();

            Assert.Equal(45, loaded.CertificateExpiryWarningDays);
        }
        finally
        {
            TempDirectory.Delete(directory);
        }
    }

    [Fact]
    public void ExpiryWarningSaysWhenNothingExpires()
    {
        var warning = CertificateLifecyclePolicy.BuildExpiryWarning(
            new[] { Certificate(Now.AddDays(31)), Certificate(Now.AddDays(365)) }, 30, Now);

        Assert.Equal("No certificate expires within 30 days.", warning);
    }

    [Fact]
    public void ExpiryThresholdIncludesTheBoundaryAndRejectsNegativeWindows()
    {
        var certificate = Certificate(Now.AddDays(30));

        Assert.True(certificate.IsExpiringBy(Now, 30));
        Assert.False(certificate.IsExpiringBy(Now, 29));
        Assert.Equal("No certificate expires within 0 days.",
            CertificateLifecyclePolicy.BuildExpiryWarning(new[] { certificate }, -5, Now));
    }

    [Fact]
    public void RotationIsUrgentInsideTheLeadWindow()
    {
        Assert.False(CertificateLifecyclePolicy.PlanRotation("CN=x", Certificate(Now.AddDays(90)), Now).Required);
        Assert.True(CertificateLifecyclePolicy.PlanRotation("CN=x", Certificate(Now.AddDays(10)), Now).Required);
        Assert.True(CertificateLifecyclePolicy.PlanRotation("CN=x", Certificate(Now.AddDays(-1)), Now).Required);
    }

    [Fact]
    public void RotationKeepsAnOverlapBeforeRetiringTheOldKey()
    {
        var plan = CertificateLifecyclePolicy.PlanRotation("CN=x", Certificate(Now.AddDays(5)), Now);

        Assert.Equal(Now.AddDays(CertificateLifecyclePolicy.MinimumOverlapDays), plan.RetireOldAfterUtc);
        Assert.Contains(plan.Steps, s => s.Contains("additional keyCredential", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, s => s.Contains("Validate authentication", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, s => s.Contains("at least 7 days", StringComparison.Ordinal));

        var retire = Array.FindIndex(plan.Steps.ToArray(), s => s.StartsWith("Retire", StringComparison.Ordinal));
        var add = Array.FindIndex(plan.Steps.ToArray(), s => s.Contains("Upload", StringComparison.Ordinal));
        Assert.True(add < retire, "The replacement must be added before the old key is retired.");
    }

    [Fact]
    public void RetirementIsAnchoredToTheRotationStartNotTheOldExpiry()
    {
        var plan = CertificateLifecyclePolicy.PlanRotation("CN=x", Certificate(Now.AddDays(200)), Now);

        Assert.Equal(Now.AddDays(CertificateLifecyclePolicy.MinimumOverlapDays), plan.RetireOldAfterUtc);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(12, false)]
    [InlineData(24, false)]
    [InlineData(36, true)]
    [InlineData(120, true)]
    public void SupportedLifetimesValidate(int months, bool acknowledged)
    {
        CertificateLifecyclePolicy.ValidateLifetime(months, acknowledged);
    }

    [Theory]
    [InlineData(36)]
    [InlineData(60)]
    [InlineData(120)]
    public void LongLifetimesRequireAcknowledgement(int months)
    {
        Assert.Throws<InvalidOperationException>(() => CertificateLifecyclePolicy.ValidateLifetime(months, false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(18)]
    [InlineData(121)]
    public void UnsupportedLifetimesAreRejected(int months)
    {
        Assert.Throws<InvalidOperationException>(() => CertificateLifecyclePolicy.ValidateLifetime(months, true));
    }
}
