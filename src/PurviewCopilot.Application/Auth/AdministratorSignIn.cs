namespace PurviewCopilot.Application.Auth;

/// <summary>Outcome of an interactive administrator sign-in attempt.</summary>
public sealed record AdministratorSignInResult(bool Succeeded, string Message, string? Account = null)
{
    public static AdministratorSignInResult Failed(string message) => new(false, message);
}

/// <summary>
/// Signs a tenant administrator in interactively (browser or device code) and proves the session can
/// read the tenant. Kept as a port so tests can drive the wizard gate without a browser.
/// </summary>
public interface IAdministratorSignIn
{
    Task<AdministratorSignInResult> SignInAsync(string tenantId, CancellationToken cancellationToken = default);
}
