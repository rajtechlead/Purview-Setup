using System.Runtime.InteropServices;
using Azure.Identity;
using Azure.Identity.Broker;

namespace PurviewCopilot.Infrastructure.Auth;

/// <summary>
/// Builds the Windows Web Account Manager (WAM) broker options for interactive sign-in. WAM needs the
/// <c>Azure.Identity.Broker</c> package, a Windows host and a parent window handle; anywhere else the
/// caller keeps the browser fallback with its loopback redirect.
/// </summary>
internal static class WindowsBrokerSignIn
{
    // MSAL requires a loopback redirect for a public client; the broker uses its own window.
    private static readonly Uri LoopbackRedirect =
        new UriBuilder(Uri.UriSchemeHttp, "localhost").Uri;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    /// <summary>
    /// The one place that builds an interactive credential: WAM on Windows, browser elsewhere. Both
    /// the settings sign-in and the provisioning bootstrap call this, so neither can drift back to a
    /// browser-only credential.
    /// </summary>
    internal static InteractiveBrowserCredential Create(string tenantId, string clientId, Uri authorityHost)
    {
        var broker = TryCreateOptions(tenantId, clientId, authorityHost);
        if (broker is not null)
        {
            return new InteractiveBrowserCredential(broker);
        }

        return new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
        {
            TenantId = tenantId,
            ClientId = clientId,
            RedirectUri = LoopbackRedirect,
            AuthorityHost = authorityHost
        });
    }

    /// <summary>Broker options for the window in front of the operator, or null for the browser path.</summary>
    internal static InteractiveBrowserCredentialOptions? TryCreateOptions(
        string tenantId, string clientId, Uri authority) =>
        OperatingSystem.IsWindows()
            ? TryCreateOptions(tenantId, clientId, authority, GetForegroundWindow())
            : null;

    /// <summary>
    /// Returns broker options when the broker can be used on this host, otherwise null. WAM refuses to
    /// start without a parent window handle, so a zero handle takes the browser fallback instead of
    /// failing the sign-in with "A window handle must be configured".
    /// </summary>
    internal static InteractiveBrowserCredentialOptions? TryCreateOptions(
        string tenantId, string clientId, Uri authority, IntPtr parentWindow)
    {
        if (!OperatingSystem.IsWindows() || parentWindow == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return new InteractiveBrowserCredentialBrokerOptions(parentWindow)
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
