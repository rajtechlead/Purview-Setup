using PurviewCopilot.Domain;

namespace PurviewCopilot.Collaboration;

/// <summary>
/// The desktop's active shared tenant. The desktop supplies this only after authentication and
/// tenant selection; every publish and approval is scoped to <see cref="TenantId"/>.
/// </summary>
public interface ISharedSession
{
    string TenantId { get; }

    Task<SharedAssessmentView> PublishAssessmentAsync(
        AssessmentResult result, CancellationToken cancellationToken = default);

    Task<SharedPlanView> PublishPlanAsync(
        ChangePlan plan, CancellationToken cancellationToken = default);

    Task<SharedApprovalView> StartApprovalAsync(
        Guid planId, string? comment = null, CancellationToken cancellationToken = default);

    Task<SharedApprovalView?> GetApprovalAsync(
        Guid planId, CancellationToken cancellationToken = default);

    Task<SharedApprovalView> DecideAsync(
        Guid planId,
        ApprovalDecision decision,
        string comment = "",
        string? concurrencyStamp = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Wraps a typed <see cref="CollaborationClient"/> for the desktop screens. It owns only the
/// selected shared tenant, not sign-in: the caller supplies an already-authenticated client, so
/// interactive Entra acquisition remains a separate, externally verified step.
/// </summary>
public sealed class DesktopSharedSession : ISharedSession
{
    private readonly CollaborationClient _client;
    private readonly DesktopPublisher _publisher;

    public DesktopSharedSession(string tenantId, CollaborationClient client)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
            throw new ArgumentException("A shared tenant id is required.", nameof(tenantId));

        TenantId = tenantId;
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _publisher = new DesktopPublisher(client);
    }

    public string TenantId { get; }

    public Task<SharedAssessmentView> PublishAssessmentAsync(
        AssessmentResult result, CancellationToken cancellationToken = default) =>
        _publisher.PublishAssessmentAsync(TenantId, result, cancellationToken);

    public Task<SharedPlanView> PublishPlanAsync(
        ChangePlan plan, CancellationToken cancellationToken = default) =>
        _publisher.PublishPlanAsync(TenantId, plan, cancellationToken);

    public Task<SharedApprovalView> StartApprovalAsync(
        Guid planId, string? comment = null, CancellationToken cancellationToken = default) =>
        _client.StartApprovalAsync(TenantId, planId, comment, cancellationToken);

    public Task<SharedApprovalView?> GetApprovalAsync(
        Guid planId, CancellationToken cancellationToken = default) =>
        _client.GetApprovalAsync(TenantId, planId, cancellationToken);

    public Task<SharedApprovalView> DecideAsync(
        Guid planId,
        ApprovalDecision decision,
        string comment = "",
        string? concurrencyStamp = null,
        CancellationToken cancellationToken = default) =>
        _client.DecideAsync(TenantId, planId, decision, comment, concurrencyStamp, cancellationToken);
}
