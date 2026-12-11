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
    private static readonly char[] ListSeparators = { ';', ',' };
    private static readonly string Root = FindRepositoryRoot();

    /// <summary>
    /// The status vocabulary the December 2026 master prompt asks for. The proof-level codes say what
    /// was actually run; the two owner codes say why an item is not done. The older Tested,
    /// Implemented and Simulated codes stay for rows whose evidence level has not been restated.
    /// </summary>
    private static readonly string[] Statuses =
    {
        "Tested", "Tested-Local", "Tested-Contract", "Simulated", "Implemented",
        "Implemented-Pending-Owner-Validation", "Guided-Manual", "Not-in-scope-by-owner-decision"
    };

    /// <summary>
    /// Statuses that still owe a live run or an owner-run step. The ledger must list them. The legacy
    /// Partial, Unsupported and Blocked codes are gone: no row carries one, so the row check above
    /// rejects them before this list is used.
    /// </summary>
    private static readonly string[] OpenStatuses =
    {
        "Tested-Local", "Tested-Contract", "Guided-Manual", "Implemented-Pending-Owner-Validation"
    };

    /// <summary>Longest first, so "Tested-Local" is not read as "Tested".</summary>
    private static readonly string StatusPattern = string.Join("|", Statuses
        .OrderByDescending(s => s.Length)
        .Select(System.Text.RegularExpressions.Regex.Escape));

    private static readonly string[] PassedStatuses = { "Tested", "Tested-Local", "Tested-Contract" };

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
        Assert.Equal(157, rows.Count);
        Assert.Equal(rows.Count, rows.Select(r => r["id"]).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var row in rows)
        {
            Assert.True(Statuses.Contains(row["status"], StringComparer.Ordinal),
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
            .Where(r => PassedStatuses.Contains(r["status"], StringComparer.Ordinal) && !covered.Contains(r["id"]))
            .Select(r => r["id"])
            .ToArray();

        Assert.True(untested.Length == 0,
            $"Tested without an evidence row: {string.Join(", ", untested)}");
    }

    [Fact]
    public void PassingEvidenceCannotHideBehindAnImplementedStatus()
    {
        // Regression guard for 9c689b6: a count update flipped six unit-proven requirements from
        // Tested to Implemented while their passing evidence rows stayed in place. Verify-level proof
        // (a unit or integration test that passed) belongs in Tested; only build, document, CI and
        // definition-level rows may stay Implemented, because those are not run as tests on their own.
        var requirements = Requirements();
        var passing = Evidence()
            .Where(e => e["last_result"].StartsWith("Pass", StringComparison.OrdinalIgnoreCase))
            .SelectMany(e => ExpandRequirements(e["requirement_ids"]))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var allowedImplementedProof = new[]
        {
            "Build-verified", "Documented", "CI-configured", "Definition inspected"
        };

        var regressions = requirements
            .Where(r => r["status"] == "Implemented")
            .Where(r => passing.Contains(r["id"]))
            .Where(r => !allowedImplementedProof.Any(proof =>
                r["verification"].Contains(proof, StringComparison.OrdinalIgnoreCase)))
            .Select(r => $"{r["id"]} ({r["verification"]})")
            .ToArray();

        Assert.True(regressions.Length == 0,
            $"Implemented while passing evidence exists: {string.Join(", ", regressions)}. " +
            "Move the requirement back to Tested, or record why the passing test does not prove it.");

        var unitProvenButImplemented = requirements
            .Where(r => r["status"] == "Implemented")
            .Where(r => r["verification"].Contains("Unit-tested", StringComparison.OrdinalIgnoreCase) ||
                        r["verification"].Contains("Integration-tested", StringComparison.OrdinalIgnoreCase))
            .Select(r => $"{r["id"]} ({r["verification"]})")
            .ToArray();

        Assert.True(unitProvenButImplemented.Length == 0,
            $"Unit- or integration-tested proof cannot sit under Implemented: {string.Join(", ", unitProvenButImplemented)}.");
    }

    [Fact]
    public void SimulatedAndImplementedRowsNameAnExplicitBlockerOrMissingProof()
    {
        var incomplete = Requirements()
            .Where(r => r["status"] is "Simulated" or "Implemented" ||
                        OpenStatuses.Contains(r["status"], StringComparer.Ordinal))
            .Where(r => !System.Text.RegularExpressions.Regex.IsMatch(
                r["test_evidence"], @"\b(?:Blocker|Missing proof):\s*\S",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Select(r => $"{r["id"]} ({r["status"]})")
            .ToArray();

        Assert.True(incomplete.Length == 0,
            $"Simulated/Implemented without an explicit Blocker: or Missing proof: {string.Join(", ", incomplete)}. " +
            "Name what cannot be verified here and the exact input needed to close it.");
    }

    /// <summary>One evidence row may cover "AIA-06..AIA-10; SEC-12".</summary>
    private static IEnumerable<string> ExpandRequirements(string value)
    {
        foreach (var part in value.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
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
            .Where(r => OpenStatuses.Contains(r["status"], StringComparer.Ordinal))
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
    public void PublicRepositoryInventoryHasExactlyTwentySevenDecidedRows()
    {
        var rows = ReadCsv("docs/project/third-party-research/01-repository-inventory.csv");

        Assert.Equal(27, rows.Count);
        Assert.Equal(27, rows.Select(r => r["RepoID"]).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(27, rows.Select(r => r["URL"]).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(Enumerable.Range(1, 27).Select(i => $"EXT-{i:000}"), rows.Select(r => r["RepoID"]));

        var decisions = new[]
        {
            "ADOPT-PORT", "ADOPT-OPTIONAL-ADAPTER", "ADOPT-DESIGN-ONLY", "REFERENCE-ONLY",
            "REJECT-SECURITY", "REJECT-LICENCE", "REJECT-STALE", "REJECT-LOW-VALUE", "NOT-ACCESSIBLE"
        };

        foreach (var row in rows)
        {
            Assert.Contains(row["PrimaryDecision"], decisions);
            Assert.False(string.IsNullOrWhiteSpace(row["Reason"]), $"{row["RepoID"]} has no decision reason.");
            Assert.False(string.IsNullOrWhiteSpace(row["SecondaryUse"]), $"{row["RepoID"]} has no secondary-use disposition.");
            Assert.Matches("^[0-9a-f]{40}$", row["SnapshotSHA"]);
            Assert.False(string.IsNullOrWhiteSpace(row["Licence"]), $"{row["RepoID"]} has no licence disposition.");
            Assert.False(string.IsNullOrWhiteSpace(row["Reviewer"]));
            Assert.Equal("2026-11-28", row["ReviewDate"]);
        }

        var adopted = rows.Where(r => r["PrimaryDecision"].StartsWith("ADOPT", StringComparison.Ordinal)).ToList();
        Assert.All(adopted, row => Assert.False(string.IsNullOrWhiteSpace(row["LicenceEvidencePath"])));

        var provenance = ReadCsv("docs/project/third-party-research/03-license-provenance.csv");
        Assert.Contains(provenance, p => p["RepoID"] == "EXT-007" && p["Licence"].StartsWith("MIT", StringComparison.Ordinal));
    }

    [Fact]
    public void CanonicalTrackerSuiteIsCompleteAndItsLinksResolve()
    {
        var directory = Path.Combine(Root, "docs/project/trackers");
        foreach (var name in new[]
                 {
                     "00-dashboard.md", "01-requirements.csv", "02-purview-capabilities.csv",
                     "03-entra-permissions.csv", "04-test-evidence.csv", "05-risks-decisions.csv",
                     "06-platform-support.csv", "07-release-gates.md", "08-completion-ledger.md"
                 })
        {
            Assert.True(File.Exists(Path.Combine(directory, name)),
                $"Canonical tracker document is missing: {name}");
        }

        foreach (var file in Directory.GetFiles(directory, "*.md"))
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(text, @"\]\(([^)]+)\)"))
            {
                var target = match.Groups[1].Value.Split('#')[0].Trim();
                if (target.Length == 0 || target.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;

                var resolved = Path.GetFullPath(Path.Combine(directory, target));
                Assert.True(File.Exists(resolved),
                    $"{Path.GetFileName(file)} links to a missing document: {target}");
            }
        }
    }

    [Fact]
    public void RemovedLegacyTrackerDocumentsAreGoneAndNotLinked()
    {
        var removed = new[]
        {
            "07-requirements-traceability.md",
            "08-requirements-tracker.md",
            "09-deliverables-tracker.md",
            "09-public-repository-review.md"
        };

        foreach (var name in removed)
        {
            Assert.False(File.Exists(Path.Combine(Root, "docs", name)),
                $"Legacy tracker still exists at docs/{name}");
        }

        var documents = Directory
            .GetFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Append(Path.Combine(Root, "README.md"));

        foreach (var file in documents)
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match match in
                     System.Text.RegularExpressions.Regex.Matches(text, @"\]\(([^)]+)\)"))
            {
                var target = match.Groups[1].Value;
                foreach (var name in removed)
                {
                    Assert.False(target.Contains(name, StringComparison.OrdinalIgnoreCase),
                        $"{Path.GetFileName(file)} still links to the removed tracker {name}");
                }
            }
        }
    }

    [Fact]
    public void StatedAutomatedTestTotalsMatchTheTestSources()
    {
        var desktop = CountTestCases("tests/PurviewCopilot.Tests");
        var service = CountTestCases("tests/PurviewCopilot.Service.Tests");
        var smoke = CountTestCases("tests/PurviewCopilot.UI.SmokeTests");

        var dashboard = File.ReadAllText(Path.Combine(Root, "docs/project/trackers/00-dashboard.md"));
        var totals = System.Text.RegularExpressions.Regex.Match(
            dashboard,
            @"(\d+) total: (\d+) pass, (\d+) Windows-only DPAPI tests skipped[^\r\n]*?\(plus (\d+) Windows-only WPF smoke tests");
        Assert.True(totals.Success, "The dashboard no longer states its automated-test totals.");
        Assert.Equal(desktop.Total + service.Total, int.Parse(totals.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Equal(desktop.Passed + service.Passed, int.Parse(totals.Groups[2].Value, CultureInfo.InvariantCulture));
        Assert.Equal(desktop.Skipped, int.Parse(totals.Groups[3].Value, CultureInfo.InvariantCulture));
        Assert.Equal(smoke.Total, int.Parse(totals.Groups[4].Value, CultureInfo.InvariantCulture));

        var gates = File.ReadAllText(Path.Combine(Root, "docs/project/trackers/07-release-gates.md"));
        var gate = System.Text.RegularExpressions.Regex.Match(
            gates,
            @"(\d+) pass, (\d+) Windows-only skipped, 0 fail \((\d+) desktop \+ (\d+) service\); (\d+) WPF smoke");
        Assert.True(gate.Success, "G2 no longer states its automated-test totals.");
        Assert.Equal(desktop.Passed + service.Passed, int.Parse(gate.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Equal(desktop.Skipped, int.Parse(gate.Groups[2].Value, CultureInfo.InvariantCulture));
        Assert.Equal(desktop.Passed, int.Parse(gate.Groups[3].Value, CultureInfo.InvariantCulture));
        Assert.Equal(service.Passed, int.Parse(gate.Groups[4].Value, CultureInfo.InvariantCulture));
        Assert.Equal(smoke.Total, int.Parse(gate.Groups[5].Value, CultureInfo.InvariantCulture));

        var next = File.ReadAllText(Path.Combine(Root, "NEXT-SESSION.md"));
        var session = System.Text.RegularExpressions.Regex.Match(
            next, @"(\d+) tests / (\d+) pass / (\d+) Windows-only skipped");
        Assert.True(session.Success, "NEXT-SESSION no longer states its automated-test totals.");
        Assert.Equal(desktop.Total + service.Total, int.Parse(session.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Equal(desktop.Passed + service.Passed, int.Parse(session.Groups[2].Value, CultureInfo.InvariantCulture));
        Assert.Equal(desktop.Skipped, int.Parse(session.Groups[3].Value, CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// xUnit cases discovered from source: one per fact, one per InlineData row. Theory attributes
    /// do not add a case of their own. WindowsFact/WindowsUiFact are skipped off Windows, so they
    /// count as total but not passed. MemberData/ClassData are not used; if they appear, this
    /// guard must be extended rather than silently undercount.
    /// </summary>
    private static (int Total, int Passed, int Skipped) CountTestCases(string relativeDirectory)
    {
        var directory = Path.Combine(Root, relativeDirectory);
        var sources = Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

        const System.Text.RegularExpressions.RegexOptions attributes =
            System.Text.RegularExpressions.RegexOptions.Multiline;

        var cases = 0;
        var skipped = 0;
        foreach (var source in sources)
        {
            var text = File.ReadAllText(source);
            Assert.DoesNotContain("[" + "MemberData", text, StringComparison.Ordinal);
            Assert.DoesNotContain("[" + "ClassData", text, StringComparison.Ordinal);

            cases += System.Text.RegularExpressions.Regex.Matches(
                text, @"^\s*\[(?:Fact|WindowsFact|WindowsUiFact|InlineData)\b", attributes).Count;
            skipped += System.Text.RegularExpressions.Regex.Matches(
                text, @"^\s*\[(?:WindowsFact|WindowsUiFact)\]", attributes).Count;
        }

        return (cases, cases - skipped, skipped);
    }

    [Fact]
    public void EveryStatedStatusCountAgreesWithTheRequirementsFile()
    {
        var expected = Requirements()
            .GroupBy(r => r["status"], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        var documents = new[]
        {
            "docs/project/trackers/00-dashboard.md",
            "docs/project/trackers/07-release-gates.md",
            "docs/project/trackers/08-completion-ledger.md",
            "NEXT-SESSION.md"
        };

        foreach (var relative in documents)
        {
            var text = File.ReadAllText(Path.Combine(Root, relative));
            var matches = System.Text.RegularExpressions.Regex.Matches(
                text, $@"(\d+)\s+({StatusPattern})\b");
            Assert.True(matches.Count > 0, $"{relative} states no status counts.");

            foreach (System.Text.RegularExpressions.Match match in matches)
            {
                var status = match.Groups[2].Value;
                var stated = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                Assert.True(expected[status] == stated,
                    $"{relative} states {stated} {status} but the requirements file has {expected[status]}.");
            }
        }
    }

    [Fact]
    public void EveryCurrentStatusClaimMatchesTheTracker()
    {
        var statuses = Requirements().ToDictionary(r => r["id"], r => r["status"], StringComparer.OrdinalIgnoreCase);

        // Only a present-tense sentence with a backticked id is read as a current claim. Past-tense
        // history ("moved to", "was briefly") and quoted corrections are deliberately not matched:
        // they describe what was true when written and must stay that way.
        var claim = new System.Text.RegularExpressions.Regex(
            $@"((?:`[A-Z]{{2,3}}-\d{{2}}`(?:\s*(?:,|and)\s*)?)+)\s*(?:is|are|remains?|stays?)\s+({StatusPattern})\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // CHANGELOG.md is dated history, not current state. Scanning it would force every past
        // entry to be rewritten whenever a requirement is later promoted; the tracker documents,
        // README and NEXT-SESSION carry the live claims instead.
        var documents = Directory
            .GetFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Concat(new[]
            {
                Path.Combine(Root, "NEXT-SESSION.md"),
                Path.Combine(Root, "README.md")
            });

        var claims = 0;
        foreach (var file in documents)
        {
            var text = File.ReadAllText(file);
            foreach (System.Text.RegularExpressions.Match match in claim.Matches(text))
            {
                var stated = match.Groups[2].Value;
                foreach (System.Text.RegularExpressions.Match id in System.Text.RegularExpressions.Regex.Matches(
                             match.Groups[1].Value, @"[A-Z]{2,3}-\d{2}"))
                {
                    if (!statuses.TryGetValue(id.Value, out var actual)) continue;
                    claims++;
                    Assert.True(actual.Equals(stated, StringComparison.OrdinalIgnoreCase),
                        $"{Path.GetFileName(file)} says {id.Value} is {stated}, but the tracker says {actual}.");
                }
            }
        }

        Assert.True(claims > 0, "No current-status claims were found to check.");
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
