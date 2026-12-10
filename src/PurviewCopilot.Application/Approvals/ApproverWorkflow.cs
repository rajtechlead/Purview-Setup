using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

public sealed record ApproverInviteResult(bool Succeeded, string Message, ApproverInvitation? Invitation = null, string? Token = null)
{
    public static ApproverInviteResult Failed(string message) => new(false, message);
}

/// <summary>Where a decision came from and what the approver said about it.</summary>
public sealed record DecisionNote(string Source, string Comment);

public sealed record ApproverDecisionResult(bool Succeeded, string Message, ApproverDecisionRecord? Decision = null)
{
    public static ApproverDecisionResult Failed(string message) => new(false, message);
}

/// <summary>
/// Invites tenant users as approvers, verifies them against the directory, and records the approval or
/// denial they send back. Every transition is written to the hash-chained audit log, and a decision is
/// accepted once per approver per plan, whichever channel delivered it.
/// </summary>
public sealed class ApproverWorkflow
{
    /// <summary>Audit action when a decision is rejected before it is recorded.</summary>
    private const string ApprovalDecisionRefusedAction = "ApprovalDecisionRefused";

    public const int InvitationValidDays = 14;

    private readonly IApproverStore _store;
    private readonly IAuditLog _audit;
    private readonly IClock _clock;
    private readonly IApprovalStore? _approvals;

    public ApproverWorkflow(IApproverStore store, IAuditLog audit, IClock clock, IApprovalStore? approvals = null)
    {
        _store = store;
        _audit = audit;
        _clock = clock;
        _approvals = approvals;
    }

    /// <summary>
    /// The quorum a mailed decision has to satisfy. The page sets this from the saved settings so a
    /// configured two-person stage is not waved through by one approver replying.
    /// </summary>
    public ApprovalPolicy Policy { get; set; } = ApprovalPolicy.Default;

    public async Task<ApproverInviteResult> InviteAsync(
        string tenantId,
        TenantUser user,
        string role,
        string actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return ApproverInviteResult.Failed("Connect a tenant before inviting an approver.");
        }

        var upn = user.UserPrincipalName?.Trim() ?? string.Empty;
        if (upn.Length == 0 || !upn.Contains('@', StringComparison.Ordinal))
        {
            return ApproverInviteResult.Failed("The selected user has no user principal name; approvers are addressed by mail.");
        }

        if (!SeparationOfDuties.IsRecommendedRole(role))
        {
            return ApproverInviteResult.Failed(
                $"{role} cannot approve a change they can also administer. Use a change manager, CAB member, " +
                "governance/compliance/risk officer or business owner.");
        }

        if (!user.AccountEnabled)
        {
            return ApproverInviteResult.Failed($"{upn} is disabled in the tenant, so it cannot approve.");
        }

        var existing = await _store.ListInvitationsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (existing.FirstOrDefault(i => string.Equals(i.Upn, upn, StringComparison.OrdinalIgnoreCase)) is { } invitation)
        {
            return ApproverInviteResult.Failed(
                $"{upn} is already an invited approver ({invitation.Role}, {invitation.Status}).");
        }

        var token = ApprovalToken.Create();
        var created = new ApproverInvitation(
            Guid.NewGuid(),
            tenantId.Trim(),
            upn,
            string.IsNullOrWhiteSpace(user.DisplayName) ? upn : user.DisplayName.Trim(),
            role.Trim(),
            ApproverStatus.Invited,
            ApprovalToken.Hash(token),
            _clock.UtcNow);

        await _store.SaveInvitationAsync(created, cancellationToken).ConfigureAwait(false);
        await AuditAsync(actor, "ApproverInvited", upn, $"{created.TenantId}; role={created.Role}", cancellationToken)
            .ConfigureAwait(false);

