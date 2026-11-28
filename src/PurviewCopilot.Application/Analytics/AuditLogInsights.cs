using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PurviewCopilot.Application.Analytics;

/// <summary>One row from a Purview Unified Audit Log export.</summary>
public sealed record AuditEvent(
    DateTimeOffset At,
    string User,
    string Operation,
    string Workload,
    string ClientIp,
    string UserAgent,
    string ObjectId);

public sealed record AuditInsightFinding(string Severity, string Title, string Detail);

public sealed record AuditInsightReport(
    int EventCount,
    int UserCount,
    int IpAddressCount,
    DateTimeOffset? FirstEvent,
    DateTimeOffset? LastEvent,
    IReadOnlyList<KeyValuePair<string, int>> TopOperations,
    IReadOnlyList<KeyValuePair<string, int>> TopUsers,
    IReadOnlyList<AuditInsightFinding> Findings);

public sealed record AuditInsightOptions(
    int BulkDownloadThreshold = 20,
    TimeSpan? BulkWindow = null,
    int AfterHoursStart = 20,
    int AfterHoursEnd = 6);

/// <summary>
/// Answers the questions an investigator asks of an exported audit log without a tenant connection:
/// who was busy, from where, what operations dominate, and which patterns deserve a second look.
/// Reads local files only and never executes their content.
/// </summary>
public static class AuditLogInsights
{
    private static readonly string[] DownloadOperations =
    {
        "filedownloaded", "fileaccessed", "filesyncdownloadedfull"
    };

    private static readonly string[] HighRiskOperations =
    {
        "new-inboxrule", "set-inboxrule", "add-mailboxpermission", "add-mailboxfolderpermission",
        "set-mailbox", "new-managementroleassignment", "set-organizationconfig",
        "anonymouslinkcreated", "sharinginvitationcreated", "companylinkcreated"
    };

    public static AuditInsightReport Analyze(IEnumerable<AuditEvent> events, AuditInsightOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        options ??= new AuditInsightOptions();
        var window = options.BulkWindow ?? TimeSpan.FromMinutes(30);

        var rows = events.Where(e => !string.IsNullOrWhiteSpace(e.Operation)).ToList();
        var findings = new List<AuditInsightFinding>();

        var bulk = rows
            .Where(e => DownloadOperations.Contains(e.Operation, StringComparer.OrdinalIgnoreCase))
            .GroupBy(e => e.User, StringComparer.OrdinalIgnoreCase)
            .Select(group => new { User = group.Key, Hits = MaxInWindow(group.Select(e => e.At).OrderBy(t => t), window) })
            .Where(x => x.Hits >= options.BulkDownloadThreshold)
            .OrderByDescending(x => x.Hits)
            .ToList();

        foreach (var entry in bulk)
        {
            findings.Add(new AuditInsightFinding(
                "High",
                "Bulk download activity",
                $"{entry.User} performed {entry.Hits} file download or access events within {window.TotalMinutes:0} minutes (threshold {options.BulkDownloadThreshold})."));
        }

        var afterHours = rows.Where(e => IsAfterHours(e.At, options.AfterHoursStart, options.AfterHoursEnd)).ToList();
        if (afterHours.Count > 0)
        {
            findings.Add(new AuditInsightFinding(
                "Medium",
                "Activity outside business hours",
                $"{afterHours.Count} event(s) by {afterHours.Select(e => e.User).Distinct(StringComparer.OrdinalIgnoreCase).Count()} user(s) occurred between {options.AfterHoursStart:00}:00 and {options.AfterHoursEnd:00}:00 UTC."));
        }

        var risky = rows.Where(e => HighRiskOperations.Contains(e.Operation, StringComparer.OrdinalIgnoreCase)).ToList();
        if (risky.Count > 0)
        {
            var operations = string.Join(", ", risky.Select(e => e.Operation)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(o => o, StringComparer.OrdinalIgnoreCase).Take(5));
            findings.Add(new AuditInsightFinding(
                "Medium",
                "Sensitive administrative operations",
                $"{risky.Count} event(s) touched mailbox rules, permissions, sharing or tenant configuration: {operations}."));
        }

        findings = findings
            .OrderByDescending(f => SeverityRank(f.Severity))
            .ThenBy(f => f.Title, StringComparer.Ordinal)
            .ToList();

        return new AuditInsightReport(
            rows.Count,
            rows.Select(e => e.User).Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            rows.Select(e => e.ClientIp).Where(ip => !string.IsNullOrWhiteSpace(ip)).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            rows.Count == 0 ? null : rows.Min(e => e.At),
            rows.Count == 0 ? null : rows.Max(e => e.At),
            Top(rows.Select(e => e.Operation)),
            Top(rows.Select(e => e.User).Where(u => !string.IsNullOrWhiteSpace(u))),
            findings);
    }

