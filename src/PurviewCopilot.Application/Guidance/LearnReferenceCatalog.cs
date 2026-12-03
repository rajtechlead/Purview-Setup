using System.Globalization;

namespace PurviewCopilot.Application.Guidance;

/// <summary>
/// A curated Microsoft Learn article. Every URL is locale-neutral so Learn serves the reader's
/// language, and <see cref="LastVerified"/> records the day the link was last checked.
/// </summary>
public sealed record LearnReference(string Title, string Url, string Category, DateOnly LastVerified)
{
    public string VerifiedText => LastVerified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>
/// The maintained Microsoft Learn reference catalogue behind the Help Center. It is deliberately
/// small, hand-checked and offline: adding an entry means checking the URL responds and updating the
/// verification date, and <c>LearnReferenceCatalogTests</c> rejects non-Learn hosts, duplicates and
/// stale dates. No network call is made at runtime.
/// </summary>
public static class LearnReferenceCatalog
{
    /// <summary>The day the whole catalogue was last reviewed against learn.microsoft.com.</summary>
    public static DateOnly LastReviewed { get; } = new(2026, 12, 3);

    /// <summary>Maximum age a per-entry verification date may have at review time.</summary>
    public const int MaximumVerificationAgeDays = 365;

    public static IReadOnlyList<string> Categories { get; } = new[]
    {
        "Foundations",
        "Information protection",
        "Data protection",
        "Posture",
        "Compliance",
        "Insider risk",
        "AI",
        "Authentication"
    };

    public static IReadOnlyList<LearnReference> All { get; } = new[]
    {
        Reference("Microsoft Purview overview", "purview/purview", "Foundations",
            "What the platform covers and how the portals fit together."),
        Reference("Microsoft Purview data map", "purview/data-map", "Foundations",
            "How data sources are catalogued and classified across clouds and on-premises."),

        Reference("Learn about sensitivity labels", "purview/sensitivity-labels", "Information protection",
            "Label capabilities, encryption and the publishing model."),
        Reference("Information protection in Microsoft Purview", "purview/information-protection", "Information protection",
            "The wider protection stack that labels, DLP and encryption belong to."),
        Reference("Learn about retention", "purview/retention", "Information protection",
            "Retention policies and labels, locations and the principles of retention."),
        Reference("Learn about records management", "purview/records-management", "Information protection",
            "File plan, retention labels and disposition review for records."),

        Reference("Learn about data loss prevention", "purview/dlp-learn-about-dlp", "Data protection",
            "Policy anatomy, locations, conditions and the simulate-before-enforce path."),
        Reference("Learn about endpoint data loss prevention", "purview/endpoint-dlp-learn-about", "Data protection",
            "Device onboarding and endpoint activity controls."),
        Reference("Learn about communication compliance", "purview/communication-compliance", "Data protection",
            "Reviewing policy matches for code-of-conduct and sensitive content."),

        Reference("Learn about data security posture management", "purview/data-security-posture-management-learn-about", "Posture",
            "Continuous posture evaluation, risks and remediation recommendations."),
        Reference("Data security posture management for AI", "purview/ai-microsoft-purview", "Posture",
            "Visibility into prompts and responses for Microsoft 365 Copilot and other AI apps."),

        Reference("Learn about eDiscovery", "purview/ediscovery", "Compliance",
            "Cases, searches, holds, review sets and export."),
        Reference("Audit solutions overview", "purview/audit-solutions-overview", "Compliance",
            "Audit retention, the audit log and investigation surfaces."),
        Reference("Search the audit log", "purview/audit-search", "Compliance",
            "Running and exporting audit searches."),
        Reference("Learn about Compliance Manager", "purview/compliance-manager", "Compliance",
            "Assessment templates, improvement actions and score interpretation."),

        Reference("Learn about insider risk management", "purview/insider-risk-management", "Insider risk",
            "Indicators, policies, alerts and the privacy controls around them."),

        Reference("Microsoft 365 Copilot overview", "copilot/plan/copilot-overview", "AI",
            "Prerequisites, architecture and the controls that gate a rollout."),
        Reference("Microsoft Security Copilot", "copilot/security/microsoft-security-copilot", "AI",
            "Security operations assistant capabilities and data handling."),

        Reference("Application and service principal objects in Microsoft Entra ID", "entra/identity-platform/app-objects-and-service-principals", "Authentication",
            "The app registration model behind app-only certificate authentication."),
        Reference("Connect to Security & Compliance PowerShell", "powershell/exchange/connect-to-scc-powershell", "Authentication",
            "The read-only collector's PowerShell connection path.")
    };

    /// <summary>Case-insensitive search across title, category and URL; blank returns everything.</summary>
    public static IReadOnlyList<LearnReference> Filter(string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return All;

        return All
            .Where(reference => reference.Title.Contains(search, StringComparison.OrdinalIgnoreCase)
                                || reference.Category.Contains(search, StringComparison.OrdinalIgnoreCase)
                                || reference.Url.Contains(search, StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    public static IReadOnlyList<LearnReference> ForCategory(string? category) =>
        string.IsNullOrWhiteSpace(category)
            ? Array.Empty<LearnReference>()
            : All.Where(reference => string.Equals(reference.Category, category, StringComparison.OrdinalIgnoreCase))
                .ToArray();

    private static LearnReference Reference(string title, string path, string category, string summary) =>
        new($"{title} — {summary}", $"https://learn.microsoft.com/{path}", category, LastReviewed);
}
