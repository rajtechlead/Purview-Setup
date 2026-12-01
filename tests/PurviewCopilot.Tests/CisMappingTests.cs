using System.Text.RegularExpressions;
using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-03 claims CIS Controls v8 safeguards are mapped per control and in the security review.
/// These tests hold the two sides together: every safeguard named in docs/03 §6 must exist in the
/// control catalog, and every catalog reference must be a well-formed v8 safeguard that reaches the
/// findings the report maps.
/// </summary>
public class CisMappingTests
{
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

    private static string ReviewSection()
    {
        var text = File.ReadAllText(Path.Combine(Root, "docs", "03-security-architecture.md"));
        var start = text.IndexOf("### CIS Controls v8", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/03 has no CIS Controls v8 review subsection.");
        var end = text.IndexOf("## 7.", start, StringComparison.Ordinal);
        Assert.True(end > start, "The CIS review is not terminated by section 7.");
        return text[start..end];
    }

    private static IReadOnlyList<Finding> EvaluateCatalog()
    {
        var snapshot = DemoTenant.Create();
        return ModuleCatalog.All.Select(rule => rule.ToFinding(snapshot)).ToList();
    }

    [Fact]
    public void EverySafeguardInTheReviewIsMappedInTheCatalog()
    {
        var reviewed = Regex.Matches(ReviewSection(), @"\b(\d{1,2}\.\d{1,2})\b")
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .ToList();

        Assert.True(reviewed.Count >= 5, $"Only {reviewed.Count} CIS safeguards are named in the review.");

        var catalog = EvaluateCatalog().SelectMany(f => f.FrameworkRefs).ToList();
        foreach (var safeguard in reviewed)
        {
            Assert.True(catalog.Contains($"CIS v8 {safeguard}"),
                $"docs/03 reviews CIS {safeguard}, but no control maps to 'CIS v8 {safeguard}'.");
        }
    }

    [Fact]
    public void EveryCatalogCisReferenceIsAWellFormedSafeguard()
    {
        var references = ModuleCatalog.All.SelectMany(rule => rule.Frameworks)
            .Where(reference => reference.StartsWith("CIS v8", StringComparison.OrdinalIgnoreCase))
            .Distinct()
            .ToList();

        Assert.NotEmpty(references);
        Assert.All(references, reference => Assert.Matches(@"^CIS v8 \d{1,2}\.\d{1,2}$", reference));
    }

    [Fact]
    public void CisReferencesReachTheFindingsThatReportingMaps()
    {
        var findings = EvaluateCatalog();

        Assert.Contains(findings, finding =>
            finding.FrameworkRefs.Any(reference => reference.StartsWith("CIS v8 ", StringComparison.Ordinal)));

        Assert.All(
            findings.Where(f => f.FrameworkRefs.Any(r => r.StartsWith("CIS v8 ", StringComparison.Ordinal))),
            finding => Assert.False(string.IsNullOrWhiteSpace(finding.Title)));
    }
}
