using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PurviewCopilot.Application.Analytics;

/// <summary>Filter state shared by the preview, event list and drill-down actions.</summary>
public sealed record AuditEventFilter(
    string Text = "",
    string User = "",
    string Operation = "",
    string Workload = "",
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    bool AfterHoursOnly = false,
    bool SensitiveOnly = false)
{
    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Text) &&
        string.IsNullOrWhiteSpace(User) &&
        string.IsNullOrWhiteSpace(Operation) &&
        string.IsNullOrWhiteSpace(Workload) &&
        From is null && To is null && !AfterHoursOnly && !SensitiveOnly;

    public string Describe()
    {
        var parts = new List<string>();
        AddText(parts, Text, value => $"text \"{value}\"");
        AddText(parts, User, value => $"user {value}");
        AddText(parts, Operation, value => $"operation {value}");
        AddText(parts, Workload, value => $"workload {value}");
        if (From is not null) parts.Add($"from {From:u}");
        if (To is not null) parts.Add($"to {To:u}");
        if (AfterHoursOnly) parts.Add("after hours");
        if (SensitiveOnly) parts.Add("sensitive operations");
        return parts.Count == 0 ? "No filter" : string.Join(" · ", parts);

        static void AddText(List<string> parts, string value, Func<string, string> describe)
        {
            if (!string.IsNullOrWhiteSpace(value)) parts.Add(describe(value));
        }
    }

    public IReadOnlyList<AuditEvent> Apply(IEnumerable<AuditEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        return events.Where(Matches).ToList();
    }

    public bool Matches(AuditEvent auditEvent) =>
        WithinWindow(auditEvent) &&
        WithinFlags(auditEvent) &&
        WithinFields(auditEvent) &&
        WithinText(auditEvent);

    private bool WithinWindow(AuditEvent auditEvent) =>
        (From is null || auditEvent.At >= From.Value) &&
        (To is null || auditEvent.At <= To.Value);

    private bool WithinFlags(AuditEvent auditEvent) =>
        (!AfterHoursOnly || AuditLogInsights.IsAfterHoursEvent(auditEvent)) &&
        (!SensitiveOnly || AuditLogInsights.IsSensitiveOperation(auditEvent.Operation));

    private bool WithinFields(AuditEvent auditEvent) =>
        Contains(auditEvent.User, User) &&
        Contains(auditEvent.Operation, Operation) &&
        Contains(auditEvent.Workload, Workload);

    private bool WithinText(AuditEvent auditEvent)
    {
        if (string.IsNullOrWhiteSpace(Text)) return true;

        return HasText(auditEvent.User) || HasText(auditEvent.Operation) ||
               HasText(auditEvent.Workload) || HasText(auditEvent.ClientIp) ||
               HasText(auditEvent.UserAgent) || HasText(auditEvent.ObjectId);

        bool HasText(string value) => value.Contains(Text, StringComparison.OrdinalIgnoreCase);
    }

    public static AuditEventFilter ForDrillDown(AuditInsightFinding finding) =>
        finding.DrillDown switch
        {
            "after-hours" => new AuditEventFilter(AfterHoursOnly: true),
            "sensitive" => new AuditEventFilter(SensitiveOnly: true),
            "" => new AuditEventFilter(Text: finding.Detail),
            var user when user.Contains('@', StringComparison.Ordinal) => new AuditEventFilter(User: user),
            var text => new AuditEventFilter(Text: text)
        };

    private static bool Contains(string value, string filter) =>
        string.IsNullOrWhiteSpace(filter) || value.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Result of inspecting a file before committing it to import history.</summary>
public sealed record AuditImportPreview(
    string FilePath,
    AuditFileFormat Format,
    long FileSizeBytes,
    IReadOnlyList<string> Columns,
    AuditColumnMapping? Mapping,
    IReadOnlyList<AuditEvent> Sample,
    string Summary);

public sealed record AuditImportProgress(long BytesRead, long? TotalBytes, int EventsRead)
{
    public int? Percent => TotalBytes is > 0 ? (int)Math.Min(100, BytesRead * 100 / TotalBytes.Value) : null;
}

/// <summary>One imported audit file, including its events and analysis, protected at rest.</summary>
public sealed record AuditImport(
    Guid Id,
    string SourceFile,
    AuditFileFormat Format,
    DateTimeOffset ImportedUtc,
    string ImportedBy,
    AuditColumnMapping? Mapping,
    IReadOnlyList<AuditEvent> Events,
    AuditInsightReport Report)
{
    public AuditImportSummary ToSummary() => new(
        Id, SourceFile, Format, ImportedUtc, ImportedBy, Events.Count,
        Report.Findings.Count, Report.FirstEvent, Report.LastEvent,
        Mapping?.Describe() ?? "JSON fields");
}

