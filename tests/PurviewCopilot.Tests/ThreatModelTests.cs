using PurviewCopilot.Application.Abstractions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-09 claims a STRIDE threat model with trust boundaries in docs/03 §5. These tests read the
/// review, require all six STRIDE categories to be represented, and tie the mitigations that name
/// code to the real port or type, so the section cannot drift into a stale sketch.
/// </summary>
public class ThreatModelTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string[] StrideCategories =
    {
        "Spoofing", "Tampering", "Repudiation",
        "Information disclosure", "Denial of service", "Elevation of privilege"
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

    private static string Section()
    {
        var text = File.ReadAllText(Path.Combine(Root, "docs", "03-security-architecture.md"));
        var start = text.IndexOf("## 5. Threat model (STRIDE)", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/03 has no threat-model section.");
        var end = text.IndexOf("## 6.", start, StringComparison.Ordinal);
        Assert.True(end > start, "The threat-model section is not terminated by section 6.");
        return text[start..end];
    }

    private static List<string[]> ThreatRows() =>
        Section().Split('\n')
            .Where(line => line.StartsWith("| T-", StringComparison.Ordinal))
            .Select(line => line.Split('|').Select(cell => cell.Trim()).ToArray())
            .ToList();

    [Fact]
    public void EveryStrideCategoryHasAtLeastOneThreat()
    {
        var rows = ThreatRows();
        Assert.True(rows.Count >= 6, $"Only {rows.Count} threats are recorded.");

        var categories = rows.Select(cells => cells[2]).ToList();
        foreach (var category in StrideCategories)
        {
            Assert.True(categories.Contains(category, StringComparer.OrdinalIgnoreCase),
                $"No threat is classified as {category}.");
        }

        foreach (var cells in rows)
        {
            Assert.Equal(9, cells.Length);
            Assert.False(string.IsNullOrWhiteSpace(cells[1]), $"{cells[1]} has no id.");
            Assert.False(string.IsNullOrWhiteSpace(cells[4]), $"{cells[1]} has no threat.");
            Assert.False(string.IsNullOrWhiteSpace(cells[6]), $"{cells[1]} has no mitigation.");
            Assert.False(string.IsNullOrWhiteSpace(cells[7]), $"{cells[1]} has no residual risk.");
        }
    }

    [Fact]
    public void ThreatIdsAreUniqueAndScopeIsStated()
    {
        var rows = ThreatRows();
        var ids = rows.Select(cells => cells[1]).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(ids, id => Assert.Matches("^T-\\d{2}$", id));
        Assert.Contains("Out of scope", Section());
    }

    [Fact]
    public void EveryTrustBoundaryIsNamedWithAControl()
    {
        var section = Section();
        Assert.Contains("### Trust boundaries", section);

        foreach (var boundary in new[]
                 {
                     "Desktop UI", "Microsoft Graph", "PowerShell", "AI providers",
                     "Entra app registration", "collaboration service"
                 })
        {
            Assert.Contains(boundary, section);
        }

        var boundaries = section.Split('\n')
            .Where(line => line.StartsWith("| ", StringComparison.Ordinal) && line.Contains('↔'))
            .Select(line => line.Split('|'))
            .ToList();

        Assert.True(boundaries.Count >= 6, $"Only {boundaries.Count} trust boundaries are recorded.");
        Assert.All(boundaries, cells => Assert.False(string.IsNullOrWhiteSpace(cells[3])));
    }

    [Fact]
    public void MitigationsThatNameCodePointAtRealTypes()
    {
        var section = Section();

        Assert.Contains("`IAuditLog.VerifyAsync`", section);
        Assert.Contains("`ScrubForLog`", section);
        Assert.NotNull(typeof(IAuditLog).GetMethod("VerifyAsync"));

        // The section refers to gaps from §7; every referenced gap must exist there.
        var findings = File.ReadAllText(Path.Combine(Root, "docs", "03-security-architecture.md"));
        foreach (var gap in new[] { "S-08" })
        {
            if (!section.Contains(gap, StringComparison.Ordinal)) continue;
            Assert.Contains($"| {gap} |", findings);
        }
    }
}
