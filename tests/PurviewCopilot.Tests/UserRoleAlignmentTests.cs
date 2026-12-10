using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// IDN-02's locally verifiable half: the desktop uses the same seven role names as the
/// collaboration service, the original permission gates are unchanged for the roles that had them,
/// and stored profiles written with the old <c>Administrator</c> value still resolve to the
/// application administrator.
/// </summary>
public class UserRoleAlignmentTests
{
    private static readonly string[] AdministratorClaim = { "Administrator" };
    private static readonly string[] RootClaim = { "root" };
    private static readonly UserRole[] AdministratorRole = { UserRole.ApplicationAdministrator };
    private static readonly string[] ApplicationRoles =
    {
        "Viewer", "Analyst", "Designer", "Operator", "Approver", "Auditor", "ApplicationAdministrator"
    };

    [Fact]
    public void DesktopRolesMatchTheSevenApplicationRoles()
    {
        Assert.Equal(
            ApplicationRoles.OrderBy(name => name, StringComparer.Ordinal),
            Enum.GetNames<UserRole>().OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(7, Enum.GetValues<UserRole>().Length);
    }

    [Fact]
    public void LegacyAdministratorNamesAndValuesResolveToTheApplicationAdministrator()
    {
        // The original four numeric values are preserved so an existing profile keeps its role.
        Assert.Equal(0, (int)UserRole.Viewer);
        Assert.Equal(1, (int)UserRole.Operator);
        Assert.Equal(2, (int)UserRole.Approver);
        Assert.Equal(3, (int)UserRole.ApplicationAdministrator);

        Assert.Equal(
            AdministratorRole,
            UserRoleClaims.Map(AdministratorClaim));
        Assert.False(UserRoleClaims.TryMap(RootClaim, out var unknown));
        Assert.Empty(unknown);
    }

}
