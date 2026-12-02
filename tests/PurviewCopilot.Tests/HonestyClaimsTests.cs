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
        var docs = new[] { "README.md" }
            .Concat(Directory.EnumerateFiles(Path.Combine(RepositoryFacts.Root, "docs"), "*.md", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(RepositoryFacts.Root, path).Replace('\\', '/'))
                .Where(path => !path.StartsWith("docs/project/trackers/", StringComparison.Ordinal)))
            .ToList();

        var checkedClaims = 0;
        foreach (var doc in docs)
        {
            foreach (var sentence in Sentences(RepositoryFacts.Read(doc)))
            {
                var mentionsMultiUser = sentence.Contains("multi-user", StringComparison.OrdinalIgnoreCase)
                    || sentence.Contains("multi user", StringComparison.OrdinalIgnoreCase);
                if (!mentionsMultiUser || !sentence.Contains("SQLite", StringComparison.OrdinalIgnoreCase)) continue;

                checkedClaims++;
                Assert.True(
                    sentence.Contains("never", StringComparison.OrdinalIgnoreCase),
                    $"{doc} links SQLite to multi-user use without 'never' in the same sentence: {sentence.Trim()}");
            }
        }

        // A scan that finds nothing would pass no matter what the documents say.
        Assert.True(checkedClaims > 0, "No SQLite multi-user claim was found in any user-facing document.");
    }

    /// <summary>
    /// Sentences, not lines: Markdown paragraphs are wrapped and may hold several sentences per line.
    /// Blank lines separate paragraphs; wrapped lines inside a paragraph are joined first.
    /// </summary>
    private static IEnumerable<string> Sentences(string text)
    {
        foreach (var paragraph in text.Replace("\r\n", "\n").Split("\n\n"))
        {
            var joined = Regex.Replace(paragraph, @"\s*\n\s*", " ");
            foreach (var sentence in Regex.Split(joined, @"(?<=[.!?])\s+"))
            {
                if (!string.IsNullOrWhiteSpace(sentence)) yield return sentence;
            }
        }
    }
}
