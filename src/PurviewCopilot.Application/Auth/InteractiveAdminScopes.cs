namespace PurviewCopilot.Application.Auth;

using PurviewCopilot.Domain;

/// <summary>
/// The delegated Microsoft Graph permissions the interactive administrator sign-in needs before
/// authentication provisioning can write. The Microsoft Graph PowerShell public client is a
/// first-party public client with no pre-granted application permissions, so creating an app
/// registration, its service principal and its role assignments only succeeds when the signed-in
/// administrator consents to these delegated permissions. Without them Graph answers 403 and the
/// raw error reads like a product fault, so the wizard asks for them up front and explains a refusal.
/// </summary>
public static class InteractiveAdminScopes
{
    public static IReadOnlyList<string> Permissions { get; } = new[]
    {
        "Organization.Read.All",
        "Directory.Read.All",
        "Application.ReadWrite.All",
        "AppRoleAssignment.ReadWrite.All"
    };

    /// <summary>Reads the resource root out of a <c>.default</c> scope, for example https://graph.microsoft.com.</summary>
    public static string ResourceRoot(string graphScope)
    {
        const string suffix = "/.default";
        var scope = graphScope.TrimEnd('/');
        return scope.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? scope[..^suffix.Length]
            : scope;
    }

    public static IReadOnlyList<string> For(CloudEnvironment cloud) =>
        ForResource(ResourceRoot(CloudProfiles.For(cloud).GraphScope));

    public static IReadOnlyList<string> ForResource(string resourceRoot) =>
        Permissions.Select(permission => $"{resourceRoot.TrimEnd('/')}/{permission}").ToArray();

    public static string Describe() => string.Join(", ", Permissions);
}

/// <summary>
/// Holds the token the administrator just signed in for, so the provisioning step reuses it instead
/// of opening a second browser prompt. A token is reused only for the same tenant and the same Graph
/// resource, so a sovereign-cloud run can never pick up a commercial token.
/// </summary>
public static class InteractiveTokenCache
{
    private static readonly object Gate = new();
    private static Entry? _entry;

    private sealed record Entry(string TenantId, string ResourceRoot, string Token, DateTimeOffset ExpiresOn);

    public static void Store(string tenantId, string resourceRoot, string token, DateTimeOffset expiresOn)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || string.IsNullOrWhiteSpace(token)) return;

        lock (Gate)
        {
            _entry = new Entry(tenantId.Trim(), resourceRoot.TrimEnd('/'), token, expiresOn);
        }
    }

    public static bool TryGet(string tenantId, string resourceRoot, DateTimeOffset now, out string token)
    {
        lock (Gate)
        {
            if (_entry is { } entry &&
                string.Equals(entry.TenantId, tenantId?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(entry.ResourceRoot, resourceRoot.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) &&
                entry.ExpiresOn - now > TimeSpan.FromMinutes(1))
            {
                token = entry.Token;
                return true;
            }
        }

        token = string.Empty;
        return false;
    }

    public static void Clear()
    {
        lock (Gate)
        {
            _entry = null;
        }
    }
}

/// <summary>Turns a consent refusal into a message the operator can act on.</summary>
public static class ProvisioningConsent
{
    public static string Guidance { get; } =
        $"The administrator sign-in did not grant the delegated Microsoft Graph permissions the wizard needs " +
        $"({InteractiveAdminScopes.Describe()}). Sign in again and accept the consent prompt with an account " +
        "that may grant them, or provision with a saved certificate whose application holds " +
        "Application.ReadWrite.All and AppRoleAssignment.ReadWrite.All.";

    public static bool LooksLikeConsentFailure(string? message) =>
        !string.IsNullOrWhiteSpace(message) &&
        (message.Contains("AADSTS65001", StringComparison.OrdinalIgnoreCase) ||
         message.Contains("consent", StringComparison.OrdinalIgnoreCase) ||
         message.Contains("insufficient privileges", StringComparison.OrdinalIgnoreCase) ||
         message.Contains("Authorization_RequestDenied", StringComparison.OrdinalIgnoreCase));
}
