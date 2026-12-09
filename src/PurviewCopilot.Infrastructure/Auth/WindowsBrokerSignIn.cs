using Azure.Identity;
using Azure.Identity.Broker;

namespace PurviewCopilot.Infrastructure.Auth;

/// <summary>
/// Builds the Windows Web Account Manager (WAM) broker options for interactive sign-in. WAM needs the
/// <c>Azure.Identity.Broker</c> package and a Windows host; anywhere else the caller keeps the browser
/// fallback with its loopback redirect.
/// </summary>
internal static class WindowsBrokerSignIn
{
    /// <summary>
    /// Returns broker options when the broker can be used on this host, otherwise null. It never
    /// throws: a host without the broker support simply falls back to the browser.
    /// </summary>
    internal static InteractiveBrowserCredentialOptions? TryCreateOptions(
        string tenantId, string clientId, Uri authority)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return new InteractiveBrowserCredentialBrokerOptions(IntPtr.Zero)
            {
                TenantId = tenantId,
                ClientId = clientId,
                AuthorityHost = authority,
                UseDefaultBrokerAccount = true
            };
        }
        catch (Exception)
        {
            // A Windows host without the broker (no WebView2, no interactive session) keeps the
            // browser fallback rather than failing the sign-in outright.
            return null;
        }
    }
}
