using System.Globalization;
using Xunit;

namespace PurviewCopilot.Tests;

/// <summary>
/// The tracker CSVs are claims about the product. These tests keep the claims mutually consistent:
/// no duplicated ids, every status accounted for, and every requirement called Tested backed by an
/// evidence row that names a test which exists in this repository.
/// </summary>
public class TrackerIntegrityTests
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

    private static List<Dictionary<string, string>> ReadCsv(string relativePath)
    {
        var path = Path.Combine(Root, relativePath);
        Assert.True(File.Exists(path), $"Tracker file is missing: {path}");

        var lines = File.ReadAllLines(path);
        var headers = SplitCsv(lines[0]);
        var rows = new List<Dictionary<string, string>>();

        for (var i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            var values = SplitCsv(lines[i]);
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < headers.Length; c++)
            {
                row[headers[c]] = c < values.Length ? values[c] : string.Empty;
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Minimal RFC 4180 reader; the tracker files quote fields and embed commas and CRLF.</summary>
    private static string[] SplitCsv(string line)
    {
        var values = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(ch);
                }
            }
            else if (ch == '"')
            {
                quoted = true;
            }
            else if (ch == ',')
            {
                values.Add(current.ToString());
                current.Clear();
            }
            else if (ch != '\r')
            {
                current.Append(ch);
            }
        }

        values.Add(current.ToString());
        return values.ToArray();
    }

    private static List<Dictionary<string, string>> Requirements() =>
        ReadCsv("docs/project/trackers/01-requirements.csv");

    private static List<Dictionary<string, string>> Evidence() =>
        ReadCsv("docs/project/trackers/04-test-evidence.csv");

    [Fact]
    public void RequirementIdsAreUniqueAndStatusesAreKnown()
    {
        var rows = Requirements();
        Assert.Equal(158, rows.Count);
        Assert.Equal(rows.Count, rows.Select(r => r["id"]).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var known = new[] { "Tested", "Implemented", "Simulated", "Partial", "Unsupported", "Blocked" };
        foreach (var row in rows)
        {
            Assert.True(known.Contains(row["status"], StringComparer.Ordinal),
                $"{row["id"]} has unknown status '{row["status"]}'.");
        }
    }

    [Fact]
    public void DashboardCountsMatchTheRequirementFile()
    {
        var rows = Requirements();
        var dashboard = File.ReadAllText(Path.Combine(Root, "docs/project/trackers/00-dashboard.md"));

        foreach (var group in rows.GroupBy(r => r["status"]))
        {
            var pattern = $@"\|\s*{System.Text.RegularExpressions.Regex.Escape(group.Key)}[^|\r\n]*\|\s*{group.Count()}\s*\|";
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(dashboard, pattern),
                $"The dashboard does not report {group.Key} = {group.Count()}.");
        }
    }

    [Fact]
    public void EveryTestedRequirementHasEvidenceAndEveryEvidenceNamesARealTest()
    {
        var requirements = Requirements();
        var evidence = Evidence();

        Assert.Equal(evidence.Count, evidence.Select(e => e["test_id"]).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        var requirementIds = requirements.Select(r => r["id"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in evidence)
        {
            var targets = ExpandRequirements(row["requirement_ids"]);
            Assert.NotEmpty(targets);
            foreach (var target in targets)
            {
                Assert.True(requirementIds.Contains(target),
                    $"{row["test_id"]} points at unknown requirement {target}.");
            }

            var automation = row["automation"];
            Assert.True(File.Exists(Path.Combine(Root, automation)),
                $"{row["test_id"]} names a missing test file: {automation}");
        }

        var covered = evidence.SelectMany(e => ExpandRequirements(e["requirement_ids"]))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var untested = requirements
            .Where(r => r["status"] == "Tested" && !covered.Contains(r["id"]))
            .Select(r => r["id"])
            .ToArray();

        Assert.True(untested.Length == 0,
            $"Tested without an evidence row: {string.Join(", ", untested)}");
    }

    /// <summary>One evidence row may cover "AIA-06..AIA-10; SEC-12".</summary>
    private static IEnumerable<string> ExpandRequirements(string value)
    {
        foreach (var part in value.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var range = part.Split("..", StringSplitOptions.TrimEntries);
            if (range.Length != 2)
            {
                yield return part;
                continue;
            }

            var startParts = range[0].Split('-');
            var endParts = range[1].Split('-');
            if (startParts.Length != 2 || endParts.Length != 2 ||
                !int.TryParse(startParts[1], out var start) || !int.TryParse(endParts[1], out var end) ||
                !string.Equals(startParts[0], endParts[0], StringComparison.OrdinalIgnoreCase))
            {
                yield return part;
                continue;
            }

            for (var i = start; i <= end; i++)
            {
                yield return $"{startParts[0]}-{i:00}";
            }
        }
    }

    [Fact]
    public void EveryOpenRequirementAppearsInTheCompletionLedger()
    {
        var open = Requirements()
            .Where(r => r["status"] is "Partial" or "Unsupported" or "Blocked")
            .Select(r => r["id"])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var ledger = File.ReadAllText(Path.Combine(Root, "docs/project/trackers/08-completion-ledger.md"));
        var listed = System.Text.RegularExpressions.Regex
            .Matches(ledger, @"^\|\s*`([A-Z]{2,3}-\d{2})`", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = open.Except(listed).ToArray();
        var stale = listed.Except(open).ToArray();

        Assert.True(missing.Length == 0, $"Open requirements absent from the ledger: {string.Join(", ", missing)}");
        Assert.True(stale.Length == 0, $"Ledger lists requirements that are no longer open: {string.Join(", ", stale)}");
    }

    [Fact]
    public void PublicRepositoryReviewCoversEveryProposedRepositoryOnce()
    {
        var slugs = new[]
        {
            "microsoft/purview-data-governance-masterclass", "Niki9001/purview-unified-sdk",
            "microsoft/PurviewIntegrations", "jcordtz/microsoft-purview-stuff",
            "Macula-Systems-LLC/purview-automation", "givenscj/mslearn-purview",
            "dannystewart/purviewer", "ByteEngr/Purview-Compliance-Baselines",
            "mrobson1975/purview-api-cookbook", "Sanjanadhananjayaa/Microsoft-Purview-Sandbox",
            "GarthVDW/m365-purview-dlp-enable-sensitivity-labels", "ProfKaz/MicrosoftPurviewTools",
            "olafwrieden/microsoft-purview-network-isolated-deployment", "CoC-MS/ALSO-Microsoft-Security-Purview",
            "s0undsystem/DLP-as-Code", "seyed-nouraie/Purview-Tools", "technofocus-pte/dplymntgdsdepth",
            "Halhebshi/Purview-Copilot-Security-Lab", "imrajankumar95/microsoft-365-enterprise-rollout",
            "Solomon-Botchway/Microsoft-365-Full-Administration-Purview-Lab-Portfolio",
            "SamKloosK/purview-as-code", "JasSuri/msec-deployment-assistant", "CoC-MS/security-template",
            "ganymededl/purview-copilot-walkthrough-kit", "Compcode1/sharepoint-purview",
            "ejiroifie/azure-m365-secure-office-project", "JordanSTodd/enterprise-cloud-ai-governance"
        };

        var review = File.ReadAllText(Path.Combine(Root, "docs/project/trackers/09-public-repository-review.md"));

        Assert.Equal(slugs.Length, slugs.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var slug in slugs)
        {
            var url = $"https://github.com/{slug}";
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(review, System.Text.RegularExpressions.Regex.Escape(url)).Cast<System.Text.RegularExpressions.Match>());
        }
    }

    [Fact]
    public void EveryRequirementCarriesOwnerReviewDateAndPriority()
    {
        foreach (var row in Requirements())
        {
            Assert.False(string.IsNullOrWhiteSpace(row["owner"]), $"{row["id"]} has no owner.");
            Assert.False(string.IsNullOrWhiteSpace(row["priority"]), $"{row["id"]} has no priority.");
            Assert.True(DateTime.TryParse(row["review_date"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                $"{row["id"]} has an unreadable review date '{row["review_date"]}'.");
        }
    }
}
