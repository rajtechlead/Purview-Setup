using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Approvals;

namespace PurviewCopilot.Application.Settings;

/// <summary>
/// Loads and saves the per-stage approval quorum without a WPF host, so the Settings view model only
/// copies values. Saving validates before mutating the settings document; an invalid quorum throws
/// and leaves the previously persisted policy in place.
/// </summary>
public sealed class ApprovalQuorumEditor
{
    public int SecurityApprovals { get; set; } = ApprovalPolicy.Default.SecurityApprovals;
    public int ComplianceApprovals { get; set; } = ApprovalPolicy.Default.ComplianceApprovals;
    public int CabApprovals { get; set; } = ApprovalPolicy.Default.CabApprovals;

    /// <summary>Reads the persisted quorum into the editor.</summary>
    public ApprovalQuorumEditor Load(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var policy = settings.ApprovalPolicy;
        SecurityApprovals = policy.SecurityApprovals;
        ComplianceApprovals = policy.ComplianceApprovals;
        CabApprovals = policy.CabApprovals;
        return this;
    }

    /// <summary>Validates the edited quorum and writes it to the settings document.</summary>
    public ApprovalPolicy Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var policy = new ApprovalPolicy(SecurityApprovals, ComplianceApprovals, CabApprovals);
        policy.Validate();
        settings.ApprovalPolicy = policy;
        return policy;
    }
}
