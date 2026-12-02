using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// MUP-01 is a claim requirement, not a behavioural one: what the documentation says is the
/// deliverable. These tests fail if the mandatory statements disappear or if a user-facing page
/// starts advertising local SQLite as a shared or multi-user store. They deliberately do not stand
/// in for a behaviour test the way a documentation guard would for a practice requirement.
/// </summary>
public class HonestyClaimsTests
{
    [Fact]
    public void DocumentationStatesPerUserSqliteAndServiceOnlyCollaboration()
    {
        var readme = RepositoryFacts.Read("README.md");
        var architecture = RepositoryFacts.Read("docs/01-solution-architecture.md");

        Assert.Contains("stores its own data per user", readme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("local SQLite", readme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("never a shared or multi-user store", readme, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "requires the customer-hosted collaboration service",
            readme,
            StringComparison.OrdinalIgnoreCase);

        Assert.Contains("SQLite remains the local, offline single-user store.", architecture, StringComparison.Ordinal);
        Assert.Contains("Per-user SQLite is never described as collaboration.", architecture, StringComparison.Ordinal);
    }

    [Fact]
    public void UserFacingDocsOnlyMentionMultiUserSqliteAsANegation()
    {
        var readme = RepositoryFacts.Read("README.md");
        var userGuide = RepositoryFacts.Read("docs/04-user-guide.md");

        Assert.DoesNotContain("multi-user", userGuide, StringComparison.OrdinalIgnoreCase);

        foreach (var line in readme.Split('\n'))
        {
            if (!line.Contains("multi-user", StringComparison.OrdinalIgnoreCase)) continue;

            Assert.Contains("never", line, StringComparison.OrdinalIgnoreCase);
        }
    }
}
