using Azure.Identity;
using Azure.Identity.Broker;
using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Auth;
using Xunit;

namespace PurviewCopilot.Tests;

public class AuthModeTests
{
    private static readonly string[] ExpectedBrokerFile = { "WindowsBrokerSignIn.cs" };

    private static AuthConfiguration Auth(
        AuthMode mode,
        string tenantId = "11111111-1111-1111-1111-111111111111",
        string clientId = "22222222-2222-2222-2222-222222222222",
        string? thumbprint = null,
        string? secret = null,
        string? managedIdentityClientId = null) =>
        new(mode, tenantId, clientId, thumbprint, secret, managedIdentityClientId);

    private static EntraTokenProvider Provider() => new(null!);

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src"))) return directory.FullName;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public void EveryInteractiveCredentialIsBuiltInOnePlace()
    {
        // The settings sign-in, the provisioning bootstrap and the interactive auth mode must all get
        // the same credential: WAM on Windows, browser elsewhere. A second construction site is how
        // the bootstrap silently went back to a browser-only credential.
        var offenders = Directory
            .EnumerateFiles(Path.Combine(FindRepositoryRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => File.ReadAllText(path).Contains("new InteractiveBrowserCredential", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Equal(ExpectedBrokerFile, offenders);
    }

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
    public void Interactive_UsesTheWindowsBrokerOptions_OnlyWhereTheBrokerExists()
    {
        // WAM refuses to start without a parent window handle, so the handle is part of the contract.
        Assert.Null(WindowsBrokerSignIn.TryCreateOptions(
            "11111111-1111-1111-1111-111111111111",
            "22222222-2222-2222-2222-222222222222",
            new Uri("https://login.microsoftonline.com/"),
            IntPtr.Zero));

        var options = WindowsBrokerSignIn.TryCreateOptions(
            "11111111-1111-1111-1111-111111111111",
            "22222222-2222-2222-2222-222222222222",
            new Uri("https://login.microsoftonline.com/"),
            new IntPtr(0x1234));

        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(options);
            return;
        }

        var broker = Assert.IsType<InteractiveBrowserCredentialBrokerOptions>(options);
        Assert.True(broker.UseDefaultBrokerAccount);
        Assert.Equal("11111111-1111-1111-1111-111111111111", broker.TenantId);
        Assert.Equal("22222222-2222-2222-2222-222222222222", broker.ClientId);
    }

    [Fact]
    public void Interactive_BuildsTheSameCredentialTypeOnEveryHost()
    {
        // WAM and the browser fallback are the same credential type, so callers cannot tell them
        // apart and the fallback keeps working when the broker is missing.
        var credential = Provider().CreateCredential(Auth(AuthMode.Interactive));

        Assert.IsType<InteractiveBrowserCredential>(credential);
    }

    [Fact]
    public void Interactive_SignsInWithoutATypedTenant_ForTheAdministratorBootstrap()
    {
        // The plug-and-play sign-in fills the tenant from the chosen account, so an empty tenant
        // must not block it; every other mode still needs a tenant GUID.
        EntraTokenProvider.Validate(Auth(AuthMode.Interactive, tenantId: string.Empty));
        Assert.IsType<InteractiveBrowserCredential>(
            Provider().CreateCredential(Auth(AuthMode.Interactive, tenantId: string.Empty)));

        Assert.Throws<InvalidOperationException>(() =>
            EntraTokenProvider.Validate(Auth(AuthMode.Certificate, tenantId: string.Empty, thumbprint: "ABCDEF")));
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
