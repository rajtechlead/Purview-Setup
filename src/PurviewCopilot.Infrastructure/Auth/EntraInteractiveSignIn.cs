using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Core;
using Azure.Identity;
using PurviewCopilot.Application.Auth;

namespace PurviewCopilot.Infrastructure.Auth;

/// <summary>
/// Prompts a tenant administrator to sign in through the supported Entra browser flow
/// (<see cref="InteractiveBrowserCredential"/>), then proves the session can read the tenant.
/// A build without an interactive desktop session fails with a clear message instead of pretending
/// the saved bootstrap connection is an administrator sign-in.
/// </summary>
public sealed class EntraInteractiveSignIn : IAdministratorSignIn
{
    // First-party public client used by the Microsoft Graph PowerShell module. It is a public
    // client (no secret) and supports the interactive browser flow against any tenant.
    private const string PublicClientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";
    private static readonly string[] Scopes = ["https://graph.microsoft.com/Organization.Read.All"];

    private readonly HttpClient _http;

    public EntraInteractiveSignIn(HttpClient http) => _http = http;

    public async Task<AdministratorSignInResult> SignInAsync(
        string tenantId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(tenantId) || !Guid.TryParse(tenantId, out _))
        {
            return AdministratorSignInResult.Failed(
                "Enter the tenant id of the administrator connection above before signing in.");
        }

        if (!OperatingSystem.IsWindows())
        {
            return AdministratorSignInResult.Failed(
                "Interactive administrator sign-in needs a Windows desktop session; this build cannot open the Entra browser prompt.");
        }

        try
        {
            var credential = new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
            {
                TenantId = tenantId,
                ClientId = PublicClientId
            });

            var record = await credential.AuthenticateAsync(
                new TokenRequestContext(Scopes), cancellationToken).ConfigureAwait(false);

            var token = await credential.GetTokenAsync(
                new TokenRequestContext(Scopes), cancellationToken).ConfigureAwait(false);

            var name = await ReadOrganizationAsync(tenantId, token.Token, cancellationToken).ConfigureAwait(false);
            return new AdministratorSignInResult(
                true,
                $"Signed in as {record.Username} with read access to {name ?? "the tenant"}.");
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

    private async Task<string?> ReadOrganizationAsync(string tenantId, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"https://graph.microsoft.com/v1.0/organization?$select=displayName");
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
