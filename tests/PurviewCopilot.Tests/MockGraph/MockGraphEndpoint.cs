using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using PurviewCopilot.Application.Auth;

namespace PurviewCopilot.Tests.MockGraph;

/// <summary>
/// A loopback Microsoft Graph endpoint for offline provisioning and discovery runs. It implements
/// the v1.0 and beta routes the product actually calls: app creation, addKey/addPassword, owner
/// references, Graph role resolution, app-role assignments (admin consent), tenant/licence posture,
/// Conditional Access, Defender incidents and the usage-report CSVs. It never contacts Microsoft.
/// </summary>
public sealed class MockGraphEndpoint : IAsyncDisposable
{
    private const string GraphServicePrincipalId = "graph-sp-0001";
    private const string GlobalAdministratorRoleId = "ga-role-0001";
    private const string AdministratorUserId = "user-admin-0001";
    private const string AdministratorUpn = "admin@contoso.onmicrosoft.com";

    private readonly HttpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly IReadOnlyList<MockGraphRole> _graphRoles;
    private readonly ConcurrentDictionary<string, MockApplication> _applications = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _servicePrincipals = new(StringComparer.Ordinal);
    private readonly List<MockRoleAssignment> _assignments = new();

    private MockGraphEndpoint(HttpListener listener)
    {
        _listener = listener;
        _graphRoles = GraphPermissionManifest.Names
            .Select(name => new MockGraphRole(Guid.NewGuid().ToString(), name))
            .ToArray();
        _loop = Task.Run(AcceptLoopAsync);
    }

    public string BaseUrl { get; private set; } = string.Empty;
    public string BetaUrl => BaseUrl.Replace("/v1.0", "/beta", StringComparison.Ordinal);

    public IReadOnlyCollection<MockApplication> Applications => _applications.Values.ToArray();
    public IReadOnlyList<MockRoleAssignment> Assignments
    {
        get { lock (_assignments) return _assignments.ToArray(); }
    }

    public IReadOnlyList<MockGraphRole> GraphRoles => _graphRoles;

    public static MockGraphEndpoint Start()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        return new MockGraphEndpoint(listener) { BaseUrl = $"http://127.0.0.1:{port}/v1.0" };
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            try
            {
                await HandleAsync(context).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await WriteJsonAsync(context, 500, new { error = new { message = ex.Message } }).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var path = Uri.UnescapeDataString(request.Url?.AbsolutePath ?? "/").TrimEnd('/');
        var isBeta = path.StartsWith("/beta/", StringComparison.Ordinal);
        var route = path.StartsWith("/v1.0/", StringComparison.Ordinal) ? path["/v1.0".Length..]
            : isBeta ? path["/beta".Length..]
            : path;

        var query = request.QueryString;
        var method = request.HttpMethod;

        if (isBeta && method == "GET" && route == "/identity/conditionalAccess/policies")
        {
            await WriteJsonAsync(context, 200, new
            {
                value = new object[]
                {
                    new { id = "ca-1", state = "enabled", grantControls = new { builtInControls = new[] { "mfa" } } },
                    new { id = "ca-2", state = "enabled", grantControls = new { builtInControls = Array.Empty<string>() } }
                }
            }).ConfigureAwait(false);
            return;
        }

        if (method == "GET")
        {
            if (await TryGetAsync(context, route, query).ConfigureAwait(false)) return;
        }
        else if (method == "POST")
        {
            if (await TryPostAsync(context, route).ConfigureAwait(false)) return;
        }

        await WriteJsonAsync(context, 404, new { error = new { message = $"Mock Graph has no route for {method} {path}." } })
            .ConfigureAwait(false);
    }

