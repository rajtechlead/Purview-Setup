using PurviewCopilot.Application.Guidance;
using Xunit;

namespace PurviewCopilot.Tests;

public class HelpCatalogTests
{
    [Fact]
    public void Articles_AreBeginnerTopicsForEveryRequiredSubject()
    {
        Assert.Equal(12, HelpCatalog.Articles.Count);

        var required = new[]
        {
            "Purview", "sensitivity label", "DLP", "DSPM", "eDiscovery",
            "Insider Risk", "AI governance", "Compliance Manager", "Copilot",
            "How scoring works", "Privacy guard"
        };

        foreach (var subject in required)
        {
            Assert.Contains(HelpCatalog.Articles,
                topic => topic.Title.Contains(subject, StringComparison.OrdinalIgnoreCase)
                         || topic.Body.Contains(subject, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Catalog_AlsoCarriesTheGlossaryLearningPathAndLabs()
    {
        Assert.Contains(HelpCatalog.Topics, t => t.Category == "Glossary");
        Assert.Contains(HelpCatalog.Topics, t => t.Category == "Learning path");
        Assert.Contains(HelpCatalog.Topics, t => t.Category == "Hands-on lab");
        Assert.True(HelpCatalog.Topics.Count > HelpCatalog.Articles.Count);
    }

    [Fact]
    public void Filter_MatchesTitleCategoryAndBody()
    {
        var byTitle = HelpCatalog.Filter("endpoint dlp");
        Assert.Contains(byTitle, t => t.Title == "Endpoint DLP");

        var byCategory = HelpCatalog.Filter("insider risk");
        Assert.Contains(byCategory, t => t.Category == "Insider risk");

        var byBody = HelpCatalog.Filter("purview.microsoft.com");
        Assert.Contains(byBody, t => t.Title == "What is Microsoft Purview?");
        Assert.DoesNotContain(HelpCatalog.Topics.Except(byBody), t => t.Body.Contains("purview.microsoft.com", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Filter_IsCaseInsensitiveAndBlankReturnsEveryTopic()
    {
        Assert.Equal(HelpCatalog.Topics.Count, HelpCatalog.Filter(null).Count);
        Assert.Equal(HelpCatalog.Topics.Count, HelpCatalog.Filter("   ").Count);
        Assert.Equal(
            HelpCatalog.Filter("DLP").Select(t => t.Title),
            HelpCatalog.Filter("dlp").Select(t => t.Title));
    }

    [Fact]
    public void Filter_IsCaseInsensitiveForTitleCategoryAndBody()
    {
        Assert.Contains(HelpCatalog.Filter("ENDPOINT DLP"), t => t.Title == "Endpoint DLP");
        Assert.Contains(HelpCatalog.Filter("INSIDER RISK"), t => t.Category == "Insider risk");
        Assert.Contains(HelpCatalog.Filter("PURVIEW.MICROSOFT.COM"), t => t.Title == "What is Microsoft Purview?");
    }

    [Fact]
    public void Filter_WithNoMatchReturnsNothing()
    {
        Assert.Empty(HelpCatalog.Filter("no-topic-matches-this-anywhere"));
    }

    [Fact]
    public void ViewModel_KeepsNoSecondCopyOfTheCatalog()
    {
        var root = FindRepositoryRoot();
        var viewModel = File.ReadAllText(Path.Combine(
            root, "src", "PurviewCopilot.UI", "ViewModels", "HelpViewModel.cs"));

        Assert.DoesNotContain("new HelpTopic(", viewModel);
        Assert.Contains("HelpCatalog.Filter(", viewModel);

        var uiSources = Directory.EnumerateFiles(
                Path.Combine(root, "src", "PurviewCopilot.UI"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(File.ReadAllText);

        Assert.DoesNotContain(uiSources, source => source.Contains("record HelpTopic", StringComparison.Ordinal));
    }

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
