using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests;

public class GraphCollectorFactoryTests
{
    [Fact]
    public void SelectsSdkOnlyForTheSdkValue()
    {
        using var http = new HttpClient();
        var tokens = new StubTokenSource();

        Assert.IsType<GraphTenantCollector>(GraphCollectorFactory.Create(tokens, http, null));
        Assert.IsType<GraphTenantCollector>(GraphCollectorFactory.Create(tokens, http, "rest"));
        Assert.IsType<GraphTenantCollector>(GraphCollectorFactory.Create(tokens, http, "unknown"));
        Assert.IsType<GraphSdkTenantCollector>(GraphCollectorFactory.Create(tokens, http, "sdk"));
        Assert.IsType<GraphSdkTenantCollector>(GraphCollectorFactory.Create(tokens, http, " SDK "));

        var previous = Environment.GetEnvironmentVariable(GraphCollectorFactory.TransportVariable);
        try
        {
            Environment.SetEnvironmentVariable(GraphCollectorFactory.TransportVariable, " SDK ");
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
