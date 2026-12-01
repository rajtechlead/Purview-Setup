using PurviewCopilot.Application.Demo;
using PurviewCopilot.Application.Modules;
using PurviewCopilot.Domain;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// PLT-04 claims the design is grounded in published guidance, that every control carries its
/// framework reference, and that the review is written down. These tests check each of those
/// claims without a tenant: the catalog is evaluated against the demo snapshot, and the review
/// document is read from the repository.
/// </summary>
public class DesignGuidanceTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string[] ReferenceFamilies =
    {
        "ISO 27001 ", "ISO 27701 ", "ISO 42001 ", "NIST ", "CIS v8 ",
        "SOC 2 ", "HIPAA ", "GDPR ", "PCI-DSS ", "OWASP "
    };

    // The frameworks the product reports readiness against.
    private static readonly string[] RequiredFrameworks =
    {
        "ISO 27001 ", "NIST ", "CIS v8 ", "SOC 2 ", "HIPAA ", "GDPR ", "PCI-DSS "
    };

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

    private static IReadOnlyList<Finding> EvaluateCatalog()
    {
        var snapshot = DemoTenant.Create();
        return ModuleCatalog.All.Select(rule => rule.ToFinding(snapshot)).ToList();
    }

    [Fact]
    public void EveryControlCarriesATraceableReference()
    {
        var findings = EvaluateCatalog();
        Assert.NotEmpty(findings);

        var untraceable = findings
            .Where(f => f.FrameworkRefs.Count == 0)
            .Select(f => f.Id)
            .ToList();
        Assert.True(untraceable.Count == 0, $"Controls without a framework reference: {string.Join(", ", untraceable)}");

        var unknown = findings
            .SelectMany(f => f.FrameworkRefs.Select(reference => (f.Id, reference)))
            .Where(item => !ReferenceFamilies.Any(family =>
                item.reference.StartsWith(family, StringComparison.OrdinalIgnoreCase)))
            .Select(item => $"{item.Id}: {item.reference}")
            .Distinct()
            .ToList();
        Assert.True(unknown.Count == 0, $"References outside the reviewed guidance set: {string.Join(", ", unknown)}");
    }

    [Fact]
    public void EveryRequiredFrameworkIsMappedToAtLeastOneControl()
    {
        var references = EvaluateCatalog().SelectMany(f => f.FrameworkRefs).ToList();

        foreach (var framework in RequiredFrameworks)
        {
            Assert.True(
                references.Any(r => r.StartsWith(framework, StringComparison.OrdinalIgnoreCase)),
                $"No control references {framework.Trim()}.");
        }
    }

    [Fact]
    public void ReviewDocumentNamesEveryGuidanceSource()
    {
        var path = Path.Combine(Root, "docs", "03-security-architecture.md");
        Assert.True(File.Exists(path), $"Review document is missing: {path}");
        var text = File.ReadAllText(path);

        Assert.Contains("## 9. Guidance provenance", text);

        foreach (var source in new[]
                 {
                     "Microsoft Learn", "Microsoft Purview", "Microsoft Entra", "Microsoft Graph",
                     "Microsoft Security Copilot", "CIS Controls", "NIST", "OWASP", "ISO 27001",
                     "ISO 27701", "ISO 42001", "SOC 2", "HIPAA", "GDPR", "PCI-DSS"
                 })
        {
            Assert.Contains(source, text);
        }
    }

    [Fact]
    public void NoLiveGuidanceRetrievalIsBuiltIn()
    {
        // The requirement is that guidance is reviewed and attached statically, not fetched at run time.
        foreach (var file in Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("learn.microsoft.com", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
