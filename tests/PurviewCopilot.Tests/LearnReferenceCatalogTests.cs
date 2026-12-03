using PurviewCopilot.Application.Guidance;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The Microsoft Learn catalogue is maintained by hand, so these guards define what "validated"
/// means: a real Learn URL, a known category, no duplicates and a verification date that is neither
/// in the future nor stale relative to the last full review. The URLs themselves were checked for
/// HTTP 200 when the catalogue was compiled; that check is recorded as manual evidence, not here,
/// because the suite must stay offline.
/// </summary>
public class LearnReferenceCatalogTests
{
    private static readonly IReadOnlySet<string> KnownCategories =
        new HashSet<string>(LearnReferenceCatalog.Categories, StringComparer.Ordinal);

    [Fact]
    public void EveryReferenceIsAValidatedLearnUrl()
    {
        Assert.NotEmpty(LearnReferenceCatalog.All);

        foreach (var reference in LearnReferenceCatalog.All)
        {
            Assert.True(Uri.TryCreate(reference.Url, UriKind.Absolute, out var uri), $"{reference.Title} has no absolute URL.");
            Assert.Equal(Uri.UriSchemeHttps, uri!.Scheme);
            Assert.Equal("learn.microsoft.com", uri.Host);
            Assert.False(string.IsNullOrWhiteSpace(uri.AbsolutePath.Trim('/')), $"{reference.Url} has no documentation path.");
            Assert.Equal(string.Empty, uri.Query);
            Assert.Equal(string.Empty, uri.Fragment);
            Assert.DoesNotContain(" ", reference.Url, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(reference.Title));
            Assert.Contains(reference.Category, KnownCategories);
        }
    }

    [Fact]
    public void NoReferenceUrlOrTitleIsDuplicated()
    {
        Assert.Equal(
            LearnReferenceCatalog.All.Count,
            LearnReferenceCatalog.All.Select(r => r.Url).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(
            LearnReferenceCatalog.All.Count,
            LearnReferenceCatalog.All.Select(r => r.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void EveryCategoryHasAtLeastOneReference()
    {
        Assert.Equal(8, LearnReferenceCatalog.Categories.Count);
        Assert.Equal(
            LearnReferenceCatalog.Categories.Count,
            LearnReferenceCatalog.Categories.Distinct(StringComparer.Ordinal).Count());

        foreach (var category in LearnReferenceCatalog.Categories)
        {
            Assert.NotEmpty(LearnReferenceCatalog.ForCategory(category));
        }
    }

    [Fact]
    public void VerificationDatesAreCurrentAndNotInTheFuture()
    {
        var review = LearnReferenceCatalog.LastReviewed;

        foreach (var reference in LearnReferenceCatalog.All)
        {
            Assert.NotEqual(default, reference.LastVerified);
            Assert.True(
                reference.LastVerified <= review,
                $"{reference.Url} claims a verification date after the catalogue review ({review:yyyy-MM-dd}).");
            Assert.True(
                reference.LastVerified >= review.AddDays(-LearnReferenceCatalog.MaximumVerificationAgeDays),
                $"{reference.Url} was last verified on {reference.VerifiedText}, which is stale.");
            Assert.Equal(reference.LastVerified.ToString("yyyy-MM-dd"), reference.VerifiedText);
        }
    }

    [Fact]
    public void FilterMatchesTitleCategoryAndUrl()
    {
        Assert.Equal(LearnReferenceCatalog.All.Count, LearnReferenceCatalog.Filter(null).Count);
        Assert.Equal(LearnReferenceCatalog.All.Count, LearnReferenceCatalog.Filter("  ").Count);

        var dlp = LearnReferenceCatalog.Filter("dlp");
        Assert.Contains(dlp, r => r.Url.EndsWith("/dlp-learn-about-dlp", StringComparison.Ordinal));
        Assert.Contains(dlp, r => r.Url.EndsWith("/endpoint-dlp-learn-about", StringComparison.Ordinal));

        var insider = LearnReferenceCatalog.Filter("Insider risk");
        Assert.All(insider, r => Assert.Equal("Insider risk", r.Category));

        var byUrl = LearnReferenceCatalog.Filter("purview/ediscovery");
        Assert.Single(byUrl);
        Assert.Contains("eDiscovery", byUrl[0].Title, StringComparison.Ordinal);

        Assert.Empty(LearnReferenceCatalog.Filter("no-such-reference-xyz"));
    }
}
