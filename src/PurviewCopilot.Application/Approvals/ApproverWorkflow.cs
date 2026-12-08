using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Approvals;

public sealed record ApproverInviteResult(bool Succeeded, string Message, ApproverInvitation? Invitation = null, string? Token = null)
{
    public static ApproverInviteResult Failed(string message) => new(false, message);
}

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
            string.IsNullOrWhiteSpace(user.DisplayName) ? upn : user.DisplayName!.Trim(),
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
        string source,
        string comment,
        string actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        ArgumentNullException.ThrowIfNull(plan);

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
        if (existing.Any(d => d.InvitationId == invitation.Id && d.PlanId == plan.Id))
        {
            return ApproverDecisionResult.Failed($"{invitation.Upn} has already decided this plan.");
        }

        // A decision counts only for the stage the approver's role decides. The request is refused
        // rather than recorded, so the same approver can still decide once the plan reaches their
        // stage instead of being locked out by a click that never counted.
        var pending = _approvals is null
            ? null
            : await _approvals.GetByPlanAsync(plan.Id, cancellationToken).ConfigureAwait(false);

        ApprovalStage? stage = pending is null || pending.State == ApprovalState.Draft
            ? null
            : ApprovalWorkflow.CurrentStage(pending);

        var roleStage = ApprovalRolePolicy.StageFor(invitation.Role);

        if (stage is { } current && roleStage != current)
        {
            await AuditAsync(actor, "ApprovalStageRefused", invitation.Upn,
                $"plan={plan.Id}; role={invitation.Role}; roleStage={roleStage?.ToString() ?? "none"}; planStage={current}",
                cancellationToken).ConfigureAwait(false);

            return ApproverDecisionResult.Failed(
                $"{invitation.Upn} is a {invitation.Role}, which decides the {(roleStage?.ToString() ?? "no")} stage. " +
                $"Plan {plan.Id} is at the {current} stage, which needs {ApprovalRolePolicy.Describe(current)}. " +
                "The decision was not recorded; the link keeps working once the plan reaches that stage.");
        }

        var record = new ApproverDecisionRecord(
            Guid.NewGuid(),
            plan.TenantId,
            invitation.Id,
            invitation.Upn,
            plan.Id,
            planHash,
            decision,
            source,
            comment ?? string.Empty,
            _clock.UtcNow);

        await _store.SaveDecisionAsync(record, cancellationToken).ConfigureAwait(false);
        await AuditAsync(actor, "ApprovalDecisionRecorded", invitation.Upn,
            $"plan={plan.Id}; hash={planHash}; decision={decision}; source={source}; comment={record.Comment}",
            cancellationToken).ConfigureAwait(false);

        var verb = decision switch
        {
            ApprovalDecision.Approve => "approved",
            ApprovalDecision.Reject => "denied",
            _ => "requested changes to"
        };

        var stageNote = await ApplyToApprovalAsync(plan, pending, planHash, decision, invitation.Upn, record.Comment, cancellationToken)
            .ConfigureAwait(false);

        return new ApproverDecisionResult(true,
            $"{invitation.Upn} {verb} plan {plan.Id} ({source}).{stageNote}", record);
    }

    /// <summary>
    /// Resolves a decision link or a reply to the approver and plan it names, then records it. A token
    /// that matches no invited approver for that plan is refused instead of guessed.
    /// </summary>
    public async Task<ApproverDecisionResult> DecideFromLinkAsync(
        ChangePlan plan,
        string planHash,
        string? decisionToken,
        ApprovalDecision decision,
        string source,
        string comment,
        string actor,
        CancellationToken cancellationToken = default)
    {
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

        return await RecordDecisionAsync(match, plan, planHash, decision, source, comment, actor, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// A mailed decision is a decision in the plan's approval workflow, not a separate record: it is
    /// applied to the stage the request is on, under the configured quorum and the plan-hash binding
    /// the workflow already enforces. The caller has already established that the approver's role
    /// decides that stage. Anything the workflow refuses (expired, plan changed, self-approval)
    /// leaves the plan alone and is reported in the message.
    /// </summary>
    private async Task<string> ApplyToApprovalAsync(
        ChangePlan plan,
        ApprovalRequest? request,
        string planHash,
        ApprovalDecision decision,
        string upn,
        string comment,
        CancellationToken cancellationToken)
    {
        if (_approvals is null)
        {
            return string.Empty;
        }

        if (request is null)
        {
            return " The plan has no approval request, so no approval stage moved.";
        }

        if (request.State is ApprovalState.Draft)
        {
            return " The plan's approval request was never submitted, so no approval stage moved.";
        }

        var stage = ApprovalWorkflow.CurrentStage(request);

        try
        {
            var updated = ApprovalWorkflow.Decide(request, decision, upn, comment, _clock, planHash, Policy);
            await _approvals.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            await AuditAsync(upn, "ApprovalStageUpdated", plan.Id.ToString(),
                $"stage={stage}; {request.State}->{updated.State}; quorum={Policy.For(stage)}",
                cancellationToken).ConfigureAwait(false);

            return $" The {stage} stage is now {updated.State}.";
        }
        catch (InvalidOperationException ex)
        {
            await AuditAsync(upn, "ApprovalStageRefused", plan.Id.ToString(), ex.Message, cancellationToken)
                .ConfigureAwait(false);

            return $" The plan approval did not change: {ex.Message}";
        }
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
