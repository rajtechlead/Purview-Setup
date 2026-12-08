using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The interactive administrator sign-in is the bootstrap for a first provisioning run. The Microsoft
/// Graph PowerShell public client has no pre-granted application permissions, so the wizard must ask
/// for the delegated write permissions and must explain a consent refusal instead of echoing it.
/// No browser is opened and no tenant is contacted here.
/// </summary>
public class InteractiveAdminScopeTests
{
    public InteractiveAdminScopeTests() => InteractiveTokenCache.Clear();

    [Fact]
    public void TheWritePermissionsProvisioningNeedsAreRequestedForEveryCloud()
    {
        foreach (var cloud in Enum.GetValues<CloudEnvironment>())
        {
            var scopes = InteractiveAdminScopes.For(cloud);

            Assert.Equal(4, scopes.Count);
            Assert.Contains("Application.ReadWrite.All", scopes.Select(s => s.Split('/')[^1]));
            Assert.Contains("AppRoleAssignment.ReadWrite.All", scopes.Select(s => s.Split('/')[^1]));
            Assert.Contains("Directory.Read.All", scopes.Select(s => s.Split('/')[^1]));
            Assert.Contains("Organization.Read.All", scopes.Select(s => s.Split('/')[^1]));
            Assert.All(scopes, scope => Assert.StartsWith(
                InteractiveAdminScopes.ResourceRoot(CloudProfiles.For(cloud).GraphScope) + "/", scope));
        }
    }

    [Fact]
    public void ASovereignCloudAsksItsOwnGraphHost()
    {
        var gccHigh = InteractiveAdminScopes.For(CloudEnvironment.GccHigh);

        Assert.All(gccHigh, scope => Assert.StartsWith("https://graph.microsoft.us/", scope, StringComparison.Ordinal));
        Assert.Equal("https://graph.microsoft.com", InteractiveAdminScopes.ResourceRoot("https://graph.microsoft.com/.default"));
    }

    [Fact]
    public void ASignedInTokenIsReusedOnlyForTheSameTenantAndResource()
    {
        var expires = DateTimeOffset.UtcNow.AddHours(1);
        InteractiveTokenCache.Store("tenant-a", "https://graph.microsoft.com", "token-a", expires);

        Assert.True(InteractiveTokenCache.TryGet("TENANT-A", "https://graph.microsoft.com/", DateTimeOffset.UtcNow, out var token));
        Assert.Equal("token-a", token);

        Assert.False(InteractiveTokenCache.TryGet("tenant-b", "https://graph.microsoft.com", DateTimeOffset.UtcNow, out _));
        Assert.False(InteractiveTokenCache.TryGet("tenant-a", "https://graph.microsoft.us", DateTimeOffset.UtcNow, out _));
        Assert.False(InteractiveTokenCache.TryGet("tenant-a", "https://graph.microsoft.com", expires, out _));
    }

    [Fact]
    public void AnExpiredOrEmptyEntryIsNeverHandedOut()
    {
        InteractiveTokenCache.Store("tenant-a", "https://graph.microsoft.com", string.Empty, DateTimeOffset.UtcNow.AddHours(1));
        Assert.False(InteractiveTokenCache.TryGet("tenant-a", "https://graph.microsoft.com", DateTimeOffset.UtcNow, out _));

        InteractiveTokenCache.Store("tenant-a", "https://graph.microsoft.com", "token-a", DateTimeOffset.UtcNow.AddHours(1));
        InteractiveTokenCache.Clear();
        Assert.False(InteractiveTokenCache.TryGet("tenant-a", "https://graph.microsoft.com", DateTimeOffset.UtcNow, out _));
    }

    [Fact]
    public void AConsentRefusalIsRecognisedAndGuidanceNamesThePermissions()
    {
        Assert.True(ProvisioningConsent.LooksLikeConsentFailure("AADSTS65001: The user or administrator has not consented"));
        Assert.True(ProvisioningConsent.LooksLikeConsentFailure("Insufficient privileges to complete the operation."));
        Assert.True(ProvisioningConsent.LooksLikeConsentFailure("Authorization_RequestDenied"));
        Assert.False(ProvisioningConsent.LooksLikeConsentFailure("The service principal already exists."));
        Assert.False(ProvisioningConsent.LooksLikeConsentFailure(null));

        Assert.Contains("Application.ReadWrite.All", ProvisioningConsent.Guidance, StringComparison.Ordinal);
        Assert.Contains("AppRoleAssignment.ReadWrite.All", ProvisioningConsent.Guidance, StringComparison.Ordinal);
        Assert.Contains("saved certificate", ProvisioningConsent.Guidance, StringComparison.OrdinalIgnoreCase);
    }
}
