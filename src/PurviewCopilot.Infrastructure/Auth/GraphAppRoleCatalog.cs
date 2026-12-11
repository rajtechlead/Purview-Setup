using System.Text.Json;

namespace PurviewCopilot.Infrastructure.Auth;

public sealed record GraphAppRole(string Name, string Id);

/// <summary>
/// Resolves permission names to the app role ids published by the tenant's Microsoft Graph
/// service principal. Resolving at runtime keeps the product free of hardcoded role GUIDs and
/// fails loudly when a permission does not exist instead of requesting an unknown id.
/// </summary>
public static class GraphAppRoleCatalog
{
    public static (IReadOnlyList<GraphAppRole> Resolved, IReadOnlyList<string> Missing) Resolve(
        JsonElement servicePrincipal,
        IEnumerable<string> permissionNames) =>
        Split(permissionNames, CollectRoles(servicePrincipal));

    private static Dictionary<string, GraphAppRole> CollectRoles(JsonElement servicePrincipal)
    {
        var available = new Dictionary<string, GraphAppRole>(StringComparer.OrdinalIgnoreCase);
        if (!TryGetAppRoles(servicePrincipal, out var appRoles))
        {
            return available;
        }

        foreach (var role in appRoles.EnumerateArray())
        {
            if (ReadRole(role) is { } parsed)
            {
                available[parsed.Name] = parsed;
            }
        }

        return available;
    }

    private static bool TryGetAppRoles(JsonElement servicePrincipal, out JsonElement appRoles)
    {
        appRoles = default;
        if (servicePrincipal.ValueKind != JsonValueKind.Object ||
            !servicePrincipal.TryGetProperty("appRoles", out appRoles))
        {
            return false;
        }

        return appRoles.ValueKind == JsonValueKind.Array;
    }

    private static GraphAppRole? ReadRole(JsonElement role)
    {
        if (role.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var value = role.TryGetProperty("value", out var v) ? v.GetString() : null;
        var id = role.TryGetProperty("id", out var i) ? i.GetString() : null;
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return new GraphAppRole(value, id);
    }

    private static (IReadOnlyList<GraphAppRole> Resolved, IReadOnlyList<string> Missing) Split(
        IEnumerable<string> permissionNames,
        Dictionary<string, GraphAppRole> available)
    {
        var resolved = new List<GraphAppRole>();
        var missing = new List<string>();

        foreach (var name in permissionNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (available.TryGetValue(name, out var role)) resolved.Add(role);
            else missing.Add(name);
        }

        return (resolved, missing);
    }
}
