using PurviewCopilot.Application.Abstractions;
using PurviewCopilot.Application.Assessment;
using PurviewCopilot.Application.Deployment;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Offline;

/// <summary>One ordered step in the generated setup checklist.</summary>
public sealed record OfflineChecklistItem(
    int Order,
    string Phase,
    string Title,
    string How,
    string Evidence,
    bool ManualOnly);

/// <summary>Everything an offline-first setup run produces, with no tenant or network involved.</summary>
public sealed record OfflineSetupResult(
    OfflineScenario Scenario,
    AssessmentResult Assessment,
    ChangePlan? Plan,
    IReadOnlyList<OfflineChecklistItem> Checklist,
    BrownfieldAssessment Brownfield);

/// <summary>
/// Runs a synthetic scenario end to end locally: deterministic assessment, a reviewed change plan
/// from the recommendations, a brownfield readiness view and an ordered checklist. Nothing here
/// contacts a tenant or executes a change; the plan and checklist are for review and export.
/// </summary>
public sealed class OfflineSetupService
{
    /// <summary>Recommendations above this count are left for a later wave.</summary>
    public const int MaxRecommendationsPerPlan = 12;

    private readonly AssessmentService _assessment;
    private readonly ChangePlanBuilder _plans;
    private readonly IClock _clock;

    public OfflineSetupService(AssessmentService assessment, ChangePlanBuilder plans, IClock clock)
    {
        _assessment = assessment;
        _plans = plans;
        _clock = clock;
    }

    public Task<OfflineSetupResult> RunAsync(
        OfflineScenario scenario,
        string actor = "offline-operator",
        CancellationToken cancellationToken = default) =>
        RunAsync(scenario, actor, persistAssessment: true, cancellationToken);

    public async Task<OfflineSetupResult> RunAsync(
        OfflineScenario scenario,
        string actor,
        bool persistAssessment,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        if (!scenario.IsSynthetic)
        {
            throw new InvalidOperationException("Offline setup only accepts synthetic scenarios.");
        }

        var assessment = persistAssessment
            ? await _assessment.RunAsync(scenario.Snapshot, DeploymentMode.AssessmentOnly, cancellationToken)
                .ConfigureAwait(false)
            : await _assessment.EvaluateAsync(scenario.Snapshot, DeploymentMode.AssessmentOnly, cancellationToken)
                .ConfigureAwait(false);

        var selected = SelectRecommendations(scenario, assessment.Recommendations);
        var plan = selected.Count == 0
            ? null
            : _plans.Build(scenario.Snapshot, DeploymentMode.AssessmentOnly, selected, actor);

        var checklist = BuildChecklist(scenario, plan);
        var brownfield = BrownfieldAssessmentBuilder.Build(scenario.Snapshot);

        return new OfflineSetupResult(scenario, assessment, plan, checklist, brownfield);
    }

    /// <summary>Recommendations for the scenario's modules, highest priority first, capped per run.</summary>
    public static IReadOnlyList<Recommendation> SelectRecommendations(
        OfflineScenario scenario,
        IReadOnlyList<Recommendation> recommendations)
    {
        var focused = scenario.Modules.Count == 0
            ? recommendations
            : recommendations.Where(r => scenario.Modules.Contains(r.Module));

        return focused
            .OrderByDescending(r => r.Priority)
            .ThenBy(r => r.Id, StringComparer.Ordinal)
            .Take(MaxRecommendationsPerPlan)
            .ToArray();
    }

    /// <summary>
    /// Fixed review → simulate → approve → apply → verify → rollback phases, with one apply step per
    /// generated operation. Destructive or irreversible operations are marked manual.
    /// </summary>
    public static IReadOnlyList<OfflineChecklistItem> BuildChecklist(OfflineScenario scenario, ChangePlan? plan)
    {
        var items = new List<OfflineChecklistItem>
        {
            new(1, "Review",
                $"Review {scenario.Name} and its synthetic-data label",
                "Confirm the scenario is labelled synthetic and that no live tenant is connected.",
                "Screenshot or note of the scenario label in the app.",
                ManualOnly: true)
        };

        if (plan is null)
        {
            items.Add(new OfflineChecklistItem(
                2, "Review",
                "No change operations were generated",
                "The assessment found no actionable recommendation for this scenario; keep the evidence and re-run only when the scenario changes.",
                "Assessment export showing zero recommendations.",
                ManualOnly: true));
            return items;
        }

        items.Add(new(2, "Simulate", "Simulate the plan (what-if)",
            $"Run the offline simulation for plan {plan.Id}; confirm {plan.Operations.Count} operations and {plan.DestructiveOperationCount} destructive step(s).",
            "Simulation result with exit summary and the plan hash.",
            ManualOnly: false));
        items.Add(new(3, "Approve", "Record approval and capture a backup",
            "Approvals bind to the plan hash. Capture the configuration backup before any future live run.",
            "Approval record, plan hash and backup id.",
            ManualOnly: false));

        var order = 4;
        foreach (var operation in plan.Operations)
        {
            var manual = operation.IsDestructive || operation.Reversibility == Reversibility.Irreversible;
            items.Add(new OfflineChecklistItem(
                order++,
                "Apply",
                $"{operation.Action} {operation.Target}",
                $"Module {operation.Module}. Review the payload; {(manual ? "this step is manual-only because it is destructive or irreversible" : "the generated script performs it after approval")}.",
                manual ? "Manual change record with before/after state." : "Execution log and post-change object state.",
                manual));
        }

        items.Add(new(order++, "Verify", "Verify the target state",
            "Re-collect the scenario or compare the target state against the plan's validation steps.",
            "Before/after comparison from the validation steps.",
            ManualOnly: true));
        items.Add(new(order, "Roll back", "Keep the rollback script with the evidence",
            "Export the reversal script; destructive steps stay commented out until reviewed.",
            "Rollback script path and hash.",
            ManualOnly: false));

        return items;
    }
}
