using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Auth;

/// <summary>
/// Supplies a Microsoft Graph access token. Production uses <c>EntraTokenProvider</c>; the local
/// mock Graph transport substitutes a fixed token so provisioning and discovery can run offline.
/// </summary>
public interface IGraphTokenSource
{
    Task<string> GetGraphTokenAsync(AuthConfiguration auth, CancellationToken cancellationToken = default);
}
