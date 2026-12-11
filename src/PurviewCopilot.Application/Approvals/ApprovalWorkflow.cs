using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

/// <summary>
/// Per-stage quorum. Each stage needs this many approvals from distinct people before the request
/// moves on; the default of one preserves the single-approver-per-stage flow.
/// </summary>
public sealed record ApprovalPolicy(int SecurityApprovals = 1, int ComplianceApprovals = 1, int CabApprovals = 1)
{
    public const int MaxApprovalsPerStage = 9;

    public static ApprovalPolicy Default { get; } = new();

    public int For(ApprovalStage stage) => stage switch
    {
        ApprovalStage.Security => SecurityApprovals,
        ApprovalStage.Compliance => ComplianceApprovals,
        _ => CabApprovals
    };

    public void Validate()
    {
        foreach (var (stage, count) in new[]
                 {
                     (ApprovalStage.Security, SecurityApprovals),
                     (ApprovalStage.Compliance, ComplianceApprovals),
                     (ApprovalStage.Cab, CabApprovals)
                 })
        {
            if (count is < 1 or > MaxApprovalsPerStage)
            {
                throw new InvalidOperationException(
                    $"{stage} quorum must be between 1 and {MaxApprovalsPerStage} approvers (configured: {count}).");
            }
        }
    }
}

/// <summary>
/// Pure state machine for change approval: Draft → Security → Compliance → CAB → Approved.
/// Any rejection ends the request; a change request returns it to Draft for rework. A stage may
/// require several distinct approvers before it advances.
/// Keeping transitions pure makes them fully unit-testable and auditable.
/// </summary>
public static class ApprovalWorkflow
{
    /// <summary>How long a submitted approval stays valid. A stale approval must be re-submitted.</summary>
    public static readonly TimeSpan DefaultApprovalLifetime = TimeSpan.FromDays(7);

    private static readonly ApprovalStage[] Stages =
    {
        ApprovalStage.Security,
        ApprovalStage.Compliance,
        ApprovalStage.Cab
    };

    public static ApprovalRequest Start(Guid planId, IClock clock) =>
        new(Guid.NewGuid(), planId, ApprovalState.Draft, 0, Array.Empty<ApprovalEvent>(), clock.UtcNow, clock.UtcNow);

    public static ApprovalRequest Submit(
        ApprovalRequest request,
        string actor,
        IClock clock,
        string? planHash = null,
        TimeSpan? lifetime = null)
    {
        if (request.State != ApprovalState.Draft)
        {
            throw new InvalidOperationException($"Only a draft request can be submitted (current state: {request.State}).");
        }

        var requester = string.IsNullOrWhiteSpace(actor) ? "unknown" : actor.Trim();

        return request with
        {
            State = ApprovalState.PendingSecurity,
            CurrentStageIndex = 0,
            PlanHash = planHash ?? request.PlanHash,
            RequestedBy = requester,
            ExpiresUtc = clock.UtcNow + (lifetime ?? DefaultApprovalLifetime),
            UpdatedUtc = clock.UtcNow
        };
    }

    public static ApprovalRequest Decide(
        ApprovalRequest request,
        ApprovalDecision decision,
        string actor,
        string comment,
        IClock clock,
        string? currentPlanHash = null,
        ApprovalPolicy? policy = null)
    {
        var actorName = ResolveActorName(actor);
        EnsureDecisionAllowed(request, decision, actorName, currentPlanHash, clock);

        var stage = CurrentStage(request);
        var quorum = ResolveQuorum(policy);
        var earlierApprovals = ApprovalsInCurrentRound(request, stage);
        EnsureDistinctApprover(decision, stage, earlierApprovals, actorName);

        var history = HistoryWithEvent(request, decision, actorName, comment, clock, stage);
        return Apply(request, decision, history, clock, stage, earlierApprovals.Count, quorum.For(stage));
    }

    /// <summary>An empty actor is recorded as "unknown", so the history always names someone.</summary>
    private static string ResolveActorName(string actor) =>
        string.IsNullOrWhiteSpace(actor) ? "unknown" : actor.Trim();

    /// <summary>The three checks that must pass before a decision is recorded, in this order.</summary>
    private static void EnsureDecisionAllowed(
        ApprovalRequest request,
        ApprovalDecision decision,
        string actorName,
        string? currentPlanHash,
        IClock clock)
    {
        EnsureDecidable(request, clock);
        EnsurePlanUnchanged(request, currentPlanHash);
        EnsureNotSelfApproval(request, decision, actorName);
    }

    /// <summary>The policy in force, validated before any quorum is read.</summary>
    private static ApprovalPolicy ResolveQuorum(ApprovalPolicy? policy)
    {
        var quorum = policy ?? ApprovalPolicy.Default;
        quorum.Validate();
        return quorum;
    }

    /// <summary>The request must be live: not final, not a draft, and not past its expiry.</summary>
    private static void EnsureDecidable(ApprovalRequest request, IClock clock)
    {
        if (request.State is ApprovalState.Approved or ApprovalState.Rejected or ApprovalState.RolledBack)
        {
            throw new InvalidOperationException($"Request is already final ({request.State}).");
        }

        if (request.State is ApprovalState.Draft or ApprovalState.Applied)
        {
            throw new InvalidOperationException($"Request cannot be decided in state {request.State}.");
        }

        if (request.ExpiresUtc is { } expires && clock.UtcNow > expires)
        {
            throw new InvalidOperationException(
                $"The approval request expired at {expires:u}. Submit the plan again for a fresh approval.");
        }
    }

