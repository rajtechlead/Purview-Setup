using System.Text.RegularExpressions;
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
    public void UserFacingDocsOnlyMentionMultiUserSqliteAsASameSentenceNegation()
    {
        var docs = Directory
            .EnumerateFiles(Path.Combine(RepositoryFacts.Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Where(path => !path.Contains(
                $"{Path.DirectorySeparatorChar}trackers{Path.DirectorySeparatorChar}",
                StringComparison.Ordinal))
            .Prepend(Path.Combine(RepositoryFacts.Root, "README.md"));

        var checkedClaims = 0;
        foreach (var path in docs)
        {
            var doc = Path.GetRelativePath(RepositoryFacts.Root, path).Replace('\\', '/');

            // Sentences, not lines: a wrapped paragraph or two sentences on one line are common.
            foreach (var sentence in Regex.Split(
                         RepositoryFacts.Read(doc).Replace("\r\n", "\n"), @"(?<=[.!?])\s+"))
            {
                if (!IsLocalMultiUserSqliteClaim(sentence)) continue;

                checkedClaims++;
                Assert.True(
                    !IsUnnegatedLocalMultiUserSqliteClaim(sentence),
                    $"{doc} links local SQLite to multi-user use without 'never' in the same sentence: {sentence.Trim()}");
            }
        }

        // A scan that finds nothing would pass no matter what the documents say.
        Assert.True(checkedClaims > 0, "No local SQLite multi-user claim was found in any user-facing document.");
    }

    [Fact]
    public void LocalClaimRuleSeparatesServiceProseFromDesktopClaims()
    {
        // A local/desktop claim is the one MUP-01 forbids.
        Assert.True(IsUnnegatedLocalMultiUserSqliteClaim("Local SQLite is a multi-user store."));
        Assert.True(IsUnnegatedLocalMultiUserSqliteClaim("The desktop app keeps data in per-user SQLite, a multi-user database."));

        // The hosted service may legitimately use a shared SQLite store for multi-user work.
        Assert.False(IsLocalMultiUserSqliteClaim(
            "The multi-user collaboration service can use a shared SQLite store."));
        Assert.False(IsLocalMultiUserSqliteClaim("Multi-user work is optional and customer-hosted."));

        // The documented limitation negates the local claim and is accepted.
        Assert.False(IsUnnegatedLocalMultiUserSqliteClaim(
            "That local SQLite is single-user only — it is never a shared or multi-user store."));
    }

    /// <summary>A claim that local, per-user or desktop SQLite itself serves multiple users.</summary>
    private static bool IsLocalMultiUserSqliteClaim(string sentence)
    {
        if (!sentence.Contains("multi-user", StringComparison.OrdinalIgnoreCase) ||
            !sentence.Contains("SQLite", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var local = sentence.Contains("local", StringComparison.OrdinalIgnoreCase) ||
                    sentence.Contains("per-user", StringComparison.OrdinalIgnoreCase) ||
                    sentence.Contains("desktop", StringComparison.OrdinalIgnoreCase);
        if (!local) return false;

        // Prose about the customer-hosted service is a different product surface.
        return !sentence.Contains("service", StringComparison.OrdinalIgnoreCase) &&
               !sentence.Contains("collaboration", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUnnegatedLocalMultiUserSqliteClaim(string sentence) =>
        IsLocalMultiUserSqliteClaim(sentence) &&
        !sentence.Contains("never", StringComparison.OrdinalIgnoreCase);
}
