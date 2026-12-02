using System.Text.RegularExpressions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-07 claims CI scans dependencies for known vulnerabilities and that the dependency set is
/// small and pinned. These tests hold the projects and the workflow to that without network access;
/// the scan itself was executed on 2026-12-01 and reported no vulnerable packages.
/// </summary>
public class DependencyScanTests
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

    private static List<string> Projects() =>
        Directory.EnumerateFiles(Root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

    private static List<(string Project, string Id, string Version)> References() =>
        Projects()
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"<PackageReference\s+Include=""([^""]+)""\s+Version=""([^""]+)""")
                .Select(match => (Path.GetFileName(path), match.Groups[1].Value, match.Groups[2].Value)))
            .ToList();

    [Fact]
    public void EveryPackageReferenceUsesAnExactPinnedVersion()
    {
        var references = References();

        Assert.True(references.Count >= 10, $"Only {references.Count} package references found; the scan would cover almost nothing.");
        foreach (var (project, id, version) in references)
        {
            Assert.Matches(@"^\d+\.\d+\.\d+(-[A-Za-z0-9.]+)?$", version);
            Assert.DoesNotContain("*", version, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CiScansTransitivePackagesAndFailsWhenAnyAreVulnerable()
    {
        var ci = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "ci.yml"));

        Assert.Contains("dotnet list PurviewGovernanceCopilot.sln package --vulnerable --include-transitive", ci);
        Assert.Contains("has the following vulnerable packages", ci);
        Assert.Contains("throw \"Vulnerable packages detected", ci);

        // The scan must gate the build before the release artefacts are produced.
        var scan = ci.IndexOf("Vulnerability scan", StringComparison.Ordinal);
        var sbom = ci.IndexOf("SBOM and release provenance", StringComparison.Ordinal);
        Assert.True(scan >= 0 && sbom > scan, "The vulnerability scan must run before the SBOM/release step.");
    }

    [Fact]
    public void ReviewStatesTheSameRuntimeDependenciesTheProjectsUse()
    {
        var runtime = References()
            .Where(reference => !reference.Project.StartsWith("PurviewCopilot.Tests", StringComparison.Ordinal) &&
                                !reference.Project.StartsWith("PurviewCopilot.Service.Tests", StringComparison.Ordinal) &&
                                !reference.Project.StartsWith("PurviewCopilot.UI.SmokeTests", StringComparison.Ordinal) &&
                                !reference.Id.EndsWith(".Design", StringComparison.Ordinal))
            .Select(reference => reference.Id)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var review = File.ReadAllText(Path.Combine(Root, "docs", "10-security-assurance.md"));
        var row = review.Split('\n').Single(line => line.StartsWith("| Implementation |", StringComparison.Ordinal));

        foreach (var id in runtime)
        {
            Assert.Contains(id, row, StringComparison.Ordinal);
        }

        var words = new[] { "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten" };
        Assert.Contains($"{words[runtime.Count]} runtime NuGet", row, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingDisablesTheAuditOrAddsAnotherPackageSource()
    {
        var configs = Directory.EnumerateFiles(Root, "NuGet.config", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Root, "nuget.config", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .ToList();

        foreach (var config in configs)
        {
            var text = File.ReadAllText(config);
            Assert.DoesNotContain("NuGetAudit", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<clear", text, StringComparison.OrdinalIgnoreCase);
        }

        var props = File.ReadAllText(Path.Combine(Root, "Directory.Build.props"));
        Assert.DoesNotContain("NuGetAuditMode", props, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NuGetAudit=\"false\"", props, StringComparison.OrdinalIgnoreCase);
    }
}
