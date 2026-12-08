using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests.MockGraph;

public class MockGraphTests
{
    [Fact]
    public async Task RestDiscoveryReadsTheSeededTenant()
    {
        using var graph = new MockGraph();
        using var http = new HttpClient(graph, disposeHandler: false);
        var collector = new GraphTenantCollector(new StubTokenSource(), http);

        AssertSeededSnapshot(await collector.CollectAsync(Auth()));
    }

    [Fact]
    public async Task DiscoveryAndProvisioningUseTheLoopbackGraphOverride()
    {
        GraphEndpointOverride.UseMock("http://127.0.0.1:5005");
        try
        {
            using var graph = new MockGraph();
            using var http = new HttpClient(graph, disposeHandler: false);
            var tokens = new StubTokenSource();

            var collector = GraphCollectorFactory.Create(tokens, http, "rest");
            AssertSeededSnapshot(await collector.CollectAsync(Auth()));
            Assert.StartsWith("http://127.0.0.1:5005/v1.0/", graph.LastRequestUri!.ToString(), StringComparison.Ordinal);

            var provisioner = new GraphAuthenticationProvisioner(
                tokens, new ConnectionVerifier(tokens, http), http);
            var (appId, objectId) = await provisioner.CreateApplicationAsync("Override app", Auth());

            Assert.False(string.IsNullOrWhiteSpace(appId));
            Assert.False(string.IsNullOrWhiteSpace(objectId));
            Assert.StartsWith("http://127.0.0.1:5005/v1.0/", graph.LastRequestUri!.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            GraphEndpointOverride.Clear();
        }
    }

    [Fact]
    public async Task SdkDiscoveryMatchesTheRestCollector()
    {
        using var graph = new MockGraph();
        using var http = new HttpClient(graph, disposeHandler: false);
        var collector = new GraphSdkTenantCollector(new StubTokenSource(), http);

        AssertSeededSnapshot(await collector.CollectAsync(Auth()));
    }

    [Fact]
    public async Task SdkDiscoverySendsConsistencyLevelAndReportsZeroIncidentsAsCollected()
    {
        using var graph = new MockGraph(activeIncidents: 0, highSeverityIncidents: 0);
        using var http = new HttpClient(graph, disposeHandler: false);
        var collector = new GraphSdkTenantCollector(new StubTokenSource(), http);

        var snapshot = await collector.CollectAsync(Auth());

        Assert.Equal("eventual", graph.LastConsistencyLevel);
        Assert.True(snapshot.DefenderSignalsCollected);
        Assert.Equal(0, snapshot.DefenderActiveIncidents);
        Assert.Equal(0, snapshot.DefenderHighSeverityIncidents);
    }

    [Fact]
    public async Task ConnectionValidationReadsTheOrganizationThroughTheMockGraph()
    {
        using var graph = new MockGraph();
        using var http = new HttpClient(graph, disposeHandler: false);
        var verifier = new ConnectionVerifier(new StubTokenSource(), http);

        var (ok, message) = await verifier.ValidateAsync(Auth());

        Assert.True(ok);
        Assert.Equal("Connected to Contoso Ltd. Token and Graph permissions validated.", message);
    }

    [Fact]
    public async Task ConnectionValidationReportsDeniedOrganizationRead()
    {
        using var graph = new MockGraph(denyOrganizationRead: true);
        using var http = new HttpClient(graph, disposeHandler: false);
        var verifier = new ConnectionVerifier(new StubTokenSource(), http);

        var (ok, message) = await verifier.ValidateAsync(Auth());

        Assert.False(ok);
        Assert.Equal("Token acquired, but Graph returned 403. Confirm Organization.Read.All consent.", message);
    }

    [Fact]
    public async Task ProvisioningCreatesTheAppCertificateRolesAndAdminConsentAssignments()
    {
        using var graph = new MockGraph();
        using var http = new HttpClient(graph, disposeHandler: false);
        var tokens = new StubTokenSource();
        var provisioner = new GraphAuthenticationProvisioner(tokens, new ConnectionVerifier(tokens, http), http);

        var (appId, objectId) = await provisioner.CreateApplicationAsync("Offline provisioning app", Auth());
        var servicePrincipalId = await provisioner.CreateServicePrincipalAsync(appId, Auth());

        await provisioner.AddCertificateAsync(objectId, "bW9jay1jZXJ0aWZpY2F0ZQ==", Auth());
        await provisioner.AddOwnerAsync(objectId, "admin@contoso.onmicrosoft.com", Auth());
        await provisioner.GrantGraphAdminConsentAsync(servicePrincipalId, Auth());

        // Consent is idempotent: a repeated grant must not add duplicate assignments.
        await provisioner.GrantGraphAdminConsentAsync(servicePrincipalId, Auth());

        var app = Assert.Single(graph.Applications);
        Assert.Equal("Offline provisioning app", app.DisplayName);
        Assert.Equal(7, app.RoleValues.Count);
        Assert.Contains("ApplicationAdministrator", app.RoleValues);
        Assert.Equal("bW9jay1jZXJ0aWZpY2F0ZQ==", app.CertificateKey);
        Assert.Single(app.Owners);
        Assert.Contains($"directoryObjects/{AdministratorUserId}", app.Owners[0]);

        Assert.Equal(GraphPermissionManifest.ProvisionedNames.Count, graph.GraphRoles.Count);
        Assert.Equal(GraphPermissionManifest.ProvisionedNames.Count, graph.Assignments.Count);
        Assert.All(graph.Assignments, assignment => Assert.Equal(servicePrincipalId, assignment.ServicePrincipalId));
        Assert.Equal(graph.GraphRoles.Select(role => role.Id).OrderBy(id => id),
            graph.Assignments.Select(assignment => assignment.AppRoleId).OrderBy(id => id));
    }

    private static void AssertSeededSnapshot(TenantSnapshot snapshot)
    {
        Assert.True(snapshot.Warnings.Count == 0, string.Join(" | ", snapshot.Warnings));
        Assert.Equal("tenant-0001", snapshot.TenantId);
        Assert.Equal("Contoso Ltd", snapshot.TenantName);
        Assert.Equal("contoso.onmicrosoft.com", snapshot.TenantDomain);
        Assert.Equal(10, snapshot.UsersEnabled);
        Assert.Equal(2, snapshot.Guests);
        Assert.Equal(6, snapshot.Groups);
        Assert.Equal(5, snapshot.ServicePrincipals);
        Assert.Equal(8, snapshot.SharePointSites);
        Assert.Equal(9, snapshot.TeamsCount);
        Assert.Equal(7, snapshot.DevicesOnboarded);
        Assert.Equal(6, snapshot.DirectoryRoles);
        Assert.Equal(5, snapshot.DirectoryRoleAssignments);
        Assert.True(snapshot.PimEnabled);
        Assert.Equal(80.0, snapshot.MfaRegistrationPercent);
        Assert.Equal(2, snapshot.Licenses.Count);
        Assert.Equal(4, snapshot.CopilotLicenses);
        Assert.Equal(70.0, snapshot.SecureScorePercent);
        Assert.True(snapshot.DefenderSignalsCollected);
        Assert.Equal(3, snapshot.DefenderActiveIncidents);
        Assert.Equal(1, snapshot.DefenderHighSeverityIncidents);
        Assert.Equal(1, snapshot.AppRegistrationsWithSecrets);
        Assert.Equal(1, snapshot.ServicePrincipalsWithSecrets);
        Assert.Equal(3, snapshot.GlobalAdministrators);
        Assert.Equal(2, snapshot.ConditionalAccessPolicies);
        Assert.Equal(2, snapshot.ConditionalAccessPoliciesEnabled);
        Assert.Equal(1, snapshot.ConditionalAccessMfaPolicies);
        Assert.Equal(3, snapshot.ExchangeMailboxes);
        Assert.Equal(2, snapshot.OneDriveAccounts);
    }

    private const string AdministratorUserId = "user-admin-0001";

    private static AuthConfiguration Auth() => new(
        AuthMode.Certificate,
        "11111111-1111-1111-1111-111111111111",
        "22222222-2222-2222-2222-222222222222",
        "mock-thumbprint",
        null,
        null);

    private sealed class StubTokenSource : IGraphTokenSource
    {
        public Task<string> GetGraphTokenAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            Task.FromResult("mock-graph-token");
    }
}
