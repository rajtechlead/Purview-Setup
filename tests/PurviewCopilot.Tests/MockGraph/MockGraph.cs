using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using PurviewCopilot.Application.Auth;

namespace PurviewCopilot.Tests.MockGraph;

/// <summary>
/// In-process Microsoft Graph transport for offline provisioning and discovery tests. It handles the
/// v1.0 and beta routes the product calls and never opens a socket.
/// </summary>
public sealed class MockGraph : HttpMessageHandler
{
    private const string GraphServicePrincipalId = "graph-sp-0001";
    private const string GlobalAdministratorRoleId = "ga-role-0001";
    private const string AdministratorUserId = "user-admin-0001";
    private const string AdministratorUpn = "admin@contoso.onmicrosoft.com";
    private static readonly string[] MultiFactorControl = { "mfa" };
    private static readonly string[] ApplicationMemberType = { "Application" };

    private readonly IReadOnlyList<MockGraphRole> _graphRoles;
    private readonly ConcurrentDictionary<string, MockApplication> _applications = new(StringComparer.Ordinal);
    private readonly List<MockRoleAssignment> _assignments = new();
    private readonly int _activeIncidents;
    private readonly int _highSeverityIncidents;
    private readonly bool _denyOrganizationRead;

    public MockGraph(int activeIncidents = 3, int highSeverityIncidents = 1, bool denyOrganizationRead = false)
    {
        _graphRoles = GraphPermissionManifest.ProvisionedNames
            .Select(name => new MockGraphRole(Guid.NewGuid().ToString(), name))
            .ToArray();
        _activeIncidents = activeIncidents;
        _highSeverityIncidents = highSeverityIncidents;
        _denyOrganizationRead = denyOrganizationRead;
    }

    public IReadOnlyCollection<MockApplication> Applications => _applications.Values.ToArray();
    public Uri? LastRequestUri { get; private set; }
    public string? LastConsistencyLevel { get; private set; }
    public IReadOnlyList<MockRoleAssignment> Assignments
    {
        get { lock (_assignments) return _assignments.ToArray(); }
    }

    public IReadOnlyList<MockGraphRole> GraphRoles => _graphRoles;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequestUri = request.RequestUri;
        LastConsistencyLevel = request.Headers.TryGetValues("ConsistencyLevel", out var consistency)
            ? string.Join(",", consistency)
            : null;
        var path = Uri.UnescapeDataString(request.RequestUri?.AbsolutePath ?? "/").TrimEnd('/');
        var beta = path.StartsWith("/beta/", StringComparison.Ordinal);
        var route = path.StartsWith("/v1.0/", StringComparison.Ordinal) ? path["/v1.0".Length..]
            : beta ? path["/beta".Length..]
            : path;

        var response = request.Method == HttpMethod.Get
            ? Get(route, beta, Query(request, "$filter"), Query(request, "$select"))
            : request.Method == HttpMethod.Post
                ? await PostAsync(request, route, cancellationToken).ConfigureAwait(false)
                : null;

