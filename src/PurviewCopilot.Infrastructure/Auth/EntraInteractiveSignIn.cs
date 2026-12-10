using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Infrastructure.Auth;

/// <summary>
/// Prompts a tenant administrator to sign in through the shared interactive credential (the Windows
/// Web Account Manager broker on Windows, the browser elsewhere), then proves the session can read
/// the tenant.
/// A build without an interactive desktop session fails with a clear message instead of pretending
/// the saved bootstrap connection is an administrator sign-in.
/// </summary>
public sealed class EntraInteractiveSignIn : IAdministratorSignIn
{
    // First-party public client used by the Microsoft Graph PowerShell module. It is a public
    // client (no secret) and supports the interactive browser flow against any tenant.
    public const string PublicClientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";

    // Sign-in asks for the whole provisioning set, so the consent prompt happens once, up front,
    // instead of failing later inside the provisioning call. The cloud is commercial here because
    // sign-in runs before the tenant's cloud is known; a sovereign run asks again on its own host.
    private static readonly string[] Scopes = InteractiveAdminScopes.For(CloudEnvironment.Commercial).ToArray();

    private readonly HttpClient _http;

    public EntraInteractiveSignIn(HttpClient http) => _http = http;

    public async Task<AdministratorSignInResult> SignInAsync(
        string tenantId,
        CancellationToken cancellationToken = default)
    {
        var requested = tenantId?.Trim() ?? string.Empty;

        if (requested.Length > 0 && !Guid.TryParse(requested, out _))
        {
            return AdministratorSignInResult.Failed(
                "The tenant id, if entered, must be a GUID. Leave it empty to sign in and detect the tenant.");
        }

        if (!OperatingSystem.IsWindows())
        {
            return AdministratorSignInResult.Failed(
                "Interactive administrator sign-in needs a Windows desktop session; this build cannot open the Entra browser prompt.");
        }

        // "organizations" lets the prompt choose any work or school account, which is how the wizard
        // discovers the tenant instead of asking the operator to type its id first.
        var authority = requested.Length == 0 ? EntraTokenProvider.AnyTenant : requested;

        try
        {
            var profile = CloudProfiles.For(CloudEnvironment.Commercial);
            var credential = WindowsBrokerSignIn.Create(
                authority, PublicClientId, profile.AuthorityHost);

            var record = await credential.AuthenticateAsync(
                new TokenRequestContext(Scopes), cancellationToken).ConfigureAwait(false);

            var granted = await credential.GetTokenAsync(
                new TokenRequestContext(Scopes), cancellationToken).ConfigureAwait(false);

            var tenant = string.IsNullOrWhiteSpace(record.TenantId) ? requested : record.TenantId.Trim();
            if (tenant.Length == 0)
            {
                // Provisioning needs a tenant id, so a silent success with none must not unlock it.
                return AdministratorSignInResult.Failed(
                    "Sign-in completed, but Entra reported no tenant id. Enter the tenant id and sign in again.");
            }

            // Provisioning reuses this token, so the operator is not asked to sign in a second time.
            InteractiveTokenCache.Store(
                tenant, InteractiveAdminScopes.ResourceRoot(profile.GraphScope),
                granted.Token, granted.ExpiresOn);

            var name = await ReadOrganizationAsync(granted.Token, profile.GraphBaseUrl, cancellationToken).ConfigureAwait(false);
            return new AdministratorSignInResult(
                true,
                $"Signed in as {record.Username} with read access to {name ?? "the tenant"}; detected tenant {tenant}.",
                record.Username,
                tenant);
        }
        catch (AuthenticationFailedException ex) when (ProvisioningConsent.LooksLikeConsentFailure(ex.Message))
        {
            return AdministratorSignInResult.Failed($"Interactive sign-in did not complete. {ProvisioningConsent.Guidance}");
        }
        catch (AuthenticationFailedException ex)
        {
            return AdministratorSignInResult.Failed($"Interactive sign-in was refused: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return AdministratorSignInResult.Failed(
                $"Interactive administrator sign-in is unavailable in this build: {ex.Message}");
        }
    }

    private async Task<string?> ReadOrganizationAsync(
        string token,
        string graphBaseUrl,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{graphBaseUrl}/organization?$select=displayName");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return null;

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return document.RootElement.TryGetProperty("value", out var value) &&
               value.ValueKind == JsonValueKind.Array &&
               value.GetArrayLength() > 0 &&
               value[0].TryGetProperty("displayName", out var displayName)
            ? displayName.GetString()
            : null;
    }
}
