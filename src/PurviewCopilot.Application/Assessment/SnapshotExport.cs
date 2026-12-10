using System.Text.Json;
using System.Text.Json.Nodes;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Assessment;

/// <summary>
/// Read-only export of a collected <see cref="TenantSnapshot"/> and its discovery warnings.
/// REST stays the default Graph transport (D-11), so verifying the SDK path live means comparing the
/// raw facts of two runs. Assessment scores, findings and the collected timestamp would differ
/// between them for reasons unrelated to discovery, so the timestamp stays in the envelope and the
/// facts stay exactly what the collector read. Warnings live in the envelope only, with their count,
/// so the runbook's fact matrix is compared once and cannot disagree with itself. This writes no
/// tenant change and saves no assessment.
/// </summary>
public static class SnapshotExport
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string ToJson(TenantSnapshot snapshot, string transport)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var facts = JsonSerializer.SerializeToNode(snapshot, Options)?.AsObject() ?? new JsonObject();
        var namingPolicy = Options.PropertyNamingPolicy ?? JsonNamingPolicy.CamelCase;
        facts.Remove(namingPolicy.ConvertName(nameof(TenantSnapshot.CollectedUtc)));
        // The envelope carries warnings and their count; a second copy inside the facts made the
        // documented fact matrix and every SDK-versus-REST diff ambiguous.
        facts.Remove(namingPolicy.ConvertName(nameof(TenantSnapshot.Warnings)));

        var document = new JsonObject
        {
            ["transport"] = transport,
            ["collectedUtc"] = snapshot.CollectedUtc,
            ["warningCount"] = snapshot.Warnings.Count,
            ["warnings"] = new JsonArray(snapshot.Warnings
                .Select(warning => (JsonNode?)JsonValue.Create(warning))
                .ToArray()),
            ["facts"] = facts
        };

        return document.ToJsonString(Options);
    }
}
