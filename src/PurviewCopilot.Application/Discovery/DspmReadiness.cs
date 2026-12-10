using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Discovery;

/// <summary>
/// How much is actually known about DSPM enablement. Unknown is never treated as disabled: the
/// absence of a supported tenant flag is not evidence that the feature is off.
/// </summary>
public enum DspmReadinessState
{
    EnabledAndVerified,
    ConfiguredButNotVerified,
    PrerequisitesMissing,
    NotDetected,
    Unknown,
    UnsupportedInCloud,
    InsufficientPermission,
    StaleEvidence
}

public sealed record DspmReadinessReport(
    DspmReadinessState State,
    DspmReadinessState ForAiState,
    string Summary,
    IReadOnlyList<string> Evidence);

/// <summary>
/// Builds a DSPM/DSPM-for-AI readiness assessment only from independently sourced facts: the
/// licence, audit status, collected tenant signals and an attributed admin attestation. There is no
/// invented "tenantHasDspm" flag; when no supported signal can be read the state is Unknown.
/// </summary>
public static class DspmReadiness
{
    public static readonly TimeSpan MaximumEvidenceAge = TimeSpan.FromDays(90);

    public static DspmReadinessReport Assess(
        TenantSnapshot snapshot,
        DateTimeOffset? now = null,
        bool unsupportedInCloud = false,
        bool permissionDenied = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var at = now ?? DateTimeOffset.UtcNow;

        var evidence = new List<string>();
        var licensed = snapshot.IsE5Class;
        AddPrerequisiteEvidence(evidence, snapshot, licensed);

        var hasAttestation = HasAttestation(snapshot);
        if (hasAttestation)
        {
            evidence.Add($"Evidence from {DescribeSource(snapshot)} recorded {snapshot.DspmEvidenceUtc:u}.");
        }

        var unavailable = UnavailableState(snapshot, at, hasAttestation, unsupportedInCloud, permissionDenied, licensed);
        if (unavailable is not DspmReadinessState.EnabledAndVerified)
        {
            return Build(unavailable, unavailable,
                $"DSPM readiness is {Humanize(unavailable)}.", evidence);
        }

        if (!snapshot.DspmSignalsCollected && !hasAttestation)
        {
            evidence.Add("No supported DSPM signal was collected; enablement is not verified.");
            return Build(DspmReadinessState.Unknown, DspmReadinessState.Unknown,
                "DSPM enablement is unknown: no supported tenant signal or attestation is available.", evidence);
        }

        AddAttestationEvidence(evidence, snapshot, hasAttestation);

        var state = ResolveState(snapshot.DspmEnabled, hasAttestation);
        var aiState = ResolveState(snapshot.DspmForAiEnabled, hasAttestation);

        return Build(state, aiState,
            $"DSPM is {Humanize(state)}; DSPM for AI is {Humanize(aiState)}.", evidence);
    }

    private static void AddPrerequisiteEvidence(List<string> evidence, TenantSnapshot snapshot, bool licensed)
    {
        evidence.Add(licensed
            ? "E5/A5/G5-class licence present."
            : "No E5/A5/G5-class licence found.");
        evidence.Add(snapshot.UnifiedAuditEnabled
            ? "Unified audit log is enabled."
            : "Unified audit log is not enabled.");
    }

    private static bool HasAttestation(TenantSnapshot snapshot) =>
        snapshot.DspmEvidenceUtc is not null &&
        (!string.IsNullOrWhiteSpace(snapshot.DspmAttestedBy) ||
         !string.IsNullOrWhiteSpace(snapshot.DspmEvidenceSource));

    private static void AddAttestationEvidence(List<string> evidence, TenantSnapshot snapshot, bool hasAttestation)
    {
        if (!hasAttestation) return;

        evidence.Add($"Attested by {snapshot.DspmAttestedBy} via {DescribeSource(snapshot)}.");
        evidence.Add(snapshot.DspmAttestationNote);
    }

    private static DspmReadinessState UnavailableState(
        TenantSnapshot snapshot,
        DateTimeOffset at,
        bool hasAttestation,
        bool unsupportedInCloud,
        bool permissionDenied,
        bool licensed)
    {
        if (unsupportedInCloud) return DspmReadinessState.UnsupportedInCloud;
        if (permissionDenied) return DspmReadinessState.InsufficientPermission;
        if (!licensed || !snapshot.UnifiedAuditEnabled) return DspmReadinessState.PrerequisitesMissing;
        if (hasAttestation && at - snapshot.DspmEvidenceUtc!.Value > MaximumEvidenceAge)
        {
            return DspmReadinessState.StaleEvidence;
        }

        return DspmReadinessState.EnabledAndVerified;
    }

    private static DspmReadinessState ResolveState(bool enabled, bool hasAttestation) => enabled
        ? hasAttestation ? DspmReadinessState.ConfiguredButNotVerified : DspmReadinessState.EnabledAndVerified
        : DspmReadinessState.NotDetected;

    private static DspmReadinessReport Build(
        DspmReadinessState state,
        DspmReadinessState forAi,
        string summary,
        List<string> evidence) =>
        new(state, forAi, summary, evidence.Where(e => !string.IsNullOrWhiteSpace(e)).ToArray());

    private static string DescribeSource(TenantSnapshot snapshot) =>
        string.IsNullOrWhiteSpace(snapshot.DspmEvidenceSource)
            ? "admin attestation"
            : string.IsNullOrWhiteSpace(snapshot.DspmEvidenceUri)
                ? snapshot.DspmEvidenceSource
                : $"{snapshot.DspmEvidenceSource} ({snapshot.DspmEvidenceUri})";

    private static string Humanize(DspmReadinessState state) => state switch
    {
        DspmReadinessState.EnabledAndVerified => "enabled and verified",
        DspmReadinessState.ConfiguredButNotVerified => "configured but not verified",
        DspmReadinessState.PrerequisitesMissing => "missing licence or audit prerequisites",
        DspmReadinessState.NotDetected => "not detected",
        DspmReadinessState.Unknown => "unknown",
        DspmReadinessState.UnsupportedInCloud => "unsupported in this cloud",
        DspmReadinessState.InsufficientPermission => "unreadable with current permission",
        DspmReadinessState.StaleEvidence => "based on stale evidence",
        _ => state.ToString()
    };
}
