using System.Reflection;
using System.Runtime.Versioning;
using PurviewCopilot.Infrastructure.Auth;
using PurviewCopilot.Infrastructure.Security;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// CA1416 is enforced rather than suppressed: Windows-only adapters declare their platform, and the
/// default secret protector is chosen behind a platform guard. Off Windows it fails closed instead
/// of writing a secret with an unsupported protector.
/// </summary>
public class PlatformGuardTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    [Fact]
    public void WindowsOnlyAdaptersDeclareTheirSupportedPlatform()
    {
        foreach (var type in new[] { typeof(DpapiSecretProtector), typeof(WindowsCertificateService) })
        {
            var attribute = type.GetCustomAttribute<SupportedOSPlatformAttribute>();

            Assert.True(attribute is not null, $"{type.Name} must declare [SupportedOSPlatform(\"windows\")].");
            Assert.Equal("windows", attribute!.PlatformName);
        }
    }

    [Fact]
    public void DefaultProtectorFollowsTheHostPlatformAndFailsClosedElsewhere()
    {
        var protector = SecretProtection.Default;

        if (OperatingSystem.IsWindows())
        {
            Assert.Same(DpapiSecretProtector.Default, protector);
        }
        else
        {
            Assert.Throws<PlatformNotSupportedException>(() => protector.Protect("secret"));
            Assert.Equal("plain", protector.Unprotect("plain"));
            Assert.Null(protector.Unprotect("dpapi:v1:AAAA"));
        }
    }

    [Fact]
    public void PlatformWarningsAreEnforcedRatherThanSuppressed()
    {
        var props = File.ReadAllText(Path.Combine(Root, "Directory.Build.props"));

        Assert.DoesNotContain("NoWarn>$(NoWarn);CA1416", props, StringComparison.Ordinal);
        Assert.Contains("WarningsAsErrors>$(WarningsAsErrors);CA1416", props, StringComparison.Ordinal);
    }
}
