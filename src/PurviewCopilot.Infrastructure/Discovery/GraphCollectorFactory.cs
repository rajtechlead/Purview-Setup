using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;

namespace PurviewCopilot.Infrastructure.Discovery;

/// <summary>
/// Chooses the Graph discovery transport. REST stays the default until the SDK path is verified
/// against a live tenant (D-11); setting <see cref="TransportVariable"/> to <c>sdk</c> opts a run
/// into the SDK collector for comparison.
/// </summary>
public static class GraphCollectorFactory
{
    public const string TransportVariable = "PURVIEW_GRAPH_TRANSPORT";

    public static ITenantCollector Create(IGraphTokenSource tokens, HttpClient http) =>
        Create(tokens, http, Environment.GetEnvironmentVariable(TransportVariable));

    internal static ITenantCollector Create(IGraphTokenSource tokens, HttpClient http, string? transport) =>
        string.Equals(transport?.Trim(), "sdk", StringComparison.OrdinalIgnoreCase)
            ? new GraphSdkTenantCollector(tokens, http)
            : new GraphTenantCollector(tokens, http);
}