        return response ?? Json(HttpStatusCode.NotFound,
            new { error = new { message = $"Mock Graph has no route for {request.Method} {path}." } });
    }

    private HttpResponseMessage? Get(string route, bool beta, string filter, string select)
    {
        if (beta && route == "/identity/conditionalAccess/policies")
        {
            return Json(HttpStatusCode.OK, new
            {
                value = new object[]
                {
                    new { id = "ca-1", state = "enabled", grantControls = new { builtInControls = MultiFactorControl } },
                    new { id = "ca-2", state = "enabled", grantControls = new { builtInControls = Array.Empty<string>() } }
                }
            });
        }

        return route switch
        {
            "/organization" => _denyOrganizationRead
                ? Json(HttpStatusCode.Forbidden, new
                {
                    error = new { code = "Authorization_RequestDenied", message = "Insufficient privileges." }
                })
                : Json(HttpStatusCode.OK,
                    new { value = new[] { new { id = "tenant-0001", displayName = "Contoso Ltd" } } }),
            "/domains" => Json(HttpStatusCode.OK, new
            {
                value = new[]
                {
                    new { id = "contoso.onmicrosoft.com", isInitial = true },
                    new { id = "contoso.com", isInitial = false }
                }
            }),
            "/users" => Count(filter.Contains("Guest", StringComparison.OrdinalIgnoreCase) ? 2
                : filter.Contains("accountEnabled", StringComparison.OrdinalIgnoreCase) ? 10 : 12),
            var _ when route.StartsWith("/users/", StringComparison.Ordinal) =>
                Json(HttpStatusCode.OK, new { id = AdministratorUserId, userPrincipalName = AdministratorUpn }),
            "/groups" => Count(6),
            "/servicePrincipals" => ServicePrincipals(filter, select),
            var _ when route == $"/servicePrincipals/{GraphServicePrincipalId}" => Json(HttpStatusCode.OK, new
            {
                id = GraphServicePrincipalId,
                appRoles = _graphRoles.Select(role => new
                {
                    id = role.Id,
                    value = role.Value,
                    displayName = role.Value,
                    allowedMemberTypes = ApplicationMemberType,
                    isEnabled = true
                }).ToArray()
            }),
            "/sites" => Count(8),
            "/teams" => Count(9),
            "/deviceManagement/managedDevices" => Count(7),
            "/directoryRoles" => DirectoryRoles(filter),
            var _ when route == $"/directoryRoles/{GlobalAdministratorRoleId}/members" => Count(3),
            "/roleManagement/directory/roleAssignments" => Count(5),
            "/roleManagement/directory/roleEligibilitySchedules" => Count(1),
            "/reports/authenticationMethods/userRegistrationDetails" => Count(8),
            var _ when route.StartsWith("/reports/getMailboxUsageDetail", StringComparison.Ordinal) =>
                Text("User Principal Name,Display Name,Item Count\n" +
                    "adele@contoso.com,Adele,10\n" +
                    "alex@contoso.com,Alex,20\n" +
                    "bianca@contoso.com,Bianca,30\n"),
            var _ when route.StartsWith("/reports/getOneDriveUsageAccountDetail", StringComparison.Ordinal) =>
                Text("Owner Principal Name,Site URL,Is Deleted,Storage Used\n" +
                    "adele@contoso.com,https://contoso.sharepoint.com/adele,False,1\n" +
                    "alex@contoso.com,https://contoso.sharepoint.com/alex,False,2\n"),
            "/subscribedSkus" => Json(HttpStatusCode.OK, new
            {
                value = new object[]
                {
                    new { skuPartNumber = "Microsoft 365 E5", consumedUnits = 10, prepaidUnits = new { enabled = 20 } },
                    new { skuPartNumber = "Microsoft 365 Copilot", consumedUnits = 4, prepaidUnits = new { enabled = 10 } }
                }
            }),
            "/security/secureScores" => Json(HttpStatusCode.OK,
                new { value = new[] { new { currentScore = 70.0, maxScore = 100.0 } } }),
            "/security/incidents" => Count(filter.Contains("severity eq 'high'", StringComparison.OrdinalIgnoreCase)
                ? _highSeverityIncidents : _activeIncidents),
            "/applications" => Json(HttpStatusCode.OK, new
            {
                value = new[] { new { id = "app-seeded-1", passwordCredentials = new[] { new { keyId = "11111111-1111-1111-1111-111111111111", displayName = "mock secret", hint = "abc", startDateTime = "2025-01-01T00:00:00Z", endDateTime = "2027-01-01T00:00:00Z" } } } }
            }),
            _ => null
        };
    }

    private static HttpResponseMessage ServicePrincipals(string filter, string select)
    {
        if (filter.Contains("appId eq", StringComparison.OrdinalIgnoreCase))
        {
            return Json(HttpStatusCode.OK,
                new { value = new[] { new { id = GraphServicePrincipalId, appId = GraphPermissionManifest.MicrosoftGraphAppId } } });
        }

        if (select.Contains("passwordCredentials", StringComparison.OrdinalIgnoreCase))
        {
            return Json(HttpStatusCode.OK, new
            {
                value = new[] { new { id = "sp-seeded-1", passwordCredentials = new[] { new { keyId = "11111111-1111-1111-1111-111111111111", displayName = "mock secret", hint = "abc", startDateTime = "2025-01-01T00:00:00Z", endDateTime = "2027-01-01T00:00:00Z" } } } }
            });
        }

        return Count(5);
    }

    private static HttpResponseMessage DirectoryRoles(string filter) =>
        filter.Contains("roleTemplateId", StringComparison.OrdinalIgnoreCase)
            ? Json(HttpStatusCode.OK, new { value = new[] { new { id = GlobalAdministratorRoleId } } })
            : Count(6);

    private async Task<HttpResponseMessage?> PostAsync(
        HttpRequestMessage request, string route, CancellationToken cancellationToken)
    {
        if (route == "/applications")
        {
            using var body = await ReadJsonAsync(request, cancellationToken).ConfigureAwait(false);
            var displayName = body.RootElement.TryGetProperty("displayName", out var name)
                ? name.GetString() ?? "Mock application" : "Mock application";
            var roles = body.RootElement.TryGetProperty("appRoles", out var appRoles) && appRoles.ValueKind == JsonValueKind.Array
                ? appRoles.EnumerateArray()
                    .Select(role => role.TryGetProperty("value", out var value) ? value.GetString() : null)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value!)
                    .ToArray()
                : Array.Empty<string>();

            var app = new MockApplication(Guid.NewGuid().ToString(), Guid.NewGuid().ToString(),
                displayName, roles, null, Array.Empty<string>());
            _applications[app.ObjectId] = app;

            return Json(HttpStatusCode.Created, new { id = app.ObjectId, appId = app.AppId, displayName });
        }

        if (route == "/servicePrincipals")
        {
            using var body = await ReadJsonAsync(request, cancellationToken).ConfigureAwait(false);
            var appId = body.RootElement.TryGetProperty("appId", out var id) ? id.GetString() ?? string.Empty : string.Empty;
            return Json(HttpStatusCode.Created, new { id = "sp-" + Guid.NewGuid(), appId });
        }

        if (TryApplicationRoute(route, "/addKey", out var keyObjectId))
        {
            if (!_applications.TryGetValue(keyObjectId, out var app)) return null;

            using var body = await ReadJsonAsync(request, cancellationToken).ConfigureAwait(false);
            var key = body.RootElement.GetProperty("keyCredential").GetProperty("key").GetString();
            _applications[keyObjectId] = app with { CertificateKey = key };
            return Json(HttpStatusCode.OK, new { keyId = Guid.NewGuid().ToString(), displayName = "Mock certificate" });
        }

        if (TryApplicationRoute(route, "/addPassword", out _))
        {
            return Json(HttpStatusCode.OK, new { secretText = "mock-secret", keyId = Guid.NewGuid().ToString() });
        }

        if (TryApplicationRoute(route, "/owners/$ref", out var ownerObjectId))
        {
            if (!_applications.TryGetValue(ownerObjectId, out var app)) return null;

            using var body = await ReadJsonAsync(request, cancellationToken).ConfigureAwait(false);
            var owner = body.RootElement.TryGetProperty("@odata.id", out var value) ? value.GetString() : null;
            if (!string.IsNullOrWhiteSpace(owner))
            {
                _applications[ownerObjectId] = app with { Owners = app.Owners.Append(owner).Distinct().ToArray() };
            }

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        if (route.StartsWith("/servicePrincipals/", StringComparison.Ordinal) &&
            route.EndsWith("/appRoleAssignments", StringComparison.Ordinal))
        {
            var servicePrincipalId = route["/servicePrincipals/".Length..^"/appRoleAssignments".Length];
            using var body = await ReadJsonAsync(request, cancellationToken).ConfigureAwait(false);
            var appRoleId = body.RootElement.GetProperty("appRoleId").GetString() ?? string.Empty;

            lock (_assignments)
            {
                if (_assignments.Any(a => a.ServicePrincipalId == servicePrincipalId && a.AppRoleId == appRoleId))
                {
                    return Json(HttpStatusCode.Conflict, new { error = new { message = "Permission already exists." } });
                }

                _assignments.Add(new MockRoleAssignment(servicePrincipalId, appRoleId));
            }

            return Json(HttpStatusCode.Created, new
            {
                id = Guid.NewGuid().ToString(),
                principalId = servicePrincipalId,
                appRoleId
            });
        }

        return null;
    }

    private static bool TryApplicationRoute(string route, string suffix, out string objectId)
    {
        objectId = string.Empty;
        if (!route.StartsWith("/applications/", StringComparison.Ordinal) ||
            !route.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        objectId = route["/applications/".Length..^suffix.Length];
        return true;
    }

    private static string Query(HttpRequestMessage request, string name)
    {
        var query = request.RequestUri?.Query;
        if (string.IsNullOrEmpty(query)) return string.Empty;

        foreach (var pair in query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            var key = separator < 0 ? pair : pair[..separator];
            if (!string.Equals(Uri.UnescapeDataString(key), name, StringComparison.Ordinal)) continue;

            var value = separator < 0 ? string.Empty : pair[(separator + 1)..];
            return Uri.UnescapeDataString(value.Replace("+", " ", StringComparison.Ordinal));
        }

        return string.Empty;
    }

    private static HttpResponseMessage Count(int count) =>
        Json(HttpStatusCode.OK, new Dictionary<string, object?>
        {
            ["@odata.count"] = count,
            ["value"] = Array.Empty<object>()
        });

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status)
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };

    private static HttpResponseMessage Text(string text) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(text, Encoding.UTF8, "text/csv")
        };

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var text = request.Content is null
            ? string.Empty
            : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
    }
}

public sealed record MockGraphRole(string Id, string Value);

public sealed record MockApplication(
    string ObjectId,
    string AppId,
    string DisplayName,
    IReadOnlyList<string> RoleValues,
    string? CertificateKey,
    IReadOnlyList<string> Owners);

public sealed record MockRoleAssignment(string ServicePrincipalId, string AppRoleId);
