using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// Guards the checked-in release documentation that closes G11. It checks the required content is
/// present in the actual guides, not merely that a review document claims it is.
/// </summary>
public class ReleaseDocumentationReviewTests
{
    private static readonly string Root = RepositoryFacts.Root;

    private static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(Root, relativePath));

    [Fact]
    public void ReleaseDocumentationCoversEveryGateAreaAndRecordsTheAccessibilityLimit()
    {
        var userGuide = Read("docs/04-user-guide.md");
        Assert.Contains("## 1. First run", userGuide, StringComparison.Ordinal);
        Assert.Contains("## 11. Keyboard and accessibility notes", userGuide, StringComparison.Ordinal);

        var adminGuide = Read("docs/05-admin-guide.md");
        Assert.Contains("## 2. Build and publish", adminGuide, StringComparison.Ordinal);
        Assert.Contains("## 4. Install options", adminGuide, StringComparison.Ordinal);
        Assert.Contains("## 5. Upgrade and rollback", adminGuide, StringComparison.Ordinal);
        Assert.Contains("## 6. Operations runbook", adminGuide, StringComparison.Ordinal);
        Assert.Contains("## 7. Troubleshooting", adminGuide, StringComparison.Ordinal);

        var security = Read("docs/03-security-architecture.md");
        Assert.Contains("## 5. Threat model (STRIDE)", security, StringComparison.Ordinal);
        Assert.Contains("OWASP Top 10", security, StringComparison.Ordinal);

        var collaboration = Read("docs/11-collaboration-service.md");
        Assert.Contains("/api/tenants/{tenantId}/assessments", collaboration, StringComparison.Ordinal);
        Assert.Contains("## Roles and permissions", collaboration, StringComparison.Ordinal);

        var permissions = Read("docs/project/trackers/03-entra-permissions.csv");
        Assert.Contains("Permission", permissions, StringComparison.OrdinalIgnoreCase);

        var installer = Read("docs/12-windows-installer-guide.md");
        Assert.Contains("## 3. Clone, restore, build and test", installer, StringComparison.Ordinal);
        Assert.Contains("## 6. Install, upgrade and uninstall", installer, StringComparison.Ordinal);
        Assert.Contains("## 9. Troubleshooting", installer, StringComparison.Ordinal);

        var review = Read("docs/13-release-documentation-review.md");
        Assert.Contains("XamlAccessibilityTests", review, StringComparison.Ordinal);
        Assert.Contains("UX-07", review, StringComparison.Ordinal);
        Assert.Contains("screen-reader", review, StringComparison.OrdinalIgnoreCase);

        var readme = Read("README.md");
        Assert.Contains("docs/13-release-documentation-review.md", readme, StringComparison.Ordinal);
    }
}
