using System.Text.RegularExpressions;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// SEC-02 claims docs/03 §6 reviews every OWASP Top 10 (2021) risk and a selected ASVS 4.0 set with a
/// per-item status. These tests hold the review to that claim: all ten risks once, an explicit status
/// on every ASVS entry, exceptions recorded as partial rather than satisfied, and cited symbols real.
/// </summary>
public class OwaspAsvsTests
{
    private static readonly string Root = FindRepositoryRoot();

    private static readonly string[] OwaspRisks =
    {
        "A01", "A02", "A03", "A04", "A05", "A06", "A07", "A08", "A09", "A10"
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

    private static string ReviewSection()
    {
        var text = File.ReadAllText(Path.Combine(Root, "docs", "03-security-architecture.md"));
        var start = text.IndexOf("## 6. Security review against standards", StringComparison.Ordinal);
        Assert.True(start >= 0, "docs/03 has no security review section.");
        var end = text.IndexOf("## 7.", start, StringComparison.Ordinal);
        Assert.True(end > start, "The review section is not terminated by section 7.");
        return text[start..end];
    }

    private static List<string[]> OwaspRows() =>
        ReviewSection().Split('\n')
            .Where(line => line.StartsWith("| A0", StringComparison.Ordinal) || line.StartsWith("| A1", StringComparison.Ordinal))
            .Select(line => line.Trim().Trim('|').Split('|').Select(cell => cell.Trim()).ToArray())
            .ToList();

    private static List<(string Id, string Text)> AsvsEntries()
    {
        var entries = new List<(string Id, string Text)>();
        var current = -1;

        foreach (var line in ReviewSection().Split('\n'))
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
        var cited = Regex.Matches(ReviewSection(), @"`([A-Z][A-Za-z0-9_]{3,})`")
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
}
