using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Workspace;

/// <summary>
/// Maps the Entra ID app-role claim values this product requests to the desktop's
/// <see cref="UserRole"/>. The seven current role names are accepted case-insensitively, plus the
/// legacy <c>Administrator</c> alias; anything else fails closed so a misconfigured registration
/// cannot grant access by accident. Claim values must be role names, not numeric enum values.
/// </summary>
public static class UserRoleClaims
{
    /// <summary>Maps every claim value, throwing for an unknown one so the caller can deny sign-in.</summary>
    public static IReadOnlyList<UserRole> Map(IEnumerable<string?>? appRoles)
    {
        var roles = new SortedSet<UserRole>();

        foreach (var value in appRoles ?? Array.Empty<string?>())
        {
            if (string.IsNullOrWhiteSpace(value)) continue;

            if (!TryParseClaim(value.Trim(), out var role))
            {
                throw new ArgumentException(
                    $"Unknown application role claim '{value}'; sign-in must be denied.",
                    nameof(appRoles));
            }

            roles.Add(role);
        }

        return roles.ToList();
    }

    /// <summary>Non-throwing form of <see cref="Map"/>; an unknown claim yields no roles.</summary>
    public static bool TryMap(IEnumerable<string?>? appRoles, out IReadOnlyList<UserRole> roles)
    {
        try
        {
            roles = Map(appRoles);
            return true;
        }
        catch (ArgumentException)
        {
            roles = Array.Empty<UserRole>();
            return false;
        }
    }

    /// <summary>
    /// The tenant access a signed-in identity carries from its token. A missing identity yields no
    /// access, and an unknown claim throws through <see cref="Map"/>.
    /// </summary>
    public static IReadOnlyList<TenantAccess> ToAccess(string? identity, IEnumerable<string?>? appRoles) =>
        string.IsNullOrWhiteSpace(identity)
            ? Array.Empty<TenantAccess>()
            : Map(appRoles).Select(role => new TenantAccess(identity.Trim(), role)).ToList();

    private static bool TryParseClaim(string value, out UserRole role)
    {
        if (string.Equals(value, "Administrator", StringComparison.OrdinalIgnoreCase))
        {
            role = UserRole.ApplicationAdministrator;
            return true;
        }

        foreach (var candidate in Enum.GetValues<UserRole>())
        {
            if (string.Equals(value, candidate.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                role = candidate;
                return true;
            }
        }

        role = default;
        return false;
    }
}
