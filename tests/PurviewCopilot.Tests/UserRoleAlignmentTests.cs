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

        var access = TenantAccessPolicy.ParseAssignments("dave=Administrator", "dave");
        Assert.Equal(UserRole.ApplicationAdministrator, access.Single(a => a.Identity == "dave").Role);

        Assert.True(TenantAccessPolicy.TryParseRole("administrator", out var legacy));
        Assert.Equal(UserRole.ApplicationAdministrator, legacy);
        Assert.False(TenantAccessPolicy.TryParseRole("root", out _));
    }

    [Fact]
    public void NewRolesCanReadButNotOperateApproveOrManage()
    {
        foreach (var role in new[] { UserRole.Analyst, UserRole.Designer, UserRole.Auditor })
        {
            var profile = Profile(new TenantAccess("user", role));

            Assert.True(TenantAccessPolicy.CanAccess(profile, "user"));
            Assert.False(TenantAccessPolicy.CanOperate(profile, "user"));
            Assert.False(TenantAccessPolicy.CanApprove(profile, "user"));
            Assert.False(TenantAccessPolicy.CanManage(profile, "user"));
        }
    }

    [Fact]
    public void ExistingGatesKeepTheirMeaningForTheOriginalRoles()
    {
        var viewer = Profile(new TenantAccess("v", UserRole.Viewer));
        Assert.True(TenantAccessPolicy.CanAccess(viewer, "v"));
        Assert.False(TenantAccessPolicy.CanOperate(viewer, "v"));
        Assert.False(TenantAccessPolicy.CanApprove(viewer, "v"));
        Assert.False(TenantAccessPolicy.CanManage(viewer, "v"));

        var op = Profile(new TenantAccess("o", UserRole.Operator));
        Assert.True(TenantAccessPolicy.CanOperate(op, "o"));
        Assert.False(TenantAccessPolicy.CanApprove(op, "o"));
        Assert.False(TenantAccessPolicy.CanManage(op, "o"));

        var approver = Profile(new TenantAccess("a", UserRole.Approver));
        Assert.True(TenantAccessPolicy.CanOperate(approver, "a"));
        Assert.True(TenantAccessPolicy.CanApprove(approver, "a"));
        Assert.False(TenantAccessPolicy.CanManage(approver, "a"));

        var admin = Profile(new TenantAccess("d", UserRole.ApplicationAdministrator));
        Assert.True(TenantAccessPolicy.CanOperate(admin, "d"));
        Assert.True(TenantAccessPolicy.CanApprove(admin, "d"));
        Assert.True(TenantAccessPolicy.CanManage(admin, "d"));
    }

    private static TenantProfile Profile(TenantAccess access) =>
        new("t", "Tenant", new AuthConfiguration(AuthMode.Certificate, "tenant", "client", "thumb", null, null),
            DateTimeOffset.UtcNow, "dave", new[] { access });
}