    private async Task<bool> TryGetAsync(HttpListenerContext context, string route, System.Collections.Specialized.NameValueCollection query)
    {
        var filter = query["$filter"] ?? string.Empty;
        var select = query["$select"] ?? string.Empty;

        switch (route)
        {
            case "/organization":
                await WriteJsonAsync(context, 200, new
                {
                    value = new[] { new { id = "tenant-0001", displayName = "Contoso Ltd" } }
                }).ConfigureAwait(false);
                return true;

            case "/domains":
                await WriteJsonAsync(context, 200, new
                {
                    value = new[]
                    {
                        new { id = "contoso.onmicrosoft.com", isInitial = true },
                        new { id = "contoso.com", isInitial = false }
                    }
                }).ConfigureAwait(false);
                return true;

            case "/users":
                await WriteCountAsync(context, filter.Contains("Guest", StringComparison.OrdinalIgnoreCase) ? 2
                    : filter.Contains("accountEnabled", StringComparison.OrdinalIgnoreCase) ? 10 : 12).ConfigureAwait(false);
                return true;

            case var _ when route.StartsWith("/users/", StringComparison.Ordinal):
                await WriteJsonAsync(context, 200, new { id = AdministratorUserId, userPrincipalName = AdministratorUpn })
                    .ConfigureAwait(false);
                return true;

            case "/groups":
                await WriteCountAsync(context, 6).ConfigureAwait(false);
                return true;

            case "/servicePrincipals":
                if (filter.Contains("appId eq", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteJsonAsync(context, 200, new
                    {
                        value = new[] { new { id = GraphServicePrincipalId, appId = GraphPermissionManifest.MicrosoftGraphAppId } }
                    }).ConfigureAwait(false);
                    return true;
                }

                if (select.Contains("passwordCredentials", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteJsonAsync(context, 200, new
                    {
                        value = new[] { new { id = "sp-seeded-1", passwordCredentials = new[] { new { keyId = "11111111-1111-1111-1111-111111111111", displayName = "mock secret", hint = "abc", startDateTime = "2025-01-01T00:00:00Z", endDateTime = "2027-01-01T00:00:00Z" } } } }
                    }).ConfigureAwait(false);
                    return true;
                }

                await WriteCountAsync(context, 5).ConfigureAwait(false);
                return true;

            case var _ when route.StartsWith("/servicePrincipals/", StringComparison.Ordinal) && route.EndsWith("/appRoleAssignments", StringComparison.Ordinal):
                await WriteJsonAsync(context, 200, new { value = Assignments }).ConfigureAwait(false);
                return true;

            case var _ when route == $"/servicePrincipals/{GraphServicePrincipalId}":
                await WriteJsonAsync(context, 200, new
                {
                    id = GraphServicePrincipalId,
                    appRoles = _graphRoles.Select(role => new
                    {
                        id = role.Id,
                        value = role.Value,
                        displayName = role.Value,
                        allowedMemberTypes = new[] { "Application" },
                        isEnabled = true
                    }).ToArray()
                }).ConfigureAwait(false);
                return true;

            case "/sites":
                await WriteCountAsync(context, 8).ConfigureAwait(false);
                return true;

            case "/teams":
                await WriteCountAsync(context, 9).ConfigureAwait(false);
                return true;

            case "/deviceManagement/managedDevices":
                await WriteCountAsync(context, 7).ConfigureAwait(false);
                return true;

            case "/directoryRoles":
                if (filter.Contains("roleTemplateId", StringComparison.OrdinalIgnoreCase))
                {
                    await WriteJsonAsync(context, 200, new { value = new[] { new { id = GlobalAdministratorRoleId } } })
                        .ConfigureAwait(false);
                    return true;
                }

                await WriteCountAsync(context, 6).ConfigureAwait(false);
                return true;

            case var _ when route == $"/directoryRoles/{GlobalAdministratorRoleId}/members":
                await WriteCountAsync(context, 3).ConfigureAwait(false);
                return true;

            case "/roleManagement/directory/roleAssignments":
                await WriteCountAsync(context, 5).ConfigureAwait(false);
                return true;

            case "/roleManagement/directory/roleEligibilitySchedules":
                await WriteCountAsync(context, 1).ConfigureAwait(false);
                return true;

            case "/reports/authenticationMethods/userRegistrationDetails":
                await WriteCountAsync(context, 8).ConfigureAwait(false);
                return true;

            case var _ when route.StartsWith("/reports/getMailboxUsageDetail", StringComparison.Ordinal):
                await WriteTextAsync(context, 200, "User Principal Name,Display Name,Item Count\n" +
                    "adele@contoso.com,Adele,10\n" +
                    "alex@contoso.com,Alex,20\n" +
                    "bianca@contoso.com,Bianca,30\n").ConfigureAwait(false);
                return true;

            case var _ when route.StartsWith("/reports/getOneDriveUsageAccountDetail", StringComparison.Ordinal):
                await WriteTextAsync(context, 200, "Owner Principal Name,Site URL,Is Deleted,Storage Used\n" +
                    "adele@contoso.com,https://contoso.sharepoint.com/adele,False,1\n" +
                    "alex@contoso.com,https://contoso.sharepoint.com/alex,False,2\n").ConfigureAwait(false);
                return true;

            case "/subscribedSkus":
                await WriteJsonAsync(context, 200, new
                {
                    value = new object[]
                    {
                        new { skuPartNumber = "Microsoft 365 E5", consumedUnits = 10, prepaidUnits = new { enabled = 20 } },
                        new { skuPartNumber = "Microsoft 365 Copilot", consumedUnits = 4, prepaidUnits = new { enabled = 10 } }
                    }
                }).ConfigureAwait(false);
                return true;

            case "/security/secureScores":
                await WriteJsonAsync(context, 200, new
                {
                    value = new[] { new { currentScore = 70.0, maxScore = 100.0 } }
                }).ConfigureAwait(false);
                return true;

            case "/security/incidents":
                await WriteCountAsync(context, filter.Contains("severity eq 'high'", StringComparison.OrdinalIgnoreCase) ? 1 : 3)
                    .ConfigureAwait(false);
                return true;

            case "/applications":
                await WriteJsonAsync(context, 200, new
                {
                    value = new[] { new { id = "app-seeded-1", passwordCredentials = new[] { new { keyId = "11111111-1111-1111-1111-111111111111", displayName = "mock secret", hint = "abc", startDateTime = "2025-01-01T00:00:00Z", endDateTime = "2027-01-01T00:00:00Z" } } } }
                }).ConfigureAwait(false);
                return true;

            case var _ when route.StartsWith("/applications/", StringComparison.Ordinal):
                var objectId = route["/applications/".Length..];
                if (_applications.TryGetValue(objectId, out var app))
                {
                    await WriteJsonAsync(context, 200, new { id = app.ObjectId, appId = app.AppId, displayName = app.DisplayName })
                        .ConfigureAwait(false);
                    return true;
                }
                break;
        }

        return false;
    }

    private async Task<bool> TryPostAsync(HttpListenerContext context, string route)
    {
        switch (route)
        {
            case "/applications":
            {
                using var body = await ReadJsonAsync(context.Request).ConfigureAwait(false);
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

                await WriteJsonAsync(context, 201, new { id = app.ObjectId, appId = app.AppId, displayName })
                    .ConfigureAwait(false);
                return true;
            }

            case "/servicePrincipals":
            {
                using var body = await ReadJsonAsync(context.Request).ConfigureAwait(false);
                var appId = body.RootElement.TryGetProperty("appId", out var id) ? id.GetString() ?? string.Empty : string.Empty;
                var servicePrincipalId = "sp-" + Guid.NewGuid();
                _servicePrincipals[servicePrincipalId] = appId;
                await WriteJsonAsync(context, 201, new { id = servicePrincipalId, appId }).ConfigureAwait(false);
                return true;
            }

            case var _ when route.StartsWith("/applications/", StringComparison.Ordinal) && route.EndsWith("/addKey", StringComparison.Ordinal):
            {
                var objectId = route["/applications/".Length..^"/addKey".Length];
                if (!_applications.TryGetValue(objectId, out var app)) break;

                using var body = await ReadJsonAsync(context.Request).ConfigureAwait(false);
                var key = body.RootElement.GetProperty("keyCredential").GetProperty("key").GetString();
                _applications[objectId] = app with { CertificateKey = key };
                await WriteJsonAsync(context, 200, new { keyId = Guid.NewGuid().ToString(), displayName = "Mock certificate" })
                    .ConfigureAwait(false);
                return true;
            }

            case var _ when route.StartsWith("/applications/", StringComparison.Ordinal) && route.EndsWith("/addPassword", StringComparison.Ordinal):
                await WriteJsonAsync(context, 200, new { secretText = "mock-secret", keyId = Guid.NewGuid().ToString() })
                    .ConfigureAwait(false);
                return true;

            case var _ when route.StartsWith("/applications/", StringComparison.Ordinal) && route.EndsWith("/owners/$ref", StringComparison.Ordinal):
            {
                var objectId = route["/applications/".Length..^"/owners/$ref".Length];
                if (!_applications.TryGetValue(objectId, out var app)) break;

                using var body = await ReadJsonAsync(context.Request).ConfigureAwait(false);
                var owner = body.RootElement.TryGetProperty("@odata.id", out var value) ? value.GetString() : null;
                if (!string.IsNullOrWhiteSpace(owner))
                {
                    _applications[objectId] = app with { Owners = app.Owners.Append(owner).Distinct().ToArray() };
                }

                await WriteJsonAsync(context, 204, new { }).ConfigureAwait(false);
                return true;
            }

            case var _ when route.StartsWith("/servicePrincipals/", StringComparison.Ordinal) && route.EndsWith("/appRoleAssignments", StringComparison.Ordinal):
            {
                var servicePrincipalId = route["/servicePrincipals/".Length..^"/appRoleAssignments".Length];
                using var body = await ReadJsonAsync(context.Request).ConfigureAwait(false);
                var appRoleId = body.RootElement.GetProperty("appRoleId").GetString() ?? string.Empty;

                lock (_assignments)
                {
                    if (_assignments.Any(a => a.ServicePrincipalId == servicePrincipalId && a.AppRoleId == appRoleId))
                    {
                        // Matches Graph's duplicate-assignment response; the provisioner treats
                        // "already exists" as idempotent success.
                        context.Response.StatusCode = 409;
                        WriteJson(context, new { error = new { message = "Permission already exists." } });
                        context.Response.Close();
                        return true;
                    }

                    _assignments.Add(new MockRoleAssignment(servicePrincipalId, appRoleId));
                }

                await WriteJsonAsync(context, 201, new
                {
                    id = Guid.NewGuid().ToString(),
                    principalId = servicePrincipalId,
                    appRoleId
                }).ConfigureAwait(false);
                return true;
            }
        }

        return false;
    }

    private static Task WriteCountAsync(HttpListenerContext context, int count) =>
        WriteJsonAsync(context, 200, new Dictionary<string, object?>
        {
            ["@odata.count"] = count,
            ["value"] = Array.Empty<object>()
        });

    private static Task WriteJsonAsync(HttpListenerContext context, int status, object body)
    {
        context.Response.StatusCode = status;
        WriteJson(context, body);
        context.Response.Close();
        return Task.CompletedTask;
    }

    private static void WriteJson(HttpListenerContext context, object body)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body));
        context.Response.ContentType = "application/json";
        context.Response.ContentLength64 = bytes.Length;
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
    }

    private static async Task WriteTextAsync(HttpListenerContext context, int status, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        context.Response.StatusCode = status;
        context.Response.ContentType = "text/csv";
        context.Response.ContentLength64 = bytes.Length;
        await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        context.Response.Close();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpListenerRequest request)
    {
        using var reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8);
        var text = await reader.ReadToEndAsync().ConfigureAwait(false);
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _listener.Stop();
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (HttpListenerException)
        {
        }
        finally
        {
            _listener.Close();
            _stop.Dispose();
        }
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
