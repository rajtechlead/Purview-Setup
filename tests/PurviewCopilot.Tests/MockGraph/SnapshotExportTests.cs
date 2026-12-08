using System.Text.Json.Nodes;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Auth;
using PurviewCopilot.Domain;
using PurviewCopilot.Infrastructure.Discovery;
using Xunit;

namespace PurviewCopilot.Tests.MockGraph;

/// <summary>
/// ARC-05 verification compares the SDK and REST discovery facts on a live tenant. The export must
/// carry every fact and every warning exactly once, and must not bury those facts under a timestamp
/// that always differs, or the comparison would report noise instead of discovery differences.
/// Warnings belong to the envelope alone: a copy inside the facts contradicted the runbook's fact
/// matrix and made every diff ambiguous.
/// </summary>
public class SnapshotExportTests
{
    [Fact]
    public async Task ExportCarriesEveryFactAndTheDiscoveryWarnings()
    {
        using var graph = new MockGraph();
        using var http = new HttpClient(graph, disposeHandler: false);
        var snapshot = await new GraphTenantCollector(new StubTokenSource(), http).CollectAsync(Auth());
        snapshot.Warnings = new[] { "Defender XDR incidents were not read." };

        var document = JsonNode.Parse(SnapshotExport.ToJson(snapshot, "rest"))!;

        Assert.Equal("rest", document["transport"]!.GetValue<string>());
        Assert.Equal(1, document["warningCount"]!.GetValue<int>());
        Assert.Equal("Defender XDR incidents were not read.", document["warnings"]![0]!.GetValue<string>());

        var facts = document["facts"]!;
        Assert.Null(facts["collectedUtc"]);
        Assert.Null(facts["warnings"]);
        Assert.DoesNotContain("warnings", facts.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("tenant-0001", facts["tenantId"]!.GetValue<string>());
        Assert.Equal("Contoso Ltd", facts["tenantName"]!.GetValue<string>());
        Assert.Equal(3, facts["defenderActiveIncidents"]!.GetValue<int>());
        Assert.True(facts["defenderSignalsCollected"]!.GetValue<bool>());
        Assert.Equal(2, facts["licenses"]!.AsArray().Count);
        Assert.Equal(8, facts["sharePointSites"]!.GetValue<int>());
    }

    [Fact]
    public async Task SdkAndRestExportsHaveIdenticalFacts()
    {
        using var restGraph = new MockGraph();
        using var restHttp = new HttpClient(restGraph, disposeHandler: false);
        var rest = await new GraphTenantCollector(new StubTokenSource(), restHttp).CollectAsync(Auth());

        using var sdkGraph = new MockGraph();
        using var sdkHttp = new HttpClient(sdkGraph, disposeHandler: false);
        var sdk = await new GraphSdkTenantCollector(new StubTokenSource(), sdkHttp).CollectAsync(Auth());

        var restFacts = JsonNode.Parse(SnapshotExport.ToJson(rest, "rest"))!["facts"]!;
        var sdkFacts = JsonNode.Parse(SnapshotExport.ToJson(sdk, "sdk"))!["facts"]!;

        Assert.True(JsonNode.DeepEquals(restFacts, sdkFacts),
            $"REST: {restFacts.ToJsonString()}{Environment.NewLine}SDK: {sdkFacts.ToJsonString()}");
    }

    private static AuthConfiguration Auth() => new(
        AuthMode.Certificate,
        "11111111-1111-1111-1111-111111111111",
        "22222222-2222-2222-2222-222222222222",
        "mock-thumbprint",
        null,
        null);

    private sealed class StubTokenSource : IGraphTokenSource
    {
        public Task<string> GetGraphTokenAsync(AuthConfiguration auth, CancellationToken cancellationToken = default) =>
            Task.FromResult("mock-graph-token");
    }
}
