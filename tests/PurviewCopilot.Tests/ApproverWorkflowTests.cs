using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Approvals;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Approvals;
using PurviewCopilot.Infrastructure.Data;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The approver workflow: invite a tenant user, verify them against the directory, mail the change
/// with approve/deny links, and record whatever comes back — button or reply — once per approver per
/// plan and in the audit log. No tenant, mailbox or mail is contacted here.
/// </summary>
public class ApproverWorkflowTests
{
    private static readonly string[] CabRoles = { "Change Manager", "CAB Member" };
    private static readonly string[] CompleteCoverageRoles = { "Risk Officer", "Compliance Officer", "Business Owner" };
    private static readonly ApprovalStage[] OnlyCab = { ApprovalStage.Cab };
    private static readonly ApprovalStage[] SecurityAndCompliance = { ApprovalStage.Security, ApprovalStage.Compliance };
    private static readonly string[] PlanOperationIds = { "DLM-01", "IPT-03" };
    private static readonly string[] PlanRisks = { "A mis-scoped policy can block legitimate sharing." };
    private static readonly string[] PlanValidationSteps = { "Confirm the policy is enabled in both locations." };
    private static readonly string[] PlanRollbackSteps = { "Disable the policy, then restore the previous state from the backup." };

    private const string Tenant = "11111111-1111-1111-1111-111111111111";
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task InviteRequiresARecommendedRoleAndAnEnabledTenantUser()
    {
        var workflow = Workflow();

        var adminRole = await workflow.InviteAsync(Tenant, User("Approver", enabled: true), "Global Administrator", "operator");
        Assert.False(adminRole.Succeeded);
        Assert.Contains("cannot approve", adminRole.Message, StringComparison.OrdinalIgnoreCase);

        var disabled = await workflow.InviteAsync(Tenant, User("Approver", enabled: false), "Change Manager", "operator");
        Assert.False(disabled.Succeeded);
        Assert.Contains("disabled", disabled.Message, StringComparison.OrdinalIgnoreCase);

        var invited = await workflow.InviteAsync(Tenant, User("Approver", enabled: true), "Change Manager", "operator");
        Assert.True(invited.Succeeded);
        Assert.Equal(ApproverStatus.Invited, invited.Invitation!.Status);
        Assert.False(string.IsNullOrWhiteSpace(invited.Token));

        var duplicate = await workflow.InviteAsync(Tenant, User("Approver", enabled: true), "CAB Member", "operator");
        Assert.False(duplicate.Succeeded);
        Assert.Contains("already an invited approver", duplicate.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AcceptanceVerificationAndExpiryFollowTheInvitation()
    {
        var clock = new TestClock();
        var workflow = Workflow(clock);
        var invited = await workflow.InviteAsync(Tenant, User("Approver", enabled: true), "Change Manager", "operator");

        var accept = await workflow.AcceptAsync(Tenant, invited.Token!, "approver");
        Assert.True(accept.Succeeded);
        Assert.Equal(ApproverStatus.Accepted, accept.Invitation!.Status);

        var wrongToken = await workflow.AcceptAsync(Tenant, "not-the-token", "approver");
        Assert.False(wrongToken.Succeeded);

        var unverified = await workflow.VerifyAsync(
            invited.Invitation!, User("Approver", enabled: true), "operator");
        Assert.False(unverified.Succeeded);
        Assert.Contains("has not accepted", unverified.Message, StringComparison.OrdinalIgnoreCase);

        var verified = await workflow.VerifyAsync(accept.Invitation, User("Approver", enabled: true), "operator");
        Assert.True(verified.Succeeded);
        Assert.Equal(ApproverStatus.Verified, verified.Invitation!.Status);

        var disabled = await workflow.VerifyAsync(verified.Invitation, User("Approver", enabled: false), "operator");
        Assert.False(disabled.Succeeded);

        var missing = await workflow.VerifyAsync(verified.Invitation, null, "operator");
        Assert.False(missing.Succeeded);

        // The invitation is created today and followed a fortnight later, which is past the window.
        var shared = new MemoryApproverStore();
        var fresh = await new ApproverWorkflow(shared, new RecordingAudit(), new TestClock())
            .InviteAsync(Tenant, User("Late", enabled: true), "Change Manager", "operator");
        var expired = await new ApproverWorkflow(
                shared, new RecordingAudit(), new TestClock(Now.AddDays(ApproverWorkflow.InvitationValidDays + 1)))
            .AcceptAsync(Tenant, fresh.Token!, "approver");
        Assert.False(expired.Succeeded);
        Assert.Contains("expired", expired.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DecisionLinksAreBoundToOneApproverAndOnePlanAndRecordedOnce()
    {
        var workflow = Workflow();
        var invited = await workflow.InviteAsync(Tenant, User("Approver", enabled: true), "Change Manager", "operator");
        await workflow.AcceptAsync(Tenant, invited.Token!, "approver");

        var plan = Plan();
        var otherPlan = plan with { Id = Guid.NewGuid() };
        var token = ApprovalToken.CreateDecisionToken(invited.Invitation!, plan.Id);

        Assert.True(ApprovalToken.DecisionTokenMatches(invited.Invitation!, plan.Id, token));
        Assert.False(ApprovalToken.DecisionTokenMatches(invited.Invitation!, otherPlan.Id, token));

        var recorded = await workflow.DecideFromLinkAsync(
            plan, ChangePlanHasher.Compute(plan), token, ApprovalDecision.Approve,
            new DecisionNote("link", "looks fine"), "approver");
        Assert.True(recorded.Succeeded);
        Assert.Equal("link", recorded.Decision!.Source);
        Assert.Equal(ApprovalDecision.Approve, recorded.Decision.Decision);

        var duplicate = await workflow.DecideFromLinkAsync(
            plan, ChangePlanHasher.Compute(plan), token, ApprovalDecision.Reject,
            new DecisionNote("link", string.Empty), "approver");
        Assert.False(duplicate.Succeeded);
        Assert.Contains("already decided", duplicate.Message, StringComparison.OrdinalIgnoreCase);

        var stranger = await workflow.DecideFromLinkAsync(
            otherPlan, ChangePlanHasher.Compute(otherPlan), token, ApprovalDecision.Approve,
            new DecisionNote("link", string.Empty), "approver");
        Assert.False(stranger.Succeeded);
    }

    [Fact]
    public void MailCarriesTheChangeWhatWhyHowRollbackAndDecisionLinks()
    {
        var plan = Plan();
        var invitation = Invitation();
        var baseUri = new Uri("https://approvals.contoso.com/decide");

        var message = Assert.Single(ApprovalMailBuilder.BuildRequest(
            plan, ChangePlanHasher.Compute(plan), new[] { invitation }, baseUri, "Contoso Ltd"));

        Assert.Equal("approver@contoso.com", message.To);
        Assert.Contains(plan.Title, message.Subject, StringComparison.Ordinal);
        foreach (var heading in new[] { "WHAT", "WHY", "HOW", "VALIDATION", "RISKS", "ROLLBACK" })
        {
            Assert.Contains(heading, message.TextBody, StringComparison.Ordinal);
        }

        var token = ApprovalToken.CreateDecisionToken(invitation, plan.Id);
        Assert.Contains($"token={token}", message.TextBody, StringComparison.Ordinal);
        Assert.Contains($"plan={plan.Id:N}", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("decision=approve", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("decision=deny", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("decision=approve", message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("reply to this message with approved or denied", message.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("decide the CAB stage", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("decide the CAB stage", message.HtmlBody, StringComparison.Ordinal);

        var attachment = Assert.Single(message.Attachments);
        Assert.Equal($"plan-{plan.Id:N}.json", attachment.FileName);
        Assert.Contains(plan.Title, System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(attachment.Base64Content)), StringComparison.Ordinal);

        var noAttachment = Assert.Single(ApprovalMailBuilder.BuildRequest(
            plan, ChangePlanHasher.Compute(plan), new[] { invitation }, baseUri, "Contoso Ltd", attachPlan: false));
        Assert.Empty(noAttachment.Attachments);

        // The mail names the plan's stage, and says when the request is not submitted at all.
        var submitted = ApprovalWorkflow.Submit(
            ApprovalWorkflow.Start(plan.Id, new TestClock()), "requester@contoso.com", new TestClock(),
            ChangePlanHasher.Compute(plan));
        var withStage = Assert.Single(ApprovalMailBuilder.BuildRequest(
            plan, ChangePlanHasher.Compute(plan), new[] { invitation }, baseUri, "Contoso Ltd",
            approval: submitted));
        Assert.Contains("Current plan stage: Security", withStage.TextBody, StringComparison.Ordinal);
        Assert.Contains("Current plan stage: Security", withStage.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("no approval request", noAttachment.TextBody, StringComparison.OrdinalIgnoreCase);

        var twoRecipients = ApprovalMailBuilder.BuildRequest(
            plan, ChangePlanHasher.Compute(plan),
            new[] { invitation, invitation with { Id = Guid.NewGuid(), Upn = "second@contoso.com" } },
            baseUri, "Contoso Ltd");
        Assert.Equal(2, twoRecipients.Count);
        Assert.Equal(2, twoRecipients.Select(m => m.To).Distinct().Count());
    }

    [Fact]
    public void ReplyParserReadsTheDecisionFromTheFirstLinesOnly()
    {
        var plan = Plan();
        var invitation = Invitation();
        var token = ApprovalToken.CreateDecisionToken(invitation, plan.Id);
        var quoted = $"Approved — proceed\n\n> token={token}&plan={plan.Id:N}&decision=approve";

        var approved = ApprovalReplyParser.Parse("RE: Approval requested", quoted);
        Assert.True(approved.HasDecision);
        Assert.Equal(ApprovalDecision.Approve, approved.Decision);
        Assert.Equal(plan.Id, approved.PlanId);
        Assert.Equal(token, approved.Token);

        var denied = ApprovalReplyParser.Parse(string.Empty,
            $"Denied — this needs a maintenance window first.\n\n> token={token}&plan={plan.Id:N}&decision=deny");
        Assert.True(denied.HasDecision);
        Assert.Equal(ApprovalDecision.Reject, denied.Decision);

        var noDecision = ApprovalReplyParser.Parse("RE: Approval requested", $"Thanks, I will look later.\n\n> token={token}&plan={plan.Id:N}");
        Assert.False(noDecision.HasDecision);

        var buried = "Sure thing\nline 2\nline 3\nline 4\nline 5\nline 6\nApproved\n" +
                     $"token={token}&plan={plan.Id:N}";
        Assert.False(ApprovalReplyParser.Parse(string.Empty, buried).HasDecision);
    }

    [Fact]
    public async Task ReplyDecisionsAreRecordedAsRepliesInTheAuditLog()
    {
        var audit = new RecordingAudit();
        var workflow = Workflow(new TestClock(), audit);
        var invited = await workflow.InviteAsync(Tenant, User("Approver", enabled: true), "Change Manager", "operator");
        await workflow.AcceptAsync(Tenant, invited.Token!, "approver");

        var plan = Plan();
        var token = ApprovalToken.CreateDecisionToken(invited.Invitation!, plan.Id);
        var reply = ApprovalReplyParser.Parse("RE: Approval requested",
            $"Denied — rollback needs review.\ntoken={token}&plan={plan.Id:N}&decision=deny");

        Assert.True(reply.HasDecision);
        var result = await workflow.DecideFromLinkAsync(
            plan, ChangePlanHasher.Compute(plan), reply.Token, reply.Decision,
            new DecisionNote("reply", reply.Comment), "approver@contoso.com");

        Assert.True(result.Succeeded);
        Assert.Equal("reply", result.Decision!.Source);
        Assert.Contains(audit.Entries, e => e.Action == "ApprovalDecisionRecorded" &&
                                            e.Detail.Contains("source=reply", StringComparison.Ordinal));
        Assert.Contains(audit.Entries, e => e.Action == "ApproverInvited");
        Assert.Contains(audit.Entries, e => e.Action == "ApproverAccepted");

        await workflow.RecordRequestSentAsync(plan, ChangePlanHasher.Compute(plan), new[] { invited.Invitation! }, "operator");
        Assert.Contains(audit.Entries, e => e.Action == "ApprovalRequestSent");
    }

    [Fact]
    public async Task ADecisionOnlyCountsForTheStageItsRoleBelongsTo()
    {
        var approvals = new MemoryApprovalStore();
        var audit = new RecordingAudit();
        var workflow = new ApproverWorkflow(new MemoryApproverStore(), audit, new TestClock(), approvals);
        var plan = Plan();
        var hash = ChangePlanHasher.Compute(plan);
        await approvals.SaveAsync(ApprovalWorkflow.Submit(
            ApprovalWorkflow.Start(plan.Id, new TestClock()), "requester@contoso.com", new TestClock(), hash));

        // The plan is on the security stage. A business owner decides CAB, so the click is refused
        // rather than recorded: they can still decide once the plan reaches CAB.
        var owner = await workflow.RecordDecisionAsync(
            Invitation("owner@contoso.com", "Business Owner"), plan, hash, ApprovalDecision.Approve,
            new DecisionNote("link", "fine"), "owner@contoso.com");
        Assert.False(owner.Succeeded);
        Assert.Contains("decides the CAB stage", owner.Message, StringComparison.Ordinal);
        Assert.Contains("Security", owner.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Risk Officer", owner.Message, StringComparison.Ordinal);
        Assert.Equal(ApprovalState.PendingSecurity, (await approvals.GetByPlanAsync(plan.Id))!.State);
        Assert.Contains(audit.Entries, e => e.Action == "ApprovalStageRefused");
        Assert.DoesNotContain(audit.Entries, e => e.Action == "ApprovalDecisionRecorded");

        // The same approver is not locked out: the refusal left no decision behind.
        var compliance = await workflow.RecordDecisionAsync(
            Invitation("owner@contoso.com", "Compliance Officer"), plan, hash,
            ApprovalDecision.Approve, new DecisionNote("link", "fine"), "owner@contoso.com");
        Assert.False(compliance.Succeeded);

        var risk = await workflow.RecordDecisionAsync(
            Invitation("risk@contoso.com", "Risk Officer"), plan, hash, ApprovalDecision.Approve,
            new DecisionNote("link", "fine"), "risk@contoso.com");
        Assert.True(risk.Succeeded, risk.Message);
        Assert.Equal(ApprovalState.PendingCompliance, (await approvals.GetByPlanAsync(plan.Id))!.State);

        // A CAB member is refused at compliance, and a compliance officer is refused at CAB.
        var earlyCab = await workflow.RecordDecisionAsync(
            Invitation("cab@contoso.com", "CAB Member"), plan, hash, ApprovalDecision.Approve,
            new DecisionNote("link", "fine"), "cab@contoso.com");
        Assert.False(earlyCab.Succeeded);
        Assert.Contains("Compliance", earlyCab.Message, StringComparison.OrdinalIgnoreCase);

        var lateCompliance = await workflow.RecordDecisionAsync(
            Invitation("later@contoso.com", "Compliance Officer"), plan, hash,
            ApprovalDecision.Approve, new DecisionNote("link", "fine"), "later@contoso.com");
        Assert.True(lateCompliance.Succeeded, lateCompliance.Message);

        var wrongAtCab = await workflow.RecordDecisionAsync(
            Invitation("compliance@contoso.com", "Compliance Officer"), plan, hash,
            ApprovalDecision.Approve, new DecisionNote("link", "fine"), "compliance@contoso.com");
        Assert.False(wrongAtCab.Succeeded);
        Assert.Equal(ApprovalState.PendingCab, (await approvals.GetByPlanAsync(plan.Id))!.State);
    }

    [Fact]
    public async Task MailedDecisionsMoveThePlanApprovalStages()
    {
        var approvals = new MemoryApprovalStore();
        var audit = new RecordingAudit();
        var workflow = new ApproverWorkflow(new MemoryApproverStore(), audit, new TestClock(), approvals);

        var plan = Plan();
        var hash = ChangePlanHasher.Compute(plan);
        await approvals.SaveAsync(ApprovalWorkflow.Submit(
            ApprovalWorkflow.Start(plan.Id, new TestClock()), "requester@contoso.com", new TestClock(), hash));

        var security = await workflow.RecordDecisionAsync(
            Invitation("first@contoso.com", "Risk Officer"), plan, hash, ApprovalDecision.Approve,
            new DecisionNote("link", "fine"), "first@contoso.com");
        Assert.True(security.Succeeded, security.Message);
        Assert.Equal(ApprovalState.PendingCompliance, (await approvals.GetByPlanAsync(plan.Id))!.State);

        var compliance = await workflow.RecordDecisionAsync(
            Invitation("second@contoso.com", "Compliance Officer"), plan, hash,
            ApprovalDecision.Approve, new DecisionNote("link", "fine"), "second@contoso.com");
        Assert.True(compliance.Succeeded, compliance.Message);
        Assert.Equal(ApprovalState.PendingCab, (await approvals.GetByPlanAsync(plan.Id))!.State);

        await workflow.RecordDecisionAsync(
            Invitation("fourth@contoso.com", "CAB Member"), plan, hash, ApprovalDecision.Approve,
            new DecisionNote("reply", "go"), "fourth@contoso.com");
        Assert.Equal(ApprovalState.Approved, (await approvals.GetByPlanAsync(plan.Id))!.State);
        Assert.Equal(3, audit.Entries.Count(e => e.Action == "ApprovalStageUpdated"));

        // A configured quorum of two is not satisfied by the first mailed approval.
        var twoPerson = Plan();
        var twoPersonHash = ChangePlanHasher.Compute(twoPerson);
        await approvals.SaveAsync(ApprovalWorkflow.Submit(
            ApprovalWorkflow.Start(twoPerson.Id, new TestClock()), "requester@contoso.com", new TestClock(), twoPersonHash));
        workflow.Policy = new ApprovalPolicy(SecurityApprovals: 2);

        await workflow.RecordDecisionAsync(
            Invitation("fifth@contoso.com", "Risk Officer"), twoPerson, twoPersonHash,
            ApprovalDecision.Approve, new DecisionNote("link", "ok"), "fifth@contoso.com");
        Assert.Equal(ApprovalState.PendingSecurity, (await approvals.GetByPlanAsync(twoPerson.Id))!.State);

        await workflow.RecordDecisionAsync(
            Invitation("sixth@contoso.com", "Risk Officer"), twoPerson, twoPersonHash,
            ApprovalDecision.Approve, new DecisionNote("link", "ok"), "sixth@contoso.com");
        Assert.Equal(ApprovalState.PendingCompliance, (await approvals.GetByPlanAsync(twoPerson.Id))!.State);
    }

    [Fact]
    public async Task ADecisionTheApprovalWorkflowCannotUseIsRefusedAndNotStored()
    {
        var approvals = new MemoryApprovalStore();
        var audit = new RecordingAudit();
        var workflow = new ApproverWorkflow(new MemoryApproverStore(), audit, new TestClock(), approvals);
        var plan = Plan();
        var hash = ChangePlanHasher.Compute(plan);

        // No approval request yet: the link keeps working, so the one decision is not spent on a
        // click that could never count.
        var noRequest = await workflow.RecordDecisionAsync(
            Invitation("first@contoso.com"), plan, hash, ApprovalDecision.Approve,
            new DecisionNote("link", string.Empty), "first@contoso.com");
        Assert.False(noRequest.Succeeded);
        Assert.Contains("no approval request", noRequest.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(await workflow.DecisionsAsync(Tenant));

        // Submitted against a different plan state, so the workflow refuses to count it.
        await approvals.SaveAsync(ApprovalWorkflow.Submit(
            ApprovalWorkflow.Start(plan.Id, new TestClock()), "requester@contoso.com", new TestClock(), "stale-hash"));
        var changed = await workflow.RecordDecisionAsync(
            Invitation("second@contoso.com", "Risk Officer"), plan, hash, ApprovalDecision.Reject,
            new DecisionNote("reply", "no"), "second@contoso.com");
        Assert.False(changed.Succeeded);
        Assert.Contains("changed", changed.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ApprovalState.PendingSecurity, (await approvals.GetByPlanAsync(plan.Id))!.State);
        Assert.Contains(audit.Entries, e => e.Action == "ApprovalDecisionRefused");
        Assert.Empty(await workflow.DecisionsAsync(Tenant));

        var denied = Plan();
        var deniedHash = ChangePlanHasher.Compute(denied);
        await approvals.SaveAsync(ApprovalWorkflow.Submit(
            ApprovalWorkflow.Start(denied.Id, new TestClock()), "requester@contoso.com", new TestClock(), deniedHash));
        var rejected = await workflow.RecordDecisionAsync(
            Invitation("third@contoso.com", "Risk Officer"), denied, deniedHash,
            ApprovalDecision.Reject, new DecisionNote("link", "too risky"), "third@contoso.com");
        Assert.True(rejected.Succeeded, rejected.Message);
        Assert.Equal(ApprovalState.Rejected, (await approvals.GetByPlanAsync(denied.Id))!.State);

        // A rejected plan takes no further decisions, and the late click is not stored either.
        var late = await workflow.RecordDecisionAsync(
            Invitation("fourth@contoso.com", "Risk Officer"), denied, deniedHash,
            ApprovalDecision.Approve, new DecisionNote("link", string.Empty), "fourth@contoso.com");
        Assert.False(late.Succeeded);
        Assert.Contains("final", late.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Single(await workflow.DecisionsAsync(Tenant));
    }

    [Fact]
    public void ApprovalLinksParseFromTheMailButtons()
    {
        var decide = new Uri($"http://127.0.0.1:5287/approvals/decide?token=abc123&plan={Guid.NewGuid():N}&decision=deny");
        var parsed = ApprovalLinkListener.Parse(decide);

        Assert.NotNull(parsed);
        Assert.True(parsed!.HasDecision);
        Assert.Equal(ApprovalDecision.Reject, parsed.Decision);
        Assert.Equal("abc123", parsed.DecisionToken);

        var accept = ApprovalLinkListener.Parse(
            new Uri("http://127.0.0.1:5287/approvals/decide?accept=invite-token"));
        Assert.Equal("invite-token", accept!.InvitationToken);

        Assert.Null(ApprovalLinkListener.Parse(new Uri("http://127.0.0.1:5287/approvals/decide")));
        Assert.Null(ApprovalLinkListener.Parse(
            new Uri("http://127.0.0.1:5287/approvals/decide?token=abc123&plan=not-a-guid&decision=approve")));
    }

    [Fact]
    public async Task InvitationsAndDecisionsRoundTripThroughTheEncryptedStore()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pgc-approvers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            using var store = new SqliteStore(directory, InMemorySecretProtector.Default);
            var invitation = Invitation();
            await store.SaveInvitationAsync(invitation);

            var plan = Plan();
            await store.SaveDecisionAsync(new ApproverDecisionRecord(
                Guid.NewGuid(), Tenant, invitation.Id, invitation.Upn, plan.Id,
                ChangePlanHasher.Compute(plan), ApprovalDecision.Approve, "link", "ok", Now));

            var stored = Assert.Single(await store.ListInvitationsAsync(Tenant));
            Assert.Equal(invitation.Upn, stored.Upn);
            Assert.Equal(ApproverStatus.Accepted, stored.Status);
            Assert.Equal(invitation.TokenHash, stored.TokenHash);

            var decision = Assert.Single(await store.ListDecisionsAsync(Tenant));
            Assert.Equal(ApprovalDecision.Approve, decision.Decision);
            Assert.Empty(await store.ListInvitationsAsync("22222222-2222-2222-2222-222222222222"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void StageCoverageShowsEachAcceptedApproversStageAndWarnsAboutTheGaps()
    {
        // Nobody accepted yet: every stage is a gap, so a plan would stall at security.
        var none = StageCoverage.Of(Array.Empty<string>());
        Assert.False(none.IsComplete);
        Assert.Equal(ApprovalWorkflow.StageOrder, none.Missing);
        Assert.Equal("No accepted approver covers a stage yet.", none.Summary);
        foreach (var stage in ApprovalWorkflow.StageOrder)
        {
            Assert.Contains(ApprovalRoleStage.Label(stage), none.Warning, StringComparison.Ordinal);
        }

        // CAB-only approvers cover the last stage and leave the two before it open.
        var cabOnly = StageCoverage.Of(CabRoles);
        Assert.False(cabOnly.IsComplete);
        Assert.Equal(OnlyCab, cabOnly.Covered);
        Assert.Equal(SecurityAndCompliance, cabOnly.Missing);
        Assert.Contains("Security", cabOnly.Warning, StringComparison.Ordinal);
        Assert.Contains("Risk Officer", cabOnly.Warning, StringComparison.Ordinal);
        Assert.Contains("Compliance Officer", cabOnly.Warning, StringComparison.Ordinal);
        Assert.Contains("CAB (Change Manager, CAB Member, Governance Officer, Business Owner)",
            cabOnly.Summary, StringComparison.Ordinal);

        // One approver per stage closes the gap and drops the warning.
        var complete = StageCoverage.Of(CompleteCoverageRoles);
        Assert.True(complete.IsComplete);
        Assert.Equal(ApprovalWorkflow.StageOrder, complete.Covered);
        Assert.Equal(string.Empty, complete.Warning);
        Assert.Contains("Security (Risk Officer)", complete.Summary, StringComparison.Ordinal);
    }

    private static ApproverWorkflow Workflow(TestClock? clock = null, RecordingAudit? audit = null) =>
        new(new MemoryApproverStore(), audit ?? new RecordingAudit(), clock ?? new TestClock());

    private static TenantUser User(string name, bool enabled) =>
        new(Guid.NewGuid().ToString(), name, $"{name.ToLowerInvariant()}@contoso.com", enabled);

    private static ApproverInvitation Invitation(string upn = "approver@contoso.com", string role = "Change Manager") =>
        new(Guid.NewGuid(), Tenant, upn, upn, role,
            ApproverStatus.Accepted, ApprovalToken.Hash("invite-token"), Now);

    private static ChangePlan Plan() => new(
        Guid.NewGuid(),
        Tenant,
        DeploymentMode.GuidedDeployment,
        "Enable DLP for Exchange and SharePoint",
        PlanOperationIds,
        new[]
        {
            new ChangeOperation("op-1", ModuleKey.DataLossPrevention, OperationAction.Create,
                "DLP policy for Exchange", "{\"mode\":\"enforce\"}", false, true),
            new ChangeOperation("op-2", ModuleKey.InsiderRisk, OperationAction.Update,
                "Retention policy", "{}", false, false)
        },
        new ChangeImpact(
            ExecutiveSummary: "Protect sensitive mail and files with a reviewed DLP policy.",
            TechnicalSummary: "Create the policy, scope it to Exchange and SharePoint, then validate.",
            BusinessImpact: "Reduces data-loss exposure.",
            UserImpact: "Users may see policy tips.",
            SecurityImpact: "Improves confidentiality.",
            ComplianceImpact: "Supports the data-protection control.",
            LicensingImpact: "Uses the existing E5 licence.",
            Risks: PlanRisks,
            ValidationSteps: PlanValidationSteps,
            RollbackSteps: PlanRollbackSteps),
        Now,
        "operator@contoso.com",
        SimulationRequired: true);

    private sealed class TestClock : IClock
    {
        public TestClock(DateTimeOffset? now = null) => UtcNow = now ?? Now;

        public DateTimeOffset UtcNow { get; }
    }

    private sealed class RecordingAudit : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = new();

        public Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditEntry>> ReadAsync(int take = 200, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditEntry>>(Entries);

        public Task<AuditChainStatus> VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AuditChainStatus(true, Entries.Count, null, "ok"));
    }

    private sealed class MemoryApprovalStore : IApprovalStore
    {
        private readonly Dictionary<Guid, ApprovalRequest> _requests = new();

        public Task SaveAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        {
            _requests[request.PlanId] = request;
            return Task.CompletedTask;
        }

        public Task<ApprovalRequest?> GetByPlanAsync(Guid planId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_requests.GetValueOrDefault(planId));
    }

    private sealed class MemoryApproverStore : IApproverStore
    {
        private readonly List<ApproverInvitation> _invitations = new();
        private readonly List<ApproverDecisionRecord> _decisions = new();

        public Task SaveInvitationAsync(ApproverInvitation invitation, CancellationToken cancellationToken = default)
        {
            _invitations.RemoveAll(i => i.Id == invitation.Id);
            _invitations.Add(invitation);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ApproverInvitation>> ListInvitationsAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverInvitation>>(
                _invitations.Where(i => i.TenantId == tenantId).ToArray());

        public Task SaveDecisionAsync(ApproverDecisionRecord decision, CancellationToken cancellationToken = default)
        {
            _decisions.Add(decision);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ApproverDecisionRecord>> ListDecisionsAsync(string tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ApproverDecisionRecord>>(
                _decisions.Where(d => d.TenantId == tenantId).ToArray());
    }
}
