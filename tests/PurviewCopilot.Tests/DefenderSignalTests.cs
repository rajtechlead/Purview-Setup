using PurviewCopilot.Application.Modules;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class DefenderSignalTests
{
    private static Finding Evaluate(string id, TenantSnapshot snapshot) =>
        ModuleCatalog.All.Single(r => r.Id == id).ToFinding(snapshot);

    [Fact]
    public void Cpm09_WarnsWhenTheIncidentFeedWasNotRead()
    {
        var finding = Evaluate("CPM-09", new TenantSnapshot());

        Assert.Equal(FindingStatus.Warning, finding.Status);
        Assert.Contains("SecurityIncident.Read.All", finding.Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public void Cpm09_WarnsOnHighSeverityActiveIncidents()
    {
        var snapshot = new TenantSnapshot
        {
            DefenderSignalsCollected = true,
            DefenderActiveIncidents = 3,
            DefenderHighSeverityIncidents = 1
        };

        var finding = Evaluate("CPM-09", snapshot);

        Assert.Equal(FindingStatus.Warning, finding.Status);
        Assert.Contains("1 high-severity", finding.Evidence, StringComparison.Ordinal);
        Assert.Contains("3 active", finding.Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public void Cpm09_PassesWhenTheFeedWasReadWithoutHighSeverityIncidents()
    {
        var snapshot = new TenantSnapshot
        {
            DefenderSignalsCollected = true,
            DefenderActiveIncidents = 2,
            DefenderHighSeverityIncidents = 0
        };

        var finding = Evaluate("CPM-09", snapshot);

        Assert.Equal(FindingStatus.Pass, finding.Status);
        Assert.Contains("2 active incident", finding.Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public void Cpm01_NamesTheMissingPublicApiInsteadOfReportingZeroPercent()
    {
        var finding = Evaluate("CPM-01", new TenantSnapshot());

        Assert.Equal(FindingStatus.Warning, finding.Status);
        Assert.Contains("no public API", finding.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain("0% (target", finding.Evidence, StringComparison.Ordinal);
    }
}
