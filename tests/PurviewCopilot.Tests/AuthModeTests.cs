using Azure.Identity;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

public class AuthModeTests
{
    private static AuthConfiguration Auth(
        AuthMode mode,
        string tenantId = "11111111-1111-1111-1111-111111111111",
        string clientId = "22222222-2222-2222-2222-222222222222",
        string? thumbprint = null,
        string? secret = null,
        string? managedIdentityClientId = null) =>
        new(mode, tenantId, clientId, thumbprint, secret, managedIdentityClientId);

    private static EntraTokenProvider Provider() => new(null!);

    [Fact]
    public void CertificateIsTheDefaultAuthMode()
    {
        Assert.Equal(0, (int)AuthMode.Certificate);
        Assert.Equal(AuthMode.Certificate, AuthConfiguration.Empty.Mode);
        Assert.Equal(AuthMode.Certificate, new AppSettings().Auth.Mode);
    }

    [Fact]
    public void ManagedIdentity_BuildsSystemAndUserAssignedCredentials_WithoutCertificateMaterial()
    {
        var system = Provider().CreateCredential(Auth(AuthMode.ManagedIdentity));
        var userAssigned = Provider().CreateCredential(
            Auth(AuthMode.ManagedIdentity, managedIdentityClientId: "33333333-3333-3333-3333-333333333333"));

        Assert.IsType<ManagedIdentityCredential>(system);
        Assert.IsType<ManagedIdentityCredential>(userAssigned);
        EntraTokenProvider.Validate(Auth(AuthMode.ManagedIdentity));
    }

    [Fact]
    public void Interactive_BuildsTheBrowserCredential_AndNeedsNoSecretOrThumbprint()
    {
        var credential = Provider().CreateCredential(Auth(AuthMode.Interactive));

        Assert.IsType<InteractiveBrowserCredential>(credential);
        EntraTokenProvider.Validate(Auth(AuthMode.Interactive));
    }

    [Fact]
    public void SecondaryModes_StillRequireValidTenantAndClientIds()
    {
        Assert.Throws<InvalidOperationException>(() =>
            EntraTokenProvider.Validate(Auth(AuthMode.ManagedIdentity, tenantId: "not-a-guid")));
        Assert.Throws<InvalidOperationException>(() =>
            EntraTokenProvider.Validate(Auth(AuthMode.Interactive, clientId: string.Empty)));
    }

    [Fact]
    public void CertificateAndClientSecret_StillRequireTheirOwnMaterial()
    {
        Assert.Throws<InvalidOperationException>(() =>
            EntraTokenProvider.Validate(Auth(AuthMode.Certificate)));
        Assert.Throws<InvalidOperationException>(() =>
            EntraTokenProvider.Validate(Auth(AuthMode.ClientSecret)));

        EntraTokenProvider.Validate(Auth(AuthMode.Certificate, thumbprint: "ABCDEF"));
        EntraTokenProvider.Validate(Auth(AuthMode.ClientSecret, secret: "lab-secret"));
    }

    [Fact]
    public void UnsupportedAuthMode_FailsClosed()
    {
        Assert.Throws<NotSupportedException>(() =>
            Provider().CreateCredential(Auth((AuthMode)99)));
    }
}
