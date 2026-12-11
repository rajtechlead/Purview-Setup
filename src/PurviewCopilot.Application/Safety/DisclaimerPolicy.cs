namespace PurviewCopilot.Application.Safety;

/// <summary>Where a tenant sits in the change lifecycle. Unknown never permits a write.</summary>
public enum TenantEnvironment
{
    Unknown = 0,
    Sandbox,
    Production
}

public sealed record DisclaimerAcceptance(
    string Version,
    string AcceptedBy,
    DateTimeOffset AcceptedUtc,
    bool SandboxValidated,
    bool ExceptionDocumented);

public sealed record ProductionUseDecision(bool Allowed, IReadOnlyList<string> Reasons)
{
    public string Summary => Allowed
        ? "Production-use acknowledgement is complete."
        : string.Join(" ", Reasons);
}

/// <summary>
/// The product-owner disclaimer and the gate that prevents configuration changes until it is
/// acknowledged for the exact version and the tenant environment is classified.
/// </summary>
public static class DisclaimerPolicy
{
    public const string ProductName = "Purview Deployment & Governance Assistant";
    public const string Owner = "Belle-Raja Corp";
    public const string Version = "2026-11-draft-1";
    public const string LegalStatus = "DRAFT — LEGAL REVIEW REQUIRED";

    public const string Text = """
        IMPORTANT — USE AT YOUR OWN RISK

        Purview Deployment & Governance Assistant is provided as an administrative assistance and automation tool. It is not a substitute for qualified security, compliance, legal or Microsoft product expertise.

        You are responsible for validating recommendations, confirming licensing and permissions, maintaining appropriate backups, and ensuring that all actions comply with your organisation's policies and applicable laws.

        TEST IN A NON-PRODUCTION SANDBOX TENANT BEFORE USING THIS APPLICATION IN PRODUCTION.

        Production changes may affect users, data, access, retention, compliance and business operations.

        Although this application includes safeguards such as read-only discovery by default, simulation, approval gates, backups, phased execution, validation, audit logging and rollback where supported, no software can guarantee that every change will be harmless or fully reversible.

        Some Microsoft Purview operations may be irreversible or subject to Microsoft service and API limitations.

        Use production functionality only after your organisation has completed its own security review, testing, change approval and risk acceptance.

        The product owner and contributors provide this software without a guarantee that it is suitable for every environment. To the extent permitted by applicable law, they disclaim warranties and liability for losses arising from use or inability to use the software. Nothing in this notice excludes or limits liability where such exclusion or limitation is prohibited by law.

        By continuing, you acknowledge that you understand these risks and will follow your organisation's change-management and security procedures.

        DRAFT — LEGAL REVIEW REQUIRED
        """;

    public static DisclaimerAcceptance Acknowledge(
        string user,
        DateTimeOffset at,
        bool sandboxValidated,
        bool exceptionDocumented) =>
        new(Version, user, at, sandboxValidated, exceptionDocumented);

    public static ProductionUseDecision Evaluate(
        DisclaimerAcceptance? acceptance,
        TenantEnvironment environment,
        bool productionConfirmed,
        string currentUser,
        DateTimeOffset now)
    {
        var reasons = CollectReasons(acceptance, environment, productionConfirmed, currentUser, now);
        return AllowOrRefuse(reasons);
    }

    /// <summary>Every reason the decision reads, collected in the order the page has always shown.</summary>
    private static List<string> CollectReasons(
        DisclaimerAcceptance? acceptance,
        TenantEnvironment environment,
        bool productionConfirmed,
        string currentUser,
        DateTimeOffset now)
    {
        var reasons = new List<string>();
        AddAcceptanceReasons(reasons, acceptance, currentUser, now);
        AddEnvironmentReasons(reasons, environment, productionConfirmed, acceptance);
        return reasons;
    }

    private static ProductionUseDecision AllowOrRefuse(List<string> reasons) =>
        new(reasons.Count == 0, reasons);

    private static void AddAcceptanceReasons(
        List<string> reasons,
        DisclaimerAcceptance? acceptance,
        string currentUser,
        DateTimeOffset now)
    {
        if (acceptance is null)
        {
            reasons.Add("The disclaimer has not been acknowledged.");
            return;
        }

        if (!string.Equals(acceptance.Version, Version, StringComparison.Ordinal))
        {
            reasons.Add($"The acknowledgement is for version {acceptance.Version}; version {Version} must be accepted.");
        }

        AddUserReasons(reasons, acceptance.AcceptedBy, currentUser);

        if (acceptance.AcceptedUtc > now)
        {
            reasons.Add("The acknowledgement timestamp is in the future.");
        }
    }

    private static void AddUserReasons(List<string> reasons, string acceptedBy, string currentUser)
    {
        if (string.IsNullOrWhiteSpace(acceptedBy))
        {
            reasons.Add("The acknowledgement has no recorded user.");
        }
        else if (string.IsNullOrWhiteSpace(currentUser))
        {
            reasons.Add("The executing user is not recorded.");
        }
        else if (!string.Equals(acceptedBy, currentUser, StringComparison.OrdinalIgnoreCase))
        {
            reasons.Add("The acknowledgement belongs to a different user.");
        }
    }

    private static void AddEnvironmentReasons(
        List<string> reasons,
        TenantEnvironment environment,
        bool productionConfirmed,
        DisclaimerAcceptance? acceptance)
    {
        // Treat any value outside the two reviewed classifications as unclassified. This also
        // blocks a corrupt or future enum value instead of silently treating it as a sandbox.
        if (environment is not (TenantEnvironment.Sandbox or TenantEnvironment.Production))
        {
            reasons.Add("Classify the tenant as sandbox or production before enabling changes.");
        }

        if (environment != TenantEnvironment.Production) return;

        if (!productionConfirmed)
        {
            reasons.Add("Production execution requires an explicit production confirmation.");
        }

        if (acceptance is not null && !acceptance.SandboxValidated && !acceptance.ExceptionDocumented)
        {
            reasons.Add("Record sandbox validation or a documented exception before production changes.");
        }
    }
}
