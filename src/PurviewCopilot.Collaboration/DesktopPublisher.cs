using System.Text.Json;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Collaboration;

/// <summary>
/// Maps the desktop's local records to the collaboration service contract. The desktop keeps its
/// own assessment and plan models; this is the one place that translates them, so a shared publish
/// cannot drift from what the service stores. It never invents a tenant: publishing a record whose
/// tenant differs from the selected shared tenant is refused before any request is made.
/// </summary>
public sealed class DesktopPublisher(CollaborationClient client)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<SharedAssessmentView> PublishAssessmentAsync(
        string tenantId,
        AssessmentResult result,
        CancellationToken cancellationToken = default)
    {
        RequireSameTenant(tenantId, result.TenantId, "assessment");
        return client.PublishAssessmentAsync(tenantId, ToSubmission(result), cancellationToken);
    }

    public Task<SharedPlanView> PublishPlanAsync(
        string tenantId,
        ChangePlan plan,
        CancellationToken cancellationToken = default)
    {
        RequireSameTenant(tenantId, plan.TenantId, "plan");
        return client.PublishPlanAsync(tenantId, plan, cancellationToken);
    }

    public static AssessmentSubmission ToSubmission(AssessmentResult result) =>
        new(
            result.Id,
            result.RunUtc,
            result.Scores.Overall,
            result.Scores.Security,
            result.Scores.Governance,
            result.Scores.Compliance,
            result.Scores.Risk,
            result.Findings.Count,
            JsonSerializer.Serialize(result, Json));

    private static void RequireSameTenant(string selectedTenantId, string recordTenantId, string kind)
    {
        if (!string.Equals(selectedTenantId, recordTenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The {kind} belongs to tenant '{recordTenantId}', not the selected shared tenant '{selectedTenantId}'.");
        }
    }
}
