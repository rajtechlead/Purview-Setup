using System.Net;
using System.Text;
using System.Text.Json;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// Drives the real provisioning POST through a fake transport so the application-role payload and
/// the JsonElement write path are observed as bytes on the wire, not only in the payload builder.
/// </summary>
public class GraphAuthenticationProvisionerWireTests
{
    private static readonly string[] ApplicationMemberTypes = { "Application" };

    [Fact]
    public async Task CreateApplicationSendsTheManifestRolesAndResolvedGraphRoles()
    {
        var graphRoles = GraphRoles();
        using var handler = new RecordingHandler(graphRoles);
        using var http = new HttpClient(handler);
        var provisioner = Provisioner(http);

        var (applicationId, objectId) = await provisioner.CreateApplicationAsync("Purview wire test app", Auth());

        Assert.Equal("new-app-id", applicationId);
        Assert.Equal("new-object-id", objectId);

        var request = Assert.Single(handler.Requests, item =>
            item.Method == HttpMethod.Post && item.Uri.EndsWith("/applications", StringComparison.Ordinal));
        Assert.Equal("Bearer mock-graph-token", request.Authorization);
        Assert.Equal("application/json", request.ContentType);
        Assert.NotNull(request.Body);

        using var document = JsonDocument.Parse(request.Body!);
        var root = document.RootElement;

        Assert.Equal("Purview wire test app", root.GetProperty("displayName").GetString());
        Assert.Equal("AzureADMyOrg", root.GetProperty("signInAudience").GetString());

        var appRoles = root.GetProperty("appRoles").EnumerateArray()
            .Select(role => role.GetProperty("value").GetString())
            .ToArray();
        Assert.Equal(
            ApplicationRoleManifest.Roles.Select(role => role.Value).OrderBy(value => value, StringComparer.Ordinal),
            appRoles.OrderBy(value => value, StringComparer.Ordinal));

        // The registration must request exactly the role IDs resolved from the Graph service
        // principal, not the manifest names or a hard-coded permission list.
        var access = Assert.Single(root.GetProperty("requiredResourceAccess").EnumerateArray());
        Assert.Equal(GraphPermissionManifest.MicrosoftGraphAppId, access.GetProperty("resourceAppId").GetString());

        var requestedIds = access.GetProperty("resourceAccess").EnumerateArray()
            .Select(role => role.GetProperty("id").GetString())
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(graphRoles.Select(role => role.Id).OrderBy(id => id, StringComparer.Ordinal), requestedIds);
        Assert.All(access.GetProperty("resourceAccess").EnumerateArray(), role =>
            Assert.Equal("Role", role.GetProperty("type").GetString()));
    }

    [Fact]
    public async Task GrantGraphAdminConsentPostsEveryResolvedRoleAndTreatsAnExistingAssignmentAsSuccess()
    {
        var graphRoles = GraphRoles();
        using var handler = new RecordingHandler(graphRoles, graphRoles[0].Id);
        using var http = new HttpClient(handler);
        var provisioner = Provisioner(http);

        await provisioner.GrantGraphAdminConsentAsync("consented-service-principal", Auth());

        var assignments = handler.Requests
            .Where(request => request.Method == HttpMethod.Post &&
                request.Uri.EndsWith("/appRoleAssignments", StringComparison.Ordinal))
            .ToArray();

        var assignedRoleIds = new List<string>();
        foreach (var assignment in assignments)
        {
            using var body = JsonDocument.Parse(assignment.Body!);
            var root = body.RootElement;
            Assert.Equal("consented-service-principal", root.GetProperty("principalId").GetString());
            Assert.Equal("graph-service-principal-id", root.GetProperty("resourceId").GetString());
            assignedRoleIds.Add(root.GetProperty("appRoleId").GetString()!);
        }

        Assert.Equal(
            graphRoles.Select(role => role.Id).OrderBy(id => id, StringComparer.Ordinal),
            assignedRoleIds.OrderBy(id => id, StringComparer.Ordinal));
        Assert.Equal(1, handler.ExistingAssignmentResponses);
    }

    private static GraphAuthenticationProvisioner Provisioner(HttpClient http)
    {
        var tokens = new StubTokenSource();
        return new GraphAuthenticationProvisioner(
            tokens, new ConnectionVerifier(tokens, http), http);
    }

    private static GraphAppRole[] GraphRoles() =>
        GraphPermissionManifest.ProvisionedNames
            .Select(name => new GraphAppRole(name, Guid.NewGuid().ToString()))
            .ToArray();

    private static AuthConfiguration Auth() => new(
        AuthMode.Certificate,
        "11111111-1111-1111-1111-111111111111",
        "22222222-2222-2222-2222-222222222222",
        "mock-thumbprint",
        null,
        null);

    private sealed record CapturedRequest(
        HttpMethod Method,
        string Uri,
        string? Body,
        string? Authorization,
        string? ContentType);

    private sealed class StubTokenSource : IGraphTokenSource
    {
        public Task<string> GetGraphTokenAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            Task.FromResult("mock-graph-token");
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly IReadOnlyList<GraphAppRole> _graphRoles;
        private readonly string? _existingRoleId;

        public RecordingHandler(IReadOnlyList<GraphAppRole> graphRoles, string? existingRoleId = null)
        {
            _graphRoles = graphRoles;
            _existingRoleId = existingRoleId;
        }

        public List<CapturedRequest> Requests { get; } = new();
        public int ExistingAssignmentResponses { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var query = request.RequestUri.Query;
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new CapturedRequest(
                request.Method,
                request.RequestUri.ToString(),
                body,
                request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType));

            if (request.Method == HttpMethod.Get &&
                path.EndsWith("/servicePrincipals", StringComparison.Ordinal) &&
                query.Contains("appId", StringComparison.Ordinal))
            {
                return Json(new { value = new[] { new { id = "graph-service-principal-id" } } });
            }

            if (request.Method == HttpMethod.Get &&
                path.EndsWith("/servicePrincipals/graph-service-principal-id", StringComparison.Ordinal))
            {
                return Json(new
                {
                    appRoles = _graphRoles.Select(role => new
                    {
                        id = role.Id,
                        value = role.Name,
                        isEnabled = true,
                        allowedMemberTypes = ApplicationMemberTypes
                    }).ToArray()
                });
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/applications", StringComparison.Ordinal))
            {
                return Json(new { appId = "new-app-id", id = "new-object-id" }, HttpStatusCode.Created);
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/appRoleAssignments", StringComparison.Ordinal))
            {
                using var assignment = JsonDocument.Parse(body ?? "{}");
                var appRoleId = assignment.RootElement.GetProperty("appRoleId").GetString();
                if (string.Equals(appRoleId, _existingRoleId, StringComparison.Ordinal))
                {
                    ExistingAssignmentResponses++;
                    return Json(new { error = new { message = "Permission being assigned already exists." } },
                        HttpStatusCode.BadRequest);
                }

                return Json(new { id = "new-assignment-id" }, HttpStatusCode.Created);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"error\":{\"message\":\"Unexpected test request\"}}",
                    Encoding.UTF8, "application/json")
            };
        }

        private static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status)
            {
                Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
            };
    }
}
