using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

/// <summary>
/// Which approval stage an invited approver's role decides. A mailed decision counts only for the
/// stage its role belongs to: a business owner belongs to the CAB stage, so their approval cannot
/// satisfy the security gate. The roles are the recommended approver roles from
/// <see cref="Auth.SeparationOfDuties"/>, mapped so each stage has at least one owner.
/// </summary>
public static class ApprovalRolePolicy
{
    private static readonly Dictionary<string, ApprovalStage> ByRole = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Risk Officer"] = ApprovalStage.Security,
        ["Compliance Officer"] = ApprovalStage.Compliance,
        ["Change Manager"] = ApprovalStage.Cab,
        ["CAB Member"] = ApprovalStage.Cab,
        ["Governance Officer"] = ApprovalStage.Cab,
        ["Business Owner"] = ApprovalStage.Cab
    };

    /// <summary>The stage this role decides, or null when the role is not an approver role.</summary>
    public static ApprovalStage? StageFor(string? role) =>
        string.IsNullOrWhiteSpace(role) ? null : ByRole.GetValueOrDefault(role.Trim());

    public static IReadOnlyList<string> RolesFor(ApprovalStage stage) =>
        ByRole.Where(pair => pair.Value == stage).Select(pair => pair.Key).ToArray();

    /// <summary>The roles that may decide a stage, in words a mail recipient and an operator can read.</summary>
    public static string Describe(ApprovalStage stage) => string.Join(", ", RolesFor(stage));
}
