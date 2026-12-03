using PurviewCopilot.Application.Guidance;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The Microsoft Learn catalogue is data, embedded in the application assembly, and maintained by
/// hand. These guards define what "validated locally" means: a real Learn URL, known module, type,
/// category and status, no duplicates and a verification date that is neither in the future nor
/// stale. The URLs themselves were checked for HTTP 200 when the catalogue was compiled; that check
/// is recorded as manual evidence, not here, because the suite must stay offline.
/// </summary>
public class LearnReferenceCatalogTests
{
    private static readonly IReadOnlySet<string> KnownCategories =
        new HashSet<string>(LearnReferenceCatalog.Categories, StringComparer.Ordinal);

    [Fact]
    public void CatalogueIsLoadedFromEmbeddedData()
    {
        var assembly = typeof(LearnReferenceCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream(
            "PurviewCopilot.Application.Guidance.learn-references.json");

        Assert.NotNull(stream);
        Assert.True(stream!.Length > 0);
        Assert.True(LearnReferenceCatalog.All.Count >= 27, $"Only {LearnReferenceCatalog.All.Count} references loaded.");

        // Data-driven: the code file holds no links, only the host used to validate them, so a
        // reference cannot be added without editing the data file.
        var code = File.ReadAllText(Path.Combine(
            Root, "src", "PurviewCopilot.Application", "Guidance", "LearnReferenceCatalog.cs"));
        Assert.DoesNotContain("https://learn.microsoft.com", code, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LocalValidationReportsNoProblems()
    {
        Assert.Empty(LearnReferenceCatalog.Validate());
    }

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
            Assert.False(string.IsNullOrWhiteSpace(reference.Summary));
            Assert.Contains(reference.Category, KnownCategories);
            Assert.Contains(reference.Module, LearnReferenceCatalog.Modules);
            Assert.Contains(reference.Type, LearnReferenceCatalog.Types);
            Assert.Contains(reference.Status, LearnReferenceCatalog.Statuses);
        }
    }

    [Fact]
    public void CatalogueCoversPurviewGraphAndLicensing()
    {
        Assert.Contains(LearnReferenceCatalog.All, r => r.Type == "Licensing" && r.Module == "Licensing");
        Assert.Contains(LearnReferenceCatalog.All, r => r.Url.Contains("/graph/permissions-reference", StringComparison.Ordinal));
        Assert.Contains(LearnReferenceCatalog.All, r => r.Url.Contains("/purview/dlp-learn-about-dlp", StringComparison.Ordinal));

        // Every assessed module that has a Learn page is reachable from the Help search by module name.
        foreach (var module in new[] { "DataLossPrevention", "SensitivityLabels", "EDiscovery", "Audit", "InsiderRisk", "Dspm" })
        {
            Assert.NotEmpty(LearnReferenceCatalog.Filter(module));
        }
    }

    [Fact]
    public void EveryAssessableModuleHasAtLeastOneReference()
    {
        var assessable = Enum.GetNames<ModuleKey>().Where(name => name != nameof(ModuleKey.Custom)).ToArray();

        foreach (var module in assessable)
        {
            Assert.NotEmpty(LearnReferenceCatalog.ForModule(module));
            Assert.Contains(module, LearnReferenceCatalog.ModulesWithReferences);
        }

        Assert.Contains("Platform", LearnReferenceCatalog.ModulesWithReferences);
        Assert.Contains("Licensing", LearnReferenceCatalog.ModulesWithReferences);
    }

    [Fact]
    public void FilterCombinesSearchAndModule()
    {
        var retention = LearnReferenceCatalog.Filter("retention", "DataLifecycle");
        Assert.Single(retention);
        Assert.Equal("DataLifecycle", retention[0].Module);

        var audit = LearnReferenceCatalog.ForModule("Audit");
        Assert.Equal(2, audit.Count);
        Assert.All(audit, reference => Assert.Equal("Audit", reference.Module));

        Assert.Empty(LearnReferenceCatalog.Filter("retention", "InsiderRisk"));
        Assert.Equal(
            LearnReferenceCatalog.All.Count,
            LearnReferenceCatalog.Filter(null, null).Count);
    }

    [Fact]
    public void ForTopicScopesToTheTopicCategory()
    {
        var compliance = LearnReferenceCatalog.ForTopic("Compliance");
        Assert.NotEmpty(compliance);
        Assert.All(compliance, reference => Assert.Equal("Compliance", reference.Category));

        // Search and module still apply inside the category.
        var audit = LearnReferenceCatalog.ForTopic("Compliance", "audit");
        Assert.All(audit, reference => Assert.Equal("Compliance", reference.Category));
        Assert.Contains(audit, reference => reference.Url.EndsWith("/audit-search", StringComparison.Ordinal));

        var graphOnly = LearnReferenceCatalog.ForTopic("Graph", module: "Platform");
        Assert.All(graphOnly, reference => Assert.Equal("Graph", reference.Category));
    }

    [Fact]
    public void ForTopicFallsBackToEverythingWhenNothingMatches()
    {
        Assert.Equal(
            LearnReferenceCatalog.All.Count,
            LearnReferenceCatalog.ForTopic("Using this tool").Count);
        Assert.Equal(
            LearnReferenceCatalog.All.Count,
            LearnReferenceCatalog.ForTopic(null).Count);

        // A search from another category still surfaces that reference despite the topic scope.
        var graph = LearnReferenceCatalog.ForTopic("Compliance", "graph/permissions-reference");
        Assert.Single(graph);
        Assert.Equal("Graph", graph[0].Category);

        Assert.Empty(LearnReferenceCatalog.ForTopic("Compliance", "no-such-reference-xyz"));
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
        Assert.Equal(10, LearnReferenceCatalog.Categories.Count);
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
        Assert.Equal(new DateOnly(2026, 12, 3), review);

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
    public void FilterMatchesTitleCategoryModuleTypeStatusAndUrl()
    {
        Assert.Equal(LearnReferenceCatalog.All.Count, LearnReferenceCatalog.Filter(null).Count);
        Assert.Equal(LearnReferenceCatalog.All.Count, LearnReferenceCatalog.Filter("  ").Count);

        var dlp = LearnReferenceCatalog.Filter("dlp");
        Assert.Contains(dlp, r => r.Url.EndsWith("/dlp-learn-about-dlp", StringComparison.Ordinal));
        Assert.Contains(dlp, r => r.Url.EndsWith("/endpoint-dlp-learn-about", StringComparison.Ordinal));

        var insider = LearnReferenceCatalog.Filter("Insider risk");
        Assert.All(insider, r => Assert.Equal("Insider risk", r.Category));

        var licensing = LearnReferenceCatalog.Filter("Licensing");
        Assert.Contains(licensing, r => r.Type == "Licensing");

        var byModule = LearnReferenceCatalog.Filter("DataLossPrevention");
        Assert.All(byModule, r => Assert.Equal("DataLossPrevention", r.Module));

        var byUrl = LearnReferenceCatalog.Filter("graph/permissions-reference");
        Assert.Single(byUrl);
        Assert.Equal("Reference", byUrl[0].Type);

        Assert.Empty(LearnReferenceCatalog.Filter("no-such-reference-xyz"));
    }

    private static readonly string Root = FindRepositoryRoot();

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
