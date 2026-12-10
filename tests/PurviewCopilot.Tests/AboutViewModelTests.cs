using PurviewCopilot.UI.ViewModels;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// ABT-01 named "a view-model assertion or the Windows About smoke case" as its missing proof.
/// <see cref="AboutViewModel"/> uses no WPF type, so the identity it shows is asserted here on a
/// non-Windows host; rendering the page itself remains a Windows task.
/// </summary>
public class AboutViewModelTests
{
    [Fact]
    public void AboutPageIdentifiesTheProductOwnerAndContact()
    {
        var about = new AboutViewModel();

        Assert.Equal("About", about.Title);
        Assert.Contains("Purview Deployment & Governance Assistant", about.Subtitle, StringComparison.Ordinal);
        Assert.Equal("Purview Deployment & Governance Assistant", about.Product);
        Assert.Equal("1.0.0", about.Version);
        Assert.Equal("Raj Raja", about.DesignedBy);
        Assert.Equal("Belle-Raja Corp", about.Owner);
        Assert.Equal("Belle-Raja Corp", AboutViewModel.CompanyName);
        Assert.Equal("Identity, Cloud and Managed IT Services", AboutViewModel.CompanyTagline);
        Assert.Equal("contact@belle-rajacorp.com", about.Contact);
        Assert.Contains(".NET 10 LTS", about.Platform, StringComparison.Ordinal);
        Assert.Contains("Not affiliated with or endorsed by Microsoft.", about.SupportNote, StringComparison.Ordinal);
        Assert.Contains("DRAFT", about.LegalNotice, StringComparison.Ordinal);
        Assert.StartsWith("Build ", about.BuildInfo, StringComparison.Ordinal);
    }
}
