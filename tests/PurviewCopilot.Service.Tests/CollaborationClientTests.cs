using PurviewCopilot.Collaboration;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Service.Tests;

public class CollaborationClientTests
{
    private static readonly string[] Risks = { "risk" };
    private static readonly string[] RollbackSteps = { "Re-run the assessment." };
    private static readonly string[] RecoverySteps = { "Restore the backup." };
    private const string Tenant = "contoso.onmicrosoft.com";

    private static CollaborationClient Client(ServiceFactory factory, string user)
    {
        var http = factory.CreateClient();
        http.DefaultRequestHeaders.Add("X-Test-User", user);
        return new CollaborationClient(http);
    }

    private static AssessmentSubmission Submission() =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, 81, 78, 84, 80, 76, 5, "{\"tenant\":\"contoso\"}");

    [Fact]
    public async Task AnalystPublishes_ViewerReadsThroughTheClient()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "analyst", CollaborationRole.Analyst);
        await factory.SeedAsync(Tenant, "viewer", CollaborationRole.Viewer);

        var published = await Client(factory, "analyst").PublishAssessmentAsync(Tenant, Submission());
        var visible = await Client(factory, "viewer").ListAssessmentsAsync(Tenant);

        Assert.Equal(Tenant, published.TenantId);
        Assert.Contains(visible, a => a.Id == published.Id);
    }

    [Fact]
    public async Task ViewerPublish_IsForbiddenWithAnActionableMessage()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "viewer", CollaborationRole.Viewer);

        var error = await Assert.ThrowsAsync<CollaborationClientException>(
            () => Client(factory, "viewer").PublishAssessmentAsync(Tenant, Submission()));

        Assert.Equal(System.Net.HttpStatusCode.Forbidden, error.StatusCode);
        Assert.Contains("role does not permit", error.Message, StringComparison.Ordinal);
    }

    private static AssessmentResult LocalAssessment(string tenantId) =>
        new(Guid.NewGuid(), tenantId, new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero), "AssessmentOnly",
            new ScoreSet(78, 84, 80, 65, MaturityLevel.Managed, 76, 70, 72, 81, Array.Empty<ModuleScore>()),
            Array.Empty<Finding>(), Array.Empty<Recommendation>(), 49);

    private static ChangePlan LocalPlan(string tenantId) =>
        new(Guid.NewGuid(), tenantId, DeploymentMode.GuidedDeployment, "Desktop plan", Array.Empty<string>(),
            new[]
            {
                new ChangeOperation("OP-1", ModuleKey.Audit, OperationAction.Update, "Purview/Audit/AUD-01",
                    "{\"enabled\":true}", false, true)
            },
            new ChangeImpact("exec", "tech", "biz", "user", "sec", "comp", "lic",
                Risks, RollbackSteps, RecoverySteps),
            DateTimeOffset.UtcNow, "tester", true);

    [Fact]
    public async Task DesktopAssessmentPublishesItsScoresAndPayload()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "analyst", CollaborationRole.Analyst);

        var publisher = new DesktopPublisher(Client(factory, "analyst"));
        var published = await publisher.PublishAssessmentAsync(Tenant, LocalAssessment(Tenant));

        Assert.Equal(81, published.Overall);
        Assert.Equal(78, published.Security);
        Assert.Equal(84, published.Governance);
        Assert.Equal(80, published.Compliance);
        Assert.Equal(76, published.Risk);

        var submission = DesktopPublisher.ToSubmission(LocalAssessment(Tenant));
        Assert.Contains("\"tenantId\"", submission.PayloadJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Tenant, submission.PayloadJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DesktopPlanPublishesThroughTheService()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "designer", CollaborationRole.Designer);

        var publisher = new DesktopPublisher(Client(factory, "designer"));
        var published = await publisher.PublishPlanAsync(Tenant, LocalPlan(Tenant));

        Assert.Equal(Tenant, published.TenantId);
        Assert.Equal("Desktop plan", published.Title);
        Assert.Equal(nameof(DeploymentMode.GuidedDeployment), published.Mode);
        Assert.Equal(1, published.OperationCount);
    }

    [Fact]
    public async Task DesktopPublishRefusesAProfileForAnotherTenant()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "analyst", CollaborationRole.Analyst);

        var publisher = new DesktopPublisher(Client(factory, "analyst"));

        var assessment = await Assert.ThrowsAsync<InvalidOperationException>(
            () => publisher.PublishAssessmentAsync(Tenant, LocalAssessment("other-tenant")));
        Assert.Contains("not the selected shared tenant", assessment.Message, StringComparison.Ordinal);

        var plan = await Assert.ThrowsAsync<InvalidOperationException>(
            () => publisher.PublishPlanAsync(Tenant, LocalPlan("other-tenant")));
        Assert.Contains("not the selected shared tenant", plan.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DesktopSharedSessionPublishesBothRecordsAndApprovesThroughTheService()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "analyst", CollaborationRole.Analyst);
        await factory.SeedAsync(Tenant, "designer", CollaborationRole.Designer);
        await factory.SeedAsync(Tenant, "operator", CollaborationRole.Operator);
        await factory.SeedAsync(Tenant, "approver", CollaborationRole.Approver);

        var analyst = new DesktopSharedSession(Tenant, Client(factory, "analyst"));
        var publishedAssessment = await analyst.PublishAssessmentAsync(LocalAssessment(Tenant));

        var designer = new DesktopSharedSession(Tenant, Client(factory, "designer"));
        var publishedPlan = await designer.PublishPlanAsync(LocalPlan(Tenant));

        var operatorSession = new DesktopSharedSession(Tenant, Client(factory, "operator"));
        var started = await operatorSession.StartApprovalAsync(publishedPlan.Id, "ready for review");

        var approver = new DesktopSharedSession(Tenant, Client(factory, "approver"));
        var decided = await approver.DecideAsync(
            publishedPlan.Id, ApprovalDecision.Approve, "looks good", started.ConcurrencyStamp);

        var loaded = await designer.GetApprovalAsync(publishedPlan.Id);

        Assert.Equal(Tenant, publishedAssessment.TenantId);
        Assert.Equal(Tenant, publishedPlan.TenantId);
        Assert.Equal("PendingCompliance", decided.State);
        Assert.NotNull(loaded);
        Assert.Equal(decided.State, loaded!.State);
        Assert.Equal(1, loaded.HistoryCount);
    }

    [Fact]
    public async Task MissingCredential_IsReportedAsSignInRequired()
    {
        using var factory = new ServiceFactory();

        var anonymous = new CollaborationClient(factory.CreateClient());
        var error = await Assert.ThrowsAsync<CollaborationClientException>(() => anonymous.GetMeAsync());

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Contains("Sign in", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdentityListsMemberships()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "operator", CollaborationRole.Operator);

        var me = await Client(factory, "operator").GetMeAsync();

        Assert.Equal("operator", me.UserId);
        Assert.Contains(me.Memberships, m => m.TenantId == Tenant && m.Role == CollaborationRole.Operator);
    }

    [Fact]
    public async Task ApprovalCanBeStartedRead_ThenDecidedWithTheStamp()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "designer", CollaborationRole.Designer);
        await factory.SeedAsync(Tenant, "operator", CollaborationRole.Operator);
        await factory.SeedAsync(Tenant, "approver", CollaborationRole.Approver);

        var designer = Client(factory, "designer");
        var plan = await designer.PublishPlanAsync(Tenant, Plan());
        var started = await Client(factory, "operator").StartApprovalAsync(Tenant, plan.Id, "ready for review");
        var loaded = await designer.GetApprovalAsync(Tenant, plan.Id);

        Assert.Equal(started.Id, loaded!.Id);

        var decided = await Client(factory, "approver").DecideAsync(
            Tenant, plan.Id, ApprovalDecision.Approve, "looks good", loaded.ConcurrencyStamp);

        // Approval is staged: the first decision moves the request to compliance review.
        Assert.Equal("PendingCompliance", decided.State);
    }

    [Fact]
    public async Task AuditVerifiesAndListsChainedEntries()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "analyst", CollaborationRole.Analyst);
        await factory.SeedAsync(Tenant, "auditor", CollaborationRole.Auditor);

        await Client(factory, "analyst").PublishAssessmentAsync(Tenant, Submission());
        var client = Client(factory, "auditor");
        var entries = await client.ListAuditAsync(Tenant);
        var verification = await client.VerifyAuditAsync(Tenant);

        Assert.NotEmpty(entries);
        Assert.True(verification.Valid);
        Assert.True(verification.Checked >= entries.Count);
    }

    [Fact]
    public async Task MemberManagementRoundTrips()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "admin", CollaborationRole.ApplicationAdministrator);

        var client = Client(factory, "admin");
        await client.GrantMemberAsync(Tenant, "new-viewer", CollaborationRole.Viewer);
        var members = await client.ListMembersAsync(Tenant);

        Assert.Contains(members, m => m.UserId == "new-viewer" && m.Role == CollaborationRole.Viewer);

        await client.RemoveMemberAsync(Tenant, "new-viewer");
        members = await client.ListMembersAsync(Tenant);
        Assert.DoesNotContain(members, m => m.UserId == "new-viewer");
    }

    [Fact]
    public async Task UnknownPlanApproval_ReturnsNullInsteadOfThrowing()
    {
        using var factory = new ServiceFactory();
        await factory.SeedAsync(Tenant, "viewer", CollaborationRole.Viewer);

        Assert.Null(await Client(factory, "viewer").GetApprovalAsync(Tenant, Guid.NewGuid()));
    }

    private static ChangePlan Plan() =>
        new(Guid.NewGuid(), Tenant, DeploymentMode.GuidedDeployment, "Client plan", Array.Empty<string>(),
            new[] { new ChangeOperation("audit-enable", ModuleKey.Audit, OperationAction.Update, "audit", "{}", false, true) },
            new ChangeImpact("", "", "", "", "", "", "", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>()),
            DateTimeOffset.UtcNow, "designer", true);
}
