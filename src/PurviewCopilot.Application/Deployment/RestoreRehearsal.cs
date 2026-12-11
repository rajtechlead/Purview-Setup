using System.Text.Json;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Deployment;

public enum ManagedObjectType
{
    SensitivityLabel,
    DlpPolicy,
    RetentionObject,
    AuditObject,
    InsiderRiskObject,
    CommunicationObject,
    EDIscoveryObject,
    ComplianceObject,
    DspmObject,
    AiGovernanceObject,
    CopilotGovernanceObject,
    Unsupported
}

public sealed record RestoreRehearsalResult(
    bool Rehearsed,
    string Summary,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> Errors,
    IReadOnlyDictionary<string, string> FinalState);

/// <summary>
/// A reversal handler for one managed object type. Handlers never call a tenant: apply and revert
/// operate on an in-memory state so the inverse can be proved against a captured export.
/// </summary>
public interface IObjectReversalHandler
{
    ManagedObjectType Type { get; }
    bool CanHandle(ChangeOperation operation);
    string Apply(ChangeOperation operation, string? current);
    string? Revert(ChangeOperation operation, string? current, JsonElement? exported);
}

/// <summary>Shared JSON-object reversal: create, update and delete with explicit before/after state.</summary>
public abstract class JsonObjectReversalHandler : IObjectReversalHandler
{
    public abstract ManagedObjectType Type { get; }

    protected virtual bool Accepts(ChangeOperation operation) => true;

    public bool CanHandle(ChangeOperation operation) =>
        operation.Action == OperationAction.NoOp ||
        operation.Action == OperationAction.Validate ||
        Accepts(operation);

    public string Apply(ChangeOperation operation, string? current) => operation.Action switch
    {
        OperationAction.NoOp or OperationAction.Validate => current ?? "{}",
        OperationAction.Create or OperationAction.Update => Read(operation.PayloadJson, "after",
            $"{Type} {operation.Id} has no 'after' state to apply."),
        OperationAction.Delete => throw new InvalidOperationException(
            $"Delete {operation.Id} is applied by removing the object."),
        _ => throw new InvalidOperationException($"Unsupported action {operation.Action}.")
    };

    public string? Revert(ChangeOperation operation, string? current, JsonElement? exported) => operation.Action switch
    {
        OperationAction.NoOp or OperationAction.Validate => current,
        OperationAction.Create => null,
        OperationAction.Update => Read(operation.PayloadJson, "before",
            $"{Type} {operation.Id} has no 'before' state; the update cannot be reversed."),
        OperationAction.Delete when exported is not null => exported.Value.GetRawText(),
        OperationAction.Delete => throw new InvalidOperationException(
            $"{Type} {operation.Id} was deleted and the backup has no exported object."),
        _ => throw new InvalidOperationException($"Unsupported action {operation.Action}.")
    };

    protected static string Read(string payloadJson, string property, string error)
    {
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty(property, out var value))
            {
                return value.GetRawText();
            }
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(error);
        }

        throw new InvalidOperationException(error);
    }
}

public sealed class SensitivityLabelReversal : JsonObjectReversalHandler
{
    public override ManagedObjectType Type => ManagedObjectType.SensitivityLabel;
}

public sealed class DlpPolicyReversal : JsonObjectReversalHandler
{
    public override ManagedObjectType Type => ManagedObjectType.DlpPolicy;
}

public sealed class RetentionReversal : JsonObjectReversalHandler
{
    public override ManagedObjectType Type => ManagedObjectType.RetentionObject;
}

public sealed class AuditReversal : JsonObjectReversalHandler
{
    public override ManagedObjectType Type => ManagedObjectType.AuditObject;
}

/// <summary>Every other built-in module is a JSON configuration object with the same contract.</summary>
public sealed class GenericConfigurationReversal : JsonObjectReversalHandler
{
    private readonly ManagedObjectType _type;
    private readonly Func<ModuleKey, bool> _accepts;

    public GenericConfigurationReversal(ManagedObjectType type, Func<ModuleKey, bool> accepts)
    {
        _type = type;
        _accepts = accepts;
    }

    public override ManagedObjectType Type => _type;
    protected override bool Accepts(ChangeOperation operation) => _accepts(operation.Module);
}

/// <summary>
/// Rehearses a rollback entirely in memory: validate the stored backup, apply the plan's changes,
/// reverse them with the handler for each object type, then compare the result with the original
/// state. Nothing is executed against a tenant, and an unprovable inverse is reported as failure.
/// </summary>
public static class RestoreRehearsal
{
    public static IReadOnlyList<IObjectReversalHandler> DefaultHandlers { get; } = new IObjectReversalHandler[]
    {
        new SensitivityLabelReversal(),
        new DlpPolicyReversal(),
        new RetentionReversal(),
        new AuditReversal(),
        new GenericConfigurationReversal(ManagedObjectType.InsiderRiskObject,
            m => m == ModuleKey.InsiderRisk),
        new GenericConfigurationReversal(ManagedObjectType.CommunicationObject,
            m => m == ModuleKey.CommunicationCompliance),
        new GenericConfigurationReversal(ManagedObjectType.EDIscoveryObject,
            m => m == ModuleKey.EDIscovery),
        new GenericConfigurationReversal(ManagedObjectType.ComplianceObject,
            m => m == ModuleKey.ComplianceManager),
        new GenericConfigurationReversal(ManagedObjectType.DspmObject,
            m => m == ModuleKey.Dspm),
        new GenericConfigurationReversal(ManagedObjectType.AiGovernanceObject,
            m => m is ModuleKey.AiGovernance or ModuleKey.CopilotGovernance)
    };