public sealed record AuditImportSummary(
    Guid Id,
    string SourceFile,
    AuditFileFormat Format,
    DateTimeOffset ImportedUtc,
    string ImportedBy,
    int EventCount,
    int FindingCount,
    DateTimeOffset? FirstEvent,
    DateTimeOffset? LastEvent,
    string MappingSummary);

public static class AuditLogImporter
{
    public const int PreviewLimit = 20;
    private const long MaxFileBytes = 200L * 1024 * 1024;

    public static async Task<AuditImportPreview> PreviewAsync(
        string path,
        AuditColumnMapping? mapping = null,
        CancellationToken cancellationToken = default)
    {
        var file = new FileInfo(path);
        if (!file.Exists) throw new FileNotFoundException("Audit log file was not found.", path);
        if (file.Length > MaxFileBytes) throw new InvalidOperationException("Audit log file is larger than 200 MB.");

        var format = DetectFormat(path);
        if (format == AuditFileFormat.Csv)
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            var columns = header is null ? Array.Empty<string>() : AuditLogReader.SplitCsv(header).Select(c => c.Trim()).ToArray();
            var resolved = mapping ?? AuditColumnMapping.Detect(columns);
            var sample = new List<AuditEvent>();

            if (resolved is not null && resolved.HasRequiredColumns)
            {
                var indexes = AuditLogReader.ResolveCsvIndexes(columns, resolved);
                while (sample.Count < PreviewLimit && await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var item = AuditLogReader.ParseCsvRow(AuditLogReader.SplitCsv(line), indexes);
                    if (item is not null) sample.Add(item);
                }
            }

            var summary = resolved is null
                ? $"CSV detected with {columns.Length} column(s), but the required creation-date and operation columns were not found. Map them below."
                : $"CSV · {columns.Length} columns · {resolved.Describe()} · previewing {sample.Count} event(s).";
            return new AuditImportPreview(file.FullName, format, file.Length, columns, resolved, sample, summary);
        }

        var jsonSample = await ReadJsonEventsAsync(path, progress: null, cancellationToken, PreviewLimit)
            .ConfigureAwait(false);

