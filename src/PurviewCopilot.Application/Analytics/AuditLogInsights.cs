using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PurviewCopilot.Application.Analytics;

public enum AuditFileFormat
{
    Csv,
    Json
}

/// <summary>
/// Maps a Unified Audit Log export's column names to the fields the analyzer needs. Detection is
/// case-insensitive and accepts the common Purview, Graph and PowerShell export aliases.
/// </summary>
public sealed record AuditColumnMapping(
    string CreationDateColumn,
    string UserColumn,
    string OperationColumn,
    string WorkloadColumn = "",
    string ClientIpColumn = "",
    string UserAgentColumn = "",
    string ObjectIdColumn = "")
{
    public bool HasRequiredColumns =>
        !string.IsNullOrWhiteSpace(CreationDateColumn) &&
        !string.IsNullOrWhiteSpace(OperationColumn);

    public string Describe() => string.Join("; ", new[]
    {
        $"Created={CreationDateColumn}",
        $"User={EmptyAsDash(UserColumn)}",
        $"Operation={OperationColumn}",
        $"Workload={EmptyAsDash(WorkloadColumn)}",
        $"ClientIP={EmptyAsDash(ClientIpColumn)}",
        $"UserAgent={EmptyAsDash(UserAgentColumn)}",
        $"ObjectId={EmptyAsDash(ObjectIdColumn)}"
    });

    public static AuditColumnMapping? Detect(IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        string? Find(params string[] names) => headers.FirstOrDefault(header =>
            names.Any(name => string.Equals(header, name, StringComparison.OrdinalIgnoreCase)));

        var created = Find("CreationDate", "CreationTime", "CreatedTime", "createdDateTime");
        var operation = Find("Operations", "Operation");
        if (created is null || operation is null) return null;

        return new AuditColumnMapping(
            created,
            Find("UserIds", "UserId", "User") ?? string.Empty,
            operation,
            Find("Workload") ?? string.Empty,
            Find("ClientIP", "ClientIp", "ClientIPAddress") ?? string.Empty,
            Find("UserAgent") ?? string.Empty,
            Find("ObjectId", "ItemName", "Subject") ?? string.Empty);
    }

    private static string EmptyAsDash(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
}

/// <summary>One row from a Purview Unified Audit Log export.</summary>
public sealed record AuditEvent(
    DateTimeOffset At,
    string User,
    string Operation,
    string Workload,
    string ClientIp,
    string UserAgent,
    string ObjectId);

public sealed record AuditInsightFinding(string Severity, string Title, string Detail, string DrillDown = "");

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
                $"{entry.User} performed {entry.Hits} file download or access events within {window.TotalMinutes:0} minutes (threshold {options.BulkDownloadThreshold}).",
                entry.User));
        }

        var afterHours = rows.Where(e => IsAfterHours(e.At, options.AfterHoursStart, options.AfterHoursEnd)).ToList();
        if (afterHours.Count > 0)
        {
            findings.Add(new AuditInsightFinding(
                "Medium",
                "Activity outside business hours",
                $"{afterHours.Count} event(s) by {afterHours.Select(e => e.User).Distinct(StringComparer.OrdinalIgnoreCase).Count()} user(s) occurred between {options.AfterHoursStart:00}:00 and {options.AfterHoursEnd:00}:00 UTC.",
                "after-hours"));
        }

        var risky = rows.Where(e => HighRiskOperations.Contains(e.Operation, StringComparer.OrdinalIgnoreCase)).ToList();
        if (risky.Count > 0)
        {
            var operations = string.Join(", ", risky.Select(e => e.Operation)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(o => o, StringComparer.OrdinalIgnoreCase).Take(5));
            findings.Add(new AuditInsightFinding(
                "Medium",
                "Sensitive administrative operations",
                $"{risky.Count} event(s) touched mailbox rules, permissions, sharing or tenant configuration: {operations}.",
                "sensitive"));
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

    public static bool IsAfterHoursEvent(AuditEvent auditEvent, AuditInsightOptions? options = null)
    {
        options ??= new AuditInsightOptions();
        return IsAfterHours(auditEvent.At, options.AfterHoursStart, options.AfterHoursEnd);
    }

    public static bool IsSensitiveOperation(string operation) =>
        HighRiskOperations.Contains(operation, StringComparer.OrdinalIgnoreCase);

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

    public static IReadOnlyList<string> ReadCsvHeaders(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var reader = new StringReader(content);
        var headerLine = reader.ReadLine();
        return headerLine is null ? Array.Empty<string>() : SplitCsv(headerLine).Select(h => h.Trim()).ToArray();
    }

    public static IReadOnlyList<AuditEvent> ParseCsv(string content, AuditColumnMapping? mapping = null)
    {
        var events = new List<AuditEvent>();
        using var reader = new StringReader(content);
        var headerLine = reader.ReadLine();
        if (headerLine is null) return events;

        var headers = SplitCsv(headerLine).Select(h => h.Trim()).ToArray();
        var resolved = mapping ?? AuditColumnMapping.Detect(headers);
        if (resolved is null || !resolved.HasRequiredColumns) return events;

        var indexes = ResolveCsvIndexes(headers, resolved);

        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var auditEvent = ParseCsvRow(SplitCsv(line), indexes);
            if (auditEvent is not null) events.Add(auditEvent);
        }

        return events;
    }

    internal static AuditEvent? ParseCsvRow(string[] cells, IReadOnlyDictionary<string, int> indexes)
    {
        string Cell(string key) => indexes.TryGetValue(key, out var index) && index >= 0 && index < cells.Length
            ? cells[index].Trim()
            : string.Empty;

        if (!DateTimeOffset.TryParse(Cell("created"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var when))
        {
            return null;
        }

        var operation = Cell("operation");
        if (string.IsNullOrWhiteSpace(operation)) return null;

        return new AuditEvent(when, Cell("user"), operation, Cell("workload"), Cell("ip"), Cell("agent"), Cell("object"));
    }

    internal static IReadOnlyDictionary<string, int> ResolveCsvIndexes(string[] headers, AuditColumnMapping mapping)
    {
        int IndexOf(string name) => Array.FindIndex(headers,
            header => string.Equals(header, name, StringComparison.OrdinalIgnoreCase));

        return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["created"] = IndexOf(mapping.CreationDateColumn),
            ["user"] = IndexOf(mapping.UserColumn),
            ["operation"] = IndexOf(mapping.OperationColumn),
            ["workload"] = IndexOf(mapping.WorkloadColumn),
            ["ip"] = IndexOf(mapping.ClientIpColumn),
            ["agent"] = IndexOf(mapping.UserAgentColumn),
            ["object"] = IndexOf(mapping.ObjectIdColumn)
        };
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
            var auditEvent = ParseJsonRow(row);
            if (auditEvent is not null) events.Add(auditEvent);
        }

        return events;
    }

    internal static AuditEvent? ParseJsonRow(JsonElement row)
    {
        if (row.ValueKind != JsonValueKind.Object) return null;

        var when = ReadDate(row, "CreationDate", "CreationTime", "CreatedTime", "createdDateTime");
        var operation = ReadString(row, "Operations", "Operation");
        if (when is null || string.IsNullOrWhiteSpace(operation)) return null;

        return new AuditEvent(
            when.Value,
            ReadString(row, "UserIds", "UserId", "User", "UserPrincipalName"),
            operation,
            ReadString(row, "Workload"),
            ReadString(row, "ClientIP", "ClientIp", "ClientIPAddress"),
            ReadString(row, "UserAgent"),
            ReadString(row, "ObjectId", "ItemName", "Subject"));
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
    internal static string[] SplitCsv(string line)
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