    public static string RenderMarkdown(AuditInsightReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var text = new StringBuilder();

        text.AppendLine("# Audit log insights").AppendLine();
        text.AppendLine("Offline analysis of an exported Purview Unified Audit Log. No tenant connection was used and nothing was changed.").AppendLine();

        text.AppendLine("## Summary").AppendLine();
        text.AppendLine("| Metric | Value |").AppendLine("| --- | --- |");
        text.AppendLine($"| Events | {report.EventCount} |");
        text.AppendLine($"| Users | {report.UserCount} |");
        text.AppendLine($"| Source IP addresses | {report.IpAddressCount} |");
        text.AppendLine($"| First event | {(report.FirstEvent is null ? "—" : report.FirstEvent.Value.ToString("u", CultureInfo.InvariantCulture))} |");
        text.AppendLine($"| Last event | {(report.LastEvent is null ? "—" : report.LastEvent.Value.ToString("u", CultureInfo.InvariantCulture))} |");
        text.AppendLine();

        AppendTop(text, "Top operations", report.TopOperations);
        AppendTop(text, "Most active users", report.TopUsers);

        text.AppendLine("## Findings").AppendLine();
        if (report.Findings.Count == 0)
        {
            text.AppendLine("No bulk-download, after-hours or sensitive-administration pattern was detected.");
        }
        else
        {
            foreach (var finding in report.Findings)
            {
                text.AppendLine($"- **{finding.Severity}: {finding.Title}** — {finding.Detail}");
            }
        }

        text.AppendLine();
        return text.ToString();
    }

    private static void AppendTop(StringBuilder text, string heading, IReadOnlyList<KeyValuePair<string, int>> rows)
    {
        text.AppendLine($"## {heading}").AppendLine();
        if (rows.Count == 0)
        {
            text.AppendLine("No data.").AppendLine();
            return;
        }

        text.AppendLine("| Value | Events |").AppendLine("| --- | --- |");
        foreach (var row in rows)
        {
            text.AppendLine($"| {Escape(row.Key)} | {row.Value} |");
        }

        text.AppendLine();
    }

    private static IReadOnlyList<KeyValuePair<string, int>> Top(IEnumerable<string> values) =>
        values.Where(v => !string.IsNullOrWhiteSpace(v))
            .GroupBy(v => v, StringComparer.OrdinalIgnoreCase)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count()))
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToList();

    private static int MaxInWindow(IEnumerable<DateTimeOffset> times, TimeSpan window)
    {
        var ordered = times.ToList();
        var best = 0;
        var start = 0;

        for (var end = 0; end < ordered.Count; end++)
        {
            while (ordered[end] - ordered[start] > window) start++;
            best = Math.Max(best, end - start + 1);
        }

        return best;
    }

    private static bool IsAfterHours(DateTimeOffset at, int startHour, int endHour)
    {
        var hour = at.UtcDateTime.Hour;
        return startHour > endHour
            ? hour >= startHour || hour < endHour
            : hour >= startHour && hour < endHour;
    }

    private static int SeverityRank(string severity) => severity switch
    {
        "High" => 3,
        "Medium" => 2,
        "Low" => 1,
        _ => 0
    };

    private static string Escape(string value) => value.Replace("|", "\\|", StringComparison.Ordinal);
}

