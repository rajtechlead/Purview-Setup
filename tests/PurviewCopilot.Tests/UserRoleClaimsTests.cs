using PurviewCopilot.Application.Workspace;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// IDN-02's claim half: the desktop must map Entra app-role claim values to the same seven roles
/// the service enforces, accept the legacy alias, and fail closed on anything it does not know.
/// </summary>
public class UserRoleClaimsTests
{
    private static readonly string[] AdministratorClaim = { "Administrator" };
    private static readonly string[] RootClaim = { "Root" };
    private static readonly string[] UnknownRoleClaims = { "Viewer", "Root" };
    private static readonly string[] NumericClaim = { "3" };
    [Fact]
    public void EveryApplicationRoleClaimMapsToItsRole()
    {
        foreach (var role in Enum.GetValues<UserRole>())
        {
            var mapped = UserRoleClaims.Map(new[] { role.ToString(), role.ToString().ToUpperInvariant() });

            Assert.Equal(new[] { role }, mapped);
        }

        var all = UserRoleClaims.Map(Enum.GetNames<UserRole>());
        Assert.Equal(Enum.GetValues<UserRole>().OrderBy(role => role), all);
    }

    [Fact]
    public void LegacyAdministratorClaimMapsToTheApplicationAdministrator()
    {
        Assert.Equal(
            new[] { UserRole.ApplicationAdministrator },
            UserRoleClaims.Map(AdministratorClaim));
    }

    [Fact]
    public void DuplicatesAndBlankClaimsCollapse()
    {
        var mapped = UserRoleClaims.Map(new[] { "Auditor", "auditor", " ", null, "Viewer" });

        Assert.Equal(new[] { UserRole.Viewer, UserRole.Auditor }, mapped);
        Assert.Empty(UserRoleClaims.Map(null));
    }

    [Fact]
    public void UnknownClaimFailsClosed()
    {
        Assert.Throws<ArgumentException>(() => UserRoleClaims.Map(RootClaim));
        Assert.False(UserRoleClaims.TryMap(UnknownRoleClaims, out var roles));
        Assert.Empty(roles);

        // Numeric enum values are not role names and must not be accepted as claims.
        Assert.False(UserRoleClaims.TryMap(NumericClaim, out _));
    }

}
