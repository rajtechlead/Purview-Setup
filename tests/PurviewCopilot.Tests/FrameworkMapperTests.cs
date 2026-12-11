using PurviewCopilot.Application.Modules;
using PurviewCopilot.Application.Reporting;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

public class FrameworkMapperTests
{
    private static readonly string[] IsoFrameworks = { "ISO 27001 A.8.15" };
    private static readonly string[] RequiredFrameworks =
    {
        "ISO 27001", "NIST CSF", "CIS v8", "SOC 2", "HIPAA", "GDPR", "PCI-DSS"
    };

    [Fact]
    public void RequiredFrameworks_AreMappedFromCatalogCoverage()
    {
        Assert.All(RequiredFrameworks, framework => Assert.Contains(framework, FrameworkMapper.Frameworks));

        var references = ModuleCatalog.All.SelectMany(rule => rule.Frameworks).ToArray();
        Assert.All(RequiredFrameworks, framework => Assert.Contains(references,
            reference => reference.StartsWith(framework, StringComparison.OrdinalIgnoreCase)));

        var findings = ModuleCatalog.All.Select(rule => new Finding(
            rule.Id, rule.Module, rule.Title, FindingStatus.Pass, rule.Severity,
            "evidence", rule.Remediation, rule.Frameworks)).ToArray();

        var coverage = FrameworkMapper.Map(findings);
        Assert.All(RequiredFrameworks, framework =>
            Assert.Contains(coverage, item => item.Framework == framework));
    }

    [Fact]
    public void Coverage_CountsAssessedControlsAndListsGaps()
    {
        var findings = new[]
        {
            Finding("AUD-01", "pass", FindingStatus.Pass),
            Finding("AUD-02", "fail", FindingStatus.Fail),
            Finding("AUD-03", "not assessed", FindingStatus.NotAssessed)
        };

        var coverage = Assert.Single(FrameworkMapper.Map(findings));

        Assert.Equal("ISO 27001", coverage.Framework);
        Assert.Equal(50.0, coverage.Percent);
        Assert.Equal(2, coverage.TotalControls);
        Assert.Equal(1, coverage.CoveredControls);
        Assert.Contains("AUD-02", Assert.Single(coverage.Gaps));
    }

    private static Finding Finding(string id, string evidence, FindingStatus status) =>
        new(id, ModuleKey.Audit, id, status, Severity.High, evidence, "remediate",
            IsoFrameworks);
}
