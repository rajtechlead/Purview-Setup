using PurviewCopilot.Application.Safety;
using PurviewCopilot.Domain;

namespace PurviewCopilot.Application.Deployment;

/// <summary>Evidence the operator must present before a phase may touch the tenant.</summary>
public sealed record DeploymentAuthorization(
    bool SimulationPassed,
    bool Approved,
    bool BackupCaptured,
    bool RollbackReady,
    bool AuthenticationValidated,
    bool ConnectivityOk,
    bool RiskAccepted,
    bool WhatIfAcknowledged,
    bool DriftRecheckPerformed = false,
    string CurrentFingerprint = "",
    DisclaimerAcceptance? Disclaimer = null,
    string Actor = "",
    DateTimeOffset? EvaluatedAtUtc = null,
    TenantEnvironment Environment = TenantEnvironment.Unknown,
    ProductionConfirmation? ProductionConfirmed = null);

public sealed record DeploymentGateResult(bool Blocked, IReadOnlyList<string> Reasons)
{
    public static DeploymentGateResult Allow { get; } = new(false, Array.Empty<string>());
}

/// <summary>Automatic deployment protection: every unsafe condition blocks execution.</summary>
public static class DeploymentGate
{
    public static DeploymentGateResult Evaluate(
        ChangePlan plan,
        PhaseExecution execution,
        DeploymentAuthorization authorization)
    {
        var reasons = new List<string>();

        AddEvidenceReasons(reasons, authorization);
        AddOperationRiskReasons(reasons, plan, authorization);
        AddDisclaimerReasons(reasons, authorization);
        AddDriftReasons(reasons, execution, authorization);
        AddStatusReasons(reasons, execution);

        return reasons.Count == 0 ? DeploymentGateResult.Allow : new DeploymentGateResult(true, reasons);
    }

    private static void AddEvidenceReasons(List<string> reasons, DeploymentAuthorization authorization)
    {
        if (!authorization.SimulationPassed) reasons.Add("Simulation has not passed.");
        if (!authorization.Approved) reasons.Add("Phase approval is missing (separation of duties).");
        if (!authorization.BackupCaptured) reasons.Add("The pre-phase backup is missing.");
        if (!authorization.RollbackReady) reasons.Add("The rollback package is missing.");
        if (!authorization.AuthenticationValidated) reasons.Add("Authentication has not been validated.");
        if (!authorization.ConnectivityOk) reasons.Add("Tenant connectivity has not been validated.");
    }

    private static void AddOperationRiskReasons(
        List<string> reasons,
        ChangePlan plan,
        DeploymentAuthorization authorization)
    {
        if (plan.DestructiveOperationCount > 0 && !authorization.RiskAccepted)
        {
            reasons.Add("Destructive operations require explicit risk acceptance.");
        }

        if (plan.IrreversibleOperationCount > 0 && !authorization.RiskAccepted)
        {
            reasons.Add(
                "Irreversible operations require explicit risk acceptance: " +
                $"{string.Join(", ", plan.IrreversibleOperationIds)}.");
        }

        if (!authorization.WhatIfAcknowledged)
        {
            reasons.Add("The operator has not acknowledged the what-if report.");
        }
    }

    private static void AddDisclaimerReasons(List<string> reasons, DeploymentAuthorization authorization)
    {
        // Evaluate the actual acceptance evidence here, not a caller-supplied boolean, so every
        // executor path enforces the disclaimer version, user, environment and production checks.
        var productionUse = DisclaimerPolicy.Evaluate(
            authorization.Disclaimer,
            authorization.Environment,
            authorization.ProductionConfirmed?.Consume() ?? false,
            authorization.Actor,
            authorization.EvaluatedAtUtc ?? DateTimeOffset.UtcNow);
        reasons.AddRange(productionUse.Reasons);
    }

    private static void AddDriftReasons(
        List<string> reasons,
        PhaseExecution execution,
        DeploymentAuthorization authorization)
    {
        if (!authorization.DriftRecheckPerformed)
        {
            reasons.Add("The tenant has not been re-checked for drift since the phase was approved.");
            return;
        }

        var fingerprintChanged =
            !string.IsNullOrEmpty(execution.BaselineFingerprint) &&
            !string.Equals(
                execution.BaselineFingerprint,
                authorization.CurrentFingerprint,
                StringComparison.OrdinalIgnoreCase);
        if (fingerprintChanged)
        {
            reasons.Add("The tenant changed since the phase was simulated; the approval is stale. Simulate, back up and approve again.");
        }
    }

    private static void AddStatusReasons(List<string> reasons, PhaseExecution execution)
    {
        if (execution.Status is PhaseStatus.Failed or PhaseStatus.Paused or PhaseStatus.RolledBack)
        {
            reasons.Add($"The phase is {execution.Status} and must be reset before execution.");
        }

        if (execution.Status != PhaseStatus.Approved)
        {
            reasons.Add($"The phase must be approved before execution (current: {execution.Status}).");
        }
    }
}