        return new ApproverInviteResult(true, $"Invited {upn} as {created.Role}.", created, token);
    }

    /// <summary>The invited user follows the link in the invitation mail; the token is single-use per person.</summary>
    public async Task<ApproverInviteResult> AcceptAsync(
        string tenantId,
        string invitationToken,
        string actor,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(invitationToken))
        {
            return ApproverInviteResult.Failed("An invitation link is required.");
        }

        var hash = ApprovalToken.Hash(invitationToken.Trim());
        var invitations = await _store.ListInvitationsAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var match = invitations.FirstOrDefault(i => ApprovalToken.HashMatches(i.TokenHash, hash));

        if (match is null)
        {
            return ApproverInviteResult.Failed("The invitation link is not valid for the connected tenant.");
        }

        if (match.Status is ApproverStatus.Accepted or ApproverStatus.Verified)
        {
            return new ApproverInviteResult(true, $"{match.Upn} has already accepted the invitation.", match);
        }

        if (match.Status == ApproverStatus.Declined)
        {
            return ApproverInviteResult.Failed($"{match.Upn} declined the invitation; invite again in the tenant.");
        }

        if (_clock.UtcNow - match.InvitedUtc > TimeSpan.FromDays(InvitationValidDays))
        {
            return ApproverInviteResult.Failed("The invitation has expired; invite the approver again.");
        }

        var accepted = match with { Status = ApproverStatus.Accepted, AcceptedUtc = _clock.UtcNow };
        await _store.SaveInvitationAsync(accepted, cancellationToken).ConfigureAwait(false);
        await AuditAsync(actor, "ApproverAccepted", accepted.Upn, $"role={accepted.Role}", cancellationToken)
            .ConfigureAwait(false);

        return new ApproverInviteResult(true, $"{accepted.Upn} accepted the invitation.", accepted);
    }

    /// <summary>
    /// The directory is the authority: an approver is verified only while the account still exists,
    /// is enabled and is the same UPN that was invited.
    /// </summary>
    public async Task<ApproverInviteResult> VerifyAsync(
        ApproverInvitation invitation,
        TenantUser? directoryUser,
        string actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invitation);

        if (invitation.Status == ApproverStatus.Invited)
        {
            return ApproverInviteResult.Failed($"{invitation.Upn} has not accepted the invitation yet.");
        }

        if (directoryUser is null)
        {
            return ApproverInviteResult.Failed($"{invitation.Upn} is no longer in the connected tenant's directory.");
        }

        if (!string.Equals(directoryUser.UserPrincipalName?.Trim(), invitation.Upn, StringComparison.OrdinalIgnoreCase))
        {
            return ApproverInviteResult.Failed("The directory record does not match the invited user principal name.");
        }

        if (!directoryUser.AccountEnabled)
        {
            return ApproverInviteResult.Failed($"{invitation.Upn} is disabled in the tenant, so it cannot approve.");
        }

        var verified = invitation with { Status = ApproverStatus.Verified, VerifiedUtc = _clock.UtcNow };
        await _store.SaveInvitationAsync(verified, cancellationToken).ConfigureAwait(false);
        await AuditAsync(actor, "ApproverVerified", verified.Upn, $"role={verified.Role}", cancellationToken)
            .ConfigureAwait(false);

        return new ApproverInviteResult(true, $"{verified.Upn} is verified and can receive approval requests.", verified);
    }

    public Task<IReadOnlyList<ApproverInvitation>> ListAsync(string tenantId, CancellationToken cancellationToken = default) =>
        _store.ListInvitationsAsync(tenantId, cancellationToken);

    public Task<IReadOnlyList<ApproverDecisionRecord>> DecisionsAsync(string tenantId, CancellationToken cancellationToken = default) =>
        _store.ListDecisionsAsync(tenantId, cancellationToken);

    /// <summary>The one place a decision is written, whatever channel it arrived through.</summary>
    public async Task<ApproverDecisionResult> RecordDecisionAsync(
        ApproverInvitation invitation,
        ChangePlan plan,
        string planHash,
        ApprovalDecision decision,
        DecisionNote note,
        string actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        ArgumentNullException.ThrowIfNull(plan);

        var refusal = await RefuseInvalidInvitationAsync(invitation, plan, actor, cancellationToken).ConfigureAwait(false);
        if (refusal is not null) return refusal;

        // Nothing is recorded until the approval workflow accepts the decision. A wrong stage, a
        // request that was never submitted or has expired, a plan that changed after approval
        // started, and a self-approval are all refusals: the approver keeps their one decision and
        // the same link works once the plan is ready for it.
        var gate = await CheckApprovalGateAsync(invitation, plan, planHash, decision, note.Comment, actor, cancellationToken)
            .ConfigureAwait(false);
        if (gate.Refusal is not null) return gate.Refusal;

        var record = new ApproverDecisionRecord(
            Guid.NewGuid(),
            plan.TenantId,
            invitation.Id,
            invitation.Upn,
            plan.Id,
            planHash,
            decision,
            note.Source,
            note.Comment,
            _clock.UtcNow);

        await _store.SaveDecisionAsync(record, cancellationToken).ConfigureAwait(false);
        await AuditAsync(actor, "ApprovalDecisionRecorded", invitation.Upn,
            $"plan={plan.Id}; hash={planHash}; decision={decision}; source={note.Source}; comment={record.Comment}",
            cancellationToken).ConfigureAwait(false);

        var stageNote = string.Empty;
        if (gate.Updated is not null)
        {
            await _approvals!.SaveAsync(gate.Updated, cancellationToken).ConfigureAwait(false);
            await AuditAsync(invitation.Upn, "ApprovalStageUpdated", plan.Id.ToString(),
                $"stage={ApprovalRoleStage.Label(gate.Stage)}; {gate.PreviousState}->{gate.Updated.State}; " +
                $"quorum={Policy.For(gate.Stage)}",
                cancellationToken).ConfigureAwait(false);

            stageNote = $" The {ApprovalRoleStage.Label(gate.Stage)} stage is now {gate.Updated.State}.";
        }

        return new ApproverDecisionResult(true,
            $"{invitation.Upn} {Verb(decision)} plan {plan.Id} ({note.Source}).{stageNote}", record);
    }

    /// <summary>The per-approver, per-plan checks that need no approval request.</summary>
    private async Task<ApproverDecisionResult?> RefuseInvalidInvitationAsync(
        ApproverInvitation invitation,
        ChangePlan plan,
        string actor,
        CancellationToken cancellationToken)
    {
        if (invitation.Status is not (ApproverStatus.Accepted or ApproverStatus.Verified))
        {
            return ApproverDecisionResult.Failed($"{invitation.Upn} is not an accepted approver.");
        }

        if (!string.Equals(invitation.TenantId, plan.TenantId, StringComparison.OrdinalIgnoreCase))
        {
            return ApproverDecisionResult.Failed("The approver belongs to a different tenant than the plan.");
        }

        if (_clock.UtcNow - plan.CreatedUtc > TimeSpan.FromDays(InvitationValidDays))
        {
            return ApproverDecisionResult.Failed("The approval request has expired; send the request again.");
        }

        var existing = await _store.ListDecisionsAsync(plan.TenantId, cancellationToken).ConfigureAwait(false);
        return existing.Any(d => d.InvitationId == invitation.Id && d.PlanId == plan.Id)
            ? ApproverDecisionResult.Failed($"{invitation.Upn} has already decided this plan.")
            : null;
    }

    /// <summary>What the approval request allows, or why it refuses this decision.</summary>
    private sealed record ApprovalGate(
        ApproverDecisionResult? Refusal,
        ApprovalRequest? Updated,
        ApprovalStage Stage,
        ApprovalState PreviousState);

    private async Task<ApprovalGate> CheckApprovalGateAsync(
        ApproverInvitation invitation,
        ChangePlan plan,
        string planHash,
        ApprovalDecision decision,
        string comment,
        string actor,
        CancellationToken cancellationToken)
    {
        if (_approvals is null) return new ApprovalGate(null, null, ApprovalStage.Security, ApprovalState.Draft);

        var pending = await _approvals.GetByPlanAsync(plan.Id, cancellationToken).ConfigureAwait(false);

        if (pending is null)
        {
            return await RefuseAsync(actor, invitation.Upn, $"plan={plan.Id}; no approval request",
                $"Plan {plan.Id} has no approval request, so {invitation.Upn}'s decision was not recorded. " +
                "Submit the plan for approval, then use the same link.", cancellationToken).ConfigureAwait(false);
        }

        if (pending.State == ApprovalState.Draft)
        {
            return await RefuseAsync(actor, invitation.Upn, $"plan={plan.Id}; request not submitted",
                $"The approval request for plan {plan.Id} was never submitted, so {invitation.Upn}'s decision " +
                "was not recorded. Submit the plan, then use the same link.", cancellationToken).ConfigureAwait(false);
        }

        if (pending.State is ApprovalState.Approved or ApprovalState.Rejected
            or ApprovalState.Applied or ApprovalState.RolledBack)
        {
            return await RefuseAsync(actor, invitation.Upn,
                $"plan={plan.Id}; request already final ({pending.State})",
                $"The approval for plan {plan.Id} is already final ({pending.State}), so {invitation.Upn}'s " +
                "decision was not recorded.", cancellationToken).ConfigureAwait(false);
        }

        var decidedStage = ApprovalWorkflow.CurrentStage(pending);
        var roleStage = ApprovalRoleStage.For(invitation.Role);

        if (roleStage != decidedStage)
        {
            var ownLabel = roleStage is { } own ? ApprovalRoleStage.Label(own) : "no";

            await AuditAsync(actor, "ApprovalStageRefused", invitation.Upn,
                $"plan={plan.Id}; role={invitation.Role}; roleStage={ownLabel}; " +
                $"planStage={ApprovalRoleStage.Label(decidedStage)}",
                cancellationToken).ConfigureAwait(false);

            return new ApprovalGate(
                ApproverDecisionResult.Failed(
                    $"{invitation.Upn} is a {invitation.Role}, which decides the {ownLabel} stage. " +
                    $"Plan {plan.Id} is at the {ApprovalRoleStage.Label(decidedStage)} stage, which needs " +
                    $"{ApprovalRoleStage.Describe(decidedStage)}. " +
                    "The decision was not recorded; the link keeps working once the plan reaches that stage."),
                null, decidedStage, pending.State);
        }

        try
        {
            var updated = ApprovalWorkflow.Decide(
                pending, decision, invitation.Upn, comment, _clock, planHash, Policy);
            return new ApprovalGate(null, updated, decidedStage, pending.State);
        }
        catch (InvalidOperationException ex)
        {
            return await RefuseAsync(actor, invitation.Upn, $"plan={plan.Id}; {ex.Message}",
                $"{invitation.Upn}'s decision was not recorded: {ex.Message}", cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Audits a refused decision and returns the refusal.</summary>
    private async Task<ApprovalGate> RefuseAsync(
        string actor,
        string upn,
        string detail,
        string message,
        CancellationToken cancellationToken)
    {
        await AuditAsync(actor, ApprovalDecisionRefusedAction, upn, detail, cancellationToken).ConfigureAwait(false);
        return new ApprovalGate(ApproverDecisionResult.Failed(message), null, ApprovalStage.Security, ApprovalState.Draft);
    }

    private static string Verb(ApprovalDecision decision) => decision switch
    {
        ApprovalDecision.Approve => "approved",
        ApprovalDecision.Reject => "denied",
        _ => "requested changes to"
    };

    /// <summary>
    /// Resolves a decision link or a reply to the approver and plan it names, then records it. A token
    /// that matches no invited approver for that plan is refused instead of guessed.
    /// </summary>
    public async Task<ApproverDecisionResult> DecideFromLinkAsync(
        ChangePlan plan,
        string planHash,
        string? decisionToken,
        ApprovalDecision decision,
        DecisionNote note,
        string actor,
        CancellationToken cancellationToken = default)
    {
        var source = note.Source;
        var comment = note.Comment;
        ArgumentNullException.ThrowIfNull(plan);

        if (string.IsNullOrWhiteSpace(decisionToken))
        {
            return ApproverDecisionResult.Failed("The approval link has no token.");
        }

        var invitations = await _store.ListInvitationsAsync(plan.TenantId, cancellationToken).ConfigureAwait(false);
        var match = invitations.FirstOrDefault(i => ApprovalToken.DecisionTokenMatches(i, plan.Id, decisionToken));

        if (match is null)
        {
            return ApproverDecisionResult.Failed("The approval link does not match an invited approver for this plan.");
        }

        return await RecordDecisionAsync(match, plan, planHash, decision, note, actor, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Records that the approval request went out, so the mail itself is in the audit trail.</summary>
    public Task RecordRequestSentAsync(
        ChangePlan plan,
        string planHash,
        IReadOnlyList<ApproverInvitation> recipients,
        string actor,
        CancellationToken cancellationToken = default) =>
        AuditAsync(actor, "ApprovalRequestSent", plan.Id.ToString(),
            $"recipients={string.Join(",", recipients.Select(r => r.Upn))}; hash={planHash}",
            cancellationToken);

    private Task AuditAsync(string actor, string action, string target, string detail, CancellationToken cancellationToken) =>
        _audit.WriteAsync(new AuditEntry(
            Guid.NewGuid(),
            _clock.UtcNow,
            string.IsNullOrWhiteSpace(actor) ? "unknown" : actor,
            action,
            target,
            detail,
            null), cancellationToken);
}