    private static void EnsurePlanUnchanged(ApprovalRequest request, string? currentPlanHash)
    {
        if (string.IsNullOrEmpty(currentPlanHash) || string.IsNullOrEmpty(request.PlanHash)) return;

        if (!string.Equals(request.PlanHash, currentPlanHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The change plan changed after approval started, so the earlier decisions were invalidated. Submit the plan again.");
        }
    }

    private static void EnsureNotSelfApproval(ApprovalRequest request, ApprovalDecision decision, string actorName)
    {
        if (decision != ApprovalDecision.Approve || string.IsNullOrEmpty(request.RequestedBy)) return;

        if (string.Equals(actorName, request.RequestedBy, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Self-approval is not allowed: the person who requested the change cannot approve it.");
        }
    }

    private static void EnsureDistinctApprover(
        ApprovalDecision decision,
        ApprovalStage stage,
        IReadOnlyList<ApprovalEvent> earlierApprovals,
        string actorName)
    {
        if (decision != ApprovalDecision.Approve) return;

        if (earlierApprovals.Any(a => string.Equals(a.Actor, actorName, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                $"{actorName} already approved the {stage} stage; quorum requires distinct approvers.");
        }
    }

    private static List<ApprovalEvent> HistoryWithEvent(
        ApprovalRequest request,
        ApprovalDecision decision,
        string actorName,
        string comment,
        IClock clock,
        ApprovalStage stage)
    {
        var approvalEvent = new ApprovalEvent(
            Guid.NewGuid(), request.PlanId, stage, decision,
            actorName,
            comment ?? string.Empty, clock.UtcNow, request.PlanHash);

        return request.History.Concat(new[] { approvalEvent }).ToList();
    }

    private static ApprovalRequest Apply(
        ApprovalRequest request,
        ApprovalDecision decision,
        List<ApprovalEvent> history,
        IClock clock,
        ApprovalStage stage,
        int earlierApprovalCount,
        int quorumForStage) =>
        decision switch
        {
            ApprovalDecision.Reject => request with
            {
                State = ApprovalState.Rejected,
                History = history,
                UpdatedUtc = clock.UtcNow
            },

            ApprovalDecision.RequestChanges => request with
            {
                State = ApprovalState.Draft,
                CurrentStageIndex = 0,
                History = history,
                UpdatedUtc = clock.UtcNow
            },

            _ => AdvanceOrHold(request, history, clock, stage, earlierApprovalCount, quorumForStage)
        };

    /// <summary>
    /// Approvals counted from the tail of the history for the current stage, stopping at the previous
    /// stage or at any non-approval. A change request therefore resets the round instead of reusing
    /// approvals from before the rework.
    /// </summary>
    private static IReadOnlyList<ApprovalEvent> ApprovalsInCurrentRound(ApprovalRequest request, ApprovalStage stage)
    {
        var approvals = new List<ApprovalEvent>();

        for (var i = request.History.Count - 1; i >= 0; i--)
        {
            var entry = request.History[i];
            if (entry.Stage != stage || entry.Decision != ApprovalDecision.Approve) break;
            approvals.Add(entry);
        }

        return approvals;
    }

    public static ApprovalRequest MarkApplied(ApprovalRequest request, IClock clock)
    {
        if (request.State != ApprovalState.Approved)
        {
            throw new InvalidOperationException("Only an approved request can be applied.");
        }

        return request with { State = ApprovalState.Applied, UpdatedUtc = clock.UtcNow };
    }

    public static ApprovalRequest MarkRolledBack(ApprovalRequest request, IClock clock) =>
        request with { State = ApprovalState.RolledBack, UpdatedUtc = clock.UtcNow };

    public static ApprovalStage CurrentStage(ApprovalRequest request) =>
        Stages[Math.Clamp(request.CurrentStageIndex, 0, Stages.Length - 1)];

    public static bool RequiresCab(Guid planId, int destructiveOperations) => planId != Guid.Empty && destructiveOperations > 0;

    private static ApprovalRequest AdvanceOrHold(
        ApprovalRequest request,
        List<ApprovalEvent> history,
        IClock clock,
        ApprovalStage stage,
        int earlierApprovals,
        int required)
    {
        if (earlierApprovals + 1 < required)
        {
            return request with { History = history, UpdatedUtc = clock.UtcNow };
        }

        return Advance(request, history, clock);
    }

    private static ApprovalRequest Advance(ApprovalRequest request, List<ApprovalEvent> history, IClock clock)
    {
        var nextIndex = request.CurrentStageIndex + 1;

        return nextIndex >= Stages.Length
            ? request with { State = ApprovalState.Approved, History = history, UpdatedUtc = clock.UtcNow }
            : request with
            {
                State = nextIndex switch
                {
                    1 => ApprovalState.PendingCompliance,
                    _ => ApprovalState.PendingCab
                },
                CurrentStageIndex = nextIndex,
                History = history,
                UpdatedUtc = clock.UtcNow
            };
    }

    public static IReadOnlyList<ApprovalStage> StageOrder => Stages;
}