        return new AuditImportPreview(
            file.FullName, format, file.Length, Array.Empty<string>(), null, jsonSample,
            $"JSON · fields are read by name · previewing {jsonSample.Count} event(s).");
    }

    public static async Task<IReadOnlyList<AuditEvent>> ImportAsync(
        string path,
        AuditColumnMapping? mapping = null,
        IProgress<AuditImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var file = new FileInfo(path);
        if (!file.Exists) throw new FileNotFoundException("Audit log file was not found.", path);
        if (file.Length > MaxFileBytes) throw new InvalidOperationException("Audit log file is larger than 200 MB.");

        return DetectFormat(path) == AuditFileFormat.Csv
            ? await ReadCsvAsync(path, mapping, progress, cancellationToken).ConfigureAwait(false)
            : await ReadJsonEventsAsync(path, progress, cancellationToken).ConfigureAwait(false);
    }

    private static AuditFileFormat DetectFormat(string path) =>
        string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)
            ? AuditFileFormat.Json
            : AuditFileFormat.Csv;

    private static async Task<IReadOnlyList<AuditEvent>> ReadCsvAsync(
        string path,
        AuditColumnMapping? mapping,
        IProgress<AuditImportProgress>? progress,
        CancellationToken cancellationToken)
    {
        var events = new List<AuditEvent>();
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (header is null) return events;

        var columns = AuditLogReader.SplitCsv(header).Select(c => c.Trim()).ToArray();
        var resolved = mapping ?? AuditColumnMapping.Detect(columns);
        if (resolved is null || !resolved.HasRequiredColumns)
        {
            throw new InvalidOperationException("Map the creation date and operation columns before importing this CSV.");
        }

        var indexes = AuditLogReader.ResolveCsvIndexes(columns, resolved);
        var bytesRead = (long)Encoding.UTF8.GetByteCount(header) + 2;
        var lastReported = 0;

        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bytesRead += Encoding.UTF8.GetByteCount(line) + 2;
            if (string.IsNullOrWhiteSpace(line)) continue;

            var item = AuditLogReader.ParseCsvRow(AuditLogReader.SplitCsv(line), indexes);
            if (item is not null) events.Add(item);

            if (progress is not null && events.Count - lastReported >= 5000)
            {
                lastReported = events.Count;
                progress.Report(new AuditImportProgress(bytesRead, stream.Length, events.Count));
            }
        }

        progress?.Report(new AuditImportProgress(bytesRead, stream.Length, events.Count));
        return events;
    }

    /// <summary>
    /// Reads an array export or a Graph-style <c>{"value":[...]}</c> document incrementally.
    /// Only the current JSON object is materialised; the whole file is never read into one string.
    /// </summary>
    private static async Task<IReadOnlyList<AuditEvent>> ReadJsonEventsAsync(
        string path,
        IProgress<AuditImportProgress>? progress,
        CancellationToken cancellationToken,
        int maxEvents = 0)
    {
        var events = new List<AuditEvent>();
        var buffer = new byte[64 * 1024];
        var state = new JsonReaderState(new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        });
        var scan = new ArrayScan();
        var leftover = 0;
        long bytesRead = 0;

        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = await stream.ReadAsync(buffer.AsMemory(leftover), cancellationToken).ConfigureAwait(false);
            bytesRead += read;
            var isFinal = read == 0;
            var span = new ReadOnlySpan<byte>(buffer, 0, leftover + read);
            var reader = new Utf8JsonReader(span, isFinal, state);
            var lastReported = events.Count;

            if (scan.ReadEvents(ref reader, events, maxEvents)) return events;

            state = reader.CurrentState;
            var consumed = (int)reader.BytesConsumed;
            leftover = span.Length - consumed;
            if (leftover > 0) span[consumed..].CopyTo(buffer);

            if (progress is not null && events.Count - lastReported >= 5000)
            {
                progress.Report(new AuditImportProgress(bytesRead, stream.Length, events.Count));
            }

            if (isFinal) break;
        }

        progress?.Report(new AuditImportProgress(bytesRead, stream.Length, events.Count));
        return events;
    }

    /// <summary>Walks the array of events across buffer boundaries; only one object is materialised.</summary>
    private sealed class ArrayScan
    {
        private int _arrayDepth = -1;
        private int _targetObjectDepth = -1;
        private string? _lastProperty;

        /// <summary>Reads one buffer. Returns true when the event limit is reached.</summary>
        public bool ReadEvents(ref Utf8JsonReader reader, List<AuditEvent> events, int maxEvents)
        {
            while (reader.Read())
            {
                if (ReadToken(ref reader, events, maxEvents)) return true;
            }

            return false;
        }

        /// <summary>Handles one token. Returns true when the event limit is reached.</summary>
        private bool ReadToken(ref Utf8JsonReader reader, List<AuditEvent> events, int maxEvents)
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                _lastProperty = reader.GetString();
                return false;
            }

            if (IsArrayStart(ref reader))
            {
                _arrayDepth = reader.CurrentDepth;
                _targetObjectDepth = _arrayDepth + 1;
                return false;
            }

            if (IsEventStart(ref reader)) return AddEvent(ref reader, events, maxEvents);

            if (reader.TokenType == JsonTokenType.EndArray && reader.CurrentDepth == _arrayDepth)
            {
                Reset();
            }

            return false;
        }

        /// <summary>Parses one event object and adds it. Returns true when the limit is reached.</summary>
        private static bool AddEvent(ref Utf8JsonReader reader, List<AuditEvent> events, int maxEvents)
        {
            using var document = JsonDocument.ParseValue(ref reader);
            var item = AuditLogReader.ParseJsonRow(document.RootElement);
            if (item is not null) events.Add(item);
            return maxEvents > 0 && events.Count >= maxEvents;
        }

        private void Reset()
        {
            _arrayDepth = -1;
            _targetObjectDepth = -1;
        }

        private bool IsArrayStart(ref Utf8JsonReader reader) =>
            reader.TokenType == JsonTokenType.StartArray &&
            (reader.CurrentDepth == 0 ||
             (reader.CurrentDepth == 1 && string.Equals(_lastProperty, "value", StringComparison.OrdinalIgnoreCase)));

        private bool IsEventStart(ref Utf8JsonReader reader) =>
            reader.TokenType == JsonTokenType.StartObject &&
            _targetObjectDepth >= 0 &&
            reader.CurrentDepth == _targetObjectDepth;
    }
}

public static class AuditInsightsExport
{
    public static string RenderCsv(IEnumerable<AuditEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var text = new StringBuilder();
        text.AppendLine("CreationDate,UserIds,Operations,Workload,ClientIP,UserAgent,ObjectId");

        foreach (var item in events)
        {
            text.AppendLine(string.Join(",",
                Csv(item.At.ToString("u", CultureInfo.InvariantCulture)),
                Csv(item.User),
                Csv(item.Operation),
                Csv(item.Workload),
                Csv(item.ClientIp),
                Csv(item.UserAgent),
                Csv(item.ObjectId)));
        }

        return text.ToString();
    }

    public static string RenderJson(AuditInsightReport report) =>
        JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });

    private static string Csv(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\r') || value.Contains('\n')
            ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : value;
}
