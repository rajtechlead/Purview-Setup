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
    public void Filter_WithNoMatchReturnsNothing()
    {
        Assert.Empty(HelpCatalog.Filter("no-topic-matches-this-anywhere"));
    }
}