/// <summary>
/// Reads a Unified Audit Log export in CSV or JSON form. Missing or unreadable rows are skipped
/// rather than guessed, and the whole file is treated as data.
/// </summary>
public static class AuditLogReader
{
    public static IReadOnlyList<AuditEvent> Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var trimmed = content.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        return trimmed.StartsWith('[') || trimmed.StartsWith('{')
            ? ParseJson(content)
            : ParseCsv(content);
    }

    public static IReadOnlyList<AuditEvent> ReadFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Audit log file was not found.", path);
        if (info.Length > 200L * 1024 * 1024) throw new InvalidOperationException("Audit log file is larger than 200 MB.");

        return Parse(File.ReadAllText(path));
    }

    public static IReadOnlyList<AuditEvent> ParseCsv(string content)
    {
        var events = new List<AuditEvent>();
        using var reader = new StringReader(content);
        var headerLine = reader.ReadLine();
        if (headerLine is null) return events;

        var headers = SplitCsv(headerLine)
            .Select((name, index) => (Name: name.Trim().ToLowerInvariant(), Index: index))
            .GroupBy(h => h.Name)
            .ToDictionary(g => g.Key, g => g.First().Index);

        int IndexOf(params string[] names) =>
            names.Select(n => headers.TryGetValue(n, out var i) ? i : -1).FirstOrDefault(i => i >= 0);

        var at = IndexOf("creationdate", "creationtime", "createdtime");
        var user = IndexOf("userids", "userid", "user");
        var operation = IndexOf("operations", "operation");
        var workload = IndexOf("workload");
        var ip = IndexOf("clientip", "clientipaddress");
        var agent = IndexOf("useragent");
        var subject = IndexOf("objectid", "itemname", "subject");

        if (at < 0 || operation < 0) return events;

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cells = SplitCsv(line);

            string Cell(int index) => index >= 0 && index < cells.Length ? cells[index].Trim() : string.Empty;

            if (!DateTimeOffset.TryParse(Cell(at), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when))
            {
                continue;
            }

            var op = Cell(operation);
            if (string.IsNullOrWhiteSpace(op)) continue;

            events.Add(new AuditEvent(when, Cell(user), op, Cell(workload), Cell(ip), Cell(agent), Cell(subject)));
        }

        return events;
    }

    public static IReadOnlyList<AuditEvent> ParseJson(string content)
    {
        var events = new List<AuditEvent>();
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;

        var rows = root.ValueKind == JsonValueKind.Array
            ? root
            : root.ValueKind == JsonValueKind.Object && root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array
                ? value
                : default;

        if (rows.ValueKind != JsonValueKind.Array) return events;

        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object) continue;

            var when = ReadDate(row, "CreationDate", "CreationTime", "CreatedTime", "createdDateTime");
            var operation = ReadString(row, "Operations", "Operation");
            if (when is null || string.IsNullOrWhiteSpace(operation)) continue;

            events.Add(new AuditEvent(
                when.Value,
                ReadString(row, "UserIds", "UserId", "User"),
                operation,
                ReadString(row, "Workload"),
                ReadString(row, "ClientIP", "ClientIp", "ClientIPAddress"),
                ReadString(row, "UserAgent"),
                ReadString(row, "ObjectId", "ItemName", "Subject")));
        }

        return events;
    }

    private static DateTimeOffset? ReadDate(JsonElement row, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(row, name, out var element)) continue;
            switch (element.ValueKind)
            {
                case JsonValueKind.String when DateTimeOffset.TryParse(element.GetString(), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed):
                    return parsed;
                case JsonValueKind.Number when element.TryGetInt64(out var unix):
                    return DateTimeOffset.FromUnixTimeSeconds(unix);
            }
        }

        return null;
    }

    private static string ReadString(JsonElement row, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(row, name, out var element)) continue;
            if (element.ValueKind == JsonValueKind.String) return element.GetString() ?? string.Empty;
            if (element.ValueKind == JsonValueKind.Array)
            {
                return string.Join("; ", element.EnumerateArray()
                    .Where(v => v.ValueKind == JsonValueKind.String)
                    .Select(v => v.GetString()));
            }
        }

        return string.Empty;
    }

    private static bool TryGet(JsonElement row, string name, out JsonElement value)
    {
        foreach (var property in row.EnumerateObject())
        {
            if (!string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            value = property.Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>RFC 4180 cell reader for an audit export line.</summary>
    private static string[] SplitCsv(string line)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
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
                cells.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }

        cells.Add(current.ToString());
        return cells.ToArray();
    }
}
