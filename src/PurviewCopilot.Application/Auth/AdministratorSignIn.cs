namespace PurviewCopilot.Application.Auth;

/// <summary>
/// Outcome of an interactive administrator sign-in attempt. <see cref="TenantId"/> is the tenant the
/// signed-in account belongs to, detected from the sign-in itself, so the operator never has to type
/// it before the wizard can create the application.
/// </summary>
public sealed record AdministratorSignInResult(
    bool Succeeded,
    string Message,
    string? Account = null,
    string? TenantId = null)
{
    public static AdministratorSignInResult Failed(string message) => new(false, message);
}

/// <summary>
/// Signs a tenant administrator in interactively (browser or device code) and proves the session can
/// read the tenant. Kept as a port so tests can drive the wizard gate without a browser.
/// An empty <paramref name="tenantId"/> means "any tenant": the account chosen in the browser
/// decides which tenant is read.
/// </summary>
public interface IAdministratorSignIn
{
    Task<AdministratorSignInResult> SignInAsync(string tenantId, CancellationToken cancellationToken = default);
}