    public static ManagedObjectType ObjectType(ChangeOperation operation) => operation.Module switch
    {
        ModuleKey.InformationProtection or ModuleKey.SensitivityLabels or ModuleKey.AutoLabeling
            or ModuleKey.DataClassification => ManagedObjectType.SensitivityLabel,
        ModuleKey.DataLossPrevention or ModuleKey.EndpointDlp => ManagedObjectType.DlpPolicy,
        ModuleKey.RecordsManagement or ModuleKey.DataLifecycle => ManagedObjectType.RetentionObject,
        ModuleKey.Audit => ManagedObjectType.AuditObject,
        ModuleKey.InsiderRisk => ManagedObjectType.InsiderRiskObject,
        ModuleKey.CommunicationCompliance => ManagedObjectType.CommunicationObject,
        ModuleKey.EDIscovery => ManagedObjectType.EDIscoveryObject,
        ModuleKey.ComplianceManager => ManagedObjectType.ComplianceObject,
        ModuleKey.Dspm => ManagedObjectType.DspmObject,
        ModuleKey.AiGovernance or ModuleKey.CopilotGovernance => ManagedObjectType.AiGovernanceObject,
        _ => ManagedObjectType.Unsupported
    };

    /// <summary>
    /// Reconstructs the pre-change state from the backup itself: update operations carry their
    /// before value, deletes carry the exported object, creates had no object. This is what makes
    /// the rehearsal usable from a real backup rather than a hand-written test fixture.
    /// </summary>
    public static IReadOnlyDictionary<string, string> InitialStateFromBackup(
        ConfigurationBackup backup, ChangePlan plan)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(plan);

        var state = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        var exported = ReadExportedObjects(backup, errors);

        try
        {
            using var document = JsonDocument.Parse(backup.PayloadJson);
            var operations = ReadOperations(document.RootElement);

            foreach (var operation in operations)
            {
                switch (operation.Action)
                {
                    case OperationAction.Update:
                        using (var payload = JsonDocument.Parse(operation.PayloadJson))
                        {
                            if (payload.RootElement.TryGetProperty("before", out var before))
                                state[operation.Target] = before.GetRawText();
                        }
                        break;
                    case OperationAction.Delete when FindExport(exported, operation) is { } item:
                        state[operation.Target] = item.GetRawText();
                        break;
                }
            }
        }
        catch (JsonException)
        {
            // The readiness plan reports malformed payloads; an empty state fails closed.
        }

