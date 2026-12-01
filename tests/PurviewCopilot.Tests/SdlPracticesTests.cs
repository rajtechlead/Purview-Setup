using System.Text.RegularExpressions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-01 claims docs/10 maps every SDL phase to repository evidence and that SECURITY.md holds the
/// disclosure route and bug bar. These tests hold both documents and the CI gates they cite to that.
/// </summary>
public class SdlPracticesTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string[] Phases =
    {
        "Training", "Requirements", "Design", "Implementation",
        "Verification", "Release", "Response", "Post-release"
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

    private static string Read(string relativePath) => File.ReadAllText(Path.Combine(Root, relativePath));

    private static string SdlSection()
    {
        var text = Read("docs/10-security-assurance.md");
        var start = text.IndexOf("## 1. SDL practices", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/10 has no SDL practice table.");
        var end = text.IndexOf("## 2.", start, StringComparison.Ordinal);
        Assert.True(end > start, "The SDL table is not terminated by section 2.");
        return text[start..end];
    }

    private static List<string[]> SdlRows() =>
        SdlSection().Split('\n')
            .Where(line => line.StartsWith("| ", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .Where(cells => cells.Length == 3 && !cells[0].Equals("SDL phase", StringComparison.Ordinal) && cells[0] != "---")
            .ToList();

    [Fact]
    public void EverySdlPhaseIsMappedOnce()
    {
        var rows = SdlRows();

        Assert.Equal(Phases, rows.Select(row => row[0]));
        Assert.All(rows, row => Assert.False(string.IsNullOrWhiteSpace(row[2]), $"{row[0]} has no evidence."));
    }

    [Fact]
    public void EveryCitedRepositoryFileExists()
    {
        var cited = Regex.Matches(SdlSection(), @"`([^`]+)`")
            .Select(match => match.Groups[1].Value)
            .Where(token => token.Contains('/') || token.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select(token => token.Split(" §")[0])
            .Distinct()
            .ToList();

        Assert.NotEmpty(cited);
        foreach (var path in cited)
        {
            Assert.True(File.Exists(Path.Combine(Root, path)), $"The SDL table cites a missing file: {path}");
        }
    }

    [Fact]
    public void SecurityPolicyStatesSupportedVersionsDisclosureRouteAndTargets()
    {
        var policy = Read("SECURITY.md");

        Assert.Contains("## Supported versions", policy);
        Assert.Contains("## Reporting a vulnerability", policy);
        Assert.Contains("contact@belle-rajacorp.com", policy);
        Assert.Contains("3 business days", policy);
        Assert.Contains("10 business days", policy);
        Assert.DoesNotContain("open a public issue for a suspected vulnerability", policy.Replace("Do not open a public issue for a suspected vulnerability.", string.Empty));
    }

    [Fact]
    public void BugBarHasEverySeverityWithAFixTarget()
    {
        var policy = Read("SECURITY.md");
        var rows = policy.Split('\n')
            .Where(line => line.StartsWith("| Critical", StringComparison.Ordinal) ||
                           line.StartsWith("| High", StringComparison.Ordinal) ||
                           line.StartsWith("| Medium", StringComparison.Ordinal) ||
                           line.StartsWith("| Low", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .ToList();

        Assert.Equal(new[] { "Critical", "High", "Medium", "Low" }, rows.Select(row => row[0]));
        Assert.All(rows, row =>
        {
            Assert.Equal(3, row.Length);
            Assert.False(string.IsNullOrWhiteSpace(row[1]), $"{row[0]} lists no examples.");
            Assert.False(string.IsNullOrWhiteSpace(row[2]), $"{row[0]} has no fix target.");
        });
    }

    [Fact]
    public void TheGatesTheRecordCitesAreConfiguredInCi()
    {
        var ci = Read(Path.Combine(".github", "workflows", "ci.yml"));
        var codeql = Read(Path.Combine(".github", "workflows", "codeql.yml"));

        Assert.Contains("--vulnerable --include-transitive", ci);
        Assert.Contains("tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj", ci);
        Assert.Contains("tests/PurviewCopilot.Service.Tests/PurviewCopilot.Service.Tests.csproj", ci);
        Assert.Contains("languages: csharp", codeql);
    }
}
