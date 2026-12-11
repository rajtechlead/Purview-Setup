using System.Text.RegularExpressions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// Shared repository facts for the documentation guards. One root lookup and one package
/// enumeration keep the security-assurance, dependency and tracker suites from drifting apart.
/// </summary>
internal static class RepositoryFacts
{

    public static string Root { get; } = FindRoot();

    public static string Read(string relativePath) => File.ReadAllText(Path.Combine(Root, relativePath));

    /// <summary>Runtime NuGet package ids: every project except the test projects and design-time references.</summary>
    public static IReadOnlyList<string> RuntimePackageIds() =>
        Directory.EnumerateFiles(Root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => !Path.GetFileName(path).StartsWith("PurviewCopilot.Tests", StringComparison.Ordinal) &&
                           !Path.GetFileName(path).StartsWith("PurviewCopilot.Service.Tests", StringComparison.Ordinal) &&
                           !Path.GetFileName(path).StartsWith("PurviewCopilot.UI.SmokeTests", StringComparison.Ordinal))
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "<PackageReference\\s+Include=\"([^\"]+)\""))
            .Select(match => match.Groups[1].Value)
            .Where(id => !id.EndsWith(".Design", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

    public static string CountWord(int count) =>
        new[] { "Zero", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven" }[count];

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PurviewGovernanceCopilot.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}

/// <summary>
/// Documentation-integrity guard for the security assurance records: the SDL phases in docs/10 §1,
/// the SSDF practice mapping in §2, the OWASP/ASVS review in docs/03 §6, the disclosure policy in
/// SECURITY.md and the CI gates those records cite. One suite owns the parsing and citation rules
/// shared by three documents; the substance of each claim stays a separate assertion so a failure
/// names the document that drifted.
/// </summary>
public class SecurityAssuranceDocsTests
{
    private static readonly string[] FileExtensions =
        { ".md", ".cs", ".yml", ".json", ".props", ".csv" };

    private static readonly string[] SeverityOrder = { "Critical", "High", "Medium", "Low" };
    private static readonly string Root = RepositoryFacts.Root;

    private static readonly string[] SdlPhases =
    {
        "Training", "Requirements", "Design", "Implementation",
        "Verification", "Release", "Response", "Post-release"
    };

    // SSDF v1.1 (SP 800-218): PW.3 was removed; its tasks moved to PO.1.3 and PW.4.4.
    private static readonly string[] SsdfPractices =
    {
        "PO.1", "PO.2", "PO.3", "PO.4", "PO.5",
        "PS.1", "PS.2", "PS.3",
        "PW.1", "PW.2", "PW.4", "PW.5", "PW.6", "PW.7", "PW.8", "PW.9",
        "RV.1", "RV.2", "RV.3"
    };

    private static readonly string[] OwaspRisks =
    {
        "A01", "A02", "A03", "A04", "A05", "A06", "A07", "A08", "A09", "A10"
    };

    private static string Section(string document, string startHeading, string endHeading)
    {
        var text = RepositoryFacts.Read(document);
        var start = text.IndexOf(startHeading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{document} has no section '{startHeading}'.");

        var end = text.IndexOf(endHeading, start, StringComparison.Ordinal);
        Assert.True(end > start, $"'{startHeading}' in {document} is not terminated by '{endHeading}'.");
        return text[start..end];
    }

    private static string SdlSection() => Section("docs/10-security-assurance.md", "## 1. SDL practices", "## 2.");

    private static string SsdfSection() =>
        Section("docs/10-security-assurance.md", "## 2. NIST SSDF practice mapping", "## 3.");

    private static string OwaspSection() =>
        Section("docs/03-security-architecture.md", "## 6. Security review against standards", "## 7.");

    private static List<string[]> SdlRows() =>
        SdlSection().Split('\n')
            .Where(line => line.StartsWith("| ", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .Where(cells => cells.Length == 3 && !cells[0].Equals("SDL phase", StringComparison.Ordinal) && cells[0] != "---")
            .ToList();

    private static List<string> MappedSsdfPractices() =>
        SsdfSection().Split('\n')
            .Where(line => line.StartsWith("| ", StringComparison.Ordinal))
            .Select(line => Regex.Match(line, @"^\|\s*([A-Z]{2}\.\d+)"))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .ToList();

    private static List<string[]> OwaspRows() =>
        OwaspSection().Split('\n')
            .Where(line => line.StartsWith("| A0", StringComparison.Ordinal) || line.StartsWith("| A1", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .ToList();

    private static List<(string Id, string Text)> AsvsEntries()
    {
        var entries = new List<(string Id, string Text)>();
        var current = -1;

        foreach (var line in OwaspSection().Split('\n'))
        {
            var start = Regex.Match(line, @"^\s*-\s*(\d+\.\d+\.\d+)\s+—\s+(.+)$");
            if (start.Success)
            {
                entries.Add((start.Groups[1].Value, start.Groups[2].Value));
                current = entries.Count - 1;
            }
            else if (current >= 0 && line.StartsWith("  ", StringComparison.Ordinal) && line.Trim().Length > 0)
            {
                entries[current] = (entries[current].Id, entries[current].Text + " " + line.Trim());
            }
            else if (string.IsNullOrWhiteSpace(line))
            {
                current = -1;
            }
        }

        return entries;
    }

    [Fact]
    public void EverySdlPhaseIsMappedOnce()
    {
        var rows = SdlRows();

        Assert.Equal(SdlPhases, rows.Select(row => row[0]));
        Assert.All(rows, row => Assert.False(string.IsNullOrWhiteSpace(row[2]), $"{row[0]} has no evidence."));
    }

    [Fact]
    public void EveryFileCitedByTheSecurityRecordsExists()
    {
        var cited = new[] { SdlSection(), SsdfSection() }
            .SelectMany(section => Regex.Matches(section, @"`([^`]+)`").Select(match => match.Groups[1].Value))
            .Select(token => token.Split(" §")[0].Split(" — ")[0].Trim())
            .Where(token => FileExtensions
                                .Any(extension => token.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(cited);
        foreach (var path in cited)
        {
            Assert.True(File.Exists(Path.Combine(Root, path)), $"A security record cites a missing file: {path}");
        }
    }

    [Fact]
    public void SecurityPolicyStatesSupportedVersionsDisclosureRouteAndTargets()
    {
        var policy = RepositoryFacts.Read("SECURITY.md");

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
        var policy = RepositoryFacts.Read("SECURITY.md");
        var rows = policy.Split('\n')
            .Where(line => line.StartsWith("| Critical", StringComparison.Ordinal) ||
                           line.StartsWith("| High", StringComparison.Ordinal) ||
                           line.StartsWith("| Medium", StringComparison.Ordinal) ||
                           line.StartsWith("| Low", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .ToList();

        Assert.Equal(SeverityOrder, rows.Select(row => row[0]));
        Assert.All(rows, row =>
        {
            Assert.Equal(3, row.Length);
            Assert.False(string.IsNullOrWhiteSpace(row[1]), $"{row[0]} lists no examples.");
            Assert.False(string.IsNullOrWhiteSpace(row[2]), $"{row[0]} has no fix target.");
        });
    }

    [Fact]
    public void TheGatesTheRecordsCiteAreConfiguredInCi()
    {
        var ci = RepositoryFacts.Read(Path.Combine(".github", "workflows", "ci.yml"));
        var codeql = RepositoryFacts.Read(Path.Combine(".github", "workflows", "codeql.yml"));

        Assert.Contains("--vulnerable --include-transitive", ci);
        Assert.Contains("tests/PurviewCopilot.Tests/PurviewCopilot.Tests.csproj", ci);
        Assert.Contains("tests/PurviewCopilot.Service.Tests/PurviewCopilot.Service.Tests.csproj", ci);
        Assert.Contains("languages: csharp", codeql);

        // Owner decision: workflows are manual only, and third-party actions are pinned by SHA.
        var cleanup = RepositoryFacts.Read(Path.Combine(".github", "workflows", "cleanup-actions-runs.yml"));
        foreach (var workflow in new[] { ci, codeql, cleanup })
        {
            Assert.Contains("workflow_dispatch:", workflow);
            Assert.DoesNotContain("pull_request:", workflow);
            Assert.DoesNotContain("schedule:", workflow);
            Assert.DoesNotContain("\n  push:\n", workflow);
        }

        Assert.Matches(@"aquasecurity/setup-trivy@[0-9a-f]{40}", ci);
    }

    [Fact]
    public void EveryOwaspTopTenRiskIsReviewedOnceWithHandling()
    {
        var rows = OwaspRows();

        Assert.Equal(OwaspRisks.Length, rows.Count);
        Assert.Equal(OwaspRisks, rows.Select(row => row[0].Split(' ')[0]));
        Assert.All(rows, row =>
        {
            Assert.True(row.Length >= 3, $"{row[0]} needs a relevance and a handling column.");
            Assert.False(string.IsNullOrWhiteSpace(row[1]), $"{row[0]} has no relevance.");
            Assert.False(string.IsNullOrWhiteSpace(row[2]), $"{row[0]} has no handling.");
        });
    }

    [Fact]
    public void EveryAsvsEntryStatesAnExplicitStatus()
    {
        var entries = AsvsEntries();

        Assert.True(entries.Count >= 5, "The selected ASVS set shrank unexpectedly.");
        Assert.Equal(entries.Count, entries.Select(entry => entry.Id).Distinct().Count());

        foreach (var (id, text) in entries)
        {
            Assert.True(
                Regex.IsMatch(text, @"\b(satisfied|partial|not applicable)\b", RegexOptions.IgnoreCase),
                $"ASVS {id} states no status.");
        }
    }

    [Fact]
    public void RecordedExceptionsArePartialRatherThanSatisfied()
    {
        var entries = AsvsEntries().ToDictionary(entry => entry.Id, entry => entry.Text);

        var urlItem = entries["8.3.1"];
        Assert.Matches("(?i):\\s*partial\\b", urlItem);
        Assert.Contains("S-03", urlItem);

        Assert.DoesNotContain(
            entries.Values,
            text => Regex.IsMatch(text, @"\bsatisfied\b", RegexOptions.IgnoreCase) &&
                    Regex.IsMatch(text, @"exception", RegexOptions.IgnoreCase));
    }

    [Fact]
    public void SymbolsCitedByTheReviewStillExist()
    {
        var cited = Regex.Matches(OwaspSection(), @"`([A-Z][A-Za-z0-9_]{3,})`")
            .Select(match => match.Groups[1].Value)
            .Where(token => Regex.IsMatch(token, @"^[A-Z][A-Za-z0-9_]{3,}$") &&
                           !token.EndsWith("Tests", StringComparison.Ordinal))
            .Distinct()
            .ToList();

        Assert.NotEmpty(cited);
        var sources = Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(File.ReadAllText)
            .ToList();

        foreach (var symbol in cited)
        {
            Assert.Contains(sources, source =>
                Regex.IsMatch(source, $@"\b(class|record|struct|enum|interface)\s+{Regex.Escape(symbol)}\b") ||
                Regex.IsMatch(source, $@"\b{Regex.Escape(symbol)}\s*\("));
        }
    }

    [Fact]
    public void EverySsdfV11PracticeIsMappedExactlyOnce()
    {
        var mapped = MappedSsdfPractices();

        foreach (var practice in SsdfPractices)
        {
            Assert.Equal(1, mapped.Count(item => item == practice));
        }

        Assert.Equal(SsdfPractices.Length, mapped.Count);
    }

    [Fact]
    public void RemovedSsdfPracticeIsExplainedRatherThanClaimed()
    {
        var section = SsdfSection();

        Assert.DoesNotContain("| PW.3", section);
        Assert.Contains("PW.3", section);
        Assert.Contains("PW.4.4", section);
        Assert.Contains("PO.1.3", section);
    }

    [Fact]
    public void Ps2StatesTheRuntimePackageCountTheProjectsUse()
    {
        var row = SsdfSection().Split('\n').Single(line => line.StartsWith("| PS.2", StringComparison.Ordinal));
        var runtime = RepositoryFacts.RuntimePackageIds();

        Assert.Contains($"{RepositoryFacts.CountWord(runtime.Count)} pinned runtime packages", row, StringComparison.Ordinal);
    }
}
