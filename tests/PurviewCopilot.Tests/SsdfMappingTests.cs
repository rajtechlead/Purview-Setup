using System.Text.RegularExpressions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-04 claims docs/10 maps the NIST SSDF practices to concrete evidence. These tests require the
/// complete v1.1 practice set, treat the removed PW.3 correctly, and check that every file the
/// mapping points at exists in the repository.
/// </summary>
public class SsdfMappingTests
{
    private static readonly string Root = FindRepositoryRoot();

    // SSDF v1.1 (SP 800-218): PW.3 was removed; its tasks moved to PO.1.3 and PW.4.4.
    private static readonly string[] Practices =
    {
        "PO.1", "PO.2", "PO.3", "PO.4", "PO.5",
        "PS.1", "PS.2", "PS.3",
        "PW.1", "PW.2", "PW.4", "PW.5", "PW.6", "PW.7", "PW.8", "PW.9",
        "RV.1", "RV.2", "RV.3"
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

    private static string MappingSection()
    {
        var text = File.ReadAllText(Path.Combine(Root, "docs", "10-security-assurance.md"));
        var start = text.IndexOf("## 2. NIST SSDF practice mapping", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/10 has no SSDF mapping section.");
        var end = text.IndexOf("## 3.", start, StringComparison.Ordinal);
        Assert.True(end > start, "The SSDF mapping is not terminated by section 3.");
        return text[start..end];
    }

    private static List<string> MappedPractices() =>
        MappingSection().Split('\n')
            .Where(line => line.StartsWith("| ", StringComparison.Ordinal))
            .Select(line => Regex.Match(line, @"^\|\s*([A-Z]{2}\.\d+)"))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToList();

    [Fact]
    public void EverySsdfV11PracticeIsMappedExactlyOnce()
    {
        var mapped = MappedPractices();

        foreach (var practice in Practices)
        {
            Assert.Equal(1, mapped.Count(item => item == practice));
        }

        Assert.Equal(Practices.Length, mapped.Count);
    }

    [Fact]
    public void RemovedPracticeIsExplainedRatherThanClaimed()
    {
        var section = MappingSection();

        Assert.DoesNotContain("| PW.3", section);
        Assert.Contains("PW.3", section);
        Assert.Contains("PW.4.4", section);
        Assert.Contains("PO.1.3", section);
    }

    [Fact]
    public void Ps2StatesTheRuntimePackageCountTheProjectsUse()
    {
        var row = MappingSection().Split('\n').Single(line => line.StartsWith("| PS.2", StringComparison.Ordinal));
        var runtime = Directory.EnumerateFiles(Root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(path => !Path.GetFileName(path).StartsWith("PurviewCopilot.Tests", StringComparison.Ordinal) &&
                           !Path.GetFileName(path).StartsWith("PurviewCopilot.Service.Tests", StringComparison.Ordinal) &&
                           !Path.GetFileName(path).StartsWith("PurviewCopilot.UI.SmokeTests", StringComparison.Ordinal))
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "<PackageReference\\s+Include=\"([^\"]+)\""))
            .Select(match => match.Groups[1].Value)
            .Where(id => !id.EndsWith(".Design", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Count();

        var words = new[] { "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten" };
        Assert.Contains($"{words[runtime]} pinned runtime packages", row, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryFileTheMappingCitesExists()
    {
        var tokens = Regex.Matches(MappingSection(), @"`([^`]+)`")
            .Select(match => match.Groups[1].Value)
            .Where(token => token.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
                            token.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) ||
                            token.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                            token.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                            token.EndsWith(".props", StringComparison.OrdinalIgnoreCase) ||
                            token.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            .Select(token => token.Split(" — ")[0])
            .Distinct()
            .ToList();

        Assert.NotEmpty(tokens);
        foreach (var token in tokens)
        {
            var path = Path.Combine(Root, token);
            Assert.True(File.Exists(path), $"The SSDF mapping cites a file that does not exist: {token}");
        }
    }
}
