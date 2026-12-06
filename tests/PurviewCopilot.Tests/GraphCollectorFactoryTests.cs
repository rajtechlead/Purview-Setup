using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests;

[Collection(GraphCollectorFactoryTests.CollectionName)]
public class GraphCollectorFactoryTests
{
    public const string CollectionName = "Graph transport environment";

    [Fact]
    public void DefaultsToRestAndSelectsSdkFromTheEnvironment()
    {
        var previous = Environment.GetEnvironmentVariable(GraphCollectorFactory.TransportVariable);
        using var http = new HttpClient();
        var tokens = new StubTokenSource();

        try
        {
            Environment.SetEnvironmentVariable(GraphCollectorFactory.TransportVariable, null);
            Assert.IsType<GraphTenantCollector>(GraphCollectorFactory.Create(tokens, http));

            Environment.SetEnvironmentVariable(GraphCollectorFactory.TransportVariable, "sdk");
            Assert.IsType<GraphSdkTenantCollector>(GraphCollectorFactory.Create(tokens, http));
        }
        finally
        {
            Environment.SetEnvironmentVariable(GraphCollectorFactory.TransportVariable, previous);
        }
    }

    private sealed class StubTokenSource : IGraphTokenSource
    {
        public Task<string> GetGraphTokenAsync(
            AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            Task.FromResult("mock-graph-token");
    }
}

[CollectionDefinition(GraphCollectorFactoryTests.CollectionName, DisableParallelization = true)]
public sealed class GraphTransportEnvironmentCollection
{
}
