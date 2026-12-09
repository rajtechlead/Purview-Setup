using Azure.Core;
using Azure.Identity;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Infrastructure.Auth;

/// <summary>
/// Builds the least-privilege credential for the configured auth mode. Certificate auth is the
/// default; client secret is supported only for lab use and is labelled as such in the UI.
/// </summary>
public sealed class EntraTokenProvider : IGraphTokenSource
{
    public static readonly string[] GraphScopes = { "https://graph.microsoft.com/.default" };

    /// <summary>
    /// Interactive sign-in may start without a typed tenant: the administrator chooses the account
    /// and the broker or browser reports the tenant. "organizations" asks Entra to accept any work or
    /// school account; the real tenant is read from the token afterwards.
    /// </summary>
    public const string AnyTenant = "organizations";

    private readonly WindowsCertificateService _certificates;

    public EntraTokenProvider(WindowsCertificateService certificates) => _certificates = certificates;

    public TokenCredential CreateCredential(AuthConfiguration auth)
    {
        Validate(auth);
        var authority = CloudProfiles.For(auth.Cloud).AuthorityHost;

        return auth.Mode switch
        {
            AuthMode.Certificate => new ClientCertificateCredential(
                auth.TenantId,
                auth.ClientId,
                _certificates.LoadForAuthentication(auth.CertificateThumbprint!),
                new ClientCertificateCredentialOptions { AuthorityHost = authority }),

            AuthMode.ManagedIdentity => string.IsNullOrWhiteSpace(auth.ManagedIdentityClientId)
                ? new ManagedIdentityCredential()
                : new ManagedIdentityCredential(auth.ManagedIdentityClientId),

            AuthMode.Interactive => CreateInteractiveCredential(auth, authority),

            AuthMode.ClientSecret => new ClientSecretCredential(
                auth.TenantId, auth.ClientId, auth.ClientSecret,
                new ClientSecretCredentialOptions { AuthorityHost = authority }),

            _ => throw new NotSupportedException($"Auth mode {auth.Mode} is not supported.")
        };
    }

    /// <summary>
    /// WAM on Windows, browser elsewhere. The broker shows the Windows account picker with no hidden
    /// redirect; the fallback keeps the loopback redirect. Both are the same credential type, so the
    /// rest of the code does not change.
    /// </summary>
    private static InteractiveBrowserCredential CreateInteractiveCredential(AuthConfiguration auth, Uri authority)
    {
        var tenant = string.IsNullOrWhiteSpace(auth.TenantId) ? AnyTenant : auth.TenantId;
        var broker = WindowsBrokerSignIn.TryCreateOptions(tenant, auth.ClientId, authority);
        if (broker is not null)
        {
            return new InteractiveBrowserCredential(broker);
        }

        return new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
        {
            TenantId = tenant,
            ClientId = auth.ClientId,
            RedirectUri = new Uri("http://localhost"),
            AuthorityHost = authority
        });
    }

    public async Task<string> GetGraphTokenAsync(AuthConfiguration auth, CancellationToken cancellationToken = default)
    {
        var profile = CloudProfiles.For(auth.Cloud);

        // A public client gets nothing from .default except its pre-consented read scopes, so the
        // interactive bootstrap asks for the delegated permissions provisioning actually writes with.
        if (auth.Mode == AuthMode.Interactive)
        {
            var resourceRoot = InteractiveAdminScopes.ResourceRoot(profile.GraphScope);
            var cacheTenant = string.IsNullOrWhiteSpace(auth.TenantId) ? AnyTenant : auth.TenantId;
            if (InteractiveTokenCache.TryGet(cacheTenant, resourceRoot, DateTimeOffset.UtcNow, out var cached))
            {
                return cached;
            }

            var interactive = CreateCredential(auth);
            var granted = await interactive.GetTokenAsync(
                new TokenRequestContext(InteractiveAdminScopes.For(auth.Cloud).ToArray()), cancellationToken)
                .ConfigureAwait(false);

            InteractiveTokenCache.Store(cacheTenant, resourceRoot, granted.Token, granted.ExpiresOn);
            return granted.Token;
        }

        var credential = CreateCredential(auth);
        var token = await credential.GetTokenAsync(
            new TokenRequestContext(new[] { profile.GraphScope }), cancellationToken).ConfigureAwait(false);
        return token.Token;
    }

    public static void Validate(AuthConfiguration auth)
    {
        // The administrator sign-in may start with no tenant: the account picker reports it.
        if (auth.Mode != AuthMode.Interactive &&
            (string.IsNullOrWhiteSpace(auth.TenantId) || !Guid.TryParse(auth.TenantId, out _)))
            throw new InvalidOperationException("A valid tenant ID (GUID) is required.");

        if (string.IsNullOrWhiteSpace(auth.ClientId) || !Guid.TryParse(auth.ClientId, out _))
            throw new InvalidOperationException("A valid application (client) ID is required.");

        switch (auth.Mode)
        {
            case AuthMode.Certificate when string.IsNullOrWhiteSpace(auth.CertificateThumbprint):
                throw new InvalidOperationException("Certificate authentication requires a certificate thumbprint.");
            case AuthMode.ClientSecret when string.IsNullOrWhiteSpace(auth.ClientSecret):
                throw new InvalidOperationException("Client secret authentication requires a secret value.");
        }
    }
}