        return state;
    }

    private static List<ChangeOperation> ReadOperations(JsonElement root)
    {
        if (!root.TryGetProperty("operations", out var operations) || operations.ValueKind != JsonValueKind.Array)
            return new List<ChangeOperation>();

        try
        {
            return operations.Deserialize<List<ChangeOperation>>() ?? new List<ChangeOperation>();
        }
        catch (JsonException)
        {
            return new List<ChangeOperation>();
        }
    }

    public static RestoreRehearsalResult Rehearse(
        ConfigurationBackup backup,
        ChangePlan plan,
        IReadOnlyDictionary<string, string> initialState,
        IReadOnlyList<IObjectReversalHandler>? handlers = null)
    {
        ArgumentNullException.ThrowIfNull(backup);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(initialState);

        var steps = new List<string>();
        var errors = new List<string>();
        var state = initialState.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        var before = initialState.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);

        var planCheck = RollbackPlanner.Build(backup, plan);
        if (!planCheck.Ready)
        {
            return Failed(planCheck.Summary, errors.Concat(
                planCheck.Checks.Where(c => !c.Passed).Select(c => $"{c.Name}: {c.Detail}")));
        }

        var exported = ReadExportedObjects(backup, errors);
        var available = handlers ?? DefaultHandlers;
        var ordered = plan.Operations.Where(o => o.Action != OperationAction.Validate).ToArray();

        ApplyForward(ordered, available, state, steps, errors);
        if (errors.Count > 0)
        {
            return Failed("The rollback could not be rehearsed.", errors);
        }

        RevertBack(ordered, available, exported, state, steps, errors);
        if (errors.Count > 0)
        {
            return Failed("The rollback could not be rehearsed.", errors);
        }

        return CompareWithOriginal(before, state, steps, errors, ordered.Length);
    }

    /// <summary>Applies each operation with its handler, and records a step or an error.</summary>
    private static void ApplyForward(
        IReadOnlyList<ChangeOperation> ordered,
        IReadOnlyList<IObjectReversalHandler> available,
        Dictionary<string, string> state,
        List<string> steps,
        List<string> errors)
    {
        foreach (var operation in ordered)
        {
            if (operation.Reversibility == Reversibility.Irreversible)
            {
                errors.Add($"{operation.Id} is irreversible and cannot be rehearsed.");
                continue;
            }

            var handler = available.FirstOrDefault(h =>
                h.Type == ObjectType(operation) && h.CanHandle(operation));
            if (handler is null || ObjectType(operation) == ManagedObjectType.Unsupported)
            {
                errors.Add($"{operation.Id} has no reversal handler for {ObjectType(operation)}.");
                continue;
            }

            state.TryGetValue(operation.Target, out var current);
            try
            {
                if (operation.Action == OperationAction.Delete)
                {
                    state.Remove(operation.Target);
                    steps.Add($"{handler.Type}: applied delete {operation.Target}.");
                }
                else
                {
                    state[operation.Target] = handler.Apply(operation, current);
                    steps.Add($"{handler.Type}: applied {operation.Action} {operation.Target}.");
                }
            }
            catch (InvalidOperationException ex)
            {
                errors.Add(ex.Message);
            }
        }
    }

    /// <summary>Reverses the operations in reverse order, back to the captured state.</summary>
    private static void RevertBack(
        IReadOnlyList<ChangeOperation> ordered,
        IReadOnlyList<IObjectReversalHandler> available,
        IReadOnlyDictionary<string, JsonElement> exported,
        Dictionary<string, string> state,
        List<string> steps,
        List<string> errors)
    {
        foreach (var operation in ordered.Reverse())
        {
            var handler = available.First(h =>
                h.Type == ObjectType(operation) && h.CanHandle(operation));
            state.TryGetValue(operation.Target, out var current);
            try
            {
                var restored = handler.Revert(operation, current, FindExport(exported, operation));
                if (restored is null)
                {
                    state.Remove(operation.Target);
                }
                else
                {
                    state[operation.Target] = restored;
                }

                steps.Add($"{handler.Type}: reverted {operation.Action} {operation.Target}.");
            }
            catch (InvalidOperationException ex)
            {
                errors.Add(ex.Message);
            }
        }
    }

    /// <summary>The result, or a failure that names every target the rehearsal left changed.</summary>
    private static RestoreRehearsalResult CompareWithOriginal(
        IReadOnlyDictionary<string, string> before,
        IReadOnlyDictionary<string, string> state,
        IReadOnlyList<string> steps,
        List<string> errors,
        int operationCount)
    {
        var mismatched = before.Keys.Concat(state.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(key => !JsonEquals(before.GetValueOrDefault(key), state.GetValueOrDefault(key)))
            .ToArray();
        if (mismatched.Length > 0)
        {
            errors.Add($"Rollback did not restore: {string.Join(", ", mismatched)}.");
            return Failed("The rollback left the state different from the original.", errors);
        }

        return new RestoreRehearsalResult(true,
            $"Rollback rehearsed in memory across {operationCount} operation(s); all state restored.",
            steps, errors, state);
    }

    private static RestoreRehearsalResult Failed(string summary, IEnumerable<string> errors)
    {
        var list = errors.Distinct(StringComparer.Ordinal).ToArray();
        return new RestoreRehearsalResult(false, summary, Array.Empty<string>(), list,
            new Dictionary<string, string>());
    }

    private static Dictionary<string, JsonElement> ReadExportedObjects(
        ConfigurationBackup backup, List<string> errors)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var document = JsonDocument.Parse(backup.PayloadJson);
            if (!document.RootElement.TryGetProperty("objects", out var objects)) return result;

            if (objects.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in objects.EnumerateObject())
                {
                    result[property.Name] = property.Value.Clone();
                }
            }
            else if (objects.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in objects.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object &&
                        item.TryGetProperty("target", out var target) &&
                        target.ValueKind == JsonValueKind.String)
                    {
                        result[target.GetString()!] = item.Clone();
                    }
                }
            }
        }
        catch (JsonException ex)
        {
            errors.Add($"Backup payload is not valid JSON: {ex.Message}");
        }

        return result;
    }

    private static JsonElement? FindExport(
        IReadOnlyDictionary<string, JsonElement> exported, ChangeOperation operation)
    {
        if (exported.TryGetValue(operation.Target, out var byTarget)) return byTarget;
        if (exported.TryGetValue(operation.Id, out var byId)) return byId;
        return null;
    }

    private static bool JsonEquals(string? left, string? right)
    {
        if (left is null || right is null) return left is null && right is null;
        try
        {
            using var l = JsonDocument.Parse(left);
            using var r = JsonDocument.Parse(right);
            return JsonElement.DeepEquals(l.RootElement, r.RootElement);
        }
        catch (JsonException)
        {
            return string.Equals(left, right, StringComparison.Ordinal);
        }
    }
}
