using PurviewCopilot.Application.Discovery;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class DspmReadinessTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static TenantSnapshot Snapshot() => new()
    {
        TenantId = "contoso",
        Licenses = new[] { new LicenseSku("SPE_E5", 100, 100) },
        UnifiedAuditEnabled = true
    };

    [Fact]
    public void CollectedSignalsReportEnabledAndVerified()
    {
        var snapshot = Snapshot();
        snapshot.DspmSignalsCollected = true;
        snapshot.DspmEnabled = true;
        snapshot.DspmForAiEnabled = true;

        var report = DspmReadiness.Assess(snapshot, Now);

        Assert.Equal(DspmReadinessState.EnabledAndVerified, report.State);
        Assert.Equal(DspmReadinessState.EnabledAndVerified, report.ForAiState);
        Assert.Contains(report.Evidence, e => e.Contains("E5", StringComparison.Ordinal));
    }

    [Fact]
    public void EnabledDspmWithoutAiIsOnlyConfiguredForAi()
    {
        var snapshot = Snapshot();
        snapshot.DspmSignalsCollected = true;
        snapshot.DspmEnabled = true;

        var report = DspmReadiness.Assess(snapshot, Now);

        Assert.Equal(DspmReadinessState.EnabledAndVerified, report.State);
        Assert.Equal(DspmReadinessState.NotDetected, report.ForAiState);
    }

    [Fact]
    public void NoCollectedSignalIsUnknownNotDisabled()
    {
        var report = DspmReadiness.Assess(Snapshot(), Now);

        Assert.Equal(DspmReadinessState.Unknown, report.State);
        Assert.Equal(DspmReadinessState.Unknown, report.ForAiState);
        Assert.Contains("unknown", report.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MissingLicenceOrAuditIsAPrerequisiteFailure()
    {
        var noLicence = Snapshot();
        noLicence.Licenses = Array.Empty<LicenseSku>();
        Assert.Equal(DspmReadinessState.PrerequisitesMissing,
            DspmReadiness.Assess(noLicence, Now).State);

        var noAudit = Snapshot();
        noAudit.UnifiedAuditEnabled = false;
        Assert.Equal(DspmReadinessState.PrerequisitesMissing,
            DspmReadiness.Assess(noAudit, Now).State);
    }

    [Fact]
    public void PermissionAndCloudLimitsAreReportedSeparately()
    {
        Assert.Equal(DspmReadinessState.InsufficientPermission,
            DspmReadiness.Assess(Snapshot(), Now, permissionDenied: true).State);
        Assert.Equal(DspmReadinessState.UnsupportedInCloud,
            DspmReadiness.Assess(Snapshot(), Now, unsupportedInCloud: true).State);
    }

    [Fact]
    public void FreshAttestationIsConfiguredButNotVerified()
    {
        var snapshot = Snapshot();
        snapshot.DspmEnabled = true;
        snapshot.DspmEvidenceUtc = Now.AddDays(-10);
        snapshot.DspmAttestedBy = "Raj Raja";
        snapshot.DspmEvidenceSource = "Purview portal";
        snapshot.DspmEvidenceUri = "https://purview.microsoft.com/dspm";
        snapshot.DspmAttestationNote = "DSPM hub active; AI monitoring not enabled.";

        var report = DspmReadiness.Assess(snapshot, Now);

        Assert.Equal(DspmReadinessState.ConfiguredButNotVerified, report.State);
        Assert.Equal(DspmReadinessState.NotDetected, report.ForAiState);
        Assert.Contains(report.Evidence, e => e.Contains("Raj Raja", StringComparison.Ordinal));
    }

    [Fact]
    public void AttestationOlderThanNinetyDaysIsStale()
    {
        var snapshot = Snapshot();
        snapshot.DspmEnabled = true;
        snapshot.DspmEvidenceUtc = Now.AddDays(-91);
        snapshot.DspmAttestedBy = "Raj Raja";

        Assert.Equal(DspmReadinessState.StaleEvidence, DspmReadiness.Assess(snapshot, Now).State);
    }

    [Fact]
    public void CollectedFalseSignalsAreNotDetected()
    {
        var snapshot = Snapshot();
        snapshot.DspmSignalsCollected = true;

        var report = DspmReadiness.Assess(snapshot, Now);

        Assert.Equal(DspmReadinessState.NotDetected, report.State);
        Assert.Equal(DspmReadinessState.NotDetected, report.ForAiState);
    }

    [Fact]
    public void ModuleWarnsWhenUnknownAndFailsOnlyWhenCollectedFalse()
    {
        var unknown = ModuleCatalog.All.Single(r => r.Id == "DSP-01").ToFinding(Snapshot());
        Assert.Equal(FindingStatus.Warning, unknown.Status);

        var collected = Snapshot();
        collected.DspmSignalsCollected = true;
        var notDetected = ModuleCatalog.All.Single(r => r.Id == "DSP-01").ToFinding(collected);
        Assert.Equal(FindingStatus.Fail, notDetected.Status);

        var present = Snapshot();
        present.DspmSignalsCollected = true;
        present.DspmEnabled = true;
        var enabled = ModuleCatalog.All.Single(r => r.Id == "DSP-01").ToFinding(present);
        Assert.Equal(FindingStatus.Pass, enabled.Status);
    }
}
