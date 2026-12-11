using System.Text.Json;

namespace PurviewCopilot.Application.Auth;

/// <summary>A resolved Graph app role (permission name and its tenant role id).</summary>
public sealed record ApplicationPermissionRole(string Name, string Id);

/// <summary>
/// The JSON body used to create the Entra application registration. Keeping it here makes the
/// exact wire shape testable without a tenant: the registration declares both the least-privilege
/// Graph role assignments and the seven user-assignable application roles.
/// </summary>
public static class ApplicationRegistrationPayload
{
    private static readonly string[] UserMemberType = { "User" };

    public static JsonElement Build(string displayName, IReadOnlyList<ApplicationPermissionRole> graphRoles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentNullException.ThrowIfNull(graphRoles);

        var body = new
        {
            displayName,
            signInAudience = "AzureADMyOrg",
            appRoles = ApplicationRoleManifest.Roles.Select(role => new
            {
                id = role.Id,
                displayName = role.DisplayName,
                description = role.Description,
                allowedMemberTypes = UserMemberType,
                isEnabled = true,
                value = role.Value
            }).ToArray(),
            requiredResourceAccess = new[]
            {
                new
                {
                    resourceAppId = GraphPermissionManifest.MicrosoftGraphAppId,
                    resourceAccess = graphRoles.Select(role => new
                    {
                        id = role.Id,
                        type = "Role"
                    }).ToArray()
                }
            }
        };

        return JsonSerializer.SerializeToElement(body);
    }
}
