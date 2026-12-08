using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

/// <summary>
/// Which approval stages the accepted approvers cover. A plan moves Security → Compliance → CAB, so a
/// stage with no accepted approver stalls the plan there. The warning names the roles to invite.
/// </summary>
public sealed record StageCoverage(IReadOnlyList<ApprovalStage> Covered, IReadOnlyList<ApprovalStage> Missing)
{
    /// <summary>The coverage of the given approver roles, which are usually the accepted approvers.</summary>
    public static StageCoverage Of(IEnumerable<string>? roles)
    {
        var covered = new HashSet<ApprovalStage>();
        foreach (var role in roles ?? Enumerable.Empty<string>())
        {
            if (ApprovalRoleStage.For(role) is { } stage) covered.Add(stage);
        }

        return new StageCoverage(
            ApprovalWorkflow.StageOrder.Where(covered.Contains).ToArray(),
            ApprovalWorkflow.StageOrder.Where(stage => !covered.Contains(stage)).ToArray());
    }

    public bool IsComplete => Missing.Count == 0;

    public string Summary => Covered.Count == 0
        ? "No accepted approver covers a stage yet."
        : "Covered: " + string.Join(" · ",
            Covered.Select(stage => $"{ApprovalRoleStage.Label(stage)} ({ApprovalRoleStage.Describe(stage)})"));

    public string Warning => IsComplete
        ? string.Empty
        : "No accepted approver covers " + string.Join(" or ", Missing.Select(ApprovalRoleStage.Label)) +
          ". Invite " + string.Join("; ",
              Missing.Select(stage => $"{ApprovalRoleStage.Label(stage)}: {ApprovalRoleStage.Describe(stage)}")) +
          " — a plan stops at that stage until one approves it.";
}
