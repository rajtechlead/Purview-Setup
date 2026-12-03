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

    /// <summary>
    /// Reference prefix used by a control, and the name the provenance table must use for it. The
    /// longest matching prefix wins, so "NIST CSF" cannot be satisfied by a table that only says
    /// "NIST". A new family in the catalog therefore needs a row in docs/03 §9.
    /// </summary>
    private static readonly (string Prefix, string DocumentName)[] GuidanceFamilies =
    {
        ("ISO 27001", "ISO 27001"),
        ("ISO 27701", "ISO 27701"),
        ("ISO 42001", "ISO 42001"),
        ("NIST AI RMF", "NIST AI RMF"),
        ("NIST 800-53", "NIST 800-53"),
        ("NIST CSF", "NIST CSF"),
        ("CIS v8", "CIS Controls v8"),
        ("SOC 2", "SOC 2"),
        ("HIPAA", "HIPAA"),
        ("GDPR", "GDPR"),
        ("PCI-DSS", "PCI-DSS"),
        ("OWASP LLM", "OWASP LLM"),
        ("OWASP ASVS", "OWASP ASVS"),
        ("OWASP Top 10", "OWASP Top 10")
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
            .Where(item => FamilyOf(item.reference) is null)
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

    private static (string Prefix, string DocumentName)? FamilyOf(string reference)
    {
        foreach (var family in GuidanceFamilies.OrderByDescending(f => f.Prefix.Length))
        {
            if (reference.StartsWith(family.Prefix, StringComparison.OrdinalIgnoreCase))
            {
                return family;
            }
        }

        return null;
    }

    /// <summary>The Source column of the provenance table in docs/03 §9, and nothing else.</summary>
    private static List<string> ProvenanceTableSources()
    {
        var path = Path.Combine(Root, "docs", "03-security-architecture.md");
        Assert.True(File.Exists(path), $"Review document is missing: {path}");
        var text = File.ReadAllText(path);

        var start = text.IndexOf("## 9. Guidance provenance", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/03 has no guidance provenance section.");
        var end = text.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        var section = end < 0 ? text[start..] : text[start..end];

        return section.Split('\n')
            .Where(line => line.StartsWith("| ", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|')[0].Trim())
            .Where(cell => cell.Length > 0 && cell != "Source" && cell != "---")
            .ToList();
    }

    [Fact]
    public void EveryReferenceFamilyUsedByAControlIsNamedInTheProvenanceTable()
    {
        var sources = ProvenanceTableSources();
        Assert.NotEmpty(sources);
        var table = string.Join("\n", sources);

        var used = EvaluateCatalog()
            .SelectMany(f => f.FrameworkRefs)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(reference => (Reference: reference, Family: FamilyOf(reference)))
            .ToList();
        Assert.NotEmpty(used);

        var unmapped = used.Where(item => item.Family is null).Select(item => item.Reference).Distinct().ToList();
        Assert.True(unmapped.Count == 0,
            $"References with no reviewed family: {string.Join(", ", unmapped)}");

        var missing = used
            .Select(item => item.Family!.Value.DocumentName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(name => !table.Contains(name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.True(missing.Count == 0,
            $"docs/03 §9 does not name: {string.Join(", ", missing)}");
    }

    [Fact]
    public void ProvenanceTableNamesThePlatformGuidanceSources()
    {
        var table = string.Join("\n", ProvenanceTableSources());

        foreach (var source in new[]
                 {
                     "Microsoft Learn", "Microsoft Purview", "Microsoft Entra", "Microsoft Graph",
                     "Microsoft Security Copilot", "CIS Controls", "OWASP"
                 })
        {
            Assert.Contains(source, table, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void NoLiveGuidanceRetrievalIsBuiltIn()
    {
        // The requirement is that guidance is reviewed and attached statically, not fetched at run
        // time. A curated catalogue may therefore carry static Learn URLs, but only in one place,
        // and that place must contain no way to fetch them.
        const string catalogue = "src/PurviewCopilot.Application/Guidance/LearnReferenceCatalog.cs";

        foreach (var file in Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(Root, file).Replace('\\', '/');
            if (string.Equals(relative, catalogue, StringComparison.Ordinal)) continue;

            var text = File.ReadAllText(file);
            Assert.DoesNotContain("learn.microsoft.com", text, StringComparison.OrdinalIgnoreCase);
        }

        var catalogueText = File.ReadAllText(Path.Combine(Root, catalogue));
        foreach (var retrieval in new[] { "HttpClient", "WebRequest", "WebClient", "HttpMessageHandler", "Socket", "Dns." })
        {
            Assert.DoesNotContain(retrieval, catalogueText, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("http://", catalogueText, StringComparison.OrdinalIgnoreCase);
    }
}
