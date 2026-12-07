using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Ai;

/// <summary>
/// Validates one provider through the same factory the failover orchestrator uses, so a
/// successful "Connect" means the descriptor, endpoint, local reachability and key reference are
/// all usable. It never sends a completion request and never persists anything.
/// </summary>
public sealed class AiProviderConnectionTester
{
    private readonly IAiProviderFactory _factory;

    public AiProviderConnectionTester(IAiProviderFactory factory)
    {
        _factory = factory;
    }

    public async Task<(bool Ok, string Message)> TestAsync(
        AiProviderDescriptor descriptor,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var provider = _factory.Create(descriptor);
            var healthy = await provider.IsHealthyAsync(cancellationToken).ConfigureAwait(false);

            if (!healthy)
            {
                return (false, descriptor.IsLocal
                    ? $"Not reachable at {descriptor.Endpoint}. Start the local service, then connect again."
                    : $"No credential found in '{descriptor.ApiKeyRef}'. Set the environment variable, restart, then connect again.");
            }

            return (true, descriptor.IsLocal
                ? $"Reachable at {descriptor.Endpoint}. The provider is ready for auto-switch."
                : $"Credential '{descriptor.ApiKeyRef}' is configured. The provider is ready for auto-switch.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
