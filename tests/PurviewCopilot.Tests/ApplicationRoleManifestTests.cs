using System.Text.Json;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// IDN-02's offline half: the registration must declare the seven user-assignable application
/// roles with the same names the service enforces and the desktop maps from claims. Assignment,
/// sign-in and the resulting role claims still need IDN-01 and a tenant.
/// </summary>
public class ApplicationRoleManifestTests
{
    private static readonly string[] UserMemberType = { "User" };
    private static readonly string[] ExpectedValues =
    {
        "Viewer", "Operator", "Approver", "ApplicationAdministrator", "Analyst", "Designer", "Auditor"
    };

    [Fact]
    public void RolesCoverTheSevenSharedNamesAndMapFromClaims()
    {
        var values = ApplicationRoleManifest.Roles.Select(role => role.Value).ToArray();

        Assert.Equal(ExpectedValues.OrderBy(v => v), values.OrderBy(v => v));
        Assert.Equal(Enum.GetValues<UserRole>().Length, values.Length);

        // The claim mapper must accept every declared value, so provisioning and sign-in cannot drift.
        var mapped = UserRoleClaims.Map(values);
        Assert.Equal(Enum.GetValues<UserRole>().OrderBy(role => role), mapped);
    }

    [Fact]
    public void RoleIdsAreUniqueStableGuids()
    {
        var first = ApplicationRoleManifest.Roles;
        var second = ApplicationRegistrationPayload.Build("Stability check", Array.Empty<ApplicationPermissionRole>())
            .GetProperty("appRoles")
            .EnumerateArray()
            .Select(role => role.GetProperty("id").GetGuid())
            .ToArray();

        Assert.Equal(first.Count, first.Select(role => role.Id).Distinct().Count());
        Assert.All(first, role => Assert.NotEqual(Guid.Empty, role.Id));
        Assert.Equal(first.Select(role => role.Id), second);
    }

    [Fact]
    public void RegistrationDeclaresUserAssignableEnabledRoles()
    {
        var payload = ApplicationRegistrationPayload.Build("Purview test app", Array.Empty<ApplicationPermissionRole>());
        var roles = payload.GetProperty("appRoles").EnumerateArray().ToArray();

        Assert.Equal("Purview test app", payload.GetProperty("displayName").GetString());
        Assert.Equal("AzureADMyOrg", payload.GetProperty("signInAudience").GetString());
        Assert.Equal(ExpectedValues.Length, roles.Length);

        foreach (var role in roles)
        {
            Assert.True(role.GetProperty("isEnabled").GetBoolean());
            Assert.Equal(UserMemberType, role.GetProperty("allowedMemberTypes").EnumerateArray()
                .Select(value => value.GetString()).ToArray());
            Assert.False(string.IsNullOrWhiteSpace(role.GetProperty("displayName").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(role.GetProperty("description").GetString()));
            Assert.Contains(role.GetProperty("value").GetString(), ExpectedValues);
        }
    }

    [Fact]
    public void RegistrationRequestsOnlyTheResolvedGraphAppRoles()
    {
        var appRoleId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var payload = ApplicationRegistrationPayload.Build(
            "Purview test app",
            new[] { new ApplicationPermissionRole("Organization.Read.All", appRoleId.ToString()) });

        var access = Assert.Single(payload.GetProperty("requiredResourceAccess").EnumerateArray());
        Assert.Equal(GraphPermissionManifest.MicrosoftGraphAppId, access.GetProperty("resourceAppId").GetString());

        var role = Assert.Single(access.GetProperty("resourceAccess").EnumerateArray());
        Assert.Equal(appRoleId, role.GetProperty("id").GetGuid());
        Assert.Equal("Role", role.GetProperty("type").GetString());

        // No write permission may be requested by the registration path.
        Assert.True(GraphPermissionManifest.IsReadOnly(GraphPermissionManifest.Names));
    }
}
